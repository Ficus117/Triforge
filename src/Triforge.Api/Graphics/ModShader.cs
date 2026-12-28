using System;
using System.IO;
using Microsoft.Xna.Framework;
using Triforge.Modding;
using Triforge.Presentation.Hd;

namespace Triforge.Api;

/// <summary>
/// The steps the game's picture goes through on its way to the screen, in their order. A mod's shader goes before one, after one
/// or in its place (<see cref="ModContext.AddShader"/>). Those up to <see cref="Hud"/> work on the world: they are drawn where
/// Link is, never over the maps, the title screen or the file select.
/// </summary>
public enum ShaderStep
{
    /// <summary>The player's filter (Sharp, xBRZ...), which takes the game's pixels to the screen's size. Before it, a shader works
    /// on the game's own pixels, one by one.</summary>
    Filter,
    /// <summary>The HD water. The shaders of this step are drawn only when there is water in the picture.</summary>
    Water,
    /// <summary>The light of the flames and the lamp, the dark rooms.</summary>
    Lights,
    /// <summary>The clouds' shadows, the mist, the rain, the shadows under the characters.</summary>
    Atmosphere,
    /// <summary>The mods' colors, night, weather and fog (<see cref="GraphicsRegistry.Grade"/>, <see cref="GraphicsRegistry.Sky"/>).</summary>
    Grade,
    /// <summary>The HUD laid over the finished world: before it, the whole world with what mods draw in it
    /// (<see cref="HudDrawings.AddUnder"/>); after it, the whole picture. Nothing goes in its place.</summary>
    Hud,
    /// <summary>The player's screen effect (CRT, Scanlines...), over everything, the maps and the title screen too.</summary>
    Screen,
    /// <summary>The HD map of the world (Real world, Parchment), with the game's marks on it and before the HUD: a weather, a light, a
    /// border of a mod's own. After it alone. Drawn while that map shows (<see cref="GameMap.Style"/>), where the steps from the filter
    /// to the colors are not; <c>MapPlaceAt</c> of Triforge.fxh says which place of the world is under a pixel.</summary>
    Map,
}

/// <summary>Where a mod's shader goes by its <see cref="ShaderStep"/>.</summary>
public enum ShaderPlace
{
    /// <summary>Just before the step.</summary>
    Before,
    /// <summary>In its place: the engine's own is not drawn while the shader is on, and comes back when it is off or fails. It is
    /// drawn whether or not the player has the engine's effect on.</summary>
    Instead,
    /// <summary>Just after the step.</summary>
    After,
}

/// <summary>
/// A shader of a mod, compiled with MonoGame's effect compiler (a .mgfx file for OpenGL; the mod template compiles the .fx files
/// of the mod's Shaders folder). The engine draws it over the whole picture at its step and gives it what it asks for: any of the
/// values and pictures of Shaders/Triforge.fxh it uses (the picture so far, the water's mask, the light, the time, where the view is
/// in the world...). The mod gives it its own with <c>Set</c>. It changes the picture only, never the game.
/// <code>
/// ModShader water = ctx.AddShader("Shaders/Water.mgfx", ShaderStep.Water);   // in place of the HD water
/// water.Set("Depth", 0.8f).Set("WavesTexture", ctx.LoadShaderTexture("Content/waves.png"));
/// water.Drawing = s =&gt; s.Set("Dark", (float)Game.Time.SunDarkness);                             // just before each picture
/// water.On = ctx.Settings.Get("Water", true);
/// </code>
/// </summary>
public sealed class ModShader
{
    internal readonly FxShader Fx;

