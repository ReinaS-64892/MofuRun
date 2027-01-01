// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Jobs;
using Unity.Collections;
using MofuRun;

namespace MofuRun
{
    // Meshia takes pointers to arrays and stack-allocates copies of the job
    // containers. Keep their storage alive until this synchronous pass exits,
    // including when it aborts before the scheduled cleanup jobs.
    internal sealed unsafe class MeshJobScope : IDisposable
    {
        [ThreadStatic] internal static MeshJobScope Active;
        readonly Dictionary<Array,GCHandle> pins=new(ReferenceEqualityComparer.Instance);
        readonly HashSet<nint> allocations=new();
        readonly MeshJobScope previous=Active;
        internal MeshJobScope()=>Active=this;

        internal void Pin(Array buffer)
        {
            if(!pins.ContainsKey(buffer))
                pins.Add(buffer,GCHandle.Alloc(buffer,GCHandleType.Pinned));
        }
        internal T* Allocate<T>(int count) where T:unmanaged
        {
            var ptr=NativeMemory.AllocZeroed(checked((nuint)count),(nuint)sizeof(T));
            allocations.Add((nint)ptr);
            return (T*)ptr;
        }
        internal void Free(void* ptr)
        {
            if(ptr!=null && allocations.Remove((nint)ptr))NativeMemory.Free(ptr);
        }
        internal readonly List<object> Containers=new();
        public void Dispose()
        {
            Active=previous;
            foreach(var pin in pins.Values)pin.Free();
            foreach(var ptr in allocations)NativeMemory.Free((void*)ptr);
        }
    }

    internal readonly struct Container<T> where T:class
    {
        // Slot zero is reserved for uninitialized containers. Outside a mesh
        // pass the managed tools use explicit using scopes on the same thread.
        [ThreadStatic] static Dictionary<int,T> standalone;
        [ThreadStatic] static int next;
        readonly int id;
        public Container(T value)
        {
            if(MeshJobScope.Active is {} scope)
            {
                scope.Containers.Add(value);
                id=scope.Containers.Count;
            }
            else (standalone??=new()).Add(id=--next,value);
        }
        internal T Value=>id<0 ? standalone[id] : (T)MeshJobScope.Active.Containers[id-1];
        internal void Release()
        {
            if(id<0)standalone.Remove(id);
            else if(id>0)MeshJobScope.Active.Containers[id-1]=null;
        }
    }
}

namespace Unity.Collections
{
    public interface INativeDisposable : IDisposable { JobHandle Dispose(JobHandle deps); }
    public static unsafe class AllocatorManager
    {
        public readonly record struct AllocatorHandle(Allocator Value)
        {
            public static implicit operator AllocatorHandle(Allocator value)=>new(value);
            public Allocator ToAllocator=>Value;
            public AllocatorHandle Handle=>this;
        }
        public static T* Allocate<T>(AllocatorHandle allocator) where T:unmanaged=>MeshJobScope.Active.Allocate<T>(1);
        public static void Free(AllocatorHandle allocator,void* ptr)=>MeshJobScope.Active.Free(ptr);
    }

    public struct NativeBitArray : INativeDisposable
    {
        Container<BitArray> storage;
        public NativeBitArray(int length,AllocatorManager.AllocatorHandle allocator,NativeArrayOptions options=default)=>
            storage=new(new BitArray(length));
        public readonly int Length=>storage.Value.Length;
        public readonly bool IsSet(int index)=>storage.Value[index];
        public readonly void Set(int index,bool value)=>storage.Value[index]=value;
        public readonly void SetBits(int start,bool value,int count)
        {
            var bits=storage.Value;
            for(int i=0;i<count;i++)bits[start+i]=value;
        }
        public readonly void Resize(int length,NativeArrayOptions options=default)=>storage.Value.Length=length;
        public readonly int CountBits(int start,int count)
        {
            var bits=storage.Value;
            int total=0;
            for(int i=0;i<count;i++)if(bits[start+i])total++;
            return total;
        }
        public readonly void Clear()=>storage.Value.SetAll(false);
        public readonly ReadOnly AsReadOnly()=>new(storage.Value);
        public readonly struct ReadOnly(BitArray bits)
        {
            public bool IsSet(int index)=>bits[index];
        }
        public void Dispose(){storage.Release();this=default;}
        public JobHandle Dispose(JobHandle deps){deps.Complete();Dispose();return default;}
    }

