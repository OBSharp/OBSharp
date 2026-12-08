using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Logging;

using OBSharp.Interop.OBS.Frontend;
using OBSharp.Interop.Qt;

using OBSharp.PluginManager.Resources;

namespace OBSharp.PluginManager;

/// <summary>
/// 插件管理器窗口；每次从工具菜单打开时创建，关闭后销毁。
/// </summary>
/// <remarks>
/// 由依赖注入容器为每次打开单独创建。对话框带 <c>Qt::WA_DeleteOnClose</c>，关闭时由 Qt 析构对话框及其全部子控件，
/// 插件列表随之释放，因此不用再显式保留或复用任何窗口对象。
/// </remarks>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "对话框与控件由 Qt 在关闭时析构。")]
[SuppressMessage(
    "Reliability",
    "CA2000:Dispose objects before losing scope",
    Justification = "父控件由 Qt 的所有权关系管理，包装对象只是句柄，不需要逐个释放。")]
internal sealed partial class PluginManagerWindow
{
    private const int DeleteOnCloseAttribute = 55;

    private readonly ILogger<PluginManagerWindow> _logger;
    private readonly PluginManagerPanel _panel;
    private readonly QDialog _dialog;
    private readonly QWidget _dialogWidget;

    private bool _closed;

    public PluginManagerWindow(PluginManagerPanel panel, ILogger<PluginManagerWindow> logger)
    {
        _panel = panel;
        _logger = logger;

        nint mainWindow = ObsFrontend.GetMainWindow();
        var parent = mainWindow is 0 ? QWidget.Null : new QWidget(mainWindow, ownsHandle: false);

        _dialog = new(parent, QFlags.Zero, ownsHandle: false);
        _dialog.SetModal(false);
        _dialogWidget = _dialog.As<QWidget>();
        _dialogWidget.SetWindowTitle(Resource.WindowTitle);
        _dialogWidget.Resize(560, 420);

        // 关闭即销毁：Qt 在对话框关闭时删除它以及全部子控件，插件列表随之释放。
        _dialogWidget.SetAttribute(DeleteOnCloseAttribute, true);

        QVBoxLayout layout = new(_dialogWidget, ownsHandle: false);
        layout.As<QLayout>().SetContentsMargins(0, 0, 0, 0);
        var box = layout.As<QBoxLayout>();

        // 面板创建时没有父控件，由窗口接纳后才能随对话框一起释放。
        _panel.SetParent(_dialogWidget);
        box.AddWidget(_panel.Widget, 1, QFlags.Zero);

        _panel.CloseRequested += OnCloseRequested;
    }

    /// <summary>
    /// 显示窗口。
    /// </summary>
    public void Show()
    {
        _dialogWidget.Show();
        _dialogWidget.Raise();
        _dialogWidget.ActivateWindow();
    }

    private void OnCloseRequested(object? sender, EventArgs e)
    {
        if (_closed)
            return;

        _closed = true;

        try
        {
            _panel.CloseRequested -= OnCloseRequested;

            // Close_() 对应原生的 QWidget::close；带 WA_DeleteOnClose 时 Qt 会在关闭后立即删除该对话框。
            _dialogWidget.Close_();
        }
        catch (Exception ex)
        {
            LogCloseFailed(ex);
        }
    }

    [LoggerMessage(LogLevel.Error, "PluginManager: failed to close the window")]
    private partial void LogCloseFailed(Exception exception);
}