using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Triforge.Modding;
using Triforge.Presentation.Settings;

namespace Triforge.Api;

/// <summary>
/// The mods' settings a benchmark weighs, chosen in the game with no code: every switch, choice and slider of a mod's menus can be
/// (<see cref="Offered"/>), and those chosen are kept in the mod's own folder (Benchmarks/weighed.json), so that they go with it. In
/// a mod's project they are kept in its Package folder too, which its .tfmod is made with. Only its maker chooses them: in a mod
/// installed from a .tfmod nothing can be changed, and what was not in it does not count.
/// </summary>
internal static class WeighedSettings
{
    public const string Folder = "Benchmarks", FileName = "weighed.json";
    private const int kDeep = 4, kMostLines = 400, kMostSteps = 200;

    /// <summary>A setting chosen, as it is in the file.</summary>
    /// <param name="Setting">where it is in the mod's menus: "Settings / Grass"</param>
    /// <param name="Without">its choice that costs the least, as the menu shows it</param>
    public sealed record Chosen(string Setting, string Without);

    private sealed record Kept(Chosen[] Settings);

    /// <summary>A setting of the mod's menus.</summary>
    /// <param name="Page">the title it is under, "": the engine's own options</param>
    /// <param name="IsSwitch">off or on</param>
    public sealed record Offer(string Path, string Page, Setting Line, bool IsSwitch);

    private static readonly JsonSerializerOptions s_json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // ---------------------------------------------------------------- what there is to choose

    /// <summary>Every setting of the mod's that could be weighed: its menus are gone through, nothing in them is pressed.</summary>
    /// <param name="only">the ones wanted: no other menu is opened</param>
    public static List<Offer> Offered(ModContext mod, IReadOnlyCollection<string> only = null)
    {
        var found = new List<Offer>();
        var seen = new HashSet<string>();
        foreach (var entry in mod.Menus.Where(e => e.Build != null))
            Through(mod, entry.Build, entry.Label, entry.Label, 1, only, seen, found);
        foreach (var line in GameSettings.All.Where(s => s.Group == mod.Mod.Name && s.Key == $"{mod.Mod.Id}.{s.Label}" && s.Run == null && s.Choices.Length > 1))
            Add(mod, $"Options / {line.Label}", "", line.Label, line.Help, line.Choices, () => line.Get(), v => line.Set(v), line.Applies, seen, found);
        return only == null ? found : found.FindAll(o => only.Contains(o.Path));
    }

    private static void Through(ModContext mod, Func<ModMenu> open, string path, string page, int deep, IReadOnlyCollection<string> only, HashSet<string> seen, List<Offer> found)
    {
        if (only != null && !only.Any(o => o.StartsWith(path + " / ", StringComparison.Ordinal)))
            return;
        ModMenu menu = null;
        try { menu = open(); }
        catch (Exception ex) { ModLog.Error(mod.Mod, $"menu '{path}'", ex); }
        foreach (var l in menu?.Lines ?? Array.Empty<ModMenu.Line>())
        {
            if (found.Count >= kMostLines)
                return;
            string at = $"{path} / {l.Label}";
            // (some menus put what was changed to use when they close)
            void Set<T>(Action<T> set, T value)
            {
                set(value);
                menu.OnClose?.Invoke();
            }
            switch (l.Kind)
            {
                case ModMenu.Kind.Header:
                    page = l.Label;
                    break;
                case ModMenu.Kind.Toggle:
                    Add(mod, at, page, l.Label, l.Help, new[] { "Off", "On" }, () => l.GetBool() ? 1 : 0, v => Set(l.SetBool, v != 0), l.Enabled, seen, found);
                    break;
                case ModMenu.Kind.Choice when l.Choices.Length > 1:
                    Add(mod, at, page, l.Label, l.Help, l.Choices, l.GetInt, v => Set(l.SetInt, v), l.Enabled, seen, found);
                    break;
                case ModMenu.Kind.Slider:
                    int step = Math.Max(l.Step, (l.Max - l.Min + kMostSteps - 1) / kMostSteps);
                    int[] values = Enumerable.Range(0, (l.Max - l.Min) / step + 1).Select(i => l.Min + i * step).Append(l.Max).Distinct().ToArray();
                    int own = values[0];   // (the player's may be between two steps: it is put back as it was)
                    int Nearest(int value) => Enumerable.Range(0, values.Length).MinBy(i => Math.Abs((long)values[i] - value));
                    Add(mod, at, page, l.Label, l.Help, values.Select(v => Shown(l, v)).ToArray(), () => Nearest(own = l.GetInt()), i => Set(l.SetInt, i == Nearest(own) ? own : values[i]), l.Enabled, seen, found);
                    break;
                case ModMenu.Kind.Submenu when deep < kDeep:
                    Through(mod, l.Open, at, l.Label, deep + 1, only, seen, found);
                    break;
            }
        }
    }

    private static string Shown(ModMenu.Line l, int value)
    {
        try { return l.Format?.Invoke(value) ?? value.ToString(); }
        catch (Exception) { return value.ToString(); }
    }

