using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Logging;

using OBSharp.Interop.OBS.Frontend;
using OBSharp.Interop.Qt;

using OBSharp.PluginManager.Resources;
using OBSharp.Runtime;

namespace OBSharp.PluginManager;

/// <summary>
/// 插件管理器窗口。
/// </summary>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "窗口与控件由 OBS 主窗口释放。")]
internal sealed class PluginManagerWindow
{
    private readonly QDialog _dialog;
    private readonly QWidget _dialogWidget;
    private readonly PluginManagerPanel _panel;

    public PluginManagerWindow(OBSharpPluginManager manager, ILoggerFactory loggerFactory)
    {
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

        _panel = new(manager, loggerFactory.CreateLogger<PluginManagerPanel>(), Hide);
        box.AddWidget(_panel.Widget, 1, QFlags.Zero);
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
}
