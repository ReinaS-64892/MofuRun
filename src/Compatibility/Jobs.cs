using System;
using System.Collections;
using System.Collections.Generic;
using JobTable = System.Collections.Concurrent.ConcurrentDictionary<long, System.Threading.Tasks.Task>;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;

// NativeArray copies share storage, including slices passed to scheduled jobs.
namespace Unity.Collections
{
    public enum Allocator { None, Temp, TempJob, Persistent }
    public enum NativeArrayOptions { ClearMemory, UninitializedMemory }
    public class ReadOnlyAttribute : Attribute {}
    public class WriteOnlyAttribute : Attribute {}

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
        T[] data;
        Array backing;
        internal readonly unsafe void* Pointer()
        {
            if(Length==0)return null;
            MofuRun.MeshJobScope.Active.Pin(data??backing??throw new InvalidOperationException("Unpinned view"));
            return Unsafe.AsPointer(ref MemoryMarshal.GetReference(AsSpan()));
        }
        Buffer storage;
        int offset;
        public int Length { get; }
        NativeArray(Buffer buffer, int start, int length) => (storage, offset, Length) = (buffer, start, length);
        internal static NativeArray<T> Wrap<U>(U[] data) where U : struct
        {
            if(data is T[] typed)return new(typed);
            Span<T> View() => MemoryMarshal.Cast<U,T>(data.AsSpan());
            return new(View, 0, View().Length){backing=data};
        }
        NativeArray(T[] data) => (this.data,Length)=(data,data.Length);
        public NativeArray(int count, Allocator allocator, NativeArrayOptions options = NativeArrayOptions.ClearMemory) : this(new T[count]) { }
        public NativeArray(T[] values, Allocator allocator) : this((T[])values.Clone()) { }
        public NativeArray(NativeArray<T> source, Allocator allocator) : this(source.ToArray()) { }
        public readonly bool IsCreated => data!=null || storage!=null;
        public T this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            readonly get
            {
                if((uint)index>=(uint)Length)throw new IndexOutOfRangeException();
                return data!=null ? data[offset+index] : storage()[offset+index];
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set
            {
                if((uint)index>=(uint)Length)throw new IndexOutOfRangeException();
                if(data!=null)data[offset+index]=value;
                else storage()[offset+index]=value;
            }
        }
        public readonly ReadOnlySpan<T> AsReadOnlySpan() => AsSpan();
        public static implicit operator Span<T>(NativeArray<T> source) => source.AsSpan();
        public static implicit operator ReadOnlySpan<T>(NativeArray<T> source) => source.AsReadOnlySpan();
        public readonly Span<T> AsSpan() => storage == null ? data.AsSpan(offset,Length) : storage().Slice(offset, Length);
        public readonly T[] ToArray() => AsReadOnlySpan().ToArray();
        public readonly NativeArray<T> GetSubArray(int start,int length)
        {
            AsSpan().Slice(start,length);
            return new NativeArray<T>(storage,offset+start,length){data=this.data,backing=this.backing};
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
        public readonly bool Equals(NativeArray<T> other)=>data==other.data && storage==other.storage && offset==other.offset && Length==other.Length;
        public readonly override bool Equals(object other)=>other is NativeArray<T> a && Equals(a);
        public readonly override int GetHashCode()=>HashCode.Combine(data,storage,offset,Length);
        public static bool operator ==(NativeArray<T> a,NativeArray<T> b)=>a.Equals(b);
        public static bool operator !=(NativeArray<T> a,NativeArray<T> b)=>!a.Equals(b);
        public void Dispose() => this = default;
    }
}
namespace MofuRun
{
    internal abstract partial class EditorContext
    {
        internal readonly JobTable Jobs=new();
    }
}
namespace Unity.Jobs
{
    public interface IJobParallelFor { void Execute(int index); }
    public interface IJob { void Execute(); }
    public readonly struct JobHandle
    {
        // A JobHandle may live in stackalloc memory. Keep managed work in a
        // separate table and retire successful completions even without a wait.
        // Retain faults for all dependents until the scene is released.
        static readonly AsyncLocal<JobTable> standalone=new();
        static JobTable Pending=>MofuRun.EditorContext.Active?.Jobs ?? (standalone.Value??=new());
        static long sequence;
        readonly long id;
        internal Task Work=>id!=0 && Pending.TryGetValue(id,out var task) ? task : null;
        internal JobHandle(Task work)
        {
            if(work==null || work.IsCompletedSuccessfully)return;
            id=Interlocked.Increment(ref sequence);
            var pending=Pending;
            pending[id]=work;
            work.ContinueWith((_,key)=>pending.TryRemove((long)key,out var ignored),id,
                CancellationToken.None,TaskContinuationOptions.OnlyOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
        public static void ScheduleBatchedJobs(){}
        public bool IsCompleted=>Work?.IsCompleted??true;
        public void Complete()=>Work?.GetAwaiter().GetResult();
        public static JobHandle CombineDependencies(JobHandle first,JobHandle second,JobHandle third)
            =>CombineDependencies(CombineDependencies(first,second),third);
        public static JobHandle CombineDependencies(JobHandle first,JobHandle second)
        {
            var a=first.Work;
            var b=second.Work;
            if(a==null || a==b)return second;
            if(b==null)return first;
            return new(Task.WhenAll(a,b));
        }
        public static JobHandle CombineDependencies(Unity.Collections.NativeArray<JobHandle> jobs)
        {
            var tasks=new List<Task>(jobs.Length);
            foreach(var job in jobs.AsReadOnlySpan())if(job.Work is {} task)tasks.Add(task);
            return tasks.Count==0 ? default : new(Task.WhenAll(tasks));
        }
    }
    public static class Scheduler
    {
        static readonly int workers=int.TryParse(Environment.GetEnvironmentVariable("MFR_JOB_WORKERS"),out int n)
            ? Math.Clamp(n,1,64) : Math.Min(Environment.ProcessorCount,8);
        static readonly TaskScheduler pool=new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default,workers).ConcurrentScheduler;

        static Task Submit(JobHandle dependency,Action run)
        {
            var before=dependency.Work;
            if(before==null || before.IsCompletedSuccessfully)
                return Task.Factory.StartNew(run,CancellationToken.None,TaskCreationOptions.DenyChildAttach,pool);
            // A dependent job never occupies a worker while waiting for its inputs.
            return before.ContinueWith(t=>{t.GetAwaiter().GetResult();run();},pool);
        }

        public static JobHandle Schedule<T>(this T job,int count,int batchSize,JobHandle dependency = default) where T : struct,IJobParallelFor
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
            if(count==0)return dependency;
            // Keep short ray casts inline. AAO schedules independent frames in
            // groups, so only split larger meshes, on batch boundaries.
            void Range(int first,int end)
            {
                var copy=job;
                for(int i=first;i<end;i++)copy.Execute(i);
            }
            if(MofuRun.MeshJobScope.Active!=null || workers==1 || (count<1024 && dependency.IsCompleted))
            {
                dependency.Complete();
                Range(0,count);
                return default;
            }
            int batches=1+(count-1)/batchSize;
            int parts=Math.Min(Math.Min(workers,batches),1+(count-1)/16384);
            if(parts==1)return new(Submit(dependency,()=>Range(0,count)));
            var tasks=new Task[parts];
            int start=0;
            for(int i=0;i<parts;i++)
            {
                int first=start;
                int end=i+1==parts ? count : (int)((long)(i+1)*batches/parts)*batchSize;
                tasks[i]=Submit(dependency,()=>Range(first,end));
                start=end;
            }
            return new(Task.WhenAll(tasks));
        }
        public static JobHandle Schedule<T>(this T job,JobHandle dependency = default) where T : struct,IJob
        {
            void Run()=>job.Execute();
            if(MofuRun.MeshJobScope.Active==null && workers!=1)return new(Submit(dependency,Run));
            dependency.Complete();
            Run();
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
