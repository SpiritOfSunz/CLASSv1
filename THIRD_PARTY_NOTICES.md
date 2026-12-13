# CLASSv1 third-party notices and source provenance

SpiritOfSunz releases the original CLASSv1 code starting with v0.17.12 under AGPL-3.0-only. The license text, source links and build instructions are available in [LICENSE](LICENSE), [NOTICE](NOTICE) and [BUILDING.md](BUILDING.md). Earlier releases retain their original terms.

## Included in CLASSv1 Setup

Both editions include the CLASSv1 plugins for the selected role. The client embeds four CC0 images from [Kenney's Crosshair Pack 1.1](https://kenney.nl/assets/crosshair-pack). The dot, plus, open cross and ring are under [prototype/client/Crosshairs](prototype/client/Crosshairs) with [Kenney's original notice](prototype/client/Crosshairs/Kenney-LICENSE.txt).

## Separate downloads

[Dependencies.tsv](installer/Dependencies.tsv) lists the exact Thunderstore packages and their SHA-256 hashes. Setup embeds a file catalog and retrieves the appropriate packages separately. Their authors retain their rights. Check the upstream terms before redistributing a combined installation or using it commercially.

| Package | Installed for | Source and terms |
| --- | --- | --- |
| [BepInExPack V Rising 1.733.2](https://thunderstore.io/c/v-rising/p/BepInEx/BepInExPack_V_Rising/) | Every role | BepInEx team and contributors. The pack includes components with their own terms, including HarmonyX and Il2CppInterop. See the [runtime credits](prototype/CREDITS.md#runtime-credits) for upstream license and patch links. |
| [RetroCamera 1.5.4](https://thunderstore.io/c/v-rising/p/zfolmt/RetroCamera/) | Host & Play and Join Only | zfolmt and contributors. The [upstream credits](https://github.com/mfoltz/RetroCamera/blob/457a4cd59fcfe62bc1108060fa57839097c6cb89/README.md#credits) distinguish CC BY-NC 4.0 contributions from MIT portions. The CLASSv1 client integrates with the installed plugin. The noncommercial terms still apply to the covered camera work. |
| [VampireCommandFramework 0.11.0](https://thunderstore.io/c/v-rising/p/deca/VampireCommandFramework/) | Host & Play and Dedicated Server | Copyright (c) 2022 deca. [MIT license](https://github.com/decaprime/VampireCommandFramework/blob/49faa2ed38b7c35e0a05ce0a7f973261c7d58620/LICENSE). |
| [ServerLaunchFix 0.2.0](https://thunderstore.io/c/v-rising/p/Mythic/ServerLaunchFix/) | Host & Play | Mythic. No separate reuse grant was identified in the checked package. Setup fetches the published plugin. This project grants no rights to copy its source or redistribute its DLL. |

Stunlock Studios owns V Rising. Players supply the game, game data and generated interop assemblies locally. These files are excluded from the release.

## Development references

[Project credits](prototype/CREDITS.md#development-references) identify the reference repositories, authors, revisions, license links and the purpose of each reference. The development checkouts, including Bloodcraft and Eclipse, are outside the release. Research references do not receive the CLASSv1 license. Code comparison can identify similarities for review but cannot establish ownership or legal compatibility.
