# Benchmarks: Triforge's own, and how they work

For whoever makes Triforge. The players' page is `docs/wiki/Running-a-Benchmark.md`, the mod makers' is `docs/wiki/Benchmarks.md`.

## Triforge's default benchmark

The benchmarks in `src/Triforge/Benchmarks` are built into the program: every player has them, first in the list, under "Triforge", phones included. The folder does not exist until the first one is added. They are
made in the game, with no code and no file to move.

### Making the first one

1. **Record.** Run Triforge from its source (`dotnet run --project src/Triforge.Launcher`, or your IDE), with a profile that has **no mods**, and play the places worth measuring. For example: Kakariko and its crowd,
   the lake with the HD water in view, a dark room with torches, a fight. 10 to 30 seconds in each is enough; what is between them is cut out. The game records
   all that you play. Do not close it: the next session is written over this one.
2. **Mark the sections.** Options, **SYSTEM**, **Benchmark**, **From what you just played**. In the editor, **New section**, then **Start here** (`I`) and **End here** (`O`) for each place, and
   **Name** it. **Try it** plays them; **Save benchmark** writes the file in the profile's `benchmarks` folder.
3. **Make it Triforge's.** Back in **Benchmark**: **For mod makers**, **Triforge**, **Add one of yours**, and choose it. A copy named "Triforge" is written in `src/Triforge/Benchmarks`.
4. **Commit** that file. The next build has it.

The **Triforge** line is there only when a folder above the running program has `Triforge.csproj`: a player's download never shows it, and nothing in it can change the default benchmarks.

### At each release

A change to how the game plays (a guard, a door, a speed) can make Link leave the recorded path. Before `tools/package-release.sh`:

1. Run Triforge from its source. **For mod makers**, **Triforge**, the benchmark: **Made with version** tells which one it has.
2. **Update the replay**, **Try it**. If Link goes where he should, **Save benchmark**: it takes the old one's place. If not, move the section or record it again.
3. Commit the file.

To know if it is needed, with nobody there:

```
Triforge --benchmark src/Triforge/Benchmarks/Triforge.tfbench --TF_BENCHMARK=own
```

`exact` in the `.json` it writes (the profile's `benchmarks/results`) is true when every second was the recorded one, and `onPathPercent` is how long Link was where he should be.

### Things to know

- **Changing it changes what is compared.** A result is compared only with one of the same benchmark; a new recording begins again from nothing.
- **What the file holds.** Saved moments of the game, so some of its graphics and sounds as they are in memory, encrypted with a key made from the player's own game data. No ROM. The names of the save's files are replaced with "Link"
  (`NameLanguages.WithoutNames`). Whether such a file belongs in the repository, and in mods sent to the catalogue, is yours to decide: none is in it.
- **Its size** is about 130 KB a section.

## How they work

The code is in `src/Triforge/Host/Benchmark`.

| | |
|---|---|
| `BenchmarkFile` (Triforge.Engine) | A `.tfbench` is a `.tfreplay` with one piece more, `B`: its sections, each with its own state, up to a second of lead before what is measured, and where Link was ten times a second. |
| `BenchmarkRun`, `BenchmarkScreen` | Plays one, as a game that is not the player's (`ZeldaRtl.ForeignGame`). |
| `BenchmarkMeter` | Keeps the times. The steps are `Profiler`'s (told to a listener) and `GpuTimes`'; a mod's own time is `ModTimes`', around each call into it. |
| `BenchmarkWeigher` | What each setting costs by itself: moments drawn with it and without it in turn. |
| `BenchmarkAdvisor` | The settings to change for each frame rate. |
| `BenchmarkMaker` | The editor, under `ReplayControls`. |
| `BenchmarkForMods`, `WeighedSettings` (Triforge.Api) | The mod makers' pages, and Triforge's own benchmarks. |
| `BenchmarkResults`, `BenchmarkResultsScreen` | The files and the five pages. |

Nothing of it runs while no benchmark does.

## Tests

- `--benchmark <file>` plays one and shows the results. With `--TF_BENCHMARK=<own|fast|balanced|beautiful>[,passes][,capped][,weigh]` they are written and the game quits.
- `--benchmark-editor <file>` opens the editor. With `--TF_BENCHMAKE=<name>=<from>-<to>;...` (seconds; empty: its own sections) the benchmark is made, then the game quits; `--TF_BENCHSHOW` only marks them.
- `--TF_BENCHPAGE=<main|weight|advice|mods|more>` is the results' first page.
- `zelda_debug.log` says whether every second was the recorded one.
