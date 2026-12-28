using Triforge.Api;

namespace Probe;

/// <summary>
/// PHOUSE=FRAME: at that frame of the game an event takes Link to the front of a house's closed door in Kakariko (its left half's tile), as an event of the GD Editor does; an event on the
/// door's left half takes him inside Link's house and one there back to the front of the door. PHOUSEFADE=0: as the game goes (its closing circle) instead of the faded screen.
/// </summary>
internal static class ProbeHouse
{
    public static void Start(ModContext ctx)
    {
        if (!Game.Launch.TryGet("PHOUSE", out int at))
            return;
        int fade = Game.Launch.TryGet("PHOUSEFADE", out int f) ? f : 1, frames = 0;
        var book = new EventBook();
        ScriptEvent Transfer(string map, int x, int y, params int[] to) => new() { Id = book.NewEventId(), Name = "door", Map = map, X = x, Y = y,
            Pages = { new EventPage { Trigger = EventTrigger.Touch, Commands = { new EventCommand { Op = "transfer", N = to } } } } };
        book.Events.Add(Transfer("area:18", 38, 11, 2, 0x104, 5, 9, 1, fade));
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (++frames == at)
            {
                Game.Scripts.Use(book);
                Game.Scripts.Run([new EventCommand { Op = "transfer", N = [0, 0x18, 38, 12, 2, fade] }]);
                ctx.Log("house: going there");
            }
            if (frames > at && frames % 60 == 0) ctx.Log($"house: frame {frames}, area {Game.World.Overworld.CurrentArea}, Link {Game.Link.X}, {Game.Link.Y}, tile {Game.World.Overworld.TileAt(Game.Link.X + 8, Game.Link.Y):x}");
        });
    }
}
