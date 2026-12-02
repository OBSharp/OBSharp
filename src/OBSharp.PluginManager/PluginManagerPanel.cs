using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

using Microsoft.Extensions.Logging;

using OBSharp.Interop.Qt;

using OBSharp.PluginManager.Resources;
using OBSharp.Runtime;

namespace OBSharp.PluginManager;

/// <summary>
/// 插件管理器的面板内容：插件列表、操作按钮与状态文字。
/// </summary>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "Qt 控件由窗口释放。")]
internal sealed partial class PluginManagerPanel
{
    private const int SelectRows = 1;
    private const int SingleSelection = 1;

    private readonly OBSharpPluginManager _manager;
    private readonly ILogger<PluginManagerPanel> _logger;
    private readonly string _selfPath;
    private readonly QBoxLayout _box;
    private readonly QTableWidget _table;
    private readonly QWidget _tableView;
    private readonly UiButton _toggleButton;
    private readonly UiButton _reloadButton;
    private readonly UiButton _refreshButton;
    private readonly UiLabel _summary;
    private readonly UiLabel _detail;

    private IReadOnlyList<OBSharpPluginEntry> _entries = [];
    private bool _rebuilding;

    public PluginManagerPanel(OBSharpPluginManager manager, ILogger<PluginManagerPanel> logger, string selfPath)
    {
        _manager = manager;
        _logger = logger;
        _selfPath = selfPath;

        Widget = new QWidget(QWidget.Null, QtCompat.NoFlags, ownsHandle: false);
        Widget.SetMinimumSize(480, 220);

        var vertical = new QVBoxLayout(Widget, ownsHandle: false);
        _box = QtCompat.BoxView(vertical.DangerousGetHandle());

        _table = new QTableWidget(Widget, ownsHandle: false);
        _table.SetColumnCount(3);
        _table.SetHorizontalHeaderItem(0, NewItem(Resource.ColumnName, null));
        _table.SetHorizontalHeaderItem(1, NewItem(Resource.ColumnState, null));
        _table.SetHorizontalHeaderItem(2, NewItem(Resource.ColumnPath, null));

        _tableView = QtCompat.WidgetView(_table.DangerousGetHandle());

        var tableApi = QtCompat.TableViewOf(_table.DangerousGetHandle());
        tableApi.SetColumnWidth(0, 200);
        tableApi.SetColumnWidth(1, 90);
        tableApi.SetColumnWidth(2, 360);

        var itemView = QtCompat.ItemView(_table.DangerousGetHandle());
        itemView.SetSelectionBehavior(SelectRows);
        itemView.SetSelectionMode(SingleSelection);
        itemView.SetAlternatingRowColors(true);
        itemView.SetEditTriggers(QtCompat.NoFlags);

        _table.ItemSelectionChanged += OnSelectionChanged;

        var buttonBar = new QWidget(Widget, QtCompat.NoFlags, ownsHandle: false);
        var buttonRow = new QHBoxLayout(buttonBar, ownsHandle: false);
        var buttonBox = QtCompat.BoxView(buttonRow.DangerousGetHandle());

        _toggleButton = new UiButton(Resource.EnableButton, buttonBar, OnToggleClicked);
        _reloadButton = new UiButton(Resource.ReloadButton, buttonBar, OnReloadClicked);
        _refreshButton = new UiButton(Resource.RefreshButton, buttonBar, OnRefreshClicked);

        buttonBox.AddWidget(_toggleButton.Widget, 0, QtCompat.NoFlags);
        buttonBox.AddWidget(_reloadButton.Widget, 0, QtCompat.NoFlags);
        buttonBox.AddWidget(_refreshButton.Widget, 0, QtCompat.NoFlags);
        buttonBox.AddStretch(1);

        _summary = new UiLabel(Resource.EmptyList, Widget);
        _detail = new UiLabel(Resource.NoSelection, Widget);
        _detail.SetWordWrap(true);

        _box.AddWidget(_tableView, 1, QtCompat.NoFlags);
        _box.AddWidget(buttonBar, 0, QtCompat.NoFlags);
        _box.AddWidget(_summary.Widget, 0, QtCompat.NoFlags);
        _box.AddWidget(_detail.Widget, 0, QtCompat.NoFlags);

        Refresh();
    }

