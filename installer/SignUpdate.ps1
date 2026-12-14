# Maintainer step. Uses the current Windows user's existing release key.
# A missing key must never silently create a new signing identity.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'outputs/multiplayer/CLASSv1-Setup.exe'
$pin = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'UpdatePublicKey.txt') -Raw).Trim()
$key = [System.Security.Cryptography.CngKey]::Open('SpiritOfSunz.CLASSv1.Setup.Updates.2026')
try {
    $rsa = [System.Security.Cryptography.RSACng]::new($key)
    try {
        $public = $rsa.ExportParameters($false)
        if ([Convert]::ToBase64String($public.Modulus) -cne $pin -or [Convert]::ToBase64String($public.Exponent) -cne 'AQAB') {
            throw 'The update signing key does not match Setup.'
        }
        $bytes = [IO.File]::ReadAllBytes($exe)
        $sha = [System.Security.Cryptography.HashAlgorithmName]::SHA256
        $padding = [System.Security.Cryptography.RSASignaturePadding]::Pkcs1
        $signature = $rsa.SignData($bytes,$sha,$padding)
        if (!$rsa.VerifyData($bytes,$signature,$sha,$padding)) { throw 'Signature verification failed.' }
        [IO.File]::WriteAllBytes("$exe.sig",$signature)
        Get-FileHash -LiteralPath $exe,"$exe.sig" | Select-Object Hash,Path
    } finally { $rsa.Dispose() }
} finally { $key.Dispose() }
