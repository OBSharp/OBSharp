using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

using Microsoft.Extensions.Logging;

namespace OBSharp.Runtime;

/// <summary>
/// 插件程序集的加载上下文。
/// </summary>
internal sealed partial class OBSharpPluginLoadContext(string path, ILogger logger)
    : AssemblyLoadContext(Path.GetFileNameWithoutExtension(path), true)
{
    private static readonly AssemblyDependencyResolver HostResolver = new(typeof(OBSharpPluginLoadContext).Assembly.Location);
    private readonly AssemblyDependencyResolver _pluginResolver = new(path);

    private readonly ILogger _logger = logger;

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        var name = assemblyName.Name ?? string.Empty;

        if (HostResolver.ResolveAssemblyToPath(assemblyName) is not null)
        {
            LogAssemblyFromHost(name);
            return base.Load(assemblyName);
        }

        if (Default.Assemblies.Any(i => i.GetName().Name == assemblyName.Name))
        {
            LogAssemblyAlreadyLoaded(name);
            return base.Load(assemblyName);
        }

        if (_pluginResolver.ResolveAssemblyToPath(assemblyName) is { Length: not 0 } path)
        {
            LogAssemblyFromPlugin(name, path);
            return LoadFromAssemblyPath(path);
        }

        if (IsSharedFrameworkAssembly(name))
        {
            try
            {
                Assembly fromDefault = Default.LoadFromAssemblyName(assemblyName);
                LogAssemblyFromSharedFramework(name);
                return fromDefault;
            }
            catch (FileNotFoundException)
            {
            }
        }

        LogAssemblyUnresolved(name);
        return base.Load(assemblyName);
    }

    /// <summary>
    /// 是否是共享框架里的程序集。
    /// </summary>
    private static bool IsSharedFrameworkAssembly(string name)
        => name.StartsWith("Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("Microsoft.Extensions", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("Microsoft.Net.Http", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("Microsoft.Win32.", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("System.", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("WindowsBase", StringComparison.OrdinalIgnoreCase);

    protected override nint LoadUnmanagedDll(string unmanagedDllName)
    {
        var pluginDirectory = Path.GetDirectoryName(path)!;
        var runtimeNative = Path.Combine("runtimes", RuntimeInformation.RuntimeIdentifier, "native");

        foreach (var directory in new[]
                 {
                     Path.Combine(AppContext.BaseDirectory, runtimeNative),
                     AppContext.BaseDirectory,
                     Path.Combine(pluginDirectory, runtimeNative),
                     pluginDirectory,
                 })
        {
            foreach (var fileName in CandidateFileNames(unmanagedDllName))
            {
                var libpath = Path.Combine(directory, fileName);
                if (!File.Exists(libpath))
                    continue;

                LogUnmanagedDllResolved(unmanagedDllName, libpath);
                return LoadUnmanagedDllFromPath(libpath);
            }
        }

        LogUnmanagedDllUnresolved(unmanagedDllName);
        return base.LoadUnmanagedDll(unmanagedDllName);
    }

    /// <summary>
    /// 库名在各平台上可能部署的文件名。
    /// </summary>
    private static IEnumerable<string> CandidateFileNames(string name)
    {
        yield return name;

        if (OperatingSystem.IsWindows())
        {
            yield return name + ".dll";
            yield break;
        }

        if (OperatingSystem.IsMacOS())
        {
            yield return name + ".dylib";
            if (!name.StartsWith("lib", StringComparison.Ordinal))
                yield return "lib" + name + ".dylib";

            yield break;
        }

        yield return name + ".so";
        if (!name.StartsWith("lib", StringComparison.Ordinal))
            yield return "lib" + name + ".so";
    }

    [LoggerMessage(LogLevel.Debug, "LoadContext: assembly {AssemblyName} comes from the shared framework")]
    private partial void LogAssemblyFromSharedFramework(string assemblyName);

    [LoggerMessage(LogLevel.Debug, "LoadContext: assembly {AssemblyName} comes from the host")]
    private partial void LogAssemblyFromHost(string assemblyName);

    [LoggerMessage(LogLevel.Debug, "LoadContext: assembly {AssemblyName} is already loaded in the default context")]
    private partial void LogAssemblyAlreadyLoaded(string assemblyName);

    [LoggerMessage(LogLevel.Debug, "LoadContext: assembly {AssemblyName} resolved from the plugin directory: {Path}")]
    private partial void LogAssemblyFromPlugin(string assemblyName, string path);

    [LoggerMessage(LogLevel.Debug, "LoadContext: assembly {AssemblyName} not found in host or plugin; deferring to the default context")]
    private partial void LogAssemblyUnresolved(string assemblyName);

    [LoggerMessage(LogLevel.Debug, "LoadContext: native library {LibraryName} resolved to {Path}")]
    private partial void LogUnmanagedDllResolved(string libraryName, string path);

    [LoggerMessage(LogLevel.Debug, "LoadContext: native library {LibraryName} not found; deferring to the default resolver")]
    private partial void LogUnmanagedDllUnresolved(string libraryName);
}
