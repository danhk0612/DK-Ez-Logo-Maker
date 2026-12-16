#Requires -Version 7.2
# Run on the Windows release account with authenticated GitHub CLI.
$ErrorActionPreference = 'Stop'
$repo = 'danhk0612/DK-Ez-Logo-Maker'
$tag = 'v2.1.0'
$hash = '043DB0A11677A60C1FA4176912E21B50B3B0BA8D49DA30D22D64C9025BC8A3A6'
$name = 'DK-Ez-Logo-Maker-win-x64.msi'
$endpoint = "repos/$repo/releases/484150908"
function Invoke-ReleaseGitHub {
    & gh @args
    if ($LASTEXITCODE -ne 0) { throw "GitHub CLI failed ($LASTEXITCODE)" }
}
function Confirm-ReleaseCandidate {
    $release = Invoke-ReleaseGitHub api $endpoint | ConvertFrom-Json
    $ref = Invoke-ReleaseGitHub api "repos/$repo/git/ref/tags/$tag" | ConvertFrom-Json
    $latest = Invoke-ReleaseGitHub api "repos/$repo/releases/latest" | ConvertFrom-Json
    $msi = $release.assets | Where-Object name -eq $name
    if ($ref.object.sha -ne 'e6b1a81a17f6d82639b9546f10e305ae6c545300' -or $latest.tag_name -ne 'v2.0.1' -or
        $release.tag_name -ne $tag -or !$release.prerelease -or $release.draft -or
        $msi.digest -ne "sha256:$hash") { throw 'Unexpected tag, release state or installer digest.' }
    return $release
}
if (!$IsWindows) { throw 'Run on the Windows release PC.' }
$release = Confirm-ReleaseCandidate
$dir = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))
try {
    $installer = Join-Path $dir.FullName $name
    Invoke-WebRequest -Uri "https://github.com/$repo/releases/download/$tag/$name" -OutFile $installer
    if ((Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash -ne $hash) { throw 'Invalid MSI' }
    $expected = @'
-----BEGIN PUBLIC KEY-----
MIIBojANBgkqhkiG9w0BAQEFAAOCAY8AMIIBigKCAYEA8rmd0+Fuuodwdo4yP6kE
bt4rru5TYhtLI4VRaxluMdQ7ijKgNRT+h6eVX+TQ0tuzjRzesH3vFGNJS9qFTatv
3iHFQC4HvsbLcklY70Fp67S8IHBkfsA6KWUbu425rHs/LQJ8E6VKlxX7J1Fp7wJc
ay7g206DACRaad1IzB9/dK1KHYqrwdE2Q/BNz35I87hapgXUlVS0Lww1xtDGVm/9
wZHdXT05tzoMtm4XKllU970HVokfwY72sl3GTnPd5iTZ2DEVtTlrd4Vg1Njd24zs
me+aB6fV8zx/FjLQNXAVL/S9CfkjxIg2TwZ76DfpggpjAf7MeuABUzcYlOhJkMoJ
1f7flWVoclmLkK4lwX0PIwcKzViYakJjd8+gs7yqJ1etW/JZefQpI+GGXKFPDq8s
mmRX4OyRMzpJkkMKYyTgld1Zn1kjoLyHeei+UecelyuQyLfH7wokqDkD+SuGHXOt
kwHO55NhrZIxaaXPyvN3WS3pvRAOYGsnh4wYmuxQ2H3lAgMBAAE=
-----END PUBLIC KEY-----
'@
    $key = [Security.Cryptography.CngKey]::Open('DK-Ez-Logo-Maker.Release.v2')
    $rsa = [Security.Cryptography.RSACng]::new($key)
    try {
        if ($rsa.ExportSubjectPublicKeyInfoPem().Trim().Replace("`r","") -cne $expected.Trim().Replace("`r","")) { throw 'Unexpected signing key' }
        $data = [ordered]@{ version='2.1.0'; file=$name; sha256=$hash }
        $bytes = [Text.Encoding]::UTF8.GetBytes(($data | ConvertTo-Json))
        $alg = [Security.Cryptography.HashAlgorithmName]::SHA256
        $padding = [Security.Cryptography.RSASignaturePadding]::Pss
        $sig = $rsa.SignData($bytes,$alg,$padding)
        if (!$rsa.VerifyData($bytes,$sig,$alg,$padding)) { throw 'Signature verification failed' }
    } finally { $rsa.Dispose(); $key.Dispose() }
    $json = Join-Path $dir.FullName 'update.json'
    $signature = Join-Path $dir.FullName 'update.sig'
    [IO.File]::WriteAllBytes($json,$bytes)
    [IO.File]::WriteAllBytes($signature,$sig)
    Invoke-ReleaseGitHub release upload $tag $json $signature --repo $repo --clobber
    $release = Confirm-ReleaseCandidate
    foreach ($file in @($json,$signature)) {
        $asset = $release.assets | Where-Object name -eq ([IO.Path]::GetFileName($file))
        if ($asset.digest -ne "sha256:$((Get-FileHash -LiteralPath $file).Hash)") { throw "Upload mismatch for $file" }
    }
    $notes = $release.body.Replace('자동 업데이트는 공식 업데이트 서명 후 제공됩니다.', '기존 2.x 사용자는 앱에서 업데이트를 설치할 수 있습니다.')
    Invoke-ReleaseGitHub release edit $tag --repo $repo --notes $notes --prerelease=false --latest
    $latest = Invoke-ReleaseGitHub api "repos/$repo/releases/latest" | ConvertFrom-Json
    if ($latest.tag_name -ne $tag) { throw 'Check latest release status on GitHub.' }
    Write-Host $latest.html_url
} finally { Remove-Item -LiteralPath $dir.FullName -Recurse -Force }
