using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

// Jobs run synchronously. NativeArray copies share storage so mutations performed
// by a job struct remain visible through the owner's handle.
namespace Unity.Collections
{
    public enum Allocator { Temp, TempJob, Persistent }
    public enum NativeArrayOptions { ClearMemory, UninitializedMemory }
    public class ReadOnlyAttribute : Attribute {}
    public class WriteOnlyAttribute : Attribute {}
    public partial struct NativeArray<T> : IEnumerable<T>, IDisposable, IEquatable<NativeArray<T>>
    {
        ArraySegment<T> segment;
        public NativeArray(int count, Allocator allocator, NativeArrayOptions options = NativeArrayOptions.ClearMemory) => segment = new T[count];
        public NativeArray(T[] values, Allocator allocator) => segment = (T[])values.Clone();
        NativeArray(ArraySegment<T> view)=>segment=view;
        public readonly int Length => segment.Count;
        public readonly bool IsCreated => segment.Array != null;
        public T this[int index] { readonly get => segment[index]; set => segment[index] = value; }
        public readonly ReadOnlySpan<T> AsReadOnlySpan() => segment.AsSpan();
        public readonly Span<T> AsSpan() => segment.AsSpan();
        public readonly T[] ToArray() => AsReadOnlySpan().ToArray();
        public readonly NativeArray<T> GetSubArray(int start,int length)=>new(segment.Slice(start,length));
        public readonly NativeSlice<T> Slice(int start,int length)=>new(this,start,length);
        public readonly void CopyFrom(T[] source)=>CopyFrom(source.AsSpan());
        public readonly void CopyFrom(NativeArray<T> source)=>CopyFrom(source.AsReadOnlySpan());
        readonly void CopyFrom(ReadOnlySpan<T> source)
        {
            if(source.Length!=Length)throw new ArgumentException("Array lengths do not match");
            source.CopyTo(AsSpan());
        }
        public readonly IEnumerator<T> GetEnumerator() => segment.GetEnumerator();
        readonly IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public readonly bool Equals(NativeArray<T> other)=>segment.Equals(other.segment);
        public readonly override bool Equals(object other)=>other is NativeArray<T> a && Equals(a);
        public readonly override int GetHashCode()=>segment.GetHashCode();
        public static bool operator ==(NativeArray<T> a,NativeArray<T> b)=>a.Equals(b);
        public static bool operator !=(NativeArray<T> a,NativeArray<T> b)=>!a.Equals(b);
        public void Dispose() => segment = default;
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
