# Protogen Systems Camera Overlays

A Pulsar client plugin for Space Engineers (built for Sigma Draconis Expanse 2). It draws the 3D Star Map's feed
overlays over three pictures:

| Picture | Needs | How it is drawn |
|---|---|---|
| A camera block's own full-screen view | nothing | game sprites over the screen |
| LCDs showing a camera | the **Camera LCD** plugin | blended into the LCD's texture right after Camera LCD draws the camera |
| The target window | the **Target View** plugin | game sprites over the window, inside its border |

Camera LCD and Target View are optional. Each is found by name when the game starts; without one, its overlay simply
doesn't appear. Nothing in either plugin is changed.

**On Linux** (Pulsar's native Linux build) everything works except the overlay on Camera LCD screens and the second
screen: both need Windows (GDI+ and WinForms), so there they're left out and the settings have no 2nd Screen tab.

Previews of every style are in [previews/styles.png](previews/styles.png) (left of each pair: a locked target in view;
right: none).

![Every overlay style, with and without a locked target](previews/styles.png)

![The Tynan style](previews/tynan.png)

## Install

Pulsar → Plugins → **Protogen Systems Camera Overlays** → enable, restart the game. For a local build, run
`Deploy-LocalDev.ps1` (with the game closed), then enable it under Pulsar's local plugins.

**Bugs, questions and feature requests:** join the [Protogen Systems Discord](https://discord.gg/7385kKGj8T), or open an
[issue on GitHub](https://github.com/DrummDrumm/ProtogenCameraOverlays/issues). For a bug, say what you were doing and what happened, and
add a screenshot or your game log if you can (check the log for personal details before posting it).

## What the overlay shows

- The camera's name (Target View's window reads `TARGET`, never the grid's name).
- **Range only to a target your ship has already locked** (the game's lock, or Target View's), and only while the
  camera looks at it. With no lock the marks are dim and the range reads `----`. The plugin finds and measures nothing
  itself, so it gives no information the client didn't already show.

## Crosshair on forward cameras

A camera that looks the way the ship flies gets a themed crosshair in the middle of its picture (full-screen view and
Camera LCDs). "Forward" is the ship's seat (main cockpit, else the seat in control, else any cockpit), within 2 degrees.
Previews: [previews/crosshairs.png](previews/crosshairs.png).

![The crosshairs](previews/crosshairs.png)

With **Fixed railguns** on, the crosshair is tied to the ship's fixed railguns (`sdx_railgun...Fixed`) that fire the
camera's way:

- brackets mark the window the guns steer inside on their own (5 degrees each way, as the SDX2 Weapons mod defines all
  five fixed railguns), labelled `RAIL` and the number of guns;
- with a locked target, a small diamond marks where the guns' own line lands at that range (the offset between camera
  and guns only shows at close range), and the brackets read `IN ARC` while the target is inside the window and within
  the guns' 10 km reach.

That much is geometry from your own ship's blocks. Guns on subgrids aren't counted.

With **Live gun state** on, WeaponCore is asked about those railguns through its own mod API (read only):

- `RDY`, `1/2 RDY` or `NOT RDY` after the gun count. "Ready" is WeaponCore's own answer: working, loaded and
  charged. With no gun ready the window stays dim;
- a small widget per gun in a row under the reticle, in the theme's own shape (round for Tachi, a bar for UNN, a
  hexagon for Protogen, a diamond for OPA, a block for Belter, a square otherwise) and colours:
  - solid, bright: **ready**;
  - outlined with a core: **loaded**, but it can't fire yet (charging, heat, switched off);
  - outlined with a dot: **loading**;
  - outlined in the theme's warning colour and struck through: **empty**;
  - a dim outline: not ready, cause unknown.

  Loaded, loading and empty come from WeaponCore's own weapon object (its round count and reload flag), read by name
  like the targeting settings below; if that can't be read the widgets show only ready or not ready;
- `TRACK` while a gun holds a target of its own;
- the diamond moves to where the barrels really point (at the locked target's range, else 10 km out), so you see the
  guns steer inside their window. A dot fills it while a gun tracks.

The barrel's line also settles which way each railgun block fires, so the window no longer rests on a guess about the
block's orientation. Without WeaponCore (or if it doesn't answer) the crosshair stays as described above. It does not
show a lead point, and it never sets, aims or fires anything.

## Zoom and gun details on cameras

With **Zoom and gun details** on, the lower left of a camera's picture (full screen and on LCDs) shows:

- `ZOOM 250%` - how far the camera is zoomed in over its widest view (`100%`: not zoomed);
- a line for each fixed railgun firing the camera's way (up to six), for example
  `RAIL 1   RDY   TRACK   AUTO   SUB ANY` (just `RAIL` for a single gun): its state (`RDY`, `LOADED`, `LOADING`,
  `EMPTY` or `NOT RDY`) and `TRACK` (with **Live gun state** on), and that gun's own fire control mode and subsystem
  from its terminal.

The railguns' window round the crosshair is dropped when you zoom in past it (it would be bigger than the picture), and
its `RAIL xN` label goes with it; these lines stay.

**Camera Panning mod (on SDX2).** That mod pins each camera's zoom limits to the view it wants and moves them only for
the mouse wheel, so the game's controller zoom did nothing. While a controller's zoom in or out is held, the plugin
moves the mod's zoom the way the wheel does, smoothly; the zoom readout measures from the mod's stored widest view.
Without the mod, the game's own zoom is left alone.

**Camera panning.** Whether a camera can pan (Alt + mouse in newer game builds) is set on each camera block in the
terminal: untick "Enable panning" on cameras that should stay pointed straight ahead. The Camera Panning mod doesn't
read that checkbox, so the plugin makes it obey: a camera with panning unticked can't be panned with the mod either,
and a pan already made goes back to straight ahead.

## Targeting in the target window

With **Targeting readout** on (and WeaponCore in the world), Target View's window also shows, on a strip near
its bottom edge:

- one line each for `RAIL` (railguns), `TORP` (torpedo launchers) and `PDC` (point defence), for example
  `RAIL x2   1/2 RDY   PAINTER   SUB POWER`:
  - `xN` - how many of that kind the ship you fly has (subgrids not counted). A kind it doesn't have reads `----`;
  - `RDY`, `n/N RDY` or `NOT RDY` - how many WeaponCore says are ready to fire (working, loaded, charged). Left out if
    WeaponCore's mod API doesn't answer;
  - the fire control mode set in their terminals: `AUTO`, `MANUAL`, `PAINTER`, or `MIXED` when they differ;
  - `SUB` - the subsystem they are set to go for: `ANY`, `OFFENSE`, `UTILITY`, `POWER`, `PRODUCTION`, `THRUST`,
    `JUMPING`, `STEERING`, or `MIXED`.

  Kinds are told apart by block type (`sdx_railgun...`, `sdx_torpedo...`, `sdx_pdc...`); other WeaponCore weapons
  aren't listed.

Under the window sits a row of small icons, one per listed weapon (railguns first, then torpedoes, then point defence,
with a gap between kinds). Each kind has its own shape - a railgun is an upright barrel with two prongs, a torpedo
launcher a pointed dart, a point defence gun a round turret - and the colours are fixed so they read at a look:

- **green**, solid: ready to fire;
- **amber**: loaded but can't fire yet (a core), or loading (a dot);
- **red**, struck through: empty;
- **grey**: broken, switched off, or not known.

The icons sit centred under the window, in one row while that fits at full size. When it does not - a ship with 2
railguns, 4 torpedo launchers and 12 point defence guns, say - each kind the ship has gets a row of its own, so the
icons stay full size; only past that do they shrink to stay within the window's width (64 at most).

**Railgun ready notice.** When one of the ship's railguns becomes ready to fire (reloaded, recharged, switched back
on), `RAILGUN READY` appears just above the reticle (the middle of the picture) in the camera view, of Camera LCD screens showing that ship's cameras,
and of the target window, for about two and a half seconds. With several railguns it reads `RAILGUN READY  1/2` while
others are still loading and `RAILGUNS READY` when the last one is. It follows every railgun on the ship, fixed or
turreted, and is checked twice a second. Turn it off with **Railgun ready notice**.

