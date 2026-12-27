using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace Cookbook;

sealed class CookingDiagnostics : IDisposable
{
    private const int MaximumEntries = 900;
    private readonly Queue<string> entries = new();
    private readonly Dictionary<string, string> lastStates = new();
    private readonly Dictionary<string, long> counts = new();
    private readonly object sync = new(), disk = new();
    private readonly string id = Guid.NewGuid().ToString("N")[..8];
    private readonly string header = $"Xingbaogu Assistant {VersionLabel} | Windows {Environment.OSVersion.Version} | .NET {Environment.Version} | {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture} | {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}";
    private string? path;
    private string previous = "";
    private Timer? timer;
    private long revision, saved;
    private int dropped;
    private long heartbeat;
    private bool stalled;
    private Exception? recordedCrash;
    public void Pulse() => Interlocked.Exchange(ref heartbeat, Environment.TickCount64);

    private void CheckPulse()
    {
        long last = Interlocked.Read(ref heartbeat);
        if (last == 0) return;
        long elapsed = Environment.TickCount64 - last;
        bool late = elapsed > 12000;
        if (late == stalled) return;
        stalled = late;
        Record(late ? $"UI heartbeat delayed by {elapsed / 1000}s (UI stall or system sleep)" : "UI heartbeat restored");
    }
    public bool Persistent { get; private set; }
    public bool HasPrevious => previous.Length > 0;

    public static string VersionLabel
    {
        get
        {
            var version = typeof(CookingDiagnostics).Assembly.GetName().Version ?? new Version(1, 1);
            return "v" + version.ToString(version.Build > 0 ? 3 : 2);
        }
    }

    public void Begin(string directory)
    {
        path = Path.Combine(directory, "current.txt");
        try
        {
            Directory.CreateDirectory(directory);
            var last = Path.Combine(directory, "previous.txt");
            if (File.Exists(path)) File.Move(path, last, true);
            if (new FileInfo(last) is { Exists: true, Length: < 1048576 })
            {
                string text = File.ReadAllText(last);
                if (text.StartsWith("Xingbaogu Assistant v", StringComparison.Ordinal)) previous = text;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            path = null;
            Record("Log folder inaccessible, memory only");
            return;
        }
        Record("Process started");
        Flush();
        timer = new Timer(_ => { CheckPulse(); Flush(); }, null, 10000, 10000);
    }

    private void Flush()
    {
        if (path is null) return;
        lock (disk)
        {
            long snapshot;
            lock (sync) snapshot = revision;
            if (snapshot == saved) return;
            try
            {
                File.WriteAllText(path + ".tmp", Report());
                File.Move(path + ".tmp", path, true);
                saved = snapshot;
                Persistent = true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Persistent = false; }
        }
    }

    public bool State(string state, string category = "capture")
    {
        lock (sync)
        {
            if (lastStates.TryGetValue(category, out var old) && old == state) return false;
            lastStates[category] = state;
            Record($"[{category}] {state}");
            return true;
        }
    }

    public void Count(string key)
    {
        lock (sync) counts[key] = counts.GetValueOrDefault(key) + 1;
    }

    public void Record(string message)
    {
        lock (sync)
        {
            if (entries.Count == MaximumEntries) { entries.Dequeue(); dropped++; }
            entries.Enqueue($"{DateTimeOffset.Now:MM-dd HH:mm:ss.fff}  {message}");
            revision++;
        }
    }

    public static string ErrorCode(Exception e) => e switch
    {
        InvalidOperationException when e.Message.Contains("缺少简体中文 OCR") => "Simplified Chinese OCR unavailable",
        TimeoutException => "OCR timeout",
        System.ComponentModel.Win32Exception w => $"Win32={w.NativeErrorCode}",
        _ => $"{e.GetType().Name} 0x{e.HResult:X8}"
    };

    public void Crash(Exception error)
    {
        try
        {
            if (ReferenceEquals(Interlocked.Exchange(ref recordedCrash, error), error)) return;
            Count("Crashes");
            for (Exception? e = error; e != null; e = e.InnerException)
            {
                var frames = new StackTrace(e, false).GetFrames().Select(f => f.GetMethod())
                    .Where(m => m?.DeclaringType?.Assembly == typeof(CookingDiagnostics).Assembly)
                    .Take(10).Select(m => $"{m!.DeclaringType!.Name}.{m.Name}");
                Record($"Unhandled exception {ErrorCode(e)} {string.Join(" > ", frames)}");
            }
            Flush();
        }
        catch { /* Never replace the original exception. */ }
    }

    private string Summary()
    {
        var notes = new List<string>();
        if (counts.ContainsKey("Crashes")) notes.Add("Unhandled exception. Check final stack frames");
        if (counts.ContainsKey("BlankFrames")) notes.Add("Blank frames detected. Check display mode and occlusion");
        if (counts.ContainsKey("OcrErrors")) notes.Add("OCR failed. Check error codes and language support");
        if (counts.ContainsKey("Frames") && !counts.ContainsKey("StablePages")) notes.Add("Frames captured but no stable page. Check detection scores");
        if (counts.ContainsKey("OverlayRequests") && !counts.ContainsKey("Clicks")) notes.Add("Overlay requested without clicks. Visibility unconfirmed");
        if (counts.ContainsKey("Clicks") && !counts.ContainsKey("Opened")) notes.Add("Click received without card opening");
        if (counts.ContainsKey("OrderMisses")) notes.Add("Some visible order titles could not be matched. Check OCR and catalog");
        return string.Join(". ", notes);
    }

    public string Report(int maximumEntries = MaximumEntries)
    {
        lock (sync)
        {
            string countsText = string.Join("  ", counts.Select(p => $"{p.Key}={p.Value}"));
            return string.Join(Environment.NewLine, new[] { header + "  Session " + id, countsText, Summary(),
                $"Timeline (local time, {dropped} older events discarded)" }.Concat(entries.TakeLast(maximumEntries)));
        }
    }

    public string Export(bool includePrevious) => Report() + (includePrevious && HasPrevious
        ? "\n\n-- Previous session --\n" + previous : "");

    public Uri IssueDraft()
    {
        const string url = "https://github.com/majamika5-cyber/xingbaogu-assistant/issues/new";
        string title = Uri.EscapeDataString($"[{VersionLabel}] Assistant bug {id}");
        string symptom;
        lock (sync) symptom = entries.LastOrDefault(line => line.Contains("Symptom: ")) ?? "";
        if (symptom.Length > 0) title += Uri.EscapeDataString(" " + symptom.Split(':').Last());
        for (int n = 10; n >= 0; n--)
        {
            string body = "Time, steps, expected and actual results, display mode. After a crash attach the reviewed log from the previous session.\n\n" +
                "Current session\n```text\n" + Report(n).ReplaceLineEndings("\n") + "\n```";
            var link = $"{url}?title={title}&body={Uri.EscapeDataString(body)}";
            if (link.Length <= 1950) return new Uri(link);
        }
        string compact;
        lock (sync) compact = header + "\n" + string.Join("\n", entries.TakeLast(2).Select(x => x[..Math.Min(60, x.Length)]));
        return new Uri($"{url}?title={title}&body=" + Uri.EscapeDataString("Provide steps and attach the reviewed log.\n" + compact));
    }

    public void Dispose()
    {
        timer?.Dispose();
        Record("Session ended");
        Flush();
    }
}
