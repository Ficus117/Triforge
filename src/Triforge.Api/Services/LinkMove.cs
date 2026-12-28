using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Modding;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Api;

/// <summary>What a <see cref="LinkMove"/> goes over instead of being stopped or taken by it (<see cref="LinkMove.Over"/>).</summary>
[Flags]
public enum LinkOver
{
    /// <summary>Nothing: as when he walks.</summary>
    None = 0,
    /// <summary>What is flat: pits, water, spikes, ice, belts, warps. Doors and stairs are then walls.</summary>
    Floors = 1,
    /// <summary>The edges of the high ground, which stop him from below and make him hop from above.</summary>
    Ledges = 2,
    /// <summary>Everything, walls too: the mod says where he may go (<see cref="PlayerCharacter.CanStandAt"/>).</summary>
    Walls = 4,
}

/// <summary>How a <see cref="LinkMove"/> ended.</summary>
public enum LinkMoveEnd
{
    /// <summary>The mod ended it (<see cref="LinkMove.End"/>).</summary>
    Done,
    /// <summary>He came down on his feet.</summary>
    Landed,
    /// <summary>He is in deep water: he swims, or goes under without the flippers.</summary>
    Water,
    /// <summary>He falls into a pit.</summary>
    Pit,
    /// <summary>Something hurt him.</summary>
    Hurt,
    /// <summary>The game took him for something else: a door, the next area, a ledge he hops from.</summary>
    Interrupted,
}

/// <summary>
/// A move of a mod's own for Link (<see cref="ModContext.AddMove"/>): a jump, a roll, a climb, a glide. It starts with its
/// <see cref="Control"/> or <see cref="Start"/>, when he is on his feet with his hands free, and has him frame after frame until it
/// ends. <see cref="Moving"/> says how fast he goes and in which pose; the game keeps him out of walls. On the ground, pits, water,
/// doors and ledges take him as when he walks; in the air he goes over what <see cref="Over"/> says. His sword and items wait until it is over.
/// Its speeds, height, pose and <see cref="Untouchable"/> are nothing again at each start.
/// <code>
/// // a roll, twice as fast as he walks, that nothing harms
/// var roll = ctx.AddMove("roll");
/// roll.Started = m => { m.Untouchable = true; m.Steer(3); };
/// roll.Moving = m => { if (m.Frame == 16) m.End(); };
/// </code>
/// </summary>
public sealed class LinkMove
{
    /// <summary>The highest he goes, pixels.</summary>
    public const double MaxHeight = 120;
    /// <summary>The fastest he goes along each way, pixels a frame.</summary>
    public const double MaxSpeed = 7.5;

    private double _height, _speedX, _speedY;
    internal bool Ending, Passed, Returns;
    internal int StartX, StartY;

    internal LinkMove(Mod mod, string id) => (Mod, Id) = (mod, id);

    /// <summary>The mod that added it.</summary>
    public Mod Mod { get; }
    /// <summary>Its name among the mod's moves.</summary>
    public string Id { get; }

    // ---- when

    /// <summary>What the player presses for it (<see cref="ModContext.AddControl(string, string, string, ControlInput, ControlInput)"/>); null: only <see cref="Start"/> starts it.</summary>
    public ModControl Control { get; set; }
    /// <summary>May it start now, besides what every move needs (an item owned, magic left)? Null: always.</summary>
    public Func<bool> CanStart { get; set; }
    /// <summary>It also starts while he runs with the boots; <see cref="FromDash"/> tells.</summary>
    public bool WhileDashing { get; set; }

    /// <summary>It starts: the speeds, the sound.</summary>
    public Action<LinkMove> Started { get; set; }
    /// <summary>Each frame of it, before he moves: the first right after <see cref="Started"/>.</summary>
    public Action<LinkMove> Moving { get; set; }
    /// <summary>It is over, and how. He is the game's again.</summary>
    public Action<LinkMove, LinkMoveEnd> Ended { get; set; }

    /// <summary>
    /// Starts it at the coming frame, without its <see cref="Control"/>. False: he cannot now (in the air, hurt, carrying, swimming,
    /// in a doorway, a bunny, another move going on, or <see cref="CanStart"/> refuses).
    /// </summary>
    public bool Start() => LinkMoves.Ask(this);
    /// <summary>Ends it with this frame. In the air, he is on the ground at once: let him fall for a landing.</summary>
    public void End() => Ending = true;

    /// <summary>It has him now.</summary>
    public bool IsRunning => LinkMoves.Running == this;
    /// <summary>How many frames it has run: 0 in <see cref="Started"/> and at the first.</summary>
    public int Frame { get; internal set; }
    /// <summary>He was running with the boots when it started.</summary>
    public bool FromDash { get; internal set; }

