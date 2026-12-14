# CLASSv1 Windows installer

Download [CLASSv1-Setup.exe](https://github.com/SpiritOfSunz/CLASSv1/releases/download/v0.17.15/CLASSv1-Setup.exe), close V Rising, and select the installation type. Setup detects Steam libraries. Use **Browse** to select a custom location or a SteamCMD dedicated server. First installation needs internet access. Setup downloads the tested dependencies from Thunderstore and verifies their SHA-256 checksums.

| Installation type | Location | After installation |
| --- | --- | --- |
| **Host & Play** | Folder containing `VRising.exe` | Click **Play** in Steam. Choose **Private Game** or **Load Game**. Leave **LAN Server** unchecked for internet invites. This installation can also join other worlds. |
| **Join Only** | Folder containing `VRising.exe` | Click **Play** in Steam, then accept an invite or join the host. |
| **Dedicated Server** | Folder containing `VRisingServer.exe` | Start the Windows dedicated server as usual. A rental provider must support Windows executable access to run this installer on its server. |

## Update Setup

If you have Setup 0.17.14 or earlier, [download the new EXE once](https://github.com/SpiritOfSunz/CLASSv1/releases/download/v0.17.15/CLASSv1-Setup.exe). Keep it in a writable folder. You can rename it. The `.sig` file on GitHub is for Setup to read automatically.

1. Open Setup. **Installer updates** shows your running installer version and date. On each launch, Setup asks GitHub for release information in the background. Click **Check for Updates** to refresh it. This request contains no game logs, install paths or player details.
2. Leave **Include prereleases** checked for playtest builds. Clear it for stable builds only. Setup remembers that preference for your Windows user. **View patch notes** opens the release on GitHub.
3. If a newer version is available, click **Update Installer** and confirm. Setup downloads the EXE and signature, verifies both the file and version, then replaces itself and reopens with your folder, role and edition selected. Your installed plugins, saves and keybinds stay unchanged.
4. To update the actual mod when needed, close V Rising or the dedicated server and choose **Update / Repair** with the existing installation type and edition.

If GitHub is unreachable, Setup still opens. You can export reports and uninstall offline. Installation may need to download dependencies. If the update is blocked, close extra copies of Setup and try a writable local folder. If the replacement cannot start, Setup attempts to restore the previous copy. If Windows also blocks restoration, keep the backup indicated by Setup and get a fresh copy from the [official releases](https://github.com/SpiritOfSunz/CLASSv1/releases).

The Windows EXE has no Authenticode certificate. Windows may show a warning on first download. For subsequent in-app updates, Setup verifies a detached RSA signature over the installer using a public key built into your current copy.

## Choose an edition

- **Retail version** is the default for a fresh install. CLASSv1 logging, performance sampling and diagnostic commands are compiled out. **Export Diagnostics** uses the existing game and BepInEx logs.
- **Dev installer** adds CLASSv1 gameplay events and client performance samples. A tester who joins your game can use **Join Only** with Dev to capture client performance.

Setup remembers the edition for each installation folder. An older installation managed by Setup starts on Dev to match its previous logging behavior. To switch, close the game or dedicated server, select the other edition and click **Switch to Retail** or **Switch to Dev**. Switching preserves settings, keybinds and saves. Existing logs stay on disk.

## First launch

New players assign **Harvest/Combat Mode**, **Secondary**, and weapon skills under **Bindings → Additional Abilities → Universal Layer**. Secondary uses RetroCamera action mode. On the first Host & Play launch, leave the connection screen open while the modded server prepares its files. Your world opens automatically when the server is ready. Later launches normally start faster because they reuse those files.

Open **Options → Action Camera**. **Camera Keybinds** comes first. Click a binding and press the replacement key. Escape cancels and Backspace clears it. Under **Camera Settings**, use **Enable Camera Mod** to turn the camera on or off. **Action Mode Crosshair** offers Off, Original, Dot, Plus, Open Cross, and Ring.

Both client modes include CLASSv1 client 0.17.12, RetroCamera 1.5.4, and Strafe Follow. Its setting is `Enabled` in `BepInEx/config/classv1.strafefollow.cfg`. Both hosting modes include CLASSv1 server 0.17.13 and VampireCommandFramework 0.11.0. Host & Play adds ServerLaunchFix 0.2.0. All three use BepInExPack V Rising 1.733.2. [BepInExPack](https://thunderstore.io/c/v-rising/p/BepInEx/BepInExPack_V_Rising/) · [RetroCamera](https://thunderstore.io/c/v-rising/p/zfolmt/RetroCamera/) · [VampireCommandFramework](https://thunderstore.io/c/v-rising/p/deca/VampireCommandFramework/) · [ServerLaunchFix](https://thunderstore.io/c/v-rising/p/Mythic/ServerLaunchFix/)

## Export a report with either edition

After playing, close V Rising and reopen CLASSv1 Setup **before launching the game again**. Check the installation type and game folder, click **Export Diagnostics**, and save the ZIP. Setup only reads the logs and saves the report locally. Review the ZIP before sharing it.

Setup 0.17.14 can export reports for earlier installations without reinstalling the mod. The report follows the installed edition. Selecting a different edition without installing it leaves the report unchanged.

Open `Summary.txt` for the game and plugin versions, available PC and graphics details, and log dates. Retail reports exclude CLASSv1 gameplay and timing events, including leftover events from previous Dev sessions.

Dev client reports include performance by mode and `FrameTiming.csv` when samples are available. For a comparison, stay in each mode with the game focused for at least eight seconds. A slow frame can come from anywhere in the game. The HUD and weapon visual timings cover just those parts of CLASSv1.

**Join Only** reads client logs. **Host & Play** also checks the private server logs. **Dedicated Server** reads server logs only. The ZIP includes selected events, error signatures and stack frames from the latest available logs. It excludes save files, configuration files, chat history and raw log files. Large logs are sampled at the beginning and end. The summary marks missing or locked files.

## CLASSv1 chat commands

The server checks the sender's V Rising admin status before granting test gear or running a prototype. This also applies to the host of a Private Game. A guest can use the regular bindings and HUD with ordinary player permissions.

| Admin command | Purpose |
|---|---|
| `.classkit [main weapon or all]` | Give yourself the three Iron weapons for a class. Defaults to Reaper. `all` gives the 14 main weapons. |
| `.beastkit` | Give yourself the Beastslayer (Greatsword) test kit of Greatsword, Longbow and Spear. |

The following prototype commands require a Dev server and an authenticated admin.

| Dev admin command | Purpose |
|---|---|
| `.classharvest <phase>` | Measure resource yield. Use `baseline` for Harvest, `block` for Combat, `mark` before a tree's final hit, and `off` to end the test. |
| `.classprimary [first]` | Request one prototype Slasher primary with the Iron Reaper. The optional boolean marks the initial press for logging. |
| `.classambush [true/false]` | Test Camouflage on Iron Reaper E and the follow-up ambush. |
| `.classjavelin [true/false]` | Test Javelin and its dash on Iron Reaper Q. |
| `.classsweep [true/false]` | Test Sweeping Strike on Iron Reaper E. |

On Dev, the three Iron Reaper test commands with optional boolean arguments default to `true` and take effect on the next equip. In either edition, players normally trigger the following commands through the client. Brackets indicate optional arguments.

| Player command | Purpose |
|---|---|
| `.classmode [status/combat/harvest] [includeUnlocks]` | Check or switch your mode. The optional boolean requests weapon-tier details for the HUD. |
| `.classskill <ability group ID>` | Use an unlocked additional skill in your active class. The client supplies the ID. |
| `.classstrike` | Use Elusive Strike. |
| `.classcamo` | Use Camouflage. |
| `.classcastjavelin` | Throw borrowed Javelin or recast it to dash. |
| `.classcastsweep` | Use Sweeping Strike. |
| `.classjavelinrecall` | Manually recall your planted Javelin. |
| `.classitem <status/put/take/use> <combatSlot> <packSlot> <itemID>` | Synchronize, move or use your own Combat bar items. The UI supplies the slot indices and item ID. |
| `.classhud [both] [twinblade]` | Synchronize extra-skill cooldowns. The client sends `true true` for all four. |
| `.classplates <IDs>` | Subscribe to class labels for visible players. The client sends comma-separated network IDs and prefixes an ID with `-` to unsubscribe. |

The four named skill shortcuts use the same class, unlock, cast-state and cooldown checks as `.classskill`. Dev hosts investigating weapon timing, resource drops, or consumable buffs can enable `[Diagnostics] TracePlaytests = true` in the server's `classv1.weaponprobe.cfg` and restart. A Dev server admin can also measure a single harvest test with `.classharvest`.

## Repair, change roles, or uninstall

Close the game or dedicated server and reopen the installer. Select the same folder. Choose **Update / Repair**, select a different role and choose **Change installation**, or choose **Uninstall**. Uninstall works offline. Setup preserves saves, player keybinds, manually installed files and externally modified settings. It keeps shared dependencies when other plugins are present. BepInEx can leave generated caches. Verified download archives can be reused from `%LOCALAPPDATA%/CLASSv1/Packages`.

Setup uses the .NET Framework supplied with modern Windows. The user installing the mod needs write access to the selected Steam library.

## Building and testing

Build the CLASSv1 client, server and Strafe Follow projects in both `Retail` and `Release` (Dev) configurations, then run `installer/Build.ps1` on Windows. It compiles a single x64 WinForms executable using the Windows .NET Framework compiler, embeds the project's plugins and credits, and pins third-party package bytes using `Dependencies.tsv`. The generated file catalog restricts the installed files to the intended paths.

Run `installer/tests/Run.ps1` for isolated installation, edition-switching, diagnostic export, repair, rollback, role-change, settings-preservation and uninstall checks against the built executable. Each test run creates its own directories under `prototype/.local`.
