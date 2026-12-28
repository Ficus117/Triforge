using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Triforge.Api;
using Triforge.Diagnostics;
using Triforge.Modding;
using Triforge.Presentation.Settings;
using Triforge.Presentation.Ui;
using Triforge.ZeldaGame;

namespace Triforge.Host;

/// <summary>
/// The benchmarks' list (options, SYSTEM), how one is played, its past results; and what mods and the command line start.
/// Tests: --benchmark FILE plays one once the game is ready, asks nothing and shows its results; with
/// --TF_BENCHMARK=PICTURE[,passes][,capped][,weigh] (own, fast, balanced, beautiful) its results are written, then the game quits.
/// </summary>
internal static class BenchmarkMenu
{
    /// <summary>Makes one ready to be played.</summary>
    public delegate BenchmarkRun Maker(Benchmark benchmark, BenchmarkOptions options, BenchmarkTarget tried);

    private static Maker s_make;
    private static BenchmarkOptions s_options = new() { WeighsSettings = true };   // as chosen the last time

    /// <summary>Once the game is ready.</summary>
    public static void Start(Maker make, Action quit)
    {
        s_make = make;
        GameSettings.OpenBenchmarks = Open;
        GameBenchmarks.Triforges = BenchmarkForMods.Triforges;
        GameBenchmarks.Runner = (b, o) => Play(b, o, null, null);
        GameBenchmarks.Stopper = () => (UiScreens.Top as BenchmarkScreen)?.Close();
        string[] args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "--benchmark");
        if (i < 0 || i + 1 >= args.Length)
            return;
        var options = new BenchmarkOptions();
        bool alone = LaunchArgs.Get("TF_BENCHMARK") is { Length: > 0 };
        foreach (string word in (LaunchArgs.Get("TF_BENCHMARK") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            options = Enum.TryParse<BenchmarkPicture>(word, ignoreCase: true, out var p) && !char.IsDigit(word[0]) ? options with { Picture = p }
                : int.TryParse(word, out int n) ? options with { Passes = n } : word == "capped" ? options with { Unlimited = false }
                : word == "weigh" ? options with { WeighsSettings = true } : options;
        string why = Play(GameBenchmarks.Instance.Open(args[i + 1]), options with { ShowsResults = !alone }, null, null, alone ? quit : null);
        if (why != null)
        {
            GameLog.Log($"[BENCH] not played: {why}");
            if (alone)
                quit();
        }
    }

    /// <summary>The reason it cannot be played, null when it is.</summary>
    /// <param name="tried">what was advised for a frame rate, to play it with</param>
    /// <param name="before">the results they were advised from</param>
    public static string Play(Benchmark benchmark, BenchmarkOptions options, BenchmarkTarget tried, BenchmarkResult before, Action after = null)
    {
        if ((benchmark.Problem ?? BenchmarkRun.Refusal()) is { } why)
            return why;
        BenchmarkScreen.Run(s_make(benchmark, options, tried), before, after);
        return null;
    }

    /// <summary>The same, the player told when it cannot.</summary>
    public static void PlayOrTell(Benchmark benchmark, BenchmarkOptions options, BenchmarkTarget tried = null, BenchmarkResult before = null)
    {
        if (Play(benchmark, options, tried, before) is { } why)
            Tell(EngineTexts.BenchCannot, why);
    }

    public static void Tell(string title, string text) =>
        UiScreens.Open(new ConfirmScreen(new Question(title, char.ToUpperInvariant(text[0]) + text[1..] + (text[^1] == '.' ? "" : "."), Array.Empty<(string, string)>(), null, EngineTexts.BenchDone), () => { }));

    // ---------------------------------------------------------------- the list

    private static void Open() => UiScreens.Open(new ModMenuScreen(List(), null));

    private static ModMenu List()
    {
        var menu = new ModMenu(EngineTexts.BenchTitle, EngineTexts.BenchSubtitle);
        var all = GameBenchmarks.Instance.All;
        foreach (var of in all.GroupBy(b => (b.Mod, b.IsTriforges)))
        {
            menu.Header(of.Key.IsTriforges ? "Triforge" : of.Key.Mod?.Name ?? EngineTexts.BenchMine);
            foreach (var b in of)
                if (b.Problem is { } why)
                    menu.Button(b.Name, () => Tell(EngineTexts.BenchCannot, why), $"{EngineTexts.BenchCannot}: {why}.");
                else
                    menu.Submenu(b.Name, () => One(b), About(b));
        }
        if (all.Count == 0)
            menu.Text(EngineTexts.BenchNone);
        menu.Header(EngineTexts.BenchNew);
        menu.Button(EngineTexts.BenchMakeNow, BenchmarkMaker.ThisSession, EngineTexts.BenchMakeNowHelp);
        menu.Screen(EngineTexts.BenchMake, BenchmarkMaker.Choose, EngineTexts.BenchMakeHelp);
        return BenchmarkForMods.Any ? menu.Submenu(EngineTexts.BenchForMods, BenchmarkForMods.Mods, EngineTexts.BenchForModsHelp) : menu;
    }

    public static string Length(Benchmark b)
    {
        string time = ReplayPlayer.Clock(b.Recording?.Measured ?? 0);
        return b.Sections.Count == 1 ? EngineTexts.BenchAboutOne.Format(time) : EngineTexts.BenchAbout.Format(b.Sections.Count, time);
    }

    private static string About(Benchmark b)
    {
        string about = $"{Length(b)}: {string.Join(", ", b.Sections)}.";
        string text = b.Help ?? b.Recording.Text;
        return (string.IsNullOrEmpty(text) ? "" : text + " ") + about + (b.Mod == null ? "" : " " + EngineTexts.BenchFrom.Format(b.Mod.Name));
    }

    private static ModMenu One(Benchmark b)
    {
        var menu = new ModMenu(b.Name, Length(b))
            .Choice(EngineTexts.BenchPicture, new[] { (BenchmarkPicture.Own, EngineTexts.BenchPictureMine.Text), (BenchmarkPicture.Fast, EngineTexts.SpeedFast.Text), (BenchmarkPicture.Balanced, EngineTexts.SpeedBalanced.Text), (BenchmarkPicture.Beautiful, EngineTexts.SpeedBeautiful.Text) },
                () => s_options.Picture, v => s_options = s_options with { Picture = v }, EngineTexts.BenchPictureHelp)
            .Choice(EngineTexts.BenchRate, new[] { (true, EngineTexts.BenchRateFree.Text), (false, EngineTexts.BenchRateOwn.Text) }, () => s_options.Unlimited, v => s_options = s_options with { Unlimited = v }, EngineTexts.BenchRateHelp)
            .Choice(EngineTexts.BenchPasses, new[] { "1", "2", "3", "4", "5" }, () => s_options.Passes - 1, v => s_options = s_options with { Passes = v + 1 }, EngineTexts.BenchPassesHelp)
            .Choice(EngineTexts.BenchWeigh, new[] { (true, Language.Say("On")), (false, Language.Say("Off")) }, () => s_options.WeighsSettings, v => s_options = s_options with { WeighsSettings = v }, EngineTexts.BenchWeighHelp)
            .Button(EngineTexts.BenchStart, () => PlayOrTell(b, s_options), EngineTexts.BenchStartHelp)
            .Submenu(EngineTexts.BenchPast, () => Past(b));
        // (a mod's own is the mod's: only its maker changes it, as Triforge's are its own)
        if (b.IsTriforges ? BenchmarkForMods.Source != null : b.Mod == null || ModPackages.IsMakersBuild(b.Mod.Context.Folder))
            menu.Screen(EngineTexts.BenchEdit, () => BenchmarkMaker.Open(b), EngineTexts.BenchEditHelp);
        return menu;
    }

    private static ModMenu Past(Benchmark b)
    {
        var menu = new ModMenu(EngineTexts.BenchPast, b.Name);
        var past = BenchmarkResults.Of(b.Recording.Id);
        if (past.Count == 0)
            return menu.Text(EngineTexts.BenchPastNone);
        foreach (var r in past)
        {
            string how = $"{Picture(r.Options.Picture)}, {(r.Options.Unlimited ? EngineTexts.BenchRateFree : EngineTexts.BenchRateOwn).Text}";
            menu.Screen($"{r.Time:yyyy-MM-dd HH:mm}   {r.Overall.AverageFps:0} FPS", () => UiScreens.Open(new BenchmarkResultsScreen(b, r, BenchmarkResults.Before(r), fresh: false)),
                $"{how}. {EngineTexts.BenchLow1}: {r.Overall.Low1Fps:0.#} FPS. {r.Device?.Window}. Triforge {r.Triforge}. {string.Join(", ", r.Mods)}");
        }
        return menu;
    }

    public static string Picture(BenchmarkPicture p) => p switch
    {
        BenchmarkPicture.Fast => EngineTexts.SpeedFast, BenchmarkPicture.Balanced => EngineTexts.SpeedBalanced, BenchmarkPicture.Beautiful => EngineTexts.SpeedBeautiful, _ => EngineTexts.BenchPictureMine,
    };
}

/// <summary>The results kept: the profile's benchmarks/results folder, a .json each, with a .csv of the time of every picture.</summary>
internal static class BenchmarkResults
{
    private static readonly System.Text.Json.JsonSerializerOptions s_json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private static string Folder => Path.Combine(GameBenchmarks.Folder, "results");

