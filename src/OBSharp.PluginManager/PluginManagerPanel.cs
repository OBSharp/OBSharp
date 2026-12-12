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
/// 由依赖注入容器为每个窗口单独创建，随窗口一起销毁；界面全部使用 Qt / OBS 主题的默认样式，不在这里写任何自定义 QSS。
/// </remarks>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "Qt 控件归面板根控件所有，根控件由窗口在关闭时析构。")]
internal sealed partial class PluginManagerPanel
{
    private static readonly CompositeFormat SaveFailedFormat = CompositeFormat.Parse(Resource.SaveFailedFormat);

    private const int CardGap = 4;

    private readonly OBSharpPluginManager _manager;
    private readonly OBSharpPluginRegister _register;
    private readonly ILogger<PluginManagerPanel> _logger;
    private readonly QBoxLayout _root;
    private readonly QScrollArea _scroll;
    private readonly UiButton _saveButton;
    private readonly UiButton _dontSaveButton;
    private readonly UiLabel _error;
    private readonly List<PluginCard> _cards = [];

    public PluginManagerPanel(OBSharpPluginManager manager, OBSharpPluginRegister register, ILogger<PluginManagerPanel> logger)
    {
        _manager = manager;
        _register = register;
        _logger = logger;

        Widget = new(QWidget.Null, QFlags.Zero, ownsHandle: false);
        Widget.SetMinimumSize(520, 380);

        QVBoxLayout vertical = new(Widget, ownsHandle: false);
        _root = vertical.As<QBoxLayout>();
        vertical.As<QLayout>().SetContentsMargins(12, 12, 12, 12);

        _scroll = new(Widget, ownsHandle: false)
        {
            WidgetResizable = true
        };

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
    /// <remarks>
    /// 面板创建时没有父控件，必须被窗口接纳才能随窗口一起释放。
    /// </remarks>
    /// <param name="parent">容纳面板的父控件。</param>
    public void SetParent(QWidget parent) => Widget.SetParent(parent);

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

    private void OnDontSaveClicked(object? sender, QAbstractButtonClickedEventArgs e) => CloseRequested?.Invoke(this, EventArgs.Empty);

    private void Refresh()
    {
        try
        {
            _cards.Clear();
            _error.SetText(string.Empty);
            _error.Widget.Hide();

            var plugins = _manager.Plugins;
            QWidget content = new(QWidget.Null, QFlags.Zero, ownsHandle: false);
            QVBoxLayout contentLayout = new(content, ownsHandle: false);
            var contentBox = contentLayout.As<QBoxLayout>();
            contentLayout.As<QLayout>().SetContentsMargins(0, 0, 0, 0);

            if (plugins.Count is 0)
            {
                UiLabel empty = new(Resource.EmptyList, content);
                empty.SetWordWrap(true);
                contentBox.AddWidget(empty.Widget, 0, QFlags.Zero);
            }
            else
            {
                for (int i = 0; i < plugins.Count; i++)
                {
                    if (i > 0)
                        contentBox.AddWidget(CreateSpacer(content, 0, CardGap), 0, QFlags.Zero);

                    var card = BuildCard(content, plugins[i]);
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

    private PluginCard BuildCard(QWidget parent, OBSharpPluginInfo plugin)
    {
        QFrame row = new(parent, QFlags.Zero, ownsHandle: false)
        {
            FrameShape = 6
        };

        QHBoxLayout layout = new(row.As<QWidget>(), ownsHandle: false);
        var rowBox = layout.As<QBoxLayout>();
        layout.As<QLayout>().SetContentsMargins(8, 4, 8, 4);

        QWidget text = new(row.As<QWidget>(), QFlags.Zero, ownsHandle: false);
        QVBoxLayout textColumn = new(text, ownsHandle: false);
        var textBox = textColumn.As<QBoxLayout>();
        textColumn.As<QLayout>().SetContentsMargins(0, 0, 0, 0);

        UiLabel title = new(plugin.Title, text);
        title.SetWordWrap(false);
        textBox.AddWidget(title.Widget, 0, QFlags.Zero);

        string? detail = plugin.Description;
        if (!string.IsNullOrEmpty(detail))
        {
            UiLabel subtitle = new(detail, text);
            subtitle.SetWordWrap(false);
            textBox.AddWidget(subtitle.Widget, 0, QFlags.Zero);
        }

        rowBox.AddWidget(text, 1, QFlags.Zero);

        QAbstractButton? toggle = null;
        if (plugin.IsBuiltIn)
        {
            UiLabel badge = new(Resource.BuiltInBadge, row.As<QWidget>());
            rowBox.AddWidget(badge.Widget, 0, QFlags.Zero);
        }
        else
        {
            QCheckBox checkBox = new(row.As<QWidget>(), ownsHandle: false);
            checkBox.As<QAbstractButton>().SetChecked(_register.IsEnabled(plugin.Name));
            rowBox.AddWidget(checkBox.As<QWidget>(), 0, QFlags.Zero);
            toggle = checkBox.As<QAbstractButton>();
        }

        return new(plugin, row, toggle);
    }

    private static QWidget CreateSpacer(QWidget parent, int width, int height)
    {
        QWidget spacer = new(parent, QFlags.Zero, ownsHandle: false);
        spacer.SetFixedSize(width, height);
        return spacer;
    }

    private void ShowError(string message)
    {
        _error.SetText(message);
        _error.Widget.Show();
    }

    [LoggerMessage(LogLevel.Error, "Failed to save plugin state for {PluginName}")]
    private partial void LogSaveFailed(Exception exception, string pluginName);

    [LoggerMessage(LogLevel.Error, "Failed to refresh the plugin manager panel")]
    private partial void LogRefreshFailed(Exception exception);

    private sealed record class PluginCard(OBSharpPluginInfo Plugin, QFrame Row, QAbstractButton? Toggle);

    private sealed class UiButton
    {
        private readonly QAbstractButton _button;

        public UiButton(string text, QWidget parent, EventHandler<QAbstractButtonClickedEventArgs> handler)
        {
            QPushButton button = new(text, parent, ownsHandle: false);
            Widget = button.As<QWidget>();
            _button = button.As<QAbstractButton>();
            _button.Clicked += handler;
        }

        public QWidget Widget { get; }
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

        public void SetWordWrap(bool wordWrap) => _label.WordWrap = wordWrap;
    }
}