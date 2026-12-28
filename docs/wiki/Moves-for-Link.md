# New moves for Link

A mod can give Link a move of its own: a jump, a roll, a climb, a glide, hover boots. The mod says when it starts, how fast he goes, how high
he is and which pose he is in. The game goes on doing the rest: walls stop him, a pit takes him when he comes down over it, in water he swims,
an enemy hurts him, the camera follows him, the next area comes.

## A jump

```csharp
using Microsoft.Xna.Framework.Input;

public override void Load(ModContext context)
{
    var jump = context.AddMove("jump");
    jump.Control = context.AddControl("jump", "Jump", "Link jumps.", ControlInput.OfKey(Keys.Space), ControlInput.OfController("R3"));
    jump.Started = m => m.Rise = 2.5;
    jump.Moving = m =>
    {
        m.Steer(1.75);                                    // the way the player holds, pixels a frame (his walk: 1.5)
        (m.Pose, m.PoseStep) = (BodyPose.Walking, 2);
    };
    jump.Ended = (m, how) => { if (how == LinkMoveEnd.Landed) Game.Sound.PlayEffect(SoundEffect.Land); };
}
```

`Rise` is how fast he goes up; each frame `Gravity` (0.15) is taken from it, and he is over the ground until he comes back to it: here 33 frames,
21 pixels high, 58 pixels far. `EndsOnLanding = false` lets the move go on after that (a second bounce, a slide).

## When it starts

With its `Control`, when the player presses it, or with `Start()` (an item used, an event); `Start()` answers false when he can't now. He must be on
his feet with his hands free: not swimming, falling, hurt, carrying, in a doorway, asleep or a rabbit. Then `CanStart` is asked, for an item to own or
magic to have. One move at a time.

`WhileDashing = true` lets it start while he runs with the boots too, and `FromDash` tells: a longer jump. His run ends there.

## While it lasts

`Moving` is called once a game frame, before he goes: set what you want changed, the speeds stay as they are.

| | |
|---|---|
| `SpeedX`, `SpeedY` | pixels a frame, up to 7.5 |
| `Steer(speed)` | sets both the way the player holds, and has him face it; `always: true`: the way he faces when nothing is held |
| `Height`, `Rise`, `Gravity` | his height, and what changes it; set `Rise` to a small number below 0 on each frame to glide |
| `Pose`, `PoseStep` | the body pose; a growing step plays it |
| `Untouchable` | enemies, shots and traps go through him |
| `IsBlockedX`, `IsBlockedY` | a wall stopped him with the last frame |
| `Frame` | how many frames it has run: 0 the first time |

`End()` ends it. His sword and items wait until then.

## What he goes over

On the ground he is taken by pits, water, doors and ledges as when he walks. In the air he goes over what `Over` says, and with `Hovers = true` on the
ground too:

| `LinkOver` | |
|---|---|
| `Floors` (at first) | pits, water, spikes, ice, belts, warps |
| `Ledges` | the edges of the high ground |
| `Walls` | everything: the mod says where he may go |

With `Walls`, ask `Game.Link.CanStandAt(x, y)` where he could stand before he goes. A move that ends inside a wall puts him back where it started.

```csharp
// a climb: from the wall he faces up to the first floor above it, 12 tiles at the most
int top = 0;
var climb = context.AddMove("climb");
(climb.Hovers, climb.Over) = (true, LinkOver.Walls);
climb.CanStart = () =>
{
    int x = Game.Link.X, y = Game.Link.Y;
    if (Game.Link.Facing != Facing.Up || Game.Link.CanStandAt(x, y - 4)) return false;
    for (int up = 8; up <= 96; up++)
        if (Game.Link.CanStandAt(x, y - up)) { top = y - up; return true; }
    return false;
};
climb.Moving = m =>
{
    (m.SpeedY, m.Pose, m.PoseStep) = (-0.75, BodyPose.ClimbingUp, m.Frame / 8);
    if (Game.Link.Y <= top) m.End();
};
```

## How it ends

`Ended` is told how:

| `LinkMoveEnd` | |
|---|---|
| `Done` | the mod called `End()` |
| `Landed` | he came down on his feet |
| `Water`, `Pit` | he came down there: he swims, he falls |
| `Hurt` | something hurt him: he is thrown back as always |
| `Interrupted` | the game took him: a door, the next area, a ledge he hops from |

Put back there what the move changed besides itself (`Game.Link.IsHidden`, a sound).

## Good to know

- `Game.Link.CurrentMove` is the move that has him, or null. `Game.Link.State` is `Ground` during it.
- A picture of your own in place of his: `Game.Link.IsHidden` and `Game.Graphics.DrawWorld` ([Graphics](Graphics#see-through-turned-resized)). `Game.Link.Picture()` is
  Link as he is drawn, which can be turned for a roll.
- A state saved in the middle of a move goes on with it when loaded, or without the mod with Link on the ground.
- Use the game's random numbers and frames only, not the clock: replays play the moves again.
- A function that throws ends the move and is written in `mods.log`.

See also: [LinkMove](LinkMove), [PlayerCharacter](PlayerCharacter), [Graphics](Graphics), [Items and the game file](Items-and-the-Game-File).
