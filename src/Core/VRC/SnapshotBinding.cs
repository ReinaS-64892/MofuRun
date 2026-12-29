using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEngine;
using UnityEngine.Animations;
using Unilacrum;
using VRC.Dynamics;
using Object = UnityEngine.Object;
using F = Unilacrum.SnapshotField;
using V = Unilacrum.ComponentValue;

namespace MofuRun
{
    internal sealed partial class SceneBinding
    {
        readonly Dictionary<string,Component> snapshotTargets = new();
        readonly Dictionary<Component,ObjectSnapshot> snapshots = new();
        readonly List<Action> saveSdkChanges = new();

        void BindSnapshots()
        {
            NormalizeLegacyPlayback();
            foreach (var go in Objects.Values)
            foreach (var snapshot in go.Node.Snapshots.Values)
            {
                // The root Animator and renderer settings use dedicated
                // snapshots. Only standalone component keys add new instances.
                var type=BuiltinComponents.SnapshotType(snapshot.TypeName);
                if(type==null && snapshot.Key.StartsWith("AvatarComponent.",StringComparison.Ordinal))
                    type=snapshot.TypeName switch
                    {
                        "MeshRenderer"=>typeof(MeshRenderer),
                        "SkinnedMeshRenderer"=>typeof(SkinnedMeshRenderer),
                        "Animator"=>typeof(Animator),
                        _=>null
                    };
                if(type==null)continue;
                var component=go.AddComponent(type);
                snapshots.Add(component,snapshot);
                snapshotTargets.Add(snapshot.Key,component);
            }
            ReadAnchors();
            ReadPlayback();
            foreach (var (component,snapshot) in snapshots)
                Bind(component,V.Mapping(snapshot.Fields.Select(f => (f.Name,SnapshotValue(f))).ToArray()));
        }

        static V SnapshotValue(F field)
        {
            if (field.IsReference) return V.Mapping(("$snapshot",V.Text((string)field.Value)));
            if (field.IsArray) return V.Sequence(field.Children.Select(SnapshotValue).ToArray());
            if (field.Value!=null) return V.Text(Convert.ToString(field.Value,Invariant));
            return V.Mapping(field.Children.Select(f => (f.Name,SnapshotValue(f))).ToArray());
        }

        internal Object SnapshotTarget(string key,Type type)
        {
            if (key.Length==0) return null;
            if(type==typeof(Transform) && anchors.TryGetValue(key,out var anchor))return anchor;
            if(playbackAssets.TryGetValue(key,out var assetRef) && type.IsInstanceOfType(assetRef)) return assetRef;
            if(typeof(Texture).IsAssignableFrom(type) && Scene.Textures.ContainsKey(key)) return TextureAsset(key);
            if(type==typeof(Material) && Materials.TryGetValue(key,out var material))return material;
            if (Objects.TryGetValue(key,out var go))
            {
                if (type==typeof(GameObject)) return go;
                if (go.GetComponents(type).FirstOrDefault() is {} target) return target;
            }
            if (snapshotTargets.TryGetValue(key,out var component) && type.IsInstanceOfType(component)) return component;
            if (type==typeof(RuntimeAnimatorController) && !key.StartsWith("AvatarController.",StringComparison.Ordinal))
            {
                var asset = (type,key,"snapshot");
                if (!Assets.ContainsKey(asset)) Assets[asset]=new UnityEditor.Animations.AnimatorController { name=key };
                return Assets[asset];
            }
            throw new InvalidDataException($"Missing snapshot {type.Name} '{key}'");
        }

