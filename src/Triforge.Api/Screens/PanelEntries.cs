using System;
using System.Linq;
using Triforge.Api;
using Triforge.Presentation.Ui;
namespace Triforge.Modding;
internal interface IPanelEntry { string Label { get; } UiScreen Make(); }
internal static class PanelEntries
{
    private sealed record Entry(ModMenuEntry Of) : IPanelEntry
    {
        public string Label => Of.Label;
        public UiScreen Make() => Of.Build != null ? new ModMenuScreen(Of.Build(), Of.Mod) : Of.OpenHd?.Invoke();
    }
    public static IPanelEntry Find(string ask)
    {
        var all = ModLoader.MenuEntries.ToList();
        Console.WriteLine("PANEL entries: " + string.Join(", ", all.Select(m => m.Mod.Id + "/" + m.Label)));
        var m = all.Find(m => m.Mod.Id + "/" + m.Label == ask);
        return m == null ? null : new Entry(m);
    }
}
