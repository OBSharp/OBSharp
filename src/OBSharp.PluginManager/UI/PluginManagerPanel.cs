using System.Globalization;
using System.Text;

using Microsoft.Extensions.Logging;

using OBSharp.Interop.Qt;
using OBSharp.PluginManager.Resources;
using OBSharp.Runtime;

namespace OBSharp.PluginManager.UI;

/// <summary>
/// 插件管理器的面板内容：插件列表与保存、不保存操作。
/// </summary>
internal sealed partial class PluginManagerPanel : IDisposable
{
    private static readonly CompositeFormat SaveFailedFormat = CompositeFormat.Parse(Resource.SaveFailedFormat);

    private const string SwitchStyleSheet = """
        QPushButton {
            min-width: 36px;
            max-width: 36px;
            min-height: 20px;
            max-height: 20px;
            border-radius: 10px;
            border: none;
            background-color: palette(dark);
            padding: 0px;
        }
        QPushButton:checked {
            background-color: palette(highlight);
        }
        """;

    private const string SwitchKnobStyleSheet = """
        QFrame {
            border-radius: 7px;
            border: none;
            background-color: #ffffff;
        }
        """;

    private const int CardGap = 4;

    private readonly OBSharpPluginManager _manager;
    private readonly OBSharpPluginRegister _register;
    private readonly ILogger<PluginManagerPanel> _logger;
    private readonly QBoxLayout _root;
    private readonly QScrollArea _scroll;
    private readonly QAbstractButton _saveButton;
    private readonly QAbstractButton _dontSaveButton;
    private readonly QLabel _error;
    private readonly QWidget _errorWidget;
    private readonly List<PluginCard> _cards = [];
    private readonly List<IDisposable> _disposables = [];

    private bool _disposed;

    public PluginManagerPanel(OBSharpPluginManager manager, OBSharpPluginRegister register, ILogger<PluginManagerPanel> logger)
    {
        _manager = manager;
        _register = register;
        _logger = logger;

        Widget = Track(new QWidget(QWidget.Null, QFlags.Zero, ownsHandle: false));
        Widget.SetMinimumSize(520, 380);

        var vertical = Track(new QVBoxLayout(Widget, ownsHandle: false));
        _root = Track(vertical.As<QBoxLayout>());
        using (var rootLayout = vertical.As<QLayout>())
            rootLayout.SetContentsMargins(12, 12, 12, 12);

        _scroll = Track(new QScrollArea(Widget, ownsHandle: false)
        {
            WidgetResizable = true
        });

        _error = Track(new QLabel(string.Empty, Widget, QFlags.Zero, ownsHandle: false));
        _error.WordWrap = true;
        _errorWidget = Track(_error.As<QWidget>());
        _errorWidget.Hide();

        var footer = Track(new QWidget(Widget, QFlags.Zero, ownsHandle: false));
        var footerRow = Track(new QHBoxLayout(footer, ownsHandle: false));
        var footerBox = Track(footerRow.As<QBoxLayout>());
        using (var footerLayout = footerRow.As<QLayout>())
            footerLayout.SetContentsMargins(0, 10, 0, 0);

        using var savePushButton = new QPushButton(Resource.SaveButton, footer, ownsHandle: false);
        _saveButton = Track(savePushButton.As<QAbstractButton>());
        _saveButton.Clicked += OnSaveClicked;

        using var dontSavePushButton = new QPushButton(Resource.DontSaveButton, footer, ownsHandle: false);
        _dontSaveButton = Track(dontSavePushButton.As<QAbstractButton>());
        _dontSaveButton.Clicked += OnDontSaveClicked;

        footerBox.AddStretch(1);
        using (var saveWidget = savePushButton.As<QWidget>())
            footerBox.AddWidget(saveWidget, 0, QFlags.Zero);
        footerBox.AddWidget(CreateSpacer(footer, 8, 0), 0, QFlags.Zero);
        using (var dontSaveWidget = dontSavePushButton.As<QWidget>())
            footerBox.AddWidget(dontSaveWidget, 0, QFlags.Zero);

        _root.AddWidget(_errorWidget, 0, QFlags.Zero);
        using (var scrollWidget = _scroll.As<QWidget>())
            _root.AddWidget(scrollWidget, 1, QFlags.Zero);
        _root.AddWidget(footer, 0, QFlags.Zero);

        Refresh();
    }