    public struct NativeList<T> : INativeDisposable where T:unmanaged
    {
        sealed class Buffer(int capacity)
        {
            public T[] Items=new T[capacity];
            public int Count;
        }
        Container<Buffer> storage;
        public NativeList(AllocatorManager.AllocatorHandle allocator):this(0,allocator){}
        public NativeList(int capacity,AllocatorManager.AllocatorHandle allocator)=>storage=new(new Buffer(capacity));
        public readonly int Length=>storage.Value.Count;
        public int Capacity
        {
            readonly get=>storage.Value.Items.Length;
            set
            {
                if(value<Length)throw new ArgumentOutOfRangeException(nameof(value));
                Array.Resize(ref storage.Value.Items,value);
            }
        }
        public readonly Span<T>.Enumerator GetEnumerator()=>AsSpan().GetEnumerator();
        public void ResizeUninitialized(int length)=>Resize(length,NativeArrayOptions.UninitializedMemory);
        public readonly Span<T> AsSpan()=>storage.Value.Items.AsSpan(0,Length);
        public readonly ref T ElementAt(int index)=>ref AsSpan()[index];
        public T this[int index]{readonly get=>AsSpan()[index];set=>AsSpan()[index]=value;}
        public void Clear()=>storage.Value.Count=0;
        public void Resize(int length,NativeArrayOptions options=default)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            if(length>Capacity)Capacity=length;
            if(length>Length && options==NativeArrayOptions.ClearMemory)
                storage.Value.Items.AsSpan(Length,length-Length).Clear();
            storage.Value.Count=length;
        }
        public void Add(T value)
        {
            if(Length==Capacity)Capacity=Math.Max(4,checked(2*Length));
            AddNoResize(value);
        }
        public void AddNoResize(T value)
        {
            var buffer=storage.Value;
            buffer.Items[buffer.Count]=value;
            buffer.Count++;
        }
        public readonly NativeArray<T> AsArray()=>NativeArray<T>.Wrap(storage.Value.Items).GetSubArray(0,Length);
        public readonly NativeArray<T> AsDeferredJobArray()=>AsArray();
        public readonly NativeArray<T> ToArray(Allocator allocator)=>NativeArray<T>.Wrap(AsSpan().ToArray());
        public void Dispose(){storage.Release();this=default;}
        public JobHandle Dispose(JobHandle deps){deps.Complete();Dispose();return default;}
    }

    public struct NativeHashSet<T> : INativeDisposable
    {
        Container<HashSet<T>> storage;
        public NativeHashSet(int capacity,AllocatorManager.AllocatorHandle allocator)=>storage=new(new HashSet<T>(capacity));
        public int Count=>storage.Value.Count;
        public int Capacity {get=>storage.Value.Capacity;set=>storage.Value.EnsureCapacity(value);}
        public bool Add(T item)=>storage.Value.Add(item);
        public bool Contains(T item)=>storage.Value.Contains(item);
        public void Clear()=>storage.Value.Clear();
        public HashSet<T>.Enumerator GetEnumerator()=>storage.Value.GetEnumerator();
        public void Dispose(){storage.Release();this=default;}
        public JobHandle Dispose(JobHandle deps){deps.Complete();Dispose();return default;}
    }

    public struct NativeParallelMultiHashMap<K,V> : INativeDisposable
    {
        Container<Dictionary<K,List<V>>> storage;
        public NativeParallelMultiHashMap(int capacity,AllocatorManager.AllocatorHandle allocator)=>
            storage=new(new Dictionary<K,List<V>>());
        public int Capacity {set=>storage.Value.EnsureCapacity(value);}
        public void Clear()=>storage.Value.Clear();
        public void Add(K key,V value)
        {
            if(!storage.Value.TryGetValue(key,out var list))storage.Value.Add(key,list=new());
            list.Add(value);
        }
        public bool ContainsKey(K key)=>storage.Value.ContainsKey(key);
        public void Remove(K key)=>storage.Value.Remove(key);
        public void Remove(K key,V value)
        {
            if(!storage.Value.TryGetValue(key,out var list))return;
            list.RemoveAll(v=>EqualityComparer<V>.Default.Equals(v,value));
            if(list.Count==0)Remove(key);
        }
        public IEnumerable<V> GetValuesForKey(K key)
        {
            if(storage.Value.TryGetValue(key,out var list))
                for(int i=list.Count-1;i>=0;i--)yield return list[i];
        }
        public void Dispose(){storage.Release();this=default;}
        public JobHandle Dispose(JobHandle deps){deps.Complete();Dispose();return default;}
    }
}

namespace Unity.Jobs
{
    public interface IJobParallelForDefer {void Execute(int index);}
    public static class DeferredJobs
    {
        public static JobHandle Schedule<T,U>(this T job,NativeList<U> list,int batchSize,JobHandle deps)
            where T:struct,IJobParallelForDefer where U:unmanaged
        {
            deps.Complete();
            int count=list.Length;
            for(int i=0;i<count;i++)job.Execute(i);
            return default;
        }
    }
}
namespace Unity.Jobs.LowLevel.Unsafe
{
    public static class JobsUtility {public const int CacheLineSize=64;}
    public static class JobHandleUnsafeUtility
    {
        public static unsafe JobHandle CombineDependencies(JobHandle* jobs,int count)
        {
            JobHandle result=default;
            for(int i=0;i<count;i++)result=JobHandle.CombineDependencies(result,jobs[i]);
            return result;
        }
    }
}
namespace Unity.Burst.CompilerServices
{
    public sealed class AssumeRangeAttribute : Attribute {public AssumeRangeAttribute(int min,int max){}}
    public sealed class SkipLocalsInitAttribute : Attribute {}
    public static class Hint {public static bool Likely(bool condition)=>condition;}
}
