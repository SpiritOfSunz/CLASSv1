# CLASSv1 Windows installer

Download [CLASSv1-Setup.exe](https://github.com/SpiritOfSunz/CLASSv1/releases/download/v0.17.10/CLASSv1-Setup.exe), close V Rising, and select the installation type. Setup detects Steam libraries. Use **Browse** to select a custom location or a SteamCMD dedicated server. First installation needs internet access. Setup downloads the tested dependencies from Thunderstore and verifies their SHA-256 checksums.

| Installation type | Location | After installation |
| --- | --- | --- |
| **Host & Play** | Folder containing `VRising.exe` | Click **Play** in Steam. Choose **Private Game** or **Load Game**. Leave **LAN Server** unchecked for internet invites. This installation can also join other worlds. |
| **Join Only** | Folder containing `VRising.exe` | Click **Play** in Steam, then accept an invite or join the host. |
| **Dedicated Server** | Folder containing `VRisingServer.exe` | Start the Windows dedicated server as usual. A rental provider must support Windows executable access to run this installer on its server. |

New players assign **Harvest/Combat Mode**, **Secondary**, and weapon skills under **Bindings → Additional Abilities → Universal Layer**. Secondary uses RetroCamera action mode. On the first Host & Play launch, leave the connection screen open while the modded server prepares its files. Your world opens automatically when the server is ready. Later launches normally start faster because they reuse those files.

Open **Options → Action Camera**. **Camera Keybinds** comes first. Click a binding and press the replacement key. Escape cancels and Backspace clears it. Under **Camera Settings**, use **Enable Camera Mod** to turn the camera on or off. **Action Mode Crosshair** offers Off, Original, Dot, Plus, Open Cross, and Ring.

Both client modes include CLASSv1 client 0.17.7, RetroCamera 1.5.4, and Strafe Follow. Its setting is `Enabled` in `BepInEx/config/classv1.strafefollow.cfg`. Both hosting modes include CLASSv1 server 0.17.10 and VampireCommandFramework 0.11.0. Host & Play adds ServerLaunchFix 0.2.0. All three use BepInExPack V Rising 1.733.2. [BepInExPack](https://thunderstore.io/c/v-rising/p/BepInEx/BepInExPack_V_Rising/) · [RetroCamera](https://thunderstore.io/c/v-rising/p/zfolmt/RetroCamera/) · [VampireCommandFramework](https://thunderstore.io/c/v-rising/p/deca/VampireCommandFramework/) · [ServerLaunchFix](https://thunderstore.io/c/v-rising/p/Mythic/ServerLaunchFix/)

## CLASSv1 chat commands

The server checks the sender's V Rising admin status before granting test gear or running a prototype. This also applies to the host of a Private Game. A guest can use the regular bindings and HUD with ordinary player permissions.

| Admin command | Purpose |
|---|---|
| `.classkit [main weapon or all]` | Give yourself the three Iron weapons for a class. Defaults to Reaper. `all` gives the 14 main weapons. |
| `.beastkit` | Give yourself the Beastslayer (Greatsword) test kit of Greatsword, Longbow and Spear. |
| `.classharvest <phase>` | Measure resource yield. Use `baseline` for Harvest, `block` for Combat, `mark` before a tree's final hit, and `off` to end the test. |
| `.classprimary [first]` | Request one prototype Slasher primary with the Iron Reaper. The optional boolean marks the initial press for logging. |
| `.classambush [true/false]` | Test Camouflage on Iron Reaper E and the follow-up ambush. |
| `.classjavelin [true/false]` | Test Javelin and its dash on Iron Reaper Q. |
| `.classsweep [true/false]` | Test Sweeping Strike on Iron Reaper E. |

The three Iron Reaper slot overrides default to `true` and take effect on the next equip. Players normally trigger the following commands through the client. Brackets indicate optional arguments.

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

The four named skill shortcuts use the same class, unlock, cast-state and cooldown checks as `.classskill`. Hosts investigating weapon timing, resource drops, or consumable buffs can enable `[Diagnostics] TracePlaytests = true` in the server's `classv1.weaponprobe.cfg` and restart. An admin can also measure a single harvest test with `.classharvest`.

## Repair, change roles, or uninstall

Close the game or dedicated server and reopen the installer. Select the same folder. Choose **Update / Repair**, select a different role and choose **Change installation**, or choose **Uninstall**. Uninstall works offline. Setup preserves saves, player keybinds, manually installed files and externally modified settings. It keeps shared dependencies when other plugins are present. BepInEx can leave generated caches. Verified download archives can be reused from `%LOCALAPPDATA%/CLASSv1/Packages`.

This build is unsigned. It uses the .NET Framework supplied with modern Windows. The user installing the mod needs write access to the selected Steam library.

## Building and testing

Build the release CLASSv1 client, server, and Strafe Follow projects, then run `installer/Build.ps1` on Windows. It compiles a single x64 WinForms executable using the Windows .NET Framework compiler, embeds the project's plugins and credits, and pins third-party package bytes using `Dependencies.tsv`. The generated file catalog restricts the installed files to the intended paths.

Run `installer/tests/Run.ps1` for isolated installation, repair, rollback, role-change, settings-preservation and uninstall checks against the built executable. Each test run creates its own directories under `prototype/.local`.
