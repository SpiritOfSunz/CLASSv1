$ErrorActionPreference = 'Stop'
$installer = Split-Path -Parent $PSScriptRoot
$root = Split-Path -Parent $installer
& (Join-Path $installer 'Build.ps1')
$run = Join-Path $root ('prototype/.local/installer-tests/'+[guid]::NewGuid().ToString('N'))
$cache = Join-Path $run 'packages'
[IO.Directory]::CreateDirectory($cache) | Out-Null
foreach ($line in Get-Content "$installer/Dependencies.tsv") {
    $id,$url,$hash = $line.Split([char]9)
    $name = $url.Split('/')[1]
    Copy-Item -LiteralPath "$root/prototype/.local/installer-cache/$name.zip" -Destination "$cache/$hash.zip"
}
$fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
& "$fw/csc.exe" /nologo /target:exe /platform:x64 "/r:$fw/System.Windows.Forms.dll" "/r:$fw/System.IO.Compression.dll" "/r:$fw/System.IO.Compression.FileSystem.dll" "/out:$run/Checks.exe" (Join-Path $PSScriptRoot 'InstallerChecks.cs')
if ($LASTEXITCODE) { throw 'Installer test runner failed to build.' }
& "$run/Checks.exe" "$root/outputs/multiplayer/CLASSv1-Setup.exe" $cache "$run/targets"
if ($LASTEXITCODE) { throw 'Installer checks failed.' }
& (Join-Path $PSScriptRoot 'UpdateChecks.ps1')
