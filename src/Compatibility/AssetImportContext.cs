// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Object=UnityEngine.Object;

namespace UnityEditor.AssetImporters;

[AttributeUsage(AttributeTargets.Class)]
public sealed class ScriptedImporterAttribute : Attribute
{
    public bool AllowCaching { get; set; }
    public ScriptedImporterAttribute(int version,string[] extensions,string[] overrideExtensions) { }
}

public abstract class ScriptedImporter : UnityEngine.ScriptableObject
{
    public abstract void OnImportAsset(AssetImportContext context);

    // The .NET default listener terminates the process on Debug.Assert.
    // Preserve other listeners and the normal failure policy outside imports.
    sealed class ImportListener(DefaultTraceListener original) : DefaultTraceListener
    {
        internal static readonly AsyncLocal<bool> Active=new();
        public override void Fail(string message,string detailMessage)
        {
            if(!Active.Value) { original?.Fail(message,detailMessage); return; }
            Console.Error.WriteLine($"[Assertion] {message} {detailMessage}\n{new StackTrace(1,true)}");
        }
    }

    static readonly object importLock=new();
    internal void Import(AssetImportContext context)
    {
        if(ImportListener.Active.Value) { OnImportAsset(context); return; }
        lock(importLock)
        {
            var listeners=Trace.Listeners;
            var original=listeners["Default"] as DefaultTraceListener;
            var replacement=new ImportListener(original);
            int index=original==null ? -1 : listeners.IndexOf(original);
            if(index>=0)listeners[index]=replacement;
            else listeners.Add(replacement);
            ImportListener.Active.Value=true;
            try { OnImportAsset(context); }
            finally
            {
                ImportListener.Active.Value=false;
                if(index>=0)listeners[index]=original;
                else listeners.Remove(replacement);
                replacement.Dispose();
            }
        }
    }
}

public sealed class AssetImportContext
{
    public string assetPath { get; }
    internal readonly List<(string Key,Object Asset)> Assets=new();
    internal Object Main { get; private set; }
    internal AssetImportContext(string path)=>assetPath=path;
    public void AddObjectToAsset(string identifier,Object asset)
    {
        ArgumentNullException.ThrowIfNull(identifier);
        ArgumentNullException.ThrowIfNull(asset);
        Assets.Add((identifier,asset));
    }
    public void SetMainObject(Object asset)
    {
        if(!asset || !Assets.Exists(entry=>entry.Asset==asset))
            throw new ArgumentException("The main object must belong to this import.",nameof(asset));
        Main=asset;
    }
}