**Weapon icons** picks how they are drawn:

- **Plain shapes**: the barrel, dart and circle above.
- **Silhouettes**: in the manner of the 3D Star Map's ship icons - a twin-rail railgun, a finned torpedo and a point
  defence turret seen from above, muzzle up, outlined in the state's colour and filled by state (strong ready, lighter
  loaded, faint loading, outline only otherwise).
- **Block previews**: each weapon's own block picture from the game (the one in the build menu), so an MCRN turret
  and an OPA one look different. The picture is tinted with the state's colour and dimmer the less ready the weapon
  is. These icons are about twice the size, so a ship with many weapons goes to a row per kind sooner.

**Heat.** A weapon with heat in it (the point defence guns, in practice) has a thin bar under its icon that fills as it
heats, with a notch where trouble starts:

- pale: firing freely. The notch is at 80%, where WeaponCore starts to cut the gun's rate of fire.
- orange, and the icon with it (`HOT`): heat is slowing its fire. This lasts until it has cooled below 40%.
- red, with a flame in the icon (`OVH`): overheated and silent. The notch moves to the level it must cool to before
  it fires again (82% for most), so the bar shows how long that will be.

A gun that is switched off keeps its heat: SDX2's point defence guns only cool while on. The `PDC` line in the window
counts them too (`2 HOT   1 OVH`). The heat is WeaponCore's own figure on your client, which the server corrects every
couple of seconds.

