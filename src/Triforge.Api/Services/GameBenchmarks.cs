using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Triforge.Diagnostics;
using Triforge.Engine.Play;
using Triforge.Modding;
using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>A benchmark the player can run: a playthrough in sections (a .tfbench file), made in the benchmark editor from a replay.</summary>
public sealed class Benchmark
{
    private readonly Func<byte[]> _read;
    private BenchmarkRecording _recording;
    private string _problem;

    internal Benchmark(string path, Mod mod, string help) : this(Path.GetFileNameWithoutExtension(path), mod, help, () => File.ReadAllBytes(path)) => FilePath = path;

    internal Benchmark(string name, Mod mod, string help, Func<byte[]> read) => (_name, Mod, Help, _read) = (name, mod, help, read);

    private readonly string _name;

    /// <summary>Its name, as its maker gave it.</summary>
    public string Name => Recording is { Name.Length: > 0 } r ? r.Name : _name;

    /// <summary>What is told of it beside the list.</summary>
    public string Help { get; }

    /// <summary>The mod it comes with; null: Triforge (<see cref="IsTriforges"/>) or the player's own.</summary>
    public Mod Mod { get; }

    /// <summary>It is part of Triforge itself, for every player.</summary>
    public bool IsTriforges { get; internal init; }

    /// <summary>Its file; null when it has none.</summary>
    public string FilePath { get; }

    /// <summary>Its sections' names, in order; empty when it cannot be opened.</summary>
    public IReadOnlyList<string> Sections => Recording?.Sections.Select(s => s.Name).ToArray() ?? Array.Empty<string>();

    /// <summary>The seconds it measures.</summary>
    public double Seconds => (Recording?.Measured ?? 0) / 60.0;

    /// <summary>Why it cannot be played, in words for the player; null when it can.</summary>
    public string Problem => Recording == null ? _problem : null;

    /// <summary>Its file was written again.</summary>
    internal void Forget() => (_recording, _problem) = (null, null);

    // Triforge's version as it is told in a file: major, minor, fix.
    private static Version Ours => typeof(ZeldaGame.ZeldaRtl).Assembly.GetName().Version is { } v ? new(v.Major, v.Minor, v.Build) : new();

    /// <summary>Read once, when first needed.</summary>
    internal BenchmarkRecording Recording
    {
        get
        {
            if (_recording != null || _problem != null)
                return _recording;
            try
            {
                var read = BenchmarkRecording.Read(_read());
                // (a state holds the classes of the version that made it: an older version cannot take it)
                if (Version.TryParse(read.Made?.Triforge?.Split(' ', '-', '+')[0], out var made) && made > Ours)
                    throw new InvalidDataException($"it was made with Triforge {made}, newer than this one: update Triforge first");
                return _recording = read;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                _problem = ex.Message;
                GameLog.Log($"[BENCH] {_name} cannot be opened: {ex.Message}");
                return null;
            }
        }
    }
}

/// <summary>What <see cref="GameBenchmarks.SectionStarted"/> tells.</summary>
/// <param name="Name">The section's name.</param>
/// <param name="Index">Which one it is, from 0.</param>
/// <param name="Pass">Which time the benchmark is played, from 0.</param>
public sealed record BenchmarkSectionArgs(string Name, int Index, int Pass);

/// <summary>
/// Benchmarks (<c>Game.Benchmarks</c>): the game follows a recorded playthrough by itself while the device draws as many pictures as
/// it can, and tells how fast it went, section by section, with what each mod took. A mod gives its own: the .tfbench files of its
/// <c>Benchmarks</c> folder are found by themselves, or <see cref="ModContext.AddBenchmark"/>. The player's own game waits meanwhile and
/// comes back as it was; nothing of the one played is saved.
/// <code>
/// // how long a part of the mod takes, in the results' details (costs nothing while no benchmark runs)
/// var drops = new System.Collections.Generic.List&lt;int&gt;();
/// using (Game.Benchmarks.Measure("rain drops"))
///     for (int i = 0; i &lt; drops.Count; i++)
///         drops[i]++;
/// Game.Benchmarks.Count("drops", drops.Count);
/// </code>
/// </summary>
public sealed class GameBenchmarks
{
    /// <summary>The one GameBenchmarks (<c>Game</c> gives it).</summary>
    internal static readonly GameBenchmarks Instance = new();

    private GameBenchmarks() { }

    // what the program gives: a benchmark played (the reason it cannot, null when it is), stopped
    internal static Func<Benchmark, BenchmarkOptions, string> Runner;
    internal static Action Stopper;
    internal static Func<IEnumerable<Benchmark>> Triforges;   // those that are part of the program

    internal sealed class Sum { public double Now, Total, Worst; public int Pictures; public bool Given; }
    internal readonly Dictionary<string, Sum> Times = new(), Counts = new();
    internal readonly List<Benchmark> Added = new();
    internal readonly List<(Mod Mod, Presentation.Settings.Setting Line, int Off)> Given = new();   // (ModContext.AddBenchmarkSetting)

