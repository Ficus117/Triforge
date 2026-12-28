using System;
using System.Collections.Generic;
using Triforge.Modding;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Api;

/// <summary>One of a <see cref="ParticleSystem"/>'s particles: to be read or changed in <see cref="ParticleSystem.Moving"/>.</summary>
public sealed class Particle
{
    /// <summary>Where its middle is: world pixels, or the screen's (<see cref="ParticleSystem.OnScreen"/>).</summary>
    public double X, Y;
    /// <summary>How fast it moves: pixels a second.</summary>
    public double SpeedX, SpeedY;
    /// <summary>How old it is, and how old it gets: seconds.</summary>
    public double Age, Life;
    /// <summary>Its angle in degrees, and how fast it turns (degrees a second).</summary>
    public double Angle, Spin;
    /// <summary>Its size, multiplied by the system's (<see cref="ParticleSystem.StartScale"/> to <see cref="ParticleSystem.EndScale"/>).</summary>
    public double Scale = 1;
    /// <summary>Its opacity, multiplied by the system's.</summary>
    public double Opacity = 1;
    /// <summary>Its colors multiplied by this one, and by the system's (0xAABBGGRR).</summary>
    public uint Tint = 0xffffffff;
    /// <summary>The frame of the picture it shows.</summary>
    public int Frame;
    /// <summary>A number of its own, 0 to 1, drawn as it appears: for what differs from one to the next.</summary>
    public double Luck { get; internal set; }
    /// <summary>How much of its life is over: 0 to 1.</summary>
    public double Part => Life > 0 ? Math.Min(Age / Life, 1) : 1;
    /// <summary>Ends it now.</summary>
    public void End() => Age = Life = 0;

    internal int Id;
}

/// <summary>
/// Smoke, sparks, magic, dust, leaves: many small pictures that appear at a place, move, change and go
/// (<see cref="GraphicsRegistry.AddParticles"/>). Set what they do, then let it run (<see cref="Rate"/>) or ask for some (<see cref="Emit(int)"/>).
/// They stand still while the game does (its menus), go when Link enters or leaves a building, and never touch the game's own
/// chance, so replays hold.
/// </summary>
public sealed class ParticleSystem
{
    private const double kFrame = 1 / 60.0;
    private static int s_lastId;

    private readonly List<Particle> _all = new();
    private readonly Random _random = new();
    private readonly PictureStyle _style = new();
    private double _due;
    private int _place = -1;

    internal ParticleSystem(ModImage image) => Image = image;

    /// <summary>The picture of each.</summary>
    public ModImage Image { get; set; }
    /// <summary>It runs and shows (true at first). Off, its particles wait.</summary>
    public bool On { get; set; } = true;

    // ---- where and when they appear

    /// <summary>The middle of where they appear: world pixels, as Game.Link.X (or the screen's: <see cref="OnScreen"/>).</summary>
    public double X { get; set; }
    /// <summary>The same down the world.</summary>
    public double Y { get; set; }
    /// <summary>They appear anywhere in a box this wide around that point (0: at the point).</summary>
    public double Width { get; set; }
    /// <summary>And this high.</summary>
    public double Height { get; set; }
    /// <summary>Places are pixels of the screen, from the top left of the game's view, and the particles stay on it.</summary>
    public bool OnScreen { get; set; }
    /// <summary>How many appear each second (0, the default: only those asked for with <see cref="Emit(int)"/>).</summary>
    public double Rate { get; set; }
    /// <summary>No more than so many at once (300).</summary>
    public int Max { get; set; } = 300;

    // ---- how they move

