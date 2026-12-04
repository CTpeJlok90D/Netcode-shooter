using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Core.Diagnostics
{
    public static class AsyncDiagnostics
    {
        private static long _run;
        public static void BeginRun() => Interlocked.Increment(ref _run);
        // Do not make this method Conditional: the Task argument starts gameplay work.
        // Fault-only observation adds no per-frame/per-shot logging on successful tasks.
        public static void Observe(Task task, string operation)
        {
            if (task == null) throw new ArgumentNullException(nameof(task));
            long launchedRun = Volatile.Read(ref _run);
            _ = task.ContinueWith(failed =>
            {
                Debug.LogError($"[AsyncDiag] {operation}; task={failed.Id}; launchedRun={launchedRun}; currentRun={Volatile.Read(ref _run)}\n{failed.Exception.Flatten()}");
            }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted |
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        public static void Register()
        {
            TaskScheduler.UnobservedTaskException -= OnUnobserved;
            TaskScheduler.UnobservedTaskException += OnUnobserved;
        }

        public static void Unregister() => TaskScheduler.UnobservedTaskException -= OnUnobserved;

        // Backup for tasks inside SDKs or paths that do not yet use Observe. This event may
        // arrive only after GC, so it is not a replacement for immediate task observation.
        private static void OnUnobserved(object sender, UnobservedTaskExceptionEventArgs args)
        {
            Debug.LogError($"[AsyncDiag] Unobserved task; task={(sender as Task)?.Id}\n{args.Exception.Flatten()}");
            args.SetObserved();
        }
    }
}
