// SPDX-License-Identifier: MPL-2.0
using System;
using System.Threading.Tasks;
using MofuRun.Unity.Editor;
using UnityEditor;

internal static class ProgressSmoke
{
    internal static async Task Verify()
    {
        foreach (var result in new[] { Progress.Status.Succeeded, Progress.Status.Failed, Progress.Status.Canceled })
        {
            BuildProgress.Begin("Local Test", "Progress test");
            int id = BuildProgress.UnityId;
            if (!Progress.Exists(id)) throw new Exception("Missing Unity progress item");
            BuildProgress.Report("NDMF", .5f);
            BuildProgress.Finish("Done", result);
            var outcome = result == Progress.Status.Succeeded ? "Success" :
                result == Progress.Status.Canceled ? "Canceled" : "Error";
            var report = BuildProgress.LastResult;
            if (report.Avatar != "Progress test" || report.Outcome != outcome || !report.Log.Contains("NDMF"))
                throw new Exception("Missing build result");
            // Finish is deferred. A successful item can disappear on the next update.
            for (int i = 0; i < 100 && Progress.Exists(id) && Progress.GetStatus(id) == Progress.Status.Running; i++)
                await Task.Delay(20);
            if (BuildProgress.UnityId != -1 || (Progress.Exists(id) && Progress.GetStatus(id) != result))
                throw new Exception("Unexpected Unity progress result");
        }

        var previous = BuildProgress.LastResult;
        BuildProgress.Begin("Local Test", "Removed during build");
        if (BuildProgress.LastResult != previous) throw new Exception("Previous result cleared on start");
        BuildProgress.ClearResult();
        if (BuildProgress.LastResult != null) throw new Exception("Clear did not hide result");
        int removed = BuildProgress.UnityId;
        Progress.Remove(removed);
        // Removal can be deferred until a subsequent editor update.
        for (int i = 0; i < 100 && Progress.Exists(removed); i++) await Task.Delay(20);
        if (Progress.Exists(removed)) throw new Exception("Unity did not remove progress");
        BuildProgress.Report("Write", .94f);
        if (BuildProgress.UnityId != -1 || BuildProgress.Status != "Write")
            throw new Exception("Stale Unity progress ID or lost Status update");
        BuildProgress.Finish("Done", Progress.Status.Succeeded);
        if (BuildProgress.Fraction != 1) throw new Exception("Lost completion after removal");
        if (BuildProgress.LastResult.Avatar != "Removed during build") throw new Exception("Missing new result");
        BuildProgress.ClearResult();
        UnityEngine.Debug.Log("MFR_PROGRESS_OK");
    }
}
