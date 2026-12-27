using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using UnityEngine;

[assembly:UnityEngine.TestTools.CheckLogs]

namespace UnityEngine.TestTools;

internal static class LogAssert
{
    internal static readonly Queue<(LogType Type,Regex Pattern)> Expected=new();
    public static void Expect(LogType type,string text)=>Expect(type,new Regex("^"+Regex.Escape(text)+"$"));
    public static void Expect(LogType type,Regex pattern)=>Expected.Enqueue((type,pattern));
}

internal class CheckLogsAttribute:Attribute,ITestAction
{
    readonly List<(LogType type,string message)> entries=new();
    public ActionTargets Targets=>ActionTargets.Test;
    public void BeforeTest(ITest test)
    {
        LogAssert.Expected.Clear();
        entries.Clear();
        Debug.Listener=(type,message)=>entries.Add((type,message));
    }
    public void AfterTest(ITest test)
    {
        Debug.Listener=null;
        foreach(var (type,message) in entries)
            if(LogAssert.Expected.TryPeek(out var expected) && expected.Type==type && expected.Pattern.IsMatch(message))
                LogAssert.Expected.Dequeue();
        if(LogAssert.Expected.TryPeek(out var item))Assert.Fail($"Expected {item.Type} matching {item.Pattern}");
    }
}
