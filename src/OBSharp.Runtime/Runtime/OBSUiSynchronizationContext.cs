using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using OBSharp.Interop.OBS;

namespace OBSharp.Runtime;

internal sealed unsafe partial class ObsUISynchronizationContext(int uiThreadId) : SynchronizationContext
{
    public override void Send(SendOrPostCallback d, object? state)
    {
        ArgumentNullException.ThrowIfNull(d);

        if (Environment.CurrentManagedThreadId == uiThreadId)
        {
            d(state);
            return;
        }

        var handle = GCHandle.Alloc(new WorkItem(d, state));
        Obs.QueueTask(TaskType.TASK_UI, &OnUiTask, GCHandle.ToIntPtr(handle), true);
    }

    public override void Post(SendOrPostCallback d, object? state)
    {
        ArgumentNullException.ThrowIfNull(d);

        var handle = GCHandle.Alloc(new WorkItem(d, state));
        Obs.QueueTask(TaskType.TASK_UI, &OnUiTask, GCHandle.ToIntPtr(handle), false);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnUiTask(nint param)
    {
        var handle = GCHandle.FromIntPtr(param);
        var item = (WorkItem)handle.Target!;
        handle.Free();
        item.Invoke();
    }

    private sealed class WorkItem(SendOrPostCallback callback, object? state)
    {
        public SendOrPostCallback Callback { get; } = callback;
        public object? State { get; } = state;

        public void Invoke() => Callback(State);
    }
}
