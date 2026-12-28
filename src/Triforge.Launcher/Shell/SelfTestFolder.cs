using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Triforge.Launcher.Model;

namespace Triforge.Launcher.Shell;

/// <summary>
/// The tests' check of the profiles' folder (SelfTest): one chosen on a cloud drive (a folder of this computer here; --TF_CLOUD=DIR, to have
/// it on another disk), the profiles copied there and back, one still coming, one open or played on another computer, the drive gone.
/// </summary>
internal static class SelfTestFolder
{
    public static void Run(Action<string, bool> check)
    {
        string at = LaunchArgs.Get("TF_CLOUD") is { Length: > 0 } given ? Path.GetFullPath(given) : Path.Combine(Path.GetTempPath(), "tf_selftest_cloud");
        string drive = Path.Combine(at, "Drive"), deleted = Path.Combine(ProfileStore.LauncherFolder, "deleted");
        if (Directory.Exists(at))
            Directory.Delete(at, true);
        Directory.CreateDirectory(drive);
        var kept = Directory.Exists(deleted) ? Directory.GetDirectories(deleted) : Array.Empty<string>();
        string[] Names() => ProfileStore.All.Select(p => p.Name).ToArray();
        bool Refused(Action act)
        {
            try { act(); return false; }
            catch (InvalidOperationException) { return true; }
        }
        var names = Names();
        string own = ProfileStore.OwnFolder, selected = ProfileStore.Selected.Name;
        var ids = ProfileStore.All.Select(p => p.Id).ToArray();
        long bytes = Size(own);

        var empty = ProfileStore.LookAt(drive);
        File.WriteAllText(Path.Combine(drive, "a letter.txt"), "...");
        var place = ProfileStore.LookAt(drive);
        check("a folder: an empty one as it is, one with other things gets a Triforge folder", empty.Folder == drive && place.Folder == Path.Combine(drive, "Triforge") && place.There.Count == 0 && !Directory.Exists(place.Folder));
        check("Triforge's own folders and a profile's: refused", Refused(() => ProfileStore.LookAt(Path.GetDirectoryName(own))) && Refused(() => ProfileStore.LookAt(ProfileStore.All[0].Folder)));

        double seen = 0;
        ProfileStore.Use(place.Folder, true, f => seen = f);
        ProfileStore.Reload();
        check($"the profiles ({names.Length}) are in the folder chosen, the same one shown", ProfileStore.IsShared && ProfileStore.ProfilesFolder == place.Folder && Names().SequenceEqual(names)
              && ProfileStore.All.Select(p => p.Id).SequenceEqual(ids) && ProfileStore.Selected.Name == selected && Size(place.Folder) == bytes && seen > 0.99);
        check("this computer's own: among the removed things", !Directory.GetDirectories(own).Any(d => ids.Contains(Path.GetFileName(d))) && Directory.GetDirectories(deleted).Length == kept.Length + names.Length);

        // one the cloud drive has not brought whole: no profile yet, nothing written in it
        string half = Path.Combine(place.Folder, "half");
        Directory.CreateDirectory(Path.Combine(half, "Mods"));
        ProfileStore.Reload();
        check("a profile still coming: not shown, not touched, told", ProfileStore.Find("half") == null && ProfileStore.Coming == 1 && Directory.GetFileSystemEntries(half).Length == 1 && ProfileStore.LookAt(place.Folder) is { Coming: 1 });
        Directory.Delete(half, true);

        // played on the other computer
        var p = ProfileStore.All.First(x => File.Exists(Path.Combine(x.SavesFolder, "sram.dat")));
        string me = LauncherSettings.ThisComputer(), sram = Path.Combine(p.SavesFolder, "sram.dat");
        SharedProfile.Trouble Trouble(string who) => SharedProfile.Look(p.Folder, who).What;
        bool free = Trouble(me) == SharedProfile.Trouble.None;
        SharedProfile.Begins(p.Folder, "the-other");
        check("a profile open on another computer: told, not to that one", free && Trouble(me) == SharedProfile.Trouble.Open && Trouble("the-other") == SharedProfile.Trouble.None);
        SharedProfile.Ends(p.Folder, "the-other");
        free = Trouble(me) == SharedProfile.Trouble.None;
        byte[] now = File.ReadAllBytes(sram), before = (byte[])now.Clone();
        before[100] ^= 1;
        File.WriteAllBytes(sram, before);
        var late = SharedProfile.Look(p.Folder, me);
        File.WriteAllBytes(sram, now);
        check("its game over: free, once all its files are here", free && late is { What: SharedProfile.Trouble.Coming, Files: 1 } && Trouble(me) == SharedProfile.Trouble.None);
        SharedProfile.Begins(p.Folder, me);
        bool open = Trouble("the-other") == SharedProfile.Trouble.Open;
        ProfileStore.TellOthers(p);   // (the game ended badly here)
        check("this computer's game: told to the others, over too", open && Trouble("the-other") == SharedProfile.Trouble.None);
        using (var shared = new MemoryStream())
        {
            ProfileStore.Export(p, shared);
            shared.Position = 0;
            var copy = ProfileStore.Duplicate(p);
            check("the note stays in it: not in a copy, not in a shared profile", File.Exists(Path.Combine(p.Folder, SharedProfile.NoteName)) && !File.Exists(Path.Combine(copy.Folder, SharedProfile.NoteName))
                  && new ZipArchive(shared).Entries.All(e => e.FullName != SharedProfile.NoteName));
            ProfileStore.Delete(copy);
            ProfileStore.Reload();
            check("a profile of that folder deleted: among the removed things", !Directory.Exists(copy.Folder) && Directory.GetDirectories(deleted).Any(d => d.EndsWith("profile-" + copy.Id) && File.Exists(Path.Combine(d, Profile.FileName))));
        }

        // the drive unplugged
        Directory.Move(drive, drive + "-gone");
        ProfileStore.Reload();
        check("the drive gone: said, no profile made, nor its folder", ProfileStore.IsMissing && ProfileStore.All.Count == 0 && Refused(() => ProfileStore.Create("x")) && !Directory.Exists(drive));
        Directory.Move(drive + "-gone", drive);
        ProfileStore.Reload();
        check("the drive back: the profiles too, the same one shown", !ProfileStore.IsMissing && Names().SequenceEqual(names) && ProfileStore.Selected.Name == selected);

        // back on this computer, then the folder again as another computer finds it
        ProfileStore.Use(own, true);
        ProfileStore.Reload();
        check("back on this computer: the profiles copied, those of the folder still there", !ProfileStore.IsShared && Names().SequenceEqual(names) && ProfileStore.All.Select(x => x.Id).SequenceEqual(ids)
              && Size(own) == bytes && ProfileStore.LookAt(place.Folder).There.SequenceEqual(names) && !ProfileStore.All.Any(x => File.Exists(Path.Combine(x.Folder, SharedProfile.NoteName))));
        ProfileStore.Use(place.Folder, false);
        bool there = Names().SequenceEqual(names);
        ProfileStore.Use(own, false);
        check("the folder's profiles alone, then this computer's: none moved", there && Names().SequenceEqual(names) && Size(own) == bytes);
        ProfileStore.Use(place.Folder, true);
        check("both together: the names told apart", ProfileStore.All.Count == names.Length * 2 && Names().Distinct(StringComparer.CurrentCultureIgnoreCase).Count() == names.Length * 2);

        // the test copy as it was
        foreach (var x in ProfileStore.All.Where(x => names.Contains(x.Name)).ToList())
            Directory.Delete(x.Folder, true);
        ProfileStore.Reload();
        foreach (var x in ProfileStore.All)
        {
            x.Name = names.First(n => x.Name.StartsWith(n, StringComparison.CurrentCultureIgnoreCase) && x.Name.Length <= n.Length + 2);
            x.Save();
            Directory.Move(x.Folder, Path.Combine(place.Folder, ids[Array.IndexOf(names, x.Name)]));
        }
        ProfileStore.Reload();
        ProfileStore.Use(own, true);
        Directory.Delete(at, true);
        foreach (string d in Directory.GetDirectories(deleted).Except(kept))
            Directory.Delete(d, true);
        check("the test's profiles as they were", !ProfileStore.IsShared && Names().SequenceEqual(names));
    }

    // (what the profiles hold: their files, but the note about who plays them, the launcher's own lines and the debug profile)
    private static long Size(string folder) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .Where(f => Path.GetFileName(f) is not (SharedProfile.NoteName or Profile.FileName) && !Path.GetRelativePath(folder, f).StartsWith("Debug", StringComparison.OrdinalIgnoreCase)).Sum(f => new FileInfo(f).Length);
}