    // ---- how he goes

    /// <summary>His speed to the right, pixels a frame (his walk: 1.5). It stays until changed.</summary>
    public double SpeedX { get => _speedX; set => _speedX = Within(value); }
    /// <summary>His speed down, pixels a frame.</summary>
    public double SpeedY { get => _speedY; set => _speedY = Within(value); }
    /// <summary>How high he is above the ground, pixels (0 to <see cref="MaxHeight"/>).</summary>
    public double Height { get => _height; set => _height = double.IsFinite(value) ? Math.Clamp(value, 0, MaxHeight) : 0; }
    /// <summary>How fast he rises, pixels a frame (less than 0: he falls). Each frame takes <see cref="Gravity"/> from it while he is in the air.</summary>
    public double Rise { get; set; }
    /// <summary>What pulls him down (0.15). With a <see cref="Rise"/> of 2.5, a jump of 33 frames, 21 pixels high.</summary>
    public double Gravity { get; set; } = 0.15;
    /// <summary>Back on the ground from the air, it is over (true at first). False: <see cref="IsLanding"/> tells, and the mod ends it.</summary>
    public bool EndsOnLanding { get; set; } = true;
    /// <summary>He came back to the ground with the last frame.</summary>
    public bool IsLanding { get; internal set; }
    /// <summary>What he goes over while he is in the air (<see cref="LinkOver.Floors"/> at first), on the ground too with <see cref="Hovers"/>.</summary>
    public LinkOver Over { get; set; } = LinkOver.Floors;
    /// <summary>He goes over it on the ground too: hover boots, a climb.</summary>
    public bool Hovers { get; set; }

    /// <summary>The way the player holds: -1 left, 1 right, 0 neither.</summary>
    public int HeldX => (joypad1H_last & 3) switch { 1 => 1, 2 => -1, _ => 0 };
    /// <summary>The way the player holds: -1 up, 1 down, 0 neither.</summary>
    public int HeldY => (joypad1H_last & 12) switch { 4 => 1, 8 => -1, _ => 0 };

    /// <summary>
    /// Goes the way the player holds at this speed, the same in the eight directions, and faces it; nothing held: the way he faces
    /// (<paramref name="always"/>), or he stays where he is.
    /// </summary>
    public void Steer(double speed, bool always = false)
    {
        int x = HeldX, y = HeldY;
        if (x == 0 && y == 0 && always)
            (x, y) = link_direction_facing switch { 0 => (0, -1), 2 => (0, 1), 4 => (-1, 0), _ => (1, 0) };
        if (x != 0 && y != 0)
            speed *= Math.Sqrt(0.5);
        (SpeedX, SpeedY) = (x * speed, y * speed);
        // (on a slant he keeps facing one of its two ways, as when he walks)
        byte facesX = (byte)(x < 0 ? 4 : 6), facesY = (byte)(y < 0 ? 0 : 2);
        if (x != 0 && y == 0) link_direction_facing = facesX;
        else if (y != 0 && x == 0) link_direction_facing = facesY;
        else if (x != 0 && link_direction_facing != facesX && link_direction_facing != facesY) link_direction_facing = facesY;
    }

    /// <summary>Something stopped him along x with the last frame.</summary>
    public bool IsBlockedX { get; internal set; }
    /// <summary>Something stopped him along y with the last frame.</summary>
    public bool IsBlockedY { get; internal set; }

    // ---- how he looks, what harms him

    /// <summary>The body pose he is drawn in, over <see cref="PlayerCharacter.Pose"/>; null: the game's walk.</summary>
    public BodyPose? Pose { get; set; }
    /// <summary>The step of <see cref="Pose"/>, from 0; past its last (<see cref="PlayerCharacter.StepsOf"/>), from its first again: a growing number plays it.</summary>
    public int PoseStep { get; set; }
    /// <summary>Enemies, their shots and traps go through him.</summary>
    public bool Untouchable { get; set; }

    private static double Within(double speed) => double.IsFinite(speed) ? Math.Clamp(speed, -MaxSpeed, MaxSpeed) : 0;

    internal void Clear()
    {
        (_height, _speedX, _speedY, Rise) = (0, 0, 0, 0);
        (Frame, PoseStep, Pose) = (0, 0, null);
        Untouchable = IsLanding = IsBlockedX = IsBlockedY = Ending = Passed = Returns = FromDash = false;
    }

    /// <summary>Its mod's name and its own.</summary>
    public override string ToString() => $"{Mod.Id}.{Id}";
}

