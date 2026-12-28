using System;
using Microsoft.Xna.Framework;

namespace Triforge.Presentation.Hd;

/// <summary>
/// Where a point of the world shows on its map. The game's own map is a plane of the console's (<see cref="Flat"/>). As the
/// engine draws it (Real world, Parchment), that plane is seen from the player's camera, tilted: the program tells here, each
/// picture, what it gives the map's shader (Content/Shaders/WorldMap.fx), whose projection this is, the other way round.
/// </summary>
internal static class WorldMapView
{
    private const float Tilt = 0.32f, Distance = 1.6f;   // the shader's kTilt and kDistance
    private static readonly float s_sin = MathF.Sin(Tilt), s_cos = MathF.Cos(Tilt);
    private const float World = 4096f;   // its pixels across

    // the plane (Ppu.m7Frame), the game's picture, the player's view of it (WorldMapCamera), Link's place's (WorldMapZoom)
    private static readonly float[] s_m = new float[9];
    private static Vector2 s_size, s_pan;
    private static Vector4 s_place;
    private static float s_side, s_zoom, s_amount, s_fade;
    // the camera between the two: its middle, its scale and that of the map's own view there
    private static Vector2 s_eye, s_middle;
    private static float s_eyeScale, s_scale;

    /// <summary>The picture being drawn is this map.</summary>
    public static bool Drawn { get; private set; }

    /// <summary>How much of what lies on the map shows, 0 to 1 (the shader's MarksShow, and the game's fade).</summary>
    public static float Shown => Drawn ? MathHelper.Clamp(Smooth((s_amount - 0.85f) / 0.15f) * s_fade, 0, 1) : 0;

    /// <summary>How much of its sky shows, 0 to 1 (the shader's SkyShows, and the game's fade): it comes as the camera rises.</summary>
    public static float SkyShown => Drawn ? MathHelper.Clamp(Smooth((s_amount - 0.25f) / 0.6f) * s_fade, 0, 1) : 0;

    /// <summary>What it is drawn with, for the mods' shaders over it.</summary>
    public static float[] Plane => s_m;
    public static float Side => s_side;
    public static float Fade => Drawn ? s_fade : 0;
    public static float Amount => s_amount;
    public static Vector2 Pan => s_pan;
    public static Vector4 Place => s_place;

    /// <summary>The player's zoom over the game's own view of its map.</summary>
    public static float Zoom => s_zoom;

    /// <summary>A new picture: not this map until told.</summary>
    public static void Clear() => Drawn = false;

    /// <summary>What this picture's map is drawn with (the shader's Mode7..., PictureSize, SideSpace, CameraZoom, CameraPan, GameView, MapZoom, Fade).</summary>
    public static void Tell(float[] plane, Vector2 size, float side, float zoom, Vector2 pan, Vector4 place, float amount, float fade)
    {
        Drawn = plane[0] != 0 || plane[7] != 0;   // (none yet as the game loads its map)
        if (!Drawn)
            return;
        Array.Copy(plane, s_m, s_m.Length);
        (s_size, s_side, s_zoom, s_pan, s_place, s_amount, s_fade) = (size, side, zoom, pan, place, amount, fade);
        if (amount >= 0.9999f)
            return;
        s_eye = Own(new Vector2(0.5f, 0.5f));
        float near = place.W;
        s_eyeScale = Math.Max((Own(new Vector2(0.5f, 0.55f)) - Own(new Vector2(0.5f, 0.45f))).Length() * 10f, near * 1.001f);
        s_scale = MathF.Exp(MathHelper.Lerp(MathF.Log(near), MathF.Log(s_eyeScale), amount));
        s_middle = Vector2.Lerp(new Vector2(place.X + place.Z / 2, place.Y + place.W / 2), s_eye, (s_scale - near) / (s_eyeScale - near));
    }

    /// <summary>The world's point (its pixels) at a part of the picture; null: not this map.</summary>
    public static Vector2? PlaceAt(Vector2 part) => !Drawn ? null : (s_amount >= 0.9999f ? Own(part) : Moving(part)) * World;

    /// <summary>Where a world's point (its pixels) is on the picture, in parts of it (0 to 1 when it is there); null: past the horizon.</summary>
    public static Vector2? At(float x, float y)
    {
        if (!Drawn)
            return null;
        var want = new Vector2(x, y) / World;
        var own = FromOwn(want);
        if (s_amount >= 0.9999f)
            return own;
        // The camera still on its way: no formula goes back from it, so its place is found from a first guess, step by step.
        var p = new Vector2(0.5f) + (want - s_middle) / s_scale * s_place.W / new Vector2(s_place.Z, s_place.W);
        if (own is { } settled)
            p = Vector2.Lerp(p, settled, Smooth(s_amount));
        for (int i = 0; i < 12; i++)
        {
            var now = Moving(p);
            var off = want - now;
            if (off.LengthSquared() < 1e-10f)
                return p;
            const float step = 0.002f;
            var dx = (Moving(p + new Vector2(step, 0)) - now) / step;
            var dy = (Moving(p + new Vector2(0, step)) - now) / step;
            float det = dx.X * dy.Y - dy.X * dx.Y;
            if (!(Math.Abs(det) > 1e-12f))
                return null;
            p += new Vector2(off.X * dy.Y - dy.X * off.Y, dx.X * off.Y - off.X * dx.Y) / det;
        }
        return null;
    }

