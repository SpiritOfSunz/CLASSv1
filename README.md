# CLASSv1 for V Rising

Turn your equipped weapon into one of 14 classes. Gather with any weapon in Harvest Mode, then switch to Combat Mode to lock in your class. Each class combines three weapon families and unlocks abilities as the equipped weapon progresses.

**[Download CLASSv1 Setup v0.17.15](https://github.com/SpiritOfSunz/CLASSv1/releases/download/v0.17.15/CLASSv1-Setup.exe)** · [Release notes](https://github.com/SpiritOfSunz/CLASSv1/releases/tag/v0.17.15) · [Installation and uninstall guide](installer/README.md)

**New in Setup 0.17.15** — Download the EXE once. Future installers can check GitHub, show the release date and patch notes, and [update themselves in place](installer/README.md#update-setup) after you confirm. Setup downloads the signature file automatically. The game plugins are unchanged from Setup 0.17.14.

**Hosts and dedicated servers** should update to server 0.17.13 to keep harvested materials out of the Combat bar. Full backpacks leave the excess on the ground. Existing Combat stacks stay in place. Right-click a stack in the inventory window to return it to the backpack. Players already using the 0.17.12 client can keep it.

One Windows installer offers two editions for every role. **Retail version** is the default for fresh installs and exports a basic report from existing logs with CLASSv1 logging off. **Dev installer** adds performance logging and gameplay events. Earlier installations managed by Setup start on Dev. Reopen Setup to switch editions without losing keybinds or saves.

For FPS measurements, install Dev before playing. Close the game and click **Export Diagnostics** in Setup before the next launch. Review the ZIP before sharing it privately. Setup sends nothing automatically. [Report contents and instructions](installer/README.md#export-a-report-with-either-edition)

## Play with friends

Close V Rising, open `CLASSv1-Setup.exe`, and choose a role. The installer detects Steam libraries and downloads and verifies the dependencies for that role. You need internet access for the first installation.

| Where you’re installing | Select | What to do next |
| --- | --- | --- |
| Your Windows PC for solo play or hosting friends | **Host & Play** | Launch V Rising through Steam. Create or load a Private Game. For internet invites, leave **LAN Server** unchecked and invite friends after entering the world. |
| A friend’s Windows PC | **Join Only** | Launch V Rising through Steam and accept the invite or connect to the modded server. |
| A Windows dedicated server | **Dedicated Server** | Select the folder containing `VRisingServer.exe`, then start the server as usual. Players use the client installer on their own PCs. |

On first launch, open **Bindings → Additional Abilities → Universal Layer**. Assign **Harvest/Combat Mode**, **Secondary**, and the additional weapon skills. The new bindings start empty. Enable RetroCamera action mode for Secondary. You can copy your universal bindings to every class or edit a class profile separately.

Leave the first Host & Play connection screen open while the modded server prepares its files. Your world opens automatically when the server is ready. Later launches normally start faster because they reuse those files. To change roles, repair, or uninstall, close the game and reopen the same installer.

## How combat works

- **Harvest Mode** lets you switch weapons, gather resources, use your primary attack, travel skill, and first spell. Weapon skills, the second spell and the ultimate are disabled.
- **Combat Mode** locks in the class of the equipped main weapon. You keep its primary attack and native weapon skills, gain a second primary attack and four additional weapon skills, and use a dedicated eight-slot item bar. Resource nodes give no harvest yield from your combat hits or finishing blows.
- Switching modes has a three-second cooldown. Combat class labels identify players by class and main weapon.
- The equipped main weapon’s native unlocks govern your class skills. Standard progression unlocks the first skill of each family at Copper and the second at Iron. Secondary is the primary attack of the second weapon in the table.
- **Javelin** retains its automatic return and dash recast. Classes with Twinblade can also bind **Javelin Recall** to trigger the return early.

The eight Combat slots follow server rules for death drops, waygates and restricted items. Drop All Items includes eligible stacks from the Combat row. In Combat Mode, the equipped class weapon stays in hand when using that button. In a private-world playtest, dying in Combat Mode returned the player to Harvest Mode.

## Class roster

Weapon Skills 3 and 4 come from the secondary weapon. Weapon Skills 5 and 6 come from the third weapon.

| Class (main weapon) | Secondary weapon | Third weapon |
| --- | --- | --- |
| Blade Dancer (Sword) | Twinblade | Greatsword |
| Raider (Axes) | Claws | Pistols |
| Siegebreaker (Mace) | Axes | Greatsword |
| Harpooner (Spear) | Daggers | Axes |
| Grave Warden (Reaper) | Slashers | Twinblade |
| Beastslayer (Greatsword) | Longbow | Spear |
| Jailer (Whip) | Daggers | Reaper |
| Assassin (Slashers) | Daggers | Sword |
| Bloodhound (Claws) | Spear | Sword |
| Pit Fighter (Twinblade) | Whip | Spear |
| Arbalist (Crossbow) | Mace | Whip |
| Marksman (Longbow) | Crossbow | Pistols |
| Skirmisher (Daggers) | Longbow | Twinblade |
| Outlaw (Pistols) | Slashers | Whip |

## Playtest status

Version 0.17.15 is a Windows prerelease. The server requires administrator privileges for equipment grants and Dev prototype commands. Players can use class abilities, inventory and HUD controls with ordinary permissions. Setup checks a signed update before replacing itself. The initial EXE has no Windows Authenticode certificate.

Automated checks cover both editions and all three installer roles. The harvest fix was tested on an isolated server with two simulated players and in a follow-up private game. A live two-player retest of this fix is still pending. Report issues with the install role, class, weapon tier, and what happened. [Issue tracker](https://github.com/SpiritOfSunz/CLASSv1/issues)

## Development and credits

The client handles controls, HUD and weapon presentation. The server enforces class and harvest rules. Shared source defines the roster, loadouts, mode state and cooldown data. [Build instructions](BUILDING.md) · [Class definitions](prototype/shared/ClassRoster.cs)

SpiritOfSunz designed the classes and directed playtests. OpenAI Codex assisted with implementation and testing. Stunlock Studios created V Rising. The installer obtains BepInExPack from the BepInEx team, RetroCamera from zfolmt, VampireCommandFramework from deca, and ServerLaunchFix from Mythic. The credits identify the upstream mods consulted and their licenses. [Project credits and references](prototype/CREDITS.md) · [Dependency versions and checksums](installer/Dependencies.tsv)

Starting with v0.17.12, the original CLASSv1 code and installer are available under the **GNU Affero General Public License version 3 only (AGPL-3.0-only)**. Earlier versions retain their original terms. Third-party software and assets keep their own terms, including the noncommercial conditions on portions of RetroCamera. [License](LICENSE) · [Source and notice](NOTICE) · [Third-party notices](THIRD_PARTY_NOTICES.md)
