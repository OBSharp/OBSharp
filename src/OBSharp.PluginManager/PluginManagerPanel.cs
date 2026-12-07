using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

using Microsoft.Extensions.Logging;

using OBSharp.Interop.Qt;

using OBSharp.PluginManager.Resources;
using OBSharp.Runtime;

namespace OBSharp.PluginManager;

/// <summary>
/// 插件管理器的面板内容：插件列表与保存、不保存操作。
/// </summary>
/// <remarks>
/// 界面全部使用 Qt / OBS 主题的默认样式，不在这里写任何自定义 QSS。
/// </remarks>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "Qt 控件由窗口释放。")]
internal sealed partial class PluginManagerPanel
{
    private static readonly CompositeFormat SaveFailedFormat = CompositeFormat.Parse(Resource.SaveFailedFormat);

    private const int CardGap = 4;

    private readonly OBSharpPluginManager _manager;
    private readonly ILogger<PluginManagerPanel> _logger;
    private readonly QBoxLayout _root;
    private readonly QScrollArea _scroll;
    private readonly UiButton _saveButton;
    private readonly UiButton _dontSaveButton;
    private readonly UiLabel _error;
    private readonly List<PluginCard> _cards = [];

    private bool _detached;

    public PluginManagerPanel(OBSharpPluginManager manager, ILogger<PluginManagerPanel> logger)
    {
        _manager = manager;
        _logger = logger;

        Widget = new(QWidget.Null, QFlags.Zero, ownsHandle: false);
        Widget.SetMinimumSize(520, 380);

        QVBoxLayout vertical = new(Widget, ownsHandle: false);
        _root = vertical.As<QBoxLayout>();
        vertical.As<QLayout>().SetContentsMargins(12, 12, 12, 12);

        _scroll = new(Widget, ownsHandle: false);
        _scroll.SetWidgetResizable(true);

        _error = new(string.Empty, Widget);
        _error.SetWordWrap(true);
        _error.Widget.Hide();

        QWidget footer = new(Widget, QFlags.Zero, ownsHandle: false);
        QHBoxLayout footerRow = new(footer, ownsHandle: false);
        var footerBox = footerRow.As<QBoxLayout>();
        footerRow.As<QLayout>().SetContentsMargins(0, 10, 0, 0);

        _saveButton = new(Resource.SaveButton, footer, OnSaveClicked);
        _dontSaveButton = new(Resource.DontSaveButton, footer, OnDontSaveClicked);

        footerBox.AddStretch(1);
        footerBox.AddWidget(_saveButton.Widget, 0, QFlags.Zero);
        footerBox.AddWidget(CreateSpacer(footer, 8, 0), 0, QFlags.Zero);
        footerBox.AddWidget(_dontSaveButton.Widget, 0, QFlags.Zero);

        _root.AddWidget(_error.Widget, 0, QFlags.Zero);
        _root.AddWidget(_scroll.As<QWidget>(), 1, QFlags.Zero);
        _root.AddWidget(footer, 0, QFlags.Zero);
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
    /// 重新从宿主读取插件列表并重建界面。
    /// </summary>
    public void Refresh()
    {
        try
        {
            if (_detached)
            {
                _detached = false;
                _saveButton.Subscribe();
                _dontSaveButton.Subscribe();
            }

            _cards.Clear();
            _error.SetText(string.Empty);
            _error.Widget.Hide();

            var entries = _manager.GetPlugins();
            QWidget content = new(QWidget.Null, QFlags.Zero, ownsHandle: false);
            QVBoxLayout contentLayout = new(content, ownsHandle: false);
            var contentBox = contentLayout.As<QBoxLayout>();
            contentLayout.As<QLayout>().SetContentsMargins(0, 0, 0, 0);

            if (entries.Count is 0)
            {
                UiLabel empty = new(Resource.EmptyList, content);
                empty.SetWordWrap(true);
                contentBox.AddWidget(empty.Widget, 0, QFlags.Zero);
            }
            else
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    if (i > 0)
                        contentBox.AddWidget(CreateSpacer(content, 0, CardGap), 0, QFlags.Zero);

                    var card = BuildCard(content, entries[i]);
                    _cards.Add(card);
                    contentBox.AddWidget(card.Row.As<QWidget>(), 0, QFlags.Zero);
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

    /// <summary>
    /// 隐藏界面并断开界面上的信号连接。
    /// </summary>
    public void Detach()
    {
        if (_detached)
            return;

        _detached = true;

        try
        {
            _cards.Clear();
            _saveButton.Unsubscribe();
            _dontSaveButton.Unsubscribe();
            Widget.Hide();
        }
        catch (Exception ex)
        {
            LogDetachFailed(ex);
        }
    }

    private static PluginCard BuildCard(QWidget parent, OBSharpPluginEntry entry)
    {
        QFrame row = new(parent, QFlags.Zero, ownsHandle: false);
        row.SetFrameShape(6);

        QHBoxLayout layout = new(row.As<QWidget>(), ownsHandle: false);
        var rowBox = layout.As<QBoxLayout>();
        layout.As<QLayout>().SetContentsMargins(8, 4, 8, 4);

        QWidget text = new(row.As<QWidget>(), QFlags.Zero, ownsHandle: false);
        QVBoxLayout textColumn = new(text, ownsHandle: false);
        var textBox = textColumn.As<QBoxLayout>();
        textColumn.As<QLayout>().SetContentsMargins(0, 0, 0, 0);

        UiLabel title = new(entry.DisplayName ?? entry.Name, text);
        title.SetWordWrap(false);
        textBox.AddWidget(title.Widget, 0, QFlags.Zero);

        string? detail = DetailText(entry);
        if (!string.IsNullOrEmpty(detail))
        {
            UiLabel subtitle = new(detail, text);
            subtitle.SetWordWrap(false);
            textBox.AddWidget(subtitle.Widget, 0, QFlags.Zero);
        }

        rowBox.AddWidget(text, 1, QFlags.Zero);

        QAbstractButton? toggle = null;
        if (entry.IsBuiltIn)
        {
            UiLabel badge = new(Resource.BuiltInBadge, row.As<QWidget>());
            rowBox.AddWidget(badge.Widget, 0, QFlags.Zero);
        }
        else
        {
            QCheckBox checkBox = new(row.As<QWidget>(), ownsHandle: false);
            checkBox.As<QAbstractButton>().SetChecked(entry.Enabled);
            rowBox.AddWidget(checkBox.As<QWidget>(), 0, QFlags.Zero);
            toggle = checkBox.As<QAbstractButton>();
        }

        return new(entry, row, toggle);
    }

    private static string? DetailText(OBSharpPluginEntry entry)
    {
        if (entry.DisplayName is null)
            return null;

        if (!string.IsNullOrWhiteSpace(entry.Description))
            return entry.Description;

        return string.Equals(entry.Name, entry.DisplayName, StringComparison.Ordinal) ? null : entry.Name;
    }

    private static QWidget CreateSpacer(QWidget parent, int width, int height)
    {
        QWidget spacer = new(parent, QFlags.Zero, ownsHandle: false);
        spacer.SetFixedSize(width, height);
        return spacer;
    }

    private void OnSaveClicked(object? sender, QAbstractButtonClickedEventArgs e)
    {
        if (_detached)
            return;

        List<string> failures = [];

        foreach (var card in _cards)
        {
            if (card.Toggle is not { } toggle)
                continue;

            bool desired = toggle.IsChecked;
            if (desired == card.Entry.Enabled)
                continue;

            try
            {
                if (!_manager.SetEnabled(card.Entry.Name, desired))
                    failures.Add(card.Entry.Name);
            }
            catch (Exception ex)
            {
                LogSaveFailed(ex, card.Entry.Name);
                failures.Add(card.Entry.Name);
            }

            // 保存过程中如果本插件被卸载，窗口已经 Detach，不能再访问界面。
            if (_detached)
                return;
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
    {
        if (_detached)
            return;

        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private void ShowError(string message)
    {
        _error.SetText(message);
        _error.Widget.Show();
    }

    [LoggerMessage(LogLevel.Warning, "Failed to detach the plugin manager panel")]
    private partial void LogDetachFailed(Exception exception);

    [LoggerMessage(LogLevel.Error, "Failed to save plugin state for {PluginName}")]
    private partial void LogSaveFailed(Exception exception, string pluginName);

    [LoggerMessage(LogLevel.Error, "Failed to refresh the plugin manager panel")]
    private partial void LogRefreshFailed(Exception exception);

    private sealed record class PluginCard(OBSharpPluginEntry Entry, QFrame Row, QAbstractButton? Toggle);

    private sealed class UiButton
    {
        private readonly QAbstractButton _button;
        private readonly EventHandler<QAbstractButtonClickedEventArgs> _handler;
        private bool _subscribed;

        public UiButton(string text, QWidget parent, EventHandler<QAbstractButtonClickedEventArgs> handler)
        {
            _handler = handler;

            QPushButton button = new(text, parent, ownsHandle: false);
            Widget = button.As<QWidget>();
            _button = button.As<QAbstractButton>();
            Subscribe();
        }

        public QWidget Widget { get; }

        public void Subscribe()
        {
            if (_subscribed)
                return;

            _button.Clicked += _handler;
            _subscribed = true;
        }

        public void Unsubscribe()
        {
            if (!_subscribed)
                return;

            _button.Clicked -= _handler;
            _subscribed = false;
        }
    }

    [SuppressMessage(
        "Design",
        "CA1001:Types that own disposable fields should be disposable",
        Justification = "QLabel 的原生对象归父控件释放。")]
    private sealed class UiLabel
    {
        private readonly QLabel _label;

        public UiLabel(string text, QWidget parent)
        {
            _label = new(text, parent, QFlags.Zero, ownsHandle: false);
            Widget = _label.As<QWidget>();
        }

        public QWidget Widget { get; }

        public void SetText(string text) => _label.SetText(text);

        public void SetWordWrap(bool wordWrap) => _label.SetWordWrap(wordWrap);
    }
}