using System.Diagnostics;
using System.Text;

using Microsoft.Extensions.Logging;

using OBSharp.Interop.OBS;

using ObsLogLevel = OBSharp.Interop.OBS.Log;

namespace OBSharp.Runtime;

/// <summary>
/// OBS 日志桥接器。
/// </summary>
internal sealed class OBSLogger(string pluginId, string categoryName, OBSLoggerProvider provider) : ILogger
{
    private readonly string _category = categoryName.PadRight(16);
    public bool IsEnabled(LogLevel logLevel) => true;

    public IDisposable BeginScope<TState>(TState state) where TState : notnull => provider.Scopes.Push(state);

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        var obsLogLevel = logLevel switch
        {
            LogLevel.Trace => ObsLogLevel.Debug,
            LogLevel.Debug => ObsLogLevel.Debug,
            LogLevel.Information => ObsLogLevel.Info,
            LogLevel.Warning => ObsLogLevel.Warning,
            LogLevel.Error => ObsLogLevel.Error,
            LogLevel.Critical => ObsLogLevel.Error,
            _ => (ObsLogLevel)0,
        };

        if (obsLogLevel is 0)
            return;

        string level = logLevel switch
        {
            LogLevel.Trace => "[TRACE]",
            LogLevel.Debug => "[DEBUG]",
            LogLevel.Information => "[INFO]",
            LogLevel.Warning => "[WARN]",
            LogLevel.Error => "[ERROR]",
            LogLevel.Critical => "[CRIT]",
            _ => string.Empty,
        };

        StringBuilder text = new();
        text.Append('[').Append(pluginId).Append("] ").Append(level).Append(' ').Append(_category).Append(": ");
        provider.Scopes.ForEachScope(static (scope, builder) => builder.Append(scope).Append(": "), text);
        text.Append(formatter(state, exception));

        string line = text.ToString();
        Debug.WriteLine(line);
        Obs.Blog((int)obsLogLevel, line);

        if (exception is not null)
        {
            foreach (string detail in Describe(exception))
                Obs.Blog((int)obsLogLevel, $"[{pluginId}] {level,-5} {categoryName,-16}: {detail}");
        }
    }

    /// <summary>
    /// 异常及其内部异常按缩进展开为多行文本。
    /// </summary>
    private static IEnumerable<string> Describe(Exception exception)
    {
        int depth = 0;
        for (var current = exception; current is not null; current = current.InnerException, depth++)
        {
            string indent = new(' ', depth * 2);
            yield return $"{indent}{current.GetType().FullName}: {current.Message}";

            if (current.StackTrace is { Length: not 0 } stack)
            {
                foreach (string frame in stack.Split('\n'))
                    yield return $"{indent}  {frame.TrimEnd()}";
            }
        }
    }
}
