# Anima: a Docking Station engine port (preview)

Anima is a new engine for **Creatures Docking Station**, written in C#. It runs DS's own worlds,
creatures and CAOS scripts, either in a window or headless and faster than real time. Its behaviour
was worked out from the original `engine.exe` and checked against it. Norns' brains match DS's bit
for bit, and populations started from the same world fall within the spread of real DS runs.

This is an early preview. It is shared so people can try it, poke at it and say what breaks.

**No game files are included.** You need your own Docking Station install. Anima reads the
bootstrap, genomes, sprites, sounds and catalogue from it.

## Before you start: use a copy of DS

Anima writes into the install it runs against, as DS does. It saves worlds, writes genomes,
photos and `user.cfg`, unpacks agent files and moves imported creatures. **Point it at a copy of
your Docking Station folder, not the one you play in.** Copy the whole game folder, including
`Creatures 3` if you have it docked.

## What works

- **Creatures:** brain, biochemistry, genetics (crossover and mutation), organs, bodies and
  appearance, ageing, breeding, death, language and learning.
- **CAOS:** world agents run their real DS scripts, and every command DS has is there.
  The original CAOS Tool can attach to a running Anima world (Windows only).
- **Worlds:** a new world is built from DS's bootstrap, as DS builds one. DS saves can be
  loaded, and worlds are saved in DS's format. Creatures can be imported and exported, and
  `.agents` files installed. A docked Creatures 3 is used when the install's `machine.cfg` lists it.
- **The game itself:** the full DS map and interface in a window, with the hand, keyboard
  shortcuts, the world switcher, sound and MNG music. It can also run as a screen saver.
- **Headless runs:** many worlds in parallel, faster than real time, for watching populations.
- **Bug switches:** DS's known engine bugs are kept by default, so Anima behaves like DS. Each one
  can be fixed on its own to see what it changes (see below).

## What isn't finished

- **Online:** the Docking Station Warp, online features and creature sharing are not started.
  `NET:` commands answer as DS does when offline.
- **English only:** agent categories and the norn vocabulary come from fixed tables, so
  non-English or heavily modded catalogues may not behave like DS.
- **Drawing** is approximate in places (clothing overlays, lines, camera-shy agents).
- **Text boxes** lack tint, Ctrl+C copy and the debug keys.
- **Loading a world** doesn't yet run every agent's load script, and new-product detection is partial.
- **Not checked in the window yet:** carried objects, ears, small metarooms and remote cameras.
  "Load selected world" in the switcher may do nothing.
- **Random picks seeded from the clock** (`STAR`, `RTAR`) can't give DS's exact choices.
- Some rare engine error paths are not modelled. Room-based MIDI music is left out.

## Left out on purpose

- **DS's help pages:** `DBG: HTML` only prints a "not supported" line. `MANN`, `HELP` and `APRO`
  still work and read their text from your install.
- **The registry:** Anima doesn't look up the install there (see "Running" for how it finds it).
- **Some commands do nothing**, as they would offline or without a window: `DBG: TOCK`, `DBG: FLSH`,
  `WEBB`, `FRSH`, and `SAVE`/`SNAP` in a headless run with no worlds folder.
- Some DS figures are reproduced as DS reports them, not measured (`MEMX`, `MODU`).

## Platforms

Built and tested on **Windows** only. The code is .NET and SDL3, so Linux and macOS may work,
but they are untested. DS's mixed-case file names will probably cause trouble on file systems
that are case-sensitive.

**Android** (tested on one Samsung tablet, Android 14): the APK holds the program only, no game
files. Install it (`adb install anima-android.apk`, or open it on the device and allow the
install), start it once, then copy (from a PC over USB; most file managers on the device cannot
reach this folder) your DS copy's `Docking Station` and `Creatures 3` folders into
`Android/data/org.anima.terrarium/files/` on the device (about 9,000 files; over USB this took
half an hour). Touch: tap is a left click, long press
picks up (lift to drop), dragging scrolls, and the speech-bubble button bottom left opens the
keyboard. Building it needs the .NET `android` workload; the project is not in `Anima.slnx`.

## Building

You need the **.NET 10 SDK** or newer. It builds programs for the .NET 8 runtime.

```
dotnet build -c Release
```

The solution builds three programs:

| Program | What it is |
|---|---|
| `Anima.Host` | DS in a window |
| `Anima.Terrarium` | headless runs, experiments and checks |
| `Anima.Dashboard` | a web page for watching and poking one creature, outside any world |

## Running

Anima looks for the install in this order:

1. `--game <folder>`
2. the `ANIMA_GAME` environment variable
3. the folder you start it in

The folder can be the one holding `machine.cfg` (DS's own folder), or the folder above it that
holds `Docking Station`. If none is found, it says so and stops.

Some examples, run from the solution folder:

```
dotnet run -c Release --project host -- --game "D:\DS copy"
dotnet run -c Release --project host -- --game "D:\DS copy" --pair
dotnet run -c Release --project terrarium -- run --game "D:\DS copy" --seed 1234ABCD
dotnet run -c Release --project terrarium -- --help
```

Every command takes `--help`. Options you will use most:

- `--seed HEX`: the world's random seed (same seed, same world)
- `--pair`: add a second norn of the other sex
- `--from-save PATH`: start from a DS save (the file or its world folder) instead of the bootstrap
- `--bootstrap c3`: run Creatures 3's bootstrap as well as DS's
- `--quirk name=fix`: fix one engine bug (see below)

In the window, Tab moves to the next metaroom, Ctrl+Space pauses and Ctrl+Q quits.

## Bug switches

`--quirk name=fix` fixes one bug, `--quirk all=fix` fixes them all, and `--quirk name=engine`
(the default) keeps DS's behaviour. Some of them:

| Switch | DS's bug |
|---|---|
| `mate-mutation-unscaled` | mating ignores the genes' mutation chance and degree |
| `cross-start-parent-rates` | one parent's mutation rates are used for every gene |
| `organ-full-life-force` | every organ starts at full life force |
| `kin-own-parents` | every creature a norn meets counts as kin |
| `dream-wipes-opinions` | dreaming wipes a norn's opinions of others |
| `receptor-averaging` | receptors on the same chemical average instead of adding up |
| `random-connect-duplicates` | random brain wiring can connect the same two cells twice |

There are 22 in all, each described in `c2e/Life/Quirk.cs`.

## Licence

GPL-3.0. Contributions are welcome, but need a contributor agreement, so please ask before
sending a pull request.

Creatures and Docking Station belong to their owners. Anima is a fan project and is not
affiliated with them.
