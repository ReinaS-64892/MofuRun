// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Unilacrum.Importers;

namespace MofuRun;

// A fatal assertion or native crash cannot be caught by Inspect. Keep the
// inventory writer and its other pending files outside the importer process.
internal sealed class InventoryImporter : IPrefabImporter
{
    static readonly IPrefabImporter importer=new TexTransToolPsdImporter();
    public IReadOnlyCollection<string> Extensions=>importer.Extensions;

    internal static int Write(string path,string guid)
    {
        Console.SetOut(Console.Error);
        try
        {
            using var output=Console.OpenStandardOutput();
            importer.Import(new PrefabImportContext(path,guid),output);
            return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    public void Import(PrefabImportContext context,Stream destination)
    {
        var assembly=typeof(CommandLine).Assembly;
        bool app=System.Reflection.Assembly.GetEntryAssembly()==assembly &&
            Path.GetFileNameWithoutExtension(Environment.ProcessPath)!="dotnet";
        var info=new ProcessStartInfo(app?Environment.ProcessPath:"dotnet");
        if(!app)info.ArgumentList.Add(assembly.Location);
        info.ArgumentList.Add("--inventory-import");
        info.ArgumentList.Add(context.SourcePath);
        info.ArgumentList.Add(context.AssetGuid);
        Run(info,destination);
    }

    internal static void Run(ProcessStartInfo info,Stream destination)
    {
        info.UseShellExecute=false;
        info.RedirectStandardOutput=true;
        info.RedirectStandardError=true;
        using var child=Process.Start(info);
        try
        {
            var diagnostics=child.StandardError.ReadToEndAsync();
            child.StandardOutput.BaseStream.CopyTo(destination);
            child.WaitForExit();
            string message=diagnostics.GetAwaiter().GetResult();
            if(child.ExitCode!=0)
                throw new InvalidDataException($"Prefab importer exited with code {child.ExitCode}.\n{message}");
            Console.Error.Write(message);
        }
        finally { if(!child.HasExited)child.Kill(true); }
    }
}
