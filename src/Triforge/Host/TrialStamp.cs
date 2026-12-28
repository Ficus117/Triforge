using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Triforge.Presentation.Ui;

namespace Triforge.Host;

/// <summary>
/// A version made to be tried by a few players (1.0.6-trial1) says so: on the title screen, and on the second screen with
/// what that screen is and does, so that one look tells whether it works. An ordinary version: nothing of it shows.
/// </summary>
internal static class TrialStamp
{
    /// <summary>Its number ("1"); null: an ordinary version.</summary>
    public static string Number { get; } = CrashReport.Version.Split("-trial") is [_, var n] ? n : null;

    private static string Name => $"Triforge {CrashReport.Version.Split('-')[0]}, trial {Number}";

    /// <summary>Once the game's lines of options are there: the one of the second screen says which screens were found.</summary>
    public static void Begin()
    {
        if (Number == null || Presentation.Settings.GameSettings.All.FirstOrDefault(s => s.Key == "SecondScreen") is not { } line)
            return;
        line.Help = "The hearts, the items and the map on the device's other screen. Always tries any screen it finds. The screens here:";
        line.HelpNote = () => SecondScreen.Screens is { } found ? "\n" + string.Join("\n", found()) : "";
    }

    /// <summary>Over the game's picture, while Link is not in the game.</summary>
    public static void Draw(SpriteBatch batch, GraphicsDevice gd, bool playing)
    {
        if (Number != null && !playing)
            UiScreens.PaintPart(batch, gd, p => p.Text(Name, 12 * p.S, p.Height - p.LineHeight(UiTextSize.Small) - 8 * p.S, UiTheme.Dim, UiTextSize.Small));
    }

    /// <summary>On the second screen, under the logo: its name, its pace, and whether it feels a finger.</summary>
    public static void OnPanel(UiPainter p, float y)
    {
        if (Number == null || SecondScreen.Size == Point.Zero)   // (under the game, on a phone held upright)
            return;
        string touch = SecondScreen.Touches;
        foreach (var (text, color) in new[]
        {
            (Name, UiTheme.Gold), (SecondScreen.Pace, UiTheme.Text),
            (touch == "none" ? "Touch this screen anywhere" : "Touched " + touch, touch == "none" ? UiTheme.Dim : UiTheme.Ok),
        })
        {
            p.TextCentered(text, p.Width / 2f, y, color);
            y += p.LineHeight(UiTextSize.Normal) * 1.4f;
        }
    }
}
