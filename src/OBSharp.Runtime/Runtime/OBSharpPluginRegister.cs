using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace OBSharp.Runtime;

/// <summary>
/// 托管插件列表（ <c>plugins.ini</c>）： <c>插件名 = true|false</c>。
/// </summary>
internal sealed partial class OBSharpPluginRegister(IHostEnvironment environment, ILogger<OBSharpPluginRegister> logger)
{
    private const string ListFileName = "plugins.ini";
    private const string ListHeader = "; OB# 插件列表：<插件名> = <true|false>，由 OB# 维护，写回时手写的注释会被覆盖。";

    private readonly Dictionary<string, bool> _plugins = [with(NameComparison)];

    public IReadOnlyDictionary<string, bool> Plugins => _plugins;

    /// <summary>
    /// 去掉插件名两端的空白与 <c>.cil</c> 扩展名。
    /// </summary>
    public static ReadOnlySpan<char> NormalizeName(ReadOnlySpan<char> name)
    {
        var trimmed = name.Trim();
        return trimmed.EndsWith(OBSharpPluginLocator.Extension, StringComparison.OrdinalIgnoreCase)
            ? trimmed[..^OBSharpPluginLocator.Extension.Length]
            : trimmed;
    }

    /// <summary>
    /// 登记一个插件的启用状态；值没变时不写文件。
    /// </summary>
    public void Set(string name, bool enabled)
    {
        string normalized = NormalizeName(name).ToString();

        if (_plugins.TryGetValue(normalized, out bool current) && current == enabled)
            return;

        LogRegisterSet(normalized, enabled);
        _plugins[normalized] = enabled;
        Save();
    }

    /// <summary>
    /// 查询列表中的条目是否启用。
    /// </summary>
    public bool IsEnabled(string name) => _plugins.TryGetValue(NormalizeName(name).ToString(), out bool enabled) && enabled;


    /// <summary>
    /// 从文件读取插件列表。
    /// </summary>
    public void Load()
    {
        var file = environment.ContentRootFileProvider.GetFileInfo(ListFileName);
        LogRegisterPath(file.PhysicalPath);

        if (!file.Exists)
        {
            LogRegisterListMissing(file.PhysicalPath);
            return;
        }

        using var fs = file.CreateReadStream();
        using StreamReader reader = new(fs);
        int lineNumber = 0;
        int parsed = 0;
        int skipped = 0;
        while (reader.ReadLine() is string raw)
        {
            lineNumber++;

            ReadOnlySpan<char> line = raw;
            int comment = line.IndexOfAny(';', '#');
            if (comment >= 0)
                line = line[..comment];

            line = line.Trim();
            if (line.IsEmpty)
                continue;

            int separator = line.IndexOf('=');
            if (separator is not >= 0)
            {
                LogRegisterLineSkipped(lineNumber, "no '=' separator");
                skipped++;
                continue;
            }

            string name = NormalizeName(line[..separator]).ToString();
            var status = line[(separator + 1)..].Trim();
            if (name.Length is 0)
            {
                LogRegisterLineSkipped(lineNumber, "empty plugin name");
                skipped++;
                continue;
            }

            bool enabled = bool.TryParse(status, out bool value) && value;
            _plugins[name] = enabled;
            parsed++;
            LogRegisterEntry(lineNumber, name, enabled);
        }

        LogRegisterLoaded(file.PhysicalPath, parsed, skipped);
    }

    /// <summary>
    /// 插件列表保存到文件。
    /// </summary>
    public void Save()
    {
        string listPath = Path.Combine(environment.ContentRootPath, ListFileName);
        LogRegisterSaving(listPath, _plugins.Count);

        using var writer = File.CreateText(listPath);
        writer.WriteLine(ListHeader);
        writer.WriteLine();
        foreach (var pair in _plugins.OrderBy(static i => i.Key, NameComparison))
            writer.WriteLine($"{pair.Key} = {(pair.Value ? "true" : "false")}");
    }

    private static StringComparer NameComparison => OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    [LoggerMessage(LogLevel.Debug, "Plugin list file: {ListPath}")]
    private partial void LogRegisterPath(string? listPath);

    [LoggerMessage(LogLevel.Debug, "Plugin list file does not exist yet: {ListPath}")]
    private partial void LogRegisterListMissing(string? listPath);

    [LoggerMessage(LogLevel.Debug, "Plugin list loaded from {ListPath}: {Parsed} entries, {Skipped} skipped")]
    private partial void LogRegisterLoaded(string? listPath, int parsed, int skipped);

    [LoggerMessage(LogLevel.Warning, "Skipped plugin list line {LineNumber}: {Reason}")]
    private partial void LogRegisterLineSkipped(int lineNumber, string reason);

    [LoggerMessage(LogLevel.Debug, "Plugin list line {LineNumber}: {PluginName} (enabled={Enabled})")]
    private partial void LogRegisterEntry(int lineNumber, string pluginName, bool enabled);

    [LoggerMessage(LogLevel.Debug, "Plugin list: {PluginName} = {Enabled}")]
    private partial void LogRegisterSet(string pluginName, bool enabled);

    [LoggerMessage(LogLevel.Debug, "Writing plugin list to {ListPath} ({Count} entries)")]
    private partial void LogRegisterSaving(string? listPath, int count);
}
