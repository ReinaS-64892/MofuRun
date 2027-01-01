using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEditor.Animations;
using Object=UnityEngine.Object;

namespace UnityEditor
{
    public enum SerializedPropertyType
    {
        Generic=-1,Integer,Boolean,Float,String,Color,ObjectReference,LayerMask,Enum,Vector2,Vector3,Vector4,Rect,ArraySize,Character,
        AnimationCurve,Bounds,Gradient,Quaternion,ExposedReference,FixedBufferSize,Vector2Int,Vector3Int,RectInt,BoundsInt,ManagedReference
    }

    // Only fields belonging to the in-process compatibility model are traversed.
    internal static class AssetGraph
    {
        static readonly Dictionary<Type,FieldInfo[]> fields=new();
        internal static FieldInfo[] Fields(Type type)
        {
            if(fields.TryGetValue(type,out var result)) return result;
            var all=new List<FieldInfo>();
            for(var t=type;t!=null && t!=typeof(Object) && t!=typeof(Component);t=t.BaseType)
                foreach(var f in t.GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly))
                    if(!f.IsDefined(typeof(NonSerializedAttribute)) &&
                        (f.IsPublic || f.IsDefined(typeof(SerializeField)) || f.IsDefined(typeof(SerializeReference)) ||
                         t.Namespace=="UnityEditor.Animations" || t==typeof(AnimationClip) || t==typeof(AnimatorOverrideController)))
                        all.Add(f);
            return fields[type]=all.ToArray();
        }

        public static void Copy(Object from,Object to,IReadOnlyDictionary<Object,Object> replacements=null, string property=null)
        {
            var seen=new Dictionary<object,object>(ReferenceEqualityComparer.Instance);
            object Clone(object value)
            {
                if(value is Object fromObject && replacements!=null && replacements.TryGetValue(fromObject,out var target))return target;
                if(value==null || value is Object or string or Type or Delegate) return value;
                var type=value.GetType();
                if(type.IsEnum || type.IsPrimitive || value is EditorCurveBinding || value is decimal) return value;
                if(value is AnimationCurve curve) return curve.Copy();
                if(seen.TryGetValue(value,out var old)) return old;
                if(value is Dictionary<EditorCurveBinding,AnimationCurve> curves)
                {
                    var output=new Dictionary<EditorCurveBinding,AnimationCurve>(curves.Count,curves.Comparer);
                    seen.Add(curves,output);
                    foreach(var (binding,sourceCurve) in curves)output.Add(binding,sourceCurve.Copy());
                    return output;
                }
                if(value is Array array)
                {
                    var output=(Array)array.Clone();
                    seen.Add(array,output);
                    for(int i=0;i<array.Length;i++) output.SetValue(Clone(array.GetValue(i)),i);
                    return output;
                }
                if(value is IList list)
                {
                    var output=(IList)Activator.CreateInstance(type);
                    seen.Add(value,output);
                    foreach(var item in list) output.Add(Clone(item));
                    return output;
                }
                if(value is IDictionary map)
                {
                    var output=(IDictionary)Activator.CreateInstance(type);
                    seen.Add(value,output);
                    foreach(DictionaryEntry item in map) output.Add(item.Key,Clone(item.Value));
                    return output;
                }
                // Serializable structs such as BlendshapeBinding can contain
                // nested classes whose object references also need remapping.
                var obj=type.IsValueType ? System.Runtime.CompilerServices.RuntimeHelpers.GetObjectValue(value) :
                    System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
                seen.Add(value,obj);
                foreach (var f in Fields(type)) CopyField(f, value, obj);
                return obj;
            }
            if(from.GetType()!=to.GetType()) throw new ArgumentException("Mismatched serialized asset types");
            if (property != null)
            {
                // AnimatorCombiner copies one top-level property at a time.
                // Curves and object-reference keyframe arrays need separate storage.
                if (property == "m_Name") to.name = from.name;
                else if (Fields(from.GetType()).FirstOrDefault(f => Key(f) == property) is { } field)
                    CopyField(field, from, to);
                else if (property.Contains('.'))
                {
                    // VQT walks into BlendTree child arrays, including Array.size
                    // and the fields of individual ChildMotion structs.
                    using var source = new SerializedObject(from);
                    using var destination = new SerializedObject(to);
                    var input = source.FindProperty(property);
                    var output = destination.FindProperty(property);
                    if (input==null || output==null)
                        throw new NotSupportedException("Unsupported serialized property " + property);
                    output.boxedValue = Clone(input.boxedValue);
                }
                else throw new NotSupportedException("Unsupported serialized property " + property);
                return;
            }
            // Component.name is an alias for the owner, not serialized component data.
            if (from is not Component) to.name=from.name;
            to.Origin=from.Origin;
            to.hideFlags=from.hideFlags;
            foreach (var field in Fields(from.GetType())) CopyField(field, from, to);
            void CopyField(FieldInfo field, object source, object destination)
            {
                var original = field.GetValue(source);
                field.SetValue(destination, Clone(original));
                if (field.IsDefined(typeof(SerializeReference)))
                    UnityEngine.Serialization.ManagedReferenceUtility.CopyIds(original, seen);
            }
        }

