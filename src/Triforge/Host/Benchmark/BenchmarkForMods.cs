using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Triforge.Api;
using Triforge.Modding;

namespace Triforge.Host;

/// <summary>
/// The benchmarks' pages for a mod's maker, with no code to write: which settings of the mod's own menus are weighed
/// (<see cref="WeighedSettings"/>) and which benchmarks come with it. Both are part of the .tfmod it is published in. The same for Triforge itself, run from its source.
/// </summary>
internal static class BenchmarkForMods
{
    private const string kNo = "Not weighed";

    private static IEnumerable<ModContext> Makers => ModLoader.Contexts.Where(c => ModPackages.IsMakersBuild(c.Folder)).OrderBy(c => c.Mod.Name, StringComparer.OrdinalIgnoreCase);

    /// <summary>A mod runs from its maker's build (one installed from a .tfmod is changed by nobody here), or Triforge from its source.</summary>
    public static bool Any => Source != null || Makers.Any();

    // ---------------------------------------------------------------- Triforge's own

    private const string kResources = "benchmarks/";
    private static readonly Lazy<string> s_source = new(() =>
    {
        for (var at = new DirectoryInfo(AppContext.BaseDirectory); at != null; at = at.Parent)
            if (File.Exists(Path.Combine(at.FullName, "Triforge.csproj")))
                return Path.Combine(at.FullName, WeighedSettings.Folder);
        return null;
    });
    private static List<Benchmark> s_builtIn;

    /// <summary>The folder of Triforge's own in its source, when the program was built from it here; null: not so.</summary>
    public static string Source => s_source.Value;

    public static bool IsTriforges(string file) => Source != null && Path.GetDirectoryName(file) == Source;

    /// <summary>Those that are part of the program; run from its source, those that will be.</summary>
    public static IEnumerable<Benchmark> Triforges()
    {
        if (Source != null)
            return Directory.Exists(Source) ? Files(Source).Select(f => new Benchmark(f, null, null) { IsTriforges = true }) : Array.Empty<Benchmark>();
        var program = typeof(BenchmarkForMods).Assembly;
        return s_builtIn ??= program.GetManifestResourceNames().Where(r => r.StartsWith(kResources, StringComparison.Ordinal)).Order(StringComparer.OrdinalIgnoreCase)
            .Select(r => new Benchmark(Path.GetFileNameWithoutExtension(r), null, null, () =>
            {
                using var from = program.GetManifestResourceStream(r);
                var bytes = new MemoryStream();
                from.CopyTo(bytes);
                return bytes.ToArray();
            }) { IsTriforges = true }).ToList();
    }

    private static IEnumerable<string> Files(string folder) => Directory.GetFiles(folder, "*" + Engine.Play.BenchmarkRecording.Extension).Order(StringComparer.OrdinalIgnoreCase);

    /// <summary>What benchmarks are given with: a mod, or Triforge (no mod).</summary>
    private sealed record Place(ModContext Mod)
    {
        public string Name => Mod?.Mod.Name ?? "Triforge";
        public string Version => Mod?.Mod.Version.ToString() ?? CrashReport.Version;
        public string It => Mod == null ? "Triforge" : "the mod";
        public string Folder => Mod == null ? Source : Path.Combine(Mod.Folder, WeighedSettings.Folder);
        public string MadeWith(Benchmark b) => Mod == null ? b.Recording?.Made.Triforge : WeighedSettings.MadeWith(b.Recording, Mod.Mod.Id);
        /// <summary>The version it was made with, null when it is this one (or it does not tell).</summary>
        public string Older(Benchmark b) => MadeWith(b) is { } made && made != Version ? made : null;

        public void Put(string name, byte[] bytes)
        {
            if (Mod != null)
                WeighedSettings.Put(Mod, $"{WeighedSettings.Folder}/{name}", bytes);
            else if (bytes == null)
                File.Delete(Path.Combine(Source, name));
            else
            {
                Directory.CreateDirectory(Source);
                File.WriteAllBytes(Path.Combine(Source, name), bytes);
            }
        }
    }

    // ---------------------------------------------------------------- the pages

