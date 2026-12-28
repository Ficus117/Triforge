# Enemies that think

Any creature, one of the game's, a boss or a mod's own, can find its way around walls, work with others, keep a formation, shoot
where its target is going, and fight other creatures. Everything here is a [behavior](Writing-Behaviors): it goes on a kind
(`Game.Enemies[...]`), on one sprite, or on a [type of your own](New-Enemies-and-Bosses).

## Around walls

```csharp
Game.Enemies[EnemyId.Stalfos].Behavior = Behaviors.Hunt(16);    // to Link, by a way around walls, pits and water
```

In a behavior or a type of your own, call `WalkTo` each frame, to a creature or a place (`WalkTo(x, y, 14)`), and with `avoid` out of the places you say:

```csharp
Game.Enemies[EnemyId.Octorok].Behavior = Behavior.From(a =>
{
    var sprite = (Sprite)a;
    sprite.RunOriginal(move: false);                            // the game's look and attacks, on our way
    sprite.WalkTo(Game.Link, 14);                               // a step on its way, facing where it goes
});
```

`WalkTo` tells how it gets on (`WalkState`): `Walking`, `Arrived`, or `NoWay` (it goes as near as it can). `SteerTo` only sets its
speed. `sprite.FindWay(x, y)` and `Game.World.FindWay(...)` give the way without going, its corners and its length; a long search
takes a moment, so not each frame for many sprites.

## A body of any size

```csharp
Game.Enemies[EnemyId.Moblin].Body = new Box(-8, -24, 32, 40);    // from its place (the top left of its 16 x 16 body)
```

Link's weapons, its touch and thrown things all go by it. It grows with `Scale`. A single sprite has its own `Body`, which comes first. A type of your own has `Body` too; walls still go by the
game's own points.

## A squad and its strategies

A [Squad](Squad) is one behavior for many. Each member takes the first strategy in the list that suits it and has room left:

```csharp
var arrows = Behaviors.ShootAhead(Game.Projectiles[ProjectileId.Arrow], every: 70, speed: 40, range: 220);
var squad = new Squad(
    Tactics.Retreat(20).When(me => me.HealthLeft < 0.3),
    Tactics.KeepBack(96, 128, 16, arrows).When(me => me.Can(Abilities.Shoots)),
    Tactics.Rush(20).Most(1).For(60, 180).Rest(120),      // one at a time goes in, and then rests
    Tactics.Flank(18).Most(2),                            // two go for his back
    Tactics.Surround(14, 56));                            // the others hold a ring around him
Game.Enemies[EnemyId.BlueSwordSoldier].Behavior = squad;
Game.Enemies[EnemyId.BlueArcher].Behavior = squad;
```

| Strategy | What it does |
|---|---|
| `Rush(speed)` | Goes straight at its target. |
| `Flank(speed)` | Goes around it, out of its reach, and strikes from behind. |
| `Surround(speed, distance, turn)` | Holds it in a ring with the others, evenly spread; the ring can turn. |
| `KeepBack(min, max, speed, shoot)` | Stays between two distances, where it sees it. |
| `Retreat(speed, until)` | Runs from it. |
| `Hide(speed, within)` | Goes where it is not seen, and waits. |
| `Guard(speed, whom)` | Stands between it and another: a boss, a magician. |
| `March(formation, speed, ...)` | Goes with the others in formation. |

Each one can be told `When` it suits, how many are at it at the same time (`Most`), for how long (`For`) and how long one rests from it
(`Rest`). `When` is told the [Fighter](Fighter): its kind (`Is`, `Type`), what its kind can do (`Can`, [Abilities](Abilities)), its
`HealthLeft`, its `Target` and `Distance`, `CanSeeTarget`, `SinceHurt`, and the `Others` near it with all the same about them.

Abilities are what the game's own code of a kind does; a mod may set them: `Game.Enemies[EnemyId.Ropa].Abilities = Abilities.Magic;`

### Your own strategies

From any behavior, from a function, or as a class:

```csharp
var original = Tactic.From(Behaviors.Original);                 // the game's own way, as one strategy among others
var stalk = Tactic.From(me => me.GoTo(me.Target, me.CanSeeTarget ? 8 : 20));
```

