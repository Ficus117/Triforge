using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

using Triforge.Modding;

namespace Triforge.Api;

/// <summary>What the game gives a mod: its folder, a log, saved settings and data, and the ways to add content.</summary>
public sealed class ModContext
{
    /// <summary>The mod.</summary>
    public Mod Mod { get; }

    /// <summary>The mod's own folder (Mods/ModId): its pictures, data and settings.</summary>
    public string Folder { get; }

    /// <summary>Settings kept between plays (saved in the mod's folder, settings.json).</summary>
    public ModSettings Settings { get; }

    /// <summary>
    /// Data of the game file being played (quest progress, things found...): saved when the game saves the
    /// file, read back when the file is played again, empty for a new file. Like the game's own progress, what
    /// was not saved is lost when Link dies or the game is quit without saving.
    /// </summary>
    public ModFileData FileData { get; }

    /// <summary>The mod's own achievements: add them here (or in its Content/achievements.json), unlock them as it likes.</summary>
    public ModAchievementSet Achievements => _achievements ??= new ModAchievementSet(Mod);
    private ModAchievementSet _achievements;

    internal readonly List<ModMenuEntry> Menus = new();

    internal ModContext(Mod mod, string folder)
    {
        Mod = mod;
        Folder = folder;
        Settings = new ModSettings(Path.Combine(folder, "settings.json"));
        FileData = new ModFileData(mod.Id);
        Logger = new ModLogger(mod);
        (ServerPart, Server) = ServerHub.Of(mod);
    }

    /// <summary>The player's part's line to the mod's double on the server (what it shares and says, applied here).</summary>
    public ServerLink Server { get; }

    /// <summary>The mod's server part (given to <see cref="Mod.LoadServer"/>).</summary>
    internal ModServer ServerPart { get; }

    // the mod's channel in the mods' log (Mods/mods.log, every line under the mod's id)
    internal ModLogger Logger { get; }

    /// <summary>Writes a line to Mods/mods.log under the mod's id.</summary>
    public void Log(string message) => Logger.Info(message);

    /// <summary>A warning in the mods' log (shown on the loading screen while the mods load).</summary>
    public void LogWarning(string message) => Logger.Warning(message);

    /// <summary>An error in the mods' log, with the exception's stack if given (shown on the loading screen while the mods load).</summary>
    public void LogError(string message, Exception exception = null) => Logger.Error(message, exception);

    /// <summary>
    /// What the mod is doing now, shown under its name on the loading screen ("Building the rooms", "Music"...)
    /// while it loads; <paramref name="done"/> of <paramref name="total"/> moves its part of the progress bar.
    /// </summary>
    public void Progress(string step, int done = 0, int total = 0) => ModLoading.Report(Mod, step, done, total);

    /// <summary>Full path of a file of the mod's folder.</summary>
    public string PathOf(string relativePath) => Path.Combine(Folder, relativePath);

    /// <summary>Loads a PNG of the mod's folder, cut in frames of frameWidth x frameHeight (0 = whole picture).</summary>
    public ModImage LoadImage(string relativePath, int frameWidth = 0, int frameHeight = 0) =>
        ModImage.Load(PathOf(relativePath), frameWidth, frameHeight);

    /// <summary>
    /// Adds a shader of the mod to the game's picture, in place of one of its steps, before it or after it. When several mods take the
    /// same step's place, the last one added that is on is drawn. See <see cref="ModShader"/>.
    /// </summary>
    /// <param name="relativePath">The compiled shader in the mod's folder ("Shaders/Water.mgfx").</param>
    public ModShader AddShader(string relativePath, ShaderStep step, ShaderPlace place = ShaderPlace.Instead) => new(Mod, Folder, relativePath, step, place, null);

    /// <summary>
    /// Adds a picture that a shader of the mod draws before the game's picture goes through its steps, for its other shaders to read
    /// (<see cref="ShaderMap"/>), drawn in the order they are added.
    /// </summary>
    /// <param name="scale">Its size: 1 as many pixels as the game's picture, 0.5 half as many each way...</param>
    /// <param name="precise">16-bit numbers, below 0 and above 1 too, rather than 8 bits from 0 to 1.</param>
    public ShaderMap AddShaderMap(string relativePath, float scale = 1f, bool precise = false) =>
        scale is > 0f and <= 8f ? new ShaderMap(Mod, Folder, relativePath, new Presentation.Hd.FxMap { Scale = scale, Precise = precise })
        : throw new ArgumentOutOfRangeException(nameof(scale), "above 0, up to 8");

