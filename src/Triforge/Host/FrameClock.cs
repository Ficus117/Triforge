using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Triforge.Diagnostics;

namespace Triforge.Host;

/// <summary>
/// The pace of the game and of the pictures, apart: the game runs 60 frames a second (times the speed), whatever the
/// number of pictures drawn; the FPS limit only paces drawing.
/// <para>
/// When the pictures come at the screen's own rate (<see cref="FollowScreen"/>: each one waits for its refresh), the
/// screen gives the beat: the game goes on by one refresh at each picture, not by the time the program happened to take,
/// and on a screen of 60 pictures a second each picture is one game frame. The graphics card's driver keeps a few
/// pictures in wait: one that took long to make is most often on the screen in time all the same, and the next ones are
/// asked for at once; to follow those moments would be to move unevenly on a screen that is even. A limit above what the
/// screen shows would let it skip pictures unevenly: the scrolling would go in long and short steps.
/// </para>
/// <para>
/// By the clock (a limit the screen goes beyond, a screen that cannot be followed), each picture has its moment to be
/// shown: it is begun early enough (<see cref="WaitToBegin"/>), then waits for that moment (<see cref="WaitToShow"/>). One
/// that has a frame of the game to run takes longer than the next, and would come late and the next one early.
/// </para>
/// </summary>
public sealed class FrameClock
{
    public const double GameHz = 60.0;

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastTick, _lastDraw;
    private double _period;      // a refresh of the screen, seconds, as measured (0: the pictures do not follow it)
    private double _over;        // a screen of 60: what is left of the time once its whole frames are run, frames
    private double _owed;        // in step: the time that went by and was not given to the game yet, seconds (below 0: given ahead)
    private double _mean = 1;    // in step: the refreshes a picture takes, the last pictures' mean
    private int _owing;          // the pictures since a whole refresh is owed
    private int _tooSoon, _late, _seen;
    private bool _told, _behind;
    private double _retryAt, _retryIn = FirstRetry;
    private const double FirstRetry = 15;   // seconds

    /// <summary>Game frames due (whole ones to run now, the fraction: how far the clock is toward the next one).</summary>
    public double GameFrames;

    /// <summary>All the time the game was given, seconds (at its own speed): what a test compares with its screen's.</summary>
    public double Given { get; private set; }

    /// <summary>A test's pace (TF_SMOOTHSHOT): so many game frames a picture, whatever the time that went by (0: the clock's).</summary>
    public double FixedStep;

    /// <summary>The speed of the last frames run (1, or the turbo's).</summary>
    public int Speed { get; set; } = 1;

    /// <summary>The time the game is given for a second of the clock's, 1 or less: slow motion.</summary>
    public double Rate { get; set; } = 1;

    public double Now => _clock.Elapsed.TotalSeconds;

    /// <summary>The pictures wait for the screen's refresh, each of them.</summary>
    public bool InStep => _period > 0;

    /// <summary>A screen of 60 pictures a second in step with the game: each picture is a game frame.</summary>
    public bool FrameByFrame => InStep && IsGameRate(1 / _period);

    private static bool IsGameRate(double hz) => Math.Abs(hz - GameHz) <= 1.3;   // (59: how a system names 59.94)

    /// <summary>The screen was followed and gave no good beat here (the pictures did not wait for it, or came at half its
    /// rate: a slow PC, a window it does not show): by the clock for a while, before trying again.</summary>
    public bool GaveUp => Now < _retryAt;

    /// <summary>The pictures follow a screen of <paramref name="hz"/> refreshes a second (0: they do not).</summary>
    public void FollowScreen(double hz, double now)
    {
        if (hz <= 0 || now < _retryAt)
        {
            _period = 0;
            return;
        }
        if (_period > 0 && Math.Abs(_period * hz - 1) < 0.05)
            return;   // (the same one: its period as measured)
        _period = 1 / hz;
        _over = _owed = 0;
        _mean = 1;
        _tooSoon = _late = _seen = _owing = 0;
    }

    private void GiveUp(double now, string why)
    {
        GameLog.Log($"[PACE] {1 / _period:F2} refreshes a second not followed ({why}): by the clock for {_retryIn:F0} s");
        _period = 0;
        _retryAt = now + _retryIn;
        _retryIn = Math.Min(_retryIn * 2, 3600);
    }

    /// <summary>What was slow to draw is gone (the world map closed): the screen followed again at once, not after the
    /// while it was given up for.</summary>
    public void TryAgain()
    {
        _retryAt = 0;
        _retryIn = FirstRetry;
    }