```csharp
// Comes nearer only while Link looks the other way
class Sneak : Tactic
{
    public override void Update(Fighter me)
    {
        if (Game.Link.FacingToward(me.Sprite) == Game.Link.Facing)
            me.Stand();
        else
            me.GoTo(me.Target, 20);
    }
}
```

A fighter's `Data<T>()` is the strategy's own data on it. `Leave()` says it is done. `GameLook` false leaves out the game's own code of the
sprite, which otherwise runs first, kept in place: its look, its attacks, its hurts.

`squad.Choose` replaces the rule of who takes which strategy, and `squad.ChooseTarget` whom each goes for:

```csharp
Tactic hide = Tactics.Hide(20), charge = Tactics.Rush(30), guard = Tactics.Surround(16, 60);
var squad = new Squad { Choose = me => me.Others.Count == 0 ? hide : me.Is(EnemyId.Moblin) ? charge : guard };
```

## Shots ahead of the target

`Behaviors.ShootAhead` aims where the target will be when the shot gets there. `skill` says how well: 1 right there, 0.5 half as far ahead, 0
where it is now. In a strategy: `me.Shoot(projectile, speed, skill)`, or `me.Ahead(speed)` for the place alone. Any creature can shoot
anything, whether the game had it shoot or not: `Game.Projectiles[ProjectileId.Arrow]`, `Shot.Fireball`, `Shot.Bone`, a type of your own,
or `new Shot(type, shot => ...)` with what you set on each one.

## Lookouts

With a `Sight`, members know nothing of their target until they see it (the way they face, not through walls), are hurt or are called:

```csharp
var guards = new Squad(Tactics.Surround(18, 48))
{
    Sight = 120, CallRange = 200, AlertFor = 300,
    Callers = me => me.Is(EnemyId.BlueSwordSoldier),            // left out: whoever sees him calls
    Idle = Behaviors.Watch(40),
};
guards.Alerted += me => me.Sprite.PlaySound(SoundEffect.HeavyPush);
guards.Alert(2048, 2200, 300);                                  // an alarm bell: all within 300 pixels know
```

## Formations

```csharp
var march = Tactics.March(Formation.Wedge(), 16, stopAt: 48);                       // to their target
var patrol = Tactics.March(Formation.Column(), 12, (512, 3700), (700, 3700));       // from place to place, and again
var arrowhead = new Formation((place, count) => (-12 * place, place % 2 == 0 ? 10 * place : -10 * place));
```

One leads and finds the way for all. The others keep their places from him, go in his steps one by one where the shape has no room (a gate,
a bridge), and form up again after it. When he falls, the next one leads. A place of a patrol he cannot get to is passed over after a second. Ready shapes: `Column`, `Line`, `Wedge`, `Block`, `Circle`.

## Creatures that hate each other

```csharp
Game.Feuds.Between(new[] { EnemyId.BlueSwordSoldier }, new[] { EnemyId.Octorok });  // kinds
Game.Feuds.Rule = (who, whom) => who.Health > whom.Health + 4 ? 2 : 0;               // any rule: the health a blow takes, 0 for none

void Quarrel(Sprite one, Sprite other) => Game.Feuds.Between(one, other);            // these two only, of the same kind or not
```

Foes hurt each other where they touch, and with what they shoot. A squad goes for its members' foes as for Link: `Hatred` says how much rather,
`ChooseTarget` decides it by your own rule. For creatures on Link's side:

```csharp
void Befriend(Sprite knight) => (knight.Harmless, knight.Untouchable, knight.IgnoresProjectiles) = (true, true, true);    // he and Link do not hurt each other
```

`sprite.HurtBy(amount, from)` hurts a sprite by any other cause, as the game does: it flashes, is pushed back and dies as it should.
`Maker` tells who shot a shot.

## Good to know

- Soldiers send something invisible ahead of them to look for Link, of the blue soldier's own type in the game's memory. It is no creature here: it keeps to the game's
  code, belongs to no squad, and is not among `Game.Actors.Enemies`.
- What a strategy keeps about a sprite, and feuds between two single sprites, are not kept in save states: after loading one, squads think
  afresh from where everyone stands.
- Members keep `Space` pixels apart as they walk (18); 0: they walk through one another. In a formation, its own places count instead.
- Many searches in one frame are spread over the next ones; a sprite keeps to the way it has until its turn.