    // The shader's MapWorld: the part of the world at a part of the picture, in the map's own view.
    private static Vector2 Own(Vector2 uv)
    {
        float aspect = s_size.X / s_size.Y, sx = (uv.X - 0.5f) * aspect, sy = 0.5f - uv.Y;
        float up = sy * Distance / (Distance * s_cos - sy * s_sin), depth = (Distance + up * s_sin) / Distance;
        var f = new Vector2(0.5f) + s_pan + new Vector2(sx * depth / aspect, -up) / s_zoom;
        var s = f * s_size - new Vector2(0.125f);
        float a = s_m[7] > 0 ? 1f / MathHelper.Lerp(s_m[7], s_m[8], s.Y / 223f) : s_m[0];
        float hx = s.X - s_side - 0.5f + s_m[3], hy = s.Y + 0.5f + s_m[4];
        return new Vector2(a * hx + s_m[1] * hy + s_m[5] - 128, s_m[2] * hx + a * hy + s_m[6] - 128) / 256f;
    }

    /// <summary>
    /// Where a world's point (its pixels) is on the game's flat picture (its own pixels, the wide sides' included: <paramref
    /// name="side"/> each), through a plane of the console's (Ppu.m7Frame, Ppu.m7Plane; the world's never turns); null: past its horizon.
    /// </summary>
    public static Vector2? Flat(float[] plane, float side, float x, float y)
    {
        if (plane[1] != 0 || plane[2] != 0 || plane[7] <= 0 && plane[0] <= 0)
            return null;
        float px = 128 + x / 16 - plane[5], py = 128 + y / 16 - plane[6], line, a;
        if (plane[7] > 0)
        {
            float slope = (plane[8] - plane[7]) / 223f, far = 1 - py * slope;
            if (far <= 0.01f)
                return null;
            line = (py * plane[7] - 0.5f - plane[4]) / far;
            float inverse = plane[7] + slope * line;
            if (inverse <= 0)
                return null;
            a = 1f / inverse;
        }
        else
        {
            a = plane[0];
            line = py / a - 0.5f - plane[4];
        }
        return new Vector2(px / a + side + 0.5f - plane[3] + 0.125f, line + 0.125f);
    }

    /// <summary>The other way round of <see cref="Flat"/>: the world's point at one of the flat picture; null: no such plane.</summary>
    public static Vector2? Unflat(float[] plane, float side, Vector2 at)
    {
        if (plane[1] != 0 || plane[2] != 0 || plane[7] <= 0 && plane[0] <= 0)
            return null;
        float line = at.Y - 0.125f, inverse = plane[7] > 0 ? plane[7] + (plane[8] - plane[7]) / 223f * line : 1f / plane[0];
        if (inverse <= 0)
            return null;
        float px = (at.X - 0.125f - side - 0.5f + plane[3]) / inverse, py = (line + 0.5f + plane[4]) / inverse;
        return new Vector2(px + plane[5] - 128, py + plane[6] - 128) * 16;
    }

    // The other way: from the world to the part of the picture.
    private static Vector2? FromOwn(Vector2 world)
    {
        if (Flat(s_m, s_side, world.X * World, world.Y * World) is not { } flat)
            return null;
        var g = (flat / s_size - new Vector2(0.5f) - s_pan) * s_zoom;
        float depth = Distance - g.Y * s_sin;   // (g.Y goes down, the plane leans back going up)
        if (depth <= 0.05f)
            return null;
        return new Vector2(0.5f + g.X * Distance / depth, 0.5f + g.Y * Distance * s_cos / depth);
    }

    // The shader's ZoomedWorld: the same while the camera goes from the picture of the place Link is in to the map's own view.
    private static Vector2 Moving(Vector2 uv)
    {
        var place = (uv - new Vector2(0.5f)) * new Vector2(s_place.Z, s_place.W) / s_place.W;
        var map = (Own(uv) - s_eye) / s_eyeScale;
        return s_middle + Vector2.Lerp(place, map, Smooth(s_amount)) * s_scale;
    }

    private static float Smooth(float t)
    {
        t = MathHelper.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
