using Microsoft.Extensions.Hosting;

namespace OBSharp;

/// <summary>
/// OB# 插件接口，定义插件的基本信息和生命周期方法。
/// </summary>
public interface IOBSharpPlugin : IHostedService
{
    /// <summary>
    /// 插件名称，默认为程序集名称。
    /// </summary>
    string Name
    {
        get
        {
            var type = GetType();
            return type.Assembly.GetName().Name ?? type.Namespace ?? type.Name;
        }
    }

    string? Description => null;

    /// <summary>
    /// 初始化插件所需的宿主应用程序构建器。
    /// </summary>
    /// <param name="builder"></param>
    static virtual void Initialize(IHostApplicationBuilder builder)
        => _ = builder;

    /// <summary>
    /// 加载插件并进行初始化。
    /// </summary>
    /// <returns></returns>
    bool Load()
        => true;

    /// <summary>
    /// 在插件加载完成后调用，进行后续初始化操作。
    /// </summary>
    void PostLoad()
    { }

    /// <summary>
    /// 卸载插件并释放插件自行持有的资源。
    /// </summary>
    void Unload()
    { }

    /// <summary>
    /// 启动插件时调用。
    /// </summary>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    Task IHostedService.StartAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;

    /// <summary>
    /// 停止插件时调用。
    /// </summary>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    Task IHostedService.StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}