    /// <summary>
    /// 面板的原生 QWidget。
    /// </summary>
    public QWidget Widget { get; }

    /// <summary>
    /// 重新扫描插件并刷新界面。
    /// </summary>
    public void Refresh()
    {
        try
        {
            _rebuilding = true;

            var selected = SelectedEntry()?.Name;
            var entries = _manager.GetPlugins();
            _entries = entries;

            _table.SetRowCount(0);
            _table.SetRowCount(entries.Count);

            for (var row = 0; row < entries.Count; row++)
                PopulateRow(row, entries[row]);

            if (entries.Count > 0)
            {
                var row = selected is null ? 0 : IndexOfName(entries, selected);
                _table.SetCurrentCell(row < 0 ? 0 : row, 0);
            }

            var loaded = 0;
            var failed = 0;
            var disabled = 0;
            var missing = 0;
            foreach (var entry in entries)
            {
                switch (entry.State)
                {
                    case OBSharpPluginStatus.Loaded:
                        loaded++;
                        break;

                    case OBSharpPluginStatus.Failed:
                        failed++;
                        break;

                    case OBSharpPluginStatus.Missing:
                        missing++;
                        break;

                    case OBSharpPluginStatus.Disabled:
                        disabled++;
                        break;
                }
            }

            _summary.SetText(entries.Count is 0
                ? Resource.EmptyList
                : PluginManagerStrings.Summary(entries.Count, loaded, failed, disabled, missing));
        }
        catch (Exception ex)
        {
            LogRefreshFailed(ex);
        }
        finally
        {
            _rebuilding = false;
        }

        UpdateSelection();
    }

    /// <summary>
    /// 隐藏界面并断开信号连接。
    /// </summary>
    public void Detach()
    {
        try
        {
            Widget.Hide();

            _table.ItemSelectionChanged -= OnSelectionChanged;
            _toggleButton.Unsubscribe();
            _reloadButton.Unsubscribe();
            _refreshButton.Unsubscribe();
        }
        catch (Exception ex)
        {
            LogDetachFailed(ex);
        }
    }

    private void PopulateRow(int row, OBSharpPluginEntry entry)
    {
        _table.SetItem(row, 0, NewItem(entry.DisplayName ?? entry.Name, entry.Name));
        _table.SetItem(row, 1, NewItem(PluginManagerStrings.StateText(entry.State), entry.Error));
        _table.SetItem(row, 2, NewItem(entry.Path ?? Resource.PathMissing, entry.Description));
    }

    private static QTableWidgetItem NewItem(string? text, string? tooltip)
    {
        var item = new QTableWidgetItem(text ?? string.Empty, 0, ownsHandle: false);
        if (!string.IsNullOrEmpty(tooltip))
            item.SetToolTip(tooltip);

        return item;
    }

