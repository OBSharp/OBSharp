using System.Reflection;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace OBSharp.Runtime;

/// <summary>
/// 插件运行时，同时是插件管理界面使用的公共 API。
/// </summary>
internal sealed partial class OBSharpPluginManager(
    OBSharpPluginRegister register,
    IHostEnvironment environment,
    ILogger<OBSharpPluginManager> logger,
    ILoggerFactory loggerFactory)
{
    private readonly Lock _lock = new();

    /// <summary>
    /// 初始加载是否已经完成；完成后新加载的插件会立即收到 <c>PostLoad()</c>。
    /// </summary>
    internal bool CanLoadedAll { get; set; }

    /// <summary>
    /// 当前正在跟踪的插件（已启用的）。
    /// </summary>
    internal List<OBSharpPluginInfo> Plugins { get; } = [];

    /// <summary>
    /// 返回插件列表及其启用状态与运行时状态。
    /// </summary>
    public IReadOnlyList<OBSharpPluginEntry> GetPlugins()
    {
        var tracked = new Dictionary<string, OBSharpPluginInfo>(NameComparison);
        foreach (var info in Snapshot())
            tracked.TryAdd(info.Name, info);

        var entries = new List<OBSharpPluginEntry>();

        foreach (var location in OBSharpPluginLocator.Discover())
        {
            bool enabled = register.TryGetValue(location.Name, out bool value) && value;
            entries.Add(CreateEntry(location.Name, location.Path, enabled, tracked.GetValueOrDefault(location.Name)));
        }

        var seen = new HashSet<string>(entries.Select(static i => i.Name), NameComparison);
        foreach (var pair in register.Plugins)
        {
            if (seen.Contains(pair.Key))
                continue;

            entries.Add(CreateEntry(pair.Key, path: null, pair.Value, tracked.GetValueOrDefault(pair.Key)));
        }

        entries.Sort(static (a, b) =>
        {
            int result = StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name);
            return result is 0 ? StringComparer.Ordinal.Compare(a.Name, b.Name) : result;
        });

        return entries;
    }

    /// <summary>
    /// 启用或禁用一个插件，状态写回插件列表。
    /// </summary>
    /// <returns>操作完成后插件处于期望的状态时返回 <see langword="true"/>。</returns>
    public bool SetEnabled(string name, bool enabled)
    {
        string normalized = OBSharpPluginRegister.NormalizeName(name);

        try
        {
            if (!enabled)
            {
                LogDisable(normalized);

                if (Find(normalized) is { } tracked)
                {
                    Unload(tracked);

                    lock (_lock)
                        Plugins.Remove(tracked);
                }

                register.Set(normalized, false);
                return true;
            }

            register.Set(normalized, true);

            if (OBSharpPluginLocator.Resolve(normalized) is not { } location)
            {
                LogResolveFailed(normalized);
                return false;
            }

            LogEnable(normalized, location.Path);

            if (Find(normalized) is { } existing)
            {
                if (existing.Status is OBSharpPluginStatus.Loaded && PathsEqual(existing.Path, location.Path))
                    return true;

                return ReloadCore(existing, location.Path);
            }

            var info = new OBSharpPluginInfo(normalized, location.Path);
            lock (_lock)
                Plugins.Add(info);

            Load(info);
            return info.Status is OBSharpPluginStatus.Loaded;
        }
        catch (Exception ex)
        {
            LogOperationError(ex, enabled ? "enable" : "disable", normalized);
            return false;
        }
    }

    /// <summary>
    /// 重新加载一个已启用的插件。
    /// </summary>
    /// <returns>加载成功时返回 <see langword="true"/>；未启用或找不到程序集时返回 <see langword="false"/>。</returns>
    public bool Reload(string name)
    {
        string normalized = OBSharpPluginRegister.NormalizeName(name);

        try
        {
            if (!register.TryGetValue(normalized, out bool enabled) || !enabled)
            {
                LogReloadNotEnabled(normalized);
                return false;
            }

            if (OBSharpPluginLocator.Resolve(normalized) is not { } location)
            {
                LogResolveFailed(normalized);
                return false;
            }

            LogReload(normalized, location.Path);

            if (Find(normalized) is { } tracked)
                return ReloadCore(tracked, location.Path);

            var info = new OBSharpPluginInfo(normalized, location.Path);
            lock (_lock)
                Plugins.Add(info);

            return Load(info);
        }
        catch (Exception ex)
        {
            LogOperationError(ex, "reload", normalized);
            return false;
        }
    }

    /// <summary>
    /// 按插件列表中已启用的条目加载所有插件。
    /// </summary>
    internal void LoadAll()
    {
        var pending = new List<OBSharpPluginInfo>();
        var missing = new List<string>();

        foreach (var pair in register.Plugins)
        {
            if (!pair.Value || Find(pair.Key) is not null)
                continue;

            if (OBSharpPluginLocator.Resolve(pair.Key) is { } location)
                pending.Add(new OBSharpPluginInfo(pair.Key, location.Path));
            else
                missing.Add(pair.Key);
        }

        foreach (string name in missing)
            LogResolveFailed(name);

        lock (_lock)
        {
            foreach (var info in pending)
                Plugins.Add(info);
        }

        LogLoadAllStarting(pending.Count + missing.Count);

        int loaded = 0;
        int failed = 0;

        foreach (var info in pending)
        {
            if (Load(info))
                loaded++;
            else
                failed++;
        }

        LogLoadAllFinished(loaded, failed, pending.Count + missing.Count);
    }

    /// <summary>
    /// 卸载所有已加载的插件。
    /// </summary>
    internal void UnloadAll()
    {
        var snapshot = Snapshot();

        LogUnloadAllStarting(snapshot.Count);

        foreach (var plugin in snapshot)
            Unload(plugin);

        LogUnloadAllFinished(snapshot.Count);
    }

    /// <summary>
    /// 对所有已加载的插件执行一次回调。
    /// </summary>
    internal void InvokeAll(Action<IOBSharpPlugin> action)
    {
        var snapshot = Snapshot();

        LogInvokeAllStarting(snapshot.Count);

        int invoked = 0;
        int skipped = 0;
        int failed = 0;

        foreach (var plugin in snapshot)
        {
            try
            {
                if (plugin.Instance is { } instance)
                {
                    LogInvokeOne(plugin.Title ?? plugin.Name);
                    action(instance);
                    invoked++;
                }
                else
                {
                    LogInvokeSkipped(plugin.Path, plugin.Status);
                    skipped++;
                }
            }
            catch (Exception ex)
            {
                plugin.Exception = ex;
                LogPluginInvokeError(ex, plugin.Path);
                failed++;
            }
        }

        LogInvokeAllFinished(invoked, skipped, failed);
    }

    /// <summary>
    /// 按插件名查找已跟踪的插件。
    /// </summary>
    internal OBSharpPluginInfo? Find(string name)
    {
        lock (_lock)
            return Plugins.FirstOrDefault(i => NameComparison.Equals(i.Name, name));
    }

    /// <summary>
    /// 返回当前插件列表的副本。
    /// </summary>
    internal IReadOnlyList<OBSharpPluginInfo> Snapshot()
    {
        lock (_lock)
            return [.. Plugins];
    }

    private bool ReloadCore(OBSharpPluginInfo pluginInfo, string path)
    {
        if (pluginInfo.Status is OBSharpPluginStatus.Failed
            or OBSharpPluginStatus.Loaded
            or OBSharpPluginStatus.Loading)
        {
            Unload(pluginInfo);
            if (pluginInfo.Status is not OBSharpPluginStatus.Disabled)
                return false;
        }
        else
        {
            pluginInfo.Status = OBSharpPluginStatus.Disabled;
        }

        pluginInfo.Exception = null;
        pluginInfo.Path = path;

        return Load(pluginInfo);
    }

    /// <summary>
    /// 加载一个插件。
    /// </summary>
    /// <returns>加载成功时返回 <see langword="true"/>。</returns>
    internal bool Load(OBSharpPluginInfo pluginInfo)
    {
        if (pluginInfo.Status is OBSharpPluginStatus.Failed)
        {
            LogLoadSkippedFailed(pluginInfo.Path);
            return false;
        }

        if (pluginInfo.Status is OBSharpPluginStatus.Loading or OBSharpPluginStatus.Loaded)
        {
            LogLoadSkippedAlready(pluginInfo.Path, pluginInfo.Status);
            return true;
        }

        try
        {
            LogLoadStarting(pluginInfo.Path);

            string? pluginFolder = Path.GetDirectoryName(pluginInfo.Path)
                ?? throw new InvalidOperationException("Cannot determine plugin folder.");
            pluginFolder = Path.GetFullPath(pluginFolder);
            LogPluginFolder(pluginFolder);

            if (!File.Exists(pluginInfo.Path))
            {
                LogLoadFileMissing(pluginInfo.Path);
                pluginInfo.Status = OBSharpPluginStatus.Failed;
                return false;
            }

            pluginInfo.Status = OBSharpPluginStatus.Loading;
            LogLoadCreatingContext(pluginInfo.Path);
            pluginInfo.LoadContext = new(pluginInfo.Path, loggerFactory.CreateLogger<OBSharpPluginLoadContext>());

            LogLoadLoadingAssembly(pluginInfo.Path);
            var asm = pluginInfo.LoadContext.LoadFromAssemblyPath(pluginInfo.Path);
            LogLoadAssemblyLoaded(asm.FullName ?? "(unknown)", asm.GetName().Version?.ToString() ?? "(no version)");

            var exported = asm.ExportedTypes.ToList();
            LogLoadScanningTypes(exported.Count);

            var type = exported.FirstOrDefault(i => typeof(IOBSharpPlugin).IsAssignableFrom(i) && !i.IsAbstract);
            if (type is null)
            {
                LogPluginTypeNotFound(pluginInfo.Path);
                pluginInfo.Status = OBSharpPluginStatus.Failed;
                return false;
            }

            LogLoadTypeFound(type.FullName ?? type.Name);

            // Create Application builder
            ConfigurationManager configuration = new();
            configuration.AddJsonFile(Path.Combine(pluginFolder, "appsettings.json"), optional: true);
            configuration.AddJsonFile(Path.Combine(pluginFolder, $"appsettings.{environment.EnvironmentName}.json"), optional: true);
            var builder = Host.CreateEmptyApplicationBuilder(new()
            {
                DisableDefaults = true,
                Args = null,
                Configuration = configuration,
                EnvironmentName = environment.EnvironmentName,
                ApplicationName = pluginInfo.Name,
                ContentRootPath = pluginFolder,
            });
            builder.Logging.AddProvider(new ObsLoggerProvider(builder.Environment.ApplicationName));
            builder.Services.AddSingleton(type);
            builder.Services.AddSingleton(typeof(IOBSharpPlugin), provider => ActivatorUtilities.GetServiceOrCreateInstance(provider, type));
            builder.Services.AddHostedService(provider => provider.GetRequiredService<IOBSharpPlugin>());
            InitializeBuilderMethod.MakeGenericMethod(type).Invoke(null, [builder]);

            var app = builder.Build();

            LogLoadCreatingInstance(type.FullName ?? type.Name);
            pluginInfo.Instance = app.Services.GetRequiredService<IOBSharpPlugin>();

            LogLoadCallingLoad(type.FullName ?? type.Name);
            if (!pluginInfo.Instance.Load())
            {
                LogLoadReturnedFalse(pluginInfo.Path);
                pluginInfo.Exception = null;
                pluginInfo.Status = OBSharpPluginStatus.Failed;
                return false;
            }

            pluginInfo.Status = OBSharpPluginStatus.Loaded;
            LogLoadSucceeded(pluginInfo.Path, pluginInfo.Title);

            if (CanLoadedAll)
            {
                LogLoadCallingPostLoad(pluginInfo.Title ?? pluginInfo.Name);
                pluginInfo.Instance.PostLoad();
            }
            else
            {
                LogLoadPostLoadDeferred(pluginInfo.Path);
            }

            return true;
        }
        catch (Exception ex)
        {
            LogPluginLoadError(ex, pluginInfo.Path);
            pluginInfo.Status = OBSharpPluginStatus.Failed;
            pluginInfo.Exception = ex;
            return false;
        }
    }

    private static MethodInfo InitializeBuilderMethod => field
        ??= typeof(OBSharpPluginManager).GetMethod(nameof(InitializeBuilder), BindingFlags.Static | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("Failed to get InitializeBuilder method.");

    private static void InitializeBuilder<T>(IHostApplicationBuilder builder) where T : IOBSharpPlugin
        => T.Initialize(builder);

    /// <summary>
    /// 卸载一个插件。
    /// </summary>
    internal void Unload(OBSharpPluginInfo pluginInfo)
    {
        if (pluginInfo.Status is OBSharpPluginStatus.Disabled or OBSharpPluginStatus.Unloading)
        {
            LogUnloadSkipped(pluginInfo.Path, pluginInfo.Status);
            return;
        }

        if (pluginInfo.Status is OBSharpPluginStatus.Failed
            && pluginInfo.Instance is null
            && pluginInfo.LoadContext is null)
        {
            LogUnloadSkipped(pluginInfo.Path, pluginInfo.Status);
            pluginInfo.Status = OBSharpPluginStatus.Disabled;
            return;
        }

        try
        {
            LogUnloadStarting(pluginInfo.Path, pluginInfo.Title ?? "(no name)");
            pluginInfo.Status = OBSharpPluginStatus.Unloading;

            if (pluginInfo.Instance is { } instance)
            {
                LogUnloadCallingUnload(pluginInfo.Title ?? pluginInfo.Name);
                instance.Unload();

                if (instance is IDisposable disposable)
                {
                    LogUnloadDisposing(pluginInfo.Path);
                    disposable.Dispose();
                }
            }
            else
            {
                LogUnloadNoInstance(pluginInfo.Path);
            }

            pluginInfo.Instance = null;

            if (pluginInfo.LoadContext is { } context)
            {
                LogUnloadUnloadingContext(context.Name ?? "(unnamed)");
                pluginInfo.LoadContext = null;

                context.Unload();
                LogUnloadContextReleased(pluginInfo.Path);
            }
            else
            {
                LogUnloadNoContext(pluginInfo.Path);
            }

            pluginInfo.Status = OBSharpPluginStatus.Disabled;
            LogUnloadSucceeded(pluginInfo.Path);
        }
        catch (Exception ex)
        {
            LogPluginUnloadError(ex, pluginInfo.Path);
            pluginInfo.Status = OBSharpPluginStatus.Failed;
            pluginInfo.Exception = ex;
        }
    }

    private static bool PathsEqual(string left, string right) => PathComparison.Equals(left, right);

    /// <summary>
    /// 判断插件路径是否位于运行时目录之下；这类插件随模块一起分发，属于内置插件。
    /// </summary>
    private static bool IsBuiltInPath(string? path)
    {
        string directory = AppContext.BaseDirectory;
        if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(path))
            return false;

        string fullDirectory = Path.GetFullPath(directory);
        string prefix = Path.EndsInDirectorySeparator(fullDirectory)
            ? fullDirectory
            : fullDirectory + Path.DirectorySeparatorChar;

        bool builtIn = Path.GetFullPath(path).StartsWith(prefix, PathNameComparison);


        return builtIn;
    }

    private static StringComparer NameComparison => OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    private static StringComparer PathComparison => NameComparison;

    private static StringComparison PathNameComparison => OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    private static OBSharpPluginEntry CreateEntry(string name, string? path, bool enabled, OBSharpPluginInfo? info)
    {
        string? resolvedPath = path ?? info?.Path;

        return new()
        {
            Name = name,
            DisplayName = info?.Title,
            Path = resolvedPath,
            Description = info?.Description,
            Enabled = enabled,
            IsBuiltIn = IsBuiltInPath(resolvedPath),
            State = info?.Status ?? (path is null
                ? OBSharpPluginStatus.Missing
                : enabled ? OBSharpPluginStatus.Disabled : OBSharpPluginStatus.Disabled),
            Error = info?.Exception?.Message,
        };
    }

    [LoggerMessage(LogLevel.Debug, "Enable {PluginName}: {PluginPath}")]
    private partial void LogEnable(string pluginName, string pluginPath);

    [LoggerMessage(LogLevel.Debug, "Disable {PluginName}")]
    private partial void LogDisable(string pluginName);

    [LoggerMessage(LogLevel.Debug, "Reload {PluginName}: {PluginPath}")]
    private partial void LogReload(string pluginName, string pluginPath);

    [LoggerMessage(LogLevel.Debug, "Reload {PluginName}: skipped; it is not enabled")]
    private partial void LogReloadNotEnabled(string pluginName);

    [LoggerMessage(LogLevel.Error, "Cannot find the assembly of plugin {PluginName} in any search location")]
    private partial void LogResolveFailed(string pluginName);

    [LoggerMessage(LogLevel.Debug, "LoadAll: {Count} plugin(s) in the list")]
    private partial void LogLoadAllStarting(int count);

    [LoggerMessage(LogLevel.Debug, "LoadAll finished: {Loaded} loaded, {Failed} failed, {Total} total")]
    private partial void LogLoadAllFinished(int loaded, int failed, int total);

    [LoggerMessage(LogLevel.Debug, "UnloadAll: {Count} plugin(s) in the list")]
    private partial void LogUnloadAllStarting(int count);

    [LoggerMessage(LogLevel.Debug, "UnloadAll finished: {Count} plugin(s) processed")]
    private partial void LogUnloadAllFinished(int count);

    [LoggerMessage(LogLevel.Debug, "InvokeAll: {Count} plugin(s) in the list")]
    private partial void LogInvokeAllStarting(int count);

    [LoggerMessage(LogLevel.Debug, "InvokeAll finished: {Invoked} invoked, {Skipped} skipped, {Failed} failed")]
    private partial void LogInvokeAllFinished(int invoked, int skipped, int failed);

    [LoggerMessage(LogLevel.Debug, "InvokeAll: invoking on {PluginName}")]
    private partial void LogInvokeOne(string pluginName);

    [LoggerMessage(LogLevel.Debug, "InvokeAll: skipped {PluginPath} (status={Status})")]
    private partial void LogInvokeSkipped(string pluginPath, OBSharpPluginStatus status);

    [LoggerMessage(LogLevel.Debug, "Load: skipped {PluginPath}; it previously failed")]
    private partial void LogLoadSkippedFailed(string pluginPath);

    [LoggerMessage(LogLevel.Debug, "Load: skipped {PluginPath}; already {Status}")]
    private partial void LogLoadSkippedAlready(string pluginPath, OBSharpPluginStatus status);

    [LoggerMessage(LogLevel.Debug, "Load: starting {PluginPath}")]
    private partial void LogLoadStarting(string pluginPath);

    [LoggerMessage(LogLevel.Error, "Load: plugin assembly not found: {PluginPath}")]
    private partial void LogLoadFileMissing(string pluginPath);

    [LoggerMessage(LogLevel.Debug, "Load: creating load context for {PluginPath}")]
    private partial void LogLoadCreatingContext(string pluginPath);

    [LoggerMessage(LogLevel.Debug, "Load: loading assembly {PluginPath}")]
    private partial void LogLoadLoadingAssembly(string pluginPath);

    [LoggerMessage(LogLevel.Debug, "Load: assembly loaded: {AssemblyName} {AssemblyVersion}")]
    private partial void LogLoadAssemblyLoaded(string assemblyName, string assemblyVersion);

    [LoggerMessage(LogLevel.Debug, "Load: scanning {Count} exported type(s) for an ObsPlugin subclass")]
    private partial void LogLoadScanningTypes(int count);

    [LoggerMessage(LogLevel.Debug, "Load: found plugin type {PluginType}")]
    private partial void LogLoadTypeFound(string pluginType);

    [LoggerMessage(LogLevel.Debug, "Load: creating instance of {PluginType} via DI")]
    private partial void LogLoadCreatingInstance(string pluginType);

    [LoggerMessage(LogLevel.Debug, "Load: calling {PluginType}.Load()")]
    private partial void LogLoadCallingLoad(string pluginType);

    [LoggerMessage(LogLevel.Debug, "Plugin folder set to {Path}")]
    private partial void LogPluginFolder(string path);

    [LoggerMessage(LogLevel.Information, "Plugin loaded: {PluginName} ({PluginPath})")]
    private partial void LogLoadSucceeded(string pluginPath, string? pluginName);

    [LoggerMessage(LogLevel.Debug, "Load: calling PostLoad() on {PluginName}")]
    private partial void LogLoadCallingPostLoad(string pluginName);

    [LoggerMessage(LogLevel.Debug, "Load: PostLoad deferred for {PluginPath}; waiting for every plugin to load first")]
    private partial void LogLoadPostLoadDeferred(string pluginPath);

    [LoggerMessage(LogLevel.Debug, "Unload: skipped {PluginPath} (status={Status})")]
    private partial void LogUnloadSkipped(string pluginPath, OBSharpPluginStatus status);

    [LoggerMessage(LogLevel.Debug, "Unload: starting {PluginName} ({PluginPath})")]
    private partial void LogUnloadStarting(string pluginPath, string pluginName);

    [LoggerMessage(LogLevel.Debug, "Unload: calling Unload() on {PluginName}")]
    private partial void LogUnloadCallingUnload(string pluginName);

    [LoggerMessage(LogLevel.Debug, "Unload: disposing {PluginPath}")]
    private partial void LogUnloadDisposing(string pluginPath);

    [LoggerMessage(LogLevel.Debug, "Unload: {PluginPath} has no instance (never loaded?)")]
    private partial void LogUnloadNoInstance(string pluginPath);

    [LoggerMessage(LogLevel.Debug, "Unload: unloading load context {ContextName}")]
    private partial void LogUnloadUnloadingContext(string contextName);

    [LoggerMessage(LogLevel.Debug, "Unload: load context released for {PluginPath}")]
    private partial void LogUnloadContextReleased(string pluginPath);

    [LoggerMessage(LogLevel.Debug, "Unload: {PluginPath} has no load context")]
    private partial void LogUnloadNoContext(string pluginPath);

    [LoggerMessage(LogLevel.Information, "Plugin unloaded: {PluginPath}")]
    private partial void LogUnloadSucceeded(string pluginPath);

    [LoggerMessage(LogLevel.Error, "Cannot found ObsPlugin type for {PluginPath}")]
    private partial void LogPluginTypeNotFound(string pluginPath);

    [LoggerMessage(LogLevel.Error, "Plugin {PluginPath} reported a failed Load()")]
    private partial void LogLoadReturnedFalse(string pluginPath);

    [LoggerMessage(LogLevel.Error, "Failed to load plugin {PluginPath} for type {PluginType}")]
    private partial void LogPluginLoadError(string pluginPath, Type pluginType);

    [LoggerMessage(LogLevel.Error, "Failed to load plugin {PluginPath}")]
    private partial void LogPluginLoadError(Exception ex, string pluginPath);

    [LoggerMessage(LogLevel.Error, "Failed to unload plugin {PluginPath}")]
    private partial void LogPluginUnloadError(Exception ex, string pluginPath);

    [LoggerMessage(LogLevel.Error, "Failed to invoke plugin {PluginPath}")]
    private partial void LogPluginInvokeError(Exception ex, string pluginPath);

    [LoggerMessage(LogLevel.Error, "Plugin manager operation \"{Operation}\" failed for {PluginName}")]
    private partial void LogOperationError(Exception exception, string operation, string pluginName);
}
