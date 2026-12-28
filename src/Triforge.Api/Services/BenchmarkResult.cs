using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Triforge.Api;

/// <summary>The picture a benchmark is played with.</summary>
public enum BenchmarkPicture
{
    /// <summary>The player's own settings.</summary>
    Own,
    /// <summary>As the console shows it.</summary>
    Fast,
    /// <summary>The HD effects that cost little.</summary>
    Balanced,
    /// <summary>Every HD effect.</summary>
    Beautiful,
}

/// <summary>How a benchmark is played (<see cref="GameBenchmarks.Run"/>).</summary>
public sealed record BenchmarkOptions
{
    /// <summary>The picture's settings while it is played; the player's come back after.</summary>
    public BenchmarkPicture Picture { get; init; }

    /// <summary>As many pictures as the device can draw, no FPS limit nor VSync; false: the player's own limit, as they play.</summary>
    public bool Unlimited { get; init; } = true;

    /// <summary>How many times it is played, 1 to 5: more of them make a surer result.</summary>
    public int Passes { get; init; } = 1;

    /// <summary>
    /// Each effect that is on is weighed on its own after the last pass: some moments of the benchmark are drawn with it and without
    /// it (<see cref="BenchmarkFigures.Settings"/>). The mods' own are weighed too, those they give (<see cref="ModContext.AddBenchmarkSetting(string, Func{bool}, Action{bool}, Func{bool})"/>),
    /// while the game plays on. It takes up to a minute more, two with mods.
    /// </summary>
    public bool WeighsSettings { get; init; }

    /// <summary>The results are shown to the player at its end (else only <see cref="GameBenchmarks.Ended"/> tells them).</summary>
    public bool ShowsResults { get; init; } = true;
}

/// <summary>What the device is: its kind, never whose.</summary>
public sealed record BenchmarkDevice(string System, string Processor, int Cores, double MemoryGB, string Graphics, string Window);

/// <summary>What was measured of something in one section or in all: its time each picture, in milliseconds.</summary>
/// <param name="Average">For each picture.</param>
/// <param name="Worst">The picture where it was the most.</param>
public sealed record BenchmarkTime(double Average, double Worst);

/// <summary>
/// What one of the player's settings costs by itself: the same moment drawn with it, then without it. Effects share a part of their
/// work, so several together cost less than their sum. 0: nothing that could be told from chance.
/// </summary>
/// <param name="Key">The options' line; "mod:Id.name" for a mod's.</param>
/// <param name="Setting">Its name in the options.</param>
/// <param name="Choice">Its choice when it was measured.</param>
/// <param name="Step">The drawing step it is a part of, as in <see cref="BenchmarkFigures.GraphicsSteps"/>; "mod: Id" for a mod's; "" when it is one or several of its own.</param>
/// <param name="ProcessorMs">The processor's time for each picture.</param>
/// <param name="GraphicsMs">The graphics card's.</param>
public sealed record BenchmarkSetting(string Key, string Setting, string Choice, string Step, double ProcessorMs, double GraphicsMs);

/// <summary>What was measured of a section, or of them all. Times are in milliseconds.</summary>
public sealed record BenchmarkFigures
{
    /// <summary>The section's name.</summary>
    public string Name { get; init; } = "";
    /// <summary>How long it was measured.</summary>
    public double Seconds { get; init; }
    /// <summary>The pictures drawn meanwhile.</summary>
    public int Pictures { get; init; }

