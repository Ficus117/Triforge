using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Triforge.Diagnostics;
using Triforge.Engine.Achievements;
using Triforge.Engine.Settings;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Host;

/// <summary>
/// The speed test: three places of the game played by themselves with three sets of options, each for the same seconds and
/// with the same buttons on every device, and how fast it went. The game played is not the player's
/// (<see cref="ZeldaRtl.ForeignGame"/>: nothing of it is saved); his own is kept in memory and put back, his options too.
/// The picture's shape stays the player's (another one makes the window again): the report says it.
/// <see cref="SpeedTestScreen"/> is over it and drives it (<see cref="Step"/>), the engine tells it its frames and pictures.
/// </summary>
internal sealed class SpeedTest
{
    /// <summary>What a place gave with a set of options. Times in milliseconds.</summary>
    /// <param name="Fps">Pictures a second.</param>
    /// <param name="Speed">The game's speed, percent of the console's.</param>
    /// <param name="Slowest">The time between two pictures that one in a hundred goes over.</param>
    /// <param name="Worst">The longest time between two pictures.</param>
    /// <param name="Pauses">How many were longer than <see cref="kPause"/>.</param>
    /// <param name="Game">What a game frame takes.</param>
    /// <param name="Draw">What the processor takes to draw a picture.</param>
    /// <param name="Whole">What a game frame and its picture take, the graphics card's work done (0: not known).</param>
    internal sealed record Result(string Place, string Options, double Fps, double Speed, double Slowest, double Worst, int Pauses, double Game, double Draw, double Whole);

    private sealed record Place(string Name, Action Enter, bool Outdoors);

    private enum Stage { Going, Settling, Timing, Weighing, Done }

    // the sound has about four frames in advance: a longer pause is heard
    private const double kPause = 67;
    private const double kSettle = 1.2, kTime = 5, kWeigh = 1;   // seconds
    private const int kStill = 120, kLongest = 6000;             // frames: the place still before it is kept; to get there
    private const int kUp = 16, kDown = 32, kLeft = 64, kRight = 128;

    private static readonly Place[] s_places =
    {
        new("village", () => Outside(0x2f, dark: false), true),   // Kakariko: houses, trees, people
        new("swamp", () => Outside(0x28, dark: true), true),       // the Swamp Palace: water around it
        new("palace", () => Inside(8), false),                    // the Eastern Palace's first room
    };

    internal static readonly string[] Options = { "default", "fast", "hd" };

    /// <summary>The one going on, or null.</summary>
    public static SpeedTest Running { get; private set; }

    private readonly GraphicsDevice _gd;
    private readonly Display _display;
    private readonly object _sound;
    private readonly Action _apply;
    private readonly Func<bool> _alone;   // nothing else of the program's takes the processor
    private readonly List<Result> _results = new();
    private readonly List<double> _times = new();   // between two pictures
    private readonly Color[] _pixel = new Color[1];

    private ZeldaRtl.GameSnapshot _own, _start;
    private ulong _ownHash;
    private (bool, bool) _clean;
    private Stage _stage;
    private int _place, _options, _frames, _still;
    private long _since, _shown, _game, _draw, _whole;
    private int _gameFrames, _pictures, _weighed;

    public SpeedTest(GraphicsDevice gd, Display display, object sound, Action apply, Func<bool> alone) => (_gd, _display, _sound, _apply, _alone) = (gd, display, sound, apply, alone);

    public IReadOnlyList<Result> Results => _results;

    /// <summary>The game goes to the next place: its frames run at once, unseen.</summary>
    public bool Readying => _stage == Stage.Going;

    /// <summary>Everything was measured.</summary>
    public bool Finished => _stage == Stage.Done;

    /// <summary>Which part it is at, of <see cref="Parts"/>.</summary>
    public int Part => _place * Options.Length + _options + 1;
    public static int Parts => s_places.Length * Options.Length;
    public string OptionsNow => Options[_options];

    public DeviceInfo Device => DeviceInfo.Read(_gd, _display);

