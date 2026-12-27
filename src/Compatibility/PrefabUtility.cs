using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;
using MofuRun;

namespace MofuRun
{
    internal sealed partial class SceneBinding
    {
        internal readonly Dictionary<GameObject,UnityEditor.PrefabUtility.Record> editedPrefabs=new();
    }
}

namespace UnityEditor
{
    public enum PrefabUnpackMode { OutermostRoot,Completely }
    public enum InteractionMode { AutomatedAction,UserAction }
    public sealed class PropertyModification
    {
        public Object target;
        public string propertyPath;
    }
    public enum PrefabAssetType { NotAPrefab,Regular,Model,Variant,MissingAsset }

    // A pass can edit a temporary prefab and create variants during a build.
    // These are scene-local objects. Input prefab files are expanded separately
    // by the Unilacrum bridge and are never edited by this API.
    public static class PrefabUtility
    {
        internal sealed class Record(GameObject source,bool asset,bool editing)
        {
            internal readonly GameObject Source=source;
            internal readonly bool Asset=asset,Editing=editing;
            internal HashSet<(int Component,string Property)> Overrides=new();
            internal readonly List<(int Component,string Property,int From,int To)> Moves=new();
        }
        static Record Find(Object obj)
        {
            if(SceneBinding.Active?.editedPrefabs is not {Count:>0} records || !obj)return null;
            var transform=(obj as Component)?.transform ?? (obj as GameObject)?.transform;
            return transform ? records.GetValueOrDefault(transform.root.gameObject) : null;
        }

        static Component[] Components(GameObject root)=>root.GetComponentsInChildren<Component>(true);
        static int Index(Component c)=>Array.IndexOf(Components(c.transform.root.gameObject),c);
        public static bool IsPartOfAnyPrefab(Object obj)=>Find(obj) is {Editing:false};
        public static bool IsPartOfPrefabAsset(Object obj)=>Find(obj) is {Asset:true};
        public static bool IsPartOfPrefabInstance(Object obj)=>Find(obj) is {Asset:false,Editing:false};
        public static PrefabAssetType GetPrefabAssetType(Object obj)=>Find(obj) is {} r ?
            (r.Asset ? r.Source : Find(r.Source)?.Source) ? PrefabAssetType.Variant : PrefabAssetType.Regular :
            PrefabAssetType.NotAPrefab;
        public static T GetCorrespondingObjectFromSource<T>(T obj) where T:Object
        {
            var source=Find(obj)?.Source;
            if(!source)return null;
            var c=obj as Component ?? (obj as GameObject)?.transform;
            if(!c)return null;
            int index=Index(c);
            var original=Components(source).ElementAtOrDefault(index);
            if(!original || original.GetType()!=c.GetType())return null;
            return obj is GameObject ? original.gameObject as T : original as T;
        }
        public static PropertyModification[] GetPropertyModifications(Object obj)
        {
            if(obj is not Component c || Find(c) is not {} record)return [];
            var source=GetCorrespondingObjectFromSource(c);
            int index=Index(c);
            return record.Overrides.Where(p=>p.Component==index)
                .Select(p=>new PropertyModification{target=source,propertyPath=p.Property}).ToArray();
        }
        public static void RevertPropertyOverride(SerializedProperty property,InteractionMode mode)
        {
            if(property.serializedObject.targetObject is not Component c || Find(c) is not {} record)return;
            var source=GetCorrespondingObjectFromSource(c);
            if(!source)return;
            using var serialized=new SerializedObject(source);
            if(serialized.FindProperty(property.propertyPath) is {} original)
                property.boxedValue=original.boxedValue;
            record.Overrides.Remove((Index(c),property.propertyPath));
        }
        public static bool IsPartOfPrefabThatCanBeAppliedTo(Object obj)=>IsPartOfPrefabAsset(obj);
        public static GameObject SavePrefabAsset(GameObject root)=>IsPartOfPrefabAsset(root) ? root :
            throw new ArgumentException("Expected a temporary prefab asset");
        public static bool HasPrefabInstanceAnyOverrides(GameObject root,bool includeDefaultOverrides)=>
            Find(root) is {Asset:false,Editing:false,Overrides.Count:>0};

        internal static Action CaptureOverrides(Component component)
        {
            if(Find(component) is not {Asset:false,Editing:false} record)return null;
            int index=Index(component);
            var saved=record.Overrides.Where(pair=>pair.Component==index).ToArray();
            return ()=>
            {
                record.Overrides.RemoveWhere(pair=>pair.Component==index);
                record.Overrides.UnionWith(saved);
            };
        }

        public static void RecordPrefabInstancePropertyModifications(Object obj)
        {
            if(obj is not Component component || Find(component) is not {Asset:false,Editing:false} record)return;
            var source=GetCorrespondingObjectFromSource(component);
            if(!source)return;
            // Explicit editor commands can mutate lists without ever
            // creating a SerializedProperty. Compare their serialized leaves
            // and keep the owning field as the copy unit on array changes.
            var original=AssetGraph.Properties(source,true)
                .Where(p=>p.Type!=SerializedPropertyType.Generic)
                .ToDictionary(p=>p.Path,p=>p.Read());
            var modified=new HashSet<string>();
            foreach(var field in AssetGraph.Properties(component,true))
            {
                if(field.Type==SerializedPropertyType.Generic || field.Path=="m_Name")continue;
                var value=field.Read();
                if(value is Object linked && GetCorrespondingObjectFromSource(linked) is {} mapped)value=mapped;
                if(!original.TryGetValue(field.Path,out var prior) || !Equals(prior,value))
                    modified.Add(field.Path.Split('.')[0]);
            }
            int index=Index(component);
            record.Overrides.RemoveWhere(pair=>pair.Component==index);
            foreach(string property in modified)record.Overrides.Add((index,property));
        }

