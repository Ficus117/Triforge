using System;
using System.Linq;
using Triforge.Api;

namespace Probe;

/// <summary>
/// PMOVES=what@frame[,what@frame...]: moves of a mod's for Link (ModContext.AddMove), at frames of play; up, down, left, right, a, b
/// held from a frame to another: right@60-90.
///   jump     a jump, steered; held on (jumplong) it is twice as long
///   roll     a roll nothing harms
///   climb    up the wall before him to the ground above it, when there is one
///   hover    over pits and water for two seconds, then down
///   through  through walls for 30 frames, wherever that ends
///   fast     as fast as a move goes, for 30 frames, on the ground
///   monkey   moves and ways at random from a frame to another (monkeywalk: the ways alone): the log tells when he is left inside a
///            wall or cannot move any more, and how the moves ended
///   foe      an enemy on him
///   save, load   a state, in the middle of one
///   throw    one whose Moving throws: it ends, he walks on
/// PMOVESLOG=1: each frame of a move in the log. PMOVESFIND=1: places around Link to jump over something or climb, in the log.
/// </summary>
internal static class ProbeMoves
{
    private static int s_frame;

    public static void Start(ModContext ctx)
    {
        if (Game.Launch.Get("PMOVES") is not { } script)
            return;
        bool tells = Game.Launch.Get("PMOVESLOG") != null;
        var steps = script.Split(',').Select(s => s.Split('@')).Select(s => (What: s[0], From: int.Parse(s[1].Split('-')[0]), To: int.Parse(s[1].Split('-')[^1]))).ToArray();
        var dust = Game.Graphics.AddParticles(new ModImage(3, 3, Enumerable.Repeat(0xffa0c8d8u, 9).ToArray()));
        (dust.Life, dust.Spread, dust.StartOpacity, dust.EndOpacity, dust.EndScale) = (0.35, 30, 0.8, 0, 2);

        var jump = ctx.AddMove("jump");
        jump.WhileDashing = true;
        jump.Started = m => { m.Rise = 2.5; Game.Sound.PlayEffect(SoundEffect.Fall); };
        jump.Moving = m =>
        {
            m.Steer(m.FromDash ? 3.5 : 1.75);
            m.Untouchable = m.Height > 8;
            (m.Pose, m.PoseStep) = (BodyPose.Walking, m.Rise > 0 ? 2 : 6);
        };
        jump.Ended = (_, how) => { if (how == LinkMoveEnd.Landed) Dust(8); };

        var high = ctx.AddMove("jumplong");
        high.Started = m => m.Rise = 4.5;
        high.Moving = m => m.Steer(2);

        var roll = ctx.AddMove("roll");
        roll.Started = m => { m.Steer(3, always: true); m.Untouchable = true; Dust(5); };
        roll.Moving = m =>
        {
            Game.Link.Facing = (Facing)(new[] { 0, 3, 1, 2 }[m.Frame / 3 % 4]);
            (m.Pose, m.PoseStep) = (BodyPose.Lifting, 1);
            if (m.Frame % 4 == 0) Dust(1);
            if (m.Frame == 20) m.End();
        };
        var faced = Facing.Down;
        roll.CanStart = () => { faced = Game.Link.Facing; return true; };
        roll.Ended = (_, _) => Game.Link.Facing = faced;

        var climb = ctx.AddMove("climb");
        (climb.Hovers, climb.Over) = (true, LinkOver.Walls);
        int top = 0;
        climb.CanStart = () => (top = TopOfWall()) != 0;
        climb.Moving = m =>
        {
            m.SpeedY = -0.75;
            (m.Pose, m.PoseStep) = (BodyPose.ClimbingUp, m.Frame / 8);
            if (Game.Link.Y <= top) m.End();
        };

        var hover = ctx.AddMove("hover");
        (hover.Hovers, hover.Over) = (true, LinkOver.Floors);
        hover.Moving = m => { m.Steer(1.5); if (m.Frame == 120) m.End(); };

        var through = ctx.AddMove("through");
        (through.Hovers, through.Over) = (true, LinkOver.Walls);
        through.Started = m => m.Steer(2, always: true);
        through.Moving = m => { if (m.Frame == 30) m.End(); };

        var throws = ctx.AddMove("throw");
        throws.Moving = m => { m.SpeedX = 1; if (m.Frame == 5) throw new InvalidOperationException("on purpose"); };

        var fast = ctx.AddMove("fast");
        fast.Moving = m => { m.Steer(LinkMove.MaxSpeed, always: true); if (m.Frame == 30) m.End(); };

        var random = new Random(20261228);
        var ends = new System.Collections.Generic.SortedDictionary<string, int>();
        (int way, int until, int inside, int still, int x, int y, int told) = (0, 0, 0, 0, 0, 0, 0);
        var all = new[] { jump, high, roll, climb, hover, through, throws, fast };
        foreach (var m in all)
        {
            var ended = m.Ended;
            m.Ended = (move, how) => { ended?.Invoke(move, how); ends[$"{move.Id} {how}"] = ends.TryGetValue($"{move.Id} {how}", out int n) ? n + 1 : 1;
                if (script.Contains("monkey") && how is LinkMoveEnd.Done or LinkMoveEnd.Landed or LinkMoveEnd.Interrupted && Triforge.ZeldaGame.LinkMoving.Under() == Triforge.ZeldaGame.LinkMoving.Kind.Wall)
                    ctx.Log($"moves: {s_frame} {move.Id} {how} INSIDE a wall at {Where}, speed {move.SpeedX:0.0} {move.SpeedY:0.0}, on {On(0, 8)} {On(15, 8)} {On(0, 23)} {On(15, 23)}");
                if (tells || !script.Contains("monkey")) ctx.Log($"moves: {s_frame} {move.Id} {how} after {move.Frame} at {Where} on {On(0, 8)} {On(15, 8)} {On(8, 16)} {On(0, 23)} {On(15, 23)}"); };
        }

        Game.Events.Input.Read.Subscribe(e =>
        {
            if (s_frame == 0 && !Game.World.IsPlaying) return;
            s_frame++;
            foreach (var (what, from, to) in steps)
            {
                if (s_frame < from || s_frame > to) continue;
                if (what == "foe") ctx.Log($"moves: {s_frame} foe {Game.Sprites[SpriteId.Octorok].Spawn(Game.Link.X, Game.Link.Y + 4)?.Slot}");
                else if (what.StartsWith("monkey")) Monkey(e, what == "monkey", s_frame == to);
                else if (what == "save") ProbeStates.Save();
                else if (what == "load") ProbeStates.Load();
                else if (Enum.TryParse<Buttons>(what, true, out var button)) e.Held |= button;
                else ctx.Log($"moves: {s_frame} {what} {(all.First(m => m.Id == what).Start() ? "starts" : "refused")} at {Where}");
            }
        });
        bool looks = Game.Launch.Get("PMOVESFIND") != null;
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (looks && s_frame > 30) { looks = false; Find(ctx); }
            if (tells && Game.Link.CurrentMove is { } m)
                ctx.Log($"moves: {s_frame} {m.Id} {m.Frame} at {Where} blocked {m.IsBlockedX} {m.IsBlockedY}");
        });

        void Monkey(InputArgs e, bool moves, bool last)
        {
            if (s_frame >= until)
                (way, until) = (random.Next(8), s_frame + random.Next(10, 60));
            e.Held |= way switch { 0 => Buttons.Up, 1 => Buttons.Down, 2 => Buttons.Left, 3 => Buttons.Right, 4 => Buttons.Up | Buttons.Left, 5 => Buttons.Up | Buttons.Right, 6 => Buttons.Down | Buttons.Left, _ => Buttons.Down | Buttons.Right };
            if (moves && Game.Link.CurrentMove == null && random.Next(20) == 0)
                new[] { jump, high, roll, hover, fast }[random.Next(5)].Start();
            bool free = Game.World.IsPlaying && Game.Link.CurrentMove == null && Game.Link.State == LinkState.Ground;
            bool wall = free && Triforge.ZeldaGame.LinkMoving.Under() == Triforge.ZeldaGame.LinkMoving.Kind.Wall;
            inside = wall ? inside + 1 : 0;
            if (inside == 8)
                ctx.Log($"moves: {s_frame} INSIDE a wall at {Where} on {On(0, 8)} {On(15, 8)} {On(0, 23)} {On(15, 23)}");
            if (Math.Abs(Game.Link.X - x) + Math.Abs(Game.Link.Y - y) > 24)
                (x, y, still) = (Game.Link.X, Game.Link.Y, 0);
            else if (++still == 900)
                ctx.Log($"moves: {s_frame} STUCK at {Where} on {On(0, 8)} {On(15, 8)} {On(0, 23)} {On(15, 23)}, playing {Game.World.IsPlaying}");
            if (s_frame - told >= 600 || last)
            {
                told = s_frame;
                ctx.Log($"moves: {s_frame} monkey at {Where} in {(Game.World.IsIndoors ? $"room {Game.World.Room}" : $"area {Game.World.Area}")}: {string.Join(", ", ends.Select(p => $"{p.Key} {p.Value}"))}");
            }
        }

        void Dust(int n) { (dust.X, dust.Y) = (Game.Link.X + 8, Game.Link.Y + 21); dust.Emit(n); }
    }

    // Gaps of water or pits he could jump, and walls with ground above and below.
    private static void Find(ModContext ctx)
    {
        int x0 = Game.World.IsIndoors ? Game.Link.X & ~511 : Game.Link.X & ~1023, y0 = Game.World.IsIndoors ? Game.Link.Y & ~511 : Game.Link.Y & ~1023, size = Game.World.IsIndoors ? 512 : 1024;
        for (int y = y0; y < y0 + size - 24; y += 16)
            for (int x = x0; x < x0 + size - 16; x += 8)
            {
                if (!Game.Link.CanStandAt(x, y) || !Game.Link.CanStandAt(x - 8, y)) continue;
                for (int far = 24; far <= 56; far += 8)
                    if (Enumerable.Range(1, far / 8 - 1).All(i => Game.World.Tiles.BehaviorAt(x + 8 + i * 8, y + 16) is TileBehavior.DeepWater or TileBehavior.Pit) && Game.Link.CanStandAt(x + far + 8, y) && Game.Link.CanStandAt(x + far + 24, y))
                        ctx.Log($"moves: gap at {x}, {y}, {far} wide, {Game.World.Tiles.BehaviorAt(x + 24, y + 16)}");
                if (!Game.Link.CanStandAt(x, y - 8) && !Game.Link.CanStandAt(x, y - 24) && Game.Link.CanStandAt(x, y + 24))
                    for (int up = 32; up <= 72; up += 8)
                        if (Game.Link.CanStandAt(x, y - up))
                        {
                            if (Game.Link.CanStandAt(x, y - up - 16)) ctx.Log($"moves: wall at {x}, {y}, {up} high");
                            break;
                        }
            }
    }

    private static string On(int dx, int dy) => $"{Game.World.Tiles.BehaviorAt(Game.Link.X + dx, Game.Link.Y + dy)}";

    private static string Where => $"{Game.Link.X}, {Game.Link.Y}, {Game.Link.Z}, {Game.Link.State}";

    // Where he would stand over the wall he faces: the first ground past it, up to 12 tiles away (0: no wall, or none).
    private static int TopOfWall()
    {
        int x = Game.Link.X, y = Game.Link.Y;
        if (Game.Link.Facing != Facing.Up || Game.Link.CanStandAt(x, y - 4))
            return 0;
        for (int up = 8; up <= 96; up++)
            if (Game.Link.CanStandAt(x, y - up))
                return y - up;
        return 0;
    }
}
