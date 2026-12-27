using System;
using System.IO;
using System.Linq;
using Anatawa12.AvatarOptimizer;
using nadena.dev.modular_avatar.core.editor.rc;
using UnityEditor;
using UnityEngine;

namespace MofuRun;

// Both packages normally keep these flags in the editor session. CLI and
// embedded invocations share a process, so scope them to a single build.
internal sealed class BuildLogging:IDisposable
{
    readonly TracingArea previousTracing=Tracing.Enabled;
    readonly bool previousDump=ReactiveDebugDump.Enabled;
    readonly BuildTarget previousTarget=EditorUserBuildSettings.activeBuildTarget;
    readonly string previousDirectory=Application.ProjectDirectory;
    readonly DirectoryInfo project;

    internal static bool Areas(string names,out TracingArea areas)
    {
        areas=TracingArea.None;
        foreach(var name in names.Split(',',StringSplitOptions.TrimEntries))
        {
            if(!Enum.GetNames<TracingArea>().Contains(name,StringComparer.OrdinalIgnoreCase))return false;
            areas|=Enum.Parse<TracingArea>(name,true);
        }
        return true;
    }

    internal BuildLogging(TracingArea areas,bool dump,BuildTarget target)
    {
        if(dump)
        {
            project=Directory.CreateTempSubdirectory("mofurun-dump-");
            Application.ProjectDirectory=project.FullName;
        }
        Tracing.Enabled=areas;
        ReactiveDebugDump.Enabled=dump;
        EditorUserBuildSettings.activeBuildTarget=target;
    }

    internal string ReadDump()
    {
        if(project==null)return null;
        string folder=Path.Combine(project.FullName,"Library","nadena.dev.modular-avatar","ReactiveComponentDumps");
        var path=Directory.Exists(folder)?Directory.EnumerateFiles(folder,"*.json").SingleOrDefault():null;
        if(path==null)throw new InvalidDataException("The MA reactive pass did not produce a diagnostic dump");
        return File.ReadAllText(path);
    }

    public void Dispose()
    {
        Tracing.Enabled=previousTracing;
        ReactiveDebugDump.Enabled=previousDump;
        EditorUserBuildSettings.activeBuildTarget=previousTarget;
        Application.ProjectDirectory=previousDirectory;
        try {project?.Delete(true);}
        catch(IOException ex){Console.Error.WriteLine("Cleaning temporary MA diagnostics: "+ex.Message);}
    }
}
