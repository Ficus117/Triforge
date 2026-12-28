using System;
using System.Collections.Generic;
using Triforge.Diagnostics;

namespace Triforge.Host;

/// <summary>
/// A test's screen, made by the clock (--TF_SCREEN=144,3): so many refreshes a second, one picture shown at each, a driver that
/// keeps so many pictures in wait (1 to 3; 3 when not said). The pictures follow it as they do a real one (the hidden desktop of the
/// tests has none that can be followed), and the log tells every ten seconds how even they were: the game's time gone by from
/// one picture to the next beside the screen's.
/// </summary>
internal sealed class TestScreen
{
    private readonly FrameClock _clock;
    private readonly double _period;
    private readonly int _depth;
    private readonly Queue<double> _waiting = new();
    private double _last, _told, _given;
    private int _pictures, _missed, _uneven, _large;

    public int Rate { get; }

    private TestScreen(FrameClock clock, double rate, int depth) => (_clock, _period, Rate, _depth) = (clock, 1 / rate, (int)Math.Round(rate), depth);

    public static TestScreen Of(FrameClock clock)
    {
        if (LaunchArgs.Get("TF_SCREEN") is not { Length: > 0 } asked)
            return null;
        var p = asked.Split(',');
        return new TestScreen(clock, double.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture), p.Length > 1 ? int.Parse(p[1]) : 3);
    }

    /// <summary>The picture is given to the screen: waits while its driver has no room for it.</summary>
    public void Show()
    {
        double now = _clock.Now, at = Math.Max((Math.Floor(now / _period) + 1) * _period, _last + _period);
        at = Math.Round(at / _period) * _period;
        double given = _clock.Given - _given, by = at - _last;
        if (_last > 0 && by < 0.2)
        {
            _pictures++;
            if (by > 1.5 * _period) _missed++;
            if (Math.Abs(given - by) > 0.25 * _period) _uneven++;
            if (Math.Abs(given - by) > 0.6 * _period) _large++;
        }
        (_last, _given) = (at, _clock.Given);
        _waiting.Enqueue(at);
        while (_waiting.Count > 0 && _waiting.Peek() <= now)
            _waiting.Dequeue();
        while (_waiting.Count >= _depth)
            _clock.WaitUntil(_waiting.Dequeue());
        if (now - _told < 10)
            return;
        if (_told > 0)
            GameLog.Log($"[SCREEN] {_pictures} pictures on a screen of {1 / _period:F2}, {_depth} in wait: {_missed} refreshes missed, {_uneven} uneven steps ({_large} large); {FrameClock.Told}");
        (_told, _pictures, _missed, _uneven, _large) = (now, 0, 0, 0, 0);
    }
}
