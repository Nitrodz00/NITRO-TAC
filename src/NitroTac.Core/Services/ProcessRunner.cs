using System.Diagnostics;
using System.Text;

namespace NitroTac.Core.Services;

/// <summary>
/// Safe synchronous subprocess helper. Drains stdout/stderr asynchronously (no pipe deadlock)
/// and enforces a real timeout by killing the whole process tree.
/// </summary>
public static class ProcessRunner
{
    public sealed record Result(int ExitCode, string StdOut, string StdErr, bool TimedOut)
    {
        public string Combined => (StdOut + "\n" + StdErr).Trim();
        public bool Succeeded => !TimedOut && ExitCode == 0;
    }

    public static Result Run(string fileName, string arguments, int timeoutMs, Encoding? encoding = null, string? workingDirectory = null)
    {
        try
        {
            var psi = new ProcessStartInfo(fileName, arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = workingDirectory ?? string.Empty
            };
            if (encoding != null)
            {
                psi.StandardOutputEncoding = encoding;
                psi.StandardErrorEncoding = encoding;
            }

            using var process = Process.Start(psi);
            if (process == null)
                return new Result(-1, string.Empty, "Process did not start.", false);

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(Math.Max(1, timeoutMs)))
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                try { process.WaitForExit(1500); } catch { }
                return new Result(-2, CompletedOrEmpty(stdoutTask), CompletedOrEmpty(stderrTask), true);
            }

            // WaitForExit(int) can return before async stream readers finish.
            try { Task.WaitAll(new Task[] { stdoutTask, stderrTask }, 3000); } catch { }
            return new Result(process.ExitCode, CompletedOrEmpty(stdoutTask), CompletedOrEmpty(stderrTask), false);
        }
        catch (Exception ex)
        {
            return new Result(-1, string.Empty, ex.Message, false);
        }
    }

    private static string CompletedOrEmpty(Task<string> task)
    {
        try
        {
            return task.IsCompletedSuccessfully ? task.Result : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }
}
