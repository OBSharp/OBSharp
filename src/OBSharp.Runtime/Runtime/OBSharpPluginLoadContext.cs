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

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        var name = assemblyName.Name ?? string.Empty;

        // 1. 插件依赖：优先尊重插件自己的 deps.json
        if (_pluginResolver.ResolveAssemblyToPath(assemblyName) is { } pluginPath)
        {
            LogAssemblyFromPlugin(name, pluginPath);
            return LoadFromAssemblyPath(pluginPath);
        }

        // 2. 默认上下文：复用已经加载的程序集
        if (Default.Assemblies.FirstOrDefault(i =>
            AssemblyName.ReferenceMatchesDefinition(i.GetName(), assemblyName)) is { } loaded)
        {
            LogAssemblyAlreadyLoaded(name);
            return loaded;
        }

        LogAssemblyUnresolved(name);
        return base.Load(assemblyName);
    }

    protected override nint LoadUnmanagedDll(string unmanagedDllName)
    {
        var pluginDirectory = Path.GetDirectoryName(path)!;
        var runtimeNative = Path.Combine("runtimes", RuntimeInformation.RuntimeIdentifier, "native");
        var hostDirectory = AppContext.BaseDirectory;

        // 1. 插件 deps.json
        if (_pluginResolver.ResolveUnmanagedDllToPath(unmanagedDllName) is { } pluginPath)
        {
            LogUnmanagedDllResolved(unmanagedDllName, pluginPath);
            return LoadUnmanagedDllFromPath(pluginPath);
        }

        // 2. 插件目录
        if (ResolveNativeLibrary(pluginDirectory, runtimeNative, unmanagedDllName) is { } resolved)
        {
            LogUnmanagedDllResolved(unmanagedDllName, resolved);
            return LoadUnmanagedDllFromPath(resolved);
        }

        // 3. 宿主 deps.json
        if (HostResolver.ResolveUnmanagedDllToPath(unmanagedDllName) is { } hostPath)
        {
            LogUnmanagedDllResolved(unmanagedDllName, hostPath);
            return LoadUnmanagedDllFromPath(hostPath);
        }

        // 4. 宿主目录
        if (ResolveNativeLibrary(hostDirectory, runtimeNative, unmanagedDllName) is { } resolvedHost)
        {
            LogUnmanagedDllResolved(unmanagedDllName, resolvedHost);
            return LoadUnmanagedDllFromPath(resolvedHost);
        }

        LogUnmanagedDllUnresolved(unmanagedDllName);
        return base.LoadUnmanagedDll(unmanagedDllName);
    }

    private static string? ResolveNativeLibrary(
        string directory,
        string runtimeNative,
        string name)
    {
        foreach (var searchDirectory in new[]
                 {
                 Path.Combine(directory, runtimeNative),
                 directory,
             })
        {
            foreach (var fileName in CandidateFileNames(name))
            {
                var candidate = Path.Combine(searchDirectory, fileName);

                if (File.Exists(candidate))
                    return candidate;
            }
        }

        return null;
    }

    /// <summary>
    /// 库名在各平台上可能部署的文件名。
    /// </summary>
    private static IEnumerable<string> CandidateFileNames(string name)
    {
        yield return name;

        if (Path.HasExtension(name))
            yield break;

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