    public static string Json(BenchmarkResult r) => System.Text.Json.JsonSerializer.Serialize(r, s_json);

    public static void Keep(BenchmarkResult r)
    {
        string file = Path.Combine(Folder, $"{SafeName(r.Benchmark)}-{r.Time:yyyy-MM-dd-HH-mm-ss}");
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(file + ".json", Json(r));
            using var csv = new StreamWriter(file + ".csv");
            csv.WriteLine("section,picture,ms");
            foreach (var s in r.Sections)
                for (int i = 0; i < s.FrameTimes.Count; i++)
                    csv.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"\"{s.Name.Replace("\"", "\"\"")}\",{i + 1},{s.FrameTimes[i]:0.###}"));
            GameLog.Log($"[BENCH] results kept: benchmarks/results/{Path.GetFileName(file)}.json");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { GameLog.Log($"[BENCH] the results were not kept: {ex.Message}"); }
    }

    /// <summary>A name a file can have on every system.</summary>
    public static string SafeName(string name)
    {
        string safe = new string(name.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ' ? c : '-').ToArray()).Trim(' ', '-');
        return safe.Length == 0 ? "benchmark" : safe.Length > 60 ? safe[..60] : safe;
    }

    /// <summary>A benchmark's, the newest first.</summary>
    public static List<BenchmarkResult> Of(string id)
    {
        var all = new List<BenchmarkResult>();
        if (Directory.Exists(Folder))
            foreach (string f in Directory.EnumerateFiles(Folder, "*.json"))
                try
                {
                    if (System.Text.Json.JsonSerializer.Deserialize<BenchmarkResult>(File.ReadAllText(f), s_json) is { } r && r.BenchmarkId == id)
                        all.Add(r);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { GameLog.LogOnce("bench " + f, $"[BENCH] {Path.GetFileName(f)} cannot be read: {ex.Message}"); }
        return all.OrderByDescending(r => r.Time).ToList();
    }

    /// <summary>The last one before it, played the same way; null: there is none.</summary>
    public static BenchmarkResult Before(BenchmarkResult r) =>
        Of(r.BenchmarkId).Find(o => o.Time < r.Time.AddSeconds(-1) && o.Options.Picture == r.Options.Picture && o.Options.Unlimited == r.Options.Unlimited && o.IsComparable);

    /// <summary>What was not the same in it, in words; "" when nothing was.</summary>
    public static string Differs(BenchmarkResult now, BenchmarkResult then)
    {
        var d = new List<string>();
        if (now.Triforge != then.Triforge)
            d.Add($"Triforge {then.Triforge}");
        var (gone, come) = (then.Mods.Except(now.Mods).ToList(), now.Mods.Except(then.Mods).ToList());
        if (gone.Count != 0) d.Add(string.Format(Language.Say("with {0}"), string.Join(", ", gone)));
        if (come.Count != 0) d.Add(string.Format(Language.Say("without {0}"), string.Join(", ", come)));
        if (now.Device?.Window != then.Device?.Window) d.Add(then.Device?.Window);
        if (now.Device?.Graphics != then.Device?.Graphics) d.Add(then.Device?.Graphics);
        if (!now.Tried.SequenceEqual(then.Tried)) d.Add(then.Tried.Count == 0 ? Language.Say("with your settings") : string.Join(", ", then.Tried));
        return string.Join("; ", d);
    }
}
