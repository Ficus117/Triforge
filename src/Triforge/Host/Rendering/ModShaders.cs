using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Triforge.Presentation;
using Triforge.Presentation.Hd;
using Triforge.ZeldaGame;

namespace Triforge.Host.Rendering;

/// <summary>
/// The mods' shaders (<see cref="ShaderFx"/>) on the graphics card: their files read, which of them this picture has, the engine's
/// values and maps given to those that use them, the pictures they draw for one another. <see cref="ShaderPipeline"/> draws those of
/// the picture's steps with its own passes. One that fails is told in the mods' log and left out: the engine's step comes back.
/// </summary>
public sealed class ModShaders
{
    /// <summary>What the name of a mod's pass begins with, among the pipeline's.</summary>
    private const string kMark = "mod:";

    // One of them as read: its effect, and what it asks of the engine
    private sealed class Loaded
    {
        public FxShader Fx;
        public Effect Effect;
        public int Version;
        public string Pass;                                // its name among the pipeline's passes
        public bool Light, Water, Depths, Ripples, Before; // the engine's maps it reads, its own last picture
        public RenderTarget2D Now, Last;                   // (a map's picture, and the one before)
        public uint Frame;
        public Vector2 Origin;
        public readonly HashSet<string> Unknown = new();
    }

    private readonly GraphicsDevice _gd;
    private readonly HdLayers _hd;
    private readonly Dictionary<FxShader, Loaded> _loaded = new();
    private readonly List<Loaded> _passes = new(), _maps = new();   // this picture's
    private readonly List<KeyValuePair<string, object>> _values = new();
    private readonly VertexPositionColorTexture[] _quad = new VertexPositionColorTexture[4];
    private static readonly short[] kQuadIndices = { 0, 1, 2, 2, 1, 3 };
    private readonly Vector4[] _ripples = new Vector4[HdScene.kMaxRipples];
    private Texture2D _none;

    internal ModShaders(GraphicsDevice gd, HdLayers hd) => (_gd, _hd) = (gd, hd);

    /// <summary>Some are drawn over this picture.</summary>
    public bool Any => _passes.Count != 0;
    /// <summary>They need the scene (where the view is, what the place is) and the light map or the water's maps.</summary>
    public bool NeedScene { get; private set; }
    public bool NeedLight { get; private set; }
    public bool NeedWater { get; private set; }
    public bool NeedDepths { get; private set; }

    /// <summary>While the game loads: those that are on, read and drawn once.</summary>
    public void Warm()
    {
        foreach (var fx in ShaderFx.All)
            if (fx.On)
                Get(fx);
    }

    /// <summary>Which are drawn over the picture to come. <paramref name="on"/>: the additions are on; <paramref name="world"/>: it
    /// is the world, not a map; <paramref name="map"/>: it is the HD world map.</summary>
    public void Choose(bool on, bool world, bool map)
    {
        _passes.Clear();
        _maps.Clear();
        NeedScene = NeedLight = NeedWater = NeedDepths = HdScene.WantsRipples = false;
        if (!on)
            return;
        world &= HdScene.InWorld();
        foreach (var fx in ShaderFx.All)
        {
            bool anywhere = fx.Step == FxStep.Screen || fx.Step == FxStep.Hud && fx.Place == FxPlace.After;
            bool shown = fx.Step == FxStep.Map && fx.Map == null ? map : world || anywhere && fx.Map == null;
            if (!fx.On || !shown || Get(fx) is not { } s)
                continue;
            (fx.Map != null ? _maps : _passes).Add(s);
            NeedScene |= world;
            NeedLight |= world && s.Light;
            NeedWater |= world && (s.Water || fx.Map == null && fx.Step == FxStep.Water);
            NeedDepths |= world && s.Depths;
            HdScene.WantsRipples |= world && s.Ripples;
        }
    }

    /// <summary>One of them is drawn at the HD water's step.</summary>
    internal bool AtWater => _passes.Exists(s => !s.Fx.Failed && s.Fx.Step == FxStep.Water);

    /// <summary>One of them is drawn in this step's place.</summary>
    internal bool Takes(FxStep step) => _passes.Exists(s => !s.Fx.Failed && s.Fx.Step == step && s.Fx.Place == FxPlace.Instead);

