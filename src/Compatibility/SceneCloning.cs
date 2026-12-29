using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;

namespace UnityEngine;

public partial class Object
{
    // Instantiate the whole subtree before copying fields so references to
    // siblings, descendants and other components resolve to the new instances.
    static Object CloneHierarchy(Object source)
    {
        var root=source is Component c?c.gameObject:(GameObject)source;
        var copies=new Dictionary<Object,Object>();
        foreach(var transform in root.GetComponentsInChildren<Transform>(true))
        {
            var before=transform.gameObject;
            var after=new GameObject(before.name);
            copies[before]=after;
            copies[transform]=after.transform;
            after.SetActive(before.activeSelf);
            after.Node.Tag=before.Node.Tag;
            after.Node.Layer=before.Node.Layer;
            after.Node.StaticFlags=before.Node.StaticFlags;
            if(before!=root)after.transform.SetParent((Transform)copies[transform.parent],false);
            after.transform.localPosition=transform.localPosition;
            after.transform.localRotation=transform.localRotation;
            after.transform.localScale=transform.localScale;
            foreach(var component in before.GetComponents<Component>())
                if(component is not Transform)copies[component]=after.AddComponent(component.GetType());
        }
        foreach(var (before,after) in copies)
        {
            if(before is not Component || before is Transform)continue;
            AssetGraph.Copy(before,after,copies);
            if(after is Animations.Constraint constraint)constraint.CaptureClonePose();
            if(before is MeshComponent mesh)((MeshComponent)after).sharedMesh=mesh.sharedMesh;
            if(before is Renderer renderer)((Renderer)after).enabled=renderer.enabled;
            if(before is SkinnedMeshRenderer skin && skin.sharedMesh)
                for(int i=0;i<skin.sharedMesh.blendShapeCount;i++)
                    ((SkinnedMeshRenderer)after).SetBlendShapeWeight(i,skin.GetBlendShapeWeight(i));
            if(before is Animator animator)
            {
                var clone=(Animator)after;
                clone.gameObject.Node.HumanoidAvatar=animator.gameObject.Node.HumanoidAvatar;
                clone.gameObject.Node.GenericAvatar=animator.gameObject.Node.GenericAvatar;
                clone.avatar=animator.avatar;
            }
        }
        copies[root].name=root.name+"(Clone)";
        return copies[source];
    }
}
