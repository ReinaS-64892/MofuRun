// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MofuRun;

// Temporary render targets used by MA can be released before the icon is
// consumed. Keep the work alive and observe failures even for unused icons.
internal sealed class TextureWork : IDisposable
{
    [ThreadStatic] internal static TextureWork Current;
    readonly TextureWork previous=Current;
    readonly ConcurrentExclusiveSchedulerPair workers=new(TaskScheduler.Default,ImportWorkers.Count);
    readonly List<Task> tasks=new();

    internal TextureWork()=>Current=workers.ConcurrentScheduler.MaximumConcurrencyLevel>1 ? this : null;

    internal Task Submit(Action action,Task dependency=null)
    {
        var scheduler=workers.ConcurrentScheduler;
        var task=dependency==null
            ? Task.Factory.StartNew(action,CancellationToken.None,TaskCreationOptions.DenyChildAttach,scheduler)
            : dependency.ContinueWith(t=>{ t.GetAwaiter().GetResult(); action(); },scheduler);
        tasks.Add(task);
        return task;
    }

    public void Dispose()
    {
        Current=previous;
        try { Task.WhenAll(tasks).GetAwaiter().GetResult(); }
        finally { workers.Complete(); }
    }
}