    /// <summary>The passes of a step at that place, in the order they were added; in its place, the last one alone.</summary>
    internal IReadOnlyList<string> At(FxStep step, FxPlace place)
    {
        if (_passes.Count == 0)
            return Array.Empty<string>();
        var found = new List<string>();
        foreach (var s in _passes)
        {
            if (s.Fx.Step != step || s.Fx.Place != place || s.Fx.Failed || step == FxStep.Water && !_hd.HasWater)
                continue;
            if (place == FxPlace.Instead)
                found.Clear();
            found.Add(s.Pass);
        }
        return found;
    }

    public static bool IsMods(string pass) => pass.StartsWith(kMark, StringComparison.Ordinal);

    // ---- reading

    private Loaded Get(FxShader fx)
    {
        _loaded.TryGetValue(fx, out var s);
        if (s != null && s.Version == fx.Version)
            return fx.Failed ? null : s;
        int version = fx.Version;
        s ??= new Loaded { Fx = fx, Pass = kMark + _loaded.Count };
        s.Version = version;
        _loaded[fx] = s;
        fx.Failed = false;
        Effect made = null;
        try
        {
            byte[] file = File.ReadAllBytes(fx.Path);
            if (file.Length < 10 || file[0] != 'M' || file[1] != 'G' || file[2] != 'F' || file[3] != 'X')
                throw new InvalidDataException("not a shader compiled by MonoGame's effect compiler (mgfxc, /Profile:OpenGL)");
            made = new Effect(_gd, ShaderFx.Prepared?.Invoke(file) ?? file);
            if (made.Parameters["MatrixTransform"] == null)
                throw new InvalidDataException("no vertex shader using MatrixTransform: write its technique with TECHNIQUE, of Triforge.fxh");
            EffectWarmup.Draw(_gd, made);   // (the driver compiles it at its first drawing: what it refuses is known now)
        }
        catch (Exception ex)
        {
            made?.Dispose();
            WindowPicture.Set(_gd);
            Fail(s, "reading it", ex);
            return null;
        }
        s.Effect?.Dispose();
        s.Effect = made;
        s.Unknown.Clear();
        bool Reads(params string[] names) => Array.Exists(names, n => made.Parameters[n] != null);
        s.Light = Reads("LightMapTexture", "LayerTexture");
        s.Depths = Reads("WaterDeepTexture", "WaterShallowTexture");
        s.Water = s.Depths || Reads("WaterInfoTexture", "WaterTintTexture", "WaterReflectionTexture");
        s.Ripples = Reads("Ripples");
        s.Water |= s.Ripples;
        s.Before = Reads("PreviousTexture");
        return s;
    }

    private void Fail(Loaded s, string what, Exception ex)
    {
        s.Fx.Failed = true;
        s.Fx.Report?.Invoke(what, ex);
    }

    // ---- the pictures they draw for one another

    /// <summary>Once the engine's maps are made: the shaders' own, from the game's picture.</summary>
    public void DrawMaps(Texture2D picture, uint frame, int width, int height)
    {
        if (_maps.Count == 0)
            return;
        foreach (var s in _maps)
        {
            var map = s.Fx.Map;
            var size = map.Size(width, height);
            var format = map.Precise ? SurfaceFormat.HalfVector4 : SurfaceFormat.Color;
            try
            {
                bool fresh = s.Now == null || s.Now.Width != size.X || s.Now.Height != size.Y || s.Now.IsContentLost;
                if (fresh)
                {
                    s.Now?.Dispose();
                    s.Last?.Dispose();
                    s.Last = null;
                    s.Now = Cleared(size, format);
                }
                if (s.Before)
                {
                    s.Last ??= Cleared(size, format);
                    (s.Now, s.Last) = (s.Last, s.Now);
                }
                var origin = Origin;
                long since = (long)frame - s.Frame;
                if (Prepare(s, picture, size.X, size.Y, false, frame, width, height) is not { } fx)
                    continue;
                fx.Parameters["PreviousTexture"]?.SetValue(s.Last);
                fx.Parameters["PreviousOrigin"]?.SetValue(fresh ? origin : s.Origin);
                fx.Parameters["Frames"]?.SetValue(fresh ? 0f : (float)Math.Clamp(since, 0, 60));   // (a state put back: from there)
                (s.Frame, s.Origin) = (frame, origin);
                _gd.SetRenderTarget(s.Now);
                Draw(fx, new Rectangle(Point.Zero, size), size.X, size.Y);
                map.Drawn = s.Now;
            }
            catch (Exception ex) { Fail(s, "drawing its picture", ex); }
            GpuTimes.Mark(s.Fx.Name);
        }
        WindowPicture.Set(_gd);
    }

