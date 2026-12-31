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
            BuildProgress.Begin("Progress test");
            int id = BuildProgress.UnityId;
            if (!Progress.Exists(id)) throw new Exception("Missing Unity progress item");
            BuildProgress.Report("NDMF", .5f);
            BuildProgress.Finish("Done", result);
            // Finish is deferred. A successful item can disappear on the next update.
            for (int i = 0; i < 100 && Progress.Exists(id) && Progress.GetStatus(id) == Progress.Status.Running; i++)
                await Task.Delay(20);
            if (BuildProgress.UnityId != -1 || (Progress.Exists(id) && Progress.GetStatus(id) != result))
                throw new Exception("Unexpected Unity progress result");
        }

        BuildProgress.Begin("Removed during build");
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
        UnityEngine.Debug.Log("MFR_PROGRESS_OK");
    }
}
