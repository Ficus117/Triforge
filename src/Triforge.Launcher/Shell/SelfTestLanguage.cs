using System;
using System.Collections.Generic;
using System.IO;
using Triforge.Launcher.Model;

namespace Triforge.Launcher.Shell;

/// <summary>The tests' check of the languages (SelfTest): a translator's file added, read, spoken and taken away; the system's language.</summary>
internal static class SelfTestLanguage
{
    private const string File = """
        msgid ""
        msgstr ""
        "Content-Type: text/plain; charset=UTF-8\n"
        "X-Name: Essai\n"

        #. the launcher
        msgid "Play"
        msgstr "Jouer"

        msgid ""
        "Two lines:\n"
        "a \"quoted\" word"
        msgstr ""
        "Deux lignes :\n"
        "un mot \"entre guillemets\""

        #, fuzzy
        msgid "Settings"
        msgstr "Peut-être"

        msgid "{0} of {1}"
        msgstr "{2} sur {1}"

        msgid "{0} mods"
        msgstr "{0 mods"

        msgid "Home"
        msgstr ""
        """;

    public static void Run(Action<string, bool> check)
    {
        string was = LauncherSettings.Current.Language, system = Languages.System, file = Path.Combine(Path.GetTempPath(), "tf_selftest_language.po");
        try
        {
            System.IO.File.WriteAllText(file, File);
            Languages.Add(file, "zz.po");
            check("a language added: chosen, by its own name", Languages.Current is { Code: "zz", Name: "Essai" } l && Languages.IsOwn(l));
            var words = Language.Read(Languages.Current.File);
            check("its words, over several lines and with quotes", words.GetValueOrDefault("Play") == "Jouer"
                                                                    && words.GetValueOrDefault("Two lines:\na \"quoted\" word") == "Deux lignes :\nun mot \"entre guillemets\"");
            check("not the unsure ones, the empty ones, those that could not be written", words.Count == 2);
            Languages.Tell();
            check("the program speaks it, in English what is not translated", Language.Say("Play") == "Jouer" && Language.Say("Settings") == "Settings");
            Languages.Choose("en");
            check("English chosen", Languages.Current == null);
            var some = new List<Language.Choice> { new("es", "Español", ""), new("pt-BR", "Português (Brasil)", "") };
            check("the system's language, or a close one", Language.For(some, "es-MX")?.Code == "es" && Language.For(some, "pt-br")?.Code == "pt-BR"
                                                             && Language.For(some, "pt")?.Code == "pt-BR" && Language.For(some, "fr-FR") == null);
            Languages.Choose("zz");
            Languages.RemoveOwn();
            check("the language added, taken away", !Languages.All.Exists(c => c.Code == "zz") && LauncherSettings.Current.Language == null);
        }
        finally
        {
            System.IO.File.Delete(file);
            Languages.System = system;
            Languages.Choose(was);
            Languages.Tell();
        }
    }
}
