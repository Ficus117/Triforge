using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Triforge.Api;
using Triforge.ZeldaGame;

namespace Probe;

/// <summary>
/// The mods' big rooms (Game.World.Rooms.SetBigRoom), seen from inside.
/// <list type="bullet">
/// <item>PROBE=partram: every room of the game loaded on the side by the game's loader: the memory it fills that a part of a big room
/// does not keep for itself (address, how many rooms change it, how many different values)</item>
/// <item>PROBE=bigroom PBIGT=own (with PENEMIES=1 PSCRIPT="20-135:32"): each part's own flags. A 2 x 2 (0x1210 A, 0x1211 B, 0x1220 C,
/// 0x1221 D) entered from an ordinary room below C (0x1230) where the crystal pegs are turned over: a peg in every part (all four must
/// be the same way up), five keys (one in each part, one dropped by a rat of D killed from A), a heart piece in C, a statue pushed from
/// A onto B's switch, a block of Somaria made from A on B's other switch then made again elsewhere, a bomb left at B's weak wall that goes
/// off with Link in A, a star tile in A and in D. 'own' lines: each part's state bits, the ones saved, its shutter, statue's and
/// block's switches, star, keys counted, peg</item>
/// <item>PROBE=bigroom PBIGT=live (PSCRIPT="20-135:32"): blocks and lamps of rooms made while Link is in a dungeon. He comes into 0x1240 (a
/// block, a lamp); 0x1241, on its right, is made then (two blocks, two lamps, one lit), 0x1240 gets a second block; a lamp lit, a state
/// kept, 0x1241 made again with fewer, the state loaded, the room forgotten; then a room of the game with a block and a lamp of a mod
/// (004A by its entrance). 'live' lines: the lists, and the tiles' behavior where each should be (70 a block, c0 a lamp, 0 the floor)</item>
/// <item>PROBE=bigroom PBIGT=extra (PENEMIES=1 PSCRIPT="20-135:32", PALONE=1: the room alone, its sprites in the game's slots): what each thing
/// does to a rat held against it - a bumper, a statue, a pushed block, a block of Somaria, the fire rod's burst, a guard's bomb, a
/// boss's death; and a mod's own sprite in the same room, which only the blows may touch. 'extra' lines: the same in both runs</item>
/// <item>PROBE=bigroom PBIGT=seam (PENEMIES=1 PSCRIPT="20-135:32"): the floor past a seam: rupees on the ground of the right part taken with
/// Link in the left one, then a path of falling tiles (overlord 0C) from the left part into the right one. 'seam' lines: rupees counted,
/// each part's flags (bit 1000: its rupees taken), the tiles' behavior in both (60 a rupee, 20 a hole)</item>
/// <item>PROBE=bigroom PBIGT=floors (PENEMIES=1 PSCRIPT="20-135:32", PALONE=1: the room alone): sprites sorted by floor, Link put on a heart
/// piece of the other floor, he below then above ('floors' lines: the frame): the picture must be the same whether the pieces
/// are in the game's slots (the room alone) or in the extra ones (the second part of a big room)</item>
/// <item>PROBE=bigroom PBIGT=boss PBOSS=ROOM (hexa; PENEMIES=1 PSCRIPT="20-135:32", PALONE=1: the room alone, PBOSSRATS=N: rats of the
/// first part, 2): the sprites of one of the game's boss's rooms in the second part. Link goes to them, the boss fights a while, dies (its
/// parts first), its heart container is taken; then the room is entered again. 'boss' lines: its parts (slot:type, state, step, place),
/// the other sprites alive, the part's flags (bit 8000: beaten)</item>
/// </list>
/// </summary>
internal static class ProbeBigRoom
{
    public static void Start(ModContext ctx, string probe)
    {
        if (probe == "partram")
            PartRam(ctx);
    }

    private const int A = 0x1210, B = 0x1211, C = 0x1220, D = 0x1221, E = 0x1230, Above = 0x1201;

