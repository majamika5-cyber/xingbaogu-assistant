using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Cookbook;

sealed class TitleReader : IDisposable
{
    private Process? worker;

    public async Task<string> ReadAsync(byte[] png)
    {
        try
        {
            if (worker is null || worker.HasExited)
            {
                Dispose();
                worker = StartWorker();
                var status = await worker.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(8));
                if (status == "NO_LANGUAGE")
                    throw new InvalidOperationException("Windows 缺少简体中文 OCR 语言。");
                if (status != "READY")
                    throw new InvalidOperationException("无法启动 Windows OCR。");
            }
            await worker.StandardInput.WriteLineAsync(Convert.ToBase64String(png));
            await worker.StandardInput.FlushAsync();
            var output = await worker.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(4));
            if (output is null or "ERROR")
                throw new InvalidOperationException("Windows OCR 未能读取菜名。");
            return RecipeBook.CleanName(Encoding.UTF8.GetString(Convert.FromBase64String(output)));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private static Process StartWorker()
    {
        using var stream = typeof(TitleReader).Assembly.GetManifestResourceStream("Cookbook.ReadTitle.ps1")
            ?? throw new InvalidOperationException("无法加载 OCR 模块。");
        using var reader = new StreamReader(stream);
        var startInfo = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand",
            Convert.ToBase64String(Encoding.Unicode.GetBytes(reader.ReadToEnd())) })
            startInfo.ArgumentList.Add(argument);
        var process = Process.Start(startInfo) ?? throw new InvalidOperationException("无法启动 Windows OCR。");
        process.ErrorDataReceived += (_, _) => { };
        process.BeginErrorReadLine();
        return process;
    }

    public void Dispose()
    {
        if (worker is null)
            return;
        if (!worker.HasExited)
        {
            worker.StandardInput.Close();
            if (!worker.WaitForExit(200))
                worker.Kill();
        }
        worker.Dispose();
        worker = null;
    }
}