    /// <summary>How long each lasts, seconds.</summary>
    public double Life { get; set; } = 1;
    /// <summary>More or less by up to this part: 0.3 for 70 % to 130 % (the default 0.25).</summary>
    public double LifeVaries { get; set; } = 0.25;
    /// <summary>How fast they start, pixels a second.</summary>
    public double Speed { get; set; } = 20;
    /// <summary>More or less by up to this part (the default 0.25).</summary>
    public double SpeedVaries { get; set; } = 0.25;
    /// <summary>Which way they start, degrees clockwise from the right: 0 right, 90 down, 180 left, 270 (the default) up.</summary>
    public double Direction { get; set; } = 270;
    /// <summary>How wide they spread around it, degrees: 0 all the same way, 360 (the default) every way.</summary>
    public double Spread { get; set; } = 360;
    /// <summary>What pulls them to the right (negative: to the left), pixels a second gained each second: a wind.</summary>
    public double PullX { get; set; }
    /// <summary>What pulls them down (negative: up, as smoke), pixels a second gained each second.</summary>
    public double PullY { get; set; }
    /// <summary>What slows them: about this part of their speed lost each second (0: nothing).</summary>
    public double Drag { get; set; }

    // ---- how they look

    /// <summary>Their opacity as they appear, 0 to 1.</summary>
    public double StartOpacity { get; set; } = 1;
    /// <summary>And as they go (0 at first: they fade away).</summary>
    public double EndOpacity { get; set; }
    /// <summary>Their size as they appear (1: the picture's).</summary>
    public double StartScale { get; set; } = 1;
    /// <summary>And as they go.</summary>
    public double EndScale { get; set; } = 1;
    /// <summary>Their colors multiplied by this one as they appear (0xAABBGGRR; white: as the picture is).</summary>
    public uint StartTint { get; set; } = 0xffffffff;
    /// <summary>And by this one as they go.</summary>
    public uint EndTint { get; set; } = 0xffffffff;
    /// <summary>They appear turned any way.</summary>
    public bool AnyAngle { get; set; }
    /// <summary>How fast they turn, degrees a second (each one way or the other when <see cref="AnyAngle"/>).</summary>
    public double Spin { get; set; }
    /// <summary>They show the picture's frames one after the other over their life; else each has one, by chance.</summary>
    public bool PlaysFrames { get; set; }
    /// <summary>Their colors are added, as light (<see cref="PictureStyle.Adds"/>).</summary>
    public bool Adds { get; set; }
    /// <summary>As <see cref="PictureStyle.Priority"/>.</summary>
    public int Priority { get; set; } = 2;
    /// <summary>As <see cref="PictureStyle.InFront"/>.</summary>
    public bool InFront { get; set; }

    /// <summary>Called for each as it appears, everything of it set: to change it (its speed, its place in a ring...).</summary>
    public Action<Particle> Appearing { get; set; }
    /// <summary>Called for each in each frame once it has moved: for a way of moving of the mod's own.</summary>
    public Action<Particle> Moving { get; set; }

    /// <summary>How many there are now.</summary>
    public int Count => _all.Count;

    /// <summary>So many appear at once, at its place.</summary>
    public void Emit(int count) => Emit(count, X, Y);

    /// <summary>So many appear at once around that point.</summary>
    public void Emit(int count, double x, double y)
    {
        for (int i = 0; i < count && _all.Count < Max; i++)
        {
            double speed = Speed * Varied(SpeedVaries), way = (Direction + (_random.NextDouble() - 0.5) * Spread) * Math.PI / 180;
            var p = new Particle
            {
                X = x + (_random.NextDouble() - 0.5) * Width, Y = y + (_random.NextDouble() - 0.5) * Height,
                SpeedX = Math.Cos(way) * speed, SpeedY = Math.Sin(way) * speed,
                Life = Life * Varied(LifeVaries), Luck = _random.NextDouble(), Id = NextId(),
                Angle = AnyAngle ? _random.NextDouble() * 360 : 0, Spin = AnyAngle && _random.Next(2) == 0 ? -Spin : Spin,
                Frame = PlaysFrames || Image == null ? 0 : _random.Next(Image.FrameCount),
            };
            _all.Add(p);
            if (!Ask(Appearing, p))
                return;
        }
    }