        static string Key(FieldInfo field) =>
            field.Name.StartsWith('<') ? field.Name[1..field.Name.IndexOf('>')] : field.Name;

        internal record Link(string Path,Func<object> Read,Action<object> Write,
            SerializedPropertyType Type=SerializedPropertyType.ObjectReference,int Depth=0);
        internal static IEnumerable<Link> References(Object target)=>Properties(target,false);

        // Animator processors also inspect scalar properties and array lengths.
        // Keep geometry buffers and caches out of the object reference walk.
        internal static IEnumerable<Link> Properties(Object target,bool detailed,SerializedProperty subtree=null)
        {
            var seen=new HashSet<object>(ReferenceEqualityComparer.Instance);
            IEnumerable<Link> Walk(Link link,Type type,int depth=0)
            {
                var value=link.Read();
                bool root=depth==0;
                if(value is Type or Delegate)yield break;
                if(!root && detailed)
                {
                    var kind=SerializedProperty.PropertyType(value?.GetType()??type);
                    yield return link with {Type=kind,Depth=depth};
                    if(kind!=SerializedPropertyType.Generic)yield break;
                }
                if(value==null || value is string or AnimationCurve || type.IsPrimitive || type.IsEnum)yield break;
                if(!root && value is Object)
                {
                    yield return link;
                    yield break;
                }
                if(!value.GetType().IsValueType && !seen.Add(value)) yield break;
                if(value is IList list)
                {
                    var itemType=value.GetType().GetElementType() ?? value.GetType().GenericTypeArguments.FirstOrDefault();
                    if(detailed)
                    {
                        void Resize(object size)
                        {
                            var resized=SerializedProperty.Resize(list,(int)size);
                            if(!ReferenceEquals(list,resized))link.Write(list=resized);
                        }
                        yield return new(link.Path+".Array.size",()=>list.Count,Resize,SerializedPropertyType.ArraySize,depth+1);
                    }
                    else if(itemType?.IsPrimitive==true || itemType==typeof(string))yield break;
                    for(int i=0;i<list.Count;i++)
                    {
                        int j=i;
                        foreach(var child in Walk(new(link.Path+".Array.data["+j+"]",()=>list[j],v=>list[j]=v),itemType??typeof(object),depth+1)) yield return child;
                    }
                }
                else if(value is IDictionary dictionary)
                {
                    foreach(var key in dictionary.Keys.Cast<object>().ToArray())
                        foreach(var child in Walk(new(link.Path,()=>dictionary[key],v=>dictionary[key]=v),typeof(object),depth+1)) yield return child;
                }
                else
                {
                    if(root && detailed)
                        yield return new("m_Name",()=>target.name,v=>target.name=(string)v,SerializedPropertyType.String,1);
                    // Asset processors such as lilAnythingReplacer follow
                    // material texture references via SerializedObject.
                    if(root && value is Material material)
                        foreach(var id in material.textures.Keys.ToArray())
                            yield return new($"m_SavedProperties.m_TexEnvs.{Shader.IDToProperty(id)}.m_Texture",
                                ()=>material.GetTexture(id),v=>material.SetTexture(id,(Texture)v),Depth:1);
                    foreach(var f in Fields(value.GetType()))
                    {
                        if(!detailed && (f.FieldType.IsPrimitive || f.FieldType.IsEnum || f.FieldType==typeof(string)))continue;
                        void Write(object obj)
                        {
                            var parent=link.Read();
                            f.SetValue(parent,obj);
                            if(parent.GetType().IsValueType) link.Write(parent);
                        }
                        string key=Key(f);
                        var field=new Link(root ? key : link.Path+"."+key,()=>f.GetValue(link.Read()),Write);
                        foreach(var child in Walk(field,f.FieldType,depth+1))yield return child;
                    }
                }
            }
            if(subtree!=null)
            {
                var start=new Link(subtree.propertyPath,()=>subtree.boxedValue,v=>subtree.boxedValue=v);
                return Walk(start,subtree.boxedValue?.GetType()??typeof(object),1).Skip(1);
            }
            return Walk(new("",()=>target,null),target.GetType());
        }
    }

    public static partial class EditorUtility
    {
        public static void CopySerialized(Object from,Object to)
        {
            if (from == to) return;
            AssetGraph.Copy(from,to);
            if (from is ParticleSystem source && to is ParticleSystem target)
                MofuRun.EditorContext.Active?.CopyParticleSettings(source,target);
        }

        public static void CopySerializedIfDifferent(Object from,Object to)
        {
            if(from==to)return;
            if(from.GetType()!=to.GetType())throw new ArgumentException("Mismatched serialized asset types");
            if(from is not Renderer source || to is not Renderer target)
            {
                CopySerialized(from,to);
                return;
            }

            // NDMF updates preview renderers every frame. Preserve the proxy
            // object's identity, name and temporary flags, and share only
            // asset references. Arrays are owned by the receiving component.
            foreach(var field in AssetGraph.Fields(source.GetType()))
            {
                var value=field.GetValue(source);
                var current=field.GetValue(target);
                if(value is Array array)
                {
                    if(!ReferenceEquals(array,current) && current is Array previous &&
                        StructuralComparisons.StructuralEqualityComparer.Equals(array,previous))continue;
                    value=array.Clone();
                }
                if(!Equals(value,current))field.SetValue(target,value);
            }
            target.enabled=source.enabled;
            target.sharedMesh=source.sharedMesh;
            if(source is SkinnedMeshRenderer skin)((SkinnedMeshRenderer)target).CopyWeightsFrom(skin);
        }
    }
    public sealed partial class SerializedObject
    {
        public SerializedProperty GetIterator()=>SerializedProperty.Iterator(this);
        public void CopyFromSerializedProperty(SerializedProperty property)
        {
            var path = property.propertyPath;
            BeforeChange(path);
            foreach (var target in targetObjects)
                AssetGraph.Copy(property.serializedObject.targetObject, target, property: path);
        }
    }
    public partial class SerializedProperty
    {
        Action<object> write;
        IEnumerator<AssetGraph.Link> iterator;
        public SerializedPropertyType propertyType {get;private set;}=SerializedPropertyType.Generic;
        internal static SerializedProperty Iterator(SerializedObject obj)=>new()
        {
            serializedObject=obj,name="",iterator=AssetGraph.Properties(obj.targetObject,
                obj.targetObject is AnimationClip or AnimatorController or AnimatorState or AnimatorStateMachine or
                    AnimatorTransitionBase or BlendTree or AvatarMask or StateMachineBehaviour).GetEnumerator()
        };
        public int depth {get;private set;}=-1;
        string subtreePath;
        bool atEnd;
        // A field cursor is scoped to the selected subtree. Copies must
        // advance independently while writes still reach the same object.
        public SerializedProperty Copy()
        {
            var copy=(SerializedProperty)MemberwiseClone();
            copy.iterator=null;
            return copy;
        }
        public SerializedProperty GetEndProperty(bool includeInvisible=false)=>new()
        {
            serializedObject=serializedObject,subtreePath=propertyPath,atEnd=true
        };
        public static bool EqualContents(SerializedProperty a,SerializedProperty b)=>
            ReferenceEquals(a,b) || a!=null && b!=null && a.serializedObject==b.serializedObject &&
            (a.atEnd || b.atEnd ? a.atEnd && b.atEnd && a.subtreePath==b.subtreePath : a.propertyPath==b.propertyPath);
        public bool Next(bool enterChildren)
        {
            if(atEnd)return false;
            if(iterator==null)
            {
                subtreePath=propertyPath;
                depth=1;
                iterator=AssetGraph.Properties(serializedObject.targetObject,true,Copy()).GetEnumerator();
                parent=null;
                field=null;
            }
            do
            {
                if(!iterator.MoveNext())
                {
                    atEnd=true;
                    iterator.Dispose();
                    return false;
                }
            }while(!enterChildren && depth>=0 && iterator.Current.Depth>depth);
            var link=iterator.Current;
            depth=link.Depth;
            propertyType=link.Type;
            name=link.Path;
            read=link.Read;
            write=link.Write;
            return true;
        }
    }
}

namespace UnityEngine
{
    public partial class Object
    {
        public static T Instantiate<T>(T source) where T:Object
        {
            if(source is Mesh m) return (T)(Object)m.Copy();
            if(source is Material mat) return (T)(Object)new Material(mat);
            if(!source)throw new ArgumentNullException(nameof(source));
            if(source is GameObject or Component)return (T)CloneHierarchy(source);
            T result=(T)Activator.CreateInstance(source.GetType(),true);
            UnityEditor.EditorUtility.CopySerialized(source,result);
            return result;
        }
    }
}