    /// <summary>The player's game is put aside, the test's begins.</summary>
    public void Start()
    {
        lock (_sound)
        {
            _own = ZeldaRtl.CaptureState();
            _ownHash = ZeldaRtl.StateHash();
            _clean = AchievementBook.Cleanness;
            Running = this;
            ZeldaRtl.BeginForeignGame();
            Go(0);
        }
        GameLog.Log("[SPEED] the speed test begins");
    }

    /// <summary>The player's game and options as they were (the test done, given up or failed).</summary>
    public void End()
    {
        if (Running != this)
            return;
        Running = null;
        SettingsStore.Try(null);
        lock (_sound)
        {
            ZeldaRtl.EndForeignGame();
            ZeldaRtl.RestoreState(_own);
            AchievementBook.Cleanness = _clean;
        }
        _apply();
        GameLog.Log($"[SPEED] the speed test ends ({_results.Count} of {Parts} parts); the player's game is back, {(ZeldaRtl.StateHash() == _ownHash ? "the same" : "NOT the same")}");
    }

    /// <summary>The buttons of the next frame: about the place, so that the picture moves; never back to the door he came by.</summary>
    public int Buttons
    {
        get
        {
            if (Readying)
                return 0;
            int f = _frames % 300;
            return f < 60 ? kRight : f < 180 ? kLeft : f < 240 ? kRight : s_places[_place].Outdoors ? f < 272 ? kDown : f < 296 ? kUp : 0 : f < 272 ? kUp : f < 296 ? kDown : 0;
        }
    }

    // ---------------------------------------------------------------- the places

    // A new game file with all it takes to live through it, in memory only; Link then comes out of a room or into one, as the game does it.
    private void Go(int place)
    {
        (_place, _options, _stage, _frames, _still) = (place, 0, Stage.Going, 0, 0);
        byte[] s = ZeldaRtl.Env.sram;
        Array.Clear(s, 0, 0x500);
        for (int i = 0; i < 6; i++)
            BitConverter.GetBytes((ushort)0xa9).CopyTo(s, LoadGfx.kSrmOffs_Name + i * 2);
        BitConverter.GetBytes((ushort)0x55aa).CopyTo(s, 0x3e5);
        s[0x36c] = s[0x36d] = 20 * 8;   // twenty hearts
        s[0x379] = 0xf8;                // what Link can do (a new file's)
        s[0x359] = s[0x35a] = 1;        // sword and shield
        s[0x357] = 1;                   // the pearl: Link himself in the Dark World
        s[0x3c5] = 2;                   // Zelda saved: no rain
        s[0x3c6] = 0x10;                // the intro seen
        g_ram[0] = g_ram[1] = 0;        // (the file's place in the save memory)
        Messaging.CopySaveToWRAM();
        // loaded at once, not by the next frame: no game file of the player's is opened by it
        Misc.Module05_LoadFile();
        s_places[place].Enter();
    }

    private static void Outside(int room, bool dark)
    {
        savegame_is_darkworld = (byte)(dark ? 0x40 : 0);
        dungeon_room_index = (ushort)room;
        Hud.Hud_SearchForEquippedItem();
        Hud.Hud_Rebuild();
        Hud.Hud_UpdateEquippedItem();
        Enter(8);
    }

    private static void Inside(int entrance)
    {
        savegame_is_darkworld = 0;
        which_entrance = (byte)entrance;
        Enter(6);
    }

    private static void Enter(byte module)
    {
        death_var5 = death_var4 = 0;
        main_module_index = module;
        submodule_index = subsubmodule_index = 0;
    }

    // ---------------------------------------------------------------- the options

    private void Set(int options)
    {
        var s = SettingsStore.CopyOfOwn();
        var own = s.Effects;
        s.Effects = new EffectSettings { WorldMap = own.WorldMap, MapNames = own.MapNames };   // (the map is not shown, and long to make)
        (s.Display.FastRenderer, s.Display.FpsLimit, s.Display.Filter, s.Display.ScreenEffect, s.Display.Brightness) = (Options[options] == "fast", 60, "", "", 100);
        s.Controls.GameSpeed = 1;
        if (Options[options] == "hd")
        {
            var e = s.Effects;
            e.Water = e.Caustics = e.Lights = e.Ambience = e.CloudShadows = e.DarkMiasma = e.Atmosphere = e.SoftShadows = true;
        }
        SettingsStore.Try(s);
        _apply();
    }