    /// <summary>All of them gone at once.</summary>
    public void Clear() => _all.Clear();

    /// <summary>Takes the system away, with its particles.</summary>
    public void Remove()
    {
        Clear();
        GraphicsRegistry.Instance.Remove(this);
    }

    private double Varied(double part) => 1 + (_random.NextDouble() * 2 - 1) * part;

    private static int NextId() => s_lastId = s_lastId == int.MaxValue ? 1 : s_lastId + 1;   // (0: none)

    // A mod's function that throws switches the system off.
    private bool Ask(Action<Particle> what, Particle p)
    {
        if (what == null)
            return true;
        try
        {
            what(p);
            return true;
        }
        catch (Exception ex)
        {
            On = false;
            _all.Clear();
            ModLog.Error(ModLoader.OwnerOf(what.Method.DeclaringType?.Assembly), "its particles, now off", ex);
            return false;
        }
    }

    // One frame of the game; stands: the game does (a menu), they are only drawn.
    internal void Frame(bool stands)
    {
        int place = player_is_indoors != 0 ? 1 : 0;
        if (place != _place)
        {
            if (_place >= 0 && !OnScreen)
                _all.Clear();
            _place = place;
        }
        if (!On || Image == null)
            return;
        if (!stands)
        {
            Move();
            _due = Rate > 0 ? Math.Min(_due + Rate * kFrame, Max) : 0;
            int now = (int)_due;
            _due -= now;
            if (now > 0)
                Emit(now);
        }
        if (On)
            Draw();
    }

    private void Move()
    {
        double kept = Drag > 0 ? Math.Exp(-Drag * kFrame) : 1;
        int left = 0;
        for (int i = 0; i < _all.Count; i++)
        {
            var p = _all[i];
            p.Age += kFrame;
            if (p.Age < p.Life)
            {
                p.SpeedX = (p.SpeedX + PullX * kFrame) * kept;
                p.SpeedY = (p.SpeedY + PullY * kFrame) * kept;
                p.X += p.SpeedX * kFrame;
                p.Y += p.SpeedY * kFrame;
                p.Angle += p.Spin * kFrame;
                if (PlaysFrames)
                    p.Frame = (int)(p.Part * Image.FrameCount);
                if (!Ask(Moving, p))
                    return;
            }
            if (p.Age < p.Life)
                _all[left++] = p;
        }
        _all.RemoveRange(left, _all.Count - left);
    }

    private void Draw()
    {
        double halfW = Image.FrameWidth / 2.0, halfH = Image.FrameHeight / 2.0;
        (_style.Adds, _style.Priority, _style.InFront) = (Adds, Priority, InFront);
        foreach (var p in _all)
        {
            double part = p.Part;
            _style.Opacity = (StartOpacity + (EndOpacity - StartOpacity) * part) * p.Opacity;
            _style.Scale = (StartScale + (EndScale - StartScale) * part) * p.Scale;
            _style.Angle = p.Angle;
            _style.Tint = Times(Between(StartTint, EndTint, part), p.Tint);
            GraphicsRegistry.Instance.DrawStyled(Image, p.Frame, p.X - halfW - (OnScreen ? 0 : BG2HOFS_copy2), p.Y - halfH - (OnScreen ? 0 : BG2VOFS_copy2), _style, p.Id);
        }
    }

    private static uint Between(uint a, uint b, double part)
    {
        if (a == b)
            return a;
        uint r = 0xff000000;
        for (int s = 0; s < 24; s += 8)
            r |= (uint)((a >> s & 0xff) + ((double)(b >> s & 0xff) - (a >> s & 0xff)) * part + 0.5) << s;
        return r;
    }

    private static uint Times(uint a, uint b)
    {
        if ((b & 0xffffff) == 0xffffff)
            return a;
        uint r = 0xff000000;
        for (int s = 0; s < 24; s += 8)
            r |= (a >> s & 0xff) * (b >> s & 0xff) / 255 << s;
        return r;
    }
}