        public static void ApplyPrefabInstance(GameObject root,InteractionMode mode)
        {
            if(Find(root) is not {Asset:false,Editing:false} record || !record.Source || root.transform.parent)
                throw new ArgumentException("Expected a temporary prefab instance root");
            Apply(root,record.Source,record);
            record.Overrides.Clear();
            EditorUtility.SetDirty(record.Source);
        }
        internal static void TrackOverride(Object obj,string property)
        {
            if(obj is Component c && Find(obj) is {Editing:false,Asset:false} r)r.Overrides.Add((Index(c),property));
        }
        internal static void TrackReorder(Object obj,string property,int from,int to)
        {
            if(obj is Component c && Find(obj) is {Editing:true} r)r.Moves.Add((Index(c),property,from,to));
        }

        static GameObject Copy(GameObject root,Record record)
        {
            var copy=Object.Instantiate(root);
            copy.name=root.name;
            SceneBinding.Current.editedPrefabs.Add(copy,record);
            return copy;
        }
        public static GameObject InstantiatePrefab(GameObject prefab)=>Copy(prefab,new(prefab,false,false));
        public static void UnpackPrefabInstance(GameObject root,PrefabUnpackMode unpackMode,InteractionMode interactionMode)
        {
            var records=SceneBinding.Current.editedPrefabs;
            if(!root || !records.TryGetValue(root,out var record) || record.Asset || record.Editing)
                throw new ArgumentException("Expected a temporary prefab instance root");
            records.Remove(root);
            if(unpackMode==PrefabUnpackMode.Completely)
            {
                foreach(var child in root.GetComponentsInChildren<Transform>(true))
                    if(records.GetValueOrDefault(child.gameObject) is {Asset:false,Editing:false})records.Remove(child.gameObject);
            }
            else if(Find(record.Source)?.Source is {} inherited)
                records[root]=new(inherited,false,false);
            EditorUtility.SetDirty(root);
        }

        public static GameObject LoadPrefabContents(string path)
        {
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(!asset)throw new ArgumentException("Missing temporary prefab "+path);
            return Copy(asset,new(asset,false,true));
        }
        public static void UnloadPrefabContents(GameObject obj)
        {
            if(Find(obj) is not {Editing:true})throw new ArgumentException("Expected loaded prefab contents");
            SceneBinding.Current.editedPrefabs.Remove(obj);
            Object.DestroyImmediate(obj);
        }
        public static GameObject SaveAsPrefabAsset(GameObject root,string path)
        {
            var source=Find(root);
            if(source is {Editing:true} && AssetDatabase.GetAssetPath(source.Source)==path)
            {
                Apply(root,source.Source,source);
                return source.Source;
            }
            var record=new Record(source?.Source,true,false);
            if(source!=null)record.Overrides.UnionWith(source.Overrides);
            var asset=Copy(root,record);
            AssetDatabase.CreateAsset(asset,path);
            return asset;
        }

        // A SerializeReference override follows the managed record across a
        // reorder. Inline array overrides remain at the original array index.
        static string Remap(Record edits,int index,string property)
        {
            foreach(var (component,path,from,to) in edits.Moves)
            {
                var prefix=path+".Array.data[";
                if(component!=index || !property.StartsWith(prefix,StringComparison.Ordinal))continue;
                int end=property.IndexOf(']',prefix.Length);
                int row=int.Parse(property.AsSpan(prefix.Length,end-prefix.Length));
                if(row==from)row=to;
                else if(row>from && row<=to)row--;
                else if(row<from && row>=to)row++;
                property=prefix+row+property[end..];
            }
            return property;
        }
        static void Apply(GameObject template,GameObject destination,Record edits)
        {
            var record=Find(destination);
            var before=Components(template);
            var after=Components(destination);
            if(!before.Select(c=>c.GetType()).SequenceEqual(after.Select(c=>c.GetType())))
                throw new NotSupportedException("Changing the structure of a temporary prefab");
            var map=new Dictionary<Object,Object>();
            for(int i=0;i<before.Length;i++)
            {
                map[before[i]]=after[i];
                map[before[i].gameObject]=after[i].gameObject;
            }
            var overrides=record.Overrides.Select(o=>(o.Component,Path:Remap(edits,o.Component,o.Property),
                Value:new SerializedObject(after[o.Component]).FindProperty(o.Property).boxedValue)).ToArray();
            for(int i=0;i<before.Length;i++)if(before[i] is not Transform)AssetGraph.Copy(before[i],after[i],map);
            record.Overrides.Clear();
            foreach(var (component,path,value) in overrides)
            {
                new SerializedObject(after[component]).FindProperty(path).boxedValue=value;
                record.Overrides.Add((component,path));
            }
            foreach(var (obj,link) in SceneBinding.Current.editedPrefabs)
                if(obj && link.Source==destination && !link.Editing)Apply(destination,obj,edits);
        }
    }
}
