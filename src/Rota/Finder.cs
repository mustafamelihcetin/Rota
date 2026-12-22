using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using Rota.Core;
using Rota.Discover;

namespace Rota;

/// <summary>
/// Find jobs: the job finder's data (discover.json next to Rota's own file), one sweep at a time across processes,
/// the daily background run and the encrypted Claude key. The finder never edits Rota's application list itself;
/// saving a job goes through State like any other add.
/// </summary>
internal static class Finder
{
    public static readonly DiscoverStore Store = new(State.DataFolder);
    public static AvData Data { get; private set; } = new();
    public static bool Busy { get; private set; }
    public static event Action? Changed;

    private static string ScanMutex => @"Local\" + AppId.Name.Replace(' ', '.') + ".Find";

    /// <summary>Loads the finder's data; the first time, brings over the earlier stand-alone finder's data if it is on this PC.</summary>
    public static void Load()
    {
        Regions.CacheFolder = State.DataFolder;
        try
        {
            var legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IlanAvi", "data.json");
            Store.ImportLegacy(legacy);
            // The stand-alone finder used to feed Rota through a provider folder; Rota now has it built in.
            var old = Path.Combine(State.DataFolder, "providers", "ilanavi");
            if (Directory.Exists(old)) Directory.Delete(old, true);
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or UnauthorizedAccessException) { Log("Eski veri aktarılamadı: " + ex.Message); }
        Data = Store.Load();
        Scanner.Revalidate(Data);
    }

    public static void Save(bool force = false)
    {
        if (Busy && !force) return; // the sweep saves at its end; it holds the same objects
        try { Store.Save(Data); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { Log("Kaydedilemedi: " + ex.Message); }
        Changed?.Invoke();
    }

    public static bool OtherProcessScanning()
    {
        if (Busy || !Mutex.TryOpenExisting(ScanMutex, out var m)) return false;
        try { if (m.WaitOne(0)) { m.ReleaseMutex(); return false; } return true; }
        catch (AbandonedMutexException) { return false; }
        finally { m.Dispose(); }
    }

    public static async Task<ScanReport?> ScanAsync(Action<ScanProgress> progress, CancellationToken ct, ScanOptions? opt = null)
    {
        using var mutex = new Mutex(false, ScanMutex);
        try { if (!mutex.WaitOne(0)) return null; }
        catch (AbandonedMutexException) { }
        Busy = true;
        using var http = new HttpFetcher();
        using var browser = BrowserFetcher.RuntimeAvailable() ? new BrowserFetcher() : null;
        var key = Secret.Unprotect(Data.Settings.ClaudeKeyProtected);
        var judge = Data.Settings.UseClaude && key.Length > 0 ? new ClaudeJudge(key, Data.Settings.ClaudeModel, Data.Settings) : null;
        try
        {
            var scanner = new Scanner(Data, new SmartFetcher(http, browser), judge, progress, () => Save(force: true));
            var report = await Task.Run(() => scanner.RunAsync(opt ?? new ScanOptions(), ct), CancellationToken.None);
            if (judge is { LastError.Length: > 0 }) report.Problems.Add("Claude: " + judge.LastError);
            Busy = false;
            Save(force: true);
            foreach (var p in report.Problems) Log(p);
            Log($"Tarama: {report.SitesScanned} site, {report.NewLeads.Count} yeni ilan, {report.NewEmployers} yeni kurum.");
            return report;
        }
        finally
        {
            Busy = false;
            mutex.ReleaseMutex();
        }
    }

    /// <summary>
    /// Opens the saved (not yet applied) postings and marks the ones the company took down, so Today can offer to close them.
    /// Polite and small: at most 15 pages, one sweep a day.
    /// </summary>
    public static async Task<int> CheckSavedAsync(State state, CancellationToken ct)
    {
        var saved = state.Apps.Where(a => a.Stage == Stage.Saved && a.PostingGoneOn is null && a.Url.StartsWith("http")).Take(15).ToList();
        if (saved.Count == 0) return 0;
        using var http = new HttpFetcher();
        using var browser = BrowserFetcher.RuntimeAvailable() ? new BrowserFetcher() : null;
        var fetch = new SmartFetcher(http, browser);
        var gone = 0;
        foreach (var a in saved)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (Liveness.IsGone(await fetch.GetAsync(a.Url, ct))) { a.PostingGoneOn = state.Today; gone++; }
            }
            catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { }
        }
        if (gone > 0) state.Save();
        return gone;
    }

    /// <summary>The Rota stage of a job already in the list (by link), or null.</summary>
    public static Stage? InRota(Lead l, IEnumerable<JobApplication> apps)
    {
        var url = Text.NormalizeUrl(l.Url);
        return apps.FirstOrDefault(a => a.Url.Length > 0 && Text.NormalizeUrl(a.Url) == url)?.Stage;
    }

    /// <summary>
    /// How well a job suits the user. The base is the user's own choices (the fields, jobs and words picked in setup);
    /// the CV can only lift it, never pull it down: a CV written for one job must not hide the other jobs one also wants.
    /// </summary>
    public static (int Total, int Choice, int? Cv) Match(Lead l)
    {
        var choice = Math.Clamp(l.Score, 0, 100);
        var total = l.Fit is { } cv && cv > choice ? choice + (cv - choice) / 2 : choice;
        return (total, choice, l.Fit);
    }

    /// <summary>Recomputes CV fit for every job from the CVs in Rota.</summary>
    public static void RefreshFit(IReadOnlyList<CvProfile> cvs)
    {
        var texts = cvs.Select(c => c.Text).Where(t => t.Length > 50).ToList();
        foreach (var l in Data.Leads)
            l.Fit = texts.Select(t => Skills.FitText(l.Title + "\n" + l.Snippet, t)).Max() ?? CvFit.Best(l.Title + "\n" + l.Snippet, texts);
    }

    /// <summary>
    /// A found job as a Rota application, filled in as far as the posting allows: skills, deadline, work mode,
    /// and the CV that fits it best (with its fit), so nothing has to be typed after "Add to Rota".
    /// </summary>
    public static JobApplication ToApplication(Lead l, IReadOnlyList<CvProfile> cvs)
    {
        var text = l.Title + "\n" + l.Snippet;
        var skills = Skills.Find(text);
        var best = cvs.Select(c => (Cv: c, Fit: Skills.FitText(text, c.Text))).Where(x => x.Fit is not null).OrderByDescending(x => x.Fit).FirstOrDefault();
        var mode = l.Remote ? WorkMode.Remote : PostingParser.ModeFrom(text);
        return new JobApplication
        {
            Company = l.Company,
            Role = l.Title,
            Location = l.Location,
            Url = l.Url,
            Posting = l.Snippet,
            WorkMode = mode,
            Deadline = PostingParser.DeadlineFrom(l.Snippet),
            Skills = skills,
            CvVersion = best.Cv?.Name ?? cvs.FirstOrDefault()?.Name ?? "",
            Source = l.Source.Split(',')[0].Trim() switch
            {
                "kariyer.net" or "kariyer.net (tüm il)" => Source.KariyerNet,
                "LinkedIn" => Source.LinkedIn,
                "Şirket sitesi" => Source.CompanySite,
                _ => Source.Other,
            },
            Stage = Stage.Saved,
            Notes = Ui.T($"Found by Find jobs ({l.Source}).", $"İlan Bul buldu ({l.Source})."),
            Fit = Match(new Lead { Score = l.Score, Fit = best.Fit ?? l.Fit }).Total,
        };
    }

    public static void OpenFile(string path)
    {
        if (File.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    public static void Log(string line)
    {
        try
        {
            Directory.CreateDirectory(State.DataFolder);
            var path = Path.Combine(State.DataFolder, "find-log.txt");
            if (File.Exists(path) && new FileInfo(path).Length > 1_000_000) File.Delete(path);
            File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm} {line}{Environment.NewLine}");
        }
        catch (IOException) { }
    }

    public static void OpenUrl(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https")
            Process.Start(new ProcessStartInfo(u.ToString()) { UseShellExecute = true });
    }
}