    public static ModMenu Mods()
    {
        var menu = new ModMenu(Presentation.Ui.EngineTexts.BenchForMods, "What you are making");
        if (Source != null)
            menu.Submenu("Triforge", () => One(new(null)), "The benchmarks every player has.");
        foreach (var c in Makers)
            menu.Submenu(c.Mod.Name, () => One(new(c)), "Its settings to weigh and its benchmarks.");
        return menu;
    }

    private static ModMenu One(Place of)
    {
        var menu = new ModMenu(of.Name, $"Version {of.Version}, for benchmarks") { Again = () => One(of) };
        if (of.Mod != null)
            menu.Header("Its settings")
                .Submenu($"Settings to weigh ({GameBenchmarks.Instance.Weighable.Count(w => w.Mod == of.Mod.Mod)})", () => Settings(of.Mod), "Choose which of the mod's settings are turned off and on by a benchmark, to tell the player what each one costs and which to change.");
        menu.Header("Its benchmarks");
        var its = GameBenchmarks.Instance.All.Where(b => b.Mod == of.Mod?.Mod && b.IsTriforges == (of.Mod == null)).ToList();
        foreach (var b in its)
            menu.Submenu(b.Name, () => Its(of, b), of.Older(b) is { } old ? $"Made {(old == "" ? "without the mod" : $"with version {old} of {of.It}")}: update its replay for version {of.Version}." : BenchmarkMenu.Length(b) + ".");
        if (its.Count == 0)
            menu.Text($"None yet: the players of {(of.Mod == null ? "Triforge" : "this mod")} have nothing to run.");
        menu.Submenu("Add one of yours", () => Add(of), $"Puts a benchmark you made in {of.It}.").Header("When it is published");
        return menu.Text(of.Mod == null ? $"They are in the next build of Triforge, for every player. They are kept in {Source}."
            : WeighedSettings.ProjectOf(of.Mod.Folder) is { } project ? $"All of this is part of the mod's file (.tfmod) you publish. It is kept in {Path.Combine(project, "Package", WeighedSettings.Folder)}."
            : $"All of this is part of the mod's file (.tfmod) you make from this build. It is kept in {of.Folder}.");
    }

    private static ModMenu Its(Place of, Benchmark b)
    {
        var menu = new ModMenu(b.Name, of.Name)
            .Entry("Made with version", () => of.MadeWith(b) is { Length: > 0 } made ? made : "None", $"Of {of.It}, when the replay was last saved{(of.Older(b) != null ? ". Another version can make Link leave the recorded path: update it before you publish." : ": this one.")}")
            .Screen("Update the replay", () => BenchmarkMaker.Open(b), $"Opens it in the benchmark editor. Look at each section, change what you want and save: it is played again with this version of {of.It}, and takes the old one's place in it.");
        // (one the mod's code gives is not taken out here: its line of code would find nothing)
        return Path.GetDirectoryName(b.FilePath) == of.Folder ? menu.Button($"Take it out of {of.It}", () => Try(of.Name, () =>
        {
            string name = Path.GetFileName(b.FilePath), kept = Path.Combine(GameBenchmarks.Folder, name);
            byte[] bytes = File.ReadAllBytes(b.FilePath);
            Directory.CreateDirectory(GameBenchmarks.Folder);
            if (!File.Exists(kept))
                File.WriteAllBytes(kept, bytes);
            of.Put(name, null);
            Presentation.Ui.UiScreens.Top?.Close();
        }), "It stays in your own list.") : menu;
    }

    private static ModMenu Add(Place of)
    {
        var menu = new ModMenu("Add one of yours", of.Name);
        var own = GameBenchmarks.Instance.All.Where(b => b.Mod == null && !b.IsTriforges && b.Problem == null).ToList();
        foreach (var b in own)
            menu.Button(b.Name, () => Try(of.Name, () => Add(of, b)),
                $"Puts a copy in {of.It}, called {Free(of)}: everyone who has {(of.Mod == null ? "it" : "the mod")} finds it in their list. {BenchmarkMenu.Length(b)}. The game you recorded is in it, without the name of its file.");
        return own.Count == 0 ? menu.Text("Make a benchmark first: Benchmark, From what you just played.") : menu;
    }

