using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Triforge.Diagnostics;

namespace Triforge.Host.Rendering;

/// <summary>
/// The time each pass takes on the graphics card, in the <see cref="Profiler"/>'s table (TF_PROFILE=1), where OpenGL can tell it:
/// the hour asked after each pass and read some pictures later, so that nothing waits. A benchmark asks for them too (<see cref="For"/>).
/// </summary>
internal static unsafe class GpuTimes
{
    private const int kLater = 6;

    private static delegate* unmanaged[Stdcall]<int, uint*, void> s_make;
    private static delegate* unmanaged[Stdcall]<uint, int, void> s_ask;
    private static delegate* unmanaged[Stdcall]<uint, int, ulong*, void> s_read;
    private static bool s_ready, s_none;

    private static readonly Stack<uint> s_free = new();
    private static readonly Queue<(List<(string Name, uint Query)> Marks, IReader For)> s_asked = new();
    private static List<(string Name, uint Query)> s_now = new();

    /// <summary>Who is told the times of a picture: a pass's, then all of it (null).</summary>
    public interface IReader { void Took(string pass, double ms); }

    /// <summary>Who wants those of the pictures drawn now (a benchmark's section), null: nobody but the <see cref="Profiler"/>.</summary>
    public static IReader For { get; set; }

    /// <summary>The passes are timed.</summary>
    public static bool On => Profiler.On || For != null;

    /// <summary>What was drawn since the mark before is <paramref name="name"/>'s (null: nobody's, the picture begins).</summary>
    public static void Mark(string name)
    {
        if (!On || s_none || !s_ready && !Load())
            return;
        if (!s_free.TryPop(out uint query))
            s_make(1, &query);
        s_ask(query, 0x8E28 /* GL_TIMESTAMP */);
        s_now.Add((name, query));
    }

    /// <summary>The picture is shown: the times of one some pictures ago are read.</summary>
    public static void Shown()
    {
        if (!s_ready || !On && s_asked.Count == 0 && s_now.Count == 0)
            return;
        s_asked.Enqueue((s_now, For));
        s_now = new();
        if (s_asked.Count <= kLater && On)
            return;
        ulong first = 0, before = 0;
        var (marks, reader) = s_asked.Dequeue();
        foreach (var (name, query) in marks)
        {
            ulong at;
            s_read(query, 0x8866 /* GL_QUERY_RESULT */, &at);
            if (name != null && before != 0)
            {
                if (Profiler.On)
                    Profiler.Add("GPU " + name, (at - before) / 1e6);
                reader?.Took(name, (at - before) / 1e6);
            }
            if (first == 0)
                first = at;
            before = at;
            s_free.Push(query);
        }
        if (before > first)
            reader?.Took(null, (before - first) / 1e6);
    }

    private static bool Load()
    {
        try
        {
            s_make = (delegate* unmanaged[Stdcall]<int, uint*, void>)SDL_GL_GetProcAddress("glGenQueries");
            s_ask = (delegate* unmanaged[Stdcall]<uint, int, void>)SDL_GL_GetProcAddress("glQueryCounter");
            s_read = (delegate* unmanaged[Stdcall]<uint, int, ulong*, void>)SDL_GL_GetProcAddress("glGetQueryObjectui64v");
            s_ready = s_make != null && s_ask != null && s_read != null;
        }
        catch (DllNotFoundException) { }   // (Android: no SDL)
        s_none = !s_ready;
        return s_ready;
    }

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private static extern nint SDL_GL_GetProcAddress(string name);
}
