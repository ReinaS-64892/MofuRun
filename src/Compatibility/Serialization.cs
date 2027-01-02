using System;
using System.Collections.Generic;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Object=UnityEngine.Object;

namespace UnityEditor
{
    // Headless SerializedObject edits live fields. Nested value types are written
    // back through each parent, matching the behavior of editing a serialized struct.
    public sealed partial class SerializedObject : IDisposable
    {
        public Object[] targetObjects { get; }
        public Object targetObject => targetObjects[0];
        public SerializedObject(params Object[] owners) => targetObjects=owners;
        public void Dispose() {}
        public SerializedProperty FindProperty(string name)
        {
            // The SDK serializes the first sixteen sources inline, followed
            // by an overflow list. Expose both views of our single collection.
            if(targetObject is VRC.Dynamics.VRCConstraintBase constraint && name.StartsWith("Sources.",StringComparison.Ordinal))
            {
                for(int i=0;i<constraint.Sources.Count;i++)
                {
                    string prefix=VRC.SDK3.Avatars.AvatarDynamicsSetup.SourcePath(i);
                    if(name==prefix || name.StartsWith(prefix+".",StringComparison.Ordinal))
                    {
                        name=$"Sources.Array.data[{i}]"+name[prefix.Length..];
                        break;
                    }
                }
            }
            var field=SerializedProperty.Field(this,null,name);
            if(field!=null || !name.Contains('.')) return field;
            var path=name.Split('.');
            field=SerializedProperty.Field(this,null,path[0]);
            for(int i=1;field!=null && i<path.Length;i++)
            {
                if(path[i]!="Array" || i+1>=path.Length)
                {
                    field=field.FindPropertyRelative(path[i]);
                    continue;
                }
                var item=path[++i];
                if(item=="size" && field.isArray)return field.FindPropertyRelative("Array.size");
                if(!field.isArray || !item.StartsWith("data[",StringComparison.Ordinal) || !item.EndsWith(']') ||
                    !int.TryParse(item.AsSpan(5,item.Length-6),out int index) || (uint)index>=field.arraySize)return null;
                field=field.GetArrayElementAtIndex(index);
            }
            return field;
        }
        bool changed;
        Action record;
        HashSet<string> editedPaths;
        internal void BeforeChange(string path)
        {
            if(Undo.HasHistory && !string.IsNullOrEmpty(path))(editedPaths??=new()).Add(path);
            if(changed)return;
            changed=true;
            // Serialized fields are live. Capture before the first write and
            // commit the undo record only when Apply requests it.
            foreach(var obj in targetObjects)record+=Undo.PrepareRecord(obj);
        }
        public bool ApplyModifiedPropertiesWithoutUndo()=>Apply(false);
        public bool ApplyModifiedProperties()=>Apply(true);
        bool Apply(bool undo)
        {
            if(!changed)return false;
            if(undo)record?.Invoke();
            else if(editedPaths!=null)
                foreach(var obj in targetObjects)Undo.PreserveUnrecorded(obj,editedPaths);
            editedPaths?.Clear();
            record=null;
            changed=false;
            foreach(var obj in targetObjects)EditorUtility.SetDirty(obj);
            return true;
        }
        public bool isEditingMultipleObjects=>targetObjects.Length>1;
        public bool UpdateIfRequiredOrScript(){Update();return false;}
        public void Update() {}
    }
    public partial class SerializedProperty
    {
        private SerializedProperty parent;
        private FieldInfo field;
        public SerializedObject serializedObject {get;private set;}
        public string displayName=>name;
        public void ClearArray()=>arraySize=0;
        public string name {get;private set;}
        public string propertyPath => parent==null ? name : parent.propertyPath+"."+name;
        const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        internal static SerializedProperty Field(SerializedObject root,SerializedProperty parent,string key)
        {
            if(parent==null && root.targetObject is Avatar avatar && key=="m_Avatar.m_Human.data.m_Scale")
                return new SerializedProperty
                {
                    serializedObject=root,name=key,propertyType=SerializedPropertyType.Float,
                    read=()=>avatar.HumanScale,
                    write=value=>avatar.HumanScale=(float)value
                };
            if(root.targetObject is Material material)
            {
                if(parent==null && key=="m_CustomRenderQueue")
                    return new SerializedProperty
                    {
                        serializedObject=root,name=key,propertyType=SerializedPropertyType.Integer,
                        read=()=>material.renderQueue,write=value=>material.renderQueue=(int)value
                    };
                if(key=="m_SavedProperties")return new SerializedProperty{serializedObject=root,name=key,read=()=>material};
                if(parent?.name=="m_SavedProperties")return SavedProperties(root,material,parent.name+"."+key);
                if(key.StartsWith("m_SavedProperties."))return SavedProperties(root,material,key);
            }
            if(parent==null && root.targetObject is Transform transform && key is "m_LocalPosition" or "m_LocalScale")
            {
                bool scale=key=="m_LocalScale";
                return new SerializedProperty
                {
                    serializedObject=root,name=key,propertyType=SerializedPropertyType.Vector3,
                    read=()=>scale ? transform.localScale : transform.localPosition,
                    write=value=>{if(scale)transform.localScale=(Vector3)value;else transform.localPosition=(Vector3)value;}
                };
            }
            if (parent?.propertyType == SerializedPropertyType.ManagedReference && parent.boxedValue == null) return null;
            var type=parent?.field?.FieldType ?? parent?.boxedValue?.GetType() ?? root.targetObject.GetType();
            var fieldName=key switch
            {
                "m_Mesh" when typeof(MeshComponent).IsAssignableFrom(type)=>nameof(MeshComponent.Asset),
                "m_StreamingMipmaps"=>nameof(Texture2D.streamingMipmaps),
                "m_UpdateWhenOffscreen" when type==typeof(SkinnedMeshRenderer)=>nameof(SkinnedMeshRenderer.updateWhenOffscreen),
                "m_StreamingMipmapsPriority"=>nameof(Texture2D.streamingMipmapsPriority),
                "m_Enabled"=>nameof(Behaviour.enabled),
                "m_Emitting" when type==typeof(TrailRenderer)=>nameof(TrailRenderer.emitting),
                "m_Time" when type==typeof(TrailRenderer)=>nameof(TrailRenderer.time),
                "m_Autodestruct" when type==typeof(TrailRenderer)=>nameof(TrailRenderer.autodestruct),
                "m_MinVertexDistance" when type==typeof(TrailRenderer)=>nameof(TrailRenderer.minVertexDistance),
                "m_UseWorldSpace" when type==typeof(LineRenderer)=>nameof(LineRenderer.useWorldSpace),
                "m_Loop" when type==typeof(LineRenderer)=>nameof(LineRenderer.loop),
                "m_Mask" when type==typeof(AvatarMask)=>nameof(AvatarMask.body),
                _=>key
            };
            while(type!=null)
            {
                if(type.GetField(fieldName,Flags|BindingFlags.DeclaredOnly) is {} f)
                    return new SerializedProperty{parent=parent,field=f,serializedObject=root,name=key,propertyType=PropertyType(f.FieldType)};
                type=type.BaseType;
            }
            return null;
        }
        internal static SerializedPropertyType PropertyType(Type type)
        {
            if(typeof(Object).IsAssignableFrom(type))return SerializedPropertyType.ObjectReference;
            if(type.IsEnum)return SerializedPropertyType.Enum;
            if(type==typeof(bool))return SerializedPropertyType.Boolean;
            if(type==typeof(float) || type==typeof(double))return SerializedPropertyType.Float;
            if(type==typeof(string))return SerializedPropertyType.String;
            if(type.IsPrimitive)return SerializedPropertyType.Integer;
            if(type==typeof(Vector2))return SerializedPropertyType.Vector2;
            if(type==typeof(Vector3))return SerializedPropertyType.Vector3;
            if(type==typeof(Vector4))return SerializedPropertyType.Vector4;
            if(type==typeof(Quaternion))return SerializedPropertyType.Quaternion;
            if(type==typeof(Color))return SerializedPropertyType.Color;
            if(type==typeof(AnimationCurve))return SerializedPropertyType.AnimationCurve;
            if(type==typeof(Rect))return SerializedPropertyType.Rect;
            if(type==typeof(BoundsInt))return SerializedPropertyType.BoundsInt;
            if(type==typeof(RectInt))return SerializedPropertyType.RectInt;
            if(type==typeof(Vector2Int))return SerializedPropertyType.Vector2Int;
            if(type==typeof(Vector3Int))return SerializedPropertyType.Vector3Int;
            if(type==typeof(Bounds))return SerializedPropertyType.Bounds;
            return SerializedPropertyType.Generic;
        }
        public SerializedProperty FindPropertyRelative(string key)
        {
            if(key=="Array.size" && isArray)return new SerializedProperty
            {
                serializedObject=serializedObject,parent=this,name=key,propertyType=SerializedPropertyType.ArraySize,
                read=()=>arraySize,write=v=>arraySize=(int)v
            };
            if(key.Contains('.'))return serializedObject.FindProperty(propertyPath+"."+key);
            if(properties!=null)
            {
                if(key=="first")return new SerializedProperty {serializedObject=serializedObject,name=key,read=()=>Shader.IDToProperty(properties[index])};
                if(key=="second" && name=="m_SavedProperties.m_TexEnvs")
                    return new SerializedProperty {serializedObject=serializedObject,parent=this,name=key};
                if(key=="second")
                {
                    var source=(Material)serializedObject.targetObject;
                    int id=properties[index];
                    if(name=="m_SavedProperties.m_Floats")
                        return new SerializedProperty {serializedObject=serializedObject,parent=this,name=key,
                            propertyType=SerializedPropertyType.Float,read=()=>source.GetFloat(id),write=v=>source.SetFloat(id,(float)v)};
                    if(name=="m_SavedProperties.m_Colors")
                        return new SerializedProperty {serializedObject=serializedObject,parent=this,name=key,
                            propertyType=SerializedPropertyType.Color,read=()=>source.GetColor(id),write=v=>source.SetColor(id,(Color)v)};
                }
                return null;
            }
            // NDMF VisitAssets walks through each material texture slot when
            // collecting generated assets for serialization.
            if(name=="second" && parent?.name=="m_SavedProperties.m_TexEnvs" && key is "m_Texture" or "m_Scale" or "m_Offset")
            {
                int id=parent.properties[parent.index];
                var material=(Material)serializedObject.targetObject;
                if(key=="m_Scale" || key=="m_Offset")
                    return new SerializedProperty {serializedObject=serializedObject,parent=this,name=key,
                        propertyType=SerializedPropertyType.Vector2,
                        read=()=>key=="m_Scale"?material.GetTextureScale(id):material.GetTextureOffset(id),
                        write=v=>{if(key=="m_Scale")material.SetTextureScale(id,(Vector2)v);else material.SetTextureOffset(id,(Vector2)v);}};
                return new SerializedProperty {serializedObject=serializedObject,parent=this,name=key,
                    propertyType=SerializedPropertyType.ObjectReference,read=()=>material.GetTexture(id),
                    write=v=>material.SetTexture(id,(Texture)v)};
            }
            return Field(serializedObject,this,key);
        }
        Func<object> read;
        List<int> properties;
        Action<int> remove;
        int index;
        public uint contentHash=>unchecked((uint)Animator.StringToHash(stringValue));
        static SerializedProperty SavedProperties(SerializedObject root,Material material,string key)
        {
            var target=new SerializedProperty{serializedObject=root,name=key};
            void Bind<T>(Dictionary<int,T> map)
            {
                // Without a declaration table the source material is opaque.
                // No property can safely be offered for serialized trimming.
                target.properties=material.shader is not {HasDeclarations:true}?[]:map.Keys.Where(k=>key!="m_SavedProperties.m_Colors" ||
                    !Shader.IDToProperty(k).EndsWith("_ST",StringComparison.Ordinal)).ToList();
                target.remove=k=>{if(map.Remove(k))material.Modified=true;};
            }
            switch(key)
            {
                case "m_SavedProperties.m_Floats": Bind(material.scalars); break;
                case "m_SavedProperties.m_Colors": Bind(material.vectors); break;
                case "m_SavedProperties.m_TexEnvs": Bind(material.textures); break;
                default: return null;
            }
            return target;
        }
        public bool isArray=>properties!=null || boxedValue is IList;
        public int arraySize
        {
            get=>properties?.Count ?? ((IList)boxedValue).Count;
            set
            {
                serializedObject.BeforeChange(propertyPath);
                if(properties==null && boxedValue is IList list)
                {
                    int oldCount = list.Count;
                    var resized=Resize(list,value);
                    if (IsManagedList) for (int i = oldCount; i < value; i++) resized[i] = null;
                    if (oldCount != value) PrefabUtility.TrackOverride(serializedObject.targetObject, propertyPath + ".Array.size");
                    if(!ReferenceEquals(resized,list))boxedValue=resized;
                    return;
                }
                if(value<0 || value>arraySize) throw new ArgumentOutOfRangeException();
                while(properties.Count>value) DeleteArrayElementAtIndex(properties.Count-1);
            }
        }
        internal static IList Resize(IList list,int count)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            var item=list.GetType().GetElementType() ?? list.GetType().GenericTypeArguments[0];
            if(list is Array array)
            {
                var updated=Array.CreateInstance(item,count);
                Array.Copy(array,updated,Math.Min(count,array.Length));
                list=updated;
                if(array.Length>=count)return list;
                for(int i=array.Length;i<count;i++)list[i]=NewElement();
            }
            else
            {
                while(list.Count>count)list.RemoveAt(list.Count-1);
                while(list.Count<count)list.Add(NewElement());
            }
            return list;
            object NewElement()=>item==typeof(string) ? "" :
                typeof(Object).IsAssignableFrom(item) || item.IsAbstract ? null : Activator.CreateInstance(item,true);
        }
        public SerializedProperty GetArrayElementAtIndex(int i)
        {
            if(properties==null && boxedValue is IList list)
                return new()
                {
                    serializedObject = serializedObject,
                    name = propertyPath + ".Array.data[" + i + "]",
                    propertyType = IsManagedList ? SerializedPropertyType.ManagedReference : PropertyType(list.GetType().GetElementType() ?? list.GetType().GenericTypeArguments.FirstOrDefault() ?? typeof(object)),
                    read = () => ((IList)boxedValue)[i],
                    write = v => ((IList)boxedValue)[i] = v
                };
            var copy=(SerializedProperty)MemberwiseClone();
            copy.index=i;
            return copy;
        }
        public bool NextVisible(bool enterChildren)=>properties!=null ? ++index<arraySize : Next(enterChildren);
        public void DeleteCommand()
        {
            if(properties==null)throw new NotSupportedException("Expected a saved material property");
            DeleteArrayElementAtIndex(index);
        }
        public bool MoveArrayElement(int from,int to)
        {
            if((uint)from>=arraySize || (uint)to>=arraySize)return false;
            serializedObject.BeforeChange(propertyPath);
            IList entries=properties ?? (IList)boxedValue;
            object item=entries[from];
            int step=Math.Sign(to-from);
            for(int i=from;i!=to;i+=step)entries[i]=entries[i+step];
            entries[to]=item;
            if (IsManagedList)
                PrefabUtility.TrackReorder(serializedObject.targetObject,propertyPath,from,to);
            return true;
        }
        public void DeleteArrayElementAtIndex(int i)
        {
            if((uint)i>=arraySize)throw new ArgumentOutOfRangeException(nameof(i));
            serializedObject.BeforeChange(propertyPath);
            if(properties==null && boxedValue is IList list)
            {
                if(list is Array array)
                {
                    var next=Array.CreateInstance(array.GetType().GetElementType(),array.Length-1);
                    Array.Copy(array,next,i);
                    Array.Copy(array,i+1,next,i,array.Length-i-1);
                    boxedValue=next;
                }
                else list.RemoveAt(i);
                foreach (var target in serializedObject.targetObjects) PrefabUtility.TrackDelete(target, propertyPath, i, IsManagedList);
                return;
            }
            remove(properties[i]);
            properties.RemoveAt(i);
        }
        object Get(Object root)=>read!=null ? read() : field.GetValue(parent==null ? root : parent.Get(root));
        internal void Set(Object root,object value)
        {
            if(write!=null){write(value);return;}
            var owner=parent==null ? root : parent.Get(root);
            if(owner==null && parent?.field is {} container && !container.FieldType.IsAbstract &&
                !typeof(Object).IsAssignableFrom(container.FieldType) && !container.IsDefined(typeof(SerializeReference)))
            {
                // Growing an array of structs leaves inline serializable
                // records (e.g. AvatarObjectReference) uninitialized in CLR.
                owner=Activator.CreateInstance(container.FieldType,true);
                parent.Set(root,owner);
            }
            if(field.FieldType.IsEnum && value is int index) value=Enum.ToObject(field.FieldType,index);
            field.SetValue(owner,value);
            if(parent!=null && owner.GetType().IsValueType) parent.Set(root,owner);
        }
        public object boxedValue
        {
            get=>read!=null ? read() : Get(serializedObject.targetObject);
            set
            {
                serializedObject.BeforeChange(propertyPath);
                if(write!=null)write(value);
                else foreach(var root in serializedObject.targetObjects)Set(root,value);
                foreach(var root in serializedObject.targetObjects)PrefabUtility.TrackOverride(root,propertyPath);
            }
        }
        static bool SameValue(object a,object b)
        {
            if(a is not IList left || b is not IList right)return Equals(a,b);
            if(left.Count!=right.Count)return false;
            for(int i=0;i<left.Count;i++)
                if(!SameValue(left[i],right[i]))return false;
            return true;
        }
        public bool hasMultipleDifferentValues => serializedObject.targetObjects.Skip(1).Any(o=>!SameValue(Get(o),boxedValue));
        public Object objectReferenceValue {get=>(Object)boxedValue;set=>boxedValue=value;}
        public bool boolValue {get=>(bool)boxedValue;set=>boxedValue=value;}
        public int intValue {get=>Convert.ToInt32(boxedValue);set=>boxedValue=value;}
        public long longValue {get=>Convert.ToInt64(boxedValue);set=>boxedValue=value;}
        public string[] enumNames=>Enum.GetNames(boxedValue.GetType());
        public int enumValueIndex
        {
            get=>Array.IndexOf(Enum.GetValues(boxedValue.GetType()),boxedValue);
            set=>boxedValue=Enum.GetValues(boxedValue.GetType()).GetValue(value);
        }
        public string[] enumDisplayNames=>enumNames;
        public bool isExpanded;
        public float floatValue {get=>(float)boxedValue;set=>boxedValue=value;}
        public Color colorValue {get=>(Color)boxedValue;set=>boxedValue=value;}
        public Vector2 vector2Value {get=>(Vector2)boxedValue;set=>boxedValue=value;}
        public Vector4 vector4Value {get=>(Vector4)boxedValue;set=>boxedValue=value;}
        public Bounds boundsValue {get=>(Bounds)boxedValue;set=>boxedValue=value;}
        public Quaternion quaternionValue {get=>(Quaternion)boxedValue;set=>boxedValue=value;}
        public Rect rectValue {get=>(Rect)boxedValue;set=>boxedValue=value;}
        public Vector2Int vector2IntValue {get=>(Vector2Int)boxedValue;set=>boxedValue=value;}
        public Vector3Int vector3IntValue {get=>(Vector3Int)boxedValue;set=>boxedValue=value;}
        public BoundsInt boundsIntValue {get=>(BoundsInt)boxedValue;set=>boxedValue=value;}
        public RectInt rectIntValue {get=>(RectInt)boxedValue;set=>boxedValue=value;}
        public int fixedBufferSize=>throw new NotSupportedException("Serialized fixed buffer");
        public Vector3 vector3Value {get=>(Vector3)boxedValue;set=>boxedValue=value;}
        public string stringValue {get=>(string)boxedValue ?? "";set=>boxedValue=value;}
        public AnimationCurve animationCurveValue
        {
            get=>boxedValue is AnimationCurve c ? new AnimationCurve((Keyframe[])c.keys.Clone()){Data=c.Data} : new();
            set=>boxedValue=value;
        }
        public Object exposedReferenceValue {get=>objectReferenceValue;set=>objectReferenceValue=value;}
    }
}
namespace UnityEngine
{
    public record struct Vector3Int(int x,int y,int z)
    {
        public static Vector3Int left=>new(-1,0,0);
        public static Vector3Int right=>new(1,0,0);
        public static Vector3Int down=>new(0,-1,0);
        public static Vector3Int up=>new(0,1,0);
        public static Vector3Int back=>new(0,0,-1);
        public static Vector3Int forward=>new(0,0,1);
        public static Vector3Int operator -(Vector3Int a,Vector3Int b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3Int operator +(Vector3Int a,Vector3Int b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
    }
    public record struct BoundsInt(Vector3Int position,Vector3Int size);
    public record struct RectInt(int x,int y,int width,int height)
    {
        public int xMin=>Math.Min(x,x+width); public int xMax=>Math.Max(x,x+width);
        public int yMin=>Math.Min(y,y+height); public int yMax=>Math.Max(y,y+height);
    }
}