    public static int Own(ModContext ctx, Func<RoomDefinition> newPart, Action<int, int, int, string, int> go, Action<Buttons, int, string> hold,
                          Action<string, Action> act, Func<string> where)
    {
        var a = newPart(); var b = newPart(); var c = newPart(); var d = newPart(); var e = newPart(); var above = newPart();
        foreach (var part in new[] { a, b, c, d })
            part.Objects[0].Add(new RoomObject((RoomObjectId)0xb8, 8, 8, 0, 0));   // a peg
        a.Sprites.Add(new RoomSprite(SpriteId.SmallKey, 4, 20));
        a.Sprites.Add(new RoomSprite(SpriteId.MovingStatue, 30, 10));
        a.Objects[0].Add(new RoomObject(RoomSingleObject.StarTileOn, 58, 58));
        a.Tag1 = RoomTag.Holes3;
        b.Sprites.Add(new RoomSprite(SpriteId.SmallKey, 0, 14));
        for (int x = 0; x < 6; x += 2)
            for (int y = 20; y < 24; y += 2)
                b.Objects[0].Add(new RoomObject((RoomSpecialObject)0x50, x, y));   // the statue's switch (it stands 7 pixels low: two rows)
        b.Objects[0].Add(new RoomObject((RoomSpecialObject)0x50, 0, 40));   // the block's
        b.Tag2 = RoomTag.SwitchHoldToOpen;
        b.Doors[2].Add(new RoomDoor(Facing.Right, 7, RoomDoorType.Shutter));
        b.Doors[2].Add(new RoomDoor(Facing.Up, 0, RoomDoorType.Bombable));
        above.Doors[2].Add(new RoomDoor(Facing.Down, 6, RoomDoorType.Bombable));
        c.Sprites.Add(new RoomSprite(SpriteId.SmallKey, 10, 6));
        c.Sprites.Add(new RoomSprite(SpriteId.HeartPiece, 20, 6));
        c.Doors[2].Add(new RoomDoor(Facing.Down, 7, 0));
        d.Sprites.Add(new RoomSprite(SpriteId.SmallKey, 10, 6));
        d.Sprites.Add(new RoomSprite(SpriteId.Rat, 20, 10));
        d.Sprites.Add(RoomSprite.KeyDrop());
        d.Objects[0].Add(new RoomObject(RoomSingleObject.StarTileOn, 4, 4));
        d.Tag1 = RoomTag.Holes3;
        e.Doors[2].Add(new RoomDoor(Facing.Up, 1, 0));
        e.Doors[2].Add(new RoomDoor(Facing.Down, 7, 0));
        e.Doors[2].Add(new RoomDoor(Facing.Down, 7, RoomDoorType.ExitToOverworld));
        foreach (var (room, def) in new[] { (A, a), (B, b), (C, c), (D, d), (E, e), (Above, above) })
            Game.World.Rooms[(RoomId)room].Set(def);
        Game.World.Rooms.SetBigRoom((RoomId)A, 2, 2, true);

        int Part(int room, int adr) => DungBigRoom.PartRam(room, adr);
        int Word(int room, int adr) => Part(room, adr) < 0 ? -1 : Part(room, adr) | Part(room, adr + 1) << 8;
        void Log(string what)
        {
            ctx.Log($"own {what}: {where()} keys {Game.Memory.link_num_keys} hearts {Game.Memory.link_heart_pieces} barrier {Ram.orange_blue_barrier_state}");
            foreach (var (name, room) in new[] { ("A", A), ("B", B), ("C", C), ("D", D) })
                ctx.Log($"own   {name} bits {Word(room, 0x402):x4} saved {Ram.Get_save_dung_info(room):x4} dead {Ram.sprite_where_in_room[room]:x} down {Word(room, 0x468)} statue {Part(room, 0x642)} block {Part(room, 0x646)} star {Part(room, 0x4BC)} counted {Part(room, 0xB9B)} peg {Part(room, 0x12000 + 8 * 64 + 8):x} stairs {Word(room, 0x44A)}");
            var sprites = new List<string>();
            for (int k = 0; k < 16 + ExtSpriteSlots.Count; k++)
                if (Ram.sprite_state[k] != 0)
                    sprites.Add($"{k}:{Ram.sprite_type[k]:x}@{Triforge.ZeldaGame.Sprite.Sprite_GetX(k):x},{Triforge.ZeldaGame.Sprite.Sprite_GetY(k):x}/{Ram.sprite_die_action[k]}");
            ctx.Log("own   sprites " + string.Join(" ", sprites));
        }

        act("the pegs turned over", () =>
        {
            Ram.orange_blue_barrier_state = 1;
            Game.Items[ItemId.CaneOfSomaria].Give();
            Game.Items[ItemId.Bombs].Give();
            Game.Link.Bombs = 10;
            Game.Memory.link_magic_power = 0x80;
            Game.Memory.link_num_keys = 0;
        });
        go(E, 0x100, 0x60, "up to the door", 300);
        go(C, 0x100, 0x1a0, "through the door into C", 300);
        hold(Buttons.None, 20, "...");
        act("in", () =>
        {
            Log("entered (four pegs the same)");
            string Line(int room, Func<int, int> at) { var s = new List<string>(); for (int i = 0; i < 64; i++) s.Add($"{Word(room, 0x2000 + at(i) * 2):x4}/{Part(room, 0x12000 + at(i)):x2}"); return string.Join(" ", s); }
            foreach (var (name, room) in new[] { ("A", A), ("B", B), ("C", C), ("D", D) })
            {
                ctx.Log($"own   {name} column 40: {Line(room, i => i * 64 + 40)}");
                ctx.Log($"own   {name} row 40: {Line(room, i => 40 * 64 + i)}");
            }
        });
        go(C, 0x100, 0x68, "up in C", 300);
        go(C, 0xa8, 0x6a, "C's key", 300);
        hold(Buttons.None, 20, "...");
        act("key C", () => Log("C's key"));
        go(C, 0x148, 0x6a, "C's heart piece", 300);
        hold(Buttons.None, 160, "...");
        act("heart C", () => Log("C's heart piece"));
        go(A, 0x140, 0x148, "up into A", 300);
        go(A, 0x48, 0x14a, "A's key", 300);
        hold(Buttons.None, 20, "...");
        act("key A", () => Log("A's key"));
        go(A, 0x1c0, 0xec, "toward B's key", 400);
        go(A, 0x1fe, 0xec, "against B's key, in A", 60);
        hold(Buttons.None, 20, "...");
        act("key B", () => Log("B's key"));
        act("rat", () =>
        {
            for (int k = 16; k < 16 + ExtSpriteSlots.Count; k++)
                if (Ram.sprite_state[k] == 9 && Ram.sprite_type[k] == (byte)SpriteId.Rat)
                    Ram.sprite_state[k] = 6;   // dying, as a blow leaves it
            for (int k = 16; k < 16 + ExtSpriteSlots.Count; k++)
                if (Ram.sprite_type[k] == (byte)SpriteId.Rat && Ram.sprite_state[k] == 6)
                    Ram.sprite_delay_main[k] = 31;
        });
        hold(Buttons.None, 100, "D's rat dies while Link is in A");
        act("rat dead", () => Log("D's rat dead"));
        // the statue onto B's switch
        go(A, 0x1a0, 0xec, "back", 300);
        go(A, 0x1a0, 0xac, "left of the statue", 300);
        hold(Buttons.Right, 170, "push it into B");
        hold(Buttons.None, 30, "...");
        act("statue", () => Log("the statue on B's switch, Link in A"));
        go(A, 0x180, 0xac, "away", 300);
        go(A, 0x180, 0x143, "down", 300);
        act("cane", () => Game.Items[ItemId.CaneOfSomaria].Equip());
        go(A, 0x1f9, 0x143, "beside B's other switch", 300);
        hold(Buttons.Y, 4, "the cane");
        hold(Buttons.None, 60, "...");
        act("block", () => Log("the block on B's switch, Link in A"));
        go(A, 0x180, 0x143, "away from it", 300);
        go(C, 0x180, 0x80, "into C", 400);
        act("block, from C", () => Log("the block on B's switch, Link in C"));
        hold(Buttons.Y, 4, "the cane again: the block bursts");
        hold(Buttons.None, 60, "...");
        act("no block", () => Log("the block gone, Link in C"));
        // D's keys
        go(D, 0xa8, 0x6a, "D's key", 400);
        hold(Buttons.None, 20, "...");
        act("key D", () => Log("D's key"));
        act("to the rat's key", () =>
        {
            for (int k = 0; k < 16 + ExtSpriteSlots.Count; k++)
                if (Ram.sprite_state[k] != 0 && Ram.sprite_type[k] == 0xe4)
                {
                    Game.Memory.link_x_coord = (ushort)Triforge.ZeldaGame.Sprite.Sprite_GetX(k);
                    Game.Memory.link_y_coord = (ushort)(Triforge.ZeldaGame.Sprite.Sprite_GetY(k) - 8);
                }
        });
        hold(Buttons.None, 30, "...");
        act("rat's key", () => Log("the rat's key"));
        // the bomb: put down in B, gone off with Link in A
        go(B, 0x80, 0x120, "into B", 500);
        go(B, 0x80, 0x4c, "below B's weak wall", 400);
        act("bombs", () => Game.Items[ItemId.Bombs].Equip());
        hold(Buttons.Up, 6, "face it");
        hold(Buttons.Y, 4, "a bomb");
        hold(Buttons.None, 6, "...");
        go(B, 0x80, 0x90, "away", 200);
        go(A, 0x1e0, 0x90, "into A", 300);
        hold(Buttons.None, 160, "it goes off");
        act("wall", () => { Log("B's weak wall"); ctx.Log($"own   doors B {Word(B, 0x400):x4} saved {Ram.Get_save_dung_info(B):x4} place {Part(B, 0x12000 + 7 * 64 + 15):x}"); });
        // the stars
        go(A, 0x1b0, 0x1c0, "beside A's star", 400);
        hold(Buttons.None, 20, "...");
        act("stars before", () => Log("the stars: neither turned"));
        go(A, 0x1d8, 0x1d4, "on A's star", 200);
        hold(Buttons.None, 60, "...");
        act("star A", () => Log("A's star turned"));
        go(A, 0x1b0, 0x1c0, "beside it", 200);
        hold(Buttons.None, 30, "...");
        act("star A, beside", () => Log("A's star turned, Link beside it"));
        go(C, 0x1c0, 0x40, "into C", 300);
        go(D, 0x40, 0x40, "into D", 300);
        hold(Buttons.None, 30, "...");
        act("stars from D", () => Log("from D"));
        hold(Buttons.None, 60, "end");
        act("at the end", () => Log("at the end (PSAVE=N PLOAD=70: the state of step N)"));
        hold(Buttons.None, 60, "...");
        return E;
    }

