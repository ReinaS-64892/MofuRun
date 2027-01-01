// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using Unity.Collections;
using Unity.Jobs;

internal static class JobTests
{
    struct Add(NativeArray<int> values,int amount):IJobParallelFor
    {
        public void Execute(int index)=>values[index]+=amount;
    }
    struct Sum(NativeArray<int> values,NativeArray<int> result):IJob
    {
        public void Execute()=>result[0]=values.AsReadOnlySpan().ToArray().Sum();
    }
    struct Fail:IJob
    {
        public void Execute()=>throw new InvalidOperationException("expected job failure");
    }

    internal static void Verify(Action<bool,string> check)
    {
        const int n=65539;
        using var buffer=new NativeArray<int>(2*n+2,Allocator.TempJob);
        var left=buffer.GetSubArray(1,n);
        var right=buffer.GetSubArray(n+1,n);
        check(left!=right && left==buffer.GetSubArray(1,n),"native view identity");
        bool rejected=false;
        try {left[n]=1;} catch(IndexOutOfRangeException) {rejected=true;}
        check(rejected,"native view enforces slice bounds");
        var first=new Add(left,1).Schedule(n,63);
        var second=new Add(right,4).Schedule(n,512);
        var update=new Add(left,2).Schedule(n,64,first);
        using var handles=new NativeArray<JobHandle>([update,default,second],Allocator.Temp);
        using var result=new NativeArray<int>(1,Allocator.TempJob);
        var sum=new Sum(buffer,result).Schedule(JobHandle.CombineDependencies(handles));
        JobHandle.CombineDependencies(sum,first,second).Complete();
        check(sum.IsCompleted && result[0]==7*n && left.ToArray().All(x=>x==3) &&
            right.ToArray().All(x=>x==4) && buffer[0]==0 && buffer[2*n+1]==0,
            "dependent batches cover every index exactly once");
        var bytes=left.Reinterpret<byte>(4);
        bytes.GetSubArray(0,4).AsSpan().Clear();
        check(buffer[1]==0 && buffer[2]==3,"reinterpret retains native slice offset");
        bool failed=false;
        JobHandle failure=default;
        try
        {
            failure=new Fail().Schedule();
            new Add(left,1).Schedule(n,64,failure).Complete();
        }
        catch(InvalidOperationException e) when(e.Message=="expected job failure") {failed=true;}
        check(failed && buffer[1]==0,"job faults prevent dependent writes");
        if(!failure.Equals(default(JobHandle)))
        {
            failed=false;
            try {failure.Complete();}
            catch(InvalidOperationException e) when(e.Message=="expected job failure") {failed=true;}
            check(failed,"a second observer sees the original job failure");
        }
    }
}