    /// <summary>
    /// 面板的原生 QWidget。
    /// </summary>
    public QWidget Widget { get; }

    /// <summary>
    /// 面板通过「保存」或「不保存」结束操作时引发。
    /// </summary>
    public event EventHandler? CloseRequested;

    /// <summary>
    /// 把面板挂到指定的父控件下。
    /// </summary>
    /// <param name="parent">容纳面板的父控件。</param>
    public void SetParent(QWidget parent)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Widget.SetParent(parent);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _saveButton.Clicked -= OnSaveClicked;
        _dontSaveButton.Clicked -= OnDontSaveClicked;
        _cards.Clear();

        foreach (var disposable in _disposables)
            disposable.Dispose();

        _disposables.Clear();
    }

    private T Track<T>(T disposable) where T : IDisposable
    {
        _disposables.Add(disposable);
        return disposable;
    }

    private void OnSaveClicked(object? sender, QAbstractButtonClickedEventArgs e)
    {
        List<string> failures = [];

        foreach (var card in _cards)
        {
            if (card.Toggle is not { } toggle)
                continue;

            bool desired = toggle.IsChecked;
            if (desired == _register.IsEnabled(card.Plugin.Name))
                continue;

            try
            {
                if (!_manager.SetEnabled(card.Plugin, desired))
                    failures.Add(card.Plugin.Name);
            }
            catch (Exception ex)
            {
                LogSaveFailed(ex, card.Plugin.Name);
                failures.Add(card.Plugin.Name);
            }
        }

        if (failures.Count is not 0)
        {
            ShowError(string.Format(
                CultureInfo.CurrentCulture,
                SaveFailedFormat,
                string.Join(", ", failures)));
            return;
        }

        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnDontSaveClicked(object? sender, QAbstractButtonClickedEventArgs e)
        => CloseRequested?.Invoke(this, EventArgs.Empty);

    private void Refresh()
    {
        try
        {
            _cards.Clear();
            _error.SetText(string.Empty);
            _errorWidget.Hide();

            var plugins = _manager.Plugins;
            var content = Track(new QWidget(QWidget.Null, QFlags.Zero, ownsHandle: false));
            var contentLayout = Track(new QVBoxLayout(content, ownsHandle: false));
            var contentBox = Track(contentLayout.As<QBoxLayout>());
            using (var layout = contentLayout.As<QLayout>())
                layout.SetContentsMargins(0, 0, 0, 0);

            if (plugins.Count is 0)
            {
                using var empty = new QLabel(Resource.EmptyList, content, QFlags.Zero, ownsHandle: false);
                empty.WordWrap = true;
                using var emptyWidget = empty.As<QWidget>();
                contentBox.AddWidget(emptyWidget, 0, QFlags.Zero);
            }
            else
            {
                for (int i = 0; i < plugins.Count; i++)
                {
                    if (i > 0)
                        contentBox.AddWidget(CreateSpacer(content, 0, CardGap), 0, QFlags.Zero);

                    var card = BuildCard(content, plugins[i]);
                    _cards.Add(card);
                    using var rowWidget = card.Row.As<QWidget>();
                    contentBox.AddWidget(rowWidget, 0, QFlags.Zero);
                }
            }

            contentBox.AddStretch(1);
            _scroll.SetWidget(content);
        }
        catch (Exception ex)
        {
            LogRefreshFailed(ex);
        }
    }

    private PluginCard BuildCard(QWidget parent, OBSharpPluginInfo plugin)
    {
        var row = Track(new QFrame(parent, QFlags.Zero, ownsHandle: false)
        {
            FrameShape = 6
        });

        using var rowWidget = row.As<QWidget>();
        var layout = Track(new QHBoxLayout(rowWidget, ownsHandle: false));
        var rowBox = Track(layout.As<QBoxLayout>());
        using (var rowLayout = layout.As<QLayout>())
            rowLayout.SetContentsMargins(8, 4, 8, 4);

        var text = Track(new QWidget(rowWidget, QFlags.Zero, ownsHandle: false));
        var textColumn = Track(new QVBoxLayout(text, ownsHandle: false));
        var textBox = Track(textColumn.As<QBoxLayout>());
        using (var textLayout = textColumn.As<QLayout>())
            textLayout.SetContentsMargins(0, 0, 0, 0);

        using var title = new QLabel(plugin.Title, text, QFlags.Zero, ownsHandle: false);
        title.WordWrap = false;
        using var titleWidget = title.As<QWidget>();
        textBox.AddWidget(titleWidget, 0, QFlags.Zero);

        string? detail = plugin.Description;
        if (!string.IsNullOrEmpty(detail))
        {
            using var subtitle = new QLabel(detail, text, QFlags.Zero, ownsHandle: false);
            subtitle.WordWrap = false;
            using var subtitleWidget = subtitle.As<QWidget>();
            textBox.AddWidget(subtitleWidget, 0, QFlags.Zero);
        }

        rowBox.AddWidget(text, 1, QFlags.Zero);

        QAbstractButton? toggle = null;
        if (plugin.IsBuiltIn)
        {
            using var badge = new QLabel(Resource.BuiltInBadge, rowWidget, QFlags.Zero, ownsHandle: false);
            using var badgeWidget = badge.As<QWidget>();
            rowBox.AddWidget(badgeWidget, 0, QFlags.Zero);
        }
        else
        {
            using var switchButton = new QPushButton(string.Empty, rowWidget, ownsHandle: false);
            toggle = Track(switchButton.As<QAbstractButton>());
            toggle.SetCheckable(true);

            bool isChecked = _register.IsEnabled(plugin.Name);
            toggle.SetChecked(isChecked);

            using var switchWidget = switchButton.As<QWidget>();
            switchWidget.SetStyleSheet(SwitchStyleSheet);

            int currentLeft = isChecked ? 19 : 3;
            int targetLeft = currentLeft;

            var switchLayout = Track(new QHBoxLayout(switchWidget, ownsHandle: false));
            var switchQLayout = Track(switchLayout.As<QLayout>());
            switchQLayout.SetContentsMargins(currentLeft, 3, 3, 3);

            using var knob = new QFrame(switchWidget, QFlags.Zero, ownsHandle: false);
            using var knobWidget = knob.As<QWidget>();
            knobWidget.SetFixedSize(14, 14);
            knobWidget.SetStyleSheet(SwitchKnobStyleSheet);

            using var switchBox = switchLayout.As<QBoxLayout>();
            switchBox.AddWidget(knobWidget, 0, QFlags.Zero);
            switchBox.AddStretch(1);

            var timer = Track(new QTimer(switchWidget.As<QObject>(), ownsHandle: false));
            timer.Interval = 16;
            timer.Timeout += (_, _) =>
            {
                if (currentLeft < targetLeft)
                    currentLeft = Math.Min(currentLeft + 2, targetLeft);
                else if (currentLeft > targetLeft)
                    currentLeft = Math.Max(currentLeft - 2, targetLeft);

                switchQLayout.SetContentsMargins(currentLeft, 3, 3, 3);

                if (currentLeft == targetLeft)
                    timer.Stop();
            };

            toggle.Toggled += (_, _) =>
            {
                targetLeft = toggle.IsChecked ? 19 : 3;
                timer.Start();
            };

            rowBox.AddWidget(switchWidget, 0, QFlags.Zero);
        }

        return new(plugin, row, toggle);
    }

    private QWidget CreateSpacer(QWidget parent, int width, int height)
    {
        var spacer = Track(new QWidget(parent, QFlags.Zero, ownsHandle: false));
        spacer.SetFixedSize(width, height);
        return spacer;
    }

    private void ShowError(string message)
    {
        _error.SetText(message);
        _errorWidget.Show();
    }

    [LoggerMessage(LogLevel.Error, "Failed to save plugin state for {PluginName}")]
    private partial void LogSaveFailed(Exception exception, string pluginName);

    [LoggerMessage(LogLevel.Error, "Failed to refresh the plugin manager panel")]
    private partial void LogRefreshFailed(Exception exception);

    private sealed record class PluginCard(OBSharpPluginInfo Plugin, QFrame Row, QAbstractButton? Toggle);
}
