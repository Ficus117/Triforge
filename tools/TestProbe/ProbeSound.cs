using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Triforge.Api;
using Triforge.ZeldaGame;

namespace Probe;

/// <summary>
/// PSOUND=N: the music's place each N frames: the same at the same frame with an output, without one, or with one lost for a time
/// (the engine's --TF_AUDIOAWAY). PSOUNDMOVE=F1;F2: at these frames, as if another output had been chosen in the system.
/// The game must run at its real pace (TF_FAST off).
/// PMUSICBACK=replace|late|own|pack: a mod's music (a 440 Hz tone) in the place of every track of the game (said at the start, or a
/// second later), over the game's from frame 300 of the first run, or as a music pack. Run twice with the autosave
/// (system.autosave=true, then PKEEPSAVE=1 PMUSICAGAIN=1): something must be heard when the game goes on from it.
/// PAMBIENT=1: each change of the ambient sound asked for, with what the sound program has of it (its fade, the volumes of its two voices).
/// PMUSICLOAD=1: a state saved at frame 460 and loaded at 520 in the same run, another track asked for at 600: the music must follow.
/// </summary>
internal static class ProbeSound
{
    public static void Start(ModContext ctx)
    {
        MusicBack(ctx);
        Ambient(ctx);
        if (!int.TryParse(Game.Launch.Get("PSOUND"), out int every) || every <= 0)
            return;
        int[] moves = (Game.Launch.Get("PSOUNDMOVE") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
        int frame = 0;
        double longest = 0;
        var clock = Stopwatch.StartNew();
        double before = 0;
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            double now = clock.Elapsed.TotalMilliseconds;
            longest = Math.Max(longest, now - before);
            before = now;
            if (moves.Contains(++frame))
                Of(Device(), "_name").SetValue(Device(), "another");
            if (frame % every != 0)
                return;
            ctx.Log($"son: f{frame} {(int)now} ms, song at {ZeldaRtl.Env.player.MusicPtrToplevel:X4}, longest frame {longest:0} ms | {Told()}");
            longest = 0;
        });
    }

    private static void Ambient(ModContext ctx)
    {
        if (!Game.Launch.Has("PAMBIENT"))
            return;
        int frame = 0;
        string was = "";
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            frame++;
            var p = ZeldaRtl.Env.player;
            string voices = string.Join(" ", new[] { 6, 7 }.Select(v => $"{p.Channels[v].SfxWhichSound:X2}:{p.Dsp.Channel[v].VolumeL},{p.Dsp.Channel[v].VolumeR}"));
            string now = $"{Game.Sound.Ambient}, voices {p.Port1Active:X2} {(p.Port1Counter != 0 ? "fading" : voices)}, left by a fade {(p.Port1Counter != 0 ? "-" : p.Channel67Volume)}";
            if (now != was)
                ctx.Log($"ambient: f{frame} area {Ram.overworld_screen_index:X2} {now}");
            was = now;
        });
    }

    private static void MusicBack(ModContext ctx)
    {
        if (Game.Launch.Get("PMUSICBACK") is not { Length: > 0 } how)
            return;
        string tone = ctx.PathOf("tone.wav");
        using (var w = new System.IO.BinaryWriter(System.IO.File.Create(tone)))
        {
            const int rate = 44100, n = rate * 2;
            w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n * 2);
            for (int i = 0; i < n; i++) w.Write((short)(6000 * Math.Sin(2 * Math.PI * 440 * i / rate)));
        }
        void All() { foreach (var t in Enum.GetValues<MusicTrack>()) if ((int)t is > 0 and < 0x23) Game.Sound.ReplaceMusic(t, tone); }
        if (how == "replace") All();
        if (how is "pack" or "packown") Game.Sound.UseMusicPack(t => t is > 0 and < 0x23 ? tone : null);
        bool back = Game.Launch.Has("PMUSICAGAIN");
        int frame = 0;
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            frame++;
            if (how == "late" && frame == 60) All();
            if (how is "own" or "packown" && frame == 300 && !back) Game.Sound.PlayMusicAt(tone);
            if (frame == 420 && !back) Game.Sound.LowerMusic();
            if (frame == 440 && !back) Game.Sound.RaiseMusic();   // (as the item menu does: the last command is no track any more)
            if (Game.Launch.Has("PMUSICLOAD"))
            {
                if (frame == 460) ProbeStates.Save();
                if (frame == 520) ProbeStates.Load();
                if (frame == 600) Game.Sound.PlayMusic(MusicTrack.Kakariko);
            }
            if (frame % 100 == 0)
                ctx.Log($"music {how}: f{frame} track {Game.Memory.music_unk1:x2}, last command {Game.Memory.last_music_control:x2}, a mod's plays {Audio.ModMusicPlaying}, pack {Game.Sound.MusicPackFilePlaying != null}");
        });
    }

    private static readonly Type s_output = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Triforge.Host.AudioOutput")).First(t => t != null);
    private static object Told() => s_output.GetProperty("Told").GetValue(null);
    private static object Device() => Of(s_output, "s_playing").GetValue(null) is { } o ? Of(o, "_device").GetValue(o) : null;
    private static FieldInfo Of(object o, string name) => (o as Type ?? o.GetType()).GetField(name, BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);
}
