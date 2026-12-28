# The world

`Game.World` ([WorldRegistry](WorldRegistry)) is the place Link is in, and every place there is: the dungeon rooms,
the overworld's areas, the entrances, the dungeons, and the worlds mods add.

## Where Link is

```csharp
var world = Game.World;
if (world.IsPlaying)
{
    string where = world.IsIndoors ? $"room {world.Room}" : $"area {world.Area}";
    context.Log($"{world.Name}: {where}, dark world: {world.IsDarkWorld}");
}
Game.Events.World.RoomEntered.Subscribe(e => context.Log($"entered {e.Room.Name}"));
Game.Events.World.AreaEntered.Subscribe(e => context.Log($"entered {e.Area.Name}"));
Game.Events.World.DungeonEntered.Subscribe(e => context.Log($"in {e.Dungeon.Name}"));
```

`IsPlaying` is true while Link walks around: not on the title screen, not in a menu. Most mods check it before
drawing or changing things each frame.

## Rooms

Every room of the game has a name ([RoomId](RoomId)) and can be read and changed: its objects, doors, sprites, chests, pots, its look. A change shows
the next time the room loads.

```csharp
var house = Game.World.Rooms[RoomId.LinksHouse];
context.Log($"{house.Name}: {house.Sprites.Count} sprites, {house.Chests.Count} chests");

house.Change(room =>
{
    room.Sprites.Add(new RoomSprite(SpriteId.Cucco, 18, 20));       // a hen in Link's house
    room.Tag1 = RoomTag.ClearRoomToOpen;
});
house.Reset();                                                       // the game's room again
```

[RoomDefinition](RoomDefinition) is what a room is made of. Its content is made with constructors:
`new RoomObject(...)`, `new RoomDoor(...)`, `new RoomSprite(...)`, `new RoomChest(...)`, `new RoomSecret(...)`. The
catalogue of room objects is `docs/MODDING-ROOM-OBJECTS.md` in the repository.

### New rooms

Rooms come in banks, each a grid 16 rooms wide and 16 high. A mod takes a bank for its rooms (2 to 15, or 17 to
127) and asks for their ids with `NewId`: the same bank at every run, since the game file keeps what Link did in a
room by its id. The room right of one is `id + 1`, the room below `id + 16`.

```csharp
var cave = Game.World.Rooms.NewId(bank: 34);                 // the first room of bank 34
var plain = Game.World.Rooms[RoomId.KakarikoElderHouseWest].Definition;   // the look of a plain room of the game

var room = new RoomDefinition();
room.CopyLookFrom(plain);
room.Layout = RoomLayout.OneRoom;
room.Floor1 = 1;
room.Floor2 = 14;
room.Doors[2].Add(new RoomDoor(Facing.Down, 7, RoomDoorType.Normal));
room.Doors[2].Add(new RoomDoor(Facing.Down, 7, RoomDoorType.ExitToOverworld));
room.Objects[2].Add(RoomObject.Chest(31, 30));
room.Chests.Add(new RoomChest(ReceiptId.OneHundredRupees));
room.Sprites.Add(new RoomSprite(SpriteId.Stalfos, 12, 10));
Game.World.Rooms[cave].Set(room);
```

A room is 512 x 512 pixels. A bigger one joins several, played as one: `Game.World.Rooms.SetBigRoom`. Link walks from one to the next
with no transition, and each keeps what is its own: its keys, its doors, its switches, the enemies beaten there. `Game.World.Room` is the
one he is in, and `Game.Events.World.RoomChanged` tells each time he walks into another. A room that opens once cleared waits for the enemies of all of
them.

A room may be defined, or changed, at any time: the next time Link enters it, he finds it as it was last given. Its blocks and its lamps are
followed even while he is in the dungeon. For a room made again at each visit, `ForgetState` first: its chests are shut again, its
enemies back.

### One of the game's rooms, made again

A mod's room may be one of the game's: drawn another way, put elsewhere, joined with others. `StandsFor` says which one:

```csharp
var game = Game.World.Rooms[RoomId.KakarikoTavernAndInn];
var mine = Game.World.Rooms[Game.World.Rooms.NewId(bank: 34)];
mine.Set(game.Original);                    // to change as you like: walls, floor, neighbors
mine.StandsFor = game.Id;
```

Its chests are then the game's: opened in one, open in the other. The same goes for its keys, its doors, its pots, the enemies beaten there and the boss. `Game.World.Room`,
the events and the items' sources name the game's room, so a randomizer or a tracker works in it with nothing to change. `Game.World.LoadedRoom` is the mod's.
Keep its chests, its sprites and its first four doors in the order of the game's room.

