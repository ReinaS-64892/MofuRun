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
    public static bool ignoreFailingMessages;
    internal static readonly Queue<(LogType Type,Regex Pattern)> Expected=new();
    internal static readonly List<(LogType type,string message)> Entries=new();
    public static void NoUnexpectedReceived()=>Check(true);
    internal static void Check(bool rejectUnexpected)
    {
        foreach(var (type,message) in Entries)
            if(Expected.TryPeek(out var expected) && expected.Type==type && expected.Pattern.IsMatch(message))
                Expected.Dequeue();
            else if(rejectUnexpected && !ignoreFailingMessages && type is LogType.Error or LogType.Exception or LogType.Assert)
                Assert.Fail($"Unexpected {type} log — {message}");
        Entries.Clear();
        if(Expected.TryPeek(out var item)) Assert.Fail($"Expected {item.Type} matching {item.Pattern}");
    }
    public static void Expect(LogType type,string text)=>Expect(type,new Regex("^"+Regex.Escape(text)+"$"));
    public static void Expect(LogType type,Regex pattern)=>Expected.Enqueue((type,pattern));
}

internal class CheckLogsAttribute:Attribute,ITestAction
{
    public ActionTargets Targets=>ActionTargets.Test;
    public void BeforeTest(ITest test)
    {
        LogAssert.Expected.Clear();
        LogAssert.ignoreFailingMessages=false;
        LogAssert.Entries.Clear();
        Debug.Listener=(type,message)=>LogAssert.Entries.Add((type,message));
    }
    public void AfterTest(ITest test)
    {
        Debug.Listener=null;
        LogAssert.Check(false);
    }
}
