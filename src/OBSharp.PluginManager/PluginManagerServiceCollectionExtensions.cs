using Microsoft.Extensions.DependencyInjection;

namespace OBSharp.PluginManager;

/// <summary>
/// 插件管理器的依赖注入注册。
/// </summary>
internal static class PluginManagerServiceCollectionExtensions
{
    /// <summary>
    /// 注册插件管理器的菜单项、窗口与面板，并配置菜单标题。
    /// </summary>
    public static IServiceCollection AddPluginManager(this IServiceCollection services, string menuTitle)
    {
        services.AddOptions<PluginManagerOptions>().Configure(value => value.MenuTitle = menuTitle);

        services.AddSingleton<PluginManagerToolsMenu>();
        services.AddTransient<PluginManagerWindow>();
        services.AddTransient<PluginManagerPanel>();

        return services;
    }
}