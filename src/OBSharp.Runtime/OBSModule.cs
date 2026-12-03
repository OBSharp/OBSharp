using System.Diagnostics;
using System.Runtime.InteropServices;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using OBSharp.Interop.OBS;
using OBSharp.Runtime;

using Host = Microsoft.Extensions.Hosting.Host;

namespace OBSharp;

public static partial class OBSModule
{
    private static IHost? s_app;

    [UnmanagedCallersOnly]
    public static void SetPointer(nint lpModule)
    {
        Module module = new(lpModule, false);

        var moduleBinary = Obs.GetModuleBinaryPath(module);
        var binaryPath = moduleBinary is null ? null : Path.GetDirectoryName(moduleBinary);
        var dataPath = Obs.GetModuleDataPath(module);
        Debug.Assert(!string.IsNullOrEmpty(binaryPath));
        Debug.Assert(!string.IsNullOrEmpty(dataPath));

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings()
        {
            ApplicationName = "OB#",
            ContentRootPath = dataPath,
        });
        builder.Logging.AddProvider(new ObsLoggerProvider("OBSharp"));

        builder.Services
            .AddOptions<OBSharpHostOptions>()
            .BindConfiguration("OBSharp")
            .Configure(options =>
            {
                options.BinaryPath ??= binaryPath;
                options.DataPath ??= dataPath;
            });

        builder.Services.AddSingleton<OBSharpPluginRegister>();
        builder.Services.AddSingleton<OBSharpPluginLocator>();
        // OBSharpPluginManager 的构造函数是 internal（不对外开放构造），DI 只能通过工厂注册来实例化。
        builder.Services.AddSingleton(sp => new OBSharpPluginManager(
            sp.GetRequiredService<OBSharpPluginRegister>(),
            sp.GetRequiredService<OBSharpPluginLocator>(),
            sp.GetRequiredService<IOptions<OBSharpHostOptions>>(),
            sp.GetRequiredService<ILogger<OBSharpPluginManager>>(),
            sp.GetRequiredService<ILoggerFactory>(),
            sp));
        builder.Services.AddSingleton<OBSharpHost>();

        s_app = builder.Build();

        var startupLogger = s_app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("OBSharp.OBSModule");
        LogModuleBinaryPath(startupLogger, binaryPath);
        LogModuleDataPath(startupLogger, dataPath);
        LogManagedHostPath(startupLogger, AppContext.BaseDirectory);
        LogRuntimeVersion(startupLogger, Environment.Version);
    }

    [UnmanagedCallersOnly]
    public static int Load()
    {
        if (s_app is null)
            return 0;

        var logger = s_app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("OBSharp.OBSModule");
        LogLoadStarting(logger);

        s_app.Start();
        LogHostStarted(logger);

        var loaded = s_app.Services.GetRequiredService<OBSharpHost>().Load();
        LogLoadFinished(logger, loaded);
        return loaded ? 1 : 0;
    }

    [UnmanagedCallersOnly]
    public static void PostLoad()
    {
        if (s_app is null)
            return;

        LogPostLoadNotifying(s_app.Services.GetRequiredService<ILoggerFactory>()
            .CreateLogger("OBSharp.OBSModule"));

        s_app.Services.GetRequiredService<OBSharpHost>().PostLoad();
    }

    [UnmanagedCallersOnly]
    public static void Unload()
    {
        if (s_app is null)
            return;

        var logger = s_app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("OBSharp.OBSModule");
        LogUnloadStoppingPlugins(logger);

        s_app.Services.GetRequiredService<OBSharpHost>().Unload();

        LogUnloadStoppingHost(logger);
        s_app.StopAsync().Wait();
        LogUnloadDone(logger);
    }

    [UnmanagedCallersOnly]
    public static nint GetName()
    {
        if (s_app is null)
            return 0;

        var name = s_app.Services.GetRequiredService<OBSharpHost>().Name;
        return Marshal.StringToCoTaskMemUTF8(name);
    }

    [UnmanagedCallersOnly]
    public static nint GetDescription()
    {
        if (s_app is null)
            return 0;

        var description = s_app.Services.GetRequiredService<OBSharpHost>().Description;
        return Marshal.StringToCoTaskMemUTF8(description);
    }

    [UnmanagedCallersOnly]
    public static void SetLocale(nint locale)
    {
        if (s_app is null)
            return;

        s_app.Services.GetRequiredService<OBSharpHost>().SetLocale(Marshal.PtrToStringUTF8(locale));
    }

    [UnmanagedCallersOnly]
    public static void FreeLocale()
    {
        if (s_app is null)
            return;

        s_app.Services.GetRequiredService<OBSharpHost>().FreeLocale();
    }

    [LoggerMessage(LogLevel.Debug, "Module binary path: {BinaryPath}")]
    private static partial void LogModuleBinaryPath(ILogger logger, string? binaryPath);

    [LoggerMessage(LogLevel.Debug, "Module data path:   {DataPath}")]
    private static partial void LogModuleDataPath(ILogger logger, string? dataPath);

    [LoggerMessage(LogLevel.Debug, "Managed host path:  {ManagedPath}")]
    private static partial void LogManagedHostPath(ILogger logger, string? managedPath);

    [LoggerMessage(LogLevel.Debug, ".NET runtime:       {RuntimeVersion}")]
    private static partial void LogRuntimeVersion(ILogger logger, Version runtimeVersion);

    [LoggerMessage(LogLevel.Debug, "OBSModule.Load: starting the host")]
    private static partial void LogLoadStarting(ILogger logger);

    [LoggerMessage(LogLevel.Debug, "OBSModule.Load: host started; beginning plugin load")]
    private static partial void LogHostStarted(ILogger logger);

    [LoggerMessage(LogLevel.Debug, "OBSModule.Load: finished (result={Result})")]
    private static partial void LogLoadFinished(ILogger logger, bool result);

    [LoggerMessage(LogLevel.Debug, "OBSModule.PostLoad: notifying plugins")]
    private static partial void LogPostLoadNotifying(ILogger logger);

    [LoggerMessage(LogLevel.Debug, "OBSModule.Unload: stopping plugins")]
    private static partial void LogUnloadStoppingPlugins(ILogger logger);

    [LoggerMessage(LogLevel.Debug, "OBSModule.Unload: stopping the host")]
    private static partial void LogUnloadStoppingHost(ILogger logger);

    [LoggerMessage(LogLevel.Debug, "OBSModule.Unload: done")]
    private static partial void LogUnloadDone(ILogger logger);
}
