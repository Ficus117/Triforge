using System.Text;
using Triforge.Api;

namespace Probe;

/// <summary>PKEEP=FRAME: at that frame of the game (the title's count) a small file is given to the player to keep, in the game's own screen of the folders (a Flatpak's real folders).</summary>
internal static class ProbeFiles
{
    public static void Start(ModContext ctx)
    {
        if (!Game.Launch.TryGet("PKEEP", out int at))
            return;
        int frames = 0;
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (++frames == at)
                Game.Ui.Files.Keep("probe.txt", Encoding.UTF8.GetBytes("kept by the probe\n"), name => ctx.Log($"files: kept as {name}"));
        });
    }
}