    /// <summary>The same with a size of its own, in pixels, whatever the game's picture is.</summary>
    public ShaderMap AddShaderMap(string relativePath, int width, int height, bool precise = false) =>
        width is >= 1 and <= 4096 && height is >= 1 and <= 4096 ? new ShaderMap(Mod, Folder, relativePath, new Presentation.Hd.FxMap { Width = width, Height = height, Precise = precise })
        : throw new ArgumentException("1 to 4096 pixels each way");

    /// <summary>Loads a PNG of the mod's folder for its shaders, its four channels as they are.</summary>
    /// <param name="mipmaps">Smaller copies are made too, for a picture drawn smaller than it is.</param>
    public ShaderTexture LoadShaderTexture(string relativePath, bool mipmaps = false) =>
        new(new Presentation.Hd.FxTexture(File.ReadAllBytes(PathOf(relativePath)), mipmaps));

    /// <summary>Registers a new kind of sprite; put sprites of it with its <see cref="ModSpriteType.Spawn"/>.</summary>
    public T RegisterSprite<T>(T type) where T : ModSpriteType
    {
        ModSpriteRunner.Instance.Register(Mod, type);
        return type;
    }

    /// <summary>Creates a new overworld of the mod (see <see cref="ModWorld"/>).</summary>
    public ModWorld CreateWorld(string id) => ModWorldRegistry.Instance.Create(Mod, id);

    /// <summary>Creates a dungeon of the mod with its own keys, big key, map and compass (see <see cref="ModDungeon"/>).</summary>
    public ModDungeon CreateDungeon(string id) => DungeonRegistry.Instance.Create(Mod, id);

    /// <summary>Registers a new item for Link's item menu; give it with <see cref="ModItemRegistry.Give"/>.</summary>
    public T RegisterItem<T>(T item) where T : ModItemType
    {
        ModItemRegistry.Instance.Register(Mod, item);
        return item;
    }

    /// <summary>
    /// Gives the player a benchmark to run (Options, System, Benchmark): a .tfbench file of the mod's folder, made in the benchmark
    /// editor from a replay. Those of its <c>Benchmarks</c> folder are found by themselves; this adds one from elsewhere, or with a
    /// <paramref name="help"/> of its own shown beside the list.
    /// </summary>
    public Benchmark AddBenchmark(string relativePath, string help = null)
    {
        var b = new Benchmark(Path.GetFullPath(PathOf(relativePath)), Mod, help);
        GameBenchmarks.Instance.Added.Add(b);
        return b;
    }

    /// <summary>
    /// A setting of the mod's that a benchmark may weigh: it is turned off and on again while the benchmark plays, and the results tell
    /// what it costs and advise to turn it off where the device needs it. For what only changes the picture (grass, rain, shadows):
    /// one that changes how the game plays would make Link leave the recorded path. It is not a line of the options: the mod shows it in
    /// its menu as ever. A setting that is in the mod's <see cref="ModMenu"/> needs no code: it is chosen in the game (Options, System,
    /// Benchmark, For mod makers).
    /// <code>
    /// ctx.AddBenchmarkSetting("Standing grass", () =&gt; ctx.Settings.Get("Grass", true), v =&gt; ctx.Settings.Set("Grass", v));
    /// </code>
    /// </summary>
    /// <param name="name">Its name in the mod's menu.</param>
    /// <param name="get">Is it on?</param>
    /// <param name="set">Turns it on or off, at once; called again and again. What goes to <see cref="Settings"/> meanwhile is not written.</param>
    /// <param name="enabled">False while it has no effect (another setting it needs is off); null: always.</param>
    public void AddBenchmarkSetting(string name, Func<bool> get, Action<bool> set, Func<bool> enabled = null)
    {
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        AddBenchmarkSetting(name, new[] { "Off", "On" }, () => get() ? 1 : 0, v => set(v != 0), 0, enabled);
    }

