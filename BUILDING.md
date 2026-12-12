# Build CLASSv1 on Windows x64

Use a .NET SDK with the .NET 6 targeting pack available. The installer build also uses the x64 .NET Framework compiler that ships with Windows. Obtain V Rising and its matching Windows dedicated server through Steam. Start each once with the BepInExPack version in [the dependency list](installer/Dependencies.tsv) so BepInEx generates the game interop assemblies. Install VampireCommandFramework on the server.

In the PowerShell example, set `$client` to the game or mod profile folder containing the client’s `BepInEx` directory. Set `$server` to the corresponding dedicated server folder. Run the commands from the repository root.

```powershell
$client = 'D:\SteamLibrary\steamapps\common\VRising'
$server = 'D:\SteamLibrary\steamapps\common\VRisingDedicatedServer'
$vcf = Get-ChildItem "$server/BepInEx/plugins" -Recurse -File -Filter VampireCommandFramework.dll | Select-Object -First 1
if (!$vcf) { throw 'Install VampireCommandFramework on the server first.' }

foreach ($configuration in 'Retail', 'Release') {
    dotnet build prototype/ClassV1.Probe.csproj -c $configuration "-p:ServerRoot=$server" "-p:CommandFrameworkPath=$($vcf.FullName)"
    if ($LASTEXITCODE) { throw "Build failed for $configuration" }
    dotnet build prototype/client/ClassV1.Input.csproj -c $configuration "-p:ClientProfile=$client"
    if ($LASTEXITCODE) { throw "Build failed for $configuration" }
    dotnet build prototype/camera/StrafeFollow.csproj -c $configuration "-p:ClientProfile=$client"
    if ($LASTEXITCODE) { throw "Build failed for $configuration" }
}
.\installer\Build.ps1
```

The result is `outputs/multiplayer/CLASSv1-Setup.exe`. The build embeds both versions of all three project plugins and a catalog of verified package files. On a player’s first install, setup downloads the selected runtime dependencies from Thunderstore. Game assemblies, runtime packages and private configs are supplied locally.

`Release` builds the Dev plugins with `CLASSV1_DEV`. `Retail` builds optimized plugins without that symbol. Both configurations are required for the combined installer. Run the build from the same source checkout for both.

## Checks

- Run `dotnet run --project prototype/tests/HudCountdown.Checks.csproj -c Release` for roster, native slot, binding order, cooldown and input checks.
- Run `dotnet run --project prototype/tests-bindings/ClassBinding.Checks.csproj -c Release` to check profile migration and persistence.
- After building both editions, run `.\installer\tests\Run.ps1` to exercise installation, edition switching, report export, repair, changing roles, rollback, settings preservation and offline uninstall in fresh fixture directories.
- For an in-game check, open a Private Game with **Host & Play**. For network play, launch a Windows **Dedicated Server** and have a **Join Only** client connect. Confirm the client can enter Combat Mode and the extra skill row follows the equipped main weapon.

The installation guide covers dependency versions, controls, and first-launch troubleshooting. [Installer guide](installer/README.md)
