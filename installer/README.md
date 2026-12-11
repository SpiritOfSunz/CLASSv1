# CLASSv1 Windows installer

Download [CLASSv1-Setup.exe](https://github.com/SpiritOfSunz/CLASSv1/releases/download/v0.17.4/CLASSv1-Setup.exe), close V Rising, and select the installation type. Setup detects Steam libraries. Use **Browse** to select a custom location or a SteamCMD dedicated server. First installation needs internet access. Setup downloads the tested dependencies from Thunderstore and verifies their SHA-256 checksums.

| Installation type | Location | After installation |
| --- | --- | --- |
| **Host & Play** | Folder containing `VRising.exe` | Click **Play** in Steam. Choose **Private Game** or **Load Game**. Leave **LAN Server** unchecked for internet invites. This installation can also join other worlds. |
| **Join Only** | Folder containing `VRising.exe` | Click **Play** in Steam, then accept an invite or join the host. |
| **Dedicated Server** | Folder containing `VRisingServer.exe` | Start the Windows dedicated server as usual. A rental provider must support Windows executable access to run this installer on its server. |

New players assign **Harvest/Combat Mode**, **Secondary**, and weapon skills under **Bindings → Additional Abilities → Universal Layer**. Secondary uses RetroCamera action mode. On the first hosted launch, V Rising can time out while BepInEx generates its server bindings. If that happens, let startup finish and load the same world again.

Both client modes include CLASSv1 client 0.17.4, RetroCamera 1.5.4, and the Strafe Follow camera adjustment used in the project's playtest profiles. Its setting is `Enabled` in `BepInEx/config/classv1.strafefollow.cfg`. Both hosting modes include CLASSv1 server 0.17.3 and VampireCommandFramework 0.11.0. Host & Play adds ServerLaunchFix 0.2.0. All three use BepInExPack V Rising 1.733.2. [BepInExPack](https://thunderstore.io/c/v-rising/p/BepInEx/BepInExPack_V_Rising/) · [RetroCamera](https://thunderstore.io/c/v-rising/p/zfolmt/RetroCamera/) · [VampireCommandFramework](https://thunderstore.io/c/v-rising/p/deca/VampireCommandFramework/) · [ServerLaunchFix](https://thunderstore.io/c/v-rising/p/Mythic/ServerLaunchFix/)

## Repair, change roles, or uninstall

Close the game or dedicated server and reopen the installer. Select the same folder. Choose **Update / Repair**, select a different role and choose **Change installation**, or choose **Uninstall**. Uninstall works offline. Setup preserves saves, player keybinds, manually installed files and externally modified settings. It keeps shared dependencies when other plugins are present. BepInEx can leave generated caches. Verified download archives can be reused from `%LOCALAPPDATA%/CLASSv1/Packages`.

This build is unsigned. It uses the .NET Framework supplied with modern Windows. The user installing the mod needs write access to the selected Steam library.

## Building and testing

Build the release CLASSv1 client, server, and Strafe Follow projects, then run `installer/Build.ps1` on Windows. It compiles a single x64 WinForms executable using the Windows .NET Framework compiler, embeds the project's plugins and credits, and pins third-party package bytes using `Dependencies.tsv`. The generated file catalog restricts the installed files to the intended paths.

Run `installer/tests/Run.ps1` for isolated installation, repair, rollback, role-change, settings-preservation and uninstall checks against the built executable. Each test run creates its own directories under `prototype/.local`.
