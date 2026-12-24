# Diving

Swim under the sea in School of Dragons (SoDOff), on foot or on your dragon, as a BepInEx mod. Made to go with
[WaterShader](../WaterShader), which draws the sea's underside and the waves to ride.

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
- **The surface from below** (with WaterShader): the sky and sun through the rippling window overhead, the water mirrored
  outside it.
- **The camera passes through the surface**: orbit low from above and it goes under instead of pushing in at you;
  orbit up from below and it comes out. Your orbit and zoom carry on through diving and coming up.
- **Sound**: an underwater ambience loop; the game's sea and waterfall sounds go quiet and the rest is muffled. Splashes
  going in and coming out (three recordings, never the same twice running), and a small high one as the camera crosses
  the surface. None of it plays with the game's sound effects switched off.
- **A bigger seabed**: Berk's sand carries on past the game's square, with dunes, out to a drop-off about 175 m out
  that slopes down over 80 m to a deep floor. Divers aren't sent back to a respawn point below the game's depth limit.

**At the surface**, swimmers (and their dragons) ride WaterShader's waves.

## Settings (Mods tab)

Everything applies as you change it.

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

`dotnet build` (the game, Unity and BepInEx references come from `Directory.Build.props`), or `sod reload Diving` in
a running dev client, `sod restart` to install. The sounds are embedded in the DLL.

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
