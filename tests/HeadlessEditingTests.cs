using System;
using MofuRun;
using nadena.dev.modular_avatar.core;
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
            edit.ApplyModifiedProperties();
            check(!field.hasMultipleDifferentValues && a.FixToWorld,"multiple object edit");
            Undo.PerformUndo();
            check(field.hasMultipleDifferentValues && !a.FixToWorld && b.FixToWorld,"undo multiple object edit");
            Undo.IncrementCurrentGroup();
            field.boolValue=false;
            edit.ApplyModifiedPropertiesWithoutUndo();
            Undo.PerformUndo();
            check(!a.FixToWorld && !b.FixToWorld,"exclude edit from undo");
            check(new SceneRegistry(binding.Root.transform).GetReference(null,false)==null,"unassigned material has no reference");
        }
        finally {binding.Exit();}
    }
}
