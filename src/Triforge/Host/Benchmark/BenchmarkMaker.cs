using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Triforge.Api;
using Triforge.Diagnostics;
using Triforge.Engine.Play;
using Triforge.Engine.Settings;
using Triforge.Presentation.Ui;
using Triforge.ZeldaGame;

namespace Triforge.Host;

/// <summary>
/// The benchmark editor: a replay played by <see cref="ReplayPlayer"/>, and the sections of it a benchmark is made of, marked on
/// its bar (<see cref="ReplayControls"/> shows them and gives the player's presses). Making it plays every frame of the sections here,
/// in this version of the game, and keeps the states, the buttons and Link's way: a benchmark opened and saved again follows
/// this version from then on.
/// </summary>
internal static class BenchmarkMaker
{
    private const int kState = 30 * 60;            // frames between two states of a section
    private const int kShortest = 60;              // frames
    private const int kNew = 15 * 60, kWhole = 5 * 60 * 60;   // a new section's; a replay no longer than that is one section at first

    /// <summary>A section marked: its frames of the replay, the last one not in it.</summary>
    internal sealed class Mark
    {
        public string Name;
        public int From, To;
    }

    private static readonly Color[] s_colors = { new(0x4C, 0x93, 0xD6), new(0x5E, 0xA8, 0x6A) };   // (one, the next one: where two meet is seen)

    private static bool s_on, s_saved;
    private static string s_file;
    private static ModContext s_mod;               // the mod it is part of, null: the player's own
    private static readonly string[] s_about = { "", "" };   // its name, what is said of it

    // making it
    private static int s_making = -1;              // the section
    private static bool s_through;                 // its frames are being played (else the way to it is)
    private static Action<BenchmarkRecording> s_made;
    private static BenchmarkRecording s_recording;
    private static BenchmarkSection s_section;
    private static ReplayPart s_part;
    private static bool s_jumped;
    private static readonly Dictionary<ReplaySetup, ReplaySetup> s_setups = new(ReferenceEqualityComparer.Instance);

    /// <summary>The replay played is being made a benchmark.</summary>
    public static bool On => s_on && ReplayPlayer.Active;
    public static bool Making => On && s_making >= 0;
    public static List<Mark> Sections { get; } = new();
    public static int Chosen { get; private set; }

    /// <summary>
    /// --benchmark-editor FILE: a replay or a benchmark opened in it. Tests, or a benchmark made again for a new version with nobody
    /// there: --TF_BENCHMAKE=NAME=FROM-TO;... (seconds of the replay; empty: the benchmark's own sections) saves it, then quits.
    /// </summary>
    public static void FromCommandLine(Action quit)
    {
        string[] args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "--benchmark-editor");
        if (i < 0 || i + 1 >= args.Length)
            return;
        string file = Path.GetFullPath(args[i + 1]);
        try
        {
            var replay = ReplayFile.Read(File.ReadAllBytes(file));
            replay.Parts.RemoveAll(p => p.Frames.Count == 0);
            var made = replay.Benchmark == null ? null : BenchmarkRecording.Read(File.ReadAllBytes(file));
            Begin(Path.GetFileName(file), replay, made, made == null ? null : file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            BugReport.Refuse(ex.Message);
            return;
        }
        if (LaunchArgs.Get("TF_BENCHMAKE") is not { } what || !On)
            return;
        if (what.Contains('='))
        {
            Sections.Clear();
            foreach (var s in what.Split(';').Select(s => s.Split('=', '-')))
                Sections.Add(new() { Name = s[0], From = Frames(s[1]), To = Frames(s[2]) });
        }
        if (s_about[0] == "")
            s_about[0] = Path.GetFileNameWithoutExtension(file);
        if (LaunchArgs.Has("TF_BENCHSHOW"))   // (the sections marked, nothing made: a test's picture)
            return;
        Make(made =>
        {
            Keep(made);
            quit();
        });
        if (Sections.Count == 0)   // (nobody is there to mark another)
        {
            GameLog.Log($"[BENCH] not made: no section is a second long within the replay's {ReplayPlayer.Clock(ReplayPlayer.Total)}");
            quit();
        }
    }