    /// <summary>The same for a setting with several choices, weighed against <paramref name="lightest"/>, the one that costs the least.</summary>
    /// <param name="get">The choice now, its number in <paramref name="choices"/>.</param>
    public void AddBenchmarkSetting(string name, string[] choices, Func<int> get, Action<int> set, int lightest = 0, Func<bool> enabled = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        if (choices == null || choices.Length < 2)
            throw new ArgumentException("A setting to weigh needs two choices at least", nameof(choices));
        ArgumentOutOfRangeException.ThrowIfNegative(lightest);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(lightest, choices.Length);
        var line = Weighed(name, name, choices, get, set, enabled);
        if (GameBenchmarks.Instance.Given.Exists(w => w.Line.Key == line.Key))
            throw new ArgumentException($"the setting '{name}' is there already", nameof(name));
        GameBenchmarks.Instance.Given.Add((Mod, line, lightest));
    }

    // One a benchmark can read and change (path: what tells it from the mod's others).
    internal Presentation.Settings.Setting Weighed(string path, string name, string[] choices, Func<int> get, Action<int> set, Func<bool> enabled) => new()
    {
        Key = $"mod:{Mod.Id}.{path}", Label = name, Group = Mod.Name, Choices = choices,
        Get = () => Math.Clamp(Safe(name, get, 0), 0, choices.Length - 1),
        Set = v => Safe(name, () => { set(v); return 0; }, 0),
        Applies = enabled == null ? null : () => Safe(name, enabled, false),
    };

    // (a mod's own code: what it throws is told in the mods' log, and stops nothing)
    private T Safe<T>(string label, Func<T> f, T otherwise)
    {
        try { return f(); }
        catch (Exception ex)
        {
            ModLog.Error(Mod, $"option '{label}'", ex);
            return otherwise;
        }
    }

    /// <summary>
    /// Adds an entry to the mod's page (the options' MODS tab, title screen and in game). Choosing it pauses the
    /// game and shows the screen <paramref name="open"/> returns, until that screen closes itself.
    /// </summary>
    public void AddMenu(string label, Func<ModScreen> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        Menus.Add(new ModMenuEntry(Mod, label, open, null, null));
    }

    /// <summary>A line on the mod's page (Options > Mods > the mod) opening an HD screen the mod draws itself.</summary>
    public void AddMenu(string label, Func<ModHdScreen> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        Menus.Add(new ModMenuEntry(Mod, label, null, open, null));
    }

    /// <summary>
    /// A line on the mod's page (Options > Mods > the mod) opening a menu the mod describes (switches, choices,
    /// sliders, buttons, submenus...) and the engine draws and runs (see <see cref="ModMenu"/>). Built each time it opens.
    /// </summary>
    public void AddMenu(string label, Func<ModMenu> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        Menus.Add(new ModMenuEntry(Mod, label, null, null, build));
    }

    /// <summary>
    /// A control of the mod's own: a key and a controller input (null: none) that do something of the mod's. The options' Change
    /// buttons shows it under the mod's name, <paramref name="help"/> telling what it does, and the player changes it there; what
    /// they chose is kept with the mod's settings. A key the game or another mod already has is left to it
    /// (<see cref="ModControl.Keyboard"/> is empty then), until the player gives one.
    /// </summary>
    /// <param name="id">Its name in the settings: letters, digits and '_', never changed once the mod is out.</param>
    /// <param name="name">What the player reads ("Open the journal").</param>
    public ModControl AddControl(string id, string name, string help, ControlInput key, ControlInput controller) =>
        AddControl(id, name, help, key == null ? null : new[] { key }, controller == null ? null : new[] { controller });

