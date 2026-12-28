using System;
using System.Collections.Generic;
using Unity.Jobs;
using UnityEngine;

namespace UnityEngine.Jobs
{
    public readonly struct TransformAccess(Transform transform)
    {
        public bool isValid=>transform;
        public Vector3 localPosition {get=>transform.localPosition;set=>transform.localPosition=value;}
        public Quaternion localRotation {get=>transform.localRotation;set=>transform.localRotation=value;}
        public Vector3 localScale {get=>transform.localScale;set=>transform.localScale=value;}
        public Matrix4x4 localToWorldMatrix=>transform.localToWorldMatrix;
    }
    public struct TransformAccessArray : IDisposable
    {
        List<Transform> entries;
        public TransformAccessArray(int capacity)=>entries=new(capacity);
        public TransformAccessArray(Transform[] transforms)=>entries=new(transforms);
        public readonly bool isCreated=>entries!=null;
        public readonly int length=>entries.Count;
        public int capacity {readonly get=>entries.Capacity;set=>entries.Capacity=value;}
        public Transform this[int index]{readonly get=>entries[index];set=>entries[index]=value;}
        public void SetTransforms(Transform[] transforms)
        {
            entries.Clear();
            entries.AddRange(transforms);
        }
        public void Add(Transform t)=>entries.Add(t);
        public void Dispose()=>entries=null;
    }
    public interface IJobParallelForTransform {void Execute(int index,TransformAccess transform);}
    public static class TransformJobs
    {
        public static JobHandle ScheduleReadOnly<T>(this T job,TransformAccessArray transforms,int batchCount,JobHandle dependsOn=default)
            where T:struct,IJobParallelForTransform => Schedule(job,transforms,dependsOn);
        public static JobHandle Schedule<T>(this T job,TransformAccessArray transforms,JobHandle dependency=default)
            where T:struct,IJobParallelForTransform
        {
            dependency.Complete();
            for(int i=0;i<transforms.length;i++)job.Execute(i,new(transforms[i]));
            return default;
        }
    }
}
namespace Unity.Collections
{
    public struct NativeQueue<T>:IDisposable
    {
        Queue<T> queue;
        public NativeQueue(Allocator allocator)=>queue=new();
        public readonly bool IsCreated=>queue!=null;
        public readonly void Clear()=>queue.Clear();
        public readonly bool TryDequeue(out T value)=>queue.TryDequeue(out value);
        public readonly ParallelWriter AsParallelWriter()=>new(queue);
        public readonly struct ParallelWriter(Queue<T> queue)
        {
            public void Enqueue(T value)=>queue.Enqueue(value);
        }
        public void Dispose()=>queue=null;
    }
}
namespace Unity.Mathematics
{
    public readonly record struct float4(float x,float y,float z,float w)
    {
        public static implicit operator Vector4(float4 v)=>new(v.x,v.y,v.z,v.w);
        public static float4 operator -(float4 a,float4 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z,a.w-b.w);
    }
}