    private static int Frames(string seconds) => (int)(double.Parse(seconds, System.Globalization.CultureInfo.InvariantCulture) * 60);

    // ---------------------------------------------------------------- opened

    /// <summary>Asks for a replay, or a benchmark to change.</summary>
    public static void Choose()
    {
        string title = Language.Say("Choose a replay or a benchmark");
        var kinds = new[] { ".tfreplay", BenchmarkRecording.Extension };
        if (Presentation.Input.SystemFiles.Choose != null)   // (a phone: the system's own screen)
            PlayerFiles.Instance.Choose(title, kinds, (name, bytes) => Open(name, bytes, null));
        else
            UiScreens.Open(new Modding.FilesScreen(title, kinds, (name, bytes) => Open(name, bytes, null), (Language.Say("This profile"), Path.GetFullPath(GameFolders.Profile))));
    }

    /// <summary>What was played since the game was opened, as the bug log has it: no file to look for (the next session is written over it).</summary>
    public static void ThisSession()
    {
        var game = BugLog.Session().Game;
        if (game == null || game.Parts.All(p => p.Frames.Count == 0))
            BenchmarkMenu.Tell(Language.Say("Nothing was played yet"), Engine.Settings.SettingsStore.General.System.BugLog
                ? Language.Say("Open your game, play the places you want to measure, then come back here. All that you play is recorded.") : Language.Say("The game records what you play only while the option Bug log is on (SYSTEM). Turn it on, play the places you want to measure, then come back here."));
        else
            Open(Language.Say("What you just played"), () => game, null);
    }

