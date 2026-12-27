using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Triforge.Diagnostics;
using Triforge.Engine.Settings;
using Triforge.ZeldaGame;

namespace Triforge.Host;

/// <summary>
/// The hardware survey: with the option <b>Share speed test results</b> (off unless the player turns it on), each finished speed
/// test is sent as it is shown and copied (<see cref="DeviceInfo"/> and its results, nothing more; docs/dev/hardware-survey.md).
/// What could not be sent waits in the profile (<see cref="Waiting"/>) for the next start. Turning the option off throws it away.
/// </summary>
internal static class SurveySender
{
    // The form that takes the results and its one field. "": there is none, and the option is not shown.
    private const string Form = "";
    private const string Field = "";

    private const string Waiting = "speed-test-unsent.json";
    private const int kMost = 16 * 1024;

    // --TF_SURVEY=PORT (tests): this computer itself in the form's place.
    private static readonly string s_address = int.TryParse(LaunchArgs.Get("TF_SURVEY"), out int port) ? $"http://127.0.0.1:{port}/" : Form;
    private static readonly object s_lock = new();

    /// <summary>There is somewhere to send the results to.</summary>
    public static bool Exists => s_address != "";

    /// <summary>The player shares the results.</summary>
    public static bool On => Exists && SettingsStore.General.System.ShareSpeedTest;
    private static string WaitingPath => Path.Combine(GameFolders.Profile, Waiting);

    /// <summary>The results of a test: sent if the player shares them. </summary>
    public static void Send(string results)
    {
        if (!On || results.Length > kMost)
            return;
        Try(() => File.WriteAllText(WaitingPath, results));
        SendWaiting();
    }

    /// <summary>What waits is sent, at the game's start and after a test, on a thread of its own.</summary>
    public static void SendWaiting()
    {
        if (!On || !File.Exists(WaitingPath))
            return;
        Task.Run(() =>
        {
            lock (s_lock)
                Try(() =>
                {
                    if (!On || !File.Exists(WaitingPath))
                        return;
                    string results = File.ReadAllText(WaitingPath);
                    Post(results).GetAwaiter().GetResult();
                    File.Delete(WaitingPath);
                    GameLog.Log("[SURVEY] the speed test's results were shared");
                });
        });
    }

    /// <summary>The option turned off: what waited is never sent.</summary>
    public static void Forget() => Try(() => File.Delete(WaitingPath));

    private static async Task Post(string results)
    {
        // no redirection followed: a form that asks to sign in sends to another page, and has not taken them
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(20) };
        using var body = new FormUrlEncodedContent(new Dictionary<string, string> { [Field == "" ? "results" : Field] = results });
        using var answer = await http.PostAsync(s_address, body).ConfigureAwait(false);
        if ((int)answer.StatusCode != 200)
            throw new HttpRequestException($"the form answered {(int)answer.StatusCode}");
    }

    private static void Try(Action what)
    {
        try { what(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException or OperationCanceledException)
        {
            GameLog.Log($"[SURVEY] not shared this time: {ex.Message}");
        }
    }
}
