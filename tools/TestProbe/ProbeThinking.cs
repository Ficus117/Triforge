using Triforge.Api;

namespace Probe;

/// <summary>
/// PTHINK=what[,what...]: creatures that find their way, think in groups and fight each other (docs/wiki/Enemies-That-Think.md), put
/// around Link at the first frame of play; PENEMIES=1 with it. PTHINKLOG=N: where each one is every N frames.
///   hunt      a soldier goes to Link by a way around the walls
///   squad     five soldiers and an archer: the guide's strategies
///   march     five soldiers in a wedge, to Link
///   patrol    four soldiers in a column, there and back beside Link
///   feud      three soldiers and three Octoroks hate each other
///   guards    three lookouts who know nothing before they see him
///   body      a Moblin with a body of 32 x 40
///   kind      the squad given to the whole kind of the blue soldiers (their invisible scouts must stay out of it), three Octoroks they hate
///             far off: nothing may hurt them before a soldier is there
/// PTHINKAT=dx:dy: how far from Link the first one is (pixels; 96:0). PTHINKSAVE=N,M: a state kept at frame N, loaded at frame M.
/// PTHINKWAIT=N: put there after N frames of play (30; indoors 100, once Link is in the room asked).
/// </summary>
internal static class ProbeThinking
{
    private static readonly List<Sprite> s_all = new();
    private static int s_frames;

