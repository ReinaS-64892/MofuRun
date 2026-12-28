using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

// Jobs run synchronously. NativeArray copies share storage so mutations performed
// by a job struct remain visible through the owner's handle.
namespace Unity.Collections
{
    public enum Allocator { Temp, TempJob, Persistent }
    public enum NativeArrayOptions { ClearMemory, UninitializedMemory }
    public class ReadOnlyAttribute : Attribute {}
    public class WriteOnlyAttribute : Attribute {}

    // Submesh membership is filled after the jobs have acquired their views.
    public struct NativeBitArray : IDisposable
    {
        BitArray bits;
        public NativeBitArray(int length, Allocator allocator) => bits = new(length);
        public readonly void Set(int index, bool value) => bits[index] = value;
        public readonly ReadOnly AsReadOnly() => new(bits);
        public readonly struct ReadOnly
        {
            readonly BitArray bits;
            internal ReadOnly(BitArray bits) => this.bits = bits;
            public bool IsSet(int index) => bits[index];
        }
        public void Dispose() => this = default;
    }

    public struct NativeList<T> : IDisposable where T : unmanaged
    {
        List<T> values;
        public NativeList(int capacity, Allocator allocator) => values = new(capacity);
        public readonly void Add(T value) => values.Add(value);
        public readonly NativeArray<T> ToArray(Allocator allocator) => NativeArray<T>.Wrap(values.ToArray());
        public void Dispose() => this = default;
    }

    // Keep names inline in the blend shape jobs' unmanaged buffers.
    public struct FixedString128Bytes
    {
        [System.Runtime.CompilerServices.InlineArray(126)]
        struct Storage { byte first; }
        ushort length;
        Storage bytes;
        public readonly string Value => System.Text.Encoding.UTF8.GetString(bytes[..length]);
        public static implicit operator FixedString128Bytes(string value)
        {
            var result = new FixedString128Bytes();
            result.length = (ushort)System.Text.Encoding.UTF8.GetBytes(value, result.bytes[..125]);
            return result;
        }
    }

    public partial struct NativeArray<T> : IEnumerable<T>, IDisposable, IEquatable<NativeArray<T>> where T : struct
    {
        // Views retain the original managed array. Taking the span on demand
        // keeps slices and cross-type writes coherent without pinning memory.
        delegate Span<T> Buffer();
        Buffer storage;
        int offset;
        public int Length { get; }
        NativeArray(Buffer buffer, int start, int length) => (storage, offset, Length) = (buffer, start, length);
        internal static NativeArray<T> Wrap<U>(U[] data) where U : struct
        {
            Span<T> View() => MemoryMarshal.Cast<U,T>(data.AsSpan());
            return new(View, 0, View().Length);
        }
        NativeArray(T[] data) : this(() => data.AsSpan(), 0, data.Length) { }
        public NativeArray(int count, Allocator allocator, NativeArrayOptions options = NativeArrayOptions.ClearMemory) : this(new T[count]) { }
        public NativeArray(T[] values, Allocator allocator) : this((T[])values.Clone()) { }
        public NativeArray(NativeArray<T> source, Allocator allocator) : this(source.ToArray()) { }
        public readonly bool IsCreated => storage != null;
        public T this[int index] { readonly get => AsSpan()[index]; set => AsSpan()[index] = value; }
        public readonly ReadOnlySpan<T> AsReadOnlySpan() => AsSpan();
        public static implicit operator Span<T>(NativeArray<T> source) => source.AsSpan();
        public static implicit operator ReadOnlySpan<T>(NativeArray<T> source) => source.AsReadOnlySpan();
        public readonly Span<T> AsSpan() => storage == null ? default : storage().Slice(offset, Length);
        public readonly T[] ToArray() => AsReadOnlySpan().ToArray();
        public readonly NativeArray<T> GetSubArray(int start,int length)
        {
            AsSpan().Slice(start,length);
            return new(storage, offset+start, length);
        }
        public readonly void CopyTo(NativeArray<T> target) => target.CopyFrom(this);
        public readonly NativeSlice<T> Slice(int start,int length)=>new(this,start,length);
        public readonly void CopyFrom(T[] source)=>CopyFrom(source.AsSpan());
        public readonly void CopyFrom(NativeArray<T> source)=>CopyFrom(source.AsReadOnlySpan());
        readonly void CopyFrom(ReadOnlySpan<T> source)
        {
            if(source.Length!=Length)throw new ArgumentException("Array lengths do not match");
            source.CopyTo(AsSpan());
        }
        public readonly IEnumerator<T> GetEnumerator() { for(int i=0;i<Length;i++) yield return this[i]; }
        readonly IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public readonly bool Equals(NativeArray<T> other)=>storage==other.storage && offset==other.offset && Length==other.Length;
        public readonly override bool Equals(object other)=>other is NativeArray<T> a && Equals(a);
        public readonly override int GetHashCode()=>HashCode.Combine(storage,offset,Length);
        public static bool operator ==(NativeArray<T> a,NativeArray<T> b)=>a.Equals(b);
        public static bool operator !=(NativeArray<T> a,NativeArray<T> b)=>!a.Equals(b);
        public void Dispose() => this = default;
    }
}
namespace Unity.Jobs
{
    public interface IJobParallelFor { void Execute(int index); }
    public interface IJob { void Execute(); }
    public readonly struct JobHandle
    {
        public bool IsCompleted=>true;
        public void Complete() {}
        public static JobHandle CombineDependencies(JobHandle first,JobHandle second,JobHandle third)=>default;
        public static JobHandle CombineDependencies(JobHandle first,JobHandle second) => default;
        public static JobHandle CombineDependencies(Unity.Collections.NativeArray<JobHandle> jobs) => default;
    }
    public static class Scheduler
    {
        public static JobHandle Schedule<T>(this T job,int count,int batchSize,JobHandle dependency = default) where T : struct,IJobParallelFor
        {
            for (int i=0;i<count;i++) job.Execute(i);
            return default;
        }
        public static JobHandle Schedule<T>(this T job,JobHandle dependency = default) where T : struct,IJob
        {
            job.Execute();
            return default;
        }
    }
}
namespace UnityEngine.Profiling
{
    public static class Profiler
    {
        public static void BeginSample(string name,UnityEngine.Object context=null) {}
        public static void EndSample() {}
    }
}