    private static void Add(Place of, Benchmark b)
    {
        if (!b.Recording.Nameless)
        {
            BenchmarkMenu.Tell("Save it again first", "It was made by an earlier version, and the name of your game's file is still in it. Open it with Edit in the list of benchmarks, save it, then add it here.");
            return;
        }
        var copy = Engine.Play.BenchmarkRecording.Read(File.ReadAllBytes(b.FilePath));   // (the player's own keeps its name)
        copy.Name = Free(of);
        of.Put(BenchmarkResults.SafeName(copy.Name) + Engine.Play.BenchmarkRecording.Extension, copy.ToBytes());
        Presentation.Ui.UiScreens.Top?.Close();
    }

    // Called like what it is given with; a number after it when there is one already.
    private static string Free(Place of)
    {
        var taken = GameBenchmarks.Instance.All.Where(b => b.Mod == of.Mod?.Mod && b.IsTriforges == (of.Mod == null)).Select(b => b.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Enumerable.Range(1, 999).Select(n => n == 1 ? of.Name : $"{of.Name} {n}").First(n => !taken.Contains(n) && !File.Exists(Path.Combine(of.Folder, BenchmarkResults.SafeName(n) + Engine.Play.BenchmarkRecording.Extension)));
    }

    /// <summary>The name offered for a new one: the mod's it is made for, when that is certain; null: none.</summary>
    public static string NameFor(ModContext mod) => mod?.Mod.Name ?? (Makers.Take(2).ToList() is [var one] ? one.Mod.Name : Source != null && !Makers.Any() ? "Triforge" : null);

    // ---------------------------------------------------------------- the settings

    private static ModMenu Settings(ModContext mod)
    {
        var menu = new ModMenu("Settings to weigh", mod.Mod.Name)
            .Text("A benchmark turns each one chosen off and on, and tells the player what it costs. Choose what only changes the picture: a setting that changes how the game plays makes Link leave the recorded path.");
        var given = GameBenchmarks.Instance.Given.Where(g => g.Mod == mod.Mod).ToList();
        var offered = WeighedSettings.Offered(mod).Where(o => !given.Exists(g => g.Line.Label == o.Line.Label)).ToList();
        var chosen = WeighedSettings.Read(mod).ToDictionary(c => c.Setting, c => c.Without);
        foreach (var page in offered.GroupBy(o => o.Page))
        {
            menu.Header(page.Key == "" ? "In the game's options" : page.Key);
            foreach (var o in page)
            {
                // (a slider: its two ends)
                var against = o.IsSwitch ? new[] { "Off" } : o.Line.Choices.Length <= 12 ? o.Line.Choices : new[] { o.Line.Choices[0], o.Line.Choices[^1] };
                if (chosen.TryGetValue(o.Path, out string now) && !against.Contains(now))
                    against = against.Append(now).ToArray();
                menu.Choice(o.Line.Label, against.Select(a => o.IsSwitch && a == "Off" ? "Weighed" : "Against: " + a).Prepend(kNo).ToArray(),
                    () => chosen.TryGetValue(o.Path, out string w) ? 1 + Array.IndexOf(against, w) : 0,
                    v => Try("The choice", () =>
                    {
                        WeighedSettings.Choose(mod, o.Path, v == 0 ? null : against[v - 1]);
                        if (v == 0)
                            chosen.Remove(o.Path);
                        else
                            chosen[o.Path] = against[v - 1];
                    }), (o.Line.Help == "" ? "" : o.Line.Help + "\n") + (o.IsSwitch ? "" : "Choose the one that costs the least: the player's is weighed against it. ") + $"Now: {o.Line.Choices[o.Line.Current]}.");
            }
        }
        if (given.Count != 0)
            menu.Header("Given by the mod's code");
        foreach (var (_, line, off) in given)
            menu.Entry(line.Label, () => "Against: " + line.Choices[off], "The mod's code gives it (AddBenchmarkSetting): it is always weighed.");
        if (offered.Count + given.Count == 0)
            menu.Text("This mod has no switch, choice or slider in a menu the game knows (ModMenu). Settings on a screen the mod draws itself need a line of code: AddBenchmarkSetting.");
        return menu;
    }

    private static void Try(string what, Action act)
    {
        try { act(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { BenchmarkMenu.Tell(what + " was not saved", ex.Message); }
    }
}