    private static void Add(ModContext mod, string path, string page, string label, string help, string[] choices, Func<int> get, Action<int> set, Func<bool> enabled, HashSet<string> seen, List<Offer> found)
    {
        string one = path;
        for (int n = 2; !seen.Add(one); n++)   // (two of the same name, under two titles)
            one = $"{path} ({n})";
        var line = mod.Weighed(one, label, choices, get, set, enabled);
        line.Help = help ?? "";
        found.Add(new(one, page, line, choices is ["Off", "On"]));
    }

    // ---------------------------------------------------------------- those chosen

    private static List<(Mod, Setting, int)> s_chosen;

    /// <summary>Those of every mod, ready to be weighed.</summary>
    public static List<(Mod Mod, Setting Line, int Off)> All => s_chosen ??= ModLoader.Contexts.ToList().SelectMany(Of).ToList();

    /// <summary>They are looked for again the next time.</summary>
    public static void Forget() => s_chosen = null;

    private static IEnumerable<(Mod, Setting, int)> Of(ModContext mod)
    {
        var chosen = Read(mod);
        if (chosen.Count == 0)
            yield break;
        var offered = Offered(mod, chosen.Select(c => c.Setting).ToHashSet());
        foreach (var c in chosen)
        {
            var line = offered.Find(o => o.Path == c.Setting)?.Line;
            int off = line == null ? -1 : Array.IndexOf(line.Choices, c.Without);
            if (off >= 0)
                yield return (mod.Mod, line, off);
            else
                Diagnostics.GameLog.LogOnce($"weighed {mod.Mod.Id} {c.Setting}", $"[BENCH] {mod.Mod.Id}: '{c.Setting}' without it at '{c.Without}' is no longer in its menus: not weighed");
        }
    }

    public static List<Chosen> Read(ModContext mod)
    {
        string file = Path.Combine(mod.Folder, Folder, FileName);
        try
        {
            if (File.Exists(file) && ModPackages.IsMakers(mod.Folder, $"{Folder}/{FileName}"))
                return JsonSerializer.Deserialize<Kept>(File.ReadAllText(file), s_json)?.Settings?.Where(c => c is { Setting: not null, Without: not null }).ToList() ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { ModLog.Error(mod.Mod, $"{Folder}/{FileName}", ex); }
        return new();
    }

    /// <summary>Chosen, with the choice it is weighed against; null: no more.</summary>
    public static void Choose(ModContext mod, string setting, string without)
    {
        var all = Read(mod);
        int at = all.FindIndex(c => c.Setting == setting);
        if (at >= 0)
            all.RemoveAt(at);
        if (without != null)
            all.Insert(at >= 0 ? at : all.Count, new(setting, without));
        Put(mod, $"{Folder}/{FileName}", all.Count == 0 ? null : JsonSerializer.SerializeToUtf8Bytes(new Kept(all.ToArray()), s_json));
        Forget();
    }

    // ---------------------------------------------------------------- the mod's files

    /// <summary>
    /// A file of the mod's written, or taken out (null): in the mod that runs, and in its project, at the same place when it is there or
    /// else in its Package folder.
    /// </summary>
    /// <param name="path">in the mod's folder: "Benchmarks/weighed.json"</param>
    public static void Put(ModContext mod, string path, byte[] bytes)
    {
        if (!ModPackages.IsMakersBuild(mod.Folder))
            throw new UnauthorizedAccessException("only the mod's maker can change it");
        path = path.Replace('/', Path.DirectorySeparatorChar);
        var files = new List<string> { Path.Combine(mod.Folder, path) };
        if (ProjectOf(mod.Folder) is { } project)
            files.Add(Path.Combine(project, path) is var there && File.Exists(there) ? there : Path.Combine(project, "Package", path));
        foreach (string file in files)
            if (bytes != null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllBytes(file, bytes);
            }
            else if (File.Exists(file))
                File.Delete(file);
    }

    /// <summary>The version of the mod a benchmark was made with, "": the mod was not there; null when it cannot be opened.</summary>
    public static string MadeWith(string file, string id)
    {
        try { return Engine.Play.ReplayFile.SetupOf(File.ReadAllBytes(file)) is { } setup ? With(setup, id) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    public static string MadeWith(Engine.Play.BenchmarkRecording made, string id) =>
        made == null ? null : With(made.Sections[0].Parts[0].Setup, id);

    private static string With(Engine.Play.ReplaySetup setup, string id) => setup?.Same?.Mods?.FirstOrDefault(m => m.Id == id)?.Version ?? "";

    /// <summary>
    /// The project a mod is built from, null when it is not on this computer: the mod template builds into .triforge/Mods/(project), next
    /// to the solution or to the project itself.
    /// </summary>
    public static string ProjectOf(string folder)
    {
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        string mods = Path.GetDirectoryName(folder), work = Path.GetDirectoryName(mods ?? ""), root = Path.GetDirectoryName(work ?? ""), name = Path.GetFileName(folder) + ".csproj";
        if (root == null || Path.GetFileName(mods) != "Mods" || Path.GetFileName(work) != ".triforge")
            return null;
        if (File.Exists(Path.Combine(root, name)))
            return root;
        try { return Directory.EnumerateDirectories(root).SelectMany(d => Directory.EnumerateDirectories(d).Prepend(d)).FirstOrDefault(d => File.Exists(Path.Combine(d, name))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}
