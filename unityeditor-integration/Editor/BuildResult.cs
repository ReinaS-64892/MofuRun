// SPDX-License-Identifier: MPL-2.0
#if UNITY_EDITOR_LINUX || UNITY_EDITOR_WIN || UNITY_EDITOR_OSX
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using UnityEditor;

namespace MofuRun.Unity.Editor
{
    internal sealed class BuildResult
    {
        [Serializable]
        internal sealed class ToolTiming
        {
            public string name = "";
            public double milliseconds = 0;
            public int passes = 0;
        }

        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly StringBuilder log = new StringBuilder();
        string section = "準備", cliStage;
        double sectionStart, cliStart;

        internal readonly string Operation, Avatar;
        internal readonly List<(string name, double ms)> Sections = new List<(string, double)>();
        internal readonly List<(string name, double ms)> Stages = new List<(string, double)>();
        internal ToolTiming[] Tools { get; private set; } = Array.Empty<ToolTiming>();
        internal double TotalMs => clock.Elapsed.TotalMilliseconds;
        internal string Outcome { get; private set; }
        internal string Message { get; private set; }
        internal string Diagnostics = "";
        internal string Log { get; private set; }

        internal BuildResult(string operation, string avatar)
        {
            Operation = operation;
            Avatar = avatar;
        }

        internal void NextSection(string next)
        {
            double now = TotalMs;
            Sections.Add((section, now - sectionStart));
            section = next;
            sectionStart = now;
        }

        internal void Record(string text) => log.AppendLine($"[{clock.Elapsed.TotalSeconds:F3}s] {text}");

        // Use the CLI's clock for stage boundaries. The editor may read several
        // events on the same frame, long after the individual passes finished.
        internal void RecordStage(string stage, double elapsedMs, ToolTiming[] tools)
        {
            if (stage != cliStage)
            {
                if (cliStage != null && elapsedMs > 0)
                    Stages.Add((cliStage, elapsedMs - cliStart));
                cliStart = elapsedMs;
                cliStage = stage;
            }
            if (tools == null) return;
            Tools = tools;
            Array.Sort(Tools, (a, b) => b.milliseconds.CompareTo(a.milliseconds));
        }

        internal void Complete(string message, Progress.Status result)
        {
            clock.Stop();
            NextSection(null);
            Message = message;
            Outcome = result == Progress.Status.Succeeded ? "Success" :
                result == Progress.Status.Canceled ? "Canceled" : "Error";
            Log = log.ToString();
            log.Clear();
        }
    }
}
#endif
