using Microsoft.Extensions.Logging;

using OBSharp.Interop.OBS.Frontend;
using OBSharp.Interop.Qt;
using OBSharp.PluginManager.Resources;

namespace OBSharp.PluginManager.UI;

/// <summary>
/// 插件管理器窗口；每次从工具菜单打开时创建，关闭后销毁。
/// </summary>
internal sealed partial class PluginManagerWindow : IDisposable
{
    private const int DeleteOnCloseAttribute = 55;

    private readonly ILogger<PluginManagerWindow> _logger;
    private readonly PluginManagerPanel _panel;
    private readonly QDialog _dialog;
    private readonly QWidget _dialogWidget;
    private readonly List<IDisposable> _disposables = [];

    private bool _closed;
    private bool _disposed;

    public PluginManagerWindow(PluginManagerPanel panel, ILogger<PluginManagerWindow> logger)
    {
        _panel = panel;
        _logger = logger;

        nint mainWindow = ObsFrontend.GetMainWindow();
        var parent = mainWindow is 0 ? null : Track(new QWidget(mainWindow, ownsHandle: false));

        _dialog = Track(new QDialog(parent ?? QWidget.Null, QFlags.Zero, ownsHandle: false));
        _dialog.SetModal(false);
        _dialogWidget = Track(_dialog.As<QWidget>());
        _dialogWidget.SetWindowTitle(Resource.WindowTitle);
        _dialogWidget.Resize(560, 420);

        // 关闭即销毁：Qt 在对话框关闭时删除它以及全部子控件。
        _dialogWidget.SetAttribute(DeleteOnCloseAttribute, true);

        var layout = Track(new QVBoxLayout(_dialogWidget, ownsHandle: false));
        using (var qLayout = layout.As<QLayout>())
            qLayout.SetContentsMargins(0, 0, 0, 0);

        var box = Track(layout.As<QBoxLayout>());

        // 面板创建时没有父控件，由窗口接纳后才能随对话框一起释放。
        _panel.SetParent(_dialogWidget);
        box.AddWidget(_panel.Widget, 1, QFlags.Zero);

        _panel.CloseRequested += OnCloseRequested;
        _dialog.Finished += OnDialogFinished;
    }

    /// <summary>
    /// 窗口关闭后引发。
    /// </summary>
    public event EventHandler? Closed;

    /// <summary>
    /// 显示窗口。
    /// </summary>
    public void Show()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _dialogWidget.Show();
        _dialogWidget.Raise();
        _dialogWidget.ActivateWindow();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _panel.CloseRequested -= OnCloseRequested;
        _dialog.Finished -= OnDialogFinished;

        foreach (var disposable in _disposables)
            disposable.Dispose();

        _disposables.Clear();
    }

    private T Track<T>(T disposable) where T : IDisposable
    {
        _disposables.Add(disposable);
        return disposable;
    }

    private void OnCloseRequested(object? sender, EventArgs e)
    {
        if (_closed)
            return;

        _closed = true;

        try
        {
            _dialogWidget.Close_();
        }
        catch (Exception ex)
        {
            LogCloseFailed(ex);
        }
    }

    private void OnDialogFinished(object? sender, QDialogFinishedEventArgs e)
    {
        _closed = true;
        Closed?.Invoke(this, EventArgs.Empty);
    }

    [LoggerMessage(LogLevel.Error, "PluginManager: failed to close the window")]
    private partial void LogCloseFailed(Exception exception);
}