    internal ModShader(Mod mod, string folder, string file, ShaderStep step, ShaderPlace place, FxMap map)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        if (!Enum.IsDefined(step))
            throw new ArgumentOutOfRangeException(nameof(step));
        if (!Enum.IsDefined(place))
            throw new ArgumentOutOfRangeException(nameof(place));
        if (step == ShaderStep.Hud && place == ShaderPlace.Instead)
            throw new ArgumentException("nothing goes in the HUD's place: before it or after it", nameof(place));
        if (step == ShaderStep.Map && place != ShaderPlace.After)
            throw new ArgumentException("a shader of the map goes after it: ShaderPlace.After", nameof(place));
        string path = Path.Combine(folder, file);
        if (!System.IO.File.Exists(path))
            throw new FileNotFoundException($"the shader '{file}' is not in the mod's folder", path);
        (Mod, File, Step, Place) = (mod, file, step, place);
        Fx = new FxShader { Path = path, Name = $"{mod.Id}: {file}", Step = (FxStep)step, Place = (FxPlace)place, Map = map };
        Fx.Report = (what, ex) =>
        {
            if (ex == null) ModLog.Write(mod.Id, ModLogLevel.Warning, $"shader {file}: {what}");
            else ModLog.Error(mod, $"shader {file}: {what}", ex);
        };
        ShaderFx.Add(Fx);
    }

    /// <summary>The mod it is of.</summary>
    public Mod Mod { get; }

    /// <summary>Its file, in the mod's folder.</summary>
    public string File { get; }

    /// <summary>The step of the picture it goes by.</summary>
    public ShaderStep Step { get; }

    /// <summary>Before the step, after it or in its place.</summary>
    public ShaderPlace Place { get; }

    /// <summary>It is drawn (true at first). Off, it costs nothing, and the step it takes the place of is the engine's again.</summary>
    public bool On { get => Fx.On; set => Fx.On = value; }

    /// <summary>The technique drawn, by its name in the file (null: the first one). All its passes are drawn, one over the other.</summary>
    public string Technique { get => Fx.Technique; set => Fx.Technique = value; }

    /// <summary>It could not be read or drawn (the mods' log says why) and is left out, until <see cref="Reload"/>.</summary>
    public bool Failed => Fx.Failed;

    /// <summary>
    /// Called just before the shader is drawn, at every picture, for the values that follow it. A picture may show more or fewer times
    /// than the game runs: keep the state in the mod's frame updates. One that throws is logged, and the shader left out.
    /// </summary>
    public Action<ModShader> Drawing
    {
        get => _drawing;
        set => (_drawing, Fx.Drawing) = (value, value == null ? null : () => value(this));
    }
    private Action<ModShader> _drawing;

    /// <summary>Reads the file again (after compiling it anew while the game runs).</summary>
    public void Reload() => Fx.Version++;

    /// <summary>Gives a value of the shader, by its name there; kept until changed.</summary>
    public ModShader Set(string name, float value) => Give(name, value);
    /// <summary>Gives a float2.</summary>
    public ModShader Set(string name, Vector2 value) => Give(name, value);
    /// <summary>Gives a float3 (a color: <c>color.ToVector3()</c>).</summary>
    public ModShader Set(string name, Vector3 value) => Give(name, value);
    /// <summary>Gives a float4.</summary>
    public ModShader Set(string name, Vector4 value) => Give(name, value);
    /// <summary>Gives a float4x4.</summary>
    public ModShader Set(string name, Matrix value) => Give(name, value);
    /// <summary>Gives an array of floats, as long as the shader's or shorter.</summary>
    public ModShader Set(string name, float[] values) => Give(name, values?.Clone());
    /// <summary>Gives an array of float4, as long as the shader's or shorter.</summary>
    public ModShader Set(string name, Vector4[] values) => Give(name, values?.Clone());
    /// <summary>Gives a picture to read: the mod's own (<see cref="ShaderTexture"/>) or one another shader draws (<see cref="ShaderMap"/>).</summary>
    public ModShader Set(string name, ShaderPicture picture) => Give(name, picture?.Fx);

    private ModShader Give(string name, object value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(value);
        Fx.Set(name, value);
        return this;
    }
}

/// <summary>A picture a mod's shader reads (<see cref="ModShader.Set(string, ShaderPicture)"/>).</summary>
public abstract class ShaderPicture
{
    internal abstract IFxPicture Fx { get; }
    private protected ShaderPicture() { }
}

/// <summary>
/// A picture for shaders made of the mod's own pixels: every color and the four channels whole, unlike <see cref="ModImage"/>'s, so that it
/// may hold anything (waves, a table, a noise). Its pixels may change while the game runs.
/// </summary>
public sealed class ShaderTexture : ShaderPicture
{
    private readonly FxTexture _fx;
    internal override IFxPicture Fx => _fx;
    internal ShaderTexture(FxTexture fx) => _fx = fx;

    /// <summary>A picture of that size, from its pixels (0xAABBGGRR, row by row).</summary>
    /// <param name="mipmaps">Smaller copies are made too, so that it stays clean where it is drawn smaller than it is (read it with
    /// tex2D). For a picture that seldom changes: they are made again each time.</param>
    public ShaderTexture(int width, int height, uint[] rgba, bool mipmaps = false)
    {
        _fx = new FxTexture(width, height, mipmaps);
        _fx.Set(rgba);
    }

    /// <summary>A picture of that size made of numbers, any four for each pixel.</summary>
    /// <param name="mipmaps">Smaller copies are made too.</param>
    public ShaderTexture(int width, int height, Vector4[] numbers, bool mipmaps = false)
    {
        _fx = new FxTexture(width, height, mipmaps);
        _fx.Set(numbers);
    }

    /// <summary>Its width, pixels.</summary>
    public int Width => _fx.Width;
    /// <summary>Its height, pixels.</summary>
    public int Height => _fx.Height;

    /// <summary>Changes all its pixels (0xAABBGGRR, row by row).</summary>
    public void SetPixels(uint[] rgba) => _fx.Set(rgba);
    /// <summary>Changes all its numbers.</summary>
    public void SetPixels(Vector4[] numbers) => _fx.Set(numbers);
}

/// <summary>
/// A picture drawn by a shader of its own, before the game's picture goes through its steps, for the other shaders to read
/// (<see cref="ModContext.AddShaderMap(string, float, bool)"/>): a light worked out once, a blur, waves that spread. Its shader may read what it
/// drew the time before (PreviousTexture), and so carry on from it.
/// </summary>
public sealed class ShaderMap : ShaderPicture
{
    private readonly FxMap _fx;
    internal override IFxPicture Fx => _fx;

    /// <summary>The shader that draws it: its values, whether it is on.</summary>
    public ModShader Shader { get; }

    internal ShaderMap(Mod mod, string folder, string file, FxMap fx)
    {
        _fx = fx;
        Shader = new ModShader(mod, folder, file, ShaderStep.Filter, ShaderPlace.Before, fx);
    }
}
