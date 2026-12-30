# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this project is

Soledad is a Unity project (Editor `6000.3.15f1`, HDRP) for one piece in two forms: a fulldome short film
(also exported in 16:9) and a 45 min live performance where Gamgie speaks the text and plays the visuals live over
recorded music. Everything is driven from Chataigne over OSCQuery. The film is edited in DaVinci Resolve, with some
effects added in TouchDesigner. Everything in this repo is written in English.

The visual engine is **Oxipital**, installed as two packages by git URL and tag (`Packages/manifest.json`):
`com.gamgie.oxipital.core` and `com.gamgie.oxipital.camera` from
[Oxipital-Packages](https://github.com/Gamgie/Oxipital-Packages). Their architecture and packaging rules are in that
repository's `CLAUDE.md`. Engine features (anything generic, such as a light ballet or a render type blend) are
developed in [Oxipital-Engine](https://github.com/Gamgie/Oxipital-Engine), released with a new tag, then picked up
here by changing `#vX.Y.Z` in the manifest. Never edit the package copies under `Library/PackageCache`.

Soledad is the first show project built this way: it must never depend on Oxipital-Engine's `Assets`.

## The show: five acts

| # | Scene | Act |
|---|---|---|
| 1 | `Assets/Scenes/Acts/Act1_BeyondTheVeil.unity` | Beyond the Veil: screens, smoke, a Tron-like digital world |
| 2 | `Assets/Scenes/Acts/Act2_Flythrough.unity` | Flythrough: a bird's flight over the desert, mountains on the horizon, then the Bogotá valley |
| 3 | `Assets/Scenes/Acts/Act3_Abyss.unity` | Abyss: lit particles, noise architectures, volumetric light, flocking |
| 4 | `Assets/Scenes/Acts/Act4_SeeThrough.unity` | See Through: the tree, insects, the invisible links |
| 5 | `Assets/Scenes/Acts/Act5_MementoMori.unity` | Memento Mori: Earth from the Moon, light ballet, gold and violet finale |

The moodboard, intentions and text of each act are in Notion (Art > Soledad > Création > Moodboard).

## Scene architecture

- The main scene (called Soledad_Main in this file and in the code) comes in two versions, so neither carries what
  only the other needs: `Assets/Scenes/Soledad_Main_Film.unity` for the film (the `Film` object and its Timelines,
  Recorder) and `Soledad_Main_Performance.unity` for the live show (to come, without the film setup). The film one
  kept the GUID of the former `Soledad_Main.unity`. One of them is always loaded and is the active scene. It holds
  everything permanent:
  - `Root Scene`: the object OSCQuery exposes (`OSCQuery.rootObject`), so Chataigne addresses start under it, as in
    Oxipital-Engine (the Chataigne module looks for a top-level `ballet`). It contains `Cameras` (Oxipital Camera
    prefab), `Ballet` (Oxipital Core prefab), `Show` (`ShowController`), `Sun`, `Sky and Fog Volume`, `Take Recorder`
    (see Takes, film scene only), and the loaded acts.
  - `OSCQuery`: server `Unity-Oxipital` on port 8999, same filters as Oxipital-Engine plus the `Animator` component
    excluded (the Timeline Animators on `Show` and the camera objects: nothing to drive from Chataigne, and reading
    their properties logged warnings on every tree rebuild).
  - **Dome** (2026-12-23): Oxipital's `CameraProjection` on `Cameras/Main Camera` (Camera package 1.8.0) renders the
    fulldome; the former `Dome Creator` rig (pfc dome-tools) is removed and `CameraController.isFullDome` stays off.
    `Film.format` = Dome switches its mode in Play to the shown act's `Film.domeProjections` (Flat puts it back to
    Standard, the 16:9 main camera); written only when the wanted mode changes, so a mode set by hand or from Chataigne
    stays until the act or format changes. **Dome180** (Acts 1 to 4) = a
    true fisheye made of five renders; **DomeWarp** (Act 5) = one render warped: only the central 118 degrees, enlarged
    1.4 to 1.6 times, the outer 31 degrees all round are lost. Screen effects are worked out per render, so with Dome180
    their borders can show; `DomeOutput` deals with two of them (2026-12-24): **exposure** (Act 2's is automatic): the
    front render's exposure texture is copied over the other renders' at the end of each frame, so all five use one;
    **bloom** of a strong light (Act 4's sun drew the pale outline of its render, "white rectangle"; Act 2's sun too):
    `Film.domeBloom` off for an act (2 and 4) turns the renders' own bloom off and `DomeOutput` draws one bloom on the
    finished dome image (`Hidden/Soledad/DomeBloom`, `Assets/Shared/Shaders`; `bloomIntensity` per act, threshold,
    scatter; not identical to the 16:9 bloom: the image is already tonemapped, only near white glows). Lens flares are
    not handled: in Act 5 Dome180 cuts them at the borders, DomeWarp keeps them whole but crops the Earth and loses the
    Moon. Size 4096, faces 2048, `warpHeight` 0.6 matches the old rig, set on the component.
    **`domeTilt` per act** (2026-12-27, Gamgie): 40 in Acts 1 to 4, 60 in Act 5, keyed by a `Dome Tilt` track in each
    Timeline's `Camera Dome` group (bound to an Animator on `Main Camera`); change it there, the Timeline overrides the
    component. With no Timeline playing (live show) the component's own value (40) applies to every act.
    `DomeOutput` (on `Film`) copies the image into `Assets/Textures/Dome Output Texture` (what the Dome Recorder tracks
    record) in the same frame and shows it in the Game view through a hidden camera, one frame late (drawn upside down
    into the screen, as HDRP does). `ScreenCapture` crops it wrongly: read the output texture instead.
- Each act is its own scene with **one root object named like the scene, carrying an `Act` component**. Only
  environment content goes there (meshes, terrain, point clouds, lights, local Volumes, act-specific scripts).
- `ShowController` (`Assets/Scripts/Show`): OSCQuery only sees `Root Scene`, so an act scene is loaded additively,
  its root is moved under `Root Scene` in the main scene, and the emptied act scene is unloaded at once. Setting
  `act` (1 to 5, 0 = none; also `NextAct()` / `PreviousAct()`) crossfades `Act.weight` over `transitionDuration`,
  keeps only the shown act and the next one (preloaded, inactive), and destroys the others. After a crossfade the
  previous act is deactivated (its meshes and particles do not fade with the weight). Loaded act roots are
  added to OSCQuery's excluded objects (`hideActsFromOSCQuery`, on by default; OSCQuery's object filter must stay in
  Exclude mode), so the Chataigne tree is the same whichever act is loaded and a resync rebuilds it identically.
  Act parameters are reached through the generated controllers on `Show` (below).
- **Act parameters for Chataigne and Timeline**: act objects come and go, so their addresses are not stable. Mark
  the act script members to drive with `[Animate]` (`Assets/Scripts/Show/AnimateAttribute.cs`; public fields of
  type float, int, bool, enum, Color, Vector3, and parameterless public methods; `[Animate("fixedName")]` keeps the
  address when the field is renamed). After each compile, `ActControllerGenerator` (`Assets/Scripts/Show/Editor`,
  also menu `Soledad > Generate Act Controllers`) writes `Assets/Scripts/Show/Generated/ActNController.cs` for each
  `Assets/Acts/ActN_Name/` folder: flat fields `Type_field` (same default, Range or PowerRange, Tooltip) and
  forwarding methods. `[PowerRange(min, max, power)]` (`Assets/Scripts/Show`) is a slider with a curved response
  (value = min + range x t^power) for values whose useful part is tiny, e.g. Act 1 `randomDensity` (power 4); the
  field still stores the real value.
  Never edit them by hand. The generator adds missing controllers to `Show` (Soledad_Main must be open, then save
  it) and copies new fields' values from the act scene when it is open (`Soledad > Pull Act Controller Values From
  Open Acts` copies all of them). In Play mode the controller (`ActController`) is the source of truth: it binds
  to its act root under `Root Scene` once loaded, pushes its values every frame (also while the act is preloaded),
  and drops the references when the act is destroyed. So drive and record (Timeline) `Show/ActNController`, not the
  act objects: values set on the act itself are overwritten. In edit mode (`[ExecuteAlways]`, to build a Timeline
  without Play) it binds to the act scene opened next to Soledad_Main and, on every editor update, pushes only the
  values that changed on the controller (Timeline preview, inspector; generated `PushChanged`, last values in
  `_last_*`): a value set on the act itself stays until the controller's own value changes. Timeline preview restores
  the controller when it stops, which pushes the restored values to the act too. One component of each type per act is driven. If an
  `[Animate]` field is renamed or removed, the generated code stops compiling, the generator writes a stub and the
  next compile restores it; the controller value of a renamed field is lost unless it had a fixed name.
- `Act.weight` scales every Volume under the act, so two acts blend during a transition. Act-specific scripts read it
  to fade their own content.
- Forces: the Ballet feeds its force groups only to the Orb Groups of its own `Orb Groups` manager, so `Act` forwards
  the same buffers (by name, `Force Group N`) to every Orb Group under the act in Play mode (`linkForces`, on): act
  particles answer the Chataigne force groups, each scaled by its own `forceWeight`. An act can also hold its **own
  Force Groups** (`actForces`, on): Core's `Force Group` prefab instances anywhere under the act, named after the VFX
  slot they fill (`Force Group 1` to `4`, the OrbVFX has four), saved in the act scene so they are the same at every
  Play and out of Chataigne's reach (acts are hidden from OSCQuery). They feed the act's Orb Groups only and take the
  slot of their name: the Ballet's force group of that name is then not forwarded (checked in Play: the Ballet's
  Force Group 1 pushing hard left Act 3's orb untouched, its Force Group 3 reached it).
  **Which slots reach which Orb Group** (`ActForceMask`, `Assets/Scripts/Show`, 2026-11-29): on an Orb Group under an
  act, four switches `forceGroup1` to `4`; a slot that is off gets an empty force buffer from `Act` instead (64 floats
  at 0: dancer count 0, every intensity 0), so that force (act or Ballet) does not touch those particles. Without the
  component the group gets every slot; `forceWeight` still scales the slots it gets. Read live in Play mode. A
  stopgap: it relies on the force buffer's layout; the clean version is a weight per force slot on Oxipital's
  `OrbGroup` (multiplied into each slot's `globalMultiplier` in OrbVFX), to add in Oxipital-Engine.
- **Keep Play Values** (`Assets/Scripts/Show/Editor/ActPlayValues.cs`, button of the `Act` inspector in Play mode):
  Oxipital groups only run in Play mode, so the act's own Orb, Force and Light Groups are tuned there, and Unity drops
  Play mode changes. A marked act has those groups read when Play stops (each group's Oxipital components, dance
  patterns included, and its local Transform) and written back into the act scene (undoable; save the scene). Only
  the fields shown in the Inspector are written: runtime state (`HideInInspector`, e.g. `infiniteCount`) keeps the
  scene's value. If the act scene was not open next to Soledad_Main, it is opened additively for that.
- The Sun of Soledad_Main is lit by the acts through `SunControl` (`Assets/Scripts/Show`): an act script implements
  `ISunDriver` (`DrivesSun` = its `overrideSun`, `DriveSun(sun, data)` sets what it wants), calls `Register` /
  `Unregister` in OnEnable / OnDisable and `Drive(this)` every frame. Act scripts never keep the Sun's own values:
  `SunControl` takes them once, when the first driver takes the Sun, on a hidden never-saved `SunOriginal` on the
  Sun (kept through script reloads), gives them back while any scene is saved and when the last driver lets go.
  One driver sets the Sun at a time: the one whose act has the highest `weight` (the incoming act halfway through a
  crossfade), the last enabled on a tie (in the Editor, the act scene opened last); when it changes, the Sun's own
  values come back first. Before this, two acts enabled at once took each other's light for the original and saved
  it into Soledad_Main. Entering Play mode it gives the Sun its own values first (Unity keeps a copy of the open
  scenes for the way back, without the hidden `SunOriginal`: the Sun came back with the act's light, which the act
  then took for the original and the next save wrote into Soledad_Main). Drivers: Act 2 `FlythroughTerrain`, Act 3 `AbyssLighting`, Act 4 `HillLighting`, Act 5
  `SpaceLighting`.
- Working on an act in the Editor: open `Soledad_Main`, then the act scene additively. On Play, `ShowController`
  takes over the open act scene and shows it. Keep `Soledad_Main` as the active scene.
- Object names under `Root Scene` and public fields are Chataigne addresses: do not rename them casually.
- **Editor frame rate**: in Play mode the Inspector repaints every frame while the selected object's values change.
  An Oxipital group selected cost 55 ms per frame (14 fps, 2026-11-28; Force Group 2, whose manual positions follow
  the bulbs): the master ballet dropdown searched the whole scene and built a SerializedObject per manager on every
  repaint. Oxipital 1.7.9 caches it: 10 ms for the Inspector, 24 ms the whole editor frame, same selection. Still
  cheaper: nothing selected, or the group's components folded, while playing.
- **Oxipital 1.8.1** (2026-12-22): Orb Groups have a `quality` (Good / Best / Ultra = 2 / 4 / 6 M particles, one VFX asset each, ~84 MB of GPU memory per extra million; all of Soledad's groups are on Good, as before) and `renderTransition`. Checked in Play after the switch: all five acts in 16:9 and in Dome, no errors, Act 4's tree preload intact (2 M grains before the Timeline starts). The 1.8.0 `CameraProjection` on Main Camera renders the Dome since 2026-12-23 (see Dome above).
- `Player Settings > Run In Background` is on (as in Oxipital-Engine): the show keeps running while Chataigne or
  TouchDesigner has the focus.
- Live show frame rate: `ShowController.targetFrameRate` (50, 0 = no cap, not exposed to OSCQuery) caps the frame
  rate in Play mode and turns vSync off meanwhile (all quality levels have vSync on, and Unity ignores the cap with
  vSync on), restored when Show is disabled. Not applied while Unity Recorder renders (`Time.captureDeltaTime` set):
  the film runs offline at its own rate. vSync off on a 60 Hz output can tear; a 50 Hz output avoids it.

## Act content

Each act keeps its own assets in `Assets/Acts/<ActScene>/` (Scripts, Shaders, Materials), code in `namespace Soledad`.
Same performance rule as Oxipital: no allocation in `Update`, `Shader.PropertyToID` for material properties.
Each act root holds a `<ActScene> Volume` (global, priority 10, profile `<ActScene> Volume Profile.asset` in the
act folder) for the act's own look; `Act` scales its weight, so it crossfades with the act. Act 1: black gradient
sky, no bloom, fog off.

- **Act 1, `GridTunnel`** (`Assets/Acts/Act1_BeyondTheVeil/`): endless box tunnel of thin grid lines whose cells are
  "windows" that light up (random blink, or one solo window: the lonely lit window of a building at night), deformed
  by a fractal noise like a Noise SOP. The script builds the dense mesh on the child `Grid Tunnel Mesh` (not saved
  in the scene) and slides it in whole cells to follow the camera named "Main Camera"; grid, blink and noise are
  computed in tunnel space so the slide is invisible. Two line families: rails (along the tunnel, drawn from the
  camera towards the end) and rings (around it, drawn from the middle of the floor up both sides), each with a
  `Reveal` (0 = no line, 1 = all drawn, meant to be animated from a Timeline or Chataigne), a `Stagger` (0 = all
  lines together, 1 = one after another; per line `saturate((reveal - stagger x id) / (1 - stagger))`), an order
  (Chase, Reverse, Random, Mirror) and a light effect modelled on Blux effects (None, Sine, Noise, Pulse, Saw:
  phase = time x speed - delay x line order), played on top of the reveal. Shader `Soledad/GridTunnel` is a hand-written HDRP unlit shader
  on HDRP's own passes (`DepthForwardOnly`, `ForwardOnly`, `SceneSelectionPass`), deforming vertices through the
  `HAVE_MESH_MODIFICATION` hook of `VertMesh.hlsl`; the displacement depends on position only so walls never crack
  at the corners. Its time is accumulated from `Time.deltaTime` (deterministic Recorder renders). Do not reference
  objects of `Soledad_Main` from an act scene (cross-scene references are dropped on save): find them at run time.
  `PhoneScreen` (the phone): `Zdepth` and `alpha` (`[Animate]`, also in edit mode; alpha through a property block);
  its VideoPlayer (`Videos/Scrolling.MOV` into `_EmissiveColorMap`, emission exposure weight 0 so it shows under the
  fixed exposure) restarts when the phone is enabled in Play mode and plays normally live. While the Recorder renders
  (`Time.captureDeltaTime` set) it is paused and sought every frame to the frame of the game time elapsed since the
  phone was enabled: none of the VideoPlayer's own clocks (DSP, Game Time, External Time) followed the Recorder's
  stepped game time in tests, they kept running in real time (a render played the video twice too fast), and
  `StepForward` did nothing on this clip. The seek lands about a frame later.

- **Act 2, `FlythroughTerrain`** (`Assets/Acts/Act2_Flythrough/`, on `Act2_Flythrough/Flythrough`): a bird's
  flight over an endless desert (terrain +Z ahead), with mountain ranges drawn by hand as splines (below); shape in
  `TerrainShape` (`TerrainField.cs`, pure Burst-compatible height functions: dunes, relief, ranges). The landscape is fixed in the space of `Act2_Flythrough/World` (at the origin, no floating
  origin: HDRP renders camera-relative and the route is about 13 km) and the Oxipital camera really flies through it.
  Film: the **Spline camera** (Oxipital Camera 1.5.0, `Cameras/Spline Camera target`, `SplineMovement`) rides
  `World/Flight Path` (a Splines `SplineContainer`), which the act hands to it in Play mode **without ground**: it is
  the one spline of the whole flight, desert then Bogota, its heights baked in (see Bogota below), so what the scene
  shows is exactly where the camera flies (no second spline, no switch). Speed, offset, look (gamepad on `yaw1D` /
  `pitch1D` / `roll1D` in Spline And Look or Free), bank and seeded drift are set on that object (Soledad_Main:
  60 m/s, no loop), not on the act (its `altitude` and ground settings are unused: no ground is handed). Show: the
  Spaceship camera flies freely. `ResetFlight()` (also on the first show of the act) restarts the ride and puts the
  Spaceship at the start of the path.
  **Editor preview** (`FlythroughTerrain.previewInEditor`, on): outside Play mode, while the Spline camera's
  `useProgress` is on (a Timeline preview keys it), the act puts `Spline Camera target` at its `progress` on the flight
  path (offset, aim ahead, `splineUp`, `followPitch` and the Spline And Look angles; no drift, bank, smoothing nor
  spline roll) and makes `CM Spline Camera` Cinemachine's solo camera, so scrubbing the Act 2 Timeline flies the Game
  view without Play (`SplineMovement` itself only runs in Play mode, and only gets its spline there). While previewing
  it also sets that camera's lens far plane to `farClip` (600 km; the Oxipital cameras' 1 km, which the brain gives
  the main camera, cut the landscape off in the Game view). The target's own pose, the lens's far plane and the solo
  come back when the preview stops.
  Movie mode for now (`startOnSplineCamera`, on): the first show of the act also switches the camera to Spline, so
  Play rides the path from its start (later the gamepad picks the mode).
  Switching back to Spline joins the path at the point nearest to the camera. The curl follows the camera: around
  the ground under it (smoothed), oriented by `curlFrame`: Camera Direction = along its smoothed direction of motion
  (`curlHeadingSmoothing`), Axis = along the fixed landscape direction `curlAxis` (degrees, 0 = +Z). Monoliths and clouds are spread along the
  route centre line (`TerrainField.RouteX`, `meanderAmplitude` / `meanderWavelength`).
  **Desert everywhere, mountains from splines** (Gamgie, 2026-11-26: the valley's fields and the mountain band across
  the route are gone): `World/Mountain Ranges` holds one object per range, a `SplineContainer` whose splines are the
  crest lines (plan view only, heights ignored) and a `MountainRange` (`height` on the crest, `width` = distance where
  it has sunk back into the sand, `breakup` 0 = one range .. 1 = lone hills, `taper` = ends sinking over that many
  widths). `FlythroughTerrain` rasterises them (Burst job) on a grid of `rangeCellSize` (150 m) whenever a knot or a
  value changes (weight and envelope per cell: smoothstep across from the crest, edges warped by noise, height
  wandering 0.35 to 1 along, ends tapered), sampled with a cubic B-spline (bilinear showed squares in the lighting);
  `TerrainField` carves the envelope with ridged noise (`mountainScale`, `mountainRoughness`) and lets the dunes die
  out under it; the shader's mountain ground follows the weight (vertex colour g). Layout traced from Gamgie's sketch
  of 2026-11-26, its distances from the start of the flight brought from 20-74 km to 8-35 km so the fog lets them
  through: North Far, North, North Near (+X side, 12-35 km), Ahead Far (25-30 km ahead, lost in the haze), South
  (-X side, 8-17 km, the one that shows most; reshaped by Gamgie on 2026-11-27) and South Far (added by Gamgie
  on 2026-11-27), plus `Relief West` / `Relief East`, low rocky hills (280 m, breakup
  0.45) 1.7 km either side of the flight path between 2.6 and 7.2 km. Height of the ground anywhere (other scripts):
  `FlythroughTerrain.TerrainHeight` (or `GetGroundHeight`). After moving ranges near the route: check the flight's
  clearance and the monoliths (below).
  Tiles (`Terrain (generated)` under `World`) form a quadtree around "Main Camera" (dense near
  it, coarse to the horizon, `detailDistance`) over 4 x 4 root tiles of 32 km around the root corner nearest to it
  (the covered square only moves when the camera crosses the middle of a root tile, its edge 48 to 80 km away; the
  earlier 3 x 3 grid around the camera's own root tile switched a whole 32 km column at x = 0, right under the
  flight, which the curl showed popping in overhead at frame 2934 of the film), built in terrain space by a parallel Burst job with skirts hiding
  the seams, never saved. In Play mode, while the ground is flat, none behind the camera (`cullBehind`: behind a
  plane through it square to its horizontal view direction, kept within `behindMargin` 1.5 km for shadows; the dome
  sees 180 degrees around its view direction): about 280 tiles instead of 366 (with the 3 x 3 grid). Curled, every tile is kept: the curl
  rolls ground from behind and tens of kilometres away up overhead, back into view. A distance limit (45 km) was
  tried and removed: the far tiles are 32 km squares, so it only dropped the four corners of the then 3 x 3 grid, and
  curled, the remaining arms stuck out of the tube in the sky. Measured on the RTX 3090 (preview): the terrain
  costs 0.5 to 1.4 ms GPU (pixels, not tiles). Shader `Soledad/FlythroughTerrain`: HDRP's own Lit passes (GBuffer, Forward, depth,
  shadows, motion vectors) with a hand-written surface (`FlythroughTerrainData.hlsl`: sand or mountain ground by weight, rock on slopes,
  per-pixel relief from terrain coordinates) and the world curl in the `HAVE_MESH_MODIFICATION` hook
  (`curlLateral` rolls the ground into a tube around the flight direction, `curlForward` lifts it ahead into a wall;
  in Play mode the act works on a copy of its Volume profile to thin the fog and fade the volumetric clouds while
  curled, `curlClearsFog` / `curlClearsClouds`, fully cleared at `curlClearRamp`; a deep copy of its components: a plain
  Instantiate of a VolumeProfile shares them and would edit the real profile. The copy is used for the whole Play
  session, never swapped in when the curl starts: the swap rendered one frame of thick haze, a "frame drop" at 43.2 s
  in the 2026-11-27 render (frame 2592). That glitch came back in
  the 2026-12 renders: its main cause was the curl's maths (`FT_Roll`, `FlythroughTerrainPass.hlsl`), fixed 2026-12-28: heights were
  added to the tube's radius then subtracted, and at the first frames of the curl that radius is so large that float
  precision rounded the relief away (whole landscape flat at frame 2592, then 1 m steps). Now written without the radius. Only the fog's mean free path and the clouds' density follow edits of the real
  profile in Play mode);
  Sand placement: vertex colour alpha = dune level (0 trough, 1 crest)
  and material settings Ripple Coverage, Height Preference, Slope Limit, Patchiness, Border Sharpness;
  `_Smoothness` and other Lit names are taken by `LitProperties.hlsl`, so terrain properties are plain uniforms with
  their own names. In Play mode the act pushes every camera's far plane, and every Cinemachine camera's lens (the brain gives
  it to the main camera each frame), to `farClip` (600 km) and restores them when disabled. Keep `farClip` well beyond
  the farthest ground (~115 km with the 4 x 4 root tiles): with the Oxipital cameras' 1 cm near plane, HDRP's tile classification (Compute Light
  Variants) reads reversed depth as `1 - depth`, which rounds to exactly 1 for pixels near the far plane (beyond ~36 km
  with 40 km, ~100 km with 150 km, ~210 km with 600 km, never closer than ~330 km however far), takes their whole 16 px tile for sky and drops the sun there: at 40 km the curled ground showed
  stair-stepped dark bands along the tube's far edge (not a shadow problem), again at 150 km once the 4 x 4 root
  tiles pushed the edge further. The act also pushes the near plane to `nearClip` (1 m) the same way: with 1 cm
  against 600 km the same classification dropped the lighting on whole 16 px tiles where a distant object meets the
  sky: the tops of the monoliths (~1 km away) flickered in dark, sky-coloured steps (2026-11-28; gone at 1 m, checked
  frame by frame in Play). The camera never comes within metres of anything in Act 2. Act 2 Volume: sunset haze (fog base 0 m, fading out by 2.5 km, 3.5 km mean free path (2.2 km until 2026-11-26, thinned so the ranges show), warm albedo
  (1, 0.86, 0.72), volumetric with forward glow 0.8 towards the sun, white balance +14 / +4; the Physically
  Based Sky's own Atmospheric Scattering stays off: its aerial haze flickers on ridges near the sun while flying),
  shadows out to 8 km (4 cascades) and **motion blur 0** (HDRP's default profile has 0.5: the clouds, transparent and
  writing no depth, took the motion of the sky behind them and smeared into streaks whenever the camera turned;
  TAA was tested and is not the cause). Desert: two scanned PBR sand sets (`Textures/rippled_sand_*`, `dry_sand_*`,
  2 x 2 m, Megascans layout: BaseColor, Normal, Displacement, Roughness, AO) height-blended (ripples on gentle
  slopes, dry sand on slip faces) plus a larger rotated sample against tiling. Mountains and foothills: volcanic
  ground scan (`_Volcanic*`, planar + anti-tiling sample; `_Ground*` names are taken by HDRP's sky); steep slopes in
  every biome: cliff rock scan (`_Rock*`), triplanar in terrain space from the pre-curl terrain normal (mesh uv2 =
  normal xz), height-blended (Rock Slope, Rock Slope Softness, Rock Border Sharpness). All scanned textures share one
  inline sampler (`sampler_trilinear_repeat_aniso8`): a pixel shader has only 16 samplers. Only BaseColor, Normal,
  Displacement, Roughness and AO maps are kept. Dunes in three size families and two
  wind regimes with draa underneath (`TerrainField.Dunes`). The act also aims the main scene's `Sun`
  (`sunElevation`, `sunAzimuth`, `sunTemperature`, animatable; set to 5 degrees, azimuth -81, 3500 K for a sunset;
  the Physically Based Sky reddens it near the horizon) and raises its shadow resolution to
  4096 while shown, restoring all of it (direction, colour, shadows) when disabled and around scene saves, so Soledad_Main never keeps them.
  For the film, the Bogota valley is a separate shot (cut in editing).
  Live transitions planned (performance): Act 1 to 2 = black cut, then the sun light fades in smoothly. Inside Act 2,
  valley to Bogota: the valley curls as the bird flies through it until it is a closed tube halfway; ahead, the
  Bogota terrain stands at 90 degrees, seen as from above; on reaching it the camera turns 90 degrees up and follows
  the Bogota terrain, the valley left behind (sky and sun orientation to be solved then). Act 2 to 3 = cut to the
  abyss as the bird enters a lake in the Bogota landscape.
  Cubic clouds: `World/Clouds` (`CloudField`, the cluster manager) spreads `clusterCount` `CloudCluster`s over the
  route at `altitude` above the ground, from its base cube, motion and look values, each varied by `variation`
  (+-20%), deterministic per seed, generated and never saved. A cluster is cubes that only cast the shadow
  (`Soledad/CloudCube`, `CloudCube.mat`, GPU instancing) plus one fake volume through all of them
  (`Soledad/CloudCluster`: smooth union of rounded boxes eroded by billowy noise, ray-marched, lit at the point
  where it becomes visible, fake forward scattering). Colour, scattering, Samples and shadow core come from
  `CloudCube.mat`; Fluff, Puff Size, Density and Softness from the field. No physics unless `collisions` (rigidbodies
  cost ~4 ms CPU for 40 clusters); far clusters take fewer samples and are hidden beyond `drawDistance` (14 km), fading
  out over the `fadeDistance` (4 km) before it (`_CloudFade` per cluster, scales the volume's alpha and glow): they used
  to pop in on the horizon at the start of the film, the fog thinning out above 2.5 km where they fly. The march has
  **no random jitter** (2026-11-27): it only brackets where the cloud starts (the density crossing 0.12, or 0.02 on
  thin fringes that never reach it), a bisection finds that point exactly, and opacity and thickness are integrated
  from it at fixed steps, so neighbouring pixels agree. A per-pixel jitter (first fixed, then changing every frame for
  TAA to average) stayed on screen as grain on the faces and dotted fringes on the edges: TAA cannot follow this
  transparent (no depth, no motion vectors) while the camera flies (single-frame grain measured 1.49 with it, 1.03
  without). Swapping the sun's PCSS for the fixed 7x7 PCF on the clouds made no difference (1.52 vs 1.49).
  The thickness (occlusion, glow) is integrated over a fixed 24 steps, the last one weighted by what lies before the
  end of the ray, then capped smoothly at the depth where the cloud turns opaque (`cap (1 - exp(-t / cap))`, cap =
  4.6 / density): cut off at 1 % transmittance or at the box's end, it changed by whole steps from pixel to pixel and
  drew stripes, terraces and contour lines on the faces (2026-11-28; that was most of the "stair-stepped shadows").
  **The Sun does not light the cloud volumes**: they are on HDRP's Light Layer 1 (`CloudCluster.VolumeLightLayer`,
  the Sun is on Light Layer default), and `Soledad/CloudCluster` adds the sun itself (HDRP's own
  `EvaluateLight_Directional`: atmosphere and height fog; Lambert on the cloud's normal), shaded by its own density
  marched towards the sun (6 steps growing x1.8 from `dt`, `exp(-depth x density x 0.3)`), so the cloud's shadow on
  itself is smooth instead of the cubes' shadow-map texels. Lost: shadows of other objects (other clusters,
  monoliths) on the clouds, and the sun's specular on them. Sky light and the scattering glow are unchanged.
  The march stops at the opaque scene's depth (`LoadCameraDepth`): the box's front face passes the depth test, and
  cloud density behind an object inside or beyond the box used to be drawn over it (the monoliths' tops reach the
  clouds' altitude).
  The prefab `Prefabs/Cloud Cluster.prefab` is a single standalone cluster.
  Monoliths: `World/Monoliths` (`MonolithField`) spreads copies of `Prefabs/Monolith.prefab` along the route,
  outside `routeClearance` of the centre line, on the lowest ground under their foot, with base shape and growth
  values varied by `variation`, random yaw. **Spread only on demand** (Gamgie, 2026-11-26: positions must never change
  on Play): the **Spread Monoliths** button of its Inspector (Edit mode, asks before replacing) places them, as prefab
  instances saved in the act scene under `World/Monoliths/Monoliths`; nothing else ever places them again (not on
  load, not on Play, not on a Spread change). Move, duplicate or delete them by hand like any object (the field picks
  up added or removed children). The Shape and Growth settings still apply at once to the monoliths there, by index
  and seed, without moving them. Spread again with the same settings and seed gives the same places (35 monoliths,
  seed 1, spread 2026-11-26 = the layout generated before). A `Monolith` is a standing triangular prism
  with rounded edges (mesh generated on the child `Slab`, Default layer: the former Dome Creator cameras only rendered
  Default, TransparentFX, Ignore Raycast and Water, so never put act content on another layer), blurred mirror finish (`Monolith.mat`,
  HDRP Lit metallic). Its reflection probe (child `Reflection`) sits at the middle of the slab, at the
  centre of the prism's bounds (z = depth / 6 from the triangle's centroid, still inside it), and its box (infinite
  projection) covers the whole of it whatever the growth (a box centred on the centroid stopped short of the apex,
  whose edge reflected the sky or black up close; HDRP's influence box ignores the transform's scale, so the box is
  multiplied by the probe's lossy scale: a monolith scaled by hand keeps a box that covers it) (a probe moving up with the growth captured its cube faces from different
  heights: a glitch on the way in, and a frozen one kept a capture taken from the ground); with Scale it is refreshed only once
  fully grown (a fresh capture then, live if near; with Rise, below), and captures out to `captureFar` (30 km; the probe's own default 1 km
  showed sky instead of the desert in the reflection). `MonolithField.reflectionProbes` 16 = every monolith keeps a
  probe (frozen when not among the `liveReflections` nearest): turning a probe on swapped a sky-only reflection for the
  landscape. Growing (**Rise** since 2026-11-27: up out of the ground at full size; Scale shrank the reflection with the
  slab, which showed) by depth ahead of the camera along the route (Z), from `growStart` to `growEnd`, staying grown (`keepGrown`),
  except across a cut: a camera move of more than 1.5 km in one frame (`Monolith.CutDistance`) forgets what was
  reached (on Play the camera first sits a frame wherever `Spline Camera target` was left in the scene, often km
  ahead, which grew and kept grown the monoliths behind it before the Timeline put it at the start; also a jump back
  in the Timeline). Its own realtime
  reflection probe (128, time-sliced, inside the prism so its own faces are culled) is live only for the `liveReflections` nearest grown
  monoliths (about 1 ms GPU each), frozen for the next ones up to `reflectionProbes`, and switched off beyond (they
  reflect the sky): HDRP draws at most 32 reflection probes on screen (Maximum Cube Reflection Probes on Screen in
  the HDRP assets). Live probes render all six faces every frame (`MonolithField.timeSlicing` off; sliced, the faces
  came from six different frames: seams when the camera moved, and the top edge, mostly the upward face, flickered
  against the sides while the curl rolled the landscape); never sliced while Unity Recorder renders
  (`Monolith.Recording`: `Time.captureDeltaTime` set), when `recordingLiveReflections` (8) are live instead of
  `liveReflections`. Rising, the probe stays at the middle of the part out of the ground (always inside the slab) and
  can be live. While curled, the monoliths stay standing (only the ground curls): they float inside the tube and
  reflect its unlit far side, which is dark.
  Bogota: `World/Bogota` (prefab `Bogota/Bogota.prefab`, the GIS terrain of Bogota_GIS: zoom-18 strip and zoom-15
  surroundings, local x east, y height, z north, metres from San Rafael lake). Film ending (`Act2_Flythrough/Bogota
  Sequence`, `BogotaSequence`): Bogota stands upright across the route at the end of the drawn part, its map facing
  the camera, so it closes the hole of the curled tube. Three `[Animate]` switches, Play mode only (in the Editor
  everything stays visible, and the sky stays the world's; to see Bogota
  while working, the Hide Desert Terrain button of its Inspector hides the terrain tiles outside Play mode, for the
  Editor session only, never saved): `showBogota` (off by default: hidden in the show),
  `showLandscape` (terrain, clouds, monoliths, Valley) and `bogotaSky` (the sky over Bogota, below).
  **Bogota appearing** (`bogotaReveal`, `[Animate]`, 0 = not there .. 1 = whole, Play mode, with `showBogota` on): the
  100 map materials use `Soledad/BogotaReveal` (`Shaders/BogotaReveal*`, HDRP's Lit passes, the chunk's base colour map
  and smoothness like the HDRP Lit it replaced, double sided, alpha tested in every pass so the hidden part casts no
  shadow): the map dissolves in from `revealCentre` (`Bogota/Reveal Centre`, where the camera's axis meets the map at
  frame 3176, behind the monolith passing then) outwards, its front torn by noise (`revealBand`, `revealNoiseSize`,
  `revealTearing`), a glowing rim (`revealGlowColor`, `revealGlowWidth`, exposure independent) and the map burnt just
  behind it (`revealBurn`); the front reaches `revealRange` (6 km) at 1, then the rest shows at once. Globals pushed by
  `BogotaSequence` every frame (`_BogotaReveal*`); at their defaults (Editor) the whole map shows. Concept and test
  frames: 0.05 the tube's hole still empty, 0.2 Bogota coming out from behind the monolith, 0.45 filling the hole.
  **One flight path** (`World/Flight Path`, 41.3 km): its first `drawnKnots` knots (32, every
  200 m, 6.1 km of desert, between low hills from 2.6 km) are the **drawn part**, edited by hand, ending at the hand-off; the
  knots after them are the **generated tail**: straight on for `approachLength` (750 m), a quarter turn up onto
  Bogota (`climbRadius` 500 m; the knots' up turns from the sky to Bogota's face), then the z18 route to the lake
  (`bogotaAltitude` 300 m above the ridges near the route; 64.8 km, from `Bogota/film_path.json`, written by
  Bogota_GIS `scripts/film_path.py`: route smoothed, ground = highest within 300 m), its first `routeTrim` (18.2 km)
  skipped. The route's first point is the top of the turn, so the approach line meets the map just before it: with
  no trim that was near the western end of the z18 strip (high res ended ~1 km below eye level, its first chunks
  partial, the blurry z15 around); trimmed, the approach faces the middle of the corridor (the strip is never wider
  than ~5 km, the z15 surroundings show beyond). **The path is now partly hand-made: do not Build it** unless
  Gamgie's edits may be lost. On 2026-11-26 Gamgie reshaped the end by hand (the last four knots: a shortcut over the
  last ~10 km and the dive, the route 64.6 to 51.6 km), then the start over Bogota was moved 10.2 km on (trim 8 to
  18.2 km, Usme, to fly slower over Bogota) **without a Build**: the 34 knots after the top of the turn were removed,
  and Bogota and every knot after them moved rigidly (turned 7.8 degrees about Bogota's up, so the new first route
  direction points up) so the new start sits where the old one was; the sky's planet centre recomputed like
  `PlaceSky`. A Build would regenerate the whole tail and lose the hand-made end. **Into the lake** (`lakeDive`, the
  ending Gamgie first shaped by hand on 2026-11-26 and reproduced by the build to 0.5 m, since reshaped by hand, see
  above): the route's last knot, 300 m above San Rafael reservoir (a dam lake; its surface
  = the route's last ground height, 43 m in Bogota space), tips down (`diveEntryRotation` (17.8, 1.5, -1.3)), then one
  knot `diveForward` 107 m on, `diveSide` 43 m right, `diveDepth` 161 m under the surface, nose down
  (`diveRotation` (74.3, -176.1, -98.5)); both rotations are Euler angles in the route's frame (route direction, map
  up), the dive knot's tangent as short as the last route knot's (37 m). With `splineUp` 1 and the Timeline's
  `offset.y` 300 along the spline's up, the camera itself ends ~280 m south of the spline's end, 173 m under the
  surface, and crosses it at about progress 0.997. Context menu of
  `BogotaSequence`. Bogota's face stands about 1.3 km after the hand-off (approach + climb radius + 300 m), at
  z ~ 7.2 km (the valley's fields that used to start there are gone: Gamgie, 2026-11-25, their texture was not good
  enough). On 2026-11-26, with the new desert, the heights of the drawn knots 0 to 30 were recomputed like the Bake
  (140 m above the relief, anticipated, smoothed; knot frames as Build) **without a Build**: the hand-off knot and the
  whole tail kept, the camera 119 to 185 m above the ground along the drawn part, the path 4 m longer; the 15
  monoliths were put back on the new ground (same X/Z, the lowest ground under their foot; some came down 430 m from
  the old mountains). **Build Flight Path** places Bogota from the last drawn knot (position and level direction) and
  rewrites the tail, keeping the drawn knots where they are; **Bake Heights And Build Flight Path** first resamples
  the drawn part every `bakeSpacing` (200 m) at `flightAltitude` (140 m) above the relief, anticipated over
  `groundLookAhead` (600 m) and smoothed, then builds. Both recompute every knot's tangents (move knots, not
  tangents), so after moving drawn knots run Build; after changing the terrain shape, Bake. The old separate
  `Bogota Path` and the `rideBogota` switch are gone (the camera stayed on one spline or the other). On Bogota the
  camera needs `splineUp` 1 (its up is then the map's). Bogota closer than ~9 km sticks its
  relief (up to 1.3 km towards the camera) into the tube. **Sun over upright Bogota**: the sunset Sun (5 degrees,
  azimuth -81) is only ~4 degrees above the map's own horizon, so its relief threw shadows over 10 km long across the
  city, and the shadows stop at the Volume's 8 km shadow distance (a lit band beyond). Once the landscape is hidden
  (61.5 s) the Timeline turns it to 10 degrees, azimuth -35 by 70 s (`FlythroughTerrain_sunElevation` /
  `sunAzimuth` on `Show/Act2Controller`): ~48 degrees above the map, from map bearing ~150 (south-south-east). Map
  elevation = asin(-dot(sun forward, Bogota up)); azimuth 0 to 10 would be noon on the map (~80 degrees, flat). Its
  colour goes from 3500 K to 6000 K over the same keys (`FlythroughTerrain_sunTemperature`): the Physically Based
  Sky takes its blue from the light's colour, and under a 3500 K Sun the sky over Bogota stayed a dull olive.
  **Sky over upright Bogota**: `Bogota/Bogota Sky Volume` (global Volume, priority 21, **inactive in the scene**,
  profile `Bogota/Bogota Sky Volume Profile.asset`): Visual Environment with the planet's `centerMode` Manual and
  `planetCenter` behind the map (along -Bogota up, its surface at the map's lowest point, ~2.5 km under the camera),
  so the Physically Based Sky (Act 2's settings) has its zenith, horizon glow and sun height over the map. HDRP blends
  a planet centre linearly between volumes (halfway the camera would be inside the planet), so it cannot fade: it is a
  cut, switched on by `bogotaSky` from the Timeline at **62 s**, while Bogota's face fills the whole frame (from the
  landscape cut at 61.5 s to the turn up at 63 s no sky is in view), so the cut is hidden. `BogotaSequence.Build`
  writes the planet centre (field `skyVolume`): rebuild after moving Bogota. Exposure stays **automatic** all along
  (`Bogota Volume` compensation -0.62, Gamgie's value): measured 46/255 just before the cut, 48 just after, then 60,
  51, 61 at 64.5, 68, 75 s, nothing clipped. Earlier attempts and why they failed: a sky box entered halfway up the
  turn showed the dark world sky until then, the automatic exposure metered it and blew out the map (96/255), and a
  fixed exposure in the sky volume then jumped to 39/255 at the cut; fixed exposure cannot go in `Bogota Volume`
  either (with its 1.5 km blend HDRP switches the mode to Fixed at once and blends `fixedExposure` up from 0). Act 2's
  own Exposure override (fixed EV 12.2) is in its profile but inactive.
  `Bogota/Bogota Volume` (local Volume, priority 20, profile `Bogota/Bogota Volume Profile.asset`): a box over the
  whole map (Bogota local x and z, height -3 to +2 km), blend distance 1.5 km, so the look changes smoothly during
  the approach; it lowers the exposure compensation (-0.62 EV) because the automatic exposure (HDRP default profile:
  the main `Sky and Fog Volume` is at weight 0) brightens the dark upright map. Volumes cannot change a light's
  intensity.
  **Act 2 film Timeline**: `Film/Act2_Timeline` in Soledad_Main (see Film workflow; `Assets/Acts/Act2_Flythrough/Timeline/Act2_Timeline.playable`,
  120 s at 60 fps): `Show/Act2Controller` (curl, Bogota switches) in the Show group and
  `Cameras/Spline Camera target` (`useProgress` on, `progress` 0 to 1 along the whole flight path, 41.3 km;
  look, `splineUp`, offset) in each camera group (the Dome copy starts as the 16:9 one), plus markers for each beat; the director holds its last values when it ends (Wrap Mode Hold), otherwise the
  camera values snap back to their defaults over Bogota. Its `FilmTimeline` (`rideSpline` on)
  starts it in Play mode once the act has handed its path: camera to Spline, ride reset at
  `startDistance` (rides by speed only), then the director plays. The camera rides the flight path by progress, so
  its position is keyed directly and the other beats stay put when it changes; speed = slope of the curve. The film
  starts at the path's start (progress 0, the desert) and flies the desert, between the low hills from 2.6 km. Keys: curl 2 to
  26 s, look right 30 to 36 s, Bogota appears 33 s, faster towards Bogota from 37 s (1.77 km), landscape
  hidden 61.5 s, Sun turned and whitened for Bogota 61.5 to 70 s, sky over Bogota 62 s, turn up 63 s (6.95 km, the
  turn's start; top at 7.68 km, 65.4 s), faster again over Bogota (80 s at 14.2 km), then the dive into the lake
  (16:9: Gamgie's keys from 103 s, offset.y 300 to 150 then 0, progress 0.990 at 109.1 s, 1 at 122.95 s; the Dome
  has the same ending since 2026-12-27). `bank` is keyed in both camera groups: 17 up to 66 s, down to 4 by
  75 s (the bank was set for the desert's 60 m/s; at ~1200 m/s over Bogota the same curves turn 30 degrees/s and
  rolled the camera to its 60 degree limit). Tangent lengths (2026-11-27, after Gamgie reshaped the end by hand):
  at ~1200 m/s a knot whose tangents are far from a third of its curves' lengths jolts the camera (a curvature
  spike, and Unity's distance-to-t table is off where the parametrization bunches up: steps of 18.9 / 21 / 19.1 m
  instead of 20). Knots 3, 5, 11 and 68 to 74 were set to Continuous with each tangent a third of its curve (positions
  and directions kept; knot 75, the dive, untouched), knot 69's tangent turned 4 degrees to remove a 6 degree jog left
  before the right turn at 93 s, and the progress keys moved to the same place relative to the knots. Knots 51 to 69
  (19.5 to 25.5 km, 86.3 to 92 s) were ground + 300 m (279 to 358 m in Bogota space) and the camera rose and fell
  with the relief: levelled at 317 m with flat tangents (ground there at most 58 m). Same before it: knots 36 to 46
  (15 to 18 km, 81.4 to 84.9 s) at 360 m (ground at most 80 m). Their ends are eased (quintic: slope and curvature
  zero where they meet the flat part, so the camera, which follows the path's pitch, never levels off with a jolt): the
  climb from knot 30 (6 degrees) into the plateau at knot 36, and the descent from knot 46 to 317 m at knot 52 (2.6
  degrees at most). A plain linear ramp ending on a flat knot jumped the camera up at 86.3 s. Knot 71's tangent turned 7 degrees
  right and 3 up: the turn went from 3 to 22 degrees/s at the knot (a kick right at 96 s), now 16 to 10 degrees/s. When editing
  the path, keep tangents near a third of their curve. Building the flight path changes its length, so the progress keys must be checked after a Build or
  a Bake. When Bogota moved to the valley's start they were remapped by hand: before the turn, distances scaled to
  the shorter way (x 0.64, the film used to start 1.8 km before a 9 km approach in the valley), after it, the same
  distance past the turn (also when `routeTrim` went to 8 km: the flight over Bogota starts 8 km further along the
  route and keeps its distances). On 2026-11-26 (start moved to 18.2 km): keys up to the top of the turn back at
  their designed distances (the hand-made end had shortened the path, so with unchanged progress values the turn
  came ~7 s late), the flight over Bogota from the top to the first dive key (109.1 s) 0.765 times as long, so 24 %
  slower at the same times, and the dive keys on the same ground as before.
  Dive redone on 2026-12-21 (knots 74 to 76, still 77 knots, path 40.88 km; it replaces the lake dive described above):
  knot 75 had a 44 degree roll and short tangents (64 degrees/s of turn, the view rolling), and the path stopped 5 m above
  the water (the lake's surface is y = 0 in Bogota space). Now a gentle turn, then a steady push over in one vertical
  plane: about 72 degrees down at the water (121.6 s in 16:9), 70 m under at the end, at most 15 degrees/s. Progress keys
  rescaled to the new length (same distances and times up to 113.7 s), steady ~129 m/s after it, 16:9 clip lengthened
  from 120 to 122.2 s (its last key). In Play the target's `rotationDamping` (4.77) makes the view lag, about 61 degrees at
  the water. The Dome has the same dive since 2026-12-27.
  **Turn closer to the map on 2026-12-28** (Gamgie, for the dome: Bogota had to fill more of the view; path 40.92 km, 67
  knots): the approach climbs from knot 4 (y 330 instead of 211) to knot 5 (y 520, level, 340 m in front of the map's
  ground, start of the turn), so the tube's floor leaves the frame; the quarter turn is one curve to knot 6 (200 m instead
  of 500 m, 140 m from the ground instead of ~390), then one curve to knot 7 (the former knot 17), 10 knots fewer. The old
  knots 74 to 76 are now 64 to 66. Progress keys, 16:9 and Dome alike: the turn runs from about 62.7 to 64.7 s, just around
  the landscape cut (63.55 s); up to 45 s and from 80 s on the camera is where it was. Bogota covers about 60 % of the
  dome at best (46 % before): with `domeTilt` 40 (centre of the image 50 degrees above the camera's axis) the top always
  sees past the map. Raising the tilt to 75 there shows about 75 % (tested in Play, not keyed).
  Kept for later (agreed with Clement): mountain erosion and more varied ridges; per-pixel dune relief to remove the
  stepped slip-face edges; vegetation and rocks scattered on the terrain; better light for the final render (SSGI,
  contact shadows, higher shadow/fog quality, path tracing: the terrain shader would need ray tracing passes and
  the vertex curl is invisible to it); 70s look. Option parked: render the Act 2 film shot in Unreal (Megascans,
  Nanite, Lumen; fisheye via cubemaps) if there is time before the September 2027 deadline.

- **Act 3, Abyss** (`Assets/Acts/Act3_Abyss/`): a pit of Megascans rocks (`Environnement/Rocks`, about 80 x 150 x 80 m
  around the origin, `Zone` = the placeholder walls, off) open at the top around y = 75 to 90. Very dark, lit by:
  - `Abyss Lights`: an Oxipital **Light Group** (Core 1.6.0, `Light Group.prefab` instance in the act): 5 glowing
    orange spheres on a flat circle of 12 m at the centre (circle pattern only, group turned 90 degrees on X),
    20000 lm, range 60 m, volumetric halos, no shadows: 5 shadowed point lights = 30 shadow faces, each redrawing every
    lit particle (about 16 ms with 264 k grains). Lights exist in Play mode only, like every Oxipital dancer group.
    Lit particles (orb render types LitCube / LitSphere / LitMesh) cost per vertex and per pass: use the OrbOctahedron
    grain (6 vertices, the Orb Group default since Oxipital 1.6.1), not the icosphere (42).
  - `Rising Bulb` (`Prefabs/Rising Bulb.prefab`, `RisingBulb`): a light bulb rising from the deep, the same look as the
    ring (HDRP point light "Light" + Oxipital's Light Sphere on "Mesh"). From its start it rises along Y at
    `riseSpeed` with a slow seeded brownian drift on X and Z (`drift`, `driftFrequency`), fades in (`fadeIn`), and at
    the end of `life` fades out (`fadeOut`): light intensity and bulb size to 0. A spawner calls `Launch(start, seed)`
    and gets it back through `finished`; alone it restarts from its start (`loop`) or is destroyed.
  - `Bulb Spawner` (`BulbSpawner`): launches Rising Bulbs at `spawnRate` per second (0.5) from its children, the spawn
    points (`Spawn Point 1` to `9`, instances of `Prefabs/Spawn Point.prefab`, placed by hand on the cave floor: move,
    add (duplicate one) or remove them freely, also while playing), offset by up to `spawnRadius`. Each point carries
    a `Marker`: a 2 m orange sphere (`Materials/Spawn Point Marker.mat`, HDRP Unlit, emission with exposure weight 0 so
    it shows whatever the exposure) to place them in edit mode; the spawner deactivates every child of its spawn
    points in Play mode (also for points added while playing), so they never show in the show or the film. Each bulb draws its
    `life` (25 to 45 s), `riseSpeed` (1.5 to 3.5 m/s) and `drift` (0.5 to 3 m) between the min and max fields, from a
    seeded generator (`seed`), in launch order. `maxBulbs` caps the bulbs in flight, live: a launch due while it is
    reached is skipped (bulbs over by its exact time are freed first); lowered, the bulbs in flight end their life.
    Launches are never queued: a queue of those due while the pool was full (0.5/s for 8 bulbs of 25 to 45 s) kept
    launching bulbs long after `spawnRate` went to 0 (fixed 2026-11-28).
    **Deterministic, the same at every Play whatever the frame rate** (2026-11-28): the spawner runs on the film clock
    (`FilmTimeline.TryGetClock`: the act Timeline's time, 0 until it starts; game time with no Timeline, live show),
    not on `Time.deltaTime`. Launches are scheduled on the director's own time (in `Update` it is still the time the
    director evaluated at the end of the previous frame, the time the `spawnRate` pushed by `Act3Controller` belongs
    to), each at its exact time within the frame (the rate integrated between frames, taken as linear); each bulb is
    placed from its age (`RisingBulb.SetAge`, `externalClock`: nothing accumulated per frame) on the smoothed film clock;
    the bulb used is the free one with the lowest index; scrubbing back starts over. Checked with the Timeline on game
    time at steps of 1/30 and 1/12 s: the same 8 launches by 40 s within 0.2 ms, same draws, same positions. Before,
    game time drifted from the Timeline's audio clock in a preview, launches fell on whole frames and the act's loading
    counted. Measured on the way: scheduling on the smoothed
    clock shifted launches by 13 to 17 ms (45 vs 12 fps), pairing the rate with the time read a frame earlier by 50 ms. Pool created in Play mode under `Bulbs (generated)` (never
    saved), `maxBulbs` bulbs at the start, grown (one allocation each) if `maxBulbs` is raised beyond it. The look of all bulbs is set on the
    spawner (Look: `color`, `intensity`, `range`, `size`, `meshEmission`, `volumetric`, `volumetricIntensity`,
    `shadows`), pushed every frame to the bulbs in flight (the spawner runs before them, execution order -10), so the
    prefab's own look values are ignored under a spawner. Rate and min / max are `[Animate]`
    (`Show/Act3Controller`, `BulbSpawner_*`: in Play mode edit them there, not on the spawner); the look is set on
    the spawner itself (not animated). Each live bulb is a volumetric point light, capped by `maxBulbs` (8 in the
    scene); without shadows, 8 bulbs measured no visible GPU cost (`shadows` costs 6 shadow faces per bulb).
    **Bulbs push the particles** (`BulbForceLink`, on `Bulb Spawner`, 2026-11-28): each bulb carries one dancer of
    `Particles/Force Group 2` through its `ManualDancePattern` (bulb N of the pool = dancer N = posN for the whole
    session, so a dancer never jumps to another bulb; the pool hands out its last bulb first), so the force group's
    forces (radial, in/out) follow the lights. A slot whose bulb is not in flight waits at `parkedPosition`
    (100, 100, 100). The positions are written in pattern units (group local / patternSize, with patternSizeSpread),
    in LateUpdate (the force follows one frame later). `matchCount` keeps the group's count = `maxBulbs` (16 dancers
    at most). Expects the manual pattern at weight 1 and the group's other patterns at weight 0. Keep Play Values on
    Act 3 also writes the manual pattern's last positions into the scene (harmless: rewritten every frame in Play).
  - `Light Shafts`: a second Light Group of 4 narrow spots (8 degrees, 2500 lm, volumetric 3.5, shadows) on a 7 m
    circle at y = 85, the opening: beams through the fog, cut by the rocks. Aimed down by the group (turned 90 degrees
    on X, `dancerRotation` 8 degrees), wavering with a `NoiseDancePattern` (0.6 m) and flickering with the Noise wave.
    Any group can follow another one (`targetMasterBallet`, Oxipital 1.6.0), the ring included.
  - `Abyss Lighting` (`AbyssLighting`): while the act is shown, aims the Sun of Soledad_Main almost straight down
    (78 degrees, `sunElevation` / `sunAzimuth`, cold `sunColor`, `sunIntensity` 2500 lux, `shaftStrength` = its
    volumetric dimmer), all `[Animate]` (`Show/Act3Controller`), and restores the Sun when disabled and around saves.
  - Act 3 Volume: **Fixed exposure EV 8.5** (automatic exposure would lift the dark back up), gradient sky x6 (almost
    no ambient), fog in constant near-black colour with no sky light in it (`globalLightProbeDimmer` 0), volumetric
    fog only in the pit (full below 40 m, gone by 95 m, mean free path 55 m, neutral cool albedo, quality Medium: High
    cost 4 ms more for the same image), bloom 0.45. Measured GPU cost (laptop, dome 2048): volumetric fog ~7 ms,
    volumetric lights ~6.5 ms, the ring's point light shadows ~3 ms, the dome itself ~11 ms.
  `1m Ref` (scale cube at the centre) is turned off: it sat in the middle of the ring.
  - **Film camera: a Spline camera ride** (2026-11-29), converted from Gamgie's gamepad take 2 (kept, muted) so it can
    be edited: `Act3_Abyss/Camera Path` (SplineContainer + `ActCameraPath`, 16 knots, auto tangents: move knots, not
    tangents) for the path, `progress` keys (12) on `Spline Camera target` for the timing, `SplineCameraLook` world
    angles (pitch / yaw / roll, 7 / 16 / 16 keys, free tangents: the motion lives in the tangents) for the rotation, all
    in `Timeline/Act3_Timeline_CameraPath.anim` (track "Spline Camera target" in both camera groups). Gamgie asked for
    as few keys as possible and a very fluid motion rather than the take's exact path: position 33 cm mean / 1 m max
    from the take. **The turn is earlier than in the take**: the camera turns round (looking down to looking up) as it
    passes between the two lights, peaking at frame 3876 (64.6 s, 33 degrees/s) instead of 4119: the look was retimed by
    4.35 s (eased in over 55 to 60.5 s, where the take barely turns), within 1 degree mean / 2.8 max of that retimed
    take; position and speed keep the take's timing. The rotation is absolute, not relative to the path: the take
    looks down while diving 163 m into the pit (77 degrees on average from its direction of travel), where a look along
    a vertical path is undefined; editing the path moves the camera, not its aim. Looking up after the turn (pitch near
    -80), yaw and roll swing 120 degrees against each other (only their sum shows): edit them together.
    **Opening** (2026-12-22, Gamgie: a fast vertical dive, then slow): the first knot is straight above the second (the
    old first two slanted 30 degrees and are now one: 16 knots), `progress` drops 18 m in about 3 s (key at 3.2 s, 12 m/s
    at the start), then crawls; from 18.2 s on the camera is where it was (progress keys rescaled to the new length). Act 3's
    FilmTimeline rides the spline (`rideSpline`), the Camera Controller is keyed to Spline with `followZOffset` 0 (the
    Spline camera's Cinemachine Follow puts the view that far behind its target; the Spaceship camera's hard lock does
    not) and `rotationDamping` 0 is keyed on the target (Cinemachine rotation damping 0.5 otherwise).
    **The Dome starts lower** (2026-12-27, Gamgie: surrounded by rocks from the start): its first four `progress` keys (0 to
    33.3 s) are the 16:9 ones + 0.15 (26.5 m further down the path: same dive, y 64 to 46, then the slow part at y 46 to
    40 instead of 72 to 67), the keys at 38.4 and 51.1 s removed; back on the 16:9 timing from 60.2 s, before the turn.
    Same path and look as 16:9.
  - `Particles` (film setup, 2026-11-28): the act's own `Orb Group` (Core's `Orb Group` prefab, intensity 0.5, life
    10 s, otherwise prefab defaults) and `Force Group 1` / `Force Group 2` (Core's `Force Group` prefab, all forces at
    0), at the act origin. They start the same at every Play without Chataigne (act forces, above); tune them in Play
    and use Keep Play Values. The Ballet's own orb groups are at intensity 0 at Play, so only this orb shows. For the
    performance these settings will have to reach the Ballet's groups driven by Chataigne (to be designed: either the
    act copies them onto the Ballet when shown, or they are exported as a Chataigne preset).
    **Animated values** (`AbyssParticles`, on `Particles`, 2026-11-28): `[Animate]` mirrors of Oxipital fields, so
    Oxipital itself carries no `[Animate]`: `spawn` = the Orb Group's `dancerIntensity` (its emitter intensity),
    `turbulence` / `turbulenceFrequency` = Force Group 1's `curlIntensity` / `curlFrequency`, `perlin` /
    `perlinFrequency` = its `perlinIntensity` / `perlinFrequency`. Keyed on `Show/Act3Controller`
    (`AbyssParticles_*`, Timeline, Chataigne, Take Recorder), written every frame in Play mode onto the groups
    (execution order -50: after the controller, before the groups). While `driveOrb` / `driveForce` is on, those
    fields belong to the script: tune them on the controller, not on the group (overwritten). Another Oxipital value
    to animate: add a field there the same way.
    **Preloaded** (`AbyssParticles.preload`, on, 2026-12-24): the orb takes one particle life (35.8 s) to fill, so that
    life is simulated before the Timeline starts, with the values keyed at 0, in steps of `preloadStep` (1/60 s, the
    VFX's own step: same motion as playing), `preloadStepsPerFrame` (60) per frame, the Timeline held at 0 meanwhile
    (`FilmTimeline.Hold`). Checked: 5.99 of 6 M particles at the start, in Play and in a 16:9 Recorder render (about 5 s
    of waiting). `steadyFrames` is not a preload: it only waits for even frames, and a render ignores it. The first 23
    frames are dark because of the Sun's key (0 to 935 lux), not of the particles.

- **Act 4, See Through** (`Assets/Acts/Act4_SeeThrough/`): a lone tree on top of a green hill; what looks alone is
  connected (roots, organisms around it). Camera: an insect flying around and through the tree, also under the
  ground. The tree is Gamgie's photogrammetry scan from Colombia (`Tree_AF.glb`, one mesh of 20.6 M vertices,
  about 5.7 m tall and 3.6 m wide at the roots, trunk cut where it splits into 5 or 6 stems, no crown), loaded as
  lit particles by Oxipital (`StreamingAssets/emitters`). Planned: a crown grafted on the cut stems (mesh, not
  particles), particles falling from the roots below the ground (emitted from a top-view map of the roots, pulled
  down with a linear force plus Perlin into strings; ref Marshmallow Laser Feast, Of the Oak), the act's own sun.
  **Grass: to revisit later (Gamgie, 2026-11-17: "enough for now")**: the shell grass is a good velvet lawn from
  40 cm up but stays a photo of grass at insect height (no blades to fly through). Next steps when coming back: GPU
  blades near the camera only (Ghost of Tsushima style: compute-generated blades in clumps, bent, widened with
  distance) over the current shell lawn; stronger anti-tiling; mounds less bubble-like (longer, gentler waves).
  Remind Gamgie of this when working on Act 4 again.
  - `Tree`, `Crown` and `Tree Shadow Proxy` all sit at (0, **1.63**, 0): the scan's own ground (the root plate with its scanned soil) is
    1.64 to 1.83 m below the scan's origin (rim measured per direction from its points, flat within 0.5 degree), so
    this lift lays the roots on the hilltop, the rim just at grass level. Move them together.
  - **One point cloud, scan + grafted stems**: `Tree` emits from `Tree_AF_Grafted` (the scan with the first ~2.5 m of
    the 7 grafted stems joined in, 7.94 M triangles, 1.4 GB, 2 M particles = the OrbVFX capacity), so the force groups
    move the stems with the scan. Oxipital picks a random triangle then a random point in it (Orb VFX
    `ParticleSpawnPosition`, placement Surface): density follows triangle density, so `Blender/Act4_Tree/make_stems.py`
    tessellates the stem tubes at the scan's own triangle density (56 900 tris/m2 measured on the scan's stems below
    the cut: 6 mm quads, 1.07 M triangles for 18.6 m2). Bark: each tube vertex takes the scan's UV at the same angle a
    little below the cut on the same stem (repeating every 0.9 m), with the scan's own atlas. The crown's wood starts
    where the particle stems end (`STEM_LENGTH` 2.6 m, `STEM_MIN_RADIUS` in `make_crown.py`).
  - **Tree shadows**: the grains cast no shadow (`TreeEmitter.grainShadows` off sets the VFXRenderers' shadow casting);
    `Tree Shadow Proxy` (`Tree/TreeShadowProxy.glb`: the scan decimated to 80 k faces and shrunk 2 cm inward, plus the
    stems; Shadows Only renderer; `make_shadow_proxy.py`) casts the tree's shadow instead. Same view, 2.2 M grains:
    16.6 ms GPU without grain shadows, 38.6 ms with (each grain was drawn again in every shadow cascade); the proxy
    itself costs nothing measurable (18.9 ms with or without it, 2 M grains). It shadows the ground and the grains (the
    crown shades the trunk). No particle removed. Bigger grains (`particleSize`) remain an option if holes show.
  - **Roots** (the invisible connections: particles leaving the roots and falling, seen from below the hill, whose faces
    are culled from inside), all made by `Blender/Act4_Tree/make_root_map.py` (settings at the top of each section):
    the scanned roots from the scan's points (local relief: top of each 1 cm cell minus the mean top within 31 cm,
    above 2 cm = root; the trunk foot solid), then the outermost scanned root of each of 56 directions grown on outward
    by 2D space colonization to 11 m (pipe-model widths, never under 1.2 cm; `EXTENT`, `ATTRACTORS`, `SECTORS`,
    `TIP_WIDTH`, `SEED`). Outputs: `Roots/RootMap.png` (top view, 4096 px for 24 m, white roots on black, centred on the
    tree's axis) and the emitter `StreamingAssets/emitters/RootCloud.glb`, the roots in 3D close under the real ones:
    2 cm quads on the underside of the scanned soil plate (lowest point of each cell) under every scanned root and the
    trunk foot, then the grown roots as tubes of their width diving into the hill (`DIVE` 0.11 m per m, down to 2.4 m
    under the top), ~2 cm quads everywhere so the particles spread evenly (288 k triangles, no texture: white
    particles). Scan frame, so `Roots` (Orb Group, custom mesh `RootCloud`, Unlit Additive, life 8 s, drag 1, force
    weight 1, particle size 0.05) sits where `Tree` sits. The flat `RootMap.glb` (cells of the map 40 cm under the hill, coloured
    by the map) is written to `Blender/Act4_Tree` only, unused. The fall comes from the Ballet's force groups (`Act`
    forwards them to the act's Orb Groups): tested with one force group, linear down (dancer rotation X 90, force factor
    outside 1) at 0.01: the root lines stay readable and each drips a curtain of particles (0.3 rains them all down at
    once, the roots vanish); Perlin can pull the curtains into strings. `Tree` has force weight 0.
    **Animated roots alpha** (`RootsParticles`, on `Tree/Orb Roots`, 2026-12-01; the groups are now `Tree/Orb Tree`
    and `Tree/Orb Roots`): `alpha` (`[Animate]`, `Show/Act4Controller.RootsParticles_alpha`, 0.339 in the scene) is
    written every frame in Play mode onto the Orb Group's `alpha` while `driveOrb` is on (execution order -50, like
    `AbyssParticles`): set it on the controller, not on the group. Another roots value to animate: add a field there.
    Checked in Play: the controller's alpha reached Orb Roots alone.
    **Painting the roots** (`Blender/Act4_Tree/paint_roots.bat` / `.py`, 2026-12-02): `RootMap_Paint.png` (same
    folder, a copy of `RootMap.png`) is compared with `RootMap.png` and the differences are applied to
    `RootCloud_Base.glb` (the generated roots, copied by `make_root_map.py`), written to `RootCloud.glb`: painted black =
    removed, painted white = added (round roots as wide as the stroke, at most 12 cm thick, at the depth of the nearest
    generated roots, same particle density per metre), grey = fewer particles, unchanged = untouched. Never edit
    `RootMap.png` itself. Seen from above in Unity the image's right is -X and its top -Z (glTFast flips X; checked).
    `make_root_map.py` writes `RootCloud.glb` without the painting: run `paint_roots.bat` after it (and start the paint
    again from the new `RootMap.png` if the roots changed). Checked: nothing painted = the same file, byte for byte.
  - **Act forces** (`Act4_SeeThrough/Forces`, `SeeThroughForces`, 2026-11-29): two Core `Force Group` prefab instances,
    so they take slots 1 and 2 of the act's Orb Groups (the Ballet's Force Groups 1 and 2 no longer reach the Roots;
    3 and 4 still do). Masks (`ActForceMask`, 2026-11-29): Force Group 1 reaches `Roots` only, Force Group 2 `Tree`
    only (Roots has slot 2 off, Tree slot 1 off; `Tree` force weight 1); slots 3 and 4 reach both. Checked in Play,
    ground faded: `rootFall` 0.3 rained the roots down and left the trunk, a linear force on Force Group 2 felt
    everywhere pushed the trunk away and left the roots. `Force Group 1`, the roots' fall: at the tree (0, 1.63, 0), one dancer, pattern size 0, dancer
    rotation X 90 (axis down), force factor inside and outside 1 (felt everywhere). `Force Group 2`, on the camera:
    one dancer, pattern size 0, dancer rotation 0, its object moved and turned every frame in Play like the camera
    named "Main Camera" (`followCamera`, `cameraOffset` in the camera's space, (0, 0, 1) = 1 m ahead; one frame late,
    the camera moves in LateUpdate), so the dancer's forward is the view direction: the orthoaxial force swirls around
    it, and the axial force pulls towards it (axis multiplier (0, 0, 1): Oxipital's axial uses the dancer's right / up
    / forward picked by that multiplier, the prefab's (0, 1, 0) would be the camera's up). Felt within its dancer size
    (force factor outside 0). `[Animate]` (`Show/Act4Controller`, `SeeThroughForces_*`), written every frame in Play
    onto the groups while `driveRoots` / `driveCamera` are on: `rootFall` (linear, PowerRange), `rootPerlin`,
    `rootPerlinFrequency`; `cameraAxial` (axial intensity), `cameraOrthoaxial` and `cameraOrthoaxialClockwise`
    (orthoaxial intensity and direction, -1 to 1), `cameraTurbulence` / `cameraTurbulenceFrequency` (curl intensity
    and frequency), `cameraRadius` (dancer size). Intensities at 0 in the scene: nothing moves until keyed. Other
    forces: tune them on the groups in Play, then Keep Play Values (or add a mirror field to `SeeThroughForces`).
    Checked in Play: values reach the groups, Force Group 2's dancer sits on the camera with its rotation.
  - **Soil around the roots** (`Hill Grass.mat`, Soil Patch section of `Soledad/HillGrass`): an irregular disc
    (`Radius` 2.3 m, `Edge Width` 0.9, `Edge Irregularity` 0.6, two noise octaves) of Meadow's dry meadow soil mixed
    with its forest leaf litter by patches (`Materials/Soil`, extracted from the Meadow package in the Asset Store
    cache), tinted towards the scan's soil; the grass shortens across the edge (`Grass Fades Into Soil`) and its lower
    blades get dusty. `Landscape Grass.mat` has the patch off (radius 0).
  - `Tree` (on `Act4_SeeThrough/Tree`): an Oxipital **Orb Group** (instance of Core's
    `Orb Group.prefab`, not `Orb Group Lit.prefab`: that one has no VFX asset and crashes Unity natively in
    `updateInfiniteLife` on the first Play frame) with custom mesh `Tree_AF_Grafted` (above), finite life 45 s (since 2026-12-03, before: infinite life; the
    OrbVFX's 2 M capacity full), one dancer, pattern size 0, no forces, LitMesh octahedron grains size 0.3, texture
    opacity 1 (the scan's bark colours). `Tree_AF_Grafted.glb` is in `Assets/StreamingAssets/emitters` but **not in
    git** (`.gitignore`): on a new machine rebuild it with `make_crown.py` then `make_stems.py` (they read the scan from
    `E:/Projets/Oxipital/Asset/emitters/Tree_AF.glb`). Oxipital loads every .glb of that folder at Play, so keep only
    the emitters in use there. Loading takes a few seconds (2.8 GB in memory); `TreeEmitter` (same object) holds the group's intensity at 0
    until the meshes are loaded (infinite particles spawned earlier would stay on the default shape), then follows
    `density` (`[Animate]`, `Show/Act4Controller`). **Preloaded** (`TreeEmitter.preload`, on, 2026-12-22): with a finite
    life the grains spawn at a steady rate, so the tree took 45 s to fill from the start of the Timeline. Once the
    meshes are loaded one whole life is simulated at once (`VisualEffect.Simulate`, steps of `preloadStep` 0.25 s), and
    `FilmTimeline.Hold` / `Release` keep the Timeline at 0 until then. Checked in Play: 1.985 M grains before the
    Timeline starts, 2 M after. Any act script can hold the start the same way (180 s at most; `FilmTimeline.GetStartState(act)` = Held once the keys at 0 are applied).
  - `Crown` (sibling of `Tree`, origin, `Tree/Crown.glb` imported by glTFast, the same conversion as the scan loaded
    by Oxipital, so both line up): a crown modelled in Blender to look like Realistic Tree Pack 3 for HDRP (Gamgie's
    reference: dense rounded broadleaf crowns of glossy leaves), grown on the 7 cut stems of the scan (cut at about
    3.78 m; their tips, axes and radii in `Blender/Act4_Tree/stem_tips.json`, found from the scan's points), top at
    about 11 m, 11 m wide. Wood: space colonization from the stem tips towards attractors in 11 foliage clumps
    (lobes, one above each stem first, hollow cores), pipe-model radii scaled so each branch starts at its stem's
    radius, thin outer branches sagging (`DROOP`), continuous tubes (24 k faces: each chain follows the thickest
    child, one ring per node shared by both segments, parallel-transported frames, side branches start sunk inside
    their parent; separate frustums per segment opened gaps on the outside of every bend), bark v continuous along
    each branch. Foliage: 12 700 twig cards (`CARDS_PER_TIP`, scattered in clumps by
    `CARD_SCATTER`), front face out of the crown, normals bent outward (`NORMAL_OUTWARD`; the leaf material keeps
    the same normal on both faces) so the canopy shades as one soft volume, cut from the Meadow pack's poplar atlas (`T_Poplar_leaves_BC`, Gamgie's purchase; the full
    package is in the Asset Store cache, the trees were trimmed from the project). Materials: `Crown Leaves`
    (NatureManufacture foliage shader from `M_grass_meadow_02`, poplar maps, wind off for now), `Crown Bark` (HDRP
    Lit, poplar bark tinted grey like the scan). Rebuild: `Blender/Act4_Tree/make_crown.py` (run on
    `tree_scan_proxy.blend`, a 200 k-face proxy of the scan made by importing `Tree_AF.glb` and decimating), settings
    at its top (crown size, attractors, card count and size, seed), then copy `Crown.glb` into `Tree/`;
    `render_preview.py` renders Blender previews. GPU (laptop, 1200 x 677 game view, camera 12 m from the tree):
    whole frame 43 ms; the crown about 4 ms; **the scan's 1.9 M lit particles about 28 ms** (to reduce before the
    dome: fewer particles, no shadow casting for the grains, or only near the camera). The .blend, .npy, textures and glb in `Blender/Act4_Tree` are not in
    git (regenerated by the scripts).
  - `Hill` (on `Act4_SeeThrough/Hill`): a perfect sphere (`radius` 50 m, 100 m wide) with its top at the object's
    origin (the tree's foot), drawn down to `capAngle` (100 degrees); mesh built on the child `Hill Mesh`, never
    saved, UVs = surface coordinates in metres (seamless), outward faces only (the ground vanishes from below), casts
    shadows on the landscape. Material `Materials/Hill Grass.mat`.
  - `Landscape` (`HillLandscape`): the world around the hill, so the horizon is never a line (refs: rolling grassy
    hills): a plain (`plainHeight` -16 m, gentle undulation) covered with ~120 rounded, elongated mounds (bigger with
    the distance, merged by a smooth maximum that starts under the plain so a mound adds no step at its edge), rising
    to rounded mountains from 2.2 km (`mountainHeight` 650 m), out to 9 km. **Seen from the hilltop only sky shows
    behind the hill** (the tree stands against the sky): the whole landscape falls away from the hill
    (`fallStart` 40 m, rounded over `fallSoftness` 60 m, then `fallSlope` 0.5 m per m, plain at -20 m, mounds from
    150 m and flatter), so from up to ~1.5 m above the top everything stays under the hill's own horizon (from 5 m up
    the mountains start to show); it reappears as soon as the camera leaves the top. The hill emerges with a fillet; the
    first ring lies on the sphere, under the hill's own mesh; where the smooth maximum has become the sphere itself the
    landscape is sunk 30 cm under it (otherwise both surfaces coincide and z-fight in rings). Polar mesh (dense at the hill's foot) in two parts, never
    saved: `Landscape Mesh` up to `shadowRadius` (2 km) casts shadows, `Landscape Far Mesh` does not (a caster
    kilometres long gets clamped in the sun's shadow map and blackened the hill). Noise: its own value noise, not
    `Mathf.PerlinNoise` (it jumps by metres along thin strips at these coordinates: black steps). Material
    `Materials/Landscape Grass.mat` (same shader, `Ground Only`).
  - **Grass: the scanned Megascans "Uncut Grass" set** (`Materials/uncut_grass_oilos0_2k`, 1 x 1 m, normal map in the
    OpenGL convention, checked against its height map) with real relief: shader `Soledad/HillGrass` (`Shaders/`,
    hand-written on HDRP's Lit passes like the Act 2 terrain). The ground is the scan (albedo pulled towards green
    by `Recolour`, the straw blades of the scan otherwise read yellow; roughness, AO, normal); anti-tiling: a second
    sample rotated 40 degrees and 1.37 x larger takes over by 4 m patches, height-blended; 18 m light / dark patches.
    `HillGrass` (on `Hill`) draws the hill mesh again for each shell (`shells` 48, down to `minShells` 16 from 4 m up,
    top shell first; none closer than `minCameraHeight` 0.2 m, where the shells show as slices and the scan alone is
    better, nor beyond `drawDistance`), pushed out along the normal by `_ShellHeight` x `Height` (3 cm), each keeping
    the scan where its height map (`Height Map at Ground` / `at Tips`) reaches it: the scanned blades stand up with
    parallax, like the Fab preview (which renders the scan with displacement; a plain HDRP Lit with the same maps
    stays flat). Alpha-tested: depth prepass, then GBuffer with an equal depth test and no depth write; the shells do
    not cast shadows. Shells fade with distance (10 to 30 m) and when a blade is smaller than a pixel (footprint from
    distance and angle, not screen derivatives: those are constant per triangle and show the facets) by flattening the
    relief (each pixel keeps the shells under height x fade), not by dropping whole shells; depth shading comes from
    the blade's own height (height map), so the lawn keeps one tone where the shells fade (a darkening tied to the
    shell index made a dark cap around the camera). Comb, wind,
    anti-tiling and patch noise per vertex (uv1, uv2). GPU cost measured with the earlier procedural-blade version:
    about +2.3 ms for 40 shells at 1200 x 677, camera 25 cm above the grass.
  - `HillVegetation` (same object, all layers off since the shell grass, kept to bring back flowers or tufts):
    layers (a prefab, LOD 0 and LOD 1 of its LODGroup, or a mesh and materials)
    scattered on the hill once, seeded, along the sphere normal, with patches and a bare `clearRadius` around the
    top, drawn with `Graphics.RenderMeshInstanced` from `RenderPipelineManager.beginCameraRendering` (every camera:
    dome, Scene view in edit mode). Culling per 4 m cell: distance (`maxDistance`, density down to `farDensity`),
    behind the hill's horizon, and nothing while the camera is below the surface. Layers (Meadow prefabs, ~280 k
    instances, Act 4 at 135 fps alone): short meadow grass detailed (3D blades, shadows, up to 18 m) and crossed
    cards (up to 110 m, density down to 10 %), low tufts, a few tall clumps, clover and daisies, sparse chamomile,
    cornflower and poppy in patches. Previous ground `Materials/Hill Ground.mat`: Meadow's meadow grass ground (HDRP
    Lit, triplanar), tinted darker.
  - **Meadow Environment** (NatureManufacture, Asset Store) in `Assets/Textures/NatureManufacture Assets`, trimmed to what
    Act 4 uses (466 MB instead of 3.9 GB): the grass, flower and detail prefabs above with their models, materials
    and textures, the meadow grass ground, insects and particles (bees, butterfly, pollen dust, falling leaves, for
    later), the wind, the HDRP foliage shader (`Foliage Shaders/NM_Foliage.shader`) and its diffusion profiles
    (`HD Settings`, registered in `Assets/Settings/HDRPDefaultResources/DefaultSettingsVolumeProfile.asset`). The HDRP
    versions were taken from its HD RP 17.3 support pack (the built-in ones do not render in HDRP); trees, rocks,
    bushes, fences, roads, demo scenes and the support packs were deleted (reimport from the Asset Store if needed).
    The grass materials' Healthy and Dry colours are tinted towards a deeper green.
  - `Wind` (Meadow `Prefab_Wind`, `NM_Wind`, 20 km/h): global wind for the foliage shader, direction = its forward.
  - `Hill Lighting` (`HillLighting`): while the act is shown, a clear day Sun (32 degrees high, azimuth 120,
    100000 lux, warm white: low and from the side, so the mounds model each other), all `[Animate]`
    (`Show/Act4Controller`), restored when disabled and around saves.
  - Sky **rendering space Camera** (Act 4 Volume, Visual Environment, 2026-12-03): in World, while the Sun rises (film 0 to
    9.8 s) the fog strip under the clouds flipped between pale and brown from frame to frame (clouds + fog + dynamic
    ambient together; cause inside HDRP not found; the StaticLightingSky and sky Realtime update are not it). In Camera:
    no flip in 60 captures (23 to 26 before), the sky slightly warmer.
  - **Underground** (`Underground Transition`, `UndergroundTransition`): the act's second step, the camera going under
    the hill to fly through the roots. Two `[Animate]` values (`Show/Act4Controller`, `UndergroundTransition_*`; the
    sequence itself is Gamgie's, from Chataigne or a Timeline): `blackSky` (0 to 1) is the weight of
    `Act4_SeeThrough Underground Volume` (global, priority 11, weight 0 in the scene, profile
    `Act4_SeeThrough Underground Volume Profile.asset`: Physically Based Sky zenith, horizon and ground tints black,
    volumetric clouds density 0, fog tint black, all blending smoothly; the sky's own multiplier does nothing on the
    Physically Based Sky); `groundFade` (0 to 1) dissolves `Hill` (shells and soil included) and `Landscape` in noisy
    patches of `dissolveScale` m (globals `_GroundDissolve` / `_GroundDissolveScale` read by `Soledad/HillGrass` in
    every pass, shadows included), and at 1 in Play mode switches their renderers and `HillGrass` off. Previewed in the
    Editor too (keep both at 0 in the saved scenes). With both at 1 only the tree and the glowing roots remain on black.
  - Act 4 Volume: Physically Based Sky tinted teal-blue (zenith and horizon tints; its ground below the horizon is
    tinted sky blue: from the hilltop the camera sees up to 14 degrees below the horizontal past the hill's edge, and a
    dark ground there read as a grey band instead of sky), volumetric clouds (Sparse preset: a few white cumulus), aerial haze (fog mean free path 3.5 km, height
    150 m to 1.2 km, out to 20 km: the mountains fade into the sky), shadows out to 2.5 km (4 cascades), indirect
    diffuse x 1.8 (lighter shaded slopes), fixed exposure EV 13.1.
  - **Film camera: a roller coaster ride drawn by hand** (2026-11-30, around and through the tree):
    `Act4_SeeThrough/Camera Path` (SplineContainer + `ActCameraPath`, ~120 m, coiled within ~3 m of the trunk),
    `progress` keyed on `Spline Camera target` (track of `Camera 16:9`) with the ride's own settings keyed there too,
    because the scene's values are Act 2's (aimAhead 40 m aimed several coils ahead: the view sat 57 degrees off the
    path on average and whipped up to 2300 degrees/s; bank 21 rolled it to 60 degrees on 23 % of the ride). **The
    camera takes the knots' orientation** (Gamgie, for rolls and corkscrews): `aimAhead` 0 (looks along the tangent),
    `splineUp` 1 (its up = the knots' up), `followPitch` 1, `followRoll` 1, `bank` 0, `rotationDamping` 0. Roll the
    view by turning a knot about its own Z (the tangent; turning about X or Y also bends the path), or with a
    `CinemachineSplineRoll` on `Camera Path` (roll in degrees at points along the path, over 360 for a corkscrew,
    without touching the knots), which `SplineMovement` adds on top. The knots' up is interpolated between knots, so a
    turn over 180 degrees between two knots needs the roll component or more knots. Reversing a knot reverses the
    direction of travel, and the camera with it. The editor preview (`ActCameraPath`) shows the knots' up and the
    roll component (not `aimAhead`).
    **Rides by distance since 2026-12-01** (Gamgie: knots added at the end of the path moved the whole ride by
    progress): `useProgress` 0, `useDistance` 1 (Oxipital 1.7.11) and `distance` in metres keyed on the track, so
    adding knots after a point leaves the camera where it was up to there. Keying distance with `useProgress` off and
    no `useDistance` (Oxipital before 1.7.11) rode by speed: the scene's 60 m/s ran the camera to the end of the path
    whenever the Timeline paused. The orientation is keyed on `SplineCameraLook` (`weight` 1 keyed, world angles):
    those angles do not follow the path, so after moving knots the look must be checked again (a look keyed against
    knots added in Play mode, which Unity then dropped, was ~40 degrees off the tree during the first coil).
    Knots added in Play mode are lost at Stop like any Play change: edit the path outside Play (scrubbing previews it).
    **Opening cut twice on 2026-12-22**: the start of `Act4_Timeline` was removed (1054 frames, then 632 after Gamgie's own
    retiming), so the ride starts at 28.84 m (about 14 m from the trunk), already moving (1.1 m/s), and the act lasted
    81.9 s. The camera keys moved earlier together, 16:9 and Dome the same; roots, turbulence and underground keys follow
    the camera; the sunrise (0 to 9.8 s) stays at the start. Never start closer by raising the first `distance` key alone:
    the next key's slope makes the distance run backwards, and `SplineMovement` turns the view round when it moves
    backwards. Shift all the keys together instead, the Show keys too.
    **Slow, low opening** (2026-12-22, Gamgie: 5 s slow, eyes level with the hilltop, the hill in the lower third): 0.25 m/s
    for 5 s, back on the former curve at 7.5 s (31.7 m), everything after it 4.8 s later, act 86.7 s. The path's knots are
    untouched: `offset.y` is keyed on the Spline camera (-3.53 m at 0 s, -3.58 at 5 s, 0 at 14.27 s, where the path has come
    down), which puts the camera at y = 0, the hilltop's height, so the hill's edge is on the horizon; the view 14.35 degrees
    up then puts that edge at a third of the image (fov 75). Pitch in degrees = (stick - 0.1) / 0.9 x `maxLookPitch` (80). Gamgie then set the 16:9 opening
    by hand (`offset.y` -1.33 m, `pitch1D` 0.35 for 5 s); the Dome has the same since 2026-12-27.
    **View smoothed at frame 1432** (23.9 s, 2026-12-22, 16:9 and Dome): the look came back from -1 while the path turned at
    70 degrees/s over the coil's top (knots 6 and 7), so the view braked hard. `pitch1D` now leaves -1 at frame 1318, passes
    -0.581 at 1358, reaches 0 at 1495; `roll1D` goes 0 to -1 from 1383 to 1463. The path is untouched (retuning the tangents
    of knots 6 and 7 gained nothing). (Frames of that date: the timing has changed since, below.)
    **Hold on the tree, ride to 1:35** (2026-12-22, Gamgie, 16:9 and Dome): the camera holds on the whole tree (sunrise 0 to 9.8 s)
    at 29.6 m, then the ride goes on as before, spread to end at 95 s (101 m). 16:9 (Gamgie's own keys): 29.7 m at 4.37 s,
    30.09 m at 8.6 s, 31.7 m at 11.5 s, so the ride is felt from about 9 s; underground cut at 66.9 s. The Dome has the same
    keys since 2026-12-27. Never
    let the distance run backwards: a key after a rise needs a small forward slope.
    The Timeline and the Recorder clips run to 100 s, the camera still, for the transition.

- **Act 5, Memento Mori** (`Assets/Acts/Act5_MementoMori/`): the Earth seen from space, the Moon away from it: the
  scene of Oxipital-Engine's `Oxipital Seleynora` (performance version, branch `seleynora`), recentred on the Earth
  (there the camera sat by the Moon). Assets copied from Oxipital-Engine with their `.meta` (same GUIDs):
  - `Earth`: an instance of the shared Earth prefab (below, `Assets/Shared/Earth`) at the act origin, scale 16
    (radius 16 m), `month` 12.7 (21 December), `hour` 12 (UTC: the sun over Greenwich, as Seleynora had it). The
    sky's galactic frame in the scene (checked by rendering the sky): galactic centre (l 0) = +Z, l 90 = -X, l 270 =
    +X (the Large Magellanic Cloud below the plane), north galactic pole = +Y. The Earth's `poleHint` is the north
    celestial pole in that frame (l 122.93, b +27.13: 62.87 degrees from the galactic pole), so with the sun from +Z
    (towards the galactic centre, where the real sun is in late December) the December Earth is true to the stars
    (checked: noon sun 17.7 degrees high over Paris, New York before sunrise, Tokyo at night). The Moon at
    (0, 32, 40) sits 39 degrees above the galactic plane, far from the ecliptic (the real Moon stays within 5 degrees
    of it): an artistic placement.
  - `Moon` at (0, 32, 40) from the Earth (51 m), child `Moon_HighRes` (`Moon/Moon_HighRes.fbx`, 3.15 M vertices,
    radius 0.5, scale 8 = radius 4 m; `Moon.mat` HDRP Lit, colour, normal and vertex displacement maps of 200, 155
    and 32 MB, imported at 2048).
  - Earth as particles: the Oxipital emitter `StreamingAssets/emitters/Earth.glb` (from Oxipital-Engine, 18 MB: the
    same radius 1 UV sphere, 3223 vertices, 5888 triangles, the 8k Earth texture embedded), a custom mesh `Earth`
    for an Orb Group (texture opacity 1 for the Earth's colours). Oxipital spreads grains by triangle, and a UV
    sphere's triangles shrink towards the poles: the poles get denser.
  - `Particles` (film setup, 2026-12-11, like Act 3's): `Particles/Earth Spin/Orb Earth` (Core's `Orb Group` prefab,
    emitter Custom `Earth`, Unlit Additive, texture opacity 1, one dancer, pattern size 0, `dancerSize` 1 = the
    emitter's radius: keep it equal to the Earth object's scale, 1 at present) and `Particles/Force Group 1` (Core's
    `Force Group` prefab, all forces at 0, pattern size 0; act force: slot 1 of the act's Orb Groups, the Ballet's
    Force Group 1 no longer reaches them). Tune them in Play and use Keep Play Values. `EarthParticles` (on
    `Particles`): `spawn` (`[Animate]`, `Show/Act5Controller.EarthParticles_spawn`, 0 in the scene) is written every
    frame in Play mode onto the Orb Group's `dancerIntensity`, and `alpha` (`EarthParticles_alpha`, 1 like the scene)
    onto its `alpha`, while `driveOrb` is on (execution order -50: set it on
    the controller, not on the group); with `followGlobe` it gives `Earth Spin` the world rotation of the Earth's
    `Globe` every frame in Play mode, so the particles' map turns with the day (the group's own Transform stays as
    saved). Under the act's fixed exposure (EV 15) the prefab's `hdrMultiplier` (0.12) is nearly invisible: checked in
    Play with it raised, the particles fill the globe's sphere. It also drives Force Group 1 (2026-12-11, while
    `driveForce` is on; found by name if `forceGroup` is empty): `radial`, `axial`, `orthoradial`, `turbulence`, `perlin`
    (`[Animate]`, `Show/Act5Controller.EarthParticles_*`, 0 like the prefab) are written every frame in Play mode onto
    its `radialIntensity`, `axialIntensity`, `orthoIntensity`, `curlIntensity`, `perlinIntensity`: set them on the
    controller, not on the group.
  - **Look change at spawn** (`OrbRenderBlend`, `Assets/Shared/Particles`, on `Particles`, 2026-12-21): Oxipital's
    render type is one value per group read at draw time (switching it changed every grain at once), so the change
    is made with two groups: `Orb Earth` (A, Unlit Opaque) and `Orb Earth B` (a duplicate, Unlit Additive). `blend`
    (`[Animate]`, `Show/Act5Controller.OrbRenderBlend_blend`) shares A's intensity (EarthParticles' `spawn`) between
    them, A x (1 - blend), B x blend (execution order -40, after EarthParticles); each grain keeps the look it was
    born with, so the change spreads over one particle life (21.3 s). B takes A's alpha (`shareAlpha`) and, in the
    Editor in Play, A's settings when A changes (all but its Appearance section and intensity; also the "Copy A's
    settings to B" button): give B its own look in its Appearance section only. The group the blend no longer feeds
    (A at 1, B at 0) is turned off once its particles are dead (`disableEmptyGroup`), back on when the blend moves
    towards it (checked in Play: 0 to 1, A off ~25 s later, back to 0, A on again). At spawn 1 each group is at
    the OrbVFX's 2 M capacity, so mid-transition both are full (B filled in 15 s while A still had 0.26 M): twice the
    grains for a moment. "Create B from A" builds such a pair for any other Orb Group. Finite life only. Since Oxipital 1.8.1 an Orb Group has its own `renderTransition` (seconds) and `renderTransitionMode` (Spawn = the same thing with one group: grains born during the transition take the new type); OrbRenderBlend is kept until Gamgie decides, and those two fields are not copied from A to B.
  - `Space Lighting` (`SpaceLighting`): while the act is shown, the Sun of Soledad_Main is Seleynora's light (from +Z,
    the Moon's side: `sunElevation` 0, `sunAzimuth` 180, 78812 lux, 6570 K), all `[Animate]` (`Show/Act5Controller`),
    restored when disabled and around saves; it keeps `Sun Disc` (Unity sphere, scale 11.5, `Materials/Sun Disc.mat`
    HDRP Unlit, Seleynora's lens flare: `LensFlareComponentSRP`, default SRP flare, intensity 36.36) on the light's
    axis, `sunDiscDistance` 500 m from the Earth (`showSunDisc`). It also drives the HDRI sky's exposure
    (`skyExposure`, `[Animate]`, `Show/Act5Controller.SpaceLighting_skyExposure`, 2026-12-21) in Play mode, on the act
    Volume's own copy of its profile (`Volume.profile`: the asset keeps its value; edits of the asset's sky exposure in
    Play no longer show): set it on the controller. In edit mode the profile's value shows. Checked in Play.
  - Act 5 Volume (Seleynora's look): HDRI sky `Textures/ESO_-_Milky_Way.jpg` (cubemap) at **exposure 13.11** in the profile (the
    Milky Way shows; set by Gamgie; driven in Play by `SpaceLighting.skyExposure`), **fixed exposure EV 15**, fog off (Seleynora's height fog was tied to the
    Moon's height, meaningless once recentred), bloom 0.3 (threshold 0.27, scatter 0.7, High quality, Seleynora's
    lens dirt `Textures/LensDirt02.png` at 1.4), screen space lens flare 12.71 (it feeds on the bloom: with bloom 0, as
    Seleynora's saved profile had it, neither the bloom nor the flare showed), motion blur 0.
  - Earth at the origin: the Oxipital cameras and the Ballet's particles are centred on it, so a camera closer than
    16 m to the origin is inside the Earth.

## Shared assets: the Earth, the Spaceship per act

`Assets/Shared/` holds assets used across acts. The ActControllerGenerator adds the `[Animate]` members of its scripts
to the controller of every act whose scene uses them (directly or through a prefab, from the scene's dependencies):
for example `Show/Act5Controller.EarthGlobe_month`.

- **Spaceship flight settings per act** (`Assets/Shared/Camera/ActSpaceship.cs`, 2026-11-29): put an `ActSpaceship`
  anywhere under an act root. While the act is shown (Play mode only), the Spaceship of Soledad_Main
  (`Cameras/Spaceship Camera target`, `SpaceshipMovement`) takes its `thrust`, `lateralThrust`, `verticalThrust`,
  `yawTorque`, `pitchTorque`, `rollTorque` and, with `overrideDrag`, `directionnalDrag` / `angularDrag` (the `*1D`
  gamepad inputs are untouched). All are given when the act takes the Spaceship, then only those that change on the
  act: a value Chataigne or the Inspector sets on the Spaceship itself stays until the act's own value changes (if
  Chataigne sent them continuously it would win). One act holds it at a time (highest `weight`, last enabled on a
  tie, as `SunControl`); when it changes or no act holds it, the Spaceship's own values (taken when the first act
  took it) come back first. Values are `[Animate]`: after adding the component to an act scene and saving it, run
  `Soledad > Generate Act Controllers` (adding a component triggers no compile) with the act scene open, so
  `Show/ActNController.ActSpaceship_*` exist and take the act's values; in Play mode edit them there. Ranges as the
  package (thrust 0-200, torque 0-100, drag 0-5): beyond, change `SpaceshipMovement` in Oxipital-Engine.
  Used by: Act 3 and Act 4 (on the act roots `Act3_Abyss` / `Act4_SeeThrough`, values on `Show/Act3Controller` /
  `Act4Controller`; checked in Play: a controller change reaches the Spaceship, a value set on the Spaceship itself
  stays).

- **Anti-aliasing per act** (`Assets/Shared/Camera/ActAntialiasing.cs`, 2026-12-21): on an act root, while the act
  is shown (Play mode only), `antialiasing` off (`[Animate]`) sets every HDRP camera of Soledad_Main (Main Camera, on TAA, and
  the hidden cameras the Dome projection creates under it) to no anti-aliasing; on, or when the act
  is disabled, they get their own mode back. Used by Act 5 (Gamgie: no AA in Act 5), keyed off at 0 s on the Show
  track of `Act5_Timeline` (`Show/Act5Controller.ActAntialiasing_antialiasing`). Checked in Play: all four cameras None.

- **Earth** (`Assets/Shared/Earth/Earth.prefab`): drop it in an act and scale it (radius 1 m at scale 1). Its object
  stays unrotated; `EarthGlobe` builds the globe on the child `Globe` (a UV sphere, `segments` 256 around, generated,
  never saved) and turns it every frame:
  - season: `month` (1 = 1 January ... 12.7 = 21 December, up to 13) sets the sun's declination (23.44 degrees
    tilt), the angle between the axis and the sun light (`sun`, else the directional light named "Sun"); the pole
    leans towards `poleHint` (world) as far as that angle allows;
  - day: `hour` (UTC, 12 = the sun over Greenwich) plus the time elapsed, one turn per `dayDuration` seconds (0 =
    still), accumulated from `Time.deltaTime` (deterministic Recorder renders), in Play mode (`runInEditMode` for a
    preview); `ResetDay()` restarts from `hour`. `month`, `dayDuration`, `hour`, `cloudDrift` and `ResetDay` are
    `[Animate]`;
  - clouds drift by `cloudDrift` degrees per day over the ground; the sun direction goes to the shader
    (`_EarthSunDirection`, global).
  Mesh convention (as Earth.fbx and the Earth.glb emitter): north pole local +Y, Greenwich local -X, 90 E local -Z.
- Shader `Soledad/Earth` (`Shaders/`, hand-written on HDRP's Lit passes like the Act 2 terrain): the surface is looked
  up per pixel from the direction on the sphere (round and seamless whatever the mesh; two u coordinates with their
  wrap on opposite meridians, the pixel keeps the continuous one). Ground: day map; smoothness from the water mask
  (ocean 0.78: the sun glints on the sea only, land 0.25); clouds over it (colour, opacity, smoothness 0.05); city
  lights where the sun is below the horizon (`Lights Start` / `Lights Full` sun heights), the night map's dark
  background removed (`Map Black Level` 0.1), hidden by the clouds (0.8), emission exposure weight 0 (same brightness
  whatever the act's exposure); an atmosphere rim on the day side (colour, intensity, thinness). Material
  `Materials/Earth.mat`.
- **Dissolve** (2026-12-11, like Bogota's reveal in Act 2): `EarthGlobe.dissolve` (`[Animate]`, 0 = whole, 1 = gone;
  `Show/Act5Controller.EarthGlobe_dissolve`) eats the globe from a point outwards, its front torn by a noise stuck to
  the map (`dissolveBand` 25 degrees of arc, `dissolveNoiseSize` 12, `dissolveTearing`), a glowing rim
  (`dissolveGlowColor`, exposure independent) and the surface burnt behind it (`dissolveBurn`). The hole opens facing
  the camera named "Main Camera" (`dissolveFrom` Camera) or towards `dissolveDirection` (world). Set per renderer
  through the property block (`_EarthDissolve*`), also in edit mode; alpha tested in every pass (queue AlphaTest), so
  the part gone casts no shadow. The globe is one-sided: through the hole you see space, not its inside. The Earth
  particles (Orb Earth) do not follow it.
- Textures (`Textures/`, mipmapped, anisotropic 8, u repeat):
  - `EarthDay_BMNG_December_16k.jpg`: NASA Blue Marble Next Generation, December 2004, topography and bathymetry,
    no clouds (`world.topo.bathy.200412.3x21600x10800.jpg`, 2 km/px) resized to 16384 x 8192 (Unity's largest
    texture, 2.4 km/px), BC7. Credit: NASA Earth Observatory.
  - `EarthNight_BlackMarble2016_3km.jpg`: NASA Black Marble 2016 colour (13500 x 6750), imported at 16384 x 8192
    (6750 is not a multiple of 4: uncompressed it took ~360 MB), DXT1.
  - `EarthWaterMask_GEBCO_8k.png`: from NASA's GEBCO bathymetry (`gebco_08_rev_bath_21600x10800.jpg`: land = 255,
    even the shallowest seas below), thresholded at full resolution then 8192 x 4096, single channel. Lakes count as
    land.
  - `EarthClouds_SolarSystemScope_8k.jpg`: Solar System Scope 8k clouds (CC BY 4.0: credit Solar System Scope),
    single channel. NASA's Blue Marble cloud layer is no longer online.
  Sharper still would need NASA's 500 m tiles (eight 21600 x 21600 per map) split over several textures; AI
  upscaling would invent coastlines. Next: a separate cloud shell (parallax, shadows on the ground), a real
  atmosphere halo beyond the limb.

## Film workflow: perform, then render

The film is rendered offline, slower than real time, so it cannot be driven by Chataigne live. Each act is
performed live with Chataigne (gamepad for the camera, Leap for the hands) against the recorded music at preview
resolution, the values reaching Unity are recorded into a Timeline, then Unity Recorder renders that Timeline at full
resolution (image sequences for Resolve). Camera moves can also be written directly in the Timeline. Keep VFX seeds
fixed so re-renders match. Inputs that are not recorded (Leap, Spout, optical flow) do not reach the film.

**One Timeline per act**, under `Film` in `Soledad_Main_Film` (a root object, outside `Root Scene`: not in Chataigne):
`Film/ActN_Timeline` (PlayableDirector, Play On Awake off, Wrap Mode Hold, `FilmTimeline`) plays
`Assets/Acts/<ActScene>/Timeline/ActN_Timeline.playable` (60 fps, fixed length, 60 s until set). Three groups:
- `Show`: an Animation track on `Show` (its Animator drives `Show/ActNController`, the act's `[Animate]` values) and
  anything else common to both formats.
- `Camera 16:9` and `Camera Dome`: the camera keyed apart for each format (an Animation track on
  `Cameras/Camera Controller`: camera type, fov, noise...; add tracks on the camera targets as needed, e.g. Act 2's
  `Spline Camera target`), plus a `Recorder` track: 16:9 records the main camera at 3840 x 2160, Dome records
  `Dome Output Texture` (the DomeMaster, 4096 x 4096), EXR (half float, sRGB, Zip) into
  `Recordings/<ActScene>/16x9|Dome/` (not in git).
**Dome cameras = 16:9 (2026-12-27)**: in all five acts the camera tracks of `Camera Dome` were replaced by exact copies of
the `Camera 16:9` ones (keys, tangents, clip timing, extrapolation), the starting point of the Dome version. Each copy is
its own clip, stored in the `.playable` (Act 3's too: its Dome no longer shares `Act3_Timeline_CameraPath.anim`), so
from there the two formats are edited apart. An AnimationClip copied by script (`Instantiate`, `CopySerialized`) is saved with
empty `genericBindings`: set its curves again (`AnimationUtility.SetEditorCurves`) before saving.
`Film` (`Assets/Scripts/Show/Film.cs`) holds the switches: `format` (Flat / Dome) is the output of the whole project,
live show included: it switches the main camera's `CameraProjection` (see Dome; also live, during Play: the
Timeline keeps its place) and mutes the other format's camera group in all five Timelines (the
assets change: commit them in the format you work in). `record` unmutes the Recorder tracks (off: Play is a
preview, nothing written). It is an **armed record** (`FilmRecordDisarm`, `Assets/Scripts/Show/Editor`; Arm Record
button of the `Film` inspector, red while armed): when a Play session that had it on stops, it turns itself off and
mutes the Recorder tracks again, so the next Play cannot overwrite the frames just rendered. Scenes are always saved
with it off (put back on right after a save while armed), so Unity never reopens armed and disarming needs no save.
Unity can restore the scene from its Play backup (armed) a few updates after Play stops, so the disarm is repeated
over the two seconds after Stop (a `delayCall` registered on EnteredEditMode never ran; arming within those two
seconds is undone). In a preview `FilmTimeline` plays the director on the audio clock (DSPClock), so the
picture stays on the sound (the Act 1 Timeline holds the temporary soundtrack) even when frames are slow; with `record`
on, game time, stepped one frame at a time by the Recorder. `playTimelines` (off for the live show): in Play mode the Timeline of the shown act
plays from its start (`ShowController.ShownAct`, so open the act scene next to Soledad_Main, then Play);
`FilmTimeline.TryGetClock` is the **film clock** for act scripts that must repeat exactly (Act 3 bulbs): the playing
Timeline's time (0 while it is held at its start or not started yet; false with no Timeline, run on game time then),
smoothed on the frame time in a preview (the audio clock moves by ~20 ms buffers), exact during a Recorder render; its
second overload also gives the director's own time, to schedule against the values the controllers receive.
`rideSpline` first waits for the act's path and restarts the Spline camera ride; the first image is then a cut
onto the Timeline's start (keys at 0 evaluated at once, the ride reset again and made to ride in that frame from
just below its start, the Spline camera updated once with a negative deltaTime, Cinemachine's brain reset) (after `Prioritize()` on the shown camera, 2026-12-22: Cinemachine re-sorts a new priority only
  in that camera's own Update, so Act 3 still blended 8 s from the Orbital camera, rolled over and rising from the
  origin, then jumped onto its path at 6.4 s): before,
the brain showed the Orbital camera it had picked before Oxipital raised the Spline camera's priority and blended from
the origin to the path over `cameraTransitionDuration` (8 s); then the ride by progress read the jump from the
distance left at load (1.7 km) back to 0 as a move backwards and looked behind, turned round once the progress rose
and the bank (17) rolled the camera 60 degrees for 3 s; and the camera's Rotation Damping (3.9) started 6 degrees
off (`PreviousStateIsValid = false` does not skip a component's damping, only a negative deltaTime does). The
director is then held at 0, the camera at the start, until Oxipital's meshes are loaded (`MeshLoader.isLoaded`, also
when recording) and, in a preview, `steadyFrames` (10) frames in a row take under `steadyFrameTime` (0.1 s) of real
time (at most 20 s, counted once the meshes and held content are ready; those have 180 s, a render's frames are slow): on the audio clock the loading hitches counted, the preview started 2.5 s in and skipped 1.6 s
more when the meshes came. `Soledad > Build Film Timelines`
(`FilmTimelineBuilder`) creates whatever is missing (Film, timelines, groups, tracks, bindings, Animators), moves
earlier root tracks into the groups (on Show into `Show`, others into `Camera 16:9`, copied into `Camera Dome`), and
stretches the Recorder clips to the Timeline: run it again after changing a Timeline's length.

### Takes: recording what Chataigne drives into the Timeline

`TakeRecorder` (`Assets/Scripts/Takes`, generic, meant to move into the Oxipital packages once proven) records values
in Play mode into Animation clips on the Timeline that is playing, at the Timeline's time, so a camera flown live
with the gamepad is replayed, edited in the Animation window and rendered like any keyed animation. Editor only.
- Start / stop: `record` (exposed to OSCQuery: `Root Scene/Take Recorder`, a gamepad button in Chataigne),
  `ToggleTake()`, or the Record button of its inspector. The take starts where the Timeline is (play from 1:20, record:
  a punch in at 1:20), stops with `record` off, at the end of the Timeline or when Play stops.
- What: `targets`, each a component and its members (inspector: pick the component, "Add member"): serialized fields
  (float, int, bool, enum, Vector2/3/4, Color; `*` = all of them, e.g. a whole `ActNController`), and on a Transform
  `position`, `rotation`, `scale` (local). Modes: Record, Angles (unwrapped; a Vector3 of Euler angles kept continuous
  through the poles), Constant (`value` keyed over the whole take, `liveValue` set when the take starts).
- While recording, every track of the Timeline bound to a recorded object is muted (previous takes, keyed values), so
  the live control has the hand; they come back at the stop. Values are sampled in LateUpdate (after physics
  interpolation and the Timeline); times are the director's, smoothed on the frame time (on the audio clock its time
  moves by audio buffers of about 20 ms). No allocation while recording up to `reservedSamples` per curve.
- Result (`TakeWriter`, editor): a group `<takeName> Take NN` under `timelineGroup` (a camera group follows `Film.format`),
  one Animation track per recorded object named by its scene path, its clip in `<Timeline folder>/Takes/`
  (`Act2_Timeline_Camera_Take03_<object>.anim`). Keys are reduced: smooth tangents from the recording, the fewest keys
  whose curve stays within `tolerance` (1 mm) / `angleTolerance` (0.02 degree) of every sample (a 9 s test flight: 20 to 50
  keys per curve). int and enum go through discrete bindings, whose keys hold the integer's bits (a float binding
  wrote 1.0's bits, 1065353216, into the enum). A later take overrides earlier ones where it has keys. After its end a
  take holds its last values, unless an earlier take goes on (punch in: then nothing outside itself); before its
  start it gives the hand to the tracks below, unless it starts at 0. A punch in cuts at both ends where the new
  flight left the old one: give its clip an ease in / out to blend. Change the extrapolation in the clip's inspector
  if needed.
- Bindings: takes are written in Play mode; the Timeline asset keeps them, but the director's bindings (and an
  Animator added meanwhile) are scene data Unity drops when Play stops. `TakeWriter` binds the take tracks again before
  and after Play, when a scene opens and after a script reload (menu `Soledad > Takes > Repair Take Bindings`), and
  `TakeRecorder.Start` binds what is still missing for the Play session: save the scene after a session of takes.
- Camera preset (Soledad_Main_Film, `Take Recorder`, takes named `Camera`, group `Camera 16:9`/`Camera Dome`): the
  Spaceship target's Transform (position, rotation), `SpaceshipTakePlayback.followTransform` (constant 1, live 0) and
  the Camera Controller's `cameraType` (constant Spaceship), `fov`, `cameraNoiseGain`, `cameraNoiseFrequency`.
  `SpaceshipTakePlayback` (on `Cameras/Spaceship Camera target`, with an Animator): while `followTransform` is keyed on,
  it puts the spaceship in manual control fed with its own Transform before each physics step and turns the
  rigidbody's interpolation off, so the Timeline alone places the camera at every frame (the spaceship's manual
  control sets the rigidbody at 50 Hz: a 60 fps render would have stepped; interpolation put the old pose back while
  the Timeline was paused). Checked in Play on Act 2: camera on the recorded curve to 0.1 mm, also paused, and a punch
  in overriding only its own span.
- Switching the camera type at the start of a take blends over the Camera Controller's `cameraTransitionDuration`
  (8 s in Act 2): be in Spaceship before recording.
- **Take to spline** (`Soledad > Takes > Convert Camera Take To Spline Path`, `Assets/Scripts/Takes/Editor/
  TakeToCameraPath.cs`): turns the last Spaceship camera take of an act Timeline (selected director, or the act of the
  open `ActCameraPath`) into an editable Spline camera ride: the act's `ActCameraPath` spline with the fewest knots at
  recorded positions (auto tangents) within `PositionTolerance` (0.5 m), `progress` keys within `ProgressTolerance`
  (1 m along the path; distances measured along each curve, a Bezier's parameter does not follow distance) and
  `SplineCameraLook` angles within `AngleTolerance` (3 degrees); a "Spline Camera target" track per camera group
  (`<Timeline>_CameraPath.anim`), the Camera Controller keyed to Spline (`followZOffset` 0, the take's fov and noise),
  the take muted, the FilmTimeline set to `rideSpline`. Re-running overwrites the path and its keys. Keys: seeded
  through the samples where the curve is worst, then each removed if the rest still fits once values and slopes are
  solved by least squares over every sample (free tangents, few keys; adding keys to a least-squares fit instead
  stalled, piling keys next to each other). Yaw and roll are fitted as their sum and difference on shared keys: near
  pitch +-90 only one of those shows, and yaw and roll fitted apart missed by different amounts, a wobble in Act 3's
  turn (angular acceleration 114 degrees/s2 instead of 28). `LookRetimeSource` / `LookRetimeTarget` (with
  `LookRetimeEaseStart` / `End`) move the look in time against the path (static fields, set from a script before
  `Run`; Act 3: 68.65 -> 64.3, ease 55 to 60.5). Measure angular speed with the quaternions' vector part
  (`2 asin |v|`): `Quaternion.Angle` returns 0 below about 0.1 degree, so per-frame speeds under ~6 degrees/s read 0.
  `ActCameraPath` (act side) hands its spline to the Spline camera in Play mode and previews the Timeline's progress in
  the Game view outside Play (solo Cinemachine camera, like Act 2's preview). `SplineCameraLook` (on `Spline Camera
  target`, execution order 50) overrides the Spline camera's rotation by `weight` with world Euler angles, in
  LateUpdate after `SplineMovement` and before Cinemachine's brain (100), and in FilmTimeline's start cut (after
  `RideNow()`). **A ride by progress is in LateUpdate since Oxipital 1.7.10**: in Update it read the progress before
  the Timeline's Animator wrote the frame's value, so the camera was one frame late; with uneven frames (12 to 35 ms in
  Act 3 looking at the lights, 63 to 67.5 s) it moved the previous frame's distance, short on a long frame and long on
  the next (2.4 then 12 m/s at a steady 4 m/s): a judder of the image while the look was on time. Checked in Play
  with 1.7.10: the camera 0 mm from the frame's progress, steps in proportion to the frame times (Act 2 too, which
  rides by progress).
- A take that records the Spaceship takes it **out of manual control** when it starts (`TakeRecorder.TakeStarted`,
  handled by `SpaceshipTakePlayback`): a Timeline can key a manual start position (Act 3), and Chataigne's sync data
  reads `manualControl` then (on at the Timeline's hold at 0) and never sends it back, so the gamepad did not fly.
  For the same reason the flight settings Chataigne does not send live in the scene: Spaceship `directionnalDrag`
  0.756, `angularDrag` 0.776 (Gamgie's Chataigne values, 2026-11-28; they were 0, and the sync gave Chataigne 0).
- Chataigne's sync data copies Unity's values at that moment: sync once the Timeline plays, not during its hold at 0.
- `FilmTimeline` cuts to the camera keyed at the Timeline's start for every act (type, Spaceship manual position or
  take), with no Cinemachine blend: the scene is often left on another camera (Spline after Act 2, kilometres away)
  and the brain blended from it over `cameraTransitionDuration` (8 s).

## Commits

`.asset`, `.glb` and other binaries go through Git LFS (`.gitattributes`). Commit act scenes together with any new
`.meta` files. Never commit `Library`, `Temp`, `Logs`, `UserSettings` or the generated `.csproj` / `.slnx` files
(already in `.gitignore`).
