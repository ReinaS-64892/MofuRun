// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Jobs;
using MofuRun;
using Handle=Unity.Collections.AllocatorManager.AllocatorHandle;

namespace Unity.Collections.LowLevel.Unsafe;

public sealed class NativeContainerAttribute:Attribute {}
public sealed class NativeDisableUnsafePtrRestrictionAttribute:Attribute {}
public sealed class GenerateTestsForBurstCompatibilityAttribute:Attribute {}

public unsafe struct UnsafeList<T> : INativeDisposable where T:unmanaged
{
    public T* Ptr {get;private set;}
    public Handle Allocator {get;}
    int count,capacity;
    readonly bool borrowed;
    public UnsafeList(T* data,int length)
    {
        Ptr=data;
        capacity=count=length;
        borrowed=true;
    }
    public UnsafeList(int capacity,Handle allocator,NativeArrayOptions options=default)
    {
        Allocator=allocator;
        Capacity=capacity;
    }
    public int Capacity
    {
        readonly get=>capacity;
        set
        {
            if(value==capacity)return;
            if(borrowed || value<count)throw new InvalidOperationException("Cannot resize this native view");
            var scope=MeshJobScope.Active;
            var dest=scope.Allocate<T>(value);
            View.CopyTo(new Span<T>(dest,value));
            scope.Free(Ptr);
            Ptr=dest;
            capacity=value;
        }
    }
    public readonly bool IsEmpty=>count==0;
    public readonly bool Contains(T item)=>View.Contains(item);
    public void SetCapacity(int size)=>Capacity=size;
    public void AddRangeNoResize(T* items,int length)
    {
        new ReadOnlySpan<T>(items,length).CopyTo(new Span<T>(Ptr,capacity)[count..]);
        count+=length;
    }
    public int Length {readonly get=>count;set=>Resize(value);}
    readonly Span<T> View=>new(Ptr,count);
    public readonly ref T ElementAt(int index)=>ref View[index];
    public T this[int index] {readonly get=>View[index];set=>View[index]=value;}
    public void Resize(int length,NativeArrayOptions options=default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if(length>capacity)Capacity=Math.Max(length,Math.Max(4,checked(capacity*2)));
        if(length>count && options==NativeArrayOptions.ClearMemory)new Span<T>(Ptr+count,length-count).Clear();
        count=length;
    }
    public void Clear()=>count=0;
    public void Add(T value)
    {
        Resize(checked(count+1),NativeArrayOptions.UninitializedMemory);
        Ptr[count-1]=value;
    }
    public void AddNoResize(T value){new Span<T>(Ptr,capacity)[count]=value;count++;}
    public void RemoveAtSwapBack(int index){View[index]=View[^1];count--;}
    public void Sort<TComparer>(TComparer comparer) where TComparer:IComparer<T> => View.Sort(comparer);
    public readonly Span<T>.Enumerator GetEnumerator()=>View.GetEnumerator();
    public void Dispose()
    {
        if(!borrowed)MeshJobScope.Active.Free(Ptr);
        this=default;
    }
    public JobHandle Dispose(JobHandle deps){deps.Complete();Dispose();return default;}
}

public struct UnsafeText : IDisposable
{
    Container<string> name;
    public UnsafeText(int capacity,Handle allocator){}
    public int Length=>System.Text.Encoding.UTF8.GetByteCount(name.Value);
    public void CopyFrom(UnsafeText other)=>CopyFrom(other.ConvertToString());
    public void CopyFrom(string text)=>name=new(text);
    public string ConvertToString()=>name.Value;
    public void Dispose()=>name.Release();
}

public readonly struct UnsafeHashSet<T> : IDisposable
{
    readonly HashSet<T> items;
    public UnsafeHashSet(int capacity,Allocator allocator)=>items=new(capacity);
    public bool Add(T item)=>items.Add(item);
    public bool Contains(T item)=>items.Contains(item);
    public void Dispose()=>items.Clear();
}

public static unsafe partial class UnsafeUtility
{
    public static void MemClear(void* ptr,long size)=>NativeMemory.Clear(ptr,checked((nuint)size));
    public static void MemCpyStride(void* dst,int dstStride,void* src,int srcStride,int size,int count)
    {
        if(size<0 || size>dstStride || size>srcStride)throw new ArgumentOutOfRangeException(nameof(size));
        for(int i=0;i<count;i++)
            Buffer.MemoryCopy((byte*)src+checked(i*srcStride),(byte*)dst+checked(i*dstStride),dstStride,size);
    }
}

public static unsafe class NativeArrayUnsafeUtility
{
    public static void* GetUnsafePtr<T>(this NativeArray<T> data) where T:unmanaged=>data.Pointer();
    public static void* GetUnsafeReadOnlyPtr<T>(this NativeArray<T> data) where T:unmanaged=>data.Pointer();
    public static void* GetUnsafeBufferPointerWithoutChecks<T>(NativeArray<T> data) where T:unmanaged=>data.Pointer();
}
public static unsafe class NativeSliceUnsafeUtility
{
    public static NativeSlice<T> ConvertExistingDataToNativeSlice<T>(void* data,int stride,int count) where T:unmanaged=>
        new((nint)data,stride,count);
}