    /// <summary>The mods' settings to weigh: those their code gives, then those chosen in their menus.</summary>
    internal List<(Mod Mod, Presentation.Settings.Setting Line, int Off)> Weighable =>
        Given.Concat(WeighedSettings.All.Where(w => !Given.Exists(g => g.Mod == w.Mod && g.Line.Label == w.Line.Label))).ToList();
    private bool _measuring;

    /// <summary>The player's own benchmarks' folder; what is made in the benchmark editor goes there.</summary>
    public static string Folder => Path.Combine(GameFolders.Profile, "benchmarks");

    /// <summary>Every benchmark there is: Triforge's, those of the mods running, then the player's own.</summary>
    public IReadOnlyList<Benchmark> All
    {
        get
        {
            var all = (Triforges?.Invoke() ?? Array.Empty<Benchmark>()).Concat(Added).ToList();
            foreach (var c in ModLoader.Contexts)
                all.AddRange(In(Path.Combine(c.Folder, "Benchmarks")).Where(f => !all.Any(b => b.FilePath == f) && ModPackages.IsMakers(c.Folder, "Benchmarks/" + Path.GetFileName(f))).Select(f => new Benchmark(f, c.Mod, null)));
            all.AddRange(In(Folder).Select(f => new Benchmark(f, null, null)));
            return all;
        }
    }

    private static IEnumerable<string> In(string folder) =>
        Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*" + BenchmarkRecording.Extension).Order(StringComparer.OrdinalIgnoreCase) : Array.Empty<string>();

    /// <summary>A benchmark's file, wherever it is; <see cref="Benchmark.Problem"/> says if it cannot be played.</summary>
    public Benchmark Open(string path) => new(Path.GetFullPath(path), null, null);

    /// <summary>
    /// Plays a benchmark now: the player's game is put aside until it ends. The reason it cannot, in words for the player; null when it
    /// plays. Ask the player first: it takes the game from them (Back stops it).
    /// </summary>
    public string Run(Benchmark benchmark, BenchmarkOptions options = null)
    {
        ArgumentNullException.ThrowIfNull(benchmark);
        return benchmark.Problem ?? (Runner == null ? "Benchmarks are not available here." : Runner(benchmark, options ?? new()));
    }

    /// <summary>Stops the one played, without results.</summary>
    public void Stop() => Stopper?.Invoke();

    /// <summary>The benchmark played now, or null.</summary>
    public Benchmark Running { get; internal set; }

    /// <summary>One is played now: a mod may leave out what only a player needs (a hint, a question).</summary>
    public bool IsRunning => Running != null;

    /// <summary>One begins; the game is not in its first section yet.</summary>
    public GameEvent<Benchmark> Started { get; } = new("Benchmarks.Started");

    /// <summary>A section begins: the game was just put at its start.</summary>
    public GameEvent<BenchmarkSectionArgs> SectionStarted { get; } = new("Benchmarks.SectionStarted");

    /// <summary>One was played to its end: its results.</summary>
    public GameEvent<BenchmarkResult> Finished { get; } = new("Benchmarks.Finished");

    /// <summary>The one played is over, finished or stopped: the player's game is back.</summary>
    public GameEvent Ended { get; } = new("Benchmarks.Ended");

    // ---------------------------------------------------------------- the mods' own measures

    /// <summary>
    /// Times a part of the mod's code, until what it gives is disposed (<c>using</c>), under a name of its own in the results: the sum of
    /// each picture. Does nothing while no benchmark measures. For the main thread (events, drawings).
    /// </summary>
    public Timing Measure(string name) => _measuring ? new Timing(Of(Times, name)) : default;

    /// <summary>A number of the mod's in this picture (drops drawn, sprites kept...): its average and its most are told in the results.</summary>
    public void Count(string name, double value)
    {
        if (!_measuring)
            return;
        var s = Of(Counts, name);
        (s.Now, s.Given) = (s.Now + value, true);
    }

    /// <summary>A part being timed (<see cref="Measure"/>).</summary>
    public readonly struct Timing : IDisposable
    {
        private readonly Sum _sum;
        private readonly long _began;
        internal Timing(Sum sum) => (_sum, _began) = (sum, Stopwatch.GetTimestamp());

        /// <summary>The part is over.</summary>
        public void Dispose()
        {
            if (_sum != null)
                (_sum.Now, _sum.Given) = (_sum.Now + Stopwatch.GetElapsedTime(_began).TotalMilliseconds, true);
        }
    }

    private static Sum Of(Dictionary<string, Sum> sums, string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        return sums.TryGetValue(name, out var s) ? s : sums[name] = new Sum();
    }

    /// <summary>Measuring begins or ends: nothing is kept of what was.</summary>
    internal void Measuring(bool on)
    {
        _measuring = on;
        Times.Clear();
        Counts.Clear();
    }
}
