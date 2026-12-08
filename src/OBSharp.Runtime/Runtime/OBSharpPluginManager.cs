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
    public bool IsLoaded { get; internal set; }

    public IReadOnlyList<OBSharpPluginInfo> Plugins => field ??= [.. OBSharpPluginLocator.Discover()];

    /// <summary>
    /// 启用或禁用一个插件，状态写回插件列表。
    /// </summary>
    /// <returns>操作完成后插件处于期望的状态时返回 <see langword="true"/>。</returns>
    public bool SetEnabled(OBSharpPluginInfo pluginInfo, bool enabled)
    {
        try
        {
            if (!enabled)
            {
                LogDisable(pluginInfo.Name);

                Unload(pluginInfo);

                register.Set(pluginInfo.Name, false);
                return true;
            }
            else
            {
                LogEnable(pluginInfo.Name, pluginInfo.Path);
                if (pluginInfo.Status is OBSharpPluginStatus.Loaded)
                    return true;

                register.Set(pluginInfo.Name, true);
                return Reload(pluginInfo);
            }
        }
        catch (Exception ex)
        {
            LogOperationError(ex, enabled ? "enable" : "disable", pluginInfo.Name);
            return false;
        }
    }
    /// <summary>
    /// 按插件列表中已启用的条目加载所有插件。
    /// </summary>
    public void LoadAll()
    {
        var plugins = Plugins.LeftJoin(register.Plugins, i => i.Name, i => i.Key)
            .Where(i => i.Inner.Value)
            .Select(i => i.Outer);

        foreach (var plugin in plugins)
        {
            Load(plugin);
        }
    }

    /// <summary>
    /// 卸载所有已加载的插件。
    /// </summary>
    public void UnloadAll()
    {
        var plugins = Plugins.LeftJoin(register.Plugins, i => i.Name, i => i.Key)
            .Where(i => i.Inner.Value)
            .Select(i => i.Outer);

        foreach (var plugin in plugins)
        {
            Unload(plugin);
        }
    }

    /// <summary>
    /// 对所有已加载的插件执行一次回调。
    /// </summary>
    public void InvokeAll(Action<IOBSharpPlugin> action)
    {
        var plugins = Plugins.LeftJoin(register.Plugins, i => i.Name, i => i.Key)
            .Where(i => i.Inner.Value)
            .Select(i => i.Outer);

        foreach (var plugin in plugins)
        {
            try
            {
                if (plugin.Instance is { } instance)
                {
                    LogInvokeOne(plugin.Title ?? plugin.Name);
                    action(instance);
                }
                else
                {
                    LogInvokeSkipped(plugin.Path, plugin.Status);
                }
            }
            catch (Exception ex)
            {
                plugin.Exception = ex;
                LogPluginInvokeError(ex, plugin.Path);
            }
        }
    }

    /// <summary>
    /// 加载一个插件。
    /// </summary>
    /// <returns>加载成功时返回 <see langword="true"/>。</returns>
    public bool Load(OBSharpPluginInfo pluginInfo)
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
            if (pluginInfo.IsBuiltIn)
            {
                builder.Services.AddSingleton(register);
                builder.Services.AddSingleton(this);
            }
            builder.Services.AddSingleton(typeof(IOBSharpPlugin), provider => ActivatorUtilities.GetServiceOrCreateInstance(provider, type));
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

            if (IsLoaded)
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
    public void Unload(OBSharpPluginInfo pluginInfo)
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


    /// <summary>
    /// 重新加载一个已启用的插件。
    /// </summary>
    /// <returns>加载成功时返回 <see langword="true"/>；未启用或找不到程序集时返回 <see langword="false"/>。</returns>
    public bool Reload(OBSharpPluginInfo pluginInfo)
    {
        try
        {
            LogReload(pluginInfo.Name, pluginInfo.Path);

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

            return Load(pluginInfo);
        }
        catch (Exception ex)
        {
            LogOperationError(ex, "reload", pluginInfo.Name);
            return false;
        }
    }

    [LoggerMessage(LogLevel.Debug, "Enable {PluginName}: {PluginPath}")]
    private partial void LogEnable(string pluginName, string pluginPath);

    [LoggerMessage(LogLevel.Debug, "Disable {PluginName}")]
    private partial void LogDisable(string pluginName);

    [LoggerMessage(LogLevel.Debug, "Reload {PluginName}: {PluginPath}")]
    private partial void LogReload(string pluginName, string pluginPath);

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