    private RenderTarget2D Cleared(Point size, SurfaceFormat format)
    {
        var rt = new RenderTarget2D(_gd, size.X, size.Y, false, format, DepthFormat.None);
        _gd.SetRenderTarget(rt);
        _gd.Clear(Color.Transparent);
        return rt;
    }

    // ---- drawing

    private static Vector2 Origin => new(HdScene.WorldLeft % 4096, HdScene.WorldTop % 4096);

    /// <summary>A mod's pass ready to draw, reading <paramref name="input"/>; null: it failed, the picture goes on without it.</summary>
    public Effect Pass(string pass, Texture2D input, int outW, int outH, bool filtered, uint frame, int snesWidth, int snesHeight)
    {
        foreach (var s in _passes)
            if (s.Pass == pass)
                return s.Fx.Failed ? null : Prepare(s, input, outW, outH, filtered, frame, snesWidth, snesHeight);
        return null;
    }

    /// <summary>The pass's name in the profiler.</summary>
    public string NameOf(string pass) => _passes.Find(s => s.Pass == pass)?.Fx.Name ?? pass;

    // Its values: the engine's, then the mod's own over them.
    private Effect Prepare(Loaded s, Texture2D input, int outW, int outH, bool filtered, uint frame, int snesWidth, int snesHeight)
    {
        var fx = s.Effect;
        var p = fx.Parameters;
        string at = "the values the engine gives";
        try
        {
            var ppu = ZeldaRtl.Env.ppu;
            p["PictureTexture"]?.SetValue(input);
            p["TextureSize"]?.SetValue(new Vector2(input.Width, input.Height));
            p["SourceSize"]?.SetValue(new Vector2(snesWidth, snesHeight));
            p["OutputSize"]?.SetValue(new Vector2(outW, outH));
            p["Filtered"]?.SetValue(filtered ? 1f : 0f);
            // (the dark of a fade, a flash: of the world's steps; what goes over the whole picture has them in it)
            p["Fade"]?.SetValue(ppu.enhFade);
            p["White"]?.SetValue(HdScene.DarkRoom ? 0f : ppu.enhWhite);
            p["Spotlight"]?.SetValue(HdScene.Spotlight ? 1f : 0f);
            p["WorldOrigin"]?.SetValue(Origin);
            p["Indoors"]?.SetValue(HdScene.Indoors ? 1f : 0f);
            p["LinkPlace"]?.SetValue(LinkPlace(ppu));
            p["ZoomView"]?.SetValue(Presentation.Hd.Lens.View ?? new Vector4(0, 0, 1, 1));
            _hd.SetSkyParameters(fx, frame);
            _hd.SetMapParameters(fx, None());
            if (s.Fx.Step == FxStep.Map && s.Fx.Map == null)
                SetWorldMap(fx);
            if (s.Ripples)
            {
                Array.Clear(_ripples);
                for (int i = 0; i < HdScene.Ripples.Count; i++)
                {
                    var r = HdScene.Ripples[i];
                    _ripples[i] = new Vector4(r.X - HdScene.WorldLeft, r.Y - HdScene.WorldTop, (HdScene.Frame - r.Born) / (float)HdScene.kRippleFrames, r.Strength);
                }
                p["Ripples"].SetValue(_ripples);
            }

            at = "Drawing";
            s.Fx.Drawing?.Invoke();
            s.Fx.Read(_values);
            foreach (var (name, value) in _values)
            {
                at = $"its value '{name}'";
                if (p[name] is not { } to)
                {
                    if (s.Unknown.Add(name))
                        s.Fx.Report?.Invoke($"it has no '{name}', or does not use it", null);
                    continue;
                }
                Give(to, value);
            }
            at = $"its technique '{s.Fx.Technique}'";
            fx.CurrentTechnique = s.Fx.Technique == null ? fx.Techniques[0]
                : fx.Techniques[s.Fx.Technique] ?? throw new ArgumentException("the shader has none of that name");
            return fx;
        }
        catch (Exception ex)
        {
            Fail(s, at, ex);
            return null;
        }
    }

