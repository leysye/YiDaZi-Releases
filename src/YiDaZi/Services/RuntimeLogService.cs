using System.IO;
using System.Text;

namespace YiDaZi.Services;

public sealed class RuntimeLogService
{
    private readonly string _logsDirectory;
    private readonly object _syncRoot = new();

    public RuntimeLogService(AppPaths paths)
    {
        _logsDirectory = paths.LogsDirectory;
        Directory.CreateDirectory(_logsDirectory);
    }

    public string LogsDirectory => _logsDirectory;

    public string? Write(string context, Exception exception)
    {
        try
        {
            var file = Path.Combine(
                _logsDirectory,
                $"runtime-{DateTimeOffset.Now:yyyyMMdd}.log");
            var lines = new StringBuilder()
                .Append(DateTimeOffset.Now.ToString("O"))
                .Append(" [")
                .Append(context)
                .AppendLine("]")
                .Append("Exception: ")
                .AppendLine(exception.GetType().FullName)
                .Append("HResult: ")
                .AppendLine(exception.HResult.ToString())
                .Append("Target: ")
                .AppendLine(exception.TargetSite?.ToString() ?? "unknown")
                .AppendLine("Inner exceptions:");
            for (var inner = exception.InnerException;
                 inner is not null;
                 inner = inner.InnerException)
            {
                lines.AppendLine("- " + inner.GetType().FullName);
            }
            lines.AppendLine();

            lock (_syncRoot)
            {
                File.AppendAllText(
                    file,
                    lines.ToString(),
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
            return file;
        }
        catch (Exception logException) when (
            logException is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
