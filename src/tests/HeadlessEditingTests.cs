using System;
using MofuRun;
using nadena.dev.modular_avatar.core;
using nadena.dev.modular_avatar.core.armature_lock;
using UnityEditor;
using UnityEngine;
using Unilacrum;

internal static class HeadlessEditingTests
{
    internal static void Verify(Action<bool,string> check)
    {
        var scene=new SceneDocument();
        var root=scene.CreateGameObject("Root");
        root.CreateChild("NewParent");
        root.CreateChild("Child");
        var binding=new SceneBinding(scene);
        try
        {
            binding.Enter();
            var parent=binding.Root.transform.Find("NewParent");
            parent.localRotation=new Quaternion(0,0,1,2);
            check(Mathf.Abs(parent.localRotation.z-.4472136f)<1e-6f && Mathf.Abs(parent.localRotation.w-.8944272f)<1e-6f,
                "Transform normalizes an assigned quaternion");
            parent.localRotation=default;
            check(parent.localRotation==Quaternion.identity,"Transform maps a zero quaternion to identity");
            parent.localScale=new(1,1.1f,1);
            var tilted=new GameObject("Tilted").transform;
            tilted.localRotation=Quaternion.Euler(0,0,45);
            var before=tilted.rotation;
            tilted.SetParent(parent,true);
            check(Mathf.Abs(Quaternion.Dot(tilted.localRotation,tilted.localRotation)-1)<1e-6f &&
                Mathf.Abs(Quaternion.Dot(before,tilted.rotation))>.999999f,"Preserve rotation under mild shear");
            parent.localScale=new(2f,0.5f,1.5f);
            parent.localPosition=new(1f,-2f,3f);
            parent.localRotation=Quaternion.Euler(20,70,-30);
            var child=binding.Root.transform.Find("Child");
            child.localPosition=new(-2.5f,1.25f,1f);
            child.localScale=new(0.5f,1.5f,3f);
            child.localRotation=Quaternion.Euler(-5,35,-13);
            var position=child.position;
            var rotation=child.rotation;
            var scale=child.lossyScale;
            child.SetParent(parent,true);
            check((child.position-position).sqrMagnitude<1e-9f && Mathf.Abs(Quaternion.Dot(rotation,child.rotation))>0.999999f
                && (child.lossyScale-scale).sqrMagnitude<1e-9f,"preserve pose under rotated nonuniform scale");

            var matrix=Matrix4x4.TRS(position,rotation,new Vector3(-2f,3f,1.5f));
            check((Vector3)matrix.GetColumn(3)==position && Mathf.Abs(Quaternion.Dot(rotation,matrix.rotation))>0.999999f,
                "matrix rotation with nonuniform and reflected axes");

            var original=new GameObject("Original").transform;
            var outfit=new GameObject("Outfit").transform;
            original.SetParent(binding.Root.transform,false);
            outfit.SetParent(binding.Root.transform,false);
            var sync=new BidirectionalArmatureLockOperator();
            try
            {
                using var job=sync.RegisterLock(new[] { (original,outfit) });
                outfit.localPosition=Vector3.up;
                outfit.localRotation=rotation;
                job.UpdateNow();
                check(original.localPosition==Vector3.up && original.localRotation==rotation,
                    "sync outfit bone edits to avatar");
                original.localScale=scale;
                job.UpdateNow();
                check(outfit.localScale==scale && outfit.localRotation==rotation && job.IsValid,
                    "sync avatar bone edits to outfit");
            }
            finally { DeferDestroy.DestroyImmediate(sync); }

            var source=original.gameObject.AddComponent<SkinnedMeshRenderer>();
            var proxy=outfit.gameObject.AddComponent<SkinnedMeshRenderer>();
            source.sharedMesh=new Mesh();
            source.bones=[original];
            source.sharedMaterials=[new Material(Shader.Find("Standard"))];
            source.SetBlendShapeWeight(0,25);
            proxy.SetBlendShapeWeight(1,10);
            EditorUtility.CopySerializedIfDifferent(source,proxy);
            var bones=proxy.bones;
            EditorUtility.CopySerializedIfDifferent(source,proxy);
            check(proxy.bones==bones && bones!=source.bones && proxy.sharedMaterials!=source.sharedMaterials &&
                proxy.sharedMesh==source.sharedMesh && proxy.name=="Outfit" && proxy.GetBlendShapeWeight(0)==25 &&
                proxy.GetBlendShapeWeight(1)==0,"copy preview renderer without replacing equal arrays or the proxy identity");
            proxy.bones[0]=outfit;
            proxy.SetBlendShapeWeight(0,80);
            proxy.sharedMaterials[0]=null;
            check(source.bones[0]==original && source.GetBlendShapeWeight(0)==25 && source.sharedMaterials[0],
                "edited preview renderer does not change the original");

            var visibility=SceneVisibilityManager.instance;
            visibility.Hide(parent.gameObject,true);
            check(visibility.IsHidden(child.gameObject) && visibility.IsHidden(parent.gameObject,true),"hide hierarchy");
            visibility.Show(child.gameObject,false);
            check(!visibility.IsHidden(parent.gameObject,true) && visibility.IsHidden(parent.gameObject),"partial hierarchy visibility");
            var a=parent.gameObject.AddComponent<ModularAvatarReactiveMove>();
            var b=child.gameObject.AddComponent<ModularAvatarReactiveMove>();
            b.FixToWorld=true;
            using var edit=new SerializedObject(a,b);
            var field=edit.FindProperty("m_fixToWorld");
            Undo.IncrementCurrentGroup();
            field.boolValue=true;
            var timing=edit.FindProperty("m_transitionTime");
            timing.floatValue=1;
            edit.ApplyModifiedProperties();
            check(!field.hasMultipleDifferentValues && a.FixToWorld,"multiple object edit");
            Undo.PerformUndo();
            check(field.hasMultipleDifferentValues && !a.FixToWorld && b.FixToWorld,"undo multiple object edit");
            Undo.PerformRedo();
            check(!field.hasMultipleDifferentValues && a.FixToWorld,"redo multiple object edit");
            Undo.IncrementCurrentGroup();
            field.boolValue=false;
            edit.ApplyModifiedPropertiesWithoutUndo();
            Undo.PerformUndo();
            check(!a.FixToWorld && !b.FixToWorld,"exclude edit from undo");
            check(timing.floatValue==0 && !timing.hasMultipleDifferentValues,"earlier field remains undoable");
            Undo.PerformRedo();
            check(timing.floatValue==1 && !a.FixToWorld && !b.FixToWorld,"redo keeps unrecorded fields");
            check(new SceneRegistry(binding.Root.transform).GetReference(null,false)==null,"unassigned material has no reference");
            var template=new GameObject("Template");
            var rules=template.AddComponent<ModularAvatarParameters>();
            rules.parameters.Add(new ParameterConfig{nameOrPrefix="Original"});
            var prefab=PrefabUtility.SaveAsPrefabAsset(template,"Assets/Template.prefab");
            var instance=PrefabUtility.InstantiatePrefab(prefab);
            var instanceRules=instance.GetComponent<ModularAvatarParameters>();
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(instanceRules,"Add parameter");
            instanceRules.parameters.Add(new ParameterConfig{nameOrPrefix="Imported"});
            PrefabUtility.RecordPrefabInstancePropertyModifications(instanceRules);
            check(PrefabUtility.HasPrefabInstanceAnyOverrides(instance,false),"track prefab list changes");
            Undo.PerformUndo();
            check(!PrefabUtility.HasPrefabInstanceAnyOverrides(instance,false) && instanceRules.parameters.Count==1,
                "restore prefab overrides on undo");
            Undo.PerformRedo();
            check(PrefabUtility.HasPrefabInstanceAnyOverrides(instance,false) && instanceRules.parameters.Count==2,
                "restore prefab overrides on redo");
            using var serialized=new SerializedObject(instanceRules);
            Undo.IncrementCurrentGroup();
            serialized.FindProperty("parameters").DeleteArrayElementAtIndex(0);
            serialized.ApplyModifiedProperties();
            check(instanceRules.parameters is [{nameOrPrefix:"Imported"}],"delete list entry");
            Undo.PerformUndo();
            check(instanceRules.parameters is [{nameOrPrefix:"Original"},{nameOrPrefix:"Imported"}],"undo serialized list removal");
        }
        finally {binding.Exit();}
    }
}
