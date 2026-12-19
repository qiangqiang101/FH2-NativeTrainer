# FH2-NativeTrainer

A trainer menu for Forza Horizon 2 on PC, written in VB as a hosted mod (a DLL) for
[FH2ModPlatform.NET](https://github.com/qiangqiang101/FH2-ModPlatform.NET). The game draws the menu itself, on the
platform's HUD layer, in FH2-EventLab's style. It's also a working tour of the SDK: most of its items call one SDK
member each.

## Needs

- FH2 Mod Platform 2.9.1 or later (the HUD canvas). On an older platform it falls back to DebugOverlay, which works
  only in borderless or windowed mode.
- FH2ModPlatform.NET 0.14.0 or later.

## Install

Download `NativeTrainer-<version>.zip` from the [Releases](../../releases) page and unzip it into the game folder
(`azimuth-windows`). It puts the trainer in `fh2-mods-dotnet\NativeTrainer\`, and a copy for Fast & Furious in
`fh2ff-mods-dotnet\NativeTrainer\`.

Or build it yourself (see [Building](#building)) and copy everything in `NativeTrainer\bin\Release\net10.0\`
(`NativeTrainer.dll`, `.deps.json`, `.runtimeconfig.json` and `.pdb`) into `fh2-mods-dotnet\NativeTrainer\`.

### Forza Horizon 2 Presents Fast & Furious

The trainer runs in the Fast & Furious standalone too, with FH2 Mod Platform 2.10.0 or later and a
FH2ModPlatform.NET that supports it: the release zip has a copy in `fh2ff-mods-dotnet\NativeTrainer\` (or
`sh install.sh <azimuth dir> ff` builds it and copies it there). Fast & Furious has one map and a
career of its own, so travelling between maps, the places lists and "Route to nearest" aren't in its menus. Turning traffic off doesn't clear it there yet.

A running game reloads the DLL by itself. One exception: the game keeps the HUD canvas of the copy it started with, so
after a change to the menu's layout (`CanvasXaml`), restart the game. Until then the reloaded copy draws with
DebugOverlay and says so.

## Keys

| Key | What it does |
|---|---|
| F4 | Opens or closes the menu (rebind it on Pause > MODS > YOUR MODS > NativeTrainer) |
| Num8 / Num2 | Up / down |
| Num4 / Num6 | Changes a value |
| Num5 | Selects |
| Num0 | Goes back |

## Menus

- **Player:** credits, skill points, XP, wheelspins and the wheelspin prize scale.
- **Car:**
  - God mode (repairs the car every half second), repair, headlights, beams in daylight, indicators.
  - Doors, roof and other parts; dents on any side, at any strength.
  - AI driving in a race, exhaust flames and backfires.
  - **Spawn a car:** pick any car by manufacturer, then:
    - *Spawn it ahead*, parked or as traffic.
    - *Drive it* in place, without adding it to your garage.
    - *Back to my own car*.
    - *Give it to me (garage)*.
- **World:** weather, time of day and its pace, traffic and free-roam Drivatars.
- **Teleport:**
  - Travel between the mainland and Storm Island.
  - Fast travel to the waypoint.
  - Every event, bucket list, road trip stop, bonus board and barn find, nearest first. Num5 fast-travels there.
    Places the game hasn't revealed yet are greyed out and skipped.
- **Misc:** camera (field of view, shake, tilt, flash, replay shots), radio, keep running unfocused, block FH2 ANNA.

The panel under the rows says what the last item did. Everything the trainer tries is also logged to `platform.log`,
tagged `[NativeTrainer]`.

### Teleport lists

The place lists and *Route to nearest* need the game's navigation hook from the start of the game, so they're switched
on for the next launch (Teleport > *Route to nearest (next launch)*, saved in `fh2-mods\NativeTrainer.ini`). While it's
on, FH2 ANNA turns its own routes off.

If every list says *(none found on this map)* and `platform.log` has
`World.Places: call World.PrepareRoutes() from OnInit first`, the platform missed the navigation module that launch.
Restart the game.

### Game memory

The wheelspin items and the car's damage values (`CarDamage`) read game memory at fixed offsets (`Helper.vb`). They
match the current `azimuth.exe`; a game update can move them.

## Commands for testing

The trainer answers `fh2mod NativeTrainer <command>`, with `fh2mod.exe` from the FH2 Mod Platform:

| Command | What it does |
|---|---|
| `status` | Your car and where it is |
| `spawn [carId] [parked\|traffic]` | Spawns a car 10 m ahead (the car you're in if there's no id) |
| `spawns` | Lists the spawned cars and their state |
| `unspawn` | Removes the spawned cars |
| `drive <carId>` | Puts you in that car (not added to your garage) |
| `own` | Puts you back in your own car |
| `cars <words>` | Lists the catalogue's cars matching the words, with their makes |
| `go <x> <z>` | Fast travels to the road nearest that point |

## Building

Open `NativeTrainer.slnx` in Visual Studio, pick **Release** and build, or run:

```sh
dotnet build NativeTrainer.slnx -c Release
```

Either way the DLL lands in `NativeTrainer/bin/Release/net10.0/`. Building doesn't copy it into the game; copy it as
in [Install](#install).

The SDK comes from the `FH2ModPlatform` NuGet package. It isn't on nuget.org, so `nuget.config` points at the
`nuget\` folder, which holds the `.nupkg` from the
[FH2ModPlatform.NET release](https://github.com/qiangqiang101/FH2-ModPlatform.NET/releases). To move to a newer
platform, put its `FH2ModPlatform.<version>.nupkg` in `nuget\` and change the version in `NativeTrainer.vbproj`.

The package also marks the `NativeTrainer` class as the mod's entry (`[assembly: ModEntry]`, from `<FH2ModType>` in the
`.vbproj`); without it the platform skips the DLL. Add `-p:FH2ModsDir=D:\Games\FH2\azimuth-windows\fh2-mods` and the
build is copied into `fh2-mods-dotnet\NativeTrainer\` too.

| File | What's in it |
|---|---|
| `NativeTrainer/NativeTrainer.vb` | The mod: the menus, the HUD canvas, keys and commands |
| `NativeTrainer/Menu.vb` | The `Menu` and `Item` classes |
| `NativeTrainer/Helper.vb` | Game memory: wheelspins, the car's damage |
| `NativeTrainer/Enums.vb` | Keys and other enums |

## License

MIT, see [LICENSE](LICENSE).
