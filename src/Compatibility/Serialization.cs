using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Object=UnityEngine.Object;

namespace UnityEditor
{
    // Headless SerializedObject edits live fields. Nested value types are written
    // back through each parent, matching the behavior of editing a serialized struct.
    public sealed class SerializedObject : IDisposable
    {
        public Object[] targetObjects { get; }
        public Object targetObject => targetObjects[0];
        public SerializedObject(params Object[] owners) => targetObjects=owners;
        public void Dispose() {}
        public SerializedProperty FindProperty(string name) => SerializedProperty.Field(this,null,name);
        public bool ApplyModifiedPropertiesWithoutUndo() => true;
        public bool ApplyModifiedProperties() => true;
        public void Update() {}
    }
    public partial class SerializedProperty
    {
        private SerializedProperty parent;
        private FieldInfo field;
        public SerializedObject serializedObject {get;private set;}
        public string name {get;private set;}
        public string propertyPath => parent==null ? name : parent.propertyPath+"."+name;
        const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        internal static SerializedProperty Field(SerializedObject root,SerializedProperty parent,string key)
        {
            var type=parent?.field.FieldType ?? root.targetObject.GetType();
            var fieldName=key switch
            {
                "m_Mesh" when typeof(MeshComponent).IsAssignableFrom(type)=>nameof(MeshComponent.Asset),
                "m_StreamingMipmaps"=>nameof(Texture2D.streamingMipmaps),
                "m_StreamingMipmapsPriority"=>nameof(Texture2D.streamingMipmapsPriority),
                "m_Enabled"=>nameof(Behaviour.enabled),
                _=>key
            };
            while(type!=null)
            {
                if(type.GetField(fieldName,Flags|BindingFlags.DeclaredOnly) is {} f)
                    return new SerializedProperty{parent=parent,field=f,serializedObject=root,name=key};
                type=type.BaseType;
            }
            return null;
        }
        public SerializedProperty FindPropertyRelative(string key)=>Field(serializedObject,this,key);
        object Get(Object root)=>field.GetValue(parent==null ? root : parent.Get(root));
        void Set(Object root,object value)
        {
            var owner=parent==null ? root : parent.Get(root);
            if(field.FieldType.IsEnum && value is int index) value=Enum.ToObject(field.FieldType,index);
            field.SetValue(owner,value);
            if(parent!=null && owner.GetType().IsValueType) parent.Set(root,owner);
        }
        public object boxedValue
        {
            get=>Get(serializedObject.targetObject);
            set { foreach(var root in serializedObject.targetObjects) Set(root,value); }
        }
        public bool hasMultipleDifferentValues => serializedObject.targetObjects.Skip(1).Any(o=>!Equals(Get(o),boxedValue));
        public Object objectReferenceValue {get=>(Object)boxedValue;set=>boxedValue=value;}
        public bool boolValue {get=>(bool)boxedValue;set=>boxedValue=value;}
        public int intValue {get=>Convert.ToInt32(boxedValue);set=>boxedValue=value;}
        public int enumValueIndex {get=>intValue;set=>intValue=value;}
        public float floatValue {get=>(float)boxedValue;set=>boxedValue=value;}
        public Vector3 vector3Value {get=>(Vector3)boxedValue;set=>boxedValue=value;}
        public string stringValue {get=>(string)boxedValue ?? "";set=>boxedValue=value;}
        public AnimationCurve animationCurveValue
        {
            get=>boxedValue is AnimationCurve c ? new AnimationCurve((Keyframe[])c.keys.Clone()){Data=c.Data} : new();
            set=>boxedValue=value;
        }
        public void CopyDataFrom(SerializedProperty property) => boxedValue=property.boxedValue;
    }
}
namespace Anatawa12.AvatarOptimizer.PrefabSafeSet
{
    internal sealed class PSSEditorUtil<T>
    {
        public IEnumerable<T> Values {get;private set;}
        internal static PSSEditorUtil<T> Create(UnityEditor.SerializedProperty property,
            Func<UnityEditor.SerializedProperty,T> getter,Action<UnityEditor.SerializedProperty,T> setter)=>
            new() {Values=((PrefabSafeSet<T>)property.boxedValue).GetAsList()};
    }
}
