using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Triforge.Diagnostics;

namespace Triforge.Presentation.Input;

/// <summary>
/// The Switch's controllers on Bluetooth (the Super Nintendo's one, a Pro Controller...), kept from being let go. Such a one speaks
/// only when something changes on it, and SDL takes three seconds of silence for a lost connection (SDL_hidapi_switch.c,
/// HIDAPI_DriverSwitch_UpdateDevice): it drops the controller until the next button, and opens it again. A button held longer (a dash,
/// a walk across the land) was let go, and the first one pressed after a rest was lost. So each second it is asked what it is,
/// the question SDL itself asks when it opens one: it answers, and is never silent that long. Windows and Linux, where a
/// controller can be opened twice.
/// </summary>
internal static class PadsAwake
{
    private const int kNintendo = 0x057e, kEvery = 1000;

    private static long s_next;
    private static volatile string[] s_paths = Array.Empty<string>();
    private static Thread s_asking;

    /// <summary>Once per update of the program, on its thread (where SDL's list of controllers changes).</summary>
    public static void Update()
    {
        long now = Environment.TickCount64;
        if (now < s_next || !OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
            return;
        s_next = now + kEvery;
        try
        {
            List<string> paths = null;
            for (int i = SDL_NumJoysticks() - 1; i >= 0; i--)
                if (SDL_JoystickGetDeviceVendor(i) == kNintendo && SDL_JoystickGetDeviceGUID(i).Driver == 'h'   // (h: the ones SDL speaks to itself)
                    && Marshal.PtrToStringUTF8(SDL_JoystickPathForIndex(i)) is { } path && OnBluetooth(path))
                    (paths ??= new()).Add(path);
            s_paths = paths?.ToArray() ?? Array.Empty<string>();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            s_next = long.MaxValue;   // (no SDL, or one too old to say it)
            return;
        }
        if (s_asking != null || s_paths.Length == 0)
            return;
        // (on a thread of its own: over Bluetooth a write waits for the controller)
        s_asking = new Thread(Ask) { IsBackground = true, Name = "Controllers kept awake" };
        s_asking.Start();
    }

    private static bool OnBluetooth(string path)
    {
        if (OperatingSystem.IsWindows())
            return path.Contains("{00001124-0000-1000-8000-00805f9b34fb}", StringComparison.OrdinalIgnoreCase);   // Bluetooth's class of keyboards, mice and controllers
        try { return File.ReadAllText($"/sys/class/hidraw/{Path.GetFileName(path)}/device/uevent").Contains("HID_ID=0005:", StringComparison.Ordinal); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static void Ask()
    {
        var open = new Dictionary<string, IntPtr>();
        // A command (0x01), its number, no vibration for either side, "what are you?" (0x02).
        var question = new byte[49];
        new byte[] { 0x01, 0, 0x00, 0x01, 0x40, 0x40, 0x00, 0x01, 0x40, 0x40, 0x02 }.CopyTo(question, 0);
        for (int number = 0; ; number++)
        {
            var paths = s_paths;
            foreach (string gone in open.Keys.Except(paths).ToArray())
                Close(open, gone);
            question[1] = (byte)(number & 15);
            foreach (string path in paths)
            {
                if (!open.TryGetValue(path, out var pad))
                {
                    open[path] = pad = SDL_hid_open_path(path, 0);
                    GameLog.Log(pad != IntPtr.Zero ? "[INPUT] a Switch controller on Bluetooth: kept awake" : "[INPUT] a Switch controller on Bluetooth could not be opened to be kept awake");
                }
                if (pad != IntPtr.Zero && SDL_hid_write(pad, question, (UIntPtr)question.Length) < 0)
                    Close(open, path);   // (opened again at the next turn if it is still there)
            }
            Thread.Sleep(kEvery);
        }
    }

    private static void Close(Dictionary<string, IntPtr> open, string path)
    {
        if (open.Remove(path, out var pad) && pad != IntPtr.Zero)
            SDL_hid_close(pad);
    }

    // What a controller is for SDL: its system's kind, its maker, its model, who speaks to it.
    [StructLayout(LayoutKind.Sequential)]
    private struct Guid16
    {
        private readonly ulong _first, _second;
        public readonly int Driver => (int)(_second >> 48 & 0xff);
    }

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)] private static extern int SDL_NumJoysticks();
    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)] private static extern ushort SDL_JoystickGetDeviceVendor(int index);
    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)] private static extern Guid16 SDL_JoystickGetDeviceGUID(int index);
    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr SDL_JoystickPathForIndex(int index);
    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr SDL_hid_open_path([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int exclusive);
    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)] private static extern int SDL_hid_write(IntPtr pad, byte[] data, UIntPtr length);
    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)] private static extern void SDL_hid_close(IntPtr pad);
}