    /// <summary>The same with several inputs held together on a side (up to four; null or empty: none).</summary>
    public ModControl AddControl(string id, string name, string help, ControlInput[] keyboard, ControlInput[] controller)
    {
        if (!Mod.IsValidId(id))
            throw new ArgumentException($"invalid id '{id}' (letters, digits and '_', starting with a letter)", nameof(id));
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (System.Linq.Enumerable.Any(ModControls.All, c => c.Mod == Mod && c.Id == id))
            throw new ArgumentException($"the control '{id}' is there already", nameof(id));
        if (Array.Exists(keyboard ?? Array.Empty<ControlInput>(), i => i is { IsKeyboard: false }) || Array.Exists(controller ?? Array.Empty<ControlInput>(), i => i is { IsKeyboard: true }))
            throw new ArgumentException("the keyboard's inputs first, then the controller's");
        var control = new ModControl(Mod, Settings, id, name, help, keyboard, controller);
        ModControls.Add(control);
        return control;
    }

    /// <summary>
    /// A move of the mod's own for Link: a jump, a roll, a climb (<see cref="LinkMove"/>). The mod says when it starts, how he moves
    /// and in which pose; the game keeps him out of walls, and pits, water and enemies take him as ever.
    /// <code>
    /// using Microsoft.Xna.Framework.Input;
    ///
    /// var jump = ctx.AddMove("jump");
    /// jump.Control = ctx.AddControl("jump", "Jump", "Link jumps.", ControlInput.OfKey(Keys.Space), ControlInput.OfController("R3"));
    /// jump.Started = m => m.Rise = 2.5;
    /// jump.Moving = m => m.Steer(1.5);
    /// </code>
    /// </summary>
    /// <param name="id">Its name in save states: letters, digits and '_', never changed once the mod is out.</param>
    public LinkMove AddMove(string id)
    {
        if (!Mod.IsValidId(id))
            throw new ArgumentException($"invalid id '{id}' (letters, digits and '_', starting with a letter)", nameof(id));
        return LinkMoves.Add(new LinkMove(Mod, id));
    }

    /// <summary>
    /// A line of the mod's in one of the options' pages, under the mod's name, that opens its screen: for what the player looks for
    /// there (its keys in Controls, its picture in Video). The mod's other settings are on its own page (<see cref="AddMenu(string, Func{ModMenu})"/>).
    /// </summary>
    /// <param name="help">What it is for, shown beside the list when the line is chosen.</param>
    public void AddOption(OptionsPage page, string label, string help, Func<ModHdScreen> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        AddOption(page, label, help, new ModMenuEntry(Mod, label, null, open, null));
    }

    /// <summary>The same, opening a menu the mod describes.</summary>
    public void AddOption(OptionsPage page, string label, string help, Func<ModMenu> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        AddOption(page, label, help, new ModMenuEntry(Mod, label, null, null, build));
    }

    private void AddOption(OptionsPage page, string label, string help, ModMenuEntry entry) => AddOption(new Presentation.Settings.Setting
    {
        Choices = new[] { "Open" }, Get = () => 0, Set = _ => { }, Run = () => ModScreens.Instance.Open(entry),
    }, page, label, help);

    /// <summary>A line of the mod's in one of the options' pages, changed there: one of several choices.</summary>
    /// <param name="get">The choice now, its number in <paramref name="choices"/>.</param>
    /// <param name="set">Keeps the choice (in the mod's settings).</param>
    public void AddOption(OptionsPage page, string label, string help, string[] choices, Func<int> get, Action<int> set)
    {
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        if (choices == null || choices.Length == 0)
            throw new ArgumentException("A choice needs at least one value", nameof(choices));
        AddOption(new Presentation.Settings.Setting
        {
            Choices = choices,
            Get = () => Math.Clamp(Safe(label, get, 0), 0, choices.Length - 1),
            Set = v => Safe(label, () => { set(v); return 0; }, 0),
        }, page, label, help);
    }

    /// <summary>A line of the mod's in one of the options' pages, changed there: off or on.</summary>
    public void AddOption(OptionsPage page, string label, string help, Func<bool> get, Action<bool> set)
    {
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        AddOption(page, label, help, new[] { "Off", "On" }, () => get() ? 1 : 0, v => set(v != 0));
    }

