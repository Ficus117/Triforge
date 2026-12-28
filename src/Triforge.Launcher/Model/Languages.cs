using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Triforge.Launcher.Model;

/// <summary>
/// The language of the launcher and of the menus Triforge adds to the game (Settings): English, or one there is a file for (Language), in
/// the program's folder or the player's own, dropped on the launcher (a translator tries it that way): theirs first.
/// </summary>
internal static class Languages
{
    /// <summary>The system's ("pt-BR"), as the page says it: the one spoken until the player chooses.</summary>
    public static string System { get; set; } = "en";

    private static string OwnFolder => Path.Combine(ProfileStore.LauncherFolder, Language.FolderName);

    public static List<Language.Choice> All => Language.In(OwnFolder, Path.Combine(GameInstall.Folder ?? AppContext.BaseDirectory, Language.FolderName));

    /// <summary>The one spoken; null: English.</summary>
    public static Language.Choice Current
    {
        get
        {
            var all = All;
            return LauncherSettings.Current.Language is { Length: > 0 } chosen
                ? all.FirstOrDefault(l => l.Code.Equals(chosen, StringComparison.OrdinalIgnoreCase))
                : Language.For(all, System);
        }
    }

    public static bool IsOwn(Language.Choice l) => l != null && Path.GetDirectoryName(l.File)!.Equals(OwnFolder, StringComparison.OrdinalIgnoreCase);

    public static void Choose(string code)
    {
        LauncherSettings.Current.Language = code;
        LauncherSettings.Current.Save();
    }

    /// <summary>A player's own file: kept, and chosen.</summary>
    public static void Add(string file, string name)
    {
        if (Language.Read(file).Count == 0)
            throw new InvalidDataException("There is no translation in this file.");
        Directory.CreateDirectory(OwnFolder);
        File.Copy(file, Path.Combine(OwnFolder, Path.GetFileName(name)), true);
        Choose(Path.GetFileNameWithoutExtension(name));
    }

    /// <summary>The player's own file for the language spoken, taken away.</summary>
    public static void RemoveOwn()
    {
        if (Current is { } l && IsOwn(l))
            File.Delete(l.File);
        Choose(null);
    }

    /// <summary>What the page needs: the one spoken, its words, those there are. The system's own dialogs speak it too.</summary>
    public static object Tell() => Tell(Current);

    public static object Tell(Language.Choice l)
    {
        Language.Speak(l?.File);
        return new
        {
            code = l?.Code ?? "en", own = IsOwn(l), choices = All.Select(c => new { code = c.Code, name = c.Name, own = IsOwn(c) }).ToArray(),
            words = l == null ? Array.Empty<string[]>() : Language.All(l.File).Select(w => new[] { w.Key, w.Value }).ToArray(),
        };
    }
}
