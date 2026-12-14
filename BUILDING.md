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

## Signing and publishing installer updates

Building and testing need no release credentials. The updater checks run as part of `installer/tests/Run.ps1`. Run `installer/tests/UpdateChecks.ps1` alone to exercise signed replacement, failure recovery, preference handoff and cleanup using two disposable EXEs and a temporary test key.

For an official update, keep the numeric version in `Setup.cs` and `Setup.manifest` aligned with the GitHub tag, such as `v0.17.15`. Set the release date in `UpdateFeed.cs` and update the source URLs in `NOTICE`. Build and run all checks before signing. Rebuilding changes the file and requires a new signature.

On the publisher's Windows account, run `installer/SignUpdate.ps1`. It uses the existing non-exportable Windows CNG key and checks its public modulus against `installer/UpdatePublicKey.txt`. Publish the exact resulting `CLASSv1-Setup.exe` and `CLASSv1-Setup.exe.sig` together on the same release. The signature is a 384-byte RSA-3072 PKCS#1 v1.5 signature over the EXE using SHA-256. The installer checks the release version against the authenticated assembly before replacement.

Keep access to the signing account and machine. To rotate keys, publish a transition installer containing the new public key and sign that release with the existing key. Users must install that transition version before accepting updates with the new key. If the signing key is lost, distribute a fresh installer manually. Forks should change the repository, public key and signing identity together.
