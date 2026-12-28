# Terrarium

The C# world around the creature core: DS maps, agents and scripts, run headless here or shown in a window by
[anima/host](../host/). It needs .NET 8 and the Docking Station install, which it reads the bootstrap,
genomes, art and sounds from. The game itself doesn't need to be running.

## The world

A new world is built as DS builds it: the engine's empty map, then every DS bootstrap file run in the CAOS VM
(`anima/c2e/Caos`), with `!map.cos` making the map and DS's own scripts driving the agents and the interface.

- `--bootstrap c3` adds the Creatures 3 bootstrap from a Creatures 3 install.
- `--from-save PATH` starts from a DS save instead.

## Launch

From the repo root:

```powershell
dotnet build -c Release anima/host
dotnet run -c Release --project anima/host -- --pair
```

The host takes the world options (`WorldSetup`, shared with the terrarium) and its own; `--help` lists them all:

| Option | Meaning |
|---|---|
| `--world FILE` | load FILE if it exists; DS's SAVE writes it |
| `--worlds DIR` | start in the Startup world (DS's world switcher); each world is `DIR/<name>/terrarium.world`, or a DS save in that folder |
| `--room ID` | start the camera in that metaroom |
| `--window WxH` | DS's window client size (default: `user.cfg`) |
| `--shot FILE.bmp`, `--seconds N` | save the picture after N seconds (default 3), print what was heard, and quit |
| `--do FILE` | scripted input ([HostWindow.Script.cs](../host/HostWindow.Script.cs)) |
| `--tps N`, `--fps N` | ticks and frames per second (defaults: the world's rate, 20 or BUZZ; 20 frames as DS; 0 = as fast as possible) |
| `--screensaver`, `--saver-config`, `--saver-ticks N` | run as DS's screen saver or its settings, on any OS |
| `--audio-rate`, `--audio-queue`, `--pass-delay` | host settings: output rate (22050), ms queued (150), ms between window passes (10) |

On Windows `/s`, `/c` and `/p` are DS's screen saver switches ([HostWindow.ScreenSaver.cs](../host/HostWindow.ScreenSaver.cs)).

Without a window:

```powershell
dotnet run -c Release --project anima/terrarium -- run --pair
dotnet run -c Release --project anima/terrarium -- --help
```

`--help` lists every command (simulations, DS comparisons, checks, utilities), and `<command> --help` its options.
The main simulations:

| Command | What it does |
|---|---|
| `run` | prints a line every `--every` ticks; with no command, this one |
| `breed` | a male and a female until an egg hatches; PASS if the child is alive 2,400 ticks later |
| `eggs` | per genome in the Genetics folder, a male and a female egg from the egg layer; PASS if both hatch and live |
| `verify` | saves at `--at`, reloads, runs on; the result must equal a run with no save |
| `from-save` | loads a DS save, prints the census, runs `--ticks`, prints it again |

## Controls

The window is DS's: its pointer, interface agents and keys work as in the game.

- **Left click** activates what is under the hand, and pats or slaps a creature by where it is clicked.
- **Right click** picks up and drops; **Shift + right click** picks up a norn.
- **Arrows** scroll, the **wheel** goes to the world's scripts, typing goes to DS (speech and text boxes).

The host's own keys: **Tab** next metaroom, **Ctrl+Space** pause, **Ctrl+Q** quit.

## Body sprites

Creatures are drawn from their own body-part sprites, read from the install at runtime and never copied into the
repo ([BodySprites.cs](../c2e/Creatures/BodySprites.cs)). The appearance genes choose a variant per part, and
the engine's nearest-file rule picks each `.att` and `.c16` file. `terrarium sprites` checks that every part of
every shipped breed resolves and decodes.

## Checks

The checks are listed by `--help`; for example `physics` replays live DS traces through the engine's physics
([Physics.cs](../c2e/Physics/PhysicsCore.cs)) bit for bit.