    private void AddOption(Presentation.Settings.Setting line, OptionsPage page, string label, string help)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        line.Tab = page switch
        {
            OptionsPage.GameFile => Presentation.Settings.GameSettings.GameFileTab, OptionsPage.Touch => "TOUCH", OptionsPage.Video => "VIDEO",
            OptionsPage.HdEffects => "HD EFFECTS", OptionsPage.Audio => "AUDIO", OptionsPage.Controls => "CONTROLS", OptionsPage.System => "SYSTEM",
            _ => throw new ArgumentOutOfRangeException(nameof(page)),
        };
        (line.Label, line.Help, line.Group, line.Key) = (label, help ?? "", Mod.Name, $"{Mod.Id}.{label}");
        Presentation.Settings.GameSettings.AddModOption(line);
    }

    internal readonly List<ModMenuEntry> StartupScreens = new();

    /// <summary>
    /// A screen in the game's startup: once every mod is loaded, before the title screen, the game waits until it
    /// closes (the mods' startup screens come one after the other, in load order). For what must be chosen before
    /// playing (a mode, a seed, a difficulty) and then holds for the whole run.
    /// </summary>
    public void AddStartupScreen(Func<ModHdScreen> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        StartupScreens.Add(new ModMenuEntry(Mod, "startup", null, open, null));
    }

    /// <summary>Same as <see cref="AddStartupScreen(Func{ModHdScreen})"/> with a menu the mod describes (Back closes it).</summary>
    public void AddStartupScreen(Func<ModMenu> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        StartupScreens.Add(new ModMenuEntry(Mod, "startup", null, null, build));
    }
}

/// <summary>The options' pages (<see cref="ModContext.AddOption(OptionsPage, string, string, Func{ModMenu})"/>).</summary>
public enum OptionsPage
{
    /// <summary>What belongs to the game file played.</summary>
    GameFile,
    /// <summary>The buttons on the screen of a phone or a tablet: the page is not there on a computer.</summary>
    Touch,
    /// <summary>The window, the picture, what is shown on it.</summary>
    Video,
    /// <summary>The HD effects.</summary>
    HdEffects,
    /// <summary>The sound.</summary>
    Audio,
    /// <summary>The keys, the controllers, the game's speed.</summary>
    Controls,
    /// <summary>The rest.</summary>
    System,
}

/// <summary>An entry of a mod's page: a retro screen (Open), an HD one the mod draws (OpenHd), or a described menu (Build).</summary>
internal sealed record ModMenuEntry(Mod Mod, string Label, Func<ModScreen> Open, Func<ModHdScreen> OpenHd, Func<ModMenu> Build);

/// <summary>Named values (anything System.Text.Json can write: numbers, strings, lists, simple classes - their
/// public properties and their public fields).</summary>
public abstract class ModValues
{
    private protected readonly Dictionary<string, JsonElement> Values = new();
    internal static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    /// <summary>The value under <paramref name="key"/>, or <paramref name="fallback"/>.</summary>
    public T Get<T>(string key, T fallback = default)
    {
        if (!Values.TryGetValue(key, out var e))
            return fallback;
        try { return e.Deserialize<T>(Json); }
        catch (JsonException) { return fallback; }
    }

    /// <summary>Keeps a value under a key.</summary>
    public void Set<T>(string key, T value)
    {
        Values[key] = JsonSerializer.SerializeToElement(value, Json);
        Changed();
    }

    /// <summary>A value is kept under that key.</summary>
    public bool Has(string key) => Values.ContainsKey(key);

    /// <summary>Nothing stored.</summary>
    internal bool IsEmpty => Values.Count == 0;

    /// <summary>Forgets the value under that key.</summary>
    public void Remove(string key)
    {
        if (Values.Remove(key))
            Changed();
    }

    private protected abstract void Changed();

    private protected void Read(string path)
    {
        Values.Clear();
        try
        {
            if (File.Exists(path))
                foreach (var kv in JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(path)))
                    Values[kv.Key] = kv.Value;
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
    }

    private protected void Write(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonSerializer.Serialize(Values, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (IOException) { }
    }
}

/// <summary>A mod's settings, in its folder (settings.json); written at once when changed.</summary>
public sealed class ModSettings : ModValues
{
    private readonly string _path;
    internal ModSettings(string path) { _path = path; Read(path); }