    /// <summary>Another window is in front: the system may show the game's pictures late, or not at all, which says nothing
    /// of the screen. Back in front, the screen is followed again at once.</summary>
    public void Behind(bool behind)
    {
        if (_behind == behind)
            return;
        _behind = behind;
        _late = _seen = 0;
        if (!behind)
            TryAgain();
    }

    /// <summary>The game was paused (a screen, the pause key): no catch-up afterwards.</summary>
    public void Hold()
    {
        _lastTick = Now;
        _over = _owed = 0;
    }

    /// <summary>Adds the game frames due since the last call at this speed (one a picture while recording).</summary>
    public void Advance(double now, int speed, bool recording)
    {
        double dt = Math.Min(now - _lastTick, 0.25);
        _lastTick = now;
        Speed = speed;
        if (recording)
        {
            GameFrames = 1;
            return;
        }
        if (FixedStep > 0)
        {
            GameFrames += FixedStep * speed;
            return;
        }
        if (InStep)
            dt = InRefreshes(dt, now);
        dt *= Rate;
        if (!FrameByFrame)
        {
            Given += dt;
            GameFrames += dt * GameHz * speed;
            return;
        }
        // whole frames, and what is left brought back to none: a picture a little early or late is still its frame's
        _over += dt * GameHz;
        double whole = Math.Floor(_over + 0.5);
        _over -= whole;
        if (whole == 1)
            _over *= 0.9;
        GameFrames = whole * speed;
        Given += whole / GameHz;
    }

    // The time the game goes on by for a picture in step with the screen: a refresh. What the program's own time says besides
    // (a refresh really missed, a period a little wrong) is given little by little, unseen; at once when it is a lot, or
    // when the pictures take more than a refresh one after the other.
    private double InRefreshes(double dt, double now)
    {
        double n = Math.Round(dt / _period);
        _tooSoon = n < 1 ? _tooSoon + 1 : 0;
        if (n > 1 && !_behind) _late++;
        if (_tooSoon > 30)
        {
            GiveUp(now, "the pictures do not wait for it");
            return dt;
        }
        if (++_seen == 60)
        {
            if (_late > 40)
            {
                GiveUp(now, $"{_late} of 60 pictures late");
                return dt;
            }
            if (_late == 0)
                _retryIn = FirstRetry;   // (a good second: what was too slow is over)
            if (_late == 0 && !_told)
            {
                _told = true;
                GameLog.Log($"[PACE] the pictures follow the screen, {1 / _period:F2} a second");
            }
            _seen = _late = 0;
        }
        if (Math.Abs(dt / _period - 1) <= 0.3)
            _period += (dt - _period) * 0.01;
        _mean += (Math.Min(dt / _period, 2) - _mean) / 8;
        _owed += dt;
        double due = _owed / _period, whole = 1;
        if (due < -3)
            whole = 0;   // (more ahead than any driver keeps pictures: they do not wait)
        else if (_mean > 1.2 || due > 4.5)
            whole = Math.Abs(due - Math.Round(due)) <= 0.3 ? Math.Max(1, Math.Round(due)) : due;
        else if (due < 1.6)
            _owing = 0;
        else if (++_owing >= 5 && FrameByFrame)   // (missed for good, no driver made up for it; no part of a frame to give there)
            (whole, _owing) = (2, 0);
        double given = (FrameByFrame ? whole : Math.Max(0, whole + Math.Clamp((due - whole) * 0.06, -0.15, 0.15))) * _period;
        _owed -= given;
        return given;
    }

    private double _showAt;       // by the clock: when the picture being made is to be shown
    private double _work;         // by the clock: how long the pictures take to make (a rare long one hardly counts), seconds
    private double _begun = -1;   // when the picture being made was begun (below 0: it has no moment of its own)

    /// <summary>By the clock, with a limit of the game's 60 or more: waits until the next picture is to be begun, for it to be
    /// whole when it is to be shown. To be called before the player's buttons are read.</summary>
    public void WaitToBegin(int cap)
    {
        _begun = -1;
        if (InStep || cap < GameHz || OperatingSystem.IsAndroid())   // (a phone's system gives each picture its moment)
            return;
        double each = 1.0 / cap, now = Now;
        _showAt += each;
        if (Math.Abs(_showAt - _work - now) > each)   // (after a pause, another limit, a very long picture)
            _showAt = now + _work;
        WaitUntil(_showAt - _work);
        _begun = Now;
    }

    /// <summary>The picture is made: waits for its moment (<see cref="WaitToBegin"/>).</summary>
    public void WaitToShow(int cap)
    {
        if (_begun < 0)
            return;
        double took = Now - _begun + 0.0003;
        _work = Math.Min(_work + (took - _work) * (took > _work ? 0.2 : 0.01), 0.8 / Math.Max(1, cap));
        _begun = -1;
        WaitUntil(_showAt);
    }

