using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using F=Unilacrum.SnapshotField;

namespace MofuRun;

// Unilacrum.Prefabs projects controllers to indexed state-machine and motion tables.
// Keep the same field names, primitive types and vector element types throughout.
internal static class PlaybackFields
{
    internal static F Find(this IReadOnlyList<F> fields,string name)=>fields.SingleOrDefault(f=>f.Name==name);
    internal static string TextOf(this IReadOnlyList<F> fields,string name,string fallback="") =>
        fields.Find(name)?.GetValue<string>() ?? fallback;
    internal static int IntOf(this IReadOnlyList<F> fields,string name,int fallback=0) =>
        fields.Find(name) is {} f ? checked((int)f.GetValue<long>()) : fallback;
    internal static float FloatOf(this IReadOnlyList<F> fields,string name,float fallback=0) =>
        fields.Find(name)?.GetValue<float>() ?? fallback;
    internal static bool FlagOf(this IReadOnlyList<F> fields,string name,bool fallback=false) =>
        fields.Find(name)?.GetValue<bool>() ?? fallback;
    internal static IReadOnlyList<F> Rows(this IReadOnlyList<F> fields,string name)=>fields.Find(name)?.Children ?? [];
    internal static T At<T>(this IReadOnlyList<T> values,int index,string kind) =>
        (uint)index<(uint)values.Count ? values[index] : throw new InvalidDataException($"Unknown {kind} index {index}");

    internal static F S(string name,string value)=>F.Scalar(name,"string",value??"");
    internal static F I(string name,int value)=>F.Scalar(name,"int",value);
    internal static F N(string name,float value)=>F.Scalar(name,"float",value);
    internal static F B(string name,bool value)=>F.Scalar(name,"bool",value);
    internal static F Vec(string name,string type,IEnumerable<F> values)=>F.Group(name,"vector",values,type);
    internal static F Row(string type,params F[] fields)=>F.Group("data",type,fields);
    internal static F Link(string name,string type,string key)=>F.Reference(name,"PPtr<"+type+">",key);
}
