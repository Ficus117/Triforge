using System.Collections.Generic;
using System.IO;
using Triforge.Engine.Play;

namespace Triforge.Api;

/// <summary>
/// A replay recorded (<see cref="GameReplay.StopRecording"/>): the game at its start and every frame's buttons after it.
/// Played by the same game (same version, game data, options and mods), it gives the same frames again.
/// </summary>
public sealed class ReplayRecord
{
    internal ReplayRecord(ReplayData data, GhostTrack ghost = null) => (Data, Ghost) = (data, ghost);
    internal ReplayData Data { get; }

    /// <summary>Link's track through it (his place and picture each frame), to race it (<see cref="GameReplay.ShowGhost"/>); null when not kept.</summary>
    public GhostTrack Ghost { get; }

    /// <summary>Its start alone (a replay of no frame): played, the game goes there and the player plays from it.</summary>
    public ReplayRecord StartOnly() => new(new ReplayData { Fingerprint = Data.Fingerprint, Start = Data.Start }, Ghost);

    /// <summary>Its length in game frames (60 a second).</summary>
    public int Frames => Data.Frames.Count;

    /// <summary>
    /// Writes it to a file (".tfreplay"); a relative path is in the profile's replays folder. The file's full path,
    /// or null when it cannot be written.
    /// </summary>
    public string Save(string path)
    {
        string full = Path.IsPathRooted(path) ? path : Path.Combine(GameReplay.Folder, path);
        try
        {
            Data.Save(full);
            Ghost?.Save(GhostTrack.PathBeside(full));   // Link's track beside it
            return full;
        }
        catch (IOException) { return null; }
        catch (System.UnauthorizedAccessException) { return null; }
    }

    /// <summary>The replay as bytes (compressed), to send to another player (<see cref="FromBytes"/>).</summary>
    public byte[] ToBytes()
    {
        string tmp = Path.GetTempFileName(), ghost = GhostTrack.PathBeside(tmp);
        try
        {
            Save(tmp);
            byte[] replay = File.ReadAllBytes(tmp), track = File.Exists(ghost) ? File.ReadAllBytes(ghost) : System.Array.Empty<byte>();
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(replay.Length);
            w.Write(replay);
            w.Write(track.Length);   // Link's track with it (0: none)
            w.Write(track);
            return ms.ToArray();
        }
        finally
        {
            try { File.Delete(tmp); File.Delete(ghost); } catch (IOException) { }
        }
    }

    /// <summary>A replay from <see cref="ToBytes"/>'s bytes; null when they are not one.</summary>
    public static ReplayRecord FromBytes(byte[] bytes)
    {
        if (bytes == null || bytes.Length == 0)
            return null;
        string tmp = Path.GetTempFileName(), ghost = GhostTrack.PathBeside(tmp);
        try
        {
            var r = new BinaryReader(new MemoryStream(bytes));
            File.WriteAllBytes(tmp, r.ReadBytes(r.ReadInt32()));
            int track = r.ReadInt32();
            if (track > 0)
                File.WriteAllBytes(ghost, r.ReadBytes(track));
            return Load(tmp);
        }
        catch (EndOfStreamException) { return null; }
        finally
        {
            try { File.Delete(tmp); File.Delete(ghost); } catch (IOException) { }
        }
    }

    /// <summary>Reads a replay file (a relative path: in the profile's replays folder); null when it is not one.</summary>
    public static ReplayRecord Load(string path)
    {
        string full = Path.IsPathRooted(path) ? path : Path.Combine(GameReplay.Folder, path);
        try { return new ReplayRecord(ReplayData.Load(full), GhostTrack.Load(GhostTrack.PathBeside(full))); }
        catch (System.Exception ex) when (ex is IOException or InvalidDataException or System.UnauthorizedAccessException
                                              or System.Text.Json.JsonException or System.IO.EndOfStreamException)
        {
            Triforge.Diagnostics.GameLog.Log($"[REPLAY] {Path.GetFileName(full)} cannot be opened: {ex.Message}");
            return null;
        }
    }
}

/// <summary>
/// Replays (<c>Game.Replay</c>): recording the game from now, playing a replay back. The game is deterministic: a
/// replay gives every frame its recorded buttons (and whether the music played), the rest follows. A mod that wants
/// its part replayed keeps its state with the game's (its game file data, <c>Game.Random</c>) and reads the buttons
/// from the game's frames (<c>Game.Events.Input.Read</c>), never the keyboard or the clock.
/// <code>
/// Game.Replay.Record();
/// // later, once the race is run:
/// Game.Replay.StopRecording().Save("race.tfreplay");
/// var problems = Game.Replay.Play(ReplayRecord.Load("race.tfreplay"));
/// </code>
/// </summary>
public sealed class GameReplay
{
    /// <summary>The one GameReplay (<c>Game</c> gives it).</summary>
    internal static readonly GameReplay Instance = new();

    private GameReplay()
    {
        Replay.Ended += () => Ended.Raise();
        Triforge.Engine.Play.Rewind.Ended += () => Rewound.Raise();
    }

    /// <summary>The profile's replays folder.</summary>
    public static string Folder => Path.Combine(Triforge.ZeldaGame.GameFolders.Saves, "replays");

