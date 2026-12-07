using System.Runtime.InteropServices;

namespace OBSharp.Runtime;

/// <summary>
/// 一个托管插件的位置。
/// </summary>
internal sealed record OBSharpPluginLocation(string Name, string Path);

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

    /// <summary>
    /// 按搜索顺序解析插件名对应的程序集；找不到时返回 <see langword="null"/>。
    /// </summary>
    public static OBSharpPluginLocation? Resolve(string name)
    {
        foreach (string path in Candidates(name))
        {
            if (File.Exists(path))
                return new(name, path);
        }

        return null;
    }

    /// <summary>
    /// 扫描全部搜索位置，列出找到的托管插件。
    /// </summary>
    public static IReadOnlyList<OBSharpPluginLocation> Discover()
    {
        var locations = new List<OBSharpPluginLocation>();
        var names = new HashSet<string>(NameComparison);
        var paths = new HashSet<string>(PathComparison);

        foreach (var root in Roots())
        {
            if (!Directory.Exists(root.Path))
                continue;

            switch (root.Kind)
            {
                case SearchKind.Folder:
                    ScanFolders(root.Path);
                    break;

                case SearchKind.Flat:
                    ScanFiles(root.Path);
                    break;

                default:
                    ScanBundles(root.Path);
                    break;
            }
        }

        return locations;

        void Add(string name, string path)
        {
            if (string.IsNullOrEmpty(name) || !names.Add(name) || !paths.Add(path))
                return;

            locations.Add(new(name, path));
        }

        void ScanFolders(string directory)
        {
            foreach (string subdirectory in Directory.EnumerateDirectories(directory))
            {
                string name = Path.GetFileName(subdirectory);
                string path = Path.Combine(subdirectory, name + Extension);
                if (File.Exists(path))
                    Add(name, path);
            }
        }

        void ScanFiles(string directory)
        {
            foreach (string file in Directory.EnumerateFiles(directory, "*" + Extension, SearchOption.TopDirectoryOnly))
                Add(Path.GetFileNameWithoutExtension(file), file);
        }

        void ScanBundles(string directory)
        {
            foreach (string bundle in Directory.EnumerateDirectories(directory))
            {
                if (!bundle.EndsWith(PluginBundleExtension, StringComparison.OrdinalIgnoreCase))
                    continue;

                string name = Path.GetFileNameWithoutExtension(bundle);
                string path = Path.Combine(bundle, "Contents", "MacOS", name + Extension);
                if (File.Exists(path))
                    Add(name, path);
            }
        }
    }

    private static IEnumerable<string> Candidates(string name)
    {
        foreach (var root in Roots())
        {
            yield return root.Kind switch
            {
                SearchKind.Folder => Path.Combine(root.Path, name, name + Extension),
                SearchKind.Flat => Path.Combine(root.Path, name + Extension),
                SearchKind.Bundle => Path.Combine(root.Path, name + PluginBundleExtension, "Contents", "MacOS", name + Extension),
                _ => throw new NotSupportedException("Unsupported search kind"),
            };
        }
    }

    private static IEnumerable<SearchRoot> Roots()
    {
        yield return new(AppContext.BaseDirectory, SearchKind.Folder);
        yield return new(AppContext.BaseDirectory, SearchKind.Flat);

        if (OperatingSystem.IsWindows())
        {
            foreach (var root in WindowsRoots())
                yield return root;
        }
        else if (OperatingSystem.IsMacOS())
        {
            foreach (var root in MacRoots())
                yield return root;
        }
        else
        {
            foreach (var root in LinuxRoots())
                yield return root;
        }
    }

    private static IEnumerable<SearchRoot> WindowsRoots()
    {
        foreach (string directory in EnvironmentPluginDirectories())
            yield return new(directory, SearchKind.Folder);

        if (ParentOfRuntimeDirectory() is { } parent)
        {
            yield return new(parent, SearchKind.Folder);
            yield return new(parent, SearchKind.Flat);
        }

        string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        if (!string.IsNullOrEmpty(common))
            yield return new(Path.Combine(common, "obs-studio", "plugins"), SearchKind.Folder);
    }

    private static IEnumerable<SearchRoot> LinuxRoots()
    {
        foreach (string directory in EnvironmentPluginDirectories())
            yield return new(directory, SearchKind.Folder);

        if (ParentOfRuntimeDirectory() is { } parent)
        {
            yield return new(parent, SearchKind.Folder);
            yield return new(parent, SearchKind.Flat);
        }

        foreach (string directory in LinuxSystemPluginDirectories())
            yield return new(directory, SearchKind.Flat);

        yield return new(Path.Combine(XdgDataHome(), "obs-studio", "plugins"), SearchKind.Folder);
    }

    private static IEnumerable<SearchRoot> MacRoots()
    {
        foreach (string directory in EnvironmentPluginDirectories())
            yield return new(directory, SearchKind.Bundle);

        string support = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Library", "Application Support");
        yield return new(Path.Combine(support, "obs-studio", "plugins"), SearchKind.Bundle);

        if (MacPluginsDirectory() is { } plugins)
            yield return new(plugins, SearchKind.Bundle);
    }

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

    private static StringComparer NameComparison => OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    private static StringComparer PathComparison => OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    private readonly record struct SearchRoot(string Path, SearchKind Kind);

    private enum SearchKind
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
