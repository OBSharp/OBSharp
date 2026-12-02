using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace OBSharp;

/// <summary>
/// OB# 插件的基类。宿主从插件程序集中选择一个非抽象子类，通过依赖注入创建实例， 并依次调用 <see cref="Load"/>、 <see cref="PostLoad"/>、 <see cref="Unload"/>。
/// </summary>
public abstract class ObsPlugin(ObsPluginInfo info)
{
    /// <summary>
    /// 插件程序集所在的目录。
    /// </summary>
    public string PluginFolder { get; } = info.PluginFolder;

    /// <summary>
    /// 插件名称，默认为程序集名称。
    /// </summary>
    public virtual string Name
    {
        get
        {
            var type = GetType();
            return type.Assembly.GetName().Name ?? type.Namespace ?? type.Name;
        }
    }

    /// <summary>
    /// 插件描述，默认为 <see langword="null"/>。
    /// </summary>
    public virtual string? Description => null;

    /// <summary>
    /// 初始化插件。
    /// </summary>
    /// <returns>初始化成功时返回 <see langword="true"/>。</returns>
    public abstract bool Load();

    /// <summary>
    /// 在宿主完成初始加载后调用。
    /// </summary>
    public virtual void PostLoad()
    { }

    /// <summary>
    /// 卸载插件并释放插件自行持有的资源。
    /// </summary>
    public virtual void Unload()
    { }

    /// <summary>
    /// 创建以插件名称和目录为默认值的 Host 应用构建器，并接入 OBS 日志。
    /// </summary>
    /// <param name="name">应用名称；省略时使用 <see cref="Name"/>。</param>
    /// <param name="contentRootPath">内容根目录；省略时使用 <see cref="PluginFolder"/>。</param>
    /// <returns>配置完成的 Host 应用构建器。</returns>
    protected virtual IHostApplicationBuilder CreateBuilder(string? name = null, string? contentRootPath = null)
    {
        name ??= Name;
        contentRootPath ??= PluginFolder;

        var builder = Host.CreateApplicationBuilder(settings: new()
        {
            ApplicationName = name,
            ContentRootPath = contentRootPath,
        });

        builder.Logging.AddProvider(new ObsLoggerProvider(name));

        return builder;
    }
}
