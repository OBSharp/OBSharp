using System.Runtime.InteropServices;

namespace OBSharp.Runtime;

/// <summary>
/// 托管插件的搜索位置：Runtime 程序集所在目录，然后是各个 OBS 插件目录。
/// </summary>
internal sealed class OBSharpPluginLocator()
{
    /// <summary>
    /// 托管插件程序集的扩展名。
    /// </summary>
    public const string Extension = ".cil";

    private const string PluginBundleExtension = ".plugin";
    private const string EnvironmentVariable = "OBS_PLUGINS_PATH";

    private static IEnumerable<OBSharpPluginSearchPath> SearchPaths()
    {
        yield return new(AppContext.BaseDirectory, OBSharpPluginPathKind.Folder, true);
        yield return new(AppContext.BaseDirectory, OBSharpPluginPathKind.Flat, true);

        if (OperatingSystem.IsWindows())
        {
            foreach (string directory in EnvironmentPluginDirectories())
                yield return new(directory, OBSharpPluginPathKind.Folder);

            if (ParentOfRuntimeDirectory() is { } parent)
            {
                yield return new(parent, OBSharpPluginPathKind.Folder);
                yield return new(parent, OBSharpPluginPathKind.Flat);
            }

            string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            if (!string.IsNullOrEmpty(common))
                yield return new(Path.Combine(common, "obs-studio", "plugins"), OBSharpPluginPathKind.Folder);
        }
        else if (OperatingSystem.IsMacOS())
        {
            foreach (string directory in EnvironmentPluginDirectories())
                yield return new(directory, OBSharpPluginPathKind.Bundle);

            string support = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Library", "Application Support");
            yield return new(Path.Combine(support, "obs-studio", "plugins"), OBSharpPluginPathKind.Bundle);

            if (MacPluginsDirectory() is { } plugins)
                yield return new(plugins, OBSharpPluginPathKind.Bundle);
        }
        else
        {
            foreach (string directory in EnvironmentPluginDirectories())
                yield return new(directory, OBSharpPluginPathKind.Folder);

            if (ParentOfRuntimeDirectory() is { } parent)
            {
                yield return new(parent, OBSharpPluginPathKind.Folder);
                yield return new(parent, OBSharpPluginPathKind.Flat);
            }

            foreach (string directory in LinuxSystemPluginDirectories())
                yield return new(directory, OBSharpPluginPathKind.Flat);

            yield return new(Path.Combine(XdgDataHome(), "obs-studio", "plugins"), OBSharpPluginPathKind.Folder);
        }
    }

    /// <summary>
    /// 扫描全部搜索位置，列出找到的托管插件。
    /// </summary>
    public static IEnumerable<OBSharpPluginInfo> Discover()
    {
        HashSet<string> discoveredPaths = [with(PathComparison)];

        foreach (var root in SearchPaths())
        {
            if (!Directory.Exists(root.Path))
                continue;

            switch (root.Kind)
            {
                case OBSharpPluginPathKind.Folder:
                    foreach (string subdirectory in Directory.EnumerateDirectories(root.Path, "*", SearchOption.TopDirectoryOnly))
                    {
                        string name = Path.GetFileName(subdirectory);
                        string path = Path.Combine(subdirectory, name + Extension);
                        if (File.Exists(path))
                        {
                            string fullPath = Path.GetFullPath(path);
                            if (!discoveredPaths.Add(fullPath))
                                continue;

                            yield return new(name, fullPath)
                            {
                                IsBuiltIn = root.IsBuiltIn
                            };
                        }
                    }

                    break;

                case OBSharpPluginPathKind.Flat:
                    foreach (string file in Directory.EnumerateFiles(root.Path, "*" + Extension, SearchOption.TopDirectoryOnly))
                    {
                        string fullPath = Path.GetFullPath(file);
                        if (!discoveredPaths.Add(fullPath))
                            continue;

                        yield return new(Path.GetFileNameWithoutExtension(file), fullPath)
                        {
                            IsBuiltIn = root.IsBuiltIn
                        };
                    }

                    break;

                case OBSharpPluginPathKind.Bundle:
                    foreach (string bundle in Directory.EnumerateDirectories(root.Path))
                    {
                        if (!bundle.EndsWith(PluginBundleExtension, StringComparison.OrdinalIgnoreCase))
                            continue;

                        string name = Path.GetFileNameWithoutExtension(bundle);
                        string path = Path.Combine(bundle, "Contents", "MacOS", name + Extension);
                        if (File.Exists(path))
                        {
                            string fullPath = Path.GetFullPath(path);
                            if (!discoveredPaths.Add(fullPath))
                                continue;

                            yield return new(name, fullPath)
                            {
                                IsBuiltIn = root.IsBuiltIn
                            };
                        }
                    }
                    break;

                default:
                    throw new NotSupportedException("Unsupported plugin path kind");
            }
        }
    }

    private static StringComparer PathComparison => OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    private static string? ParentOfRuntimeDirectory()
    {
        string? parent = Path.GetDirectoryName(AppContext.BaseDirectory);
        return string.IsNullOrEmpty(parent) ? null : parent;
    }

    private static string? MacPluginsDirectory()
    {
        string? contents = Path.GetDirectoryName(AppContext.BaseDirectory);
        if (contents is null)
            return null;

        string? bundle = Path.GetDirectoryName(contents);
        if (bundle is null || !bundle.EndsWith(PluginBundleExtension, StringComparison.OrdinalIgnoreCase))
            return null;

        return Path.GetDirectoryName(bundle);
    }

    private static IEnumerable<string> EnvironmentPluginDirectories()
    {
        string? value = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(value))
            yield break;

        foreach (string part in value.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string directory = part.Trim().Trim('"');
            if (!string.IsNullOrEmpty(directory))
                yield return directory;
        }
    }

    private static IEnumerable<string> LinuxSystemPluginDirectories()
    {
        if (LibraryTriplet() is { } triplet)
            yield return Path.Combine("/usr", "lib", triplet, "obs-modules", "plugins");

        yield return Path.Combine("/usr", "lib64", "obs-modules", "plugins");
        yield return Path.Combine("/usr", "lib", "obs-modules", "plugins");
    }

    private static string? LibraryTriplet() => RuntimeInformation.ProcessArchitecture switch
    {
        Architecture.X64 => "x86_64-linux-gnu",
        Architecture.Arm64 => "aarch64-linux-gnu",
        Architecture.Arm => "arm-linux-gnueabihf",
        Architecture.X86 => "i386-linux-gnu",
        _ => null,
    };

    private static string XdgDataHome()
    {
        string? xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (!string.IsNullOrWhiteSpace(xdg))
            return xdg;

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".local", "share");
    }

    private sealed record class OBSharpPluginSearchPath(string Path, OBSharpPluginPathKind Kind, bool IsBuiltIn = false);

    private enum OBSharpPluginPathKind
    {
        /// <summary>
        /// <c>&lt;目录&gt;/&lt;插件&gt;/&lt;插件&gt;.cil</c>。
        /// </summary>
        Folder,

        /// <summary>
        /// <c>&lt;目录&gt;/&lt;插件&gt;.cil</c>。
        /// </summary>
        Flat,

        /// <summary>
        /// <c>&lt;目录&gt;/&lt;插件&gt;.plugin/Contents/MacOS/&lt;插件&gt;.cil</c>。
        /// </summary>
        Bundle,
    }
}