    public static int Live(ModContext ctx, Func<RoomDefinition> newRoom, Action<int, int, int, string, int> go, Action<Buttons, int, string> hold,
                           Action<string, Action> act, Func<string> where)
    {
        const int X = 0x1240, Y = 0x1241;
        const RoomId kGames = (RoomId)0x004A;
        var x = newRoom();
        x.Doors[2].Add(new RoomDoor(Facing.Down, 7, 0));
        x.Doors[2].Add(new RoomDoor(Facing.Down, 7, RoomDoorType.ExitToOverworld));
        x.Doors[2].Add(new RoomDoor(Facing.Right, 7, 0));
        x.Blocks.Add(new RoomBlock(20, 20));
        x.Torches.Add(new RoomTorch(30, 30));
        Game.World.Rooms[(RoomId)X].Set(x);
        // the neighbour's door, for the way through; its blocks and lamps come later
        RoomDefinition Neighbour(params RoomBlock[] blocks)
        {
            var y = newRoom();
            y.Doors[2].Add(new RoomDoor(Facing.Left, 1, 0));
            y.Blocks.AddRange(blocks);
            y.Torches.Add(new RoomTorch(30, 30));
            y.Torches.Add(new RoomTorch(34, 40, IsLit: true));
            return y;
        }
        var games = Game.World.Rooms[kGames].Definition;
        ctx.Log($"live room of the game: {games.Blocks.Count} blocks, {games.Torches.Count} lamps of its own");
        games.Blocks.Add(new RoomBlock(24, 48));
        games.Torches.Add(new RoomTorch(36, 48));

        void Log(string what, params (int x, int y)[] at)
        {
            ctx.Log($"live {what}: {where()} blocks {string.Join(" ", RoomStore.Blocks.Select(b => $"{b.room:x}:{(b.tile & 0x3fff) / 2 % 64},{(b.tile & 0x3fff) / 128}"))} | lamps {string.Join(" ", RoomStore.Torches.Select(t => $"{t.Key:x}:{string.Join(",", t.Value.Select(v => v.ToString("x")))}"))}");
            ctx.Log("live   there " + string.Join(" ", at.Select(p => $"{p.x},{p.y}={Ram.Get_dung_bg2_attr_table(p.y * 64 + p.x):x}")) + $" burning {string.Join(",", Enumerable.Range(0, 4).Select(i => Ram.Get_dung_torch_timers(i).ToString("x")))}");
        }
        go(X, 0x100, 0x1a0, "in", 300);
        act("in X", () => Log("in X", (20, 20), (30, 30), (12, 20)));
        act("Y made", () =>
        {
            Game.World.Rooms[(RoomId)Y].Set(Neighbour(new RoomBlock(20, 20), new RoomBlock(40, 20)));
            var x2 = Game.World.Rooms[(RoomId)X].Definition;
            x2.Blocks.Add(new RoomBlock(12, 20));
            Game.World.Rooms[(RoomId)X].Set(x2);
            Log("Y made, X changed, Link in X", (20, 20), (12, 20));
        });
        go(X, 0x100, 0x100, "up", 300);
        go(X, 0x1d0, 0x100, "to the right door", 400);
        hold(Buttons.Right, 90, "through it");
        go(Y, 0x80, 0x100, "into Y", 300);
        act("in Y", () => Log("in Y", (20, 20), (40, 20), (30, 30), (34, 40)));
        go(Y, 0xf8, 0x118, "under the lamp", 300);
        act("lamp", () => { Game.Items[ItemId.Lamp].Give(); Game.Items[ItemId.Lamp].Equip(); Game.Memory.link_magic_power = 0x80; });
        hold(Buttons.Up, 12, "face it");
        hold(Buttons.Y, 4, "light it");
        hold(Buttons.None, 40, "...");
        act("lit", () => { Log("the lamp lit", (30, 30)); ProbeStates.Save(); });
        act("Y again", () =>
        {
            Game.World.Rooms[(RoomId)Y].Set(Neighbour(new RoomBlock(40, 20)));
            Log("Y with one block (the first gone)", (20, 20), (40, 20));
        });
        go(Y, 0x80, 0x100, "back", 300);
        go(Y, 0x30, 0x100, "to the left door", 300);
        hold(Buttons.Left, 90, "through it");
        go(X, 0x180, 0x100, "into X", 300);
        act("in X again", () => Log("in X again (its second block there)", (20, 20), (12, 20), (30, 30)));
        act("load", () => { ProbeStates.Load(); Log("the state loaded (Y has one block since)", (20, 20), (40, 20), (30, 30)); });
        hold(Buttons.None, 30, "...");
        act("forget", () => { Game.World.Rooms[(RoomId)Y].ForgetState(); Log("Y forgotten"); });
        act("the game's room", () => { Game.World.Rooms[kGames].Set(games); Game.World.EnterEntrance((EntranceId)38); });
        hold(Buttons.None, 60, "...");
        act("in 004A", () => Log("in 004A", (24, 48), (36, 48)));
        act("the game's own again", () => { Game.World.Rooms[kGames].Reset(); Log("004A put back"); Game.World.EnterEntrance((EntranceId)38); });
        hold(Buttons.None, 60, "...");
        act("in 004A again", () => Log("in 004A, the game's own", (24, 48), (36, 48)));
        hold(Buttons.None, 60, "end");
        return X;
    }

