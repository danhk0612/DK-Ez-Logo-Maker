#Requires -Version 7.4
[CmdletBinding()]
param([switch]$TestOnly)
$ErrorActionPreference = 'Stop'
$repo = 'danhk0612/DK-Ez-Logo-Maker'
$envName = 'dk-update-v3'
$keyName = 'DK_UPDATE_KEY_V3'
function Invoke-GitHub {
    & gh @args
    if ($LASTEXITCODE) { throw 'GitHub CLI failed.' }
}
if (!$TestOnly) {
    if (!$IsWindows) { throw 'Windows is required for DPAPI backup.' }
    & gh auth status --hostname github.com
    if ($LASTEXITCODE) { Invoke-GitHub auth login --hostname github.com --web }
    $remote = Invoke-GitHub api "repos/$repo/contents/Assets/release-public.pem?ref=main" | ConvertFrom-Json
    if ($remote.sha -ne '3a90c7de8ab252bc4a171fe411f7a8fea894701b') { throw 'Public key already changed. Do not overwrite the active key.' }
    $dir = Join-Path $env:LOCALAPPDATA 'DK Ez Logo Maker/Signing'
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    $backup = Join-Path $dir 'update-v3.dpapi'
}
$rsa = [Security.Cryptography.RSA]::Create(3072)
try {
    if (!$TestOnly -and (Test-Path -LiteralPath $backup)) {
        $key = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($backup),$null,'CurrentUser')
        $read = 0
        $rsa.ImportPkcs8PrivateKey($key,[ref]$read)
    } else {
        $key = $rsa.ExportPkcs8PrivateKey()
        if (!$TestOnly) {
            $encrypted = [Security.Cryptography.ProtectedData]::Protect($key,$null,'CurrentUser')
            $stream = [IO.File]::Open($backup,'CreateNew','Write','None')
            try { $stream.Write($encrypted,0,$encrypted.Length) } finally { $stream.Dispose() }
        }
    }
    $pem = $rsa.ExportSubjectPublicKeyInfoPem()
    if ($TestOnly) {
        $env:DK_UPDATE_KEY_V3 = [Convert]::ToBase64String($key)
        return $pem
    }
    $endpoint = "repos/$repo/environments/$envName"
    $envs = Invoke-GitHub api "repos/$repo/environments" --paginate --jq '.environments[].name'
    if ($envName -notin $envs) {
        '{"deployment_branch_policy":{"protected_branches":false,"custom_branch_policies":true}}' | gh api -X PUT $endpoint --input - --silent
        if ($LASTEXITCODE) { throw 'Cannot create signing environment.' }
    }
    $policy = Invoke-GitHub api $endpoint | ConvertFrom-Json
    if (!$policy.deployment_branch_policy.custom_branch_policies) { throw 'Expected restricted deployment environment.' }
    $rules = Invoke-GitHub api "$endpoint/deployment-branch-policies" | ConvertFrom-Json
    if ($rules.total_count -eq 0) {
        Invoke-GitHub api -X POST "$endpoint/deployment-branch-policies" -f name=main -f type=branch --silent
        $rules = Invoke-GitHub api "$endpoint/deployment-branch-policies" | ConvertFrom-Json
    }
    if ($rules.total_count -ne 1 -or $rules.branch_policies[0].name -ne 'main' -or $rules.branch_policies[0].type -ne 'branch') { throw 'Expected only main branch.' }
    $marker = Join-Path $dir 'registered-v3.pem'
    $names = Invoke-GitHub secret list --env $envName --repo $repo --json name --jq '.[].name'
    if ($keyName -notin $names) {
        [Convert]::ToBase64String($key) | gh secret set $keyName --env $envName --repo $repo
        if ($LASTEXITCODE) { throw 'Secret registration failed.' }
        [IO.File]::WriteAllText($marker,$pem)
    } elseif (!(Test-Path -LiteralPath $marker) -or [IO.File]::ReadAllText($marker) -cne $pem) {
        throw 'Signing secret already exists and has no matching local registration record.'
    }
    $content = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($pem + "`n"))
    Invoke-GitHub api -X PUT "repos/$repo/contents/Assets/release-public.pem" -f branch=main -f "sha=$($remote.sha)" -f "content=$content" -f 'message=Activate v3 update signing key and publish 2.1.1' --jq '.commit.html_url'
    Write-Host "https://github.com/$repo/actions/workflows/publish.yml"
} finally {
    if ($key) { [Array]::Clear($key,0,$key.Length) }
    $rsa.Dispose()
}
