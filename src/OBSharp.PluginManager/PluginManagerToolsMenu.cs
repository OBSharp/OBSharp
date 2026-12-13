using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using OBSharp.Interop.OBS.Frontend;
using OBSharp.Interop.Qt;

namespace OBSharp.PluginManager;

/// <summary>
/// OBS「工具」菜单中的插件管理器入口；在菜单被激活时通过 <see cref="ShowRequested"/> 通知订阅者。
/// </summary>
internal sealed partial class PluginManagerToolsMenu(
    IOptions<PluginManagerOptions> options,
    ILogger<PluginManagerToolsMenu> logger) : IDisposable
{
    private QAction? _action;
    private EventHandler<QActionTriggeredEventArgs>? _triggeredHandler;
    private bool _disposed;

    /// <summary>
    /// 菜单项被激活时引发。
    /// </summary>
    public event EventHandler? ShowRequested;

    /// <summary>
    /// 在 OBS 的「工具」菜单中注册菜单项。
    /// </summary>
    public void Register()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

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

            // 句柄归 OBS 菜单所有，此处仅持有非拥有包装器。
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
        finally
        {
            action.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Unregister();
    }

    private void OnTriggered(object? sender, QActionTriggeredEventArgs e)
        => ShowRequested?.Invoke(this, EventArgs.Empty);

    [LoggerMessage(LogLevel.Information, "PluginManager: tools menu item registered")]
    private partial void LogRegistered();

    [LoggerMessage(LogLevel.Error, "PluginManager: OBS refused the tools menu item (no main window?)")]
    private partial void LogRegisterFailed();

    [LoggerMessage(LogLevel.Error, "PluginManager: failed to register the tools menu item")]
    private partial void LogRegisterError(Exception exception);

    [LoggerMessage(LogLevel.Error, "PluginManager: failed to unregister the tools menu item")]
    private partial void LogUnregisterError(Exception exception);
}
