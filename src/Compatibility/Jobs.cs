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
    public struct NativeArray<T> : IEnumerable<T>, IDisposable
    {
        T[] storage;
        public NativeArray(int count, Allocator allocator, NativeArrayOptions options = NativeArrayOptions.ClearMemory) => storage = new T[count];
        public NativeArray(T[] values, Allocator allocator) => storage = (T[])values.Clone();
        public readonly int Length => storage?.Length ?? 0;
        public readonly bool IsCreated => storage != null;
        public T this[int index] { readonly get => storage[index]; set => storage[index] = value; }
        public readonly ReadOnlySpan<T> AsReadOnlySpan() => storage;
        public readonly Span<T> AsSpan() => storage;
        public readonly T[] ToArray() => (T[])storage.Clone();
        public readonly IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)storage).GetEnumerator();
        readonly IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public void Dispose() => storage = null;
    }
}
namespace Unity.Jobs
{
    public interface IJobParallelFor { void Execute(int index); }
    public interface IJob { void Execute(); }
    public readonly struct JobHandle
    {
        public void Complete() {}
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
        public static void BeginSample(string name) {}
        public static void EndSample() {}
    }
}
namespace Anatawa12.AvatarOptimizer
{
    internal static partial class Utils
    {
        public static void DisposeAll<T>(IEnumerable<T> resources) where T:IDisposable
        {
            foreach (var item in resources) item.Dispose();
        }
        public static T DistinctSingleOrDefaultIfNoneOrMultiple<T>(this IEnumerable<T> items,IEqualityComparer<T> comparer=null)
        {
            using var it = items.Distinct(comparer).GetEnumerator();
            if (!it.MoveNext()) return default;
            var value = it.Current;
            return it.MoveNext() ? default : value;
        }
        public static void FlattenMapping<T>(this Dictionary<T,T> map)
        {
            foreach (var key in map.Keys.ToArray())
            {
                var item = map[key];
                int remaining = map.Count;
                while (map.TryGetValue(item,out var next))
                {
                    if (--remaining == 0) throw new InvalidOperationException("Cycle in object mapping");
                    item = next;
                }
                map[key] = item;
            }
        }
    }
}