/// <summary>The mods' moves, and the one that has Link (called by the game where his own handler would run).</summary>
internal static class LinkMoves
{
    /// <summary>The move of a state kept: the one that ran, and where it was.</summary>
    internal sealed record Kept(string Move, int Frame, double[] Numbers, int Pose, int Step, int StartX, int StartY, bool[] Flags);

    private static readonly List<LinkMove> s_all = new();
    private static LinkMove s_asked;

    internal static LinkMove Running { get; private set; }

    internal static LinkMove Add(LinkMove move)
    {
        if (s_all.Any(m => m.Mod == move.Mod && m.Id == move.Id))
            throw new ArgumentException($"the move '{move.Id}' is there already");
        s_all.Add(move);
        s_all.Sort((a, b) => string.CompareOrdinal(a.ToString(), b.ToString()));   // (the same order whatever the mods' loading)
        ModHost.Player.LinkMoved = Run;
        return move;
    }

    internal static bool Ask(LinkMove move)
    {
        if (Running != null || s_asked != null || !MayStart(move))
            return false;
        s_asked = move;
        return true;
    }

    private static bool MayStart(LinkMove move)
    {
        if (!WorldRegistry.Instance.IsPlaying || !LinkMoving.CanStart(move.WhileDashing))
            return false;
        try { return move.CanStart?.Invoke() != false; }
        catch (Exception ex)
        {
            ModLog.Error(move.Mod, $"{move.Id}.CanStart", ex);
            return false;
        }
    }

    // Left behind by a change of place, which Link's own frames do not see. The menu and the texts only make it wait.
    internal static void BeforeFrame()
    {
        if (Running != null && main_module_index != 0x0e && !WorldRegistry.Instance.IsPlaying)
            Stop(LinkMoveEnd.Interrupted);
    }

    private static bool Run()
    {
        var asked = s_asked;
        s_asked = null;
        if (Running == null)
        {
            if (asked == null || !MayStart(asked))
                asked = s_all.Find(m => m.Control?.IsPressed == true && MayStart(m));
            if (asked == null)
                return false;
            asked.Clear();
            asked.FromDash = LinkMoving.IsDashing;
            LinkMoving.Begin();
            (asked.StartX, asked.StartY) = (link_x_coord, link_y_coord);
            Running = asked;
            Call(asked, asked.Started, nameof(LinkMove.Started));
        }
        else if (!WorldRegistry.Instance.IsPlaying || LinkMoving.IsTaken)
        {
            Stop(LinkMoving.IsTaken && WorldRegistry.Instance.IsPlaying ? Taken() : LinkMoveEnd.Interrupted);
            return false;
        }
        var move = Running;
        if (move == null)
            return true;   // (its Started threw)
        if (move.Returns)
            return Return(move);
        Call(move, move.Moving, nameof(LinkMove.Moving));
        if (Running != move)
            return true;
        if (LinkMoving.IsTaken || !WorldRegistry.Instance.IsPlaying)   // (the mod's own doing: an item given, Link sent elsewhere)
        {
            Stop(LinkMoveEnd.Interrupted);
            return false;
        }

        bool wasUp = move.Height > 0 || move.Rise > 0;
        if (wasUp)
        {
            move.Height += move.Rise;
            move.Rise -= move.Gravity;
        }
        bool up = move.Height > 0;
        move.IsLanding = wasUp && !up;
        if (move.IsLanding)
            move.Rise = 0;
        var over = wasUp || move.Hovers ? move.Over : LinkOver.None;
        Step(move, move.SpeedX, move.SpeedY, over);
        move.Frame++;
        if (LinkMoving.IsTaken || !WorldRegistry.Instance.IsPlaying)
        {
            Stop(LinkMoving.IsTaken ? Taken() : LinkMoveEnd.Interrupted);
            return true;
        }
        if (move.Ending || move.IsLanding)
        {
            if (move.Passed && LinkMoving.Under() is LinkMoving.Kind.Wall or LinkMoving.Kind.Slope or LinkMoving.Kind.Ledge or LinkMoving.Kind.Door)
            {
                move.Returns = true;   // inside a wall: back the way he came
                return true;
            }
            bool ends = move.Ending || move.EndsOnLanding;
            if ((ends || !move.Hovers) && LinkMoving.Land())
                Stop(Taken());
            else if (ends)
                Stop(move.Ending ? LinkMoveEnd.Done : LinkMoveEnd.Landed);
        }
        return true;
    }