With **Weapon icon letters** on, each icon has its state under it in a few letters: `RDY` ready, `LD` loaded, `RLD`
reloading, `MT` empty, `NR` not ready, `OFF` off or broken, `HOT` slowed by heat, `OVH` overheated. The icons spread out to make room; if they have shrunk too
far for the letters to be read, the letters are left out.

When you have painted a point on the target (Target View's painter key, or WeaponCore's own), a small bracketed
crosshair marks that point in the window with `PAINT` and the name of the block there. It is bright while at least one
weapon is in painter mode, dim otherwise. **Painted point** picks the mark and the name, the name only (a dot marks the
spot), or nothing. When the painted block is damaged past working the name reads `DISABLED`, and `DESTROYED` once it
is gone.

**Ammo bars.** Under each weapon icon, a bar for how full its magazine is: amber when a quarter or less is left, an
amber outline while it reloads, red when empty. Give a weapon a short name over its icon (and in the camera's gun lines)
with a line in its Custom Data: `overlay label = RG1` (up to 4 letters).

**Railgun aim gauge.** Above the weapon icons, where the locked target sits against your fixed railguns' line as your
seat sees it: brackets for the 5 degrees each way the guns steer on their own, `IN ARC` when the target is inside them
and in reach, and a pointer at the edge when it is further off. For flying in third person.

All of this is your own ship's settings and your own painted point. It does not show which block a weapon in auto mode
has picked, and nothing about the target beyond the name of the block you pointed at. These settings aren't in
WeaponCore's mod API, so they are read from WeaponCore's objects by name (as Target View does for the painted point);
if a WeaponCore update renames them, that part of the readout goes blank rather than wrong.

## On Virtual Displays' camera screens

With the **Protogen Systems - Virtual Displays** plugin loaded, the camera overlay is also drawn on its in-cockpit
camera screens (a camera block or a camera group), instead of their plain frame and crosshair: the frame style and
theme, the range to a locked target, the crosshair and the camera details, as set for the camera view here. The
screen's caption is used for the name (*CAMS 2/3: CAM B* on a group screen). Turning off the camera view (or the
plugin) gives the screens their plain frame back. Virtual Displays turns those pictures so the seat's up is up, and the
crosshair and gun marks are placed on the turned picture. Its *CAM - Target camera* screen gets the target overlay too, with the weapon icons along the bottom of the picture. Without Virtual Displays nothing changes.

## Nose marker in third person