    /// <summary>Pictures a second.</summary>
    public double AverageFps { get; init; }
    /// <summary>The 1% low: pictures a second of the slowest hundredth of the pictures (their average).</summary>
    public double Low1Fps { get; init; }
    /// <summary>The 0.1% low: the same of the slowest thousandth.</summary>
    public double Low01Fps { get; init; }
    /// <summary>The time of a picture that half of them are under.</summary>
    public double MedianMs { get; init; }
    /// <summary>The time that 95 of 100 pictures are under.</summary>
    public double P95Ms { get; init; }
    /// <summary>The time that 99 of 100 pictures are under.</summary>
    public double P99Ms { get; init; }
    /// <summary>The longest time between two pictures.</summary>
    public double WorstMs { get; init; }
    /// <summary>Pictures that took more than two and a half times the median, and 8 ms more than it: what is felt as a jolt.</summary>
    public int Stutters { get; init; }
    /// <summary>The part of the time spent under 60 pictures a second, percent.</summary>
    public double Under60Percent { get; init; }
    /// <summary>The game's own speed, percent: under 100 the device does not keep up and the game slows down.</summary>
    public double GameSpeedPercent { get; init; }

    /// <summary>What a frame of the game takes (60 a second), the mods' code in it.</summary>
    public double GameFrameMs { get; init; }
    /// <summary>What the processor takes to draw a picture.</summary>
    public double DrawMs { get; init; }
    /// <summary>What the graphics card takes for a picture; 0: this device does not tell.</summary>
    public double GraphicsMs { get; init; }
    /// <summary>The graphics card's time that 99 of 100 pictures are under.</summary>
    public double GraphicsP99Ms { get; init; }
    /// <summary>What holds the pictures back: "processor", "graphics card" or "limit" (the FPS limit, VSync).</summary>
    public string LimitedBy { get; init; } = "";
    /// <summary>The draws asked of the graphics card for a picture.</summary>
    public double DrawCalls { get; init; }

    /// <summary>The processor's use by the game, percent of all its cores.</summary>
    public double ProcessorPercent { get; init; }
    /// <summary>The most memory the game had.</summary>
    public double MemoryMB { get; init; }
    /// <summary>The memory asked for each second, thrown away later.</summary>
    public double AllocatedMBPerSecond { get; init; }
    /// <summary>How many times unused memory was collected.</summary>
    public int Collections { get; init; }
    /// <summary>The time the game stood still for it, all together.</summary>
    public double CollectionPausesMs { get; init; }

    /// <summary>The part of the time Link was where the recording has him, percent. Under 100 the game played was another one.</summary>
    public double OnPathPercent { get; init; }
    /// <summary>The game was the recording's to the last detail, every second of it.</summary>
    public bool Exact { get; init; }

    /// <summary>The mods' code, by the mod's id: events, drawings over the game, sprites.</summary>
    public IReadOnlyDictionary<string, BenchmarkTime> Mods { get; init; } = new Dictionary<string, BenchmarkTime>();
    /// <summary>The processor's time, by step of a frame and its picture: the game, the mods, each part of the drawing.</summary>
    public IReadOnlyDictionary<string, BenchmarkTime> ProcessorSteps { get; init; } = new Dictionary<string, BenchmarkTime>();
    /// <summary>The graphics card's time, by drawing step: each effect, the HUD, "mod: Id" for what a mod draws over the game.</summary>
    public IReadOnlyDictionary<string, BenchmarkTime> GraphicsSteps { get; init; } = new Dictionary<string, BenchmarkTime>();
    /// <summary>What each effect's setting costs by itself, the heaviest first; empty unless asked for (<see cref="BenchmarkOptions.WeighsSettings"/>).</summary>
    public IReadOnlyList<BenchmarkSetting> Settings { get; init; } = Array.Empty<BenchmarkSetting>();
    /// <summary>The times mods measure themselves (<see cref="GameBenchmarks.Measure"/>), by name.</summary>
    public IReadOnlyDictionary<string, BenchmarkTime> Measures { get; init; } = new Dictionary<string, BenchmarkTime>();
    /// <summary>The numbers mods give (<see cref="GameBenchmarks.Count"/>), by name: for each picture that had one.</summary>
    public IReadOnlyDictionary<string, BenchmarkTime> Counts { get; init; } = new Dictionary<string, BenchmarkTime>();

    /// <summary>The time of the pictures through it, for a graph: the longest of each of up to 240 equal stretches.</summary>
    public IReadOnlyList<float> Graph { get; init; } = Array.Empty<float>();

