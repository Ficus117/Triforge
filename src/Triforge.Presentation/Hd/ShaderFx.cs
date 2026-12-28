using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Triforge.Presentation.Hd;

/// <summary>The steps the picture goes through, in their order (Triforge.Api.ShaderStep: the same numbers).</summary>
internal enum FxStep { Filter, Water, Lights, Atmosphere, Grade, Hud, Screen, Map }

/// <summary>Where a shader goes by its step (Triforge.Api.ShaderPlace: the same numbers).</summary>
internal enum FxPlace { Before, Instead, After }

/// <summary>
/// The mods' shaders (Triforge.Api.ModShader): what each is and the values it was given. Read and drawn by the program
/// (Host/Rendering/ModShaders), which alone has the graphics card.
/// </summary>
internal static class ShaderFx
{
    private static readonly List<FxShader> s_all = new();

    /// <summary>All of them, in the order they were added.</summary>
    public static FxShader[] All { get; private set; } = Array.Empty<FxShader>();

    public static void Add(FxShader shader)
    {
        lock (s_all)
        {
            s_all.Add(shader);
            All = s_all.ToArray();
        }
    }

    /// <summary>A compiled shader's bytes made right for this system's graphics as they are read (Android: OpenGL ES).</summary>
    public static Func<byte[], byte[]> Prepared;
}

/// <summary>One shader of a mod.</summary>
internal sealed class FxShader
{
    /// <summary>The compiled file, and its name in the log.</summary>
    public string Path, Name;
    public FxStep Step;
    public FxPlace Place;
    /// <summary>It draws into this picture of its own, which others read (null: it is one of the picture's passes).</summary>
    public FxMap Map;
    public bool On = true;
    public string Technique;
    /// <summary>Called just before it is drawn.</summary>
    public Action Drawing;
    /// <summary>What went wrong, for the mods' log.</summary>
    public Action<string, Exception> Report;
    /// <summary>It could not be read or drawn: left out, until it is read again.</summary>
    public bool Failed;
    /// <summary>One more each time the file is to be read again.</summary>
    public int Version;

    private readonly Dictionary<string, object> _values = new();

    /// <summary>Numbers, vectors, arrays of them, a matrix or an <see cref="IFxPicture"/>, by the shader's names.</summary>
    public void Set(string name, object value)
    {
        lock (_values) _values[name] = value;
    }

    public void Read(List<KeyValuePair<string, object>> into)
    {
        into.Clear();
        lock (_values) into.AddRange(_values);
    }
}

/// <summary>A picture a mod gives its shaders to read.</summary>
internal interface IFxPicture
{
    /// <summary>Its texture, made or brought up to date on the thread that draws; null: there is none yet.</summary>
    Texture2D Texture(GraphicsDevice gd);
}

/// <summary>A picture drawn by a shader before those of the game's picture, once for each.</summary>
internal sealed class FxMap : IFxPicture
{
    /// <summary>Its size: so many times the game's picture, or (Scale 0) so many pixels.</summary>
    public float Scale;
    public int Width, Height;
    /// <summary>Numbers of 16 bits, below 0 and above 1 too, rather than 8 bits from 0 to 1.</summary>
    public bool Precise;

    /// <summary>What was last drawn (kept by the program).</summary>
    public Texture2D Drawn;

    public Texture2D Texture(GraphicsDevice gd) => Drawn;

    public Point Size(int pictureWidth, int pictureHeight) => Scale > 0
        ? new Point(Math.Clamp((int)MathF.Round(pictureWidth * Scale), 1, 4096), Math.Clamp((int)MathF.Round(pictureHeight * Scale), 1, 4096))
        : new Point(Width, Height);
}

/// <summary>A picture made of a mod's own pixels or numbers.</summary>
internal sealed class FxTexture : IFxPicture
{
    private readonly object _lock = new();
    private byte[] _file;          // a PNG not yet read
    private uint[] _pixels;        // new pixels not yet given to the graphics card
    private Vector4[] _numbers;
    private Texture2D _texture;

    public int Width { get; }
    public int Height { get; }

    private readonly bool _mipmaps;   // smaller copies too, for a picture drawn smaller than it is

