using OBSharp.Interop.Qt;

namespace OBSharp.PluginManager;

/// <summary>
/// <see cref="QFlags"/> 的扩展成员。
/// </summary>
internal static class QFlagsExtensions
{
    private static QFlags? s_zero;

    extension(QFlags)
    {
        /// <summary>
        /// Qt 的零值 QFlags。
        /// </summary>
        /// <remarks>
        /// <see cref="QFlags.Null"/> 的句柄是 0，作为参数传给原生侧会被解引用成空指针；
        /// 这里持有一个真实分配、内容为 0 的实例，供所有「不需要 flags」的调用共享。
        /// </remarks>
        public static QFlags Zero => s_zero ??= QFlags.Create();
    }

    /// <summary>
    /// 释放共享的零值 QFlags。
    /// </summary>
    public static void Release()
    {
        s_zero?.Dispose();
        s_zero = null;
    }
}