    private static int IndexOfName(IReadOnlyList<OBSharpPluginEntry> entries, string name)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            if (string.Equals(entries[i].Name, name, NameComparison))
                return i;
        }

        return -1;
    }

    private bool IsSelf(string? path) => path is not null && string.Equals(path, _selfPath, PathComparison);

    private OBSharpPluginEntry? SelectedEntry()
    {
        var row = _table.CurrentRow;
        return row >= 0 && row < _entries.Count ? _entries[row] : null;
    }

    private void OnSelectionChanged(object? sender, EventArgs e) => UpdateSelection();

    private void UpdateSelection()
    {
        if (_rebuilding)
            return;

        var entry = SelectedEntry();
        var hasSelection = entry is not null;

        _toggleButton.SetEnabled(hasSelection);
        _reloadButton.SetEnabled(entry is { Enabled: true, Path: not null });
        _toggleButton.SetText(entry is { Enabled: true }
            ? Resource.DisableButton
            : Resource.EnableButton);

        _detail.SetText(BuildDetails(entry));
    }

    private static string BuildDetails(OBSharpPluginEntry? entry)
    {
        if (entry is null)
            return Resource.NoSelection;

        var text = new StringBuilder();
        text.Append(entry.DisplayName ?? entry.Name);

        if (!string.IsNullOrEmpty(entry.DisplayName))
        {
            text.Append(" (");
            text.Append(entry.Name);
            text.Append(')');
        }

        text.Append(" — ");
        text.Append(PluginManagerStrings.StateText(entry.State));
        text.AppendLine();
        text.Append(entry.Path ?? Resource.PathMissing);

        if (!string.IsNullOrWhiteSpace(entry.Description))
        {
            text.AppendLine();
            text.Append(entry.Description);
        }

        if (!string.IsNullOrWhiteSpace(entry.Error))
        {
            text.AppendLine();
            text.Append(Resource.ErrorPrefix);
            text.Append(entry.Error);
        }
        else if (entry.State is OBSharpPluginStatus.Failed)
        {
            text.AppendLine();
            text.Append(Resource.ErrorPrefix);
            text.Append(Resource.FailedWithoutMessage);
        }

        return text.ToString();
    }

    private void OnToggleClicked(object? sender, QAbstractButtonClickedEventArgs e)
    {
        var entry = SelectedEntry();
        if (entry is null)
            return;

        var enabled = !entry.Enabled;
        var operation = enabled ? Resource.EnableButton : Resource.DisableButton;

        try
        {
            LogOperation(operation, entry.Name);
            _manager.SetEnabled(entry.Name, enabled);
        }
        catch (Exception ex)
        {
            ReportError(operation, ex);
        }

        if (!enabled && IsSelf(entry.Path))
            return;

        Refresh();
    }

    private void OnReloadClicked(object? sender, QAbstractButtonClickedEventArgs e)
    {
        var entry = SelectedEntry();
        if (entry is null || !entry.Enabled)
            return;

        try
        {
            LogOperation(Resource.ReloadButton, entry.Name);
            _manager.Reload(entry.Name);
        }
        catch (Exception ex)
        {
            ReportError(Resource.ReloadButton, ex);
        }

        if (IsSelf(entry.Path))
            return;

        Refresh();
    }

    private void OnRefreshClicked(object? sender, QAbstractButtonClickedEventArgs e) => Refresh();

    private void ReportError(string operation, Exception exception)
    {
        LogOperationFailed(exception, operation);
        _detail.SetText(
            string.Format(CultureInfo.CurrentCulture, "{0}{1}", Resource.ErrorPrefix, exception.Message));
    }

    private static StringComparison NameComparison => OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    private static StringComparison PathComparison => NameComparison;

    [LoggerMessage(LogLevel.Warning, "Failed to detach the plugin manager panel")]
    private partial void LogDetachFailed(Exception exception);

    [LoggerMessage(LogLevel.Information, "Plugin manager: {Operation} {PluginName}")]
    private partial void LogOperation(string operation, string pluginName);

    [LoggerMessage(LogLevel.Error, "Plugin manager operation \"{Operation}\" failed")]
    private partial void LogOperationFailed(Exception exception, string operation);

    [LoggerMessage(LogLevel.Error, "Failed to refresh the plugin manager panel")]
    private partial void LogRefreshFailed(Exception exception);

    private sealed class UiButton
    {
        private readonly QAbstractButton _button;
        private readonly EventHandler<QAbstractButtonClickedEventArgs> _handler;

        public UiButton(string text, QWidget parent, EventHandler<QAbstractButtonClickedEventArgs> handler)
        {
            _handler = handler;

            var button = new QPushButton(text, parent, ownsHandle: false);
            Widget = QtCompat.WidgetView(button.DangerousGetHandle());
            _button = QtCompat.ButtonView(button.DangerousGetHandle());
            _button.Clicked += handler;
        }

        public QWidget Widget { get; }

        public void SetText(string text) => _button.SetText(text);

        public void SetEnabled(bool enabled) => Widget.SetEnabled(enabled);

        public void Unsubscribe() => _button.Clicked -= _handler;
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
            _label = new QLabel(text, parent, QtCompat.NoFlags, ownsHandle: false);
            Widget = QtCompat.WidgetView(_label.DangerousGetHandle());
        }

        public QWidget Widget { get; }

        public void SetText(string text) => _label.SetText(text);

        public void SetWordWrap(bool wordWrap) => _label.SetWordWrap(wordWrap);
    }
}
