using System;
using System.Collections.Generic;
using System.Linq;

namespace Cookbook;

sealed class CookingDiagnostics
{
    private const int MaximumEntries = 160;
    private readonly Queue<string> entries = new();
    private readonly Dictionary<string, string> lastStates = new();

    public static string VersionLabel
    {
        get
        {
            var version = typeof(CookingDiagnostics).Assembly.GetName().Version ?? new Version(1, 1);
            return "v" + version.ToString(version.Build > 0 ? 3 : 2);
        }
    }

    public bool State(string state, string category = "capture")
    {
        if (lastStates.TryGetValue(category, out var previous) && previous == state)
            return false;

        lastStates[category] = state;
        Record(state);
        return true;
    }

    public void Record(string message)
    {
        if (entries.Count == MaximumEntries)
            entries.Dequeue();

        entries.Enqueue($"{DateTimeOffset.UtcNow:HH:mm:ss.fff}Z  {message}");
    }

    public string Report(int maximumEntries = MaximumEntries)
    {
        string header = $"杏鲍菇助手 {VersionLabel} | Windows {Environment.OSVersion.Version} | 时间为 UTC";
        return string.Join(Environment.NewLine, new[] { header }.Concat(entries.TakeLast(maximumEntries)));
    }

    public Uri IssueDraft()
    {
        const string issuePage = "https://github.com/majamika5-cyber/xingbaogu-assistant/issues/new";
        string title = Uri.EscapeDataString($"[{VersionLabel}] 烹饪识别问题");
        string body = Uri.EscapeDataString(
            "### 问题描述\n（请补充复现步骤、全屏/无边框/窗口化，以及在哪个页面看不到问号。）\n\n" +
            "### 最近诊断记录\n```text\n" + Report(8).ReplaceLineEndings("\n") + "\n```");
        return new Uri($"{issuePage}?title={title}&body={body}");
    }
}