    // What the map of the world is drawn with (Triforge.fxh's MapPlaceAt and MapMarkAt)
    private void SetWorldMap(Effect fx)
    {
        var p = fx.Parameters;
        var m = WorldMapView.Plane;
        p["Fade"]?.SetValue(WorldMapView.Fade);
        p["White"]?.SetValue(0f);
        p["Spotlight"]?.SetValue(0f);
        p["LightMapTexture"]?.SetValue(None());   // (of the world's picture before it)
        p["DarkWorld"]?.SetValue(WorldMapArt.DarkWorld ? 1f : 0f);
        p["MapPlane"]?.SetValue(new Vector3(m[0], m[1], m[2]));
        p["MapPlaneOrigin"]?.SetValue(new Vector4(m[3], m[4], m[5], m[6]));
        p["MapPlaneDepth"]?.SetValue(new Vector2(m[7], m[8]));
        p["MapSide"]?.SetValue(WorldMapView.Side);
        p["MapCamera"]?.SetValue(new Vector3(WorldMapView.Zoom, WorldMapView.Pan.X, WorldMapView.Pan.Y));
        p["MapStart"]?.SetValue(WorldMapView.Place);
        p["MapRise"]?.SetValue(WorldMapView.Amount);
        p["MapSky"]?.SetValue(WorldMapView.SkyShown / Math.Max(WorldMapView.Fade, 0.001f));
        p["MapParchment"]?.SetValue(WorldMapArt.Parchment ? 1f : 0f);
        p["MapMarks"]?.SetValue(WorldMapArt.MarkBoxes);
        p["MapMarkShifts"]?.SetValue(WorldMapArt.MarkShifts);
        p["MapMarkCount"]?.SetValue((float)WorldMapArt.MarkCount);
    }

    // Link's feet on the picture, in the game's pixels
    private static Vector2 LinkPlace(Snes.Ppu ppu)
    {
        var (left, top) = HdLayers.Corner;
        return new Vector2(Ram.link_x_coord + MotionSmoothing.LinkDX - left + 8, Ram.link_y_coord + MotionSmoothing.LinkDY - top + 22);
    }

    private void Give(EffectParameter to, object value)
    {
        switch (value)
        {
            case float v: to.SetValue(v); break;
            case Vector2 v: to.SetValue(v); break;
            case Vector3 v: to.SetValue(v); break;
            case Vector4 v: to.SetValue(v); break;
            case Matrix v: to.SetValue(v); break;
            case float[] v: Fits(v.Length); to.SetValue(v); break;
            case Vector4[] v: Fits(v.Length); to.SetValue(v); break;
            case IFxPicture v: to.SetValue(v.Texture(_gd) ?? None()); break;
        }

        void Fits(int count)
        {
            if (count > to.Elements.Count)
                throw new ArgumentException($"{count} values for an array of {to.Elements.Count}");
        }
    }

    /// <summary>One transparent pixel, where a map is not made for this picture.</summary>
    private Texture2D None()
    {
        if (_none == null)
        {
            _none = new Texture2D(_gd, 1, 1);
            _none.SetData(new[] { Color.Transparent });
        }
        return _none;
    }

    /// <summary>Draws the effect of <see cref="Pass"/>.</summary>
    public void DrawPass(string pass, Effect fx, Rectangle dest, int targetW, int targetH)
    {
        try { Draw(fx, dest, targetW, targetH); }
        catch (Exception ex) { Fail(_passes.Find(s => s.Pass == pass), "drawing", ex); }
    }

    /// <summary>Draws a mod's effect at <paramref name="dest"/> of the target set: its pictures smoothed and not repeated, unless its
    /// file says otherwise (sampler_state).</summary>
    private void Draw(Effect fx, Rectangle dest, int targetW, int targetH)
    {
        _quad[0] = new VertexPositionColorTexture(new Vector3(dest.Left, dest.Top, 0), Color.White, new Vector2(0, 0));
        _quad[1] = new VertexPositionColorTexture(new Vector3(dest.Right, dest.Top, 0), Color.White, new Vector2(1, 0));
        _quad[2] = new VertexPositionColorTexture(new Vector3(dest.Left, dest.Bottom, 0), Color.White, new Vector2(0, 1));
        _quad[3] = new VertexPositionColorTexture(new Vector3(dest.Right, dest.Bottom, 0), Color.White, new Vector2(1, 1));
        fx.Parameters["MatrixTransform"].SetValue(Matrix.CreateOrthographicOffCenter(0, targetW, targetH, 0, 0, 1));
        foreach (var pass in fx.CurrentTechnique.Passes)
        {
            _gd.BlendState = BlendState.Opaque;
            _gd.DepthStencilState = DepthStencilState.None;
            _gd.RasterizerState = RasterizerState.CullNone;
            for (int i = 0; i < 16; i++)
                _gd.SamplerStates[i] = SamplerState.LinearClamp;
            pass.Apply();   // (its own states over these)
            _gd.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, _quad, 0, 4, kQuadIndices, 0, 2);
        }
    }
}