    /// <summary>A replay is being recorded.</summary>
    public bool IsRecording => Replay.Recording;

    /// <summary>A replay is being played (the player's buttons are not read).</summary>
    public bool IsPlaying => Replay.Playing;

    /// <summary>The frames recorded so far, or the frame of the replay played.</summary>
    public int Position => Replay.Position;

    /// <summary>The frames of the replay played (0 when none is).</summary>
    public int Length => Replay.Length;

    /// <summary>The replay played came to its end: the player has the game from there.</summary>
    public GameEvent Ended { get; } = new("Replay.Ended");

    /// <summary>
    /// The game as it is now, as a replay of no frame: played (<see cref="Play"/>) on another PC with the same game, it
    /// puts that game at this very moment (a race's start). Records nothing; a recording going on goes on.
    /// </summary>
    public ReplayRecord Moment() => new(new ReplayData { Fingerprint = SessionFingerprint.Current(), Start = Triforge.ZeldaGame.ZeldaRtl.CaptureState() });

    /// <summary>
    /// The last game frames kept for <see cref="Rewind"/> (60 a second; 0, as at the start: none, and it costs nothing).
    /// One number for all the mods: raise it to what yours needs, never lower what another asked.
    /// </summary>
    public int KeptForRewind { get => Triforge.Engine.Play.Rewind.Keep; set => Triforge.Engine.Play.Rewind.Keep = value; }

    /// <summary>The frames <see cref="Rewind"/> can go back now (they start again on the title and when a state is loaded).</summary>
    public int CanRewind => Game.Net.Session.IsConnected ? 0 : Triforge.Engine.Play.Rewind.Kept;

    /// <summary>The game is going back (<see cref="Rewind"/>).</summary>
    public bool IsRewinding => Triforge.Engine.Play.Rewind.Going;

    /// <summary>The game is back where <see cref="Rewind"/> was asked to go: the player has it from here.</summary>
    public GameEvent Rewound { get; } = new("Replay.Rewound");

    /// <summary>
    /// The player's own game goes back that many frames, shown backwards three times as fast as it was played, the
    /// game's sound off (a mod's files are heard). It goes to a moment kept (ten a second), never further than asked.
    /// Everything goes back: Link, his hearts and items, the enemies, the mods' sprites and game file data (what the
    /// song or the item that asks for it costs is taken in <see cref="Rewound"/>). Not what is written to the disk (the
    /// game file as last saved, the achievements earned). Each moment shown is a state loaded
    /// (<c>Game.Events.Game.StateLoaded</c>), so the achievements earned later are not clean.
    /// The frames it goes back; 0 when it cannot: nothing kept (<see cref="KeptForRewind"/>), a replay played or
    /// recorded, a game played together.
    /// </summary>
    public int Rewind(int frames) => Game.Net.Session.IsConnected ? 0 : Triforge.Engine.Play.Rewind.Go(frames);

    private GhostTrack _recording, _shown;
    private int _shownFrame;
    private PlayerColor _shownColor;

    /// <summary>Records from now on (a replay played stops), Link's track with it (<see cref="ReplayRecord.Ghost"/>).</summary>
    public void Record()
    {
        Replay.Record();
        _recording = new GhostTrack();
    }

    /// <summary>
    /// Shows Link's track of a replay over the game from now (its frame 0 now), in a player's color, where he was in
    /// the place Link is in: start the replay's start first (<see cref="ReplayRecord.StartOnly"/>) to race it.
    /// </summary>
    public void ShowGhost(GhostTrack track, PlayerColor color = PlayerColor.Blue)
    {
        (_shown, _shownFrame, _shownColor) = (track, 0, color);
    }

    /// <summary>Stops showing the track.</summary>
    public void HideGhost() => _shown = null;

    /// <summary>A track is shown (<see cref="ShowGhost"/>), not at its end yet.</summary>
    public bool IsShowingGhost => _shown != null && _shownFrame < _shown.Frames;

    /// <summary>After each frame: Link noted in the track recorded, the track shown moved on.</summary>
    internal void AfterFrame()
    {
        if (_recording != null)
        {
            if (Replay.Recording)
                _recording.Note();
            else
                _recording = null;
        }
        if (_shown != null && _shownFrame < _shown.Frames)
            _shown.Draw(_shownFrame++, _shownColor);
    }

    /// <summary>Stops recording: the replay, or null when none was recorded.</summary>
    public ReplayRecord StopRecording()
    {
        var ghost = _recording;
        _recording = null;
        return Replay.StopRecording() is { } r ? new ReplayRecord(r, ghost) : null;
    }

    /// <summary>
    /// Plays a replay from its start: the game goes back to the replay's start at once. The reasons it cannot be
    /// played (another version of the game, other mods...), in words for the player; empty when it plays.
    /// </summary>
    public IReadOnlyList<string> Play(ReplayRecord replay) =>
        replay == null ? new[] { "This is not a replay, or it cannot be opened with this game data (zelda_debug.log says why)." } : Replay.Play(replay.Data);

    /// <summary>Stops the replay played: the player has the game from here.</summary>
    public void StopPlaying() => Replay.StopPlaying();
}