    private static HashSet<ModSettings> s_held;   // changed since (Hold)

    private protected override void Changed()
    {
        if (s_held != null)
            s_held.Add(this);
        else
            Write(_path);
    }

    /// <summary>
    /// While others than the player's are tried (a benchmark), nothing is written: a program stopped meanwhile starts with the player's
    /// own. Then what was changed is, as it is by then.
    /// </summary>
    internal static void Hold(bool on)
    {
        if (on)
        {
            s_held ??= new();
            return;
        }
        var changed = s_held;
        s_held = null;
        foreach (var s in changed ?? new())
            s.Write(s._path);
    }
}

/// <summary>A mod's data for the game file played (saves/mods/ModId/fileN.json), written when the game saves it.</summary>
public sealed class ModFileData : ModValues
{
    private readonly string _modId;
    internal ModFileData(string modId) { _modId = modId; }

    internal string Id => _modId;

    /// <summary>Game file played (1-3), 0 before one is picked.</summary>
    public int File { get; private set; }

    private string PathOf(int file) =>
        Path.Combine(Triforge.ZeldaGame.GameFolders.Saves, "mods", _modId, $"file{file}.json");

    private protected override void Changed() { }   // written with the game file

    /// <summary>The game file played was just named (a new game), not loaded from its save.</summary>
    public bool IsNewFile { get; private set; }

    /// <summary>
    /// The version of this mod the game file played was last saved with ("1.2.0"), null when unknown (a new file, a
    /// file saved before this was recorded, or by a game without the mod): to convert the data an older version kept.
    /// </summary>
    public string SavedVersion => ModLoader.CoreFileData.Get<System.Collections.Generic.List<SaveMods.Used>>("Mods")
        ?.Find(u => string.Equals(u.Id, _modId, StringComparison.OrdinalIgnoreCase))?.Version;

    internal void Open(int file, bool newFile)
    {
        File = file;
        IsNewFile = newFile;
        if (newFile)
            Values.Clear();
        else
            Read(PathOf(file));
    }

    internal void Save(int file)
    {
        if (file >= 1 && file <= 3 && !Triforge.ZeldaGame.ZeldaRtl.ForeignGame)   // (a replay, another player's game: not the player's)
            Write(PathOf(file));
    }

    /// <summary>
    /// Writes the mod's data of the game file played now, without waiting for the game to save it: for a choice
    /// that is not progress (a look, a preference of that file). All the mod's values of the file are written.
    /// </summary>
    public void Save() => Save(File);

    /// <summary>
    /// The value under <paramref name="key"/> of game file 1-3 as last written (by the game saving it, or
    /// <see cref="Save()"/>), or <paramref name="fallback"/>: to show something of each file on the file select.
    /// </summary>
    public T GetOf<T>(int file, string key, T fallback = default)
    {
        if (file < 1 || file > 3)
            return fallback;
        try
        {
            string path = PathOf(file);
            if (!System.IO.File.Exists(path))
                return fallback;
            var values = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(System.IO.File.ReadAllText(path));
            return values != null && values.TryGetValue(key, out var e) ? e.Deserialize<T>(ModValues.Json) : fallback;
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException) { return fallback; }
    }

    // The file select copied a game file: its data goes with it (or the target's goes, the source having none).
    internal void CopyFile(int from, int to)
    {
        try
        {
            if (System.IO.File.Exists(PathOf(from)))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PathOf(to)));
                System.IO.File.Copy(PathOf(from), PathOf(to), true);
            }
            else
                System.IO.File.Delete(PathOf(to));
        }
        catch (IOException) { }
    }

    // The file select erased a game file: its data goes too.
    internal void EraseFile(int file)
    {
        try { System.IO.File.Delete(PathOf(file)); }
        catch (IOException) { }
    }

    // A save state keeps the data as it was at that moment (saved to its file or not).
    internal Dictionary<string, JsonElement> Export() => new(Values);

    internal void Import(int file, Dictionary<string, JsonElement> values)
    {
        File = file;
        IsNewFile = false;
        Values.Clear();
        foreach (var kv in values)
            Values[kv.Key] = kv.Value;
    }
}
