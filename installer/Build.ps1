$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$cache = Join-Path $root 'prototype/.local/installer-cache'
$out = Join-Path $root 'outputs/multiplayer'
[IO.Directory]::CreateDirectory($cache) | Out-Null
[IO.Directory]::CreateDirectory($out) | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
$catalog = [Collections.Generic.List[string]]::new()
foreach ($line in Get-Content (Join-Path $PSScriptRoot 'Dependencies.tsv')) {
    $id,$url,$hash = $line.Split([char]9)
    $author,$name,$version = $url.Split('/')
    $file = Join-Path $cache ($name+'.zip')
    if (!(Test-Path -LiteralPath $file)) { Invoke-WebRequest "https://thunderstore.io/package/download/$url/" -OutFile $file }
    if ((Get-FileHash $file).Hash -ne $hash) { throw "Package verification failed for $name" }
    $archive = [IO.Compression.ZipFile]::OpenRead($file)
    try {
        foreach ($entry in $archive.Entries) {
            if (!$entry.Name) { continue }
            if ($id -eq 'loader') {
                $prefix = 'BepInExPack_V_Rising/'
                if (!$entry.FullName.StartsWith($prefix)) { continue }
                $target = $entry.FullName.Substring($prefix.Length)
                if ($target -eq 'changelog.txt') { continue }
            } else {
                if ($entry.FullName -ne ($name+'.dll')) { continue }
                $target = "BepInEx/plugins/$author-$name/$name.dll"
            }
            $stream = $entry.Open()
            try { $fileHash = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
            $catalog.Add(($id,$entry.FullName,$target,$fileHash -join [char]9))
        }
    } finally { $archive.Dispose() }
}
$catalogPath = Join-Path $cache 'catalog.tsv'
[IO.File]::WriteAllLines($catalogPath,$catalog)
$fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$compiler = Join-Path $fw 'csc.exe'
$resources = foreach ($edition in 'Retail','Release') {
    $prefix = if ($edition -eq 'Release') { 'dev-' } else { '' }
    $parts = @{
        client = "prototype/client/bin/$edition/net6.0/ClassV1.Input.dll"
        server = "prototype/bin/$edition/net6.0/ClassV1.Probe.dll"
        follow = "prototype/camera/bin/$edition/net6.0/StrafeFollow.dll"
    }
    foreach ($name in 'client','server','follow') {
        $file = Join-Path $root $parts[$name]
        if (!(Test-Path -LiteralPath $file)) { throw "Build the $edition plugins first. Missing $file" }
        "/resource:$file,$prefix$name"
    }
}
$exe = Join-Path $out 'CLASSv1-Setup.exe'
$refs = 'System','System.Core','System.Drawing','System.Windows.Forms','System.IO.Compression','System.IO.Compression.FileSystem','System.Web.Extensions','System.Net.Http','System.Runtime.Serialization' | ForEach-Object { '/r:'+(Join-Path $fw ($_+'.dll')) }
$files = Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter '*.cs' | Select-Object -ExpandProperty FullName
& $compiler /nologo /target:winexe /platform:x64 /optimize+ "/win32manifest:$PSScriptRoot/Setup.manifest" "/out:$exe" @refs @resources `
    "/resource:$catalogPath,catalog" "/resource:$PSScriptRoot/Dependencies.tsv,dependencies" "/resource:$PSScriptRoot/UpdatePublicKey.txt,update-key" `
    "/resource:$root/prototype/CREDITS.md,credits" "/resource:$root/LICENSE,license" "/resource:$root/NOTICE,notice" `
    "/resource:$root/THIRD_PARTY_NOTICES.md,third-party" "/resource:$root/prototype/client/Crosshairs/Kenney-LICENSE.txt,kenney" @files
if ($LASTEXITCODE) { throw 'Installer compilation failed.' }
Get-Item -LiteralPath $exe | Select-Object FullName,Length