    /// <summary>Waits for that moment (<see cref="Now"/>), as exactly as the system allows.</summary>
    public void WaitUntil(double at)
    {
        for (double left; (left = at - Now) > 0;)
            if (s_timer != IntPtr.Zero && left > 0.0012)
            {
                long due = -(long)((left - 0.0007) * 1e7);   // (hundreds of nanoseconds, from now)
                if (!SetWaitableTimer(s_timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false) || WaitForSingleObject(s_timer, 100) != 0)
                    Thread.Sleep(1);
            }
            else if (left > 0.0022)
                Thread.Sleep(1);
            else
                Thread.SpinWait(30);
    }

    // Windows 10 and later: a timer exact to half a millisecond (Sleep(1) lasts one to two).
    private static readonly IntPtr s_timer = ExactTimer();

    private static IntPtr ExactTimer()
    {
        try { return OperatingSystem.IsWindows() ? CreateWaitableTimerEx(IntPtr.Zero, IntPtr.Zero, 2, 0x1F0003) : IntPtr.Zero; }
        catch (EntryPointNotFoundException) { return IntPtr.Zero; }
    }

    [DllImport("kernel32", EntryPoint = "CreateWaitableTimerExW")]
    private static extern IntPtr CreateWaitableTimerEx(IntPtr attributes, IntPtr name, uint flags, uint access);
    [DllImport("kernel32")]
    private static extern bool SetWaitableTimer(IntPtr timer, ref long due, int period, IntPtr routine, IntPtr arg, bool resume);
    [DllImport("kernel32")]
    private static extern uint WaitForSingleObject(IntPtr handle, uint ms);

    // ---- What a bug report says of it ----

    private static FrameClock s_playing;
    private double _shown, _minute, _longest, _longestBefore;
    private int _pictures, _picturesBefore, _slow, _slowBefore, _cap;

    /// <summary>A picture was shown while the game is played, <paramref name="cap"/> the FPS limit (<paramref name="cap"/> below 0: not
    /// then, a screen is over it).</summary>
    public void Shown(int cap)
    {
        double now = Now, took = now - _shown;
        bool counted = _shown > 0 && cap >= 0 && !_behind;
        (_shown, _cap, s_playing) = (cap < 0 ? 0 : now, cap, this);
        if (now - _minute > 60)
        {
            (_picturesBefore, _slowBefore, _longestBefore) = (_pictures, _slow, _longest);
            (_minute, _pictures, _slow, _longest) = (now, 0, 0, 0);
        }
        if (!counted)
            return;
        double each = InStep ? _period : 1.0 / Math.Max(cap, 30);
        _pictures++;
        if (took > each * 1.5) _slow++;
        _longest = Math.Max(_longest, took);
    }

    /// <summary>How the pictures come, for a bug report: who gives the beat, and the late ones of the last one or two minutes.</summary>
    public static string Told => s_playing is not { } c ? null
        : FormattableString.Invariant($"{(c.InStep ? $"in step with the screen, {1 / c._period:F2} a second" : c._cap == 0 ? "no limit" : $"by the clock, {c._cap} a second")}{(c.GaveUp ? " (the screen was not followed)" : "")}, {c._slow + c._slowBefore} late of the last {c._pictures + c._picturesBefore}, the longest {Math.Max(c._longest, c._longestBefore) * 1000:F0} ms");

    /// <summary>
    /// Whether a picture is due under the FPS limit <paramref name="cap"/> (0: none). When not, waits a little if
    /// nothing else is due before the next game frame or picture.
    /// </summary>
    public bool PictureDue(double now, int cap, bool always)
    {
        if (_begun >= 0)   // (its moment was waited for)
        {
            _lastDraw = now;
            return true;
        }
        // A little early is fine: with vsync the picture waits for the screen anyway, and a strict test would
        // make it miss a refresh now and then.
        bool due = cap <= 0 || always || InStep || now - _lastDraw >= 1.0 / cap - Math.Min(0.002, 0.2 / cap);
        if (due)
        {
            _lastDraw = cap > 0 && !InStep && now - _lastDraw < 2.0 / cap ? _lastDraw + 1.0 / cap : now;
            return true;
        }
        // Nothing else to do until the next game frame or picture: give the CPU back.
        double wait = Math.Min((1 - GameFrames) / (GameHz * Speed), _lastDraw + 1.0 / cap - now);
        if (wait > 0.002)
            Thread.Sleep(1);
        return false;
    }
}