    public FxTexture(int width, int height, bool mipmaps = false)
    {
        _mipmaps = mipmaps;
        if (width is < 1 or > 4096 || height is < 1 or > 4096)
            throw new ArgumentException("A shader's picture has 1 to 4096 pixels each way");
        (Width, Height) = (width, height);
    }

    /// <summary>A PNG file, its four channels as they are.</summary>
    public FxTexture(byte[] png, bool mipmaps = false)
    {
        _mipmaps = mipmaps;
        // (its header alone, here: the size, and whether it is one)
        if (png.Length < 24 || png[0] != 0x89 || png[1] != 'P' || png[2] != 'N' || png[3] != 'G')
            throw new InvalidDataException("not a PNG picture");
        int Number(int at) => png[at] << 24 | png[at + 1] << 16 | png[at + 2] << 8 | png[at + 3];
        (Width, Height, _file) = (Number(16), Number(20), png);
        if (Width is < 1 or > 4096 || Height is < 1 or > 4096)
            throw new InvalidDataException("a shader's picture has 1 to 4096 pixels each way");
    }

    public void Set(uint[] rgba)
    {
        Check(rgba?.Length);
        lock (_lock) (_file, _pixels, _numbers) = (null, (uint[])rgba.Clone(), null);
    }

    public void Set(Vector4[] numbers)
    {
        Check(numbers?.Length);
        lock (_lock) (_file, _pixels, _numbers) = (null, null, (Vector4[])numbers.Clone());
    }

    private void Check(int? count)
    {
        if (count != Width * Height)
            throw new ArgumentException($"{Width} x {Height} pixels are {Width * Height} values, not {count ?? 0}");
    }

    public Texture2D Texture(GraphicsDevice gd)
    {
        lock (_lock)
        {
            if (_file != null)
            {
                using var s = new MemoryStream(_file);
                _file = null;
                _texture?.Dispose();
                _texture = Texture2D.FromStream(gd, s, null);   // (no color processing: the 4 channels may be anything)
                if (_mipmaps)
                {
                    var read = new uint[Width * Height];
                    _texture.GetData(read);
                    _texture.Dispose();
                    _texture = null;
                    Give(gd, SurfaceFormat.Color, read, Mix);
                }
            }
            else if (_pixels != null)
            {
                Give(gd, SurfaceFormat.Color, _pixels, Mix);
                _pixels = null;
            }
            else if (_numbers != null)
            {
                Give(gd, SurfaceFormat.Vector4, _numbers, (a, b, c, d) => (a + b + c + d) / 4f);
                _numbers = null;
            }
            return _texture;
        }
    }

    private Texture2D Of(GraphicsDevice gd, SurfaceFormat format)
    {
        if (_texture == null || _texture.Format != format)
        {
            _texture?.Dispose();
            _texture = new Texture2D(gd, Width, Height, _mipmaps, format);
        }
        return _texture;
    }

    // The pixels, and each smaller copy made of the one before, four pixels into one.
    private void Give<T>(GraphicsDevice gd, SurfaceFormat format, T[] pixels, Func<T, T, T, T, T> mix) where T : struct
    {
        var to = Of(gd, format);
        to.SetData(0, null, pixels, 0, pixels.Length);
        for (int level = 1, w = Width, h = Height; level < to.LevelCount; level++)
        {
            int sw = Math.Max(w / 2, 1), sh = Math.Max(h / 2, 1);
            var small = new T[sw * sh];
            for (int y = 0; y < sh; y++)
                for (int x = 0; x < sw; x++)
                {
                    int x0 = Math.Min(x * 2, w - 1), x1 = Math.Min(x * 2 + 1, w - 1), y0 = Math.Min(y * 2, h - 1) * w, y1 = Math.Min(y * 2 + 1, h - 1) * w;
                    small[y * sw + x] = mix(pixels[y0 + x0], pixels[y0 + x1], pixels[y1 + x0], pixels[y1 + x1]);
                }
            to.SetData(level, null, small, 0, small.Length);
            (pixels, w, h) = (small, sw, sh);
        }
    }

    private static uint Mix(uint a, uint b, uint c, uint d)
    {
        uint mixed = 0;
        for (int at = 0; at < 32; at += 8)
            mixed |= ((a >> at & 255) + (b >> at & 255) + (c >> at & 255) + (d >> at & 255) + 2) / 4 << at;
        return mixed;
    }
}
