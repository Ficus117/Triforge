using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Microsoft.Xna.Framework.Graphics;
using Triforge.Api;
using Triforge.Diagnostics;
using Triforge.Host.Rendering;
using Triforge.Modding;

namespace Triforge.Host;

/// <summary>
/// What is measured of a section of a benchmark, all its passes together, and what it comes to (<see cref="Figures"/>).
/// It is told by <see cref="BenchmarkRun"/> of each picture and each game frame while it measures.
/// </summary>
internal sealed class BenchmarkMeter : GpuTimes.IReader
{
    private const int kGraph = 240;
    private const string kPresent = "present (GPU + VSync wait)";   // (no work: it waits)
    private const double kFluid = 1000 / 60.0 + 0.4;   // ms: a picture that is not late at 60 a second

    private sealed class Sum
    {
        public double Total, Worst;
        public int Count;

        public void Add(double x)
        {
            Total += x;
            Worst = Math.Max(Worst, x);
            Count++;
        }

        public void Add(Sum s)
        {
            Total += s.Total;
            Worst = Math.Max(Worst, s.Worst);
            Count += s.Count;
        }
    }

    private readonly List<float> _frames = new(), _gpu = new();
    private readonly Dictionary<string, Sum> _steps = new(), _work = new(), _mods = new(), _measures = new(), _counts = new();
    private readonly Dictionary<string, double> _worked = new();   // the processor's steps since the last picture
    private readonly Dictionary<string, double> _picture = new();   // the graphics card's steps of one picture (one may be drawn twice)
    private double _game, _draw, _drawCalls;                // ms, ms, draws: of all of them
    private int _gameFrames, _seen, _near, _checked, _same;
    private long _memory, _allocated, _allocatedAt;
    private int _collections, _collectionsAt;
    private TimeSpan _pauses, _pausesAt, _cpu, _cpuAt;
    private long _shown;

    public string Name { get; init; } = "";

    /// <summary>What it is measured in: the frame rate is limited to so many (0: it is not).</summary>
    public double Limit { get; init; }

    public int Pictures => _frames.Count;
    public double Milliseconds => _frames.Sum(f => (double)f);

    // ---------------------------------------------------------------- told as it is played

    /// <summary>From now on.</summary>
    public void Begin()
    {
        _shown = 0;
        _collectionsAt = GC.CollectionCount(0);
        _pausesAt = GC.GetTotalPauseDuration();
        _allocatedAt = GC.GetTotalAllocatedBytes();
        using var p = Process.GetCurrentProcess();
        _cpuAt = p.TotalProcessorTime;
    }

    public void End()
    {
        using var p = Process.GetCurrentProcess();
        _cpu += p.TotalProcessorTime - _cpuAt;
        _memory = Math.Max(_memory, p.WorkingSet64);
        _allocated += GC.GetTotalAllocatedBytes() - _allocatedAt;
        _pauses += GC.GetTotalPauseDuration() - _pausesAt;
        _collections += GC.CollectionCount(0) - _collectionsAt;
    }

    public void GameFrame(double ms)
    {
        _game += ms;
        _gameFrames++;
    }

    /// <summary>Is Link where the recording has him?</summary>
    public void Path(bool near)
    {
        _seen++;
        if (near) _near++;
    }

    /// <summary>Is the game the recording's, to the last detail?</summary>
    public void Check(bool same)
    {
        _checked++;
        if (same) _same++;
    }

    public void Drawn(double ms, long drawCalls)
    {
        if (_shown == 0)
            return;
        _draw += ms;
        _drawCalls += drawCalls;
    }

    /// <summary>A step of a frame or of a picture took the processor so long (<see cref="Profiler"/>'s sections).</summary>
    public void Worked(string step, long ticks) => _worked[step] = _worked.GetValueOrDefault(step) + Ms(ticks);

    /// <summary>A picture is on the screen, <paramref name="aside"/> (ticks) of the time since the last one the measuring's own.</summary>
    public void Shown(long aside)
    {
        long now = Stopwatch.GetTimestamp();
        bool counts = _shown != 0;
        if (counts)
            _frames.Add((float)Math.Max(0.001, Ms(now - _shown - aside)));
        _shown = now;
        foreach (var (step, ms) in _worked)
            if (counts && step != kPresent)
                Of(_work, step).Add(ms);
        _worked.Clear();
        foreach (var (of, ticks) in ModTimes.Take())
            if (counts && ModLoader.OwnerOf(of) is { } mod)   // (the engine's own handlers are in the rest)
                Of(_mods, mod.Id).Add(Ms(ticks));
        Own(GameBenchmarks.Instance.Times, _measures, counts);
        Own(GameBenchmarks.Instance.Counts, _counts, counts);
    }

    private static void Own(Dictionary<string, GameBenchmarks.Sum> now, Dictionary<string, Sum> all, bool counts)
    {
        foreach (var (name, s) in now)
        {
            if (!s.Given)
                continue;
            if (counts)
                Of(all, name).Add(s.Now);
            (s.Now, s.Given) = (0, false);
        }
    }

    void GpuTimes.IReader.Took(string pass, double ms)
    {
        if (pass != null)
        {
            _picture[pass] = _picture.GetValueOrDefault(pass) + ms;
            return;
        }
        _gpu.Add((float)ms);
        foreach (var (name, took) in _picture)
            Of(_steps, name).Add(took);
        _picture.Clear();
    }