    public static void Open(Benchmark b)
    {
        try { Open(Path.GetFileName(b.FilePath), File.ReadAllBytes(b.FilePath), b.FilePath, b.Mod); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { BugReport.Refuse(ex.Message); }
    }

    /// <param name="file">where it is saved again, null: a file of its own</param>
    /// <param name="mod">the mod it is part of, null: none</param>
    internal static void Open(string name, byte[] bytes, string file, Mod mod = null) => Open(name, () => ReplayFile.Read(bytes), file, mod, bytes);

    private static void Open(string name, Func<ReplayRecording> read, string file, Mod mod = null, byte[] bytes = null)
    {
        ReplayRecording replay;
        BenchmarkRecording made = null;
        try
        {
            replay = read();
            if (replay.Benchmark != null && bytes != null)
                made = BenchmarkRecording.Read(bytes);
            replay.Parts.RemoveAll(p => p.Frames.Count == 0);
            if (replay.Parts.Count == 0)
                throw new InvalidDataException("it holds no game to play");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            BugReport.Refuse($"{name}: {ex.Message}.");
            return;
        }
        var differences = BugReport.Differences(replay.Parts[^1].Setup);
        string about = Language.Say("Mark the sections to play on the bar, cut out what is not needed, then save. Link's way is kept as this game plays it.");
        if (differences.Count != 0)
            about += "\n" + Language.Say("Not the same here as when it was recorded, so Link may go another way; look at each section before you save:") + " " + string.Join(" ", differences);
        if (Ram.main_module_index is >= 5 and not 0x14 && !ZeldaRtl.ForeignGame)
            about += "\n" + Language.Say("Your own game ends here: go back and save it first if you want to keep it.");
        UiScreens.Open(new ConfirmScreen(new Question(name, about, Array.Empty<(string, string)>(), Language.Say("Open"), EngineTexts.PauseBack) { YesFirst = true }, () =>
        {
            Begin(name, replay, made, file);
            s_mod = mod?.Context;
        }));
    }

    internal static void Begin(string name, ReplayRecording replay, BenchmarkRecording made, string file)
    {
        var story = made == null ? BugReport.Told(replay.Lines) : BugReport.NoStory;
        int total = replay.Parts.Sum(p => p.Frames.Count), at = made != null || total <= kWhole ? 1 : story.Marks.Count != 0 ? replay.IndexOf(story.Marks[^1]) : total - 2 * kNew;
        ReplayPlayer.Open(name, replay, story, at, paused: true);   // (forgets the one made before)
        if (!ReplayPlayer.Active)
            return;
        (s_on, s_saved, s_file, s_mod, Chosen) = (true, true, file, null, 0);
        (s_about[0], s_about[1]) = (made?.Name ?? "", made?.Text ?? "");
        if (made != null)
        {
            int first = 0;
            foreach (var s in made.Sections)
            {
                Sections.Add(new() { Name = s.Name, From = first + s.Lead, To = first + s.Frames });
                first += s.Frames;
            }
            return;
        }
        Sections.Add(total <= kWhole ? new() { Name = "Section 1", From = 0, To = total } : new() { Name = "Section 1", From = at, To = Math.Min(total, at + kNew) });
        s_saved = false;
    }

    /// <summary>Another replay is opened, or none is.</summary>
    public static void Forget()
    {
        (s_on, s_making) = (false, -1);
        Sections.Clear();
        s_setups.Clear();
    }

    /// <summary>Back to the title screen, asked first when it is not saved.</summary>
    public static void Leave()
    {
        void Go()
        {
            UiScreens.CloseAll();
            Forget();
            GameHost.Services.ResetToTitle();
            ReplayPlayer.End();   // (paused, it would wait there)
        }
        if (s_saved)
            Go();
        else
            UiScreens.Open(new ConfirmScreen(new Question(Language.Say("Close the benchmark editor?"), Language.Say("What was changed is not saved."), Array.Empty<(string, string)>(), Language.Say("Close"), EngineTexts.PauseBack), Go));
    }

    // ---------------------------------------------------------------- the sections

    private static void Say(string what) => ReplayControls.Say(what, 4);

    // The room a section has: from the end of the one before to the start of the next (what was played here instead may be shorter).
    private static (int From, int To) Room(int i) => (i == 0 ? 0 : Sections[i - 1].To, i + 1 < Sections.Count ? Sections[i + 1].From : ReplayPlayer.Total);

    private static int Here => ReplayPlayer.Target;

    public static void Choose(int section)
    {
        if (Sections.Count != 0)
            Chosen = (section + Sections.Count) % Sections.Count;
    }

    /// <summary>To its first frame.</summary>
    public static void GoTo(int section)
    {
        Choose(section);
        ReplayPlayer.Paused = true;
        ReplayPlayer.Seek(Sections[Chosen].From);
    }

    public static void StartHere() => Set(first: true);
    public static void EndHere() => Set(first: false);

    private static void Set(bool first)
    {
        if (Sections.Count == 0)
        {
            Add();
            return;
        }
        var s = Sections[Chosen];
        var (from, to) = Room(Chosen);
        int at = Here;
        if (at < from || at > to)
        {
            Say(Language.Say("Another section is there: choose that one, or go nearer."));
            return;
        }
        if (first)
            (s.From, s.To) = at <= s.To - kShortest ? (at, s.To) : (at, Math.Min(to, at + kNew));
        else
            (s.From, s.To) = at >= s.From + kShortest ? (s.From, at) : (Math.Max(from, at - kNew), at);
        s_saved = false;
        if (s.To - s.From < kShortest)
            Say(Language.Say("This section is shorter than a second: move one of its ends."));
    }

    public static void Split()
    {
        int at = Here, i = Sections.FindIndex(s => at >= s.From + kShortest && at <= s.To - kShortest);
        if (i < 0)
        {
            Say(Language.Say("Go inside a section to split it, a second from its ends at least."));
            return;
        }
        Sections.Insert(i + 1, new() { Name = Free(), From = at, To = Sections[i].To });
        Sections[i].To = at;
        Chosen = i + 1;
        s_saved = false;
    }

    public static void Add()
    {
        int at = Here, i = Sections.FindIndex(s => s.To > at);
        if (i < 0) i = Sections.Count;
        int to = Math.Min(at + kNew, i < Sections.Count ? Sections[i].From : ReplayPlayer.Total);
        if (to - at < kShortest)
        {
            Say(Language.Say("There is no room for a section here: go to a part of the bar that has none."));
            return;
        }
        Sections.Insert(i, new() { Name = Free(), From = at, To = to });
        Chosen = i;
        s_saved = false;
    }

    private static string Free() => Enumerable.Range(1, 999).Select(n => $"Section {n}").First(n => !Sections.Exists(s => s.Name == n));

    public static void Remove()
    {
        if (Sections.Count == 0)
            return;
        Sections.RemoveAt(Chosen);
        Chosen = Math.Clamp(Chosen, 0, Math.Max(0, Sections.Count - 1));
        s_saved = false;
    }

    public static void Rename()
    {
        var s = Sections[Chosen];
        UiScreens.Open(new DescribeScreen(new(Language.Say("Name this section"), Language.Say("What the results call it"), null, (0, Language.Say("It needs a name")), "OK", new[] { s.Name.StartsWith("Section ", StringComparison.Ordinal) ? "" : s.Name, "" }), (name, _) => (s.Name, s_saved) = (name, false)));
    }

    /// <summary>The end of a section under the mouse, -1: none. Twice the section, one more for its last frame.</summary>
    public static int EdgeAt(int x, Rectangle bar)
    {
        int best = -1, near = 9;
        for (int i = 0; i < Sections.Count; i++)
            for (int e = 0; e < 2; e++)
            {
                int d = Math.Abs(x - X(e == 0 ? Sections[i].From : Sections[i].To, bar));
                // (where two meet: the one of the section chosen)
                if (d < near || d == near && i == Chosen)
                    (best, near) = (2 * i + e, d);
            }
        if (best >= 0)
            Chosen = best / 2;
        return best;
    }

    /// <summary>Dragged there; where it goes.</summary>
    public static int Move(int edge, int to)
    {
        var s = Sections[edge / 2];
        var (from, end) = Room(edge / 2);
        s_saved = false;
        return edge % 2 == 0 ? s.From = Math.Clamp(to, from, Math.Max(from, s.To - kShortest)) : s.To = Math.Clamp(to, Math.Min(end, s.From + kShortest), end);
    }

    // ---------------------------------------------------------------- drawn

    private static int X(int frame, Rectangle bar) => bar.X + (int)((long)Math.Min(frame, ReplayPlayer.Total) * bar.Width / Math.Max(1, ReplayPlayer.Total));

    public static void DrawBar(UiPainter p, Rectangle bar)
    {
        p.Fill(bar, UiTheme.Row);
        int edge = Math.Max(2, (int)(3 * p.S)), over = (int)(3 * p.S);
        for (int i = 0; i < Sections.Count; i++)
        {
            int from = X(Sections[i].From, bar), to = Math.Max(from + 2 * edge, X(Sections[i].To, bar));
            p.Fill(new Rectangle(from, bar.Y, to - from, bar.Height), s_colors[i % 2] * (i == Chosen ? 1f : 0.55f));
            if (i != Chosen)
                continue;
            p.Fill(new Rectangle(from, bar.Y - over, edge, bar.Height + 2 * over), UiTheme.Text);
            p.Fill(new Rectangle(to - edge, bar.Y - over, edge, bar.Height + 2 * over), UiTheme.Text);
        }
    }

    // One chip a section: its color, its name, how long. As many as fit, the chosen one among them.
    public static void DrawSections(UiPainter p, Rectangle row, bool focused, List<(Rectangle, int)> hit)
    {
        float S = p.S, gap = 6 * S, small = p.LineHeight(UiTextSize.Small), y = row.Y + (row.Height - small) / 2;
        string time = ReplayPlayer.Clock(Sections.Sum(s => s.To - s.From)), all = Sections.Count == 1 ? EngineTexts.BenchAboutOne.Format(time) : EngineTexts.BenchAbout.Format(Sections.Count, time);
        float aw = p.Measure(all, UiTextSize.Small).X;
        p.TextRight(all, row.Right, y, UiTheme.Dim, UiTextSize.Small);
        if (Sections.Count == 0)
        {
            p.Text(Language.Say("No section: go where one begins, then New section"), row.X, y, UiTheme.Dim, UiTextSize.Small);
            return;
        }
        string Text(int i) => $"{Sections[i].Name}  {ReplayPlayer.Clock(Sections[i].To - Sections[i].From)}";
        float Wide(int i) => Math.Min(p.Measure(Text(i), UiTextSize.Small).X, 220 * S) + 34 * S;
        float room = row.Width - aw - 24 * S;
        int first = 0;
        while (first < Chosen && Enumerable.Range(first, Chosen - first + 1).Sum(i => Wide(i) + gap) > room)
            first++;
        float x = row.X;
        for (int i = first; i < Sections.Count && x + Wide(i) <= row.X + room; i++)
        {
            var r = new Rectangle((int)x, row.Y, (int)Wide(i), row.Height);
            p.Fill(r, i == Chosen ? UiTheme.RowSel : UiTheme.Row);
            if (focused && i == Chosen)
                p.Ringed(r);
            p.Fill(new Rectangle((int)(x + 10 * S), (int)(row.Center.Y - 5 * S), (int)(10 * S), (int)(10 * S)), s_colors[i % 2]);
            p.Text(p.Ellipsis(Text(i), 220 * S, UiTextSize.Small), x + 26 * S, y, i == Chosen ? UiTheme.Text : UiTheme.Dim, UiTextSize.Small);
            hit.Add((r, i));
            x += r.Width + gap;
        }
    }

    public static void DrawMaking(UiPainter p)
    {
        int all = Sections.Sum(s => s.To - s.From), done = Sections.Take(s_making).Sum(s => s.To - s.From) + (s_through ? Math.Max(0, ReplayPlayer.Done - Sections[s_making].From) : 0);
        ReplayPlayer.Say(p, $"{Language.Say("Making the benchmark:")} {Sections[s_making].Name}, {100L * done / Math.Max(1, all)}%");
    }

    // ---------------------------------------------------------------- made

    public static void TryIt() => Make(made =>
    {
        byte[] bytes = made.ToBytes();
        string name = s_about[0] == "" ? "Trial" : s_about[0];
        BenchmarkMenu.PlayOrTell(new Benchmark(name, null, null, () => bytes), new());
    });

    public static void Save()
    {
        if (s_about[0] == "")
            s_about[0] = BenchmarkForMods.NameFor(s_mod) ?? "";
        UiScreens.Open(new DescribeScreen(
            new(Language.Say("Save the benchmark"), Language.Say("Its name"), Language.Say("What it is for, if you want to say it"), (0, Language.Say("It needs a name")), Language.Say("Save"), s_about), (_, _) => Make(Keep)));
    }

    private static void Keep(BenchmarkRecording made)
    {
        string folder = GameBenchmarks.Folder, name = BenchmarkResults.SafeName(made.Name);
        try
        {
            Directory.CreateDirectory(folder);
            string file = s_file;
            for (int n = 1; file == null; n++)
                if (Path.Combine(folder, name + (n == 1 ? "" : $" {n}") + BenchmarkRecording.Extension) is var free && !File.Exists(free))
                    file = free;
            byte[] bytes = made.ToBytes();
            if (s_mod != null)
            {
                WeighedSettings.Put(s_mod, Path.GetRelativePath(s_mod.Folder, file), bytes);
                GameBenchmarks.Instance.Added.ForEach(b => b.Forget());
            }
            else
                File.WriteAllBytes(file, bytes);
            (s_file, s_saved) = (file, true);
            GameLog.Log($"[BENCH] made: {Path.GetFileName(file)}, {made.Sections.Count} sections, {bytes.Length / 1024} KB");
            ReplayControls.Say(s_mod != null || BenchmarkForMods.IsTriforges(file) ? $"{string.Format(Language.Say("Saved in {0}:"), s_mod?.Mod.Name ?? "Triforge")} {Path.GetFileName(file)}" : $"{Language.Say("Saved in this profile's benchmarks folder:")} {Path.GetFileName(file)}", 12);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { BenchmarkMenu.Tell(Language.Say("The benchmark was not saved"), ex.Message); }
    }

    private static void Make(Action<BenchmarkRecording> made)
    {
        // (what was played here instead may have made the replay shorter)
        Sections.RemoveAll(s => Math.Min(s.To, ReplayPlayer.Total) - Math.Max(1, s.From) < kShortest);
        foreach (var s in Sections)
            (s.From, s.To) = (Math.Max(1, s.From), Math.Min(s.To, ReplayPlayer.Total));
        Choose(Math.Min(Chosen, Sections.Count - 1));
        if (Sections.Count == 0)
        {
            Say(Language.Say("No section is long enough: a second at least."));
            return;
        }
        s_made = made;
        s_recording = new() { Name = s_about[0].Trim(), Text = s_about[1].Trim(), Nameless = true, Made = new(CrashReport.Version) };
        (s_making, s_through) = (0, false);
        ReplayPlayer.Paused = true;
        ReplayPlayer.Seek(Start(0));
    }

    private static int Start(int section) => Math.Max(1, Sections[section].From - BenchmarkRecording.MostLead);

    public static void StopMaking()
    {
        (s_making, s_through) = (-1, false);
        Say(Language.Say("Not made."));
    }

    /// <summary>Once a picture, while it is made: on to what comes next once the frames asked are played.</summary>
    public static void Step()
    {
        if (!Making || ReplayPlayer.Skipping(out _) || ReplayPlayer.Target != ReplayPlayer.Done)
            return;
        var mark = Sections[s_making];
        if (!s_through)
        {
            if (ReplayPlayer.Done != Start(s_making))
            {
                ReplayPlayer.Seek(Start(s_making));
                return;
            }
            s_section = new() { Name = mark.Name, Lead = mark.From - Start(s_making) };
            (s_part, s_jumped, s_through) = (null, false, true);
            ReplayPlayer.Through(mark.To);
            return;
        }
        s_through = false;
        s_recording.Sections.Add(s_section);
        if (++s_making < Sections.Count)
        {
            ReplayPlayer.Seek(Start(s_making));
            return;
        }
        s_making = -1;
        s_made(s_recording);
    }

    /// <summary>The game was put at another moment.</summary>
    public static void Jumped() => s_jumped = true;

    /// <summary>A frame is about to be played, given those buttons.</summary>
    public static void Before(int inputs)
    {
        if (!s_through || !Making)
            return;
        if (s_part == null || s_jumped || s_part.Frames.Count >= kState)
        {
            var theirs = ReplayPlayer.Setup;
            if (!s_setups.TryGetValue(theirs, out var setup))
                s_setups[theirs] = setup = new(SessionFingerprint.Current(), SettingsStore.Current, Modding.ModLoader.Loaded.Select(m => $"{m.Name} {m.Version}").ToArray(), GameCode.Revision.Label);
            s_section.Parts.Add(s_part = new ReplayPart(NameLanguages.WithoutNames(ZeldaRtl.CaptureState).ToBytes()) { From = s_section.Frames, GoesOn = s_part != null && !s_jumped, Setup = setup });
            s_jumped = false;
        }
        s_part.Frames.Add(new FrameInput((ushort)inputs, ZeldaRtl.MusicPlayingGiven == 1, Replay.Controls));
    }

    /// <summary>It was played.</summary>
    public static void After()
    {
        if (!s_through || !Making || s_part == null)
            return;
        if (s_part.Frames.Count % ReplayFile.HashEvery == 0)
            s_part.Hashes.Add(NameLanguages.WithoutNames(SessionReplay.Hash));
        if (s_section.Frames % ReplayFile.HashEvery == 0)
            s_section.Track.Add(TrackPoint.Now);
    }
}
