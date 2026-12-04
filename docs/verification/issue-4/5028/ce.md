# Combat Extended availability on RimWorld 1.7.5028

Checked 2026-12-04 against the installed game at `C:\Program Files (x86)\Steam\steamapps\common\RimWorld` (`Version.txt`: `1.7.5028 rev893`).

## Result

An official Combat Extended development snapshot declaring RimWorld 1.7 support is available and isolated at `C:\Temp\CombatExtended-latest-20261204-isolated\CombatExtended`. It is a development build, not the installed Steam Workshop release. A preflight optics run loaded it successfully on RimWorld 1.7.5028; the three requested CE checks must still use the final Searchlight candidate MVID. See the [preflight record](ce-preflight-optics.txt).

The official [Development branch metadata](https://github.com/CombatExtended-Continued/CombatExtended/blob/Development/About/About.xml) identifies `CETeam.CombatExtended`, version `17.0`, and supported version `1.7`. The official [development instructions](https://github.com/CombatExtended-Continued/CombatExtended/blob/Development/README.md#development-version) warn that the repository's committed assembly is stale and direct users to the development snapshot, which is refreshed after Development-branch merges. The snapshot was downloaded from that linked [official snapshot URL](https://combatextended.lp-programming.com/CombatExtended-latest.zip) at 2026-12-04 13:03:55 +09:00.

Snapshot evidence:

- `About/About.xml`: name `Combat Extended`, author `CE Team`, package `CETeam.CombatExtended`, mod version `17.0`, supported version `1.7`.
- `Assemblies/CombatExtended.dll`: 1,431,552 bytes; SHA-256 `847663A78543D3D2D6B61E4744CB506FA5E48A7A45023B6DC5BE41F0FA630AC5`.
- Download archive: 26,433,499 bytes; SHA-256 `2F20D40BF70C459EF83B2DD9B5A4C85A193FA0C943C99EA0C45F1D6E6389BE04`.
- At capture, the upstream `Development` branch head was `1cb407136ed3be2d9653f340a99c0d3bbc2e9ce9` (commit date 2026-12-04 03:36:55 UTC). The preflight loader log reported `Combat Extended 17.0 (1cb407136ed3-dev)`, matching the branch-head prefix and identifying the staged binary's source commit.
- The snapshot's `LoadFolders.xml` has a `<v1.6>` group and no explicit `<v1.7>` group. The 1.7.5028 preflight nevertheless loaded CE v17.0 successfully from the official snapshot.

## Local copies checked

| Copy | Metadata and evidence | Assessment |
| --- | --- | --- |
| `C:\Program Files (x86)\Steam\steamapps\workshop\content\294100\2890901044` | Official [Workshop item](https://steamcommunity.com/sharedfiles/filedetails/?id=2890901044); local `About.xml` says `CETeam.CombatExtended`, version `16.7.4.0`, supported version `1.6`. Its assembly SHA-256 is `95A35F559E0385747FE631577C607058045FB36463A01D8578B7DFF4213FBCD6`. | Not a 1.7 candidate. Do not use for the 1.7.5028 CE fixture. |
| `C:\Temp\ce-ecf1f16` | Official upstream Git clone, remote `https://github.com/CombatExtended-Continued/CombatExtended.git`, detached at `ecf1f16dc9509073fe11952f4651b55a68fce0c9` (2026-11-23). Its `About.xml` says v17.0 / 1.7, but the committed `Assemblies/CombatExtended.dll` was last changed 2022-04-14; SHA-256 `613B5D9A4C66B05CAB606F0010BA8A1948A7957B9D004FCACE049D6AD3362E4A`. | Source port is official; this checkout's bundled DLL is stale and should not be loaded. Use the separately staged development snapshot. |

The Workshop item's local metadata was read directly from its installed folder; it does not establish that the live Workshop listing has been republished for 1.7. The official Workshop page is retained above as the upload identity.

## Final upload candidate checks

The final upload-only candidate was checked serially against this CE snapshot on RimWorld 1.7.5028 rev893. All three runs loaded Searchlight MVID `2a4ac36a-186d-427c-9542-ee7979f21963` from isolated source checkout `68f4423`, and CE reported mod version `17.0`.

| Check | Result | Archived result |
| --- | --- | --- |
| `Tests/Lighting/Run-Lighting.ps1 -Case ce -Mode precise` | Exit 0; `PASS fresh` and `PASS reload`; CE modVersion 17.0 in both phases. | [ce-precise.txt](upload-qa/ce-precise.txt), SHA-256 `7A645F9B77C95928D9DDBFCE15BD9B6ED46047403085E02B9B79A6CB103CFFA3` |
| `Tests/Lighting/Run-Lighting.ps1 -Case ce -PawnShadows` | Exit 0; `CE=True`; `PASS fresh`. | [ce-shadows.txt](upload-qa/ce-shadows.txt), SHA-256 `03BB4B10BDA4C611149D46FC1C6BC5582DE4DE7261608C1D0FCABE17A8B0EF28` |
| `Tests/Optics/Run-Optics.ps1` | Exit 0; `PASS; ticks=47741`; CE combat glow and lighting-shift queries ran with unaided and advanced-goggle shooters. | [ce-optics.txt](upload-qa/ce-optics.txt), SHA-256 `9E3274642F54D63D9D0025C844DA2B2BB833A5C81A51D1DFDC98DA185EF37622` |

The optics case was repeated on final MVID `2a4ac36a-186d-427c-9542-ee7979f21963`; the earlier preflight on MVID `30f80380-47d4-4efd-8a3a-4c2fe5f06e2e` is only preliminary evidence. The CE snapshot was staged in the isolated test mirror for these runs; no player configuration or installed `Mods` files were changed.

## Test handling

The snapshot remains under `C:\Temp`, outside the player's game `Mods` and configuration folders. It was exposed through a temporary junction in the issue-4 game mirror for the runs; the runner removed test junctions after each exit. The optics cases used separate temporary configuration and save-data profiles. No player configuration or installed mod files were changed. If a different final Searchlight MVID is selected, rerun the three checks against it.
