using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Triforge.Api;
using Triforge.Modding;
using Triforge.Presentation.Input;
using Triforge.Presentation.Ui;
using Triforge.ZeldaGame;

namespace Triforge.Host.Panel;

/// <summary>
/// The panel's first page with the mod Enhanced inventory: its ring of items, the mod's own screen, in place of the panel's. The
/// screen is made for a paused game and closes on each choice: it is there again at once, and made anew when Link has something new.
/// </summary>
internal sealed class PanelRing
{
    private const string kMod = "EnhancedInventory", kScreen = "RingScreen";

    private static ModEntry s_mod;
    private static Type s_screen;
    private static bool s_looked, s_failed;

    private bool _open;
    private double _still;
    private int _state;

    /// <summary>The mod is there and its ring on: the page is the ring's.</summary>
    public static bool There
    {
        get
        {
            if (!s_looked && ModLoader.AnyLoaded)
            {
                s_looked = true;
                s_mod = ModLoader.Entries.FirstOrDefault(e => e.Loaded && e.Mod.Id == kMod);
                s_screen = s_mod?.Assembly?.GetTypes().FirstOrDefault(t => t.Name == kScreen && typeof(ModHdScreen).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) != null);
            }
            return s_screen != null && !s_failed && Setting("Enabled");
        }
    }

    private static bool Setting(string name) => s_mod.Context.Settings.Get(name, true);

    /// <summary>Another page shows: the ring is closed.</summary>
    public void Leave()
    {
        if (_open)
            UiScreens.CloseBeside();
        _open = false;
    }

    /// <summary>After the game's frames: the ring's own update, with the finger on it.</summary>
    public void Update(double seconds, TouchPad.FingerState finger, float density)
    {
        // (as L and R in the game: Link free to act, the item on Y not in use)
        if (!WorldRegistry.Instance.IsPlaying || (Ram.joypad1H_last & 0x40) != 0)
            finger = default;
        _still = finger.Down || finger.Released ? 0 : _still + seconds;
        // something new, or another item on Y: the ring as it is now, unless it is the player who turns or closes it
        if (!_open || _still > 1 && State() != _state)
            Open(turning: false);
        if (!UiScreens.UpdateBeside(seconds, finger, density))
            Open(turning: true);
    }

    private void Open(bool turning)
    {
        _open = true;
        _state = State();
        var sounds = (Ram.sound_effect_1, Ram.sound_effect_2);   // (its sound as it opens: not here, where nobody opens it)
        try
        {
            var ring = (ModHdScreen)Activator.CreateInstance(s_screen, true);
            if (!turning)
                ring.Age = 1;   // (there already)
            UiScreens.OpenBeside(ring, keys: false);
        }
        catch (Exception ex)
        {
            ModLog.Write("ui", ModLogLevel.Error, $"{kMod} on the panel: {ex.Message}", ex.ToString());
            s_failed = true;
            _open = false;
        }
        finally { (Ram.sound_effect_1, Ram.sound_effect_2) = sounds; }
    }

    private static int State()
    {
        var hash = new HashCode();
        var bag = ItemRegistry.Instance;
        foreach (var item in bag.YItems)
            hash.Add(item.Level);
        foreach (var bottle in bag.Bottles)
            hash.Add(bottle.Content);
        foreach (var item in ModItemRegistry.Instance.Owned)
            hash.Add(item.FullId);
        hash.Add(bag.Equipped?.YItem);
        hash.Add(bag.EquippedBottle?.Number);
        hash.Add(ModItemRegistry.Instance.Equipped?.FullId);
        return hash.ToHashCode();
    }

    /// <summary>
    /// The mod draws its ring round Link, as large as its items ask, and what he wears beside it: here in the middle of what that
    /// leaves, all of it as large as the page allows.
    /// </summary>
    public static void Place(UiPainter p)
    {
        var bag = ItemRegistry.Instance;
        int items = bag.YItems.Count(i => i.Has && i.YItem != ItemId.Bottle) + bag.Bottles.Count(b => b.Content != BottleContent.None) + ModItemRegistry.Instance.Owned.Count;
        bool pages = bag.Inventory.Pages.Count > 0;
        // (the mod's measures: a slot is 60 wide and 8 from the next, or a little less, 80 the one chosen, whose name goes inside the ring; what is worn 314 wide,
        // 430 high; the pages' names above, the line at the foot)
        float ring = 2 * (Math.Max(124, items * 65 / MathF.Tau) + 48), worn = Setting("Equipment") ? 314 : 0, over = pages ? 58 : 8, foot = 44;
        p.S = Math.Min(p.Width / (ring + worn), p.Height / Math.Max(ring + over + foot, 430));
        // the game's picture as the mod sees it: Link where the ring's middle is to be
        int scale = Math.Max(1, (int)p.S);
        var (x, y) = PlayerCharacter.Instance.PictureCenter;
        float middle = (p.Width - worn * p.S) / 2 - (worn > 0 ? 1 : 0), high = (p.Height + (over - foot) * p.S) / 2;
        p.GameView = new Rectangle((int)middle - x * scale, (int)high - y * scale, p.GameWidth * scale, p.GameHeight * scale);
    }
}
