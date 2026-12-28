using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>
/// The options' "Hold L or R to choose": Link's items in a line while the button is down (<see cref="Hud.ItemLineOpen"/>), the one on Y in the
/// middle, larger, between two arrows, its name under it; the others on both sides, as many as the picture has room for.
/// </summary>
internal static class ItemLine
{
    private const int Small = 20, Large = 24, Step = Small + 2, Beside = Large / 2 + 10;   // (from the middle to the first of the others)
    private const int Top = 66;   // under the HUD, over Link

    private static ModImage s_box, s_chosen, s_left, s_right;
    private static ModHudPart s_part;   // (all of it at the HUD's size, as one)

    /// <summary>After a game frame.</summary>
    public static void Draw()
    {
        if (s_part != null)
            s_part.Shown = false;
        if (!Hud.ItemLineOpen || Hud.LineItems() is not { Count: > 0 } items)
            return;
        var g = GraphicsRegistry.Instance;
        var bag = ItemRegistry.Instance;
        const uint grey = 0xff787878, white = 0xfff8f8f8, gold = 0xff00ade7;
        int others = items.Count - 1, half = 128 + GameView.Instance.Current.Sides, room = (half - Beside - 2) / Step;
        int right = System.Math.Min(others - others / 2, room), left = System.Math.Min(others / 2, room);
        for (int i = 1; i <= right; i++)
            Item(items[i], 128 + Beside + (i - 1) * Step);
        for (int i = 1; i <= left; i++)
            Item(items[^i], 128 - Beside - Small - (i - 1) * Step);
        g.DrawHud(s_chosen ??= Box(Large, white, gold), 0, 128 - Large / 2, Top);
        g.DrawHud(bag.HudItemIcon(items[0]), 0, 128 - 8, Top + (Large - 16) / 2);
        if (others > 0)
        {
            g.DrawHud(s_left ??= Arrow(-1), 0, 128 - Large / 2 - 8, Top + Large / 2 - 5);
            g.DrawHud(s_right ??= Arrow(1), 0, 128 + Large / 2 + 2, Top + Large / 2 - 5);
        }
        var name = bag.HudItemName(items[0]);
        var written = Written(name);
        g.DrawHud(name, 0, 128 - written.X - written.Width / 2, Top + Large + 3 - written.Y);

        int side = System.Math.Max(Large / 2 + 8, Beside + System.Math.Max(left, right) * Step);
        s_part ??= HudDrawings.Instance.AddPart("ItemLine", Presentation.Ui.EngineTexts.HudItemLine.Text, 0, 0, 0, 0);
        s_part.Area = new Box(128 - side, Top, side * 2, Large + 3 + written.Height);
        s_part.Shown = true;

        void Item(int item, int x)
        {
            g.DrawHud(s_box ??= Box(Small, grey, 0), 0, x, Top + (Large - Small) / 2);
            g.DrawHud(bag.HudItemIcon(item), 0, x + 2, Top + (Large - 16) / 2);
        }
    }

    // The box of what is drawn of a picture.
    private static Box Written(ModImage image)
    {
        int left = image.FrameWidth, top = image.FrameHeight, right = 0, bottom = 0;
        for (int y = 0; y < image.FrameHeight; y++)
            for (int x = 0; x < image.FrameWidth; x++)
                if ((image.Pixels.Pixels[y * image.Pixels.Width + x] & 0x8000) != 0)
                    (left, top, right, bottom) = (System.Math.Min(left, x), System.Math.Min(top, y), System.Math.Max(right, x + 1), System.Math.Max(bottom, y + 1));
        return right == 0 ? default : new Box(left, top, right - left, bottom - top);
    }

    // A black box with round corners: a line around it, a second one inside it (0: none).
    private static ModImage Box(int size, uint line, uint second)
    {
        var px = new uint[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int ex = System.Math.Min(x, size - 1 - x), ey = System.Math.Min(y, size - 1 - y);
                px[y * size + x] = ex + ey == 0 ? 0 : ex == 0 || ey == 0 || ex + ey == 2 ? line : second != 0 && (ex == 1 || ey == 1) ? second : 0xff000000;
            }
        return new ModImage(size, size, px);
    }

    // An arrow of six pixels by ten, with a dark line around it.
    private static ModImage Arrow(int way)
    {
        const int w = 6, h = 10;
        var px = new uint[w * h];
        bool In(int x, int y) => x is >= 1 and <= 4 && y is >= 1 and <= 8 && System.Math.Min(y - 1, 8 - y) >= 4 - x;   // (its point at the left)
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int at = way < 0 ? x : w - 1 - x;
                px[y * w + x] = In(at, y) ? 0xfff8f8f8 : In(at - 1, y) || In(at + 1, y) || In(at, y - 1) || In(at, y + 1) ? 0xff000000 : 0;
            }
        return new ModImage(w, h, px);
    }
}
