using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Triforge.ZeldaGame;

namespace Triforge.Engine.Play;

/// <summary>Where Link is at a moment: his room, or his area of the overworld (<see cref="kOutdoors"/> added), and his place there.</summary>
public readonly record struct TrackPoint(int Place, int X, int Y)
{
    private const int kOutdoors = 0x10000;

    public static TrackPoint Now => new(Ram.player_is_indoors != 0 ? Ram.dungeon_room_index : kOutdoors | Ram.overworld_screen_index, Ram.link_x_coord, Ram.link_y_coord);

    /// <summary>The same way still: in the same place, at most that many pixels apart.</summary>
    public bool Near(TrackPoint other, int pixels) => Place == other.Place && Math.Abs(X - other.X) <= pixels && Math.Abs(Y - other.Y) <= pixels;
}

/// <summary>A section of a benchmark: a stretch of a game, played from a state of its own.</summary>
public sealed class BenchmarkSection
{
    public string Name { get; set; } = "";
    /// <summary>The first begins it, the others go on from the one before.</summary>
    public List<ReplayPart> Parts { get; init; } = new();
    /// <summary>Its first frames that are played and not measured: the game gets going.</summary>
    public int Lead { get; init; }
    /// <summary>Where Link was after every <see cref="ReplayFile.HashEvery"/> of its frames.</summary>
    public List<TrackPoint> Track { get; init; } = new();

    /// <summary>All its frames, those not measured too.</summary>
    public int Frames => Parts.Sum(p => p.Frames.Count);
    public int Measured => Frames - Lead;
}

/// <summary>
/// A benchmark's playthrough (.tfbench): its sections, one after the other. The file is a replay (<see cref="ReplayFile"/>: the
/// states encrypted the same way) with one piece more, 'B', that says which of its parts are whose and where Link went.
/// </summary>
public sealed class BenchmarkRecording
{
    public const string Extension = ".tfbench";
    /// <summary>A section does not begin at the very frame its state is of: so many are played first.</summary>
    public const int MostLead = 60;

    private const int kVersion = 1;

    private sealed record About(int Version, string Name, string Text, SectionAbout[] Sections, bool Nameless = false);
    private sealed record SectionAbout(string Name, int Parts, int Lead, int[] Track);

    public string Name { get; set; } = "";
    /// <summary>What its maker says of it.</summary>
    public string Text { get; set; } = "";
    /// <summary>The names of its maker's files are not in it (<see cref="ZeldaGame.NameLanguages.WithoutNames"/>).</summary>
    public bool Nameless { get; set; }
    /// <summary>What it was made with.</summary>
    public ReplayAbout Made { get; set; } = new();
    public List<BenchmarkSection> Sections { get; init; } = new();

    public int Measured => Sections.Sum(s => s.Measured);

    /// <summary>What it plays, in a word that changes with it: two results compare only when it is the same.</summary>
    public string Id { get; private init; }

    public byte[] ToBytes()
    {
        var r = new ReplayRecording
        {
            About = Made,
            Benchmark = JsonSerializer.SerializeToUtf8Bytes(new About(kVersion, Name, Text,
                Sections.Select(s => new SectionAbout(s.Name, s.Parts.Count, s.Lead, s.Track.SelectMany(p => new[] { p.Place, p.X, p.Y }).ToArray())).ToArray(), Nameless)),
        };
        r.Parts.AddRange(Sections.SelectMany(s => s.Parts));
        return r.ToBytes();
    }

    /// <summary>A benchmark's file. InvalidDataException: it is none, it is damaged, or it cannot be opened here.</summary>
    public static BenchmarkRecording Read(byte[] file)
    {
        var r = ReplayFile.Read(file);
        if (r.Benchmark == null)
            throw new InvalidDataException("it is a replay, not a benchmark");
        try
        {
            var about = JsonSerializer.Deserialize<About>(r.Benchmark);
            if (about.Version > kVersion)
                throw new InvalidDataException("a benchmark of a newer version of the game");
            var b = new BenchmarkRecording { Name = about.Name ?? "", Text = about.Text ?? "", Nameless = about.Nameless, Made = r.About ?? new(), Id = Convert.ToHexString(SHA256.HashData(file))[..16] };
            int at = 0;
            foreach (var s in about.Sections)
            {
                var section = new BenchmarkSection { Name = s.Name ?? "", Parts = r.Parts.GetRange(at, s.Parts), Lead = s.Lead };
                for (int i = 0; i + 2 < s.Track.Length; i += 3)
                    section.Track.Add(new(s.Track[i], s.Track[i + 1], s.Track[i + 2]));
                if (s.Lead < 0 || section.Measured <= 0)
                    throw new InvalidDataException("the file is damaged");
                b.Sections.Add(section);
                at += s.Parts;
            }
            return b.Sections.Count != 0 ? b : throw new InvalidDataException("it has no section");
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or NullReferenceException) { throw new InvalidDataException("the file is damaged"); }
    }
}
