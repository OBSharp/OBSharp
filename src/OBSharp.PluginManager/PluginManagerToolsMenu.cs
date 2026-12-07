using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using OBSharp.Interop.OBS.Frontend;
using OBSharp.Interop.Qt;

namespace OBSharp.PluginManager;

/// <summary>
/// OBS「工具」菜单中的插件管理器入口；在菜单被激活时通过 <see cref="ShowRequested"/> 通知订阅者。
/// </summary>
/// <remarks>
/// 由依赖注入容器创建，需要调用 <see cref="Register"/> 才向 OBS 注册菜单项；
/// <see cref="QAction"/> 只订阅自己的原生信号，从不持有指向本对象的回调，因此本对象被释放后不会被原生侧意外激活。
/// </remarks>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "菜单项句柄由 OBS 菜单释放。")]
internal sealed partial class PluginManagerToolsMenu(
    IOptions<PluginManagerOptions> options,
    ILogger<PluginManagerToolsMenu> logger)
{
    private QAction? _action;
    private EventHandler<QActionTriggeredEventArgs>? _triggeredHandler;

    /// <summary>
    /// 菜单项被激活时引发。
    /// </summary>
    public event EventHandler? ShowRequested;

    /// <summary>
    /// 在 OBS 的「工具」菜单中注册菜单项。
    /// </summary>
    public void Register()
    {
        if (_action is not null)
            return;

        try
        {
            nint handle = ObsFrontend.AddToolsMenuQaction(options.Value.MenuTitle);
            if (handle is 0)
            {
                LogRegisterFailed();
                return;
            }

            // 句柄归 OBS 菜单所有；生命周期只取决于本对象，即使菜单项保持可见也不需要额外的取消订阅字段。
            _action = new(handle, ownsHandle: false);
            _triggeredHandler = OnTriggered;
            _action.Triggered += _triggeredHandler;
            LogRegistered();
        }
        catch (Exception ex)
        {
            LogRegisterError(ex);
        }
    }

    /// <summary>
    /// 隐藏菜单项并断开原生信号连接。
    /// </summary>
    public void Unregister()
    {
        if (_action is not { } action)
            return;

        _action = null;

        try
        {
            if (_triggeredHandler is not null)
                action.Triggered -= _triggeredHandler;

            _triggeredHandler = null;
            action.SetVisible(false);
        }
        catch (Exception ex)
        {
            LogUnregisterError(ex);
        }
    }

    private void OnTriggered(object? sender, QActionTriggeredEventArgs e) => ShowRequested?.Invoke(this, EventArgs.Empty);

    [LoggerMessage(LogLevel.Information, "PluginManager: tools menu item registered")]
    private partial void LogRegistered();

    [LoggerMessage(LogLevel.Error, "PluginManager: OBS refused the tools menu item (no main window?)")]
    private partial void LogRegisterFailed();

    [LoggerMessage(LogLevel.Error, "PluginManager: failed to register the tools menu item")]
    private partial void LogRegisterError(Exception exception);

    [LoggerMessage(LogLevel.Error, "PluginManager: failed to unregister the tools menu item")]
    private partial void LogUnregisterError(Exception exception);
}