using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Anatawa12.AvatarOptimizer;
using nadena.dev.ndmf.runtime;
using UnityEngine;
using V=Unilacrum.ComponentValue;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    static IEnumerable<FieldInfo> TraceFields(Type type)=>type
        .GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly)
        .Where(f=>f.IsPublic || f.IsDefined(typeof(SerializeField)));

    internal static string DefaultTraceSettings()
    {
        object Describe(object instance)=>TraceFields(instance.GetType()).ToDictionary(f=>f.Name,f=>
        {
            if(f.FieldType==typeof(GameObject[]))return Array.Empty<string>();
            var value=f.GetValue(instance);
            if(value is TraceAndOptimize.DebugOptions)return Describe(value);
            if(value is InternalGcDebugPosition)return value.ToString();
            return value;
        });
        return JsonSerializer.Serialize(Describe(new TraceAndOptimize()),new JsonSerializerOptions{WriteIndented=true});
    }

    // Turn a partial configuration into the same fields as a serialized
    // component. Upstream still supplies the defaults and platform gates.
    internal void ReadTraceSettings(string path)
    {
        using var stream=File.OpenRead(path);
        using var document=JsonDocument.Parse(stream,new JsonDocumentOptions{AllowDuplicateProperties=false});
        var fields=TraceValues(document.RootElement,typeof(TraceAndOptimize),"");
        var component=Root.GetComponent<TraceAndOptimize>()??Root.AddComponent<TraceAndOptimize>();
        Populate(component,fields);
    }

    V TraceValues(JsonElement data,Type type,string prefix)
    {
        if(data.ValueKind!=JsonValueKind.Object)
            throw new InvalidDataException($"Expected a JSON object for {type.Name}");
        var values=new List<(string,V)>();
        var known=TraceFields(type).ToDictionary(f=>f.Name);
        foreach(var entry in data.EnumerateObject())
        {
            string name=entry.Name;
            if(!known.TryGetValue(name,out var field))
                throw new InvalidDataException($"Unknown Trace and Optimize setting {prefix}{name}");
            var value=entry.Value;
            V Read()
            {
                if(field.FieldType==typeof(bool) && value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    return V.Text(value.GetBoolean()?"1":"0");
                if(field.FieldType==typeof(TraceAndOptimize.DebugOptions))
                    return TraceValues(value,field.FieldType,"debugOptions.");
                if(field.FieldType==typeof(GameObject[]) && value.ValueKind==JsonValueKind.Array)
                    return TraceExclusions(value);
                if(field.FieldType==typeof(InternalGcDebugPosition) && value.ValueKind==JsonValueKind.String &&
                    Enum.GetNames<InternalGcDebugPosition>().Contains(value.GetString()))
                    return V.Text(value.GetString());
                throw new InvalidDataException($"Invalid Trace and Optimize setting {prefix}{name} ({field.FieldType.Name})");
            }
            values.Add((name,Read()));
        }
        return V.Mapping(values.ToArray());
    }

    V TraceExclusions(JsonElement array)
    {
        var paths=Objects.Values.ToLookup(go=>RuntimeUtil.RelativePath(Root,go),StringComparer.Ordinal);
        V Resolve(JsonElement item)
        {
            if(item.ValueKind==JsonValueKind.String)
            {
                string path=item.GetString();
                var matches=paths[path].Take(2).ToArray();
                if(matches.Length==1)return matches[0].Node.GameObjectReference;
                if(matches.Length>1)throw new InvalidDataException($"Ambiguous Trace and Optimize exclusion '{path}'. Specify the nodeId.");
            }
            if(item.ValueKind==JsonValueKind.Object && item.EnumerateObject().Count()==1 &&
                item.TryGetProperty("nodeId",out var id) && id.ValueKind==JsonValueKind.String &&
                Objects.TryGetValue(id.GetString(),out var node))
                return node.Node.GameObjectReference;
            throw new InvalidDataException($"Unknown Trace and Optimize exclusion {item.GetRawText()}");
        }
        return V.Sequence(array.EnumerateArray().Select(Resolve).ToArray());
    }
}