    /// <summary>The time of every picture, in order; only in the results just measured (the .csv file keeps them).</summary>
    [JsonIgnore]
    public IReadOnlyList<float> FrameTimes { get; init; } = Array.Empty<float>();
}

/// <summary>A setting to change, to reach the pictures a second the player wants.</summary>
/// <param name="Setting">Its name in the options.</param>
/// <param name="From">Its choice when it was measured.</param>
/// <param name="To">The one advised.</param>
/// <param name="SavesMs">What it should save of each picture's time, from what the drawing steps took.</param>
/// <param name="Key">The options' line.</param>
/// <param name="Choice">Which of its choices.</param>
public sealed record BenchmarkAdvice(string Setting, string From, string To, double SavesMs, string Key, int Choice);

/// <summary>A frame rate to hold in the slowest moments (the 1% low), and what to change for it.</summary>
/// <param name="Fps">The pictures a second.</param>
/// <param name="Holds">The device holds it with the settings that were measured.</param>
/// <param name="Advice">The settings to change; empty when there is nothing to, or when no setting would do.</param>
/// <param name="Low1Fps">The 1% low once they are changed: an estimate, to be measured.</param>
public sealed record BenchmarkTarget(int Fps, bool Holds, IReadOnlyList<BenchmarkAdvice> Advice, double Low1Fps)
{
    /// <summary>It is held, or should be with what is advised (within 3%: no two runs are alike).</summary>
    [JsonIgnore]
    public bool IsReached => Holds || Low1Fps >= Near(Fps);

    internal static double Near(int fps) => 0.97 * fps;
}

/// <summary>A benchmark's results, as kept in the profile's benchmarks/results folder (JSON).</summary>
public sealed record BenchmarkResult
{
    /// <summary>The benchmark's name.</summary>
    public string Benchmark { get; init; } = "";
    /// <summary>What it plays: only results with the same one compare.</summary>
    public string BenchmarkId { get; init; } = "";
    /// <summary>When it was played.</summary>
    public DateTime Time { get; init; }
    /// <summary>How it was played.</summary>
    public BenchmarkOptions Options { get; init; } = new();
    /// <summary>Triforge's version.</summary>
    public string Triforge { get; init; } = "";
    /// <summary>The mods that ran, "Name Version".</summary>
    public IReadOnlyList<string> Mods { get; init; } = Array.Empty<string>();
    /// <summary>The device.</summary>
    public BenchmarkDevice Device { get; init; }
    /// <summary>The game's picture: 256 x 224, more when it is wide.</summary>
    public string Picture { get; init; } = "";
    /// <summary>All the sections together.</summary>
    public BenchmarkFigures Overall { get; init; } = new();
    /// <summary>Each section, all its passes together.</summary>
    public IReadOnlyList<BenchmarkFigures> Sections { get; init; } = Array.Empty<BenchmarkFigures>();
    /// <summary>The pictures a second of each pass.</summary>
    public IReadOnlyList<double> PassFps { get; init; } = Array.Empty<double>();

    /// <summary>The pictures a second to hold: the player's FPS limit, or the screen's own rate; in a trial, the ones it was for.</summary>
    public int GoalFps { get; init; }
    /// <summary>
    /// What to change for each frame rate: 30, 60, 90, 120, 144 and <see cref="GoalFps"/>. Only up to the FPS limit when it was kept
    /// (<see cref="BenchmarkOptions.Unlimited"/>). In a trial, what was tried is part of it.
    /// </summary>
    public IReadOnlyList<BenchmarkTarget> Targets { get; init; } = Array.Empty<BenchmarkTarget>();
    /// <summary>The settings advised that were tried in this one, "Render resolution: 1080p".</summary>
    public IReadOnlyList<string> Tried { get; init; } = Array.Empty<string>();

    /// <summary>Link went the recorded way all through: the results can be compared with others of the same benchmark.</summary>
    [JsonIgnore]
    public bool IsComparable => Overall.OnPathPercent >= 99.5;
}
