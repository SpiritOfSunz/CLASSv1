# Isolated updater integration test. Never use the publisher's key for fixtures.
$ErrorActionPreference='Stop'
$installer=Split-Path -Parent $PSScriptRoot
$root=Split-Path -Parent $installer
$work=Join-Path $root ('prototype/.local/update-tests/'+[guid]::NewGuid().ToString('N'))
$fw=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$source=foreach($file in 'UpdateFeed.cs','SetupUpdate.cs','Packages.cs','Storage.cs','tests/UpdateChecks.cs') { Join-Path $installer $file }
$refs=foreach($lib in 'System.Runtime.Serialization','System.IO.Compression','System.IO.Compression.FileSystem','System.Web.Extensions') { '/r:'+(Join-Path $fw ($lib+'.dll')) }
$live=Join-Path $work 'Setup copy'
$old=Join-Path $live 'My renamed installer.exe'
$new=Join-Path $work 'CLASSv1-Setup.exe'
[IO.Directory]::CreateDirectory($live) | Out-Null
$rsa=[System.Security.Cryptography.RSACng]::new(3072)
try {
    $pin=Join-Path $work 'test-public.txt'
    [IO.File]::WriteAllText($pin,[Convert]::ToBase64String($rsa.ExportParameters($false).Modulus))
    foreach($path in $old,$new) {
        $mode=if($path -eq $new){'NEXT'}else{'PREVIOUS'}
        & "$fw/csc.exe" /nologo /platform:x64 /target:exe "/define:$mode" "/out:$path" "/resource:$pin,update-key" @refs @source
        if($LASTEXITCODE){throw 'Updater fixture compilation failed.'}
    }
    $sig=$rsa.SignData([IO.File]::ReadAllBytes($new),[System.Security.Cryptography.HashAlgorithmName]::SHA256,[System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
    [IO.File]::WriteAllBytes("$new.sig",$sig)
} finally { $rsa.Dispose() }
& $old $new "$new.sig"
if($LASTEXITCODE){throw 'Updater checks failed.'}
$timeout=[Diagnostics.Stopwatch]::StartNew()
while(@(Get-ChildItem -Force -LiteralPath $live -Filter '.classv1-*').Count -gt 0 -and $timeout.Elapsed.TotalSeconds -lt 15) {
    Start-Sleep -Milliseconds 100
}
if((Get-FileHash $old).Hash -ne (Get-FileHash $new).Hash -or (Get-Content "$live/resumed.txt") -ne '1.1.10' -or
   @(Get-ChildItem -LiteralPath $live -Force).Count -ne 2){throw 'Replacement, restart or cleanup failed.'}
Write-Output 'PASS signed in-place update, renamed installer, edition, role, custom folder, reopening and cleanup.'