/// <summary>The Claude key is kept encrypted for this Windows user only (DPAPI), never in plain text.</summary>
internal static class Secret
{
    public static string Protect(string plain) =>
        plain.Length == 0 ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser));

    public static string Unprotect(string stored)
    {
        if (stored.Length == 0) return "";
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored), null, DataProtectionScope.CurrentUser)); }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { return ""; }
    }
}

/// <summary>Daily background search with Windows Task Scheduler; runs late if the PC was off at that hour.</summary>
internal static class DailyFind
{
    private static string Name => $"{AppId.Name} – günlük kontrol";
    private static string OldName => $"{AppId.Name} – günlük ilan taraması";

    public static bool Set(bool on, int hour)
    {
        if (!on) { Run($"/Delete /TN \"{Name}\" /F"); return true; }
        var exe = Environment.ProcessPath!;
        var start = DateTime.Today.AddHours(hour).ToString("yyyy-MM-ddTHH:mm:ss");
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Triggers><CalendarTrigger><StartBoundary>{start}</StartBoundary><ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay></CalendarTrigger></Triggers>
              <Settings>
                <StartWhenAvailable>true</StartWhenAvailable>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <RunOnlyIfNetworkAvailable>true</RunOnlyIfNetworkAvailable>
                <ExecutionTimeLimit>PT2H</ExecutionTimeLimit>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
              </Settings>
              <Actions><Exec><Command>"{System.Security.SecurityElement.Escape(exe)}"</Command><Arguments>--daily</Arguments></Exec></Actions>
            </Task>
            """;
        var file = Path.Combine(Path.GetTempPath(), "rota-find-task.xml");
        File.WriteAllText(file, xml, Encoding.Unicode);
        try { return Run($"/Create /TN \"{Name}\" /XML \"{file}\" /F"); }
        finally { File.Delete(file); }
    }

    /// <summary>
    /// The morning check runs every day whatever the settings: it reminds of due follow-ups and, when the user
    /// turned it on, searches for jobs. Re-registered on each start so a reinstall or a moved exe never breaks it.
    /// </summary>
    public static void Ensure(AvSettings s)
    {
        _ = Task.Run(() =>
        {
            try { Run($"/Delete /TN \"{OldName}\" /F"); Set(true, s.DailyScanHour); }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        });
    }

    private static bool Run(string args)
    {
        using var p = Process.Start(new ProcessStartInfo("schtasks.exe", args) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true });
        if (p is null) return false;
        p.WaitForExit(15000);
        return p.ExitCode == 0;
    }
}
