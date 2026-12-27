// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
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
