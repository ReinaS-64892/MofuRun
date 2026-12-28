// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Threading.Tasks;

namespace MofuRun;

internal static class ImportWorkers
{
    [ThreadStatic] static int budget;
    internal static int Count => budget!=0 ? budget :
        int.TryParse(Environment.GetEnvironmentVariable("MFR_IMPORT_WORKERS"),out int n)
        ? Math.Clamp(n,1,64) : Math.Min(Environment.ProcessorCount,8);

    // Divide the available row workers between the images in this batch.
    internal static void Run(int images,Action<int> fill)
    {
        int workers=Count;
        try
        {
            Parallel.For(0,images,i=>
            {
                int previous=budget;
                budget=Math.Max(1,workers/images);
                try { fill(i); }
                finally { budget=previous; }
            });
        }
        catch(AggregateException e) when(e.InnerExceptions.Count==1)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
        }
    }
}
