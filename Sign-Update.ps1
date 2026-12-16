[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$version = ([xml](Get-Content -Raw (Join-Path $PSScriptRoot 'DK.EzLogoMaker.csproj'))).Project.PropertyGroup.Version
$release = Join-Path $PSScriptRoot "publish/$version"
$name = 'DK-Ez-Logo-Maker-win-x64.msi'
$installer = Join-Path $release $name
if (!$env:DK_UPDATE_KEY_V3) { throw 'Missing DK_UPDATE_KEY_V3' }
$rsa = [Security.Cryptography.RSA]::Create()
try {
    $read = 0
    $der = [Convert]::FromBase64String($env:DK_UPDATE_KEY_V3)
    Remove-Item Env:DK_UPDATE_KEY_V3
    $rsa.ImportPkcs8PrivateKey($der,[ref]$read)
    if ($read -ne $der.Length -or $rsa.KeySize -lt 3072) { throw 'Invalid signing key' }
    $expected = (Get-Content -Raw (Join-Path $PSScriptRoot 'Assets/release-public.pem')).Trim()
    if ($rsa.ExportSubjectPublicKeyInfoPem().Trim() -cne $expected.Replace("`r","")) { throw '등록된 공식 배포 키와 다릅니다.' }
    $data = [ordered]@{ version=$version; file=$name; sha256=(Get-FileHash -Algorithm SHA256 $installer).Hash }
    $bytes = [Text.Encoding]::UTF8.GetBytes(($data | ConvertTo-Json))
    $sig = $rsa.SignData($bytes,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pss)
    [IO.File]::WriteAllBytes((Join-Path $release 'update.json'), $bytes)
    [IO.File]::WriteAllBytes((Join-Path $release 'update.sig'), $sig)
} finally {
    if ($der) { [Array]::Clear($der,0,$der.Length) }
    $rsa.Dispose()
}