    public static int Floors(ModContext ctx, Func<RoomDefinition> newRoom, Action<int, int, int, string, int> go, Action<Buttons, int, string> hold,
                             Action<string, Action> act, Func<string> where)
    {
        const int First = 0x1250, Second = 0x1251;
        bool alone = Game.Launch.Get("PALONE") == "1";
        var a = newRoom();
        var b = newRoom();
        b.SortsSpritesByFloor = a.SortsSpritesByFloor = true;
        b.Sprites.Add(new RoomSprite(SpriteId.HeartPiece, 10, 8) { Floor = 1 });
        b.Sprites.Add(new RoomSprite(SpriteId.HeartPiece, 20, 8));
        var way = alone ? b : a;
        way.Doors[2].Add(new RoomDoor(Facing.Down, 7, 0));
        way.Doors[2].Add(new RoomDoor(Facing.Down, 7, RoomDoorType.ExitToOverworld));
        Game.World.Rooms[(RoomId)First].Set(a);
        Game.World.Rooms[(RoomId)Second].Set(b);
        if (!alone)
        {
            Game.World.Rooms.SetBigRoom((RoomId)First, 2, 1, true);
            go(First, 0x100, 0x100, "up", 300);
            go(First, 0x1c0, 0x100, "to the seam", 300);
        }
        else
            go(Second, 0x100, 0x100, "up", 300);
        go(Second, 0xf0, 0xb0, "in the room", 400);
        void On(string what, int cellX, int floor) => act(what, () =>
        {
            Game.Memory.link_x_coord = (ushort)(Game.World.Rooms[(RoomId)Second].WorldX(cellX * 16) - 5);
            Game.Memory.link_y_coord = (ushort)(Game.World.Rooms[(RoomId)Second].WorldY(8 * 16) - 10);
            Ram.link_is_on_lower_level = Ram.link_is_on_lower_level_mirror = (byte)floor;
        });
        On("on the lower piece, above it", 10, 0);
        hold(Buttons.None, 60, "...");
        act("lower piece", () => ctx.Log($"floors lower piece, Link on the upper floor: {where()} sort {Ram.sort_sprites_setting} slots {string.Join(" ", Enumerable.Range(0, 24).Where(k => k < 16 + ExtSpriteSlots.Count && Ram.sprite_state[k] != 0).Select(k => $"{k}:{Ram.sprite_type[k]:x}/{Ram.sprite_floor[k]}"))}"));
        On("on the upper piece, below it", 20, 1);
        hold(Buttons.None, 60, "...");
        act("upper piece", () => ctx.Log($"floors upper piece, Link on the lower floor: {where()}"));
        hold(Buttons.None, 60, "end");
        return alone ? Second : First;
    }

