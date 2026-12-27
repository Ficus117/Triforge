using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Triforge.Diagnostics;
using Triforge.Engine.Settings;
using Triforge.Host.Panel;
using Triforge.Host.Rendering;
using Triforge.Presentation.Input;
using Triforge.Presentation.Ui;
using Triforge.ZeldaGame;

namespace Triforge.Host;

/// <summary>
/// The panel beside the game's picture: the hearts and the counters, the items (touched, they go on Y), the map. On the
/// second screen of a device that has two (<see cref="SecondScreen"/>), else under the picture on a phone held upright
/// (<see cref="Upright"/>). It is drawn into a picture of its own a few times a second, and that picture shown.
/// </summary>
internal sealed class SidePanel
{
    private const int kEvery = 66;   // milliseconds between two drawings: nothing on it moves fast

    private readonly PanelPainter _painter = new();
    private RenderTarget2D _picture;
    private long _drawn;
    private bool _touched, _fresh;
    private Rectangle _under;        // its place in the window, under the picture (empty: not there)

    /// <summary>The game's HUD shows on the panel, and the player wants it there only.</summary>
    public static bool HasHud { get; private set; }

    private static Point Second => SettingsStore.General.Display.SecondScreen == SecondScreenMode.Never || SecondScreen.Show == null ? Point.Zero : SecondScreen.Size;

    /// <summary>Link is in the game (not the title, the choice of the game file, the ending).</summary>
    private static bool Playing => SettingsStore.CurrentFile != 0 && Ram.main_module_index is >= 0x06 and < 0x19 and not 0x14;

    /// <summary>Once an update, after the fingers are read: where the panel is, and what is touched on it.</summary>
    public void Update(Viewport window, int gameWidth, int gameHeight)
    {
        var second = Second;
        _under = second == Point.Zero && Upright.Is(window.Width, window.Height)
            ? Upright.Parts(window.Width, window.Height, gameWidth, gameHeight).Panel : Rectangle.Empty;
        bool shown = second != Point.Zero || PanelPainter.Fits(_under.Size);
        WorldMapArt.OnPanel = shown;
        HasHud = shown && Playing && SettingsStore.General.Display.HudOnPanel;

        bool free = Playing && !UiScreens.IsOpen && !Api.ModScreens.Instance.IsOpen;
        while (SecondScreen.TakeTouch(out var at))
            if (_place.Contains(at) && UiScreens.Hosted != null) { _tap = at - _place.Location; _touched = true; }
            else
            if (free && second != Point.Zero)
                _touched |= _painter.Touch(at);
        if (free && TouchPad.Finger is { Pressed: true } finger && _under.Contains(finger.At))
            _touched |= _painter.Touch(finger.At.ToPoint() - _under.Location);
    }

    private Modding.IPanelEntry _entry;
    private Rectangle _place;
    private Point? _tap;
    private byte _seen; private long _last; private bool _was;
    private double _ms; private int _n;

    // PROTOTYPE: --TF_PANELPAGE=Mod/Label
    private void Host(Point second)
    {
        if (LaunchArgs.Get("TF_PANELPAGE") is not { } ask || !Playing) return;
        _entry ??= Modding.PanelEntries.Find(ask);
        if (_entry == null) return;
        if (UiScreens.IsOpen != _was) Console.WriteLine($"main screen open: {_was = UiScreens.IsOpen} {UiScreens.TopName}");
        if (UiScreens.Hosted == null) { UiScreens.Hosted = _entry.Make(); UiScreens.HostedZoom = float.Parse(LaunchArgs.Get("TF_PANELZOOM") ?? "1", System.Globalization.CultureInfo.InvariantCulture); _last = Environment.TickCount64; }
        if (_seen == Ram.frame_counter && _tap == null) return;
        _seen = Ram.frame_counter;
        long now = Environment.TickCount64;
        UiScreens.UpdateHosted((now - _last) / 1000.0, _tap);
        (_last, _tap) = (now, null);
        if (UiScreens.Hosted is { Age: > 6 } && LaunchArgs.Has("TF_GIVELAMP") && Ram.link_item_torch == 0) { Ram.link_item_torch = 1; Console.WriteLine("lamp given"); }
    }

    /// <summary>Before the game's picture: the panel's own drawn again when it is time.</summary>
    public void Prepare(GraphicsDevice gd, SpriteBatch batch, ShaderPipeline shaders)
    {
        var second = Second;
        Host(second);
        var size = second != Point.Zero ? second : _under.Size;
        if (size.X < 16 || size.Y < 16)
        {
            _picture?.Dispose();
            _picture = null;
            return;
        }
        long now = Environment.TickCount64;
        bool resized = _picture == null || _picture.Width != size.X || _picture.Height != size.Y || _picture.IsContentLost;
        if (!resized && !_touched && now - _drawn < kEvery)
            return;
        (_drawn, _touched, _fresh) = (now, false, true);
        if (resized)
        {
            _picture?.Dispose();
            _picture = new RenderTarget2D(gd, size.X, size.Y, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        }
        try
        {
            var view = _painter.MapWanted(size, Playing);
            var ground = view is { } wanted ? shaders.PanelMap(wanted) : null;
            gd.SetRenderTarget(_picture);
            gd.Clear(UiTheme.Top);
            _painter.Extra = _entry?.Label;
            UiScreens.PaintPart(batch, gd, p => _painter.Draw(p, Playing, view, ground));
            if (UiScreens.Hosted != null && _painter.OnExtra && Playing)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                UiScreens.DrawHosted(batch, gd, _place = _painter.ExtraPlace);
                _ms += System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                if (++_n % 30 == 0) { Console.WriteLine($"HOSTED draw {_ms / 30:0.00} ms avg"); _ms = 0; }
            }
            else _place = Rectangle.Empty;
        }
        catch (Exception ex) { GameLog.LogOnce("panel", $"the panel beside the game: {ex.Message}\n{ex.StackTrace}"); }
        finally { gd.SetRenderTarget(null); }
    }

    /// <summary>After the game's picture: the panel under it, or on the second screen.</summary>
    public void Show(GraphicsDevice gd, SpriteBatch batch)
    {
        if (_picture == null)
            return;
        if (Second != Point.Zero)
        {
            if (_fresh)
                _fresh = !SecondScreen.Show(gd, batch, _picture);
            return;
        }
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
        batch.Draw(_picture, _under, Color.White);
        batch.End();
    }
}
