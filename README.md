# Diving

Swim under the sea in School of Dragons (SoDOff), on foot or on your dragon, as a BepInEx mod. It works on its own;
with [WaterShader](https://github.com/owenpalmer/WaterShader) you also ride its waves and see the sky through the
surface from below (that last part needs a WaterShader newer than 0.1.1).

## Install

You need the SoDOff School of Dragons client on Windows (or Linux with Wine).

1. **BepInEx 5 (x86)**, if you don't have it yet: download `BepInEx_win_x86_5.4.23.x.zip` from
   [BepInEx's releases](https://github.com/BepInEx/BepInEx/releases) (the **x86** one: the game is 32-bit) and unzip it
   into the game's folder, the one with `DOMain.exe` in it. Start the game once and close it: BepInEx makes its
   folders (`BepInEx/plugins`, `BepInEx/config`).
   On Linux with Wine, also set the `winhttp` DLL override to "native, builtin" (`winecfg` → Libraries), or BepInEx
   won't load.
2. Download **`Diving-0.1.0.zip`** from this repository's [Releases](../../releases) and unzip it into the game's
   folder. It holds one file, `BepInEx/plugins/Diving/Diving.dll`.
3. Start the game. To check it loaded: `BepInEx/LogOutput.log` has `Loading [Diving 0.1.0]`.

**Uninstall**: delete `BepInEx/plugins/Diving/`. Its settings stay in `BepInEx/config/sodmods.diving.cfg`.

PC only (BepInEx doesn't run on the Android client).

## What it does

**On foot.** Swimming at the surface, **S** or **↓** dives you into the game's own underwater swimming (the one
Underwater Vanaheim uses: its animation, bubbles and buttons) anywhere in the sea. Under water it steers as the game
does: **W** tips you up, **S** down, **A/D** bank and turn, **Space** boosts, **Shift** brakes. Swim up into the surface
(or hold W there a moment) and you're back to swimming at the surface, carrying on forward at the speed you came up
with.

**On your dragon.**
- **S/↓** while swimming dives, the same way.
- **Flying into the sea fast and steep** (20 m/s and 30° nose down by default) plunges in. Anything slower lands the
  dragon swimming at the surface (where the game only skims or bounces off), keeping its speed and slowing quickly in
  the water.
- Under water the dragon swims (its swim animation), steered like flying but slow and with a lot of drag; **Space**
  boosts it. It never lands on the seabed.
- Reaching the surface fast and steep (6 m/s and 20° nose up, only with the boost) bursts out flying; slower, it swims on
  at the surface.
- Every change (take-off, landing, diving, coming up) is blended: the dragon's body carries on the way it was moving
  and settles, its bones ease from the pose on screen into the new animation, and the camera glides.

**Under water.**
- **Murk**: fog the colour of the sea, switched exactly at the wave surface (no frame of bare seabed while crossing it).
  Darker at night with a day/night mod ([DayNight](https://github.com/Vision009Crash/DayNight), or any that sets the
  shader global `_DayNight`, 0 day to 1 night).
- **No snow or rain under water**: the map's falling snow (Snoggletog Berk's) and rain are hidden while the camera is
  under, and back as it comes up.
- **The surface from below** (with a WaterShader newer than 0.1.1): the sky and sun through the rippling window overhead, the water mirrored
  outside it.
- **The camera passes through the surface**: orbit low from above and it goes under instead of pushing in at you;
  orbit up from below and it comes out. Your orbit and zoom carry on through diving and coming up.
- **Sound**: an underwater ambience loop; the game's sea and waterfall sounds go quiet and the rest is muffled. Splashes
  going in and coming out (three recordings, never the same twice running), and a small high one as the camera crosses
  the surface. None of it plays with the game's sound effects switched off.
- **A bigger seabed**: Berk's sand carries on past the game's square, with dunes, out to a drop-off about 175 m out
  that slopes down over 80 m to a deep floor. Divers aren't sent back to a respawn point below the game's depth limit.

**At the surface**, swimmers (and their dragons) ride WaterShader's waves.

## Settings

With [ModSettings](https://github.com/owenpalmer/ModSettings) they're in the Settings window's Mods tab and apply as
you change them; without it, edit `BepInEx/config/sodmods.diving.cfg` while the game is closed.

- **Under water**: swimming, dragon diving, camera through the surface, bigger seabed and underwater sound on/off;
  visibility, murk colour and how much darker the water gets at night.
- **Dragon**: dive angle and speed (S at the surface), plunge speed and angle, swim speed, boost speed and
  acceleration, water drag, glide on landing, burst-out speed and angle, take-off grace (how long after taking off it
  can touch the water without landing).
- **Swimming** (on foot): dive angle and speed, how long to hold W to come up.
- **Smoothing**: dragon glide, animation blend, camera glide speed, wave riding fade in and out, levelling out on
  surfacing. 0 on the glide or blend brings back the game's snap.
- **Sound**: ambience and splash volume.
- **Surface**: ride the waves.

## Building

`dotnet build -c Release -p:GameDir="<game folder>" -p:BepInExDir="<game folder>/BepInEx"` (the folder with
`DOMain.exe` in it) makes `bin/Release/Diving.dll`. The game, Unity and BepInEx are referenced in place, none of them
are in this repository; the sounds are embedded in the DLL. In the SoDOff modding workspace: `sod reload Diving` in a
running dev client, `sod restart` to install.

## Code

- `Plugin.cs`: the plugin, Mods-tab on/off, hot reload.
- `Mod/Diver.cs`: installs everything; per-frame hooks before and after the camera renders.
- `Mod/Dive.cs`: diving on foot (the game's underwater swim zone, made for the whole sea), surfacing.
- `Mod/DragonDive.cs`: the dragon in the water: diving, plunging, landing, boost and drag, bursting out.
- `Mod/Smooth.cs`: the dragon's transitions: the body's damped glide, the bone pose blend, the game's half-second
  animation cross-fade started at once instead.
- `Mod/CameraRig.cs`: the camera under water, its glide between states, passing through the surface.
- `Mod/Murk.cs`, `Mod/Sea.cs`: the fog under the waves; where the sea is and its wave height.
- `Mod/Bobbing.cs`: riding the waves.
- `Mod/Seabed.cs`: the bigger seabed.
- `Mod/Ambience.cs`, `Mod/Splash.cs`: sounds.
- `sounds/`: the recordings (CC0, credits in `sounds/README.md`).

## License

MIT (see `LICENSE`). The sounds are CC0.
