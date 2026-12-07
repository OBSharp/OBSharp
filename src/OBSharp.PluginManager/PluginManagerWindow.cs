using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Hosting;

using OBSharp.Interop.OBS.Frontend;
using OBSharp.Interop.Qt;

using OBSharp.PluginManager.Resources;

namespace OBSharp.PluginManager;

/// <summary>
/// 插件管理器窗口。
/// </summary>
/// <remarks>
/// 由依赖注入容器创建；窗口关闭时只隐藏自己而保留面板，以便再次打开时复用已有的控件。
/// </remarks>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "窗口与控件由 OBS 主窗口释放。")]
internal sealed class PluginManagerWindow
{
    private readonly PluginManagerPanel _panel;
    private readonly QDialog _dialog;
    private readonly QWidget _dialogWidget;

    public PluginManagerWindow(PluginManagerPanel panel)
    {
        _panel = panel;

        nint mainWindow = ObsFrontend.GetMainWindow();
        var parent = mainWindow is 0 ? QWidget.Null : new QWidget(mainWindow, ownsHandle: false);

        _dialog = new(parent, QFlags.Zero, ownsHandle: false);
        _dialog.SetModal(false);
        _dialogWidget = _dialog.As<QWidget>();
        _dialogWidget.SetWindowTitle(Resource.WindowTitle);
        _dialogWidget.Resize(560, 420);

        QVBoxLayout layout = new(_dialogWidget, ownsHandle: false);
        layout.As<QLayout>().SetContentsMargins(0, 0, 0, 0);
        var box = layout.As<QBoxLayout>();

        box.AddWidget(_panel.Widget, 1, QFlags.Zero);

        _panel.CloseRequested += OnPanelCloseRequested;
    }

    /// <summary>
    /// 显式释放窗口：停止宿主应用并释放共享的零值 QFlags。
    /// </summary>
    /// <remarks>
    /// 宿主以异步方式启动，卸载时可能尚未完成，因此对尚未启动的宿主调用 <see cref="IHost.StopAsync"/>，
    /// 使它不再继续启动；该调用会被取消，取消异常属于预期情况，不需要记录。
    /// </remarks>
    public void Dispose()
    {
        _panel.CloseRequested -= OnPanelCloseRequested;

        QFlagsExtensions.Release();
    }

    /// <summary>
    /// 显示窗口并刷新插件列表。
    /// </summary>
    public void Show()
    {
        _panel.Refresh();
        _dialogWidget.Show();
        _dialogWidget.Raise();
        _dialogWidget.ActivateWindow();
    }

    /// <summary>
    /// 隐藏窗口并断开面板的信号连接。
    /// </summary>
    public void Hide()
    {
        _panel.Detach();
        _dialogWidget.Hide();
    }

    private void OnPanelCloseRequested(object? sender, EventArgs e) => Hide();
}