    private void Begin(int options)
    {
        _options = options;
        Set(options);
        lock (_sound)
            ZeldaRtl.RestoreState(_start);
        _frames = 0;
        Next(Stage.Settling);
    }

    private void Next(Stage stage)
    {
        _stage = stage;
        _since = Stopwatch.GetTimestamp();
        if (stage == Stage.Timing)
        {
            _times.Clear();
            (_shown, _game, _draw, _whole, _gameFrames, _pictures, _weighed) = (0, 0, 0, 0, 0, 0, 0);
        }
    }

    // ---------------------------------------------------------------- once a picture, and what the engine tells

    /// <summary>On to the next part when this one is over. Throws when a place is not reached.</summary>
    public void Step()
    {
        double seconds = Stopwatch.GetElapsedTime(_since).TotalSeconds;
        switch (_stage)
        {
            case Stage.Going:
                if (_still >= kStill && !_alone())
                    break;
                if (_still >= kStill)
                {
                    lock (_sound)
                        _start = ZeldaRtl.CaptureState();
                    Begin(0);
                }
                else if (_still == 0 && _frames > kLongest)
                    throw new InvalidOperationException($"the {s_places[_place].Name} was not reached (module {main_module_index:x2}.{submodule_index:x2})");
                break;
            case Stage.Settling when seconds >= kSettle:
                Next(Stage.Timing);
                break;
            case Stage.Timing when seconds >= kTime:
                Keep(seconds);
                Next(Stage.Weighing);
                break;
            case Stage.Weighing when seconds >= kWeigh:
                if (_weighed != 0)
                    _results[^1] = _results[^1] with { Whole = Round(Ms(_whole) / _weighed + _results[^1].Game) };
                GameLog.Log($"[SPEED] {_results[^1]}");
                if (_options + 1 < Options.Length)
                    Begin(_options + 1);
                else if (_place + 1 < s_places.Length)
                    lock (_sound)
                        Go(_place + 1);
                else
                    _stage = Stage.Done;
                break;
        }
    }

    private void Keep(double seconds)
    {
        var t = _times.Order().ToList();
        double At(double part) => t.Count == 0 ? seconds * 1000 : t[Math.Min(t.Count - 1, (int)(t.Count * part))];
        _results.Add(new Result(s_places[_place].Name, Options[_options], Round(_pictures / seconds), Math.Round(100 * _gameFrames / (seconds * FrameClock.GameHz)),
            Round(At(0.99)), Round(At(1)), t.Count(x => x > kPause), Round(Ms(_game) / Math.Max(1, _gameFrames)), Round(Ms(_draw) / Math.Max(1, _pictures)), 0));
    }

    /// <summary>A game frame was run, begun at that time.</summary>
    public void FrameRun(long began)
    {
        _frames++;
        _still = main_module_index is 7 or 9 && submodule_index == 0 ? _still + 1 : 0;
        if (_stage != Stage.Timing)
            return;
        _game += Stopwatch.GetTimestamp() - began;
        _gameFrames++;
    }

    /// <summary>A picture was drawn, begun at that time, not shown yet. In the last second of a part it is waited for: a point of it read back.</summary>
    public void Drawn(long began)
    {
        if (_stage == Stage.Timing)
            _draw += Stopwatch.GetTimestamp() - began;
        else if (_stage == Stage.Weighing)
        {
            try { _gd.GetBackBufferData(new Rectangle(0, 0, 1, 1), _pixel, 0, 1); }
            catch (Exception ex)
            {
                GameLog.LogOnce("speed_weigh", $"[SPEED] the graphics card's time is not known: {ex.Message}");
                return;
            }
            _whole += Stopwatch.GetTimestamp() - began;
            _weighed++;
        }
    }

    /// <summary>The picture is on the screen.</summary>
    public void Shown()
    {
        if (_stage != Stage.Timing)
            return;
        long now = Stopwatch.GetTimestamp();
        if (_shown != 0)
            _times.Add(Ms(now - _shown));
        _shown = now;
        _pictures++;
    }

    private static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
    private static double Round(double x) => Math.Round(x, 1);
}