    private static Sum Of(Dictionary<string, Sum> sums, string name) => sums.TryGetValue(name, out var s) ? s : sums[name] = new Sum();

    // ---------------------------------------------------------------- what it comes to

    /// <summary>All of them as one.</summary>
    public static BenchmarkMeter All(IReadOnlyList<BenchmarkMeter> sections)
    {
        var all = new BenchmarkMeter { Limit = sections[0].Limit };
        foreach (var s in sections)
        {
            all._frames.AddRange(s._frames);
            all._gpu.AddRange(s._gpu);
            foreach (var (to, from) in new[] { (all._steps, s._steps), (all._work, s._work), (all._mods, s._mods), (all._measures, s._measures), (all._counts, s._counts) })
                foreach (var (name, sum) in from)
                    Of(to, name).Add(sum);
            all._game += s._game;
            all._draw += s._draw;
            all._drawCalls += s._drawCalls;
            all._gameFrames += s._gameFrames;
            all._seen += s._seen;
            all._near += s._near;
            all._checked += s._checked;
            all._same += s._same;
            all._memory = Math.Max(all._memory, s._memory);
            all._allocated += s._allocated;
            all._collections += s._collections;
            all._pauses += s._pauses;
            all._cpu += s._cpu;
        }
        return all;
    }

    public BenchmarkFigures Figures()
    {
        int n = _frames.Count;
        if (n == 0)
            return new() { Name = Name };
        var sorted = _frames.Order().ToArray();
        double total = Milliseconds, seconds = total / 1000, median = At(sorted, 0.5), late = 0, cpu = (_game + _draw) / n, gpu = _gpu.Count == 0 ? 0 : _gpu.Average();
        int stutters = 0;
        foreach (float f in _frames)
        {
            if (f > kFluid) late += f;
            if (f > 2.5 * median && f > median + 8) stutters++;
        }
        double fps = 1000 * n / total;
        var gpus = _gpu.Order().ToArray();
        return new()
        {
            Name = Name, Seconds = Round(seconds), Pictures = n,
            AverageFps = Round(fps), Low1Fps = Round(Low(sorted, 100)), Low01Fps = Round(Low(sorted, 1000)),
            MedianMs = Round(median), P95Ms = Round(At(sorted, 0.95)), P99Ms = Round(At(sorted, 0.99)), WorstMs = Round(sorted[^1]), Stutters = stutters,
            Under60Percent = Round(100 * late / total), GameSpeedPercent = Round(Math.Min(100, 100 * _gameFrames / (seconds * FrameClock.GameHz))),
            GameFrameMs = Round(_game / Math.Max(1, _gameFrames)), DrawMs = Round(_draw / n), GraphicsMs = Round(gpu), GraphicsP99Ms = gpus.Length == 0 ? 0 : Round(At(gpus, 0.99)),
            // (a picture that takes longer than the processor's work for it waited for the card, or for the limit)
            LimitedBy = Limit > 0 && fps > 0.95 * Limit ? "limit" : gpu > cpu || gpu == 0 && total / n > 1.6 * cpu ? "graphics card" : "processor",
            DrawCalls = Round(_drawCalls / n), ProcessorPercent = Round(100 * _cpu.TotalSeconds / (seconds * Environment.ProcessorCount)),
            MemoryMB = Round(_memory / 1048576.0), AllocatedMBPerSecond = Round(_allocated / 1048576.0 / seconds), Collections = _collections, CollectionPausesMs = Round(_pauses.TotalMilliseconds),
            OnPathPercent = _seen == 0 ? 100 : Round(100.0 * _near / _seen), Exact = _checked != 0 && _same == _checked,
            // (a step not drawn in every picture, a handler not called at each: for a picture all the same)
            Mods = Told(_mods, n), ProcessorSteps = Told(_work, n), GraphicsSteps = Told(_steps, Math.Max(1, _gpu.Count)), Measures = Told(_measures, n), Counts = Told(_counts, 0),
            Graph = Graph(_frames), FrameTimes = _frames,
        };
    }

    // The slowest pictures' average, as pictures a second.
    private static double Low(float[] sorted, int part)
    {
        int n = Math.Max(1, sorted.Length / part);
        return 1000 / sorted.TakeLast(n).Average();
    }

    private static double At(float[] sorted, double part) => sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * part))];

    private static Dictionary<string, BenchmarkTime> Told(Dictionary<string, Sum> sums, int pictures) =>
        sums.OrderByDescending(s => s.Value.Total).ToDictionary(s => s.Key, s => new BenchmarkTime(Math.Round(s.Value.Total / (pictures == 0 ? s.Value.Count : pictures), 3), Math.Round(s.Value.Worst, 3)));

    // As wide as the time that went by, not as the pictures drawn: a slow stretch shows as long as it lasted.
    private static float[] Graph(List<float> frames)
    {
        double total = frames.Sum(f => (double)f), at = 0;
        var graph = new float[Math.Min(kGraph, frames.Count)];
        foreach (float f in frames)
        {
            int from = (int)(at * graph.Length / total), to = Math.Min(graph.Length - 1, (int)((at + f) * graph.Length / total));
            for (int i = Math.Min(from, to); i <= to; i++)
                graph[i] = Math.Max(graph[i], MathF.Round(f, 2));
            at += f;
        }
        return graph;
    }

    private static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
    private static double Round(double x) => Math.Round(x, x < 10 ? 2 : 1);
}