In a seat in third person, the game's crosshair isn't where the ship points. A marker (a ring with wings and a fin, in a
theme's shape) shows where the ship's nose (the seat's forward) points. It doesn't show in first person, in camera views
(the crosshair is there) or with the HUD hidden. Its style is set apart from the crosshair's.

## HUD strips

While you fly a ship with WeaponCore weapons (in its seat, a turret or a camera), two small panels sit above the
toolbar, whether or not anything is locked:

- **Weapon strip**: an icon per railgun, torpedo launcher and point defence gun, the same icons as under the target
  window. Green ready, amber loaded or loading, red and struck through when empty, grey off. Each has its ammo bar
  (with **Ammo bars** on), heat bar, letters (with **Weapon icon letters** on) and Custom Data label, drawn in the
  **Weapon icons** style.
- **Ammo on board**: each kind of ammo your weapons load now, and how many of it are on board: in every inventory of
  the ship and the grids fixed to it by rotors, pistons and hinges, the weapons' own included (a ship docked by
  connector doesn't count). Amber when there aren't enough for one more full load in every gun that uses it, red
  `NONE` when there are none. Energy weapons don't use ammo and aren't listed. Counted once a second.

**HUD strips** in the settings turns either or both on (both by default). Drag them in the Target View preview, or
move them from Virtual Displays' HUD tab; the other Protogen plugins' previews show where they are. They hide with the
HUD (Tab), under menus and under a Star Map's full-screen map, like the rest of the overlays.

## On a second screen

The **2nd Screen** tab puts up to three windows on another monitor. They share it with the other Protogen plugins'
second-screen windows (3D Star Map, Route Planner, Damage Control, Docking Solutions, Virtual Displays): one row of
buttons across the top shows or hides each window, and the same layout editor moves and sizes them. Each window is off
until you switch it on under **Windows**, which lists every plugin's windows. They need a second monitor and never open
on the one the game is on. Windows only: on Linux there's no second screen and no 2nd Screen tab.

- **Target View**: Target View's own picture of your locked target, copied from the game (5 to 30 times a second,
  **Picture rate**), with the overlay over it. Under **Target View shows**, each part is on or off by itself: the target
  picture, the overlay marks, the range, the fire control lines, the painted point, the railgun aim gauge, the railgun
  ready notice and the weapon icons. The look (theme, style, icon style, letters, ammo bars) is the Settings tab's
  for Target View. The picture is only as sharp as Target View's window in the game, so make that bigger for a
  sharper one; it needs Target View showing a target. With its key under **Hide until needed** on, the window stays away until it does.
- **Weapon Status**: an icon per weapon, as large as the window fits.
- **Ammo on Board**: the ammo your weapons load and how much of it is on board, as large as the window fits.
  **Hide until needed** keeps either away until you control a ship with weapons.

Each window has its own **Monitor** setting; **Fill their place** applies to all three. Windows get a size that suits
what they show and snap to a grid. With more than one monitor to use, a strip above each window sends it to the previous
or next one, or hides it. The tab's preview shows a whole second screen (one at a time) with every plugin's window as a box (these amber, the others blue): drag a box to move it, an edge or corner to size it, the wheel
to scale it, right-click for its automatic place; **Edit on 2nd screen** does it on the monitor itself. The windows
never take the focus from the game, and a touch on them doesn't steer the ship. Block-preview icons are drawn as
silhouettes there (the game's icon pictures stay in the game).

## Settings

Pulsar's **Config** button, or **Ctrl+Alt+O** in game. Saved to `ProtogenCameraOverlays.ini` in the game's user data folder, under `Storage`
(normally `%AppData%\SpaceEngineers\Storage`). The **Help** tab has short instructions, and the **Discord** button opens the
server.

- Switches for each of the three pictures.
- **Follow the 3D Star Map**: takes the theme, the overlay style picked for it and the overlay colours from the 3D Star
  Map plugin's settings (`SDX2_SystemMap.ini`, read only). Without that file, or with this off, the theme chosen here
  is used (Protogen by default). Picking a theme here turns this off.
- A style of marks per picture: the theme's own, or any of Tachi nested lock, Tachi side arcs, UNN plot ring, Belter
  mark box, Belter scrap reticle, Protogen hex lock, Protogen lock ring, OPA contact box, Tynan, Classic corners, Classic rulers.
  **Tynan** is the OPA Tynan's camera HUD: a gold notched frame with the camera's name on a plate at the bottom,
  numbered tabs down both sides, a grey tracking box, an orange triangle in the middle (bright with a lock), status
  pills and a small wave panel. It keeps its own gold, blue and orange whatever the theme. Preview:
  [previews/tynan.png](previews/tynan.png).
- Screen noise, opacity, how often LCD overlays are repainted (2 to 20 a second), and whether to show the range.
- **Crosshair** and **Nose marker**: off, the theme's own shape, or another theme's, each set on its own; the railgun
  tie-in and live gun state.
- Zoom and gun details (on cameras).
- Targeting readout (in the target window), letters under the weapon icons, ammo bars, the railgun aim gauge and the
  painted point.
- **HUD strips**: the weapon strip, the ammo on board, both or neither.
- The **2nd Screen** tab: see [On a second screen](#on-a-second-screen).

The preview stands for your whole screen. On **Camera view**, drag the camera frame (where the marks, gun lines and
readouts sit) to move it, and its corner to resize it. On **Target View**, drag Target View's window the same way; that
is saved in Target View's own settings, as if typed into its config. The HUD strips are drawn there too, with stand-in
weapons and ammo; drag one to move it. The Target View preview also outlines where other
Protogen plugins' panels and the game's own HUD sit (blue and grey; dashed for ones that come and go), so you can keep
them apart. Camera Overlays reports Target View's window, its HUD strips and its own weapon icons and gun lines the same way to the
other plugins, and Virtual Displays' HUD tab can move Target View's window and the HUD strips too.

### One LCD on its own

Add a line to the LCD's Custom Data, beside the camera name Camera LCD reads:

```
overlay = off
overlay = ProtoHex
overlay theme = Tachi
```

`overlay` takes a style name (as listed above, or its short name such as `TachiArcs`), a theme or faction word
(`mcrn`, `belter`, `opa`...) for that theme's own style, or `off`.

## Building

```powershell
dotnet build ClientPlugin\ProtogenCameraOverlays.csproj -c Release
```

```powershell
dotnet run --project Tests -c Release -- previews
```

```powershell
.\Deploy-LocalDev.ps1
```

The first builds both the .NET Framework 4.8 (Pulsar Legacy) and .NET 10 (Pulsar Interim) plugin. The second runs the
offline checks and renders the previews. The third copies the Interim build to Pulsar's `Local` folder; then tick
**Protogen Systems Camera Overlays** in Pulsar's plugin list and restart the game.

```powershell
dotnet build ClientPlugin\ProtogenCameraOverlays.csproj -f net10.0 -c Release -p:LinuxCheck=true -o "$env:TEMP\CameraOverlaysLinux"
```

This compiles the plugin the way Pulsar does on Linux (`LINUX` defined, no WinForms or GDI+) without deploying it.
Files that need Windows are wrapped in `#if !LINUX`, and `LinuxStubs.cs` stands in for them there.

## Layout

- `Core/` has no game references: the overlay drawing (`DestOverlay.cs`) and themes (`MapTheme.cs`), copied from the
  3D Star Map so this plugin stands alone, plus the settings.
- `ClientPlugin/` is the plugin: `ScreenFeeds.cs` (camera view, Target View), `LcdFeeds.cs` (Camera LCD),
  `Links.cs` (finding the two other plugins), `Guns.cs` (forward cameras and railguns), `WcLink.cs` (WeaponCore's
  mod API), `Targeting.cs` (fire control settings, the painted point, the weapons and ammo for the HUD strips), `SettingsScreen.cs`, `HudAreas.cs` (its part
  in the shared HUD areas; `HudAreasApi.cs` and `HudAreasVanilla.cs` are copied from Virtual Displays),
  `SecondScreen.cs` and `SettingsSecond.cs` (the second-screen windows and their tab), `TargetGrab.cs` (copies Target
  View's picture for them) and `SecondScreenHub.cs` with `SecondScreenKeys.cs` (the shared Protogen second screen, copied unchanged but
  for their namespace).
- `Tests/` is the offline check and preview renderer.

## Changes

**0.2.1**
- Text players read now says "3D Star Map" instead of "System Map".
- HUD strips: the ship's weapons (ready, loading, empty, ammo and heat) and the ammo on board, above the toolbar
  whenever you fly the ship, each optional and movable.
- A Help tab and a Discord button in the settings window.
- A second screen: Target View's picture with its overlay (each part on or off), the weapon icons and the ammo on
  board, each in its own window on the shared Protogen second screen, set up on a new 2nd Screen tab.
- Linux: the plugin now loads on Pulsar's native Linux build, without the Camera LCD overlay and the second screen
  (both Windows only).

**0.2.0**
- The overlays hide while either Star Map's full-screen map is open (the SDX2 Star Map mod's or the 3D Star Map
  plugin's) and while a menu or another window is in front, as the other Protogen plugins do. Chat doesn't hide them.
- Drydock's grey and white backdrops work again: the overlay's draw hook is added after every plugin has loaded.
- Target View's window no longer flickers across the whole screen in other plugins' HUD previews.
- Third-person nose marker, themed like the crosshairs and set on its own.
- The settings preview is the whole screen: drag the camera frame or Target View's window, or a corner to resize.
- Ammo, the railgun aim gauge and the painted point on the Target View strip; clearer labels.
- A point-defence gun whose missile target has just ended reads as not tracking.
- Camera Panning link across worlds, and the mod's "Enable panning" setting is obeyed.

**0.1.0**
- First release.

## Disclaimer

Protogen Systems is an unofficial fan project. I made these plugins for my own personal use on the Sigma Draconis
Expanse 2 server; they are free, and anyone is welcome to use and enjoy them. The name is a nod to *The Expanse*.
This project is not affiliated with, endorsed by or sponsored by the creators or rights holders of *The Expanse*,
Keen Software House (Space Engineers), or the Sigma Draconis server. All trademarks belong to their respective owners.
