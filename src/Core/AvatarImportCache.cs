// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using Google.Protobuf;
using Scene=Unilacrum.Wire.Scene;

namespace MofuRun;

/// <summary>Reusable imports for successive builds. The budget counts pixel bytes
/// and serialized model sizes, not the managed heap overhead of parsed models.</summary>
public sealed class AvatarImportCache
{
    readonly record struct Entry(string Key,object Value,int Size);
    readonly Dictionary<string,LinkedListNode<Entry>> index=new(StringComparer.Ordinal);
    readonly LinkedList<Entry> recent=new();
    readonly long budget;
    long used;

    public AvatarImportCache(long byteBudget=512L<<20)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(byteBudget);
        budget=byteBudget;
    }

    object Find(ImportCache cache)
    {
        if(cache==null)return null;
        lock(index)
        {
            if(!index.TryGetValue(cache.Key,out var node))return null;
            recent.Remove(node);
            recent.AddFirst(node);
            return node.Value.Value;
        }
    }

    void Store(ImportCache cache,object value,int size)
    {
        if(cache==null || size<=0 || size>budget)return;
        lock(index)
        {
            if(index.ContainsKey(cache.Key))return;
            while(used+size>budget)
            {
                var last=recent.Last.Value;
                used-=last.Size;
                index.Remove(last.Key);
                recent.RemoveLast();
            }
            index.Add(cache.Key,recent.AddFirst(new Entry(cache.Key,value,size)));
            used+=size;
        }
    }

    internal ByteString Pixels(ImportCache cache)=>Find(cache) as ByteString;
    internal void Remember(ImportCache cache,ByteString pixels)=>Store(cache,pixels,pixels.Length);

    // Prefab expansion mutates the wire scene. Never publish the cached graph.
    internal Scene Model(ImportCache cache)=>(Find(cache) as Scene)?.Clone();
    internal void Remember(ImportCache cache,Scene scene,int size)
    {
        if(size>0 && size<=budget)Store(cache,scene.Clone(),size);
    }
}
