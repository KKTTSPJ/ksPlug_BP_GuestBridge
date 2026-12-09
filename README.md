# ksPlug_BP_GuestBridge

English / [日本語](README_ja.md)

A BepInEx plugin for Koikatsu Sunshine that applies **KKS_BetterPenetration (BP)** to the invited couples of **ksPlug / ksPlugVR** (by Katarsys), and adds a few touches for them: speed, voice, sound effects, skin effects and a per-position offset editor.
Without it, BP's penetration handling does not apply to the invited pairs, and the man's penis can stick out of the girl's belly or pass through her.

This is version 1.3.6 of a plugin first released by another author as 1.1.0 (see [Credits](#credits)).

- Games: `KoikatsuSunshine` / `KoikatsuSunshine_VR` (not CharaStudio)
- Requires: BepInEx 5, **KKS_BetterPenetration** (`animal42069.KKSbetterpenetration`), and ksPlug or ksPlugVR
- The plugin does not reference ksPlug's files. It finds ksPlug's types by name at run time (`ksPlug` in normal mode, `ksPlugVR` in VR), so it does not have to be rebuilt for every ksPlug version. If a type or method is missing, the related feature is turned off with a warning in the log; if ksPlug is not found at all, the plugin turns itself off.
- Tested in game: ksPlug 1.7.3 (normal: 2-person H and the standard 3-person mode with invited girls, with ksPlugPoseForce 0.1.6 loaded), ksPlugVR 1.7.3 (H, the pose offsets, the editor from the desktop window, pause)
- Checked without the game: the types and members the plugin needs are found in ksPlug 1.6.7 to 1.7.6 and ksPlugVR 1.7.3 to 1.7.6. Other ksPlug versions have not been run in the game.
- Version: 1.3.6. **The additions in 1.3.0 to 1.3.6 have not been run in the game yet** (see [Known limits](#known-limits)).
- If you use ksPlugPatcher_NRE's `DisableGuestDynamicBones`, use ksPlugPatcher_NRE 0.17.3 or later (earlier versions also stop the bones BP needs, and the penetration shape does not appear on invited girls).

## What it does

- Applies BP to ksPlug's invited pairs (insertion, anal, and oral), including the penis length for oral so it does not pass through the throat.
- Changes how the invited pair behaves: random speed changes (weak, strong, spurt), a longer time until the finish (separate multipliers for insertion and service), random position changes, and chances to switch between insertion and service and to choose anal.
- Plays the official H voices for the invited girl by her personality and experience, and sound effects that follow the motion.
- Adds skin effects (blush, sweat, saliva, tears, cum) to the invited girl, and widens the vagina and anus with the insertion depth. Since 1.3.1 the skin effect textures are also refreshed, so the values show up on screen.
- 3-person invited pairs (two girls and one man, `Piston3P` / `Service3P`) get the same handling as 2-person pairs: motion tracking, the longer finish, cum effects, and the random weak / strong switching (since 1.3.3 the hand and leg IK follows the switch).
- **Non-stop rotation** (off by default): after the finish the pair keeps going instead of standing still; the girls are swapped, or the group moves between 3P and 2P (with the spare girl masturbating nearby, in a random masturbation pose).
- **MMF** (two men and one girl): cum effect at the finish, and an optional random change among the MMF positions (off by default).
- On a desk, chair or wall (the invited girl is bound to the main character's position), the switching between insertion and service stays inside that category; if the category has no oral service position, the pair stays in insertion.
- Optional: stop the invited man's testicle bones (off by default).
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
| General | Skin effects on/off; refresh the skin effect textures (on); vagina and anal opening boost; seconds to switch off the man's colliders at the start of insertion; sound effects on/off and volume |
| AI Behavior | Time-until-finish multipliers for insertion (2.0) and service (1.5); speed range and spurt speed; chance of anal (10%); chance to go from insertion to service (10%) and back (90%); random weak/strong switching in 3P (on); random MMF position change (off); include desk / chair (/ wall) positions in the random position choice of insertion (off by default); show simple chair / desk props for those positions (on, but only when the previous setting is on) |
| Buddy Rotation | Non-stop rotation on/off (**off by default**); chance to keep or return to 3P (75%); chance to swap the girls (60%) |
| Physics | Stop the invited man's testicle bones (off by default) |
| Mouth | Mouth opening, penis length scale for oral, lip-sync strength |
| Voice | Voice on/off, volume, interval, and the experience level used for lines (-1 = from the character) |
| Pose Offset Editor | Keys for the editor (F7) and the pause (F8) |
| Debug | Diagnostic log on/off (**off by default**) and its interval |
| Compatibility | `DisableTrackingCamera`: switch off KKS_TrackingCamera as versions up to 1.3.5 did (off by default) |

The diagnostic log (`[GuestDiag]`, `[PoseDiag]`) writes the state of the invited pair every 10 seconds. Turn it on only when you report a problem; it makes the log larger.

## Known limits

- Normal-mode and VR H scenes with ksPlug's invited characters.
- **Not run in the game yet (1.3.0 to 1.3.6):** the desk / chair positions in the random choice, the simple chair / desk props and their F7 adjustment window, 3-person pairs, non-stop rotation, MMF, the Bind (desk / chair / wall) handling, the 3P weak / strong switching with IK, the mouth fixes (1.3.2 and 1.3.6), the KKS_TrackingCamera split screen together with this plugin, the random masturbation pose, and VR for these. Report problems with the diagnostic log (Debug) on.
- In the 3P position `3P_Lay_DblCowgirl_1`, the switching of weak / strong can pull the girls' hands if something goes wrong; turn off the 3P setting in AI Behavior then.
- The voice categories were changed in 1.2.0 (see below). They were checked in the startup log only, not by ear.
- Only ksPlug 1.7.3 / ksPlugVR 1.7.3 have been run in the game.

## Changes in 1.3.x

- 1.3.6: Fixed the main heroine (or another girl of the main couple) losing her lip sync. The plugin fixed the mouth opening of every girl that it did not recognise as the main couple, and the main heroine could fall into that group (for example while the H scene was still loading). Now it changes the mouth and plays guest voices only for girls that are confirmed as invited guests (in a pair or a guest action), waits until the H scene has registered its girls, and on release gives the mouth back to the game's current values. With the diagnostic log (Debug) on, `[Mouth]` lines show when and why a mouth is taken over or released. The plugin no longer switches off KKS_TrackingCamera (the split screen of KKS_FreeHAutoPlay). Earlier versions did this silently; the new setting `[Compatibility] DisableTrackingCamera` (off by default) brings the old behaviour back.
- 1.3.5: The props window of the F7 editor no longer covers the editor window (it opens to its right), and the game camera is stopped while the mouse is over it (it was only stopped over the editor window). Both window positions are saved to the settings when you drop the window (`[Pose Offset Editor]` "window position (saved automatically)"; empty = default). In 3P positions whose name has `sw` (the girl who is penetrated is the second girl), the plugin now treats the second girl as the penetrated one for speed and weak / strong switching, and drops the old registration of the previous girl when the pair changes. This is a guess from reading the code; the diagnostic log (Debug) now prints a `[3P]` line at the diagnostic log interval and when the leader changes.
- 1.3.4: New setting `[AI Behavior]` "include desk / chair positions in the random position choice" (Off / SitDesk / SitDeskWall, default Off). When on, the random choice of insertion for a pair that is not bound to furniture also takes ksPlug's desk, chair (and wall) positions (toilet positions are left out; pairs bound to a desk or chair are not touched). When a pair is in a chair or desk position without furniture, simple chair / desk props (no colliders) are shown at her feet (setting on by default, active only when the first setting is on). While the F7 window is open, a second window adjusts the props per position (left-right, height, front-back, rotation) and saves them to `BepInEx/config/KsPlugBPGuestBridge_PropOffsets.txt`. The idea comes from a version modified by the original author; this is a separate implementation. Left out for now: opening the positions for service and 3P, and copying furniture from the map.
- 1.3.3: Non-stop rotation picks the new position once (it used to step through up to four positions). On a desk, chair or wall, switching between insertion and service keeps the category (it used to leave it and could float). The 3P weak / strong switching is back, with the IK following it.
- 1.3.2: The mouth of an invited girl no longer stays closed after she joins the main couple (the plugin used to leave the mouth opening fixed at 0). Lip sync works during the idle wait. The spare girl in non-stop rotation masturbates in any pose (standing, crouching, dildo), not only standing. In 3P the second girl follows the speed of the pair (she had a speed of her own, which stretched the IK).
- 1.3.1: Random position change for MMF (off by default), cum effect for MMF, the skin effect texture refresh, and a re-check that moves the spare girl away when she is too close to someone.
- 1.3.0: Handling of 3-person invited pairs, non-stop rotation (off by default), and the option to stop the testicle bones (off by default).

## Changes from 1.1.0 (1.2.0)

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
