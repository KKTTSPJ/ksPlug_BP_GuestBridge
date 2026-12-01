# ksPlug_BP_GuestBridge

English / [日本語](README_ja.md)

A BepInEx plugin for Koikatsu Sunshine that applies **KKS_BetterPenetration (BP)** to the invited couples of **ksPlug / ksPlugVR** (by Katarsys), and adds a few touches for them: speed, voice, sound effects, skin effects and a per-position offset editor.
Without it, BP's penetration handling does not apply to the invited pairs, and the man's penis can stick out of the girl's belly or pass through her.

This is version 1.2.0 of a plugin first released by another author as 1.1.0 (see [Credits](#credits)).

- Games: `KoikatsuSunshine` / `KoikatsuSunshine_VR` (not CharaStudio)
- Requires: BepInEx 5, **KKS_BetterPenetration** (`animal42069.KKSbetterpenetration`), and ksPlug or ksPlugVR
- The plugin does not reference ksPlug's files. It finds ksPlug's types by name at run time (`ksPlug` in normal mode, `ksPlugVR` in VR), so it does not have to be rebuilt for every ksPlug version. If a type or method is missing, the related feature is turned off with a warning in the log; if ksPlug is not found at all, the plugin turns itself off.
- Tested in game: ksPlug 1.7.3 (normal: 2-person H and the standard 3-person mode with invited girls, with ksPlugPoseForce 0.1.6 loaded), ksPlugVR 1.7.3 (H, the pose offsets, the editor from the desktop window, pause)
- Checked without the game: the types and members the plugin needs are found in ksPlug 1.6.7 to 1.7.6 and ksPlugVR 1.7.3 to 1.7.6. Other ksPlug versions have not been run in the game.
- Version: 1.2.0

## What it does

- Applies BP to ksPlug's invited pairs (insertion, anal, and oral), including the penis length for oral so it does not pass through the throat.
- Changes how the invited pair behaves: random speed changes (weak, strong, spurt), a longer time until the finish (separate multipliers for insertion and service), random position changes, and chances to switch between insertion and service and to choose anal.
- Plays the official H voices for the invited girl by her personality and experience, and sound effects that follow the motion.
- Adds skin effects (blush, sweat, saliva, tears, cum) to the invited girl, and widens the vagina and anus with the insertion depth.
- **Pose offset editor** (F7): shifts the invited man and the penis per position (and per stage: weak, strong, spurt, idle, finish). The values are saved to `BepInEx\config\KsPlugBPGuestBridge_Offsets.txt`.
- **Pause** (F8): freezes the invited pair so you can adjust a position. If you pause during the finish, the finish goes on and the pair stops at the next position.
- The editor window is drawn on the desktop screen. In VR, look at the desktop window to adjust; the saved values are used in VR.

## Install

1. Install BepInEx 5, KKS_BetterPenetration and ksPlug (or ksPlugVR).
2. Copy `ksPlug_BP_GuestBridge.dll` from the [Releases](../../releases) ZIP to `BepInEx\plugins\ksPlug_BP_GuestBridge\`.
3. **Do not install the original `ksPlug_BP_GuestBridge.dll` (1.1.0) together with this one.** They have the same plugin ID.

## Settings

`BepInEx\config\custom.kks.ksplug.bp.guestbridge.cfg` (the keys are in Japanese; ConfigurationManager shows them).

| Section | What you can set |
|---|---|
| General | Skin effects on/off; vagina and anal opening boost; seconds to switch off the man's colliders at the start of insertion; sound effects on/off and volume |
| AI Behavior | Time-until-finish multipliers for insertion (2.0) and service (1.5); speed range and spurt speed; chance of anal (10%); chance to go from insertion to service (10%) and back (90%) |
| Mouth | Mouth opening, penis length scale for oral, lip-sync strength |
| Voice | Voice on/off, volume, interval, and the experience level used for lines (-1 = from the character) |
| Pose Offset Editor | Keys for the editor (F7) and the pause (F8) |
| Debug | Diagnostic log on/off (**off by default**) and its interval |

The diagnostic log (`[GuestDiag]`, `[PoseDiag]`) writes the state of the invited pair every 10 seconds. Turn it on only when you report a problem; it makes the log larger.

## Known limits

- Normal-mode and VR H scenes with ksPlug's invited characters. MMF and other modes were not tested.
- The voice categories were changed in 1.2.0 (see below). They were checked in the startup log only, not by ear.
- Only ksPlug 1.7.3 / ksPlugVR 1.7.3 have been run in the game.

## Changes from 1.1.0

- Fixed: the wait before the finish could be extended again and again, so the finish could take much longer than set (and the log grew very large when the diagnostic log was on).
- Fixed: pausing during the finish left the pair stuck; it did not move again after resuming.
- Fixed: the voice categories used pattern matches that collided with the personality number (for example personality 01), so some personalities got no insertion voices; service voices (`h_hh_*`) were not used either.
- Fixed: in VR the plugin did nothing in the H scene (it only looked for the normal-mode H scene).
- Fixed: in the 3-person mode the second girl of the main couple was treated as an invited girl, which made the editor window reset your changes every frame.
- Changed: ksPlug is no longer referenced at build time, and ksPlug and ksPlugVR are both optional dependencies. The plugin builds for .NET 4.6. It follows ksPlug's versions as far as it can without depending on a specific one; when what it needs is not found, it writes a warning to the log and turns off only the affected feature (or the plugin itself). It does not affect the game or other plugins, even in an environment without ksPlug or ksPlugVR.
- Changed: state is also cleared when an H scene starts.
- Added: the diagnostic log (off by default).

## Build

Place the `ksPlug_BP_GuestBridge` folder directly under the game folder and run its `build_and_deploy.ps1` (needs the .NET SDK).
The project references `..\..\BepInEx\core\` and `..\..\KoikatsuSunshine_Data\Managed\`. It does not reference ksPlug or BP. The DLL is copied to `..\Deploy\ksPlug_BP_GuestBridge\`.

## Credits

This plugin inherits `ksPlug_BP_GuestBridge` 1.1.0, created by [>>670](https://jbbs.shitaraba.net/bbs/read.cgi/computer/44914/1740199590/670) in the Koikatsu! MOD thread shelter on the Shitaraba Bulletin Board, and incorporates bug fixes, VR support, and other improvements. I have received the original plugin binaries and permission for analysis from 670 via [>>672](https://jbbs.shitaraba.net/bbs/read.cgi/computer/44914/1740199590/672). Thank you very much.

- <https://jbbs.shitaraba.net/bbs/read.cgi/computer/44914/1740199590/670>
- <https://jbbs.shitaraba.net/bbs/read.cgi/computer/44914/1740199590/672>

The plugin's name, ID, and functionality have been inherited directly from 670, and I have primarily focused on bug fixes and version updates.

## License

MIT ([LICENSE](LICENSE)). No warranty.
ksPlug, ksPlugVR and KKS_BetterPenetration are separate works by their authors and are not included here, and neither are the game files or BepInEx.