## Hidden traps

Falling floors, Wallmasters, cannon balls, Stalfos that rise around Link: the game keeps eight places for them, `Game.World.Traps`.

```csharp
// no Wallmaster, and an ambush in the middle of Eastern Palace's first room
Game.Events.World.RoomEntered.Subscribe(e =>
{
    foreach (var trap in Game.World.Traps.Where(t => t.Kind == TrapKind.Wallmasters))
        trap.Remove();
});
Game.World.Rooms[RoomId.EasternPalace1FEntrance].Change(d => d.Sprites.Add(RoomSprite.OfTrap(TrapKind.StalfosAmbush, 15, 12)));
```

## Entrances and exits

An entrance is a way into a room; an overworld door is a tile that takes it. An exit is where Link comes out.

```csharp
// into the new room by a door on Link's house area, and out again in front of it
var cave = Game.World.Rooms.NewId(bank: 34);
var entrance = Game.World.Entrances.Add(cave, 15, 26, music: MusicTrack.Cave);
Game.World.Entrances.AddOverworldDoor(AreaId.LinksHouse, 8, 22, entrance);
Game.World.Rooms[cave].Exit = Game.World.Exits.Add(AreaId.LinksHouse, 8, 24);

// a door of the game leading somewhere else
Game.World.Entrances[EntranceId.LinksHouseIntro].Room = RoomId.SahasrahlasHouse;
```

`AddLike` makes an entrance as an existing one (its music, its dungeon), into another room.

## The overworld

An area's tiles are 16 x 16 pixels; the game draws a changed tile and handles its collisions as its own.

```csharp
var area = Game.World.Areas[AreaId.LinksHouse];
area.SetTile(20, 30, OverworldTile.Grass);
area.AddSprite(24, 30, SpriteId.Cucco);
area.SetMusic(MusicTrack.Kakariko);
context.Log($"{area.Name}: {area.Biome}, large: {area.IsLarge}");
area.ResetTile(20, 30);
```

A mod's own picture can be a tile too, with what the tile does:

```csharp
var plank = context.LoadImage("Content/plank.png", 16, 16);
Game.World.Areas[AreaId.LinksHouse].SetPicture(22, 30, plank, behavior: TileBehavior.Floor);
```

### Tiles of another area

Each area shows the tiles with its own graphics and colors: the hedges, the signs and the houses of a village are something else in the
mountains. A tile can keep the look another area gives it, its water moving. Kakariko's weathervane in front of the castle:

```csharp
var castle = Game.World.Areas[AreaId.HyruleCastle];
var village = Game.World.Areas[AreaId.Kakariko];
for (int y = 0; y < 4; y++)
    for (int x = 0; x < 3; x++)
        castle.SetTile(18 + x, 27 + y, village.OriginalTile(31 + x, 24 + y), AreaId.Kakariko);
```

What Link meets there is the tile's own, as anywhere. `Game.World.Tiles.SetLook` gives a look to tiles that are there already, in the
game's world or in a mod's, and `null` takes it back.

`Game.World.Tiles.BehaviorAt(x, y)` says what the tile at a world pixel does, the game's or a mod's, and `ShownAt(x, y)` what it shows.
`Game.World.Tiles.Recolor` gives the game's own tiles other colors: see [Graphics](Graphics#the-scenery-in-other-colors).

## Breaking grass, bushes and pots

A mod's attack breaks them as Link's sword does, at a place or everywhere a box touches (world pixels):

```csharp
if (Game.World.Break(Game.Link.X + 8, Game.Link.Y - 8) == Terrain.Bush)      // null: nothing to break there
    context.Log("one bush less");

int broken = Game.World.Break(new Box(Game.Link.X - 24, Game.Link.Y - 16, 64, 64));    // a blast around Link
```

The pieces fly, the sound plays and what was hidden there comes out: rupees, hearts, a hole, a switch.

- An actor breaks what its own body touches with `actor.BreakTerrain()`, called each frame: see
  [a shot of your own](New-Enemies-and-Bosses).
- `Game.World.BreakableAt(x, y)` only looks.
- `rocks: true` breaks the small rocks too, which the game leaves to the gloves.
- In a room with two floors, `floor` is the attack's: 0 the upper one, 1 the lower. Left out, it is Link's.
- A frame breaks ten bushes or seven pots at most, so a wide blast is called for a few frames in a row.
- `Game.Events.World.TerrainBroken` tells what breaks and where, whoever breaks it.