        void TrackSdkFields(Component c)
        {
            // Only write changed fields. Keep unknown SDK-version fields and script IDs intact.
            void Watch<T>(string field,Func<T> current,Func<T,V> asValue,Func<T,F> asField)
            {
                var before=current();
                saveSdkChanges.Add(() =>
                {
                    if (!c) return;
                    var after=current();
                    if (System.Collections.StructuralComparisons.StructuralEqualityComparer.Equals(before,after)) return;
                    if (c.Source!=null) c.Source.SetField(field,asValue(after));
                    else
                    {
                        var fields=snapshots[c].Data.Fields;
                        var replacement=asField(after).Data;
                        for(int i=0;i<fields.Count;i++)
                            if(fields[i].Name==field) {fields[i]=replacement; return;}
                        fields.Add(replacement);
                    }
                });
            }
            V LocalPointer(Component item)
            {
                if(snapshots.TryGetValue(item,out var data))return V.Mapping(("$snapshot",V.Text(data.Key)));
                if (item is Transform t && t.gameObject.Node.UnityIds() is {} ids) return V.Reference(ids.Transform);
                return item.Source?.Reference ?? throw new InvalidDataException($"No local identity for {item.name}");
            }
            void References<T>(string name,string type,Func<IEnumerable<T>> read) where T:Component
            {
                var targetType="PPtr<$"+type+">";
                Watch(name,()=>read().Select(item=>Replacement(item)).OfType<Component>().Where(item=>item).ToArray(),
                    values=>V.Sequence(values.Select(LocalPointer).ToArray()),
                    values=>F.Group(name,"vector",values.Select(item=>F.Reference("data",targetType,AssetKey(item))),targetType));
            }
            // Armature merging can make an implicit dynamics root explicit
            // or move it to a different transform before export.
            void RootTransform(Func<Transform> read) =>
                Watch("rootTransform",()=>Replacement(read()) as Transform,
                    item=>item ? LocalPointer(item) : V.Reference(0),
                    item=>F.Reference("rootTransform","PPtr<$Transform>",AssetKey(item)));
            switch(c)
            {
                case ContactBase sensor: RootTransform(()=>sensor.rootTransform); break;
                case VRCPhysBoneBase chain: RootTransform(()=>chain.rootTransform); break;
                case VRCPhysBoneColliderBase collider: RootTransform(()=>collider.rootTransform); break;
            }
            // Typed constraints have their own SceneConstraint projection.
            if(c is Constraint && (c.Source!=null || snapshots.ContainsKey(c)))
            {
                void Rest(string name,Func<Vector3> value)=>Watch(name,value,Position,p=>PositionField(name,p));
                switch(c)
                {
                    case PositionConstraint position:
                        Rest("m_TranslationAtRest",()=>position.m_TranslationAtRest);
                        break;
                    case RotationConstraintBase rotation:
                        Rest("m_RotationAtRest",()=>rotation.m_RotationAtRest);
                        break;
                    case ScaleConstraint scale:
                        Rest("m_ScaleAtRest",()=>scale.m_ScaleAtRest);
                        break;
                    case ParentConstraint parent:
                        Rest("m_TranslationAtRest",()=>parent.m_TranslationAtRest);
                        Rest("m_RotationAtRest",()=>parent.m_RotationAtRest);
                        break;
                }
            }
            if(c is AudioSource audio)
                Watch("m_Enabled",()=>audio.enabled,b=>V.Text(b?"1":"0"),b=>F.Scalar("m_Enabled","bool",b));
            if(c is VRC.SDK3.Avatars.Components.VRCRaycast ray)
                Watch("parameter",()=>ray.Parameter,V.Text,v=>F.Scalar("parameter","string",v));
            if(c is ContactReceiver receiver)
                Watch("parameter",()=>receiver.parameter,V.Text,v=>F.Scalar("parameter","string",v));
            if(c is VRCConstraintBase constraint)
            {
                Watch("cachedExecutionGroupIndex",()=>constraint.cachedExecutionGroupIndex,
                    n=>V.Text(n.ToString(Invariant)),n=>F.Scalar("cachedExecutionGroupIndex","int",n));
                Watch("latestValidExecutionGroupIndex",()=>constraint.latestValidExecutionGroupIndex,
                    n=>V.Text(n.ToString(Invariant)),n=>F.Scalar("latestValidExecutionGroupIndex","int",n));
            }
            if (c is VRCPhysBoneBase bone)
            {
                Watch("parameter",()=>bone.parameter,V.Text,v=>F.Scalar("parameter","string",v));
                Watch("isAnimated",()=>bone.isAnimated,b=>V.Text(b?"1":"0"),b=>F.Scalar("isAnimated","bool",b));
                Watch("ignoreOtherPhysBones",()=>bone.ignoreOtherPhysBones,b=>V.Text(b?"1":"0"),
                    b=>F.Scalar("ignoreOtherPhysBones","bool",b));
                Watch("endpointPosition",()=>bone.endpointPosition,Position,p=>PositionField("endpointPosition",p));
                References("ignoreTransforms","Transform",()=>bone.ignoreTransforms);
                References("colliders","VRCPhysBoneColliderBase",()=>bone.colliders);
            }
            if (c is ContactBase contact)
                Watch("collisionTags",()=>contact.collisionTags.ToArray(),
                    values=>V.Sequence(values.Select(V.Text).ToArray()),
                    values=>F.Group("collisionTags","vector",values.Select(s=>F.Scalar("data","string",s)),"string"));
        }
        static V Position(Vector3 p) => V.Mapping(("x",V.Text(p.x.ToString("R",Invariant))),
            ("y",V.Text(p.y.ToString("R",Invariant))),("z",V.Text(p.z.ToString("R",Invariant))));
        static F PositionField(string name,Vector3 p) => F.Group(name,"Vector3",
            [F.Scalar("x","float",p.x),F.Scalar("y","float",p.y),F.Scalar("z","float",p.z)]);

        internal void FlushSdkFields()
        {
            WriteConstraints();
            foreach(var chop in Root.GetComponentsInChildren<VRC.SDK3.Avatars.Components.VRCHeadChop>(true))
                if(chop.Source==null && !snapshots.ContainsKey(chop))
                    StoreGeneratedComponent(chop,ProjectComponent(chop,NextComponentKey()));
            PrepareDynamics();
            WriteGeneratedPhysBones();
            foreach (var save in saveSdkChanges) save();
            UpdateNetworkIds();
            foreach (var (c,snapshot) in snapshots)
                if (!c && c.gameObject) c.gameObject.Node.RemoveSnapshot(snapshot);
        }
    }
}