    public static void Start(ModContext ctx)
    {
        if (Game.Launch.Get("PTHINK") is not { } what)
            return;
        int frame = 0, every = int.TryParse(Game.Launch.Get("PTHINKLOG"), out int n) ? n : 60;
        var at = (Game.Launch.Get("PTHINKAT") ?? "96:0").Split(':').Select(int.Parse).ToArray();
        var save = (Game.Launch.Get("PTHINKSAVE") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
        int wait = int.TryParse(Game.Launch.Get("PTHINKWAIT"), out int w) ? w : 30;
        ctx.Log($"think: {what}");
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (!Game.World.IsPlaying)
                return;
            if (wait > 0 && --wait == 0)
                foreach (string one in what.Split(','))
                    Put(ctx, one, Game.Link.X + at[0], Game.Link.Y + at[1]);
            if (wait > 0)
                return;
            frame++;
            if (save.Length == 2 && frame == save[0]) ProbeStates.Save();
            if (save.Length == 2 && frame == save[1]) ProbeStates.Load();
            if (frame % every == 0)
                Tell(ctx, frame);
        });
    }

    private static void Tell(ModContext ctx, int frame)
    {
        string link = $"{Game.Link.X},{Game.Link.Y}";
        var there = Game.Actors.Sprites.Where(s => s.IsAlive).ToList();
        ctx.Log($"think: {frame} Link {link} life {Game.Link.Health} | " + string.Join(" ", there.Select(s => $"{s.Slot}:{s.Type.Name.Replace(" ", "")}@{s.X - Game.Link.X},{s.Y - Game.Link.Y}/h{s.Health}{(s.IsShot ? "*" : "")}")));
    }

    private static void Put(ModContext ctx, string what, int x, int y)
    {
        void One(EnemyId kind, int dx, int dy, IBehavior behavior = null)
        {
            var sprite = Game.Enemies[kind].Spawn(x + dx, y + dy, s => { if (behavior != null) s.Behavior = behavior; });
            if (sprite != null) s_all.Add(sprite);
            ctx.Log($"think: {kind} at {x + dx},{y + dy}: {(sprite == null ? "no room" : $"slot {sprite.Slot}, stands {sprite.CanStandAt(x + dx, y + dy)}")}");
        }
        switch (what)
        {
            case "hunt":
                One(EnemyId.GreenSwordSoldier, 0, 0, Behaviors.Hunt(16));
                var way = s_all[^1].FindWay(Game.Link.X, Game.Link.Y);
                ctx.Log($"think: the way {way.Length} long, arrives {way.Arrives}, corners {string.Join(" ", way.Points.Select(c => $"{c.X - Game.Link.X},{c.Y - Game.Link.Y}"))}");
                break;
            case "squad":
                var arrows = Behaviors.ShootAhead(Game.Projectiles[ProjectileId.Arrow], every: 70, speed: 40, range: 220);
                var squad = new Squad(
                    Tactics.Retreat(20).When(me => me.HealthLeft < 0.3),
                    Tactics.KeepBack(96, 128, 16, arrows).When(me => me.Can(Abilities.Shoots)),
                    Tactics.Rush(20).Most(1).For(60, 180).Rest(120),
                    Tactics.Flank(18).Most(2),
                    Tactics.Surround(14, 56));
                for (int i = 0; i < 5; i++) One(EnemyId.BlueSwordSoldier, i % 3 * 20, i / 3 * 24, squad);
                One(EnemyId.BlueArcher, 40, 24, squad);
                break;
            case "march":
                var wedge = new Squad(Tactics.March(Formation.Wedge(), 16, stopAt: 48));
                for (int i = 0; i < 5; i++) One(EnemyId.BlueSwordSoldier, i % 3 * 20, i / 3 * 24, wedge);
                break;
            case "patrol":
                var column = new Squad(Tactics.March(Formation.Column(), 12, (x, y), (x + 96, y), (x + 96, y + 48)));
                for (int i = 0; i < 4; i++) One(EnemyId.GreenSwordSoldier, i % 2 * 20, i / 2 * 24, column);
                break;
            case "feud":
                Game.Feuds.Between(new[] { EnemyId.BlueSwordSoldier }, new[] { EnemyId.Octorok });
                var fight = new Squad(Tactics.Rush(18));
                for (int i = 0; i < 3; i++) One(EnemyId.BlueSwordSoldier, 0, i * 24, fight);
                for (int i = 0; i < 3; i++) One(EnemyId.Octorok, 72, i * 24, fight);
                break;
            case "guards":
                var guards = new Squad(Tactics.Surround(18, 48))
                {
                    Sight = 120, CallRange = 200, AlertFor = 300, Callers = me => me.Is(EnemyId.BlueSwordSoldier), Idle = Behaviors.Watch(40),
                };
                guards.Alerted += me => ctx.Log($"think: slot {me.Sprite.Slot} knows{(me.CalledBy == null ? "" : $", called by {me.CalledBy.Sprite.Slot}")}");
                One(EnemyId.BlueSwordSoldier, 0, 0, guards);
                One(EnemyId.GreenSwordSoldier, 40, 0, guards);
                One(EnemyId.GreenSwordSoldier, 0, 40, guards);
                break;
            case "kind":
                Game.Feuds.Between(new[] { EnemyId.BlueSwordSoldier }, new[] { EnemyId.Octorok });
                var all = new Squad(Tactics.Surround(14, 56));
                Game.Enemies[EnemyId.BlueSwordSoldier].Behavior = all;
                for (int i = 0; i < 3; i++) One(EnemyId.BlueSwordSoldier, i * 20, 0);
                for (int i = 0; i < 3; i++) One(EnemyId.Octorok, i * 20, 90, Behaviors.Still());
                Game.Events.Sprites.Damaged.Subscribe(e => ctx.Log($"think: {e.Sprite.Type.Name} hurt, health {e.Sprite.Health}, box {e.Sprite.HitBox}; near it: " +
                    string.Join(" ", Game.Actors.Sprites.Where(s => s.Slot != e.Sprite.Slot && s.DistanceTo(e.Sprite) < 48).Select(s => $"{s.Type.Name}{(s.IsShot ? "*" : "")} {s.HitBox}"))));
                Game.Events.Frame.Ended.Subscribe(_ =>
                {
                    if (++s_frames % 120 == 0)
                        ctx.Log($"think: {all.Members.Count} members, {Game.Actors.Enemies.OfType(SpriteId.BlueSwordSoldier).Count()} soldiers of {Game.Actors.Sprites.OfType(SpriteId.BlueSwordSoldier).Count()} sprites of their type");
                });
                break;
            case "body":
                Game.Enemies[EnemyId.Moblin].Body = new Box(-8, -24, 32, 40);
                One(EnemyId.Moblin, 0, 0, Behaviors.Hunt(12));
                ctx.Log($"think: its body {s_all[^1].HitBox.X - s_all[^1].X},{s_all[^1].HitBox.Y - s_all[^1].Y} {s_all[^1].HitBox.Width}x{s_all[^1].HitBox.Height}");
                break;
        }
    }
}
