using OBSharp.Interop.Qt;

namespace OBSharp.PluginManager;

/// <summary>
/// Qt 基类句柄视图，不接管原生对象的所有权。
/// </summary>
internal static class QtCompat
{
    private static QFlags? s_noFlags;

    /// <summary>
    /// 零值 QFlags，可作为任意枚举参数的默认值。
    /// </summary>
    public static QFlags NoFlags => s_noFlags ??= QFlags.Create();

    /// <summary>
    /// 释放 <see cref="NoFlags"/> 的原生对象。
    /// </summary>
    public static void ReleaseNoFlags()
    {
        s_noFlags?.Dispose();
        s_noFlags = null;
    }

    public static QWidget WidgetView(nint handle) => new(handle, ownsHandle: false);

    public static QBoxLayout BoxView(nint handle) => new(handle, ownsHandle: false);

    public static QAbstractButton ButtonView(nint handle) => new(handle, ownsHandle: false);

    public static QAbstractItemView ItemView(nint handle) => new(handle, ownsHandle: false);

    public static QTableView TableViewOf(nint handle) => new(handle, ownsHandle: false);

    public static QDialog DialogView(nint handle) => new(handle, ownsHandle: false);
}