    /// <summary>A mod's own sprite that borrows the rules of the game's type a thing looks for.</summary>
    private sealed class Borrower : ModSpriteType
    {
        public Borrower(string id, SpriteId rules) { Id = id; RulesFrom = rules; }
        public override string Id { get; }
        public override SpriteId RulesFrom { get; }
        public override int Health => 200;
        public override void Update(Triforge.Api.Sprite s) { }
        public override void Draw(Triforge.Api.Sprite s) { }
    }

    public static int Extra(ModContext ctx, Func<RoomDefinition> newRoom, Action<int, int, int, string, int> go, Action<Buttons, int, string> hold,
                            Action<string, Action> act, Func<string> where)
    {
        const int First = 0x1260, Second = 0x1261;
        bool alone = Game.Launch.Get("PALONE") == "1";
        var a = newRoom();
        var b = newRoom();
        b.Sprites.Add(new RoomSprite(SpriteId.Bumper, 6, 8));
        b.Sprites.Add(new RoomSprite(SpriteId.MovingStatue, 24, 8));
        for (int i = 0; i < 5; i++)
            b.Sprites.Add(new RoomSprite(SpriteId.Rat, 6 + i * 4, 24));
        b.Blocks.Add(new RoomBlock(40, 30));
        var way = alone ? b : a;
        way.Doors[2].Add(new RoomDoor(Facing.Down, 7, 0));
        way.Doors[2].Add(new RoomDoor(Facing.Down, 7, RoomDoorType.ExitToOverworld));
        Game.World.Rooms[(RoomId)First].Set(a);
        Game.World.Rooms[(RoomId)Second].Set(b);
        var platform = new Borrower("probe_platform", (SpriteId)0xED);
        ctx.RegisterSprite(platform);

        int Slot(int type, int n = 0) => Enumerable.Range(0, 16 + ExtSpriteSlots.Count).Where(k => Ram.sprite_state[k] != 0 && Ram.sprite_type[k] == type && !ExtSpriteSlots.IsMods(k)).Skip(n).DefaultIfEmpty(-1).First();
        int X(int k) => Triforge.ZeldaGame.Sprite.Sprite_GetX(k);
        int Y(int k) => Triforge.ZeldaGame.Sprite.Sprite_GetY(k);
        void Put(int k, int x, int y)
        {
            Triforge.ZeldaGame.Sprite.Sprite_SetX(k, (ushort)x);
            Triforge.ZeldaGame.Sprite.Sprite_SetY(k, (ushort)y);
        }
        // one rat for each thing, held where it stands for some frames: what was done to it
        Action each = null;
        string seen = "";
        int held = -1;
        var home = new Dictionary<int, (int x, int y)>();
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (Game.World.IsIndoors)
            {
                Game.Memory.link_health_current = Game.Memory.link_health_capacity;
                foreach (var (k, at) in home)   // the others stay at their place
                    if (k != held && Ram.sprite_state[k] == 9 && Ram.sprite_type[k] == (byte)SpriteId.Rat)
                        Put(k, at.x, at.y);
                each?.Invoke();
            }
        });
        void Hold(string what, int frames, Func<int, (int x, int y)?> place, Func<int> rat, Buttons buttons = Buttons.None)
        {
            act(what, () =>
            {
                int k = held = rat();
                int f = 0, f0 = 0, health = Ram.sprite_health[k];
                seen = "nothing";
                each = () =>
                {
                    f++;
                    if (place(k) is { } p)
                    {
                        if (f0++ == 0) seen = "";
                        if (Ram.sprite_F[k] != 0 && !seen.Contains("pushed"))
                            seen += $" pushed {Ram.sprite_F[k]} ({(sbyte)Ram.sprite_x_recoil[k]},{(sbyte)Ram.sprite_y_recoil[k]})";
                        if (Ram.sprite_health[k] != health && !seen.Contains("health"))
                            seen += $" health {health} -> {Ram.sprite_health[k]}";
                        if (Ram.sprite_state[k] != 9 && !seen.Contains("state"))
                            seen += $" state {Ram.sprite_state[k]}";
                        if (Ram.sprite_state[k] == 9)
                            Put(k, p.x, p.y);
                    }
                };
            });
            hold(buttons, frames, what);
            act(what + " seen", () => { each = null; held = -1; ctx.Log($"extra {what}:{(seen == "" ? " held there, nothing" : " " + seen)}"); });
        }

        if (!alone)
        {
            Game.World.Rooms.SetBigRoom((RoomId)First, 2, 1, true);
            go(First, 0x100, 0x100, "up", 300);
            go(First, 0x1c0, 0x100, "to the seam", 300);
        }
        else
            go(Second, 0x100, 0x100, "up", 300);
        go(Second, 0x40, 0x100, "in the room", 400);
        go(Second, 0x100, 0x130, "its middle", 400);
        act("slots", () =>
        {
            ctx.Log($"extra-slots {string.Join(" ", Enumerable.Range(0, 16 + ExtSpriteSlots.Count).Where(k => Ram.sprite_state[k] != 0).Select(k => $"{k}:{Ram.sprite_type[k]:x}"))}");
            int n = 0;
            for (int k = 0; k < 16 + ExtSpriteSlots.Count; k++)
                if (Ram.sprite_state[k] != 0 && Ram.sprite_type[k] == (byte)SpriteId.Rat)
                    home[k] = (Game.World.Rooms[(RoomId)Second].WorldX(0x50 + n++ * 0x40), Game.World.Rooms[(RoomId)Second].WorldY(0x1a0));
        });
        Hold("bumper", 24, _ => (X(Slot(0x93)) + 9, Y(Slot(0x93)) + 9), () => Slot((int)SpriteId.Rat, 0));
        Hold("statue", 24, _ => (X(Slot(0x1c)) + 6, Y(Slot(0x1c)) + 8), () => Slot((int)SpriteId.Rat, 1));
        go(Second, 0x138, 0xd8, "left of the block", 400);
        go(Second, 0x138, 0xf0, "...", 200);
        Hold("block pushed", 90, _ => Pushed() is { } p ? (p.x + 4, p.y + 4) : null, () => Slot((int)SpriteId.Rat, 2), Buttons.Right);
        go(Second, 0x100, 0x130, "back to the middle", 400);
        (int x, int y)? Pushed()
        {
            for (int i = 0; i < 2; i++)
                if (Ram.Get_index_of_changable_dungeon_objs(i) != 0)
                    return (Ram.Get_pushedblocks_x_lo(i) | Ram.Get_pushedblocks_x_hi(i) << 8, Ram.Get_pushedblocks_y_lo(i) | Ram.Get_pushedblocks_y_hi(i) << 8);
            return null;
        }
        (int x, int y)? Shot(int type, Func<int, bool> when)
        {
            for (int i = 0; i < 10; i++)
                if (Ram.ancilla_type[i] == type && when(i))
                    return (Ram.ancilla_x_lo[i] | Ram.ancilla_x_hi[i] << 8, Ram.ancilla_y_lo[i] | Ram.ancilla_y_hi[i] << 8);
            return null;
        }
        act("cane", () => { Game.Items[ItemId.CaneOfSomaria].Give(); Game.Items[ItemId.CaneOfSomaria].Equip(); Game.Memory.link_magic_power = 0x80; });
        hold(Buttons.Y, 4, "a block of Somaria");
        Hold("block of Somaria", 90, _ => Shot(0x2c, i => true) is { } p ? (p.x - 8, p.y - 8) : null, () => Slot((int)SpriteId.Rat, 0));
        act("rod", () => { Game.Items[ItemId.FireRod].Give(); Game.Items[ItemId.FireRod].Equip(); });
        go(Second, 0x100, 0x60, "near the wall above", 400);
        hold(Buttons.Up, 6, "face it");
        hold(Buttons.Y, 4, "a shot");
        Hold("fire rod's burst", 70, _ => Shot(2, i => Ram.ancilla_step[i] != 0) is { } p ? (p.x - 4, p.y - 4) : null, () => Slot((int)SpriteId.Rat, 1));
        go(Second, 0x100, 0x130, "back to the middle again", 400);
        int bomb = -1;
        act("a guard's bomb", () => { bomb = Slot((int)SpriteId.Rat, 0); Triforge.ZeldaGame.Sprite.Sprite_TransmuteToBomb(bomb); Ram.sprite_delay_aux1[bomb] = 20; Put(bomb, (ushort)Game.World.Rooms[(RoomId)Second].WorldX(0x60), (ushort)Game.World.Rooms[(RoomId)Second].WorldY(0x180)); });
        Hold("guard's bomb", 90, _ => (X(bomb) + 6, Y(bomb) + 6), () => Slot((int)SpriteId.Rat, 0));
        // a mod's own sprite, with the type the platform's end looks for, then a boss's death
        Triforge.Api.Sprite own = null;
        act("a mod's own sprite", () => own = platform.Spawn(Game.World.Rooms[(RoomId)Second].WorldX(0x180), Game.World.Rooms[(RoomId)Second].WorldY(0x180)));
        hold(Buttons.None, 10, "...");
        act("platform's end", () =>
        {
            int k = Triforge.ZeldaGame.Ancilla.Ancilla_AddAncilla(0x2c, 1);
            if (k >= 0) Triforge.ZeldaGame.Ancilla.AncillaAdd_SomariaPlatformPoof(k);
            ctx.Log($"extra a mod's sprite with the platform's rules after the platform's end: state {Ram.sprite_state[own.Slot]} in slot {(own.Slot >= 16 ? "extra" : "the game's")}");
            Ram.cur_object_index = (byte)own.Slot;   // as a boss of this part
            Triforge.ZeldaGame.Sprite.Sprite_KillFriends();
            ctx.Log($"extra a boss dies: {string.Join(" ", Enumerable.Range(0, 16 + ExtSpriteSlots.Count).Where(k => Ram.sprite_state[k] != 0).Select(k => $"{Ram.sprite_type[k]:x}={Ram.sprite_state[k]}"))}");
        });
        hold(Buttons.None, 60, "end");
        return alone ? Second : First;
    }

    public static int Seam(ModContext ctx, Func<RoomDefinition> newRoom, Action<int, int, int, string, int> go, Action<Buttons, int, string> hold,
                           Action<string, Action> act, Func<string> where)
    {
        const int First = 0x1270, Second = 0x1271;
        var a = newRoom();
        var b = newRoom();
        a.Doors[2].Add(new RoomDoor(Facing.Down, 7, 0));
        a.Doors[2].Add(new RoomDoor(Facing.Down, 7, RoomDoorType.ExitToOverworld));
        b.Objects[0].Add(new RoomObject((RoomSpecialObject)0x12, 0, 30));
        a.Sprites.Add(RoomSprite.FromStored(0x0c, 0xe0 | 0x19, 0x0c));
        Game.World.Rooms[(RoomId)First].Set(a);
        Game.World.Rooms[(RoomId)Second].Set(b);
        Game.World.Rooms.SetBigRoom((RoomId)First, 2, 1, true);
        int Part(int room, int adr) => DungBigRoom.PartRam(room, adr);
        string Row(int room, int y, int from, int to) => string.Join(" ", Enumerable.Range(from, to - from).Select(x => Part(room, 0x12000 + y * 64 + x).ToString("x2")));
        void Log(string what)
        {
            ctx.Log($"seam {what}: {where()} rupees {Ram.link_rupees_goal} flags {Part(First, 0x402) | Part(First, 0x403) << 8:x4} {Part(Second, 0x402) | Part(Second, 0x403) << 8:x4}");
            for (int y = 30; y < 38; y += 2)
                ctx.Log($"seam   rupees row {y}: left {Row(First, y, 60, 64)} | right {Row(Second, y, 0, 10)}");
            ctx.Log($"seam   tiles row 24: left {Row(First, 24, 48, 64)} | right {Row(Second, 24, 0, 12)}");
        }
        go(First, 0x100, 0x130, "up", 300);
        go(First, 0x1c0, 0x130, "toward the seam", 300);
        act("before", () => Log("before"));
        go(First, 0x1c0, 0xf8, "beside the rupees", 300);
        go(First, 0x1fe, 0xf8, "against them", 60);
        hold(Buttons.None, 10, "...");
        act("rupees", () => Log("the rupees past the seam"));
        go(First, 0x1a0, 0xf8, "back", 200);
        hold(Buttons.None, 300, "the tiles fall");
        act("fallen", () => Log("the path fallen"));
        hold(Buttons.None, 60, "end");
        return First;
    }

    // the sprites the game's boss set-up starts (Prep_...: Sprite_ReturnIfBossFinished)
    private static readonly byte[] kBosses = { 0x09, 0x53, 0x54, 0x7A, 0x88, 0x8C, 0x8D, 0x92, 0xA2, 0xA3, 0xBD, 0xBE, 0xCB, 0xCC, 0xCD, 0xCE, 0xD6 };

    public static int Boss(ModContext ctx, Func<RoomDefinition> newRoom, Action<int, int, int, string, int> go, Action<Buttons, int, string> hold,
                           Action<string, Action> act, Func<string> where)
    {
        const int First = 0x1280, Second = 0x1281, Heart = 0xEA;
        bool alone = Game.Launch.Get("PALONE") == "1";
        if (Game.Launch.Get("PANYWHERE") == "1") Game.Rules.Enemies.LetSpritesWorkAnywhere();
        var theirs = Game.World.Rooms[(RoomId)Convert.ToInt32(Game.Launch.Get("PBOSS") ?? "07", 16)].Definition;
        var a = newRoom();
        var b = newRoom();
        foreach (var r in new[] { a, b })
            (r.Palette, r.TileSet, r.SpriteGraphics) = (theirs.Palette, theirs.TileSet, theirs.SpriteGraphics);
        b.Sprites.AddRange(theirs.Sprites);
        (b.Tag1, b.Tag2) = (theirs.Tag1, theirs.Tag2);
        int rats = int.TryParse(Game.Launch.Get("PBOSSRATS"), out int asked) ? asked : 2;
        for (int i = 0; i < rats; i++)
            a.Sprites.Add(new RoomSprite(SpriteId.Rat, 6 + i % 5 * 4, 6 + i / 5 * 3));
        var way = alone ? b : a;
        way.Doors[2].Add(new RoomDoor(Facing.Down, 7, 0));
        way.Doors[2].Add(new RoomDoor(Facing.Down, 7, RoomDoorType.ExitToOverworld));
        Game.World.Rooms[(RoomId)First].Set(a);
        Game.World.Rooms[(RoomId)Second].Set(b);

        bool IsBoss(int k) => Ram.sprite_state[k] != 0 && !ExtSpriteSlots.IsMods(k) && kBosses.Contains(Ram.sprite_type[k]);
        IEnumerable<int> Slots() => Enumerable.Range(0, ExtSpriteSlots.Last + 1);
        int left = Game.World.Rooms[(RoomId)Second].WorldX(0), top = Game.World.Rooms[(RoomId)Second].WorldY(0);
        int Bits() => alone ? Ram.dung_savegame_state_bits : DungBigRoom.PartRam(Second, 0x402) | DungBigRoom.PartRam(Second, 0x403) << 8;
        string Sprite(int k) => $"{k}:{Ram.sprite_type[k]:x2} s{Ram.sprite_state[k]} a{Ram.sprite_ai_state[k]} ({Triforge.ZeldaGame.Sprite.Sprite_GetX(k) - left},{Triforge.ZeldaGame.Sprite.Sprite_GetY(k) - top}) hp {Ram.sprite_health[k]}";
        void Log(string what) => ctx.Log($"boss {what}: {string.Join(" | ", Slots().Where(IsBoss).Select(Sprite))} | others {string.Join(" ", Slots().Where(k => Ram.sprite_state[k] != 0 && !IsBoss(k)).Select(k => $"{k}:{Ram.sprite_type[k]:x2}"))} | flags {Bits():x4} | {where()}");

        // its parts killed one after the other, its body last; Link never dies; its heart container taken once on the floor
        bool kills = false, takes = false, heart = false;
        int f = 0;
        int Order(int k) => Ram.sprite_type[k] switch { 0x8C or 0xBD or 0xCB or 0xA2 => 1, _ => 0 };
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (!Game.World.IsIndoors || Game.Memory.main_module_index != 7) return;
            Game.Memory.link_health_current = Game.Memory.link_health_capacity;
            f++;
            if (kills && f % 40 == 0)
            {
                var next = Slots().Where(k => IsBoss(k) && Ram.sprite_state[k] == 9).OrderBy(Order).ToList();
                if (next.Count > 0)
                {
                    string was = Sprite(next[0]);
                    Game.Actors.Alive.Bosses.FirstOrDefault(s => s.Slot == next[0])?.Kill();
                    ctx.Log($"boss   killed {was} -> {Sprite(next[0])} ({next.Count} stood)");
                }
            }
            int c = Slots().Where(k => Ram.sprite_state[k] == 9 && Ram.sprite_type[k] == Heart).DefaultIfEmpty(-1).First();
            if (c >= 0 && !heart) { heart = true; Log($"its heart container falls, slot {c}, at ({Triforge.ZeldaGame.Sprite.Sprite_GetX(c) - left},{Triforge.ZeldaGame.Sprite.Sprite_GetY(c) - top})"); }
            if (takes && c >= 0 && Ram.sprite_z[c] == 0 && Game.Memory.submodule_index == 0)
            {
                Game.Link.X = Triforge.ZeldaGame.Sprite.Sprite_GetX(c);
                Game.Link.Y = Triforge.ZeldaGame.Sprite.Sprite_GetY(c) - 4;
            }
        });
        Game.Events.Bosses.Defeated.Subscribe(e => ctx.Log($"boss   the event: {e.Id} beaten in {e.Room?.Id}, slot {e.Boss.Slot}"));

        if (!alone)
        {
            Game.World.Rooms.SetBigRoom((RoomId)First, 2, 1, true);
            go(First, 0x100, 0x100, "up", 300);
            act("in", () => Log("seen from the first part"));
            if (Game.Launch.Get("PBOSSFAR") == "1")   // killed by the mod before Link has been in its part
            {
                act("kill", () => kills = true);
                hold(Buttons.None, 1500, "its end, from afar");
                act("dead", () => Log("after its end, from afar"));
            }
            go(First, 0x1c0, 0x100, "to the seam", 300);
        }
        else
        {
            go(Second, 0x100, 0x100, "up", 300);
            act("in", () => Log("its room alone"));
        }
        var at = theirs.Sprites.Count > 0 ? theirs.Sprites[0] : new RoomSprite(SpriteId.Rat, 16, 16);
        go(Second, Math.Clamp(at.X * 16 - 40, 0x30, 0x1c0), Math.Clamp(at.Y * 16 + 70, 0x40, 0x1b0), "to the boss", 500);
        act("near", () => Log("near it"));
        for (int i = 1; i <= 3; i++)
        {
            int n = i * 80;
            hold(Buttons.None, 80, "it fights");
            act("fights", () => Log($"after {n} frames"));
        }
        act("kill", () => kills = true);
        hold(Buttons.None, 1500, "its end");
        act("dead", () => { Log("after its end"); takes = true; });
        hold(Buttons.None, 500, "its heart");
        act("taken", () => { Log("its heart taken"); takes = kills = false; });
        act("again", () => Game.World.Rooms.Enter((RoomId)(alone ? Second : First), 16, 24));
        hold(Buttons.None, 120, "again");
        act("entered again", () => Log("entered again"));
        hold(Buttons.None, 60, "end");
        return alone ? Second : First;
    }

    private static void PartRam(ModContext ctx)
    {
        bool done = false;
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (done || !Game.World.IsIndoors || Game.Memory.main_module_index != 7 || Game.Memory.submodule_index != 0)
                return;
            done = true;
            var kept = new bool[0x20000];
            var ranges = (Array)typeof(DungBigRoom).GetField("kPartRam", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            foreach (var range in ranges.Cast<(int adr, int len)>())
                Array.Fill(kept, true, range.adr, range.len);
            byte[] g = Ram.g_ram, before = (byte[])g.Clone();
            var values = new Dictionary<int, HashSet<byte>>();
            var rooms = new Dictionary<int, int>();
            int failed = 0;
            for (int room = 0; room < 0x128; room++)
            {
                Buffer.BlockCopy(before, 0, g, 0, before.Length);
                Ram.dungeon_room_index = (ushort)room;
                try
                {
                    Triforge.ZeldaGame.Dungeon.Dungeon_LoadRoom();
                    Triforge.ZeldaGame.Dungeon.Dungeon_LoadAttributeTable();
                }
                catch (Exception e) { failed++; ctx.Log($"partram: room {room:x} {e.Message}"); continue; }
                for (int a = 0; a < 0x20000; a++)
                    if (!kept[a] && g[a] != before[a])
                    {
                        if (!values.TryGetValue(a, out var set)) values[a] = set = new HashSet<byte> { before[a] };
                        set.Add(g[a]);
                        rooms[a] = rooms.GetValueOrDefault(a) + 1;
                    }
            }
            Buffer.BlockCopy(before, 0, g, 0, before.Length);
            ctx.Log($"partram: {rooms.Count} bytes changed that no part keeps, {failed} rooms not loaded");
            foreach (var a in rooms.Keys.OrderBy(x => x))
                ctx.Log($"partram: {a:x5} rooms {rooms[a]} values {string.Join(",", values[a].Take(8).Select(v => v.ToString("x2")))}{(values[a].Count > 8 ? "..." : "")}");
        });
    }
}