## Dungeons

```csharp
var palace = Game.World.Dungeons[DungeonId.EasternPalace];
palace.HasBigKey = true;
palace.HasMap = true;
context.Log($"{palace.Name}: {palace.Keys} keys, prize {palace.Prize}");
```

Once its boss is beaten, a dungeon can leave any item at all instead of its pendant or its crystal:

```csharp
bool taken = false;    // (kept in your mod's own data of the game file)
Game.World.Dungeons[DungeonId.EasternPalace].OwnPrize =
    new OwnPrize(ReceiptId.Hookshot, () => taken) { Touched = () => taken = true };
```

The item falls where the prize does. Link lifts it with the fanfare, the dungeon counts as finished, and he walks out as usual.
`Picture` shows another image for it. `null` gives the dungeon its own prize back.

A dungeon of a mod's own is made with `context.CreateDungeon`: its name, its rooms by floor, its boss room.

```csharp
var hollow = context.CreateDungeon("Hollow");
hollow.Name = "The Hollow";
var bossRoom = Game.World.Rooms.NewId(bank: 34);
hollow.AddRoom(bossRoom + 16, floor: -1);
hollow.AddRoom(bossRoom, floor: -1);
hollow.BossRoom = bossRoom;
```

`Map` ([DungeonMap](DungeonMap)) is a dungeon's map as objects, the game's and a mod's alike: its floors from the highest, the
rooms on each with their column, their row and the quarters of a room they have, what Link has seen of them, and the boss's room.
A map of a mod's own is drawn from it, and nothing has to be read in the game's tables.

```csharp
var map = Game.World.Dungeons[DungeonId.EasternPalace].Map;
foreach (var floor in map.Floors)
    foreach (var room in floor.Rooms)
        context.Log($"{floor.Name}, column {room.Column}, row {room.Row}: {room.Id}, seen {room.Seen}, has {room.Quarters}");
context.Log($"the boss is in {map.BossRoom}, beaten: {map.IsBossBeaten}");
```

- `Map.Find(roomId)` is the place that shows a room: three small rooms of the game are shown by the room next to them.
- `Shown` is what the game's own map would show now: what was seen, and all of it once the dungeon's map is found.
- `floor.Picture()` is the floor as the game draws it, 80 x 80 pixels. The game has none for a mod's dungeon.

## Worlds of your own

A [ModWorld](ModWorld) is a whole overworld of the mod's: a grid of 8 x 8 cells of 512 pixels, laid out as the
Light World. Each area starts as a copy of an area of the game, then is changed.

```csharp
var meadow = context.CreateWorld("Meadow");
meadow.Name = "Meadow";
WorldCell cell = AreaId.LinksHouse;                      // its place in the grid: the house area's
meadow.CopyArea(cell, AreaId.LinksHouse);
meadow.SetMusic(cell, MusicTrack.LightWorld);
meadow.SetTiles(cell, 8, 21, new int[,] { { 0x0DD, 0x0DD }, { 0x0DF, 0x0E0 } });

// every new game file begins there
Game.Story.NewFile.StartOutdoors(meadow, cell, 10, 25);
```

Doors and exits of a mod's world are added on the world itself (`meadow.AddDoor`, `meadow.AddExit`). The flute, the
mirror and the whirlpools lead back to the game's world. `Game.World.ModWorld` is the mod's world Link is in, or
null in the game's own.

## Time, weather, biomes

`Game.Time` (the hour, the days, the seasons, the moon, the night) and `Game.Weather` are shared by all mods. One
mod drives them, the others read them; with no such mod it is 8:00 on the first day of spring under a clear sky.

```csharp
Game.Events.Time.HourChanged.Subscribe(e => context.Log($"{(int)Game.Time.Hour}:00, night: {Game.Time.IsNight}"));
Game.Events.Weather.Changed.Subscribe(e => context.Log($"{e.Previous} -> {e.Current}"));
if (Game.World.Biome == Biome.Forest && Game.Weather.Here == WeatherKind.Rain)
    context.Log("rain in the woods");
```

## Good to know

- Rooms and areas changed show the next time the place loads.
- In a room: 16 pots, blocks and torches at most, together.
- A world bigger than 8 x 8 cells is several worlds joined by their edges.
- Lights of the world are in [Graphics](Graphics); the story's starting points in
  [Story and cutscenes](Story-and-Cutscenes).
