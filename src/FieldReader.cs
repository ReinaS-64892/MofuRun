using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Anatawa12.AvatarOptimizer.PrefabSafeMap;
using Anatawa12.AvatarOptimizer.PrefabSafeSet;
using nadena.dev.modular_avatar.core;
using Unilacrum;
using UnityEngine;
using UnityEngine.Serialization;
using Object = UnityEngine.Object;
using Kind = Unilacrum.Yaml.Wire.Node.KindOneofCase;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    static bool ReadBool(ComponentValue value) => value.Scalar switch
    {
        "0" or "false" or "False" => false,
        "1" or "true" or "True" => true,
        _ => throw new InvalidDataException($"Expected a boolean, got '{value.Scalar}'")
    };
    static float Number(ComponentValue v,string key,float fallback = 0) =>
        Field(v,key) is {} item ? float.Parse(item.Scalar, Invariant) : fallback;
    static IEnumerable<ComponentValue> Items(ComponentValue value)
    {
        if (value == null || (value.Kind == Kind.Scalar && value.Scalar == "")) return [];
        if (value.Kind != Kind.Sequence) throw new InvalidDataException("Expected a sequence");
        return value.Items;
    }

    // Read Unity YAML managed-reference tables as data for the concrete
    // type declared by MA. Never resolve a CLR type from the supplied name.
    readonly Dictionary<string,ComponentValue> managedData=new(StringComparer.Ordinal);
    readonly Dictionary<(Type,string),object> managedInstances=new();
    void BeginManagedReferences(ComponentValue data)
    {
        managedData.Clear();
        managedInstances.Clear();
        foreach(var entry in Items(Field(Field(data,"references"),"RefIds")))
        {
            string id=entry["rid"].Scalar;
            if(id is "-1" or "-2")continue;
            managedData.Add(id,entry["data"]);
        }
    }

    object ReadManagedList(Type type,ComponentValue value)
    {
        if(!type.IsGenericType || type.GetGenericTypeDefinition()!=typeof(List<>))
            throw new NotSupportedException("Expected a typed SerializeReference list");
        var list=(IList)System.Activator.CreateInstance(type);
        var element=type.GenericTypeArguments.Single();
        foreach(var item in Items(value))
        {
            if(Field(item,"rid") is not {} id){list.Add(Read(element,item));continue;}
            if(id.Scalar is "-2" or "-1"){list.Add(null);continue;}
            if(!managedInstances.TryGetValue((element,id.Scalar),out var obj))
            {
                if(!managedData.TryGetValue(id.Scalar,out var fields))
                    throw new InvalidDataException($"Missing managed reference {id.Scalar}");
                obj=System.Activator.CreateInstance(element,true);
                managedInstances.Add((element,id.Scalar),obj);
                Populate(obj,fields);
            }
            list.Add(obj);
        }
        return list;
    }

    // Fields and types are selected by the compiled component, never by a serialized type name.
    private void Populate(object instance,ComponentValue data)
    {
        if (data.Kind != Kind.Mapping) throw new InvalidDataException($"Expected {instance.GetType().Name} fields");
        for (var type = instance.GetType(); type != null && type != typeof(Component) && type != typeof(Object); type = type.BaseType)
        {
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
#if MA_VRCSDK3_AVATARS_3_11_0_BETA_1_OR_NEWER
                // MA no longer reads this legacy external asset on the current SDK.
                if(instance is ModularAvatarSyncParameterSequence && field.Name=="Parameters")continue;
#endif
                bool managed=field.IsDefined(typeof(SerializeReference));
                if (field.IsInitOnly || field.IsDefined(typeof(NonSerializedAttribute))
                    || !(managed || field.IsPublic || field.IsDefined(typeof(SerializeField)))) continue;
                var value = Field(data,field.Name);
                foreach (var alias in field.GetCustomAttributes<FormerlySerializedAsAttribute>())
                    value ??= Field(data,alias.oldName);
                if (value == null) continue;
                try { field.SetValue(instance,managed ? ReadManagedList(field.FieldType,value) : Read(field.FieldType,value,field.GetValue(instance))); }
                catch (Exception e) { throw new InvalidDataException($"{field.Name}: {e.Message}", e); }
            }
        }
    }

    private object Read(Type type,ComponentValue value,object existing = null)
    {
        if(type==typeof(List<VRC.Dynamics.VRCConstraintSource>) && value.Kind==Kind.Mapping)return ReadSources(value);
        if (type == typeof(bool)) return ReadBool(value);
        if (type == typeof(string)) return value.Scalar;
        if (type.IsEnum) return Enum.Parse(type,value.Scalar);
        if (type.IsPrimitive) return Convert.ChangeType(value.Scalar,type,Invariant);
        if (type == typeof(Bounds))
        {
            var center=Field(value,"m_Center") ?? Field(value,"center");
            var extents=Field(value,"m_Extent") ?? Field(value,"extents");
            return new Bounds(center!=null?(Vector3)Read(typeof(Vector3),center):default,
                extents!=null?(Vector3)Read(typeof(Vector3),extents)*2:default);
        }
        if (type == typeof(Vector2)) return new Vector2(Number(value,"x"),Number(value,"y"));
        if (type == typeof(Vector4)) return new Vector4(Number(value,"x"),Number(value,"y"),Number(value,"z"),Number(value,"w"));
        if (type == typeof(Color)) return new Color(Number(value,"r"),Number(value,"g"),Number(value,"b"),Number(value,"a",1));
        if (type == typeof(Vector3)) return new Vector3(Number(value,"x"),Number(value,"y"),Number(value,"z"));
        if (type == typeof(Quaternion)) return new Quaternion(Number(value,"x"),Number(value,"y"),Number(value,"z"),Number(value,"w",1));
        if (type == typeof(Vector2Int)) return new Vector2Int((int)Number(value,"x"),(int)Number(value,"y"));
        if (type == typeof(Rect)) return new Rect(Number(value,"x"),Number(value,"y"),Number(value,"width"),Number(value,"height"));
        if (type == typeof(AvatarObjectReference))
        {
            var reference = new AvatarObjectReference();
            Populate(reference,value);
            // The platform marker may only be added after all components
            // have been read. The document root is already unambiguous.
            if(reference.targetObject && string.IsNullOrEmpty(reference.referencePath))
                reference.referencePath=reference.targetObject==Root ? AvatarObjectReference.AVATAR_ROOT :
                    nadena.dev.ndmf.runtime.RuntimeUtil.RelativePath(Root,reference.targetObject);
            return reference;
        }
        if (typeof(Object).IsAssignableFrom(type))
        {
            if (Field(value,"$snapshot") is {} snapshotKey) return SnapshotTarget(snapshotKey.Scalar,type);
            if (Field(value,"guid") is {} assetGuid)
            {
                string assetId=assetGuid.Scalar;
                if((assetAliases.TryGetValue(assetId+":"+value["fileID"].Scalar,out var candidate) || assetAliases.TryGetValue(assetId,out candidate)) && type.IsInstanceOfType(candidate))return candidate;
            }
            if ((type==typeof(Material) || typeof(Texture).IsAssignableFrom(type)) && Field(value,"guid")!=null)
                return ResolveRenderingAsset(type,new ResourceReference(value));
            if (typeof(RuntimeAnimatorController).IsAssignableFrom(type) && Field(value,"guid") is {} guid)
            {
                var key = (type,guid.Scalar,value["fileID"].Scalar);
                if (!Assets.ContainsKey(key)) Assets[key] = new UnityEditor.Animations.AnimatorController { name = guid.Scalar };
                return Assets[key];
            }
            long id = LocalId(value);
            if (id == 0) return null;
            if (Local.TryGetValue(id,out var target) && type.IsInstanceOfType(target)) return target;
            throw new InvalidDataException($"Unresolved {type.Name} reference {id}");
        }
        if (type.IsArray || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)))
        {
            var element = type.IsArray ? type.GetElementType() : type.GenericTypeArguments[0];
            if (type == typeof(int[]) && value.Kind == Kind.Scalar)
            {
                var bytes = Convert.FromHexString(value.Scalar);
                if (bytes.Length % 4 != 0) throw new InvalidDataException("Invalid packed int array");
                return Enumerable.Range(0,bytes.Length/4).Select(i =>
                    System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4*i))).ToArray();
            }
            var values = Items(value).Select(item => Read(element,item)).ToArray();
            var list = type.IsArray ? (IList)Array.CreateInstance(element,values.Length) : (IList)System.Activator.CreateInstance(type);
            for (int i=0;i<values.Length;i++)
                if (type.IsArray) list[i] = values[i]; else list.Add(values[i]);
            return list;
        }
        if (existing is IFlatCollection set)
        {
            void Apply(ComponentValue list,bool remove = false)
            {
                foreach (var item in Items(list)) set.Apply(item,remove,(t,v) => Read(t,v));
            }
            void Layer(ComponentValue layer)
            {
                Apply(Field(layer,"removes"),true);
                Apply(Field(layer,"additions"));
            }
            Apply(Field(value,"mainSet"));
            foreach (var layer in Items(Field(value,"prefabLayers"))) Layer(layer);
            if (Flag(value,"usingOnSceneLayer")) Layer(value["onSceneLayer"]);
            return existing;
        }
        if (type == typeof(AnimationCurve)) return ReadCurve(value);
        var obj = existing ?? System.Activator.CreateInstance(type,true);
        Populate(obj,value);
        return obj;
    }
}
internal interface IFlatCollection
{
    void Apply(ComponentValue entry,bool remove,Func<Type,ComponentValue,object> read);
}