    private static void Step(LinkMove move, double x, double y, LinkOver over)
    {
        int fromX = link_x_coord, fromY = link_y_coord;
        if ((over & (LinkOver.Ledges | LinkOver.Walls)) != 0)
            move.Passed = true;
        Show(move);
        bool floors = over != LinkOver.None;   // (over a wall and not over the pit behind it: no such thing)
        LinkMoving.Step(x, y, (int)Math.Round(move.Height), floors, (over & LinkOver.Ledges) != 0, (over & LinkOver.Walls) != 0);
        if (move.Pose == null && move.Height <= 0 && !LinkMoving.IsTaken)
            ZeldaGame.Player.Link_HandleMovingAnimation_FullLongEntry();
        move.IsBlockedX = Math.Abs(x) >= 1 && link_x_coord == fromX;
        move.IsBlockedY = Math.Abs(y) >= 1 && link_y_coord == fromY;
    }

    private static bool Return(LinkMove move)
    {
        int dx = move.StartX - link_x_coord, dy = move.StartY - link_y_coord;
        double far = Math.Sqrt(dx * dx + dy * dy), speed = Math.Min(4, far);
        if (far < 1 || LinkMoving.Under() == LinkMoving.Kind.Floor)
        {
            Stop(LinkMoveEnd.Landed);
            return true;
        }
        move.Untouchable = true;
        Step(move, dx * speed / far, dy * speed / far, LinkOver.Floors | LinkOver.Ledges | LinkOver.Walls);
        return true;
    }

    private static void Show(LinkMove move)
    {
        int step = move.Pose is { } p ? (move.PoseStep % PlayerCharacter.StepsOf(p) + PlayerCharacter.StepsOf(p)) % PlayerCharacter.StepsOf(p) : 0;
        ModHost.Player.MovePose = move.Pose is { } pose ? (int)pose << 8 | step : -1;
        ModHost.Player.LinkInAir = move.Height >= 1;
        LinkMoving.Untouched(move.Untouchable);
    }

    private static LinkMoveEnd Taken() =>
        link_player_handler_state == ZeldaGame.Player.kPlayerState_FallingIntoHole ? LinkMoveEnd.Pit
        : link_auxiliary_state == 1 ? LinkMoveEnd.Hurt
        : link_is_in_deep_water != 0 ? LinkMoveEnd.Water
        : link_auxiliary_state == 0 && link_incapacitated_timer != 0 ? LinkMoveEnd.Hurt : LinkMoveEnd.Interrupted;

    private static void Stop(LinkMoveEnd how)
    {
        var move = Running;
        LetGo();
        if (WorldRegistry.Instance.IsPlaying)
            LinkMoving.End();
        else
            LinkMoving.Untouched(false);
        try { move.Ended?.Invoke(move, how); }
        catch (Exception ex) { ModLog.Error(move.Mod, $"{move.Id}.Ended", ex); }
    }

    private static void LetGo()
    {
        Running = s_asked = null;
        ModHost.Player.MovePose = -1;
        ModHost.Player.LinkInAir = false;
    }

    // One that throws ends there; he is the game's again.
    private static void Call(LinkMove move, Action<LinkMove> what, string name)
    {
        try { what?.Invoke(move); }
        catch (Exception ex)
        {
            ModLog.Error(move.Mod, $"{move.Id}.{name}", ex);
            if (Running == move)
                Stop(LinkMoveEnd.Interrupted);
        }
    }

    /// <summary>The move that runs, for a state.</summary>
    internal static Kept Keep() => Running is not { } m ? null
        : new Kept(m.ToString(), m.Frame, new[] { m.SpeedX, m.SpeedY, m.Height, m.Rise, m.Gravity }, m.Pose is { } p ? (int)p : -1, m.PoseStep,
                   m.StartX, m.StartY, new[] { m.Untouchable, m.IsLanding, m.IsBlockedX, m.IsBlockedY, m.Passed, m.Returns, m.FromDash, m.Hovers, m.EndsOnLanding });

    /// <summary>A state was put back: the move it had (null, or a mod's that is not here: none, and he stands).</summary>
    internal static void PutBack(Kept kept)
    {
        LetGo();
        if (kept?.Numbers is not { Length: 5 } n || kept.Flags is not { Length: 9 } f || s_all.Find(m => m.ToString() == kept.Move) is not { } move)
            return;
        move.Clear();
        (move.SpeedX, move.SpeedY, move.Height, move.Rise, move.Gravity) = (n[0], n[1], n[2], n[3], n[4]);
        (move.Frame, move.Pose, move.PoseStep, move.StartX, move.StartY) = (kept.Frame, kept.Pose < 0 ? null : (BodyPose)kept.Pose, kept.Step, kept.StartX, kept.StartY);
        (move.Untouchable, move.IsLanding, move.IsBlockedX, move.IsBlockedY, move.Passed, move.Returns, move.FromDash, move.Hovers, move.EndsOnLanding) =
            (f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7], f[8]);
        Running = move;
        Show(move);
    }
}
