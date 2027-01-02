using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Unilacrum;
using Anatawa12.AvatarOptimizer;
using nadena.dev.modular_avatar.core;
using Object = UnityEngine.Object;
using Kind = Unilacrum.Yaml.Wire.Node.KindOneofCase;

namespace MofuRun;

internal sealed partial class SceneBinding : EditorContext
{
    internal new static SceneBinding Current => (SceneBinding)EditorContext.Current;
    internal new static SceneBinding Active => (SceneBinding)EditorContext.Active;
    EditorContext previous;
    nadena.dev.ndmf.ObjectRegistryScope registry;
    internal void Enter()
    {
        previous=EditorContext.Active;
        EditorContext.Active=this;
        registry=new(new SceneRegistry(Root.transform));
        // Binding creates the SDK build copy directly. Apply the clone
        // semantics once, before MA can move bones or convert constraints.
        foreach(var constraint in Root.GetComponentsInChildren<UnityEngine.Animations.Constraint>(true))
            constraint.CaptureClonePose();
        RegisterShaderProviders();
        UnityEditor.EditorApplication.FlushDelayed();
        // Imported prefab layers now belong to a standalone scene. Let AAO
        // normalize them before passes make further changes to their sets.
        foreach(var component in Root.GetComponentsInChildren<Anatawa12.AvatarOptimizer.AvatarTagComponent>(true))
            if(component is ISerializationCallbackReceiver receiver)receiver.OnBeforeSerialize();
        AvatarObjectReference.InvalidateAll();
        // MA's editor normally resolves legacy paths into stable object
        // references before build-time Bone Proxy and armature moves.
        foreach(var component in Root.GetComponentsInChildren<IHaveObjReferences>(true))
            foreach(var reference in component.GetObjectReferences())
                if(reference!=null && !reference.targetObject)
                    reference.targetObject=reference.Get((Component)component);
        foreach(var move in Root.GetComponentsInChildren<ModularAvatarMoveTo>(true))
            if(!move.target.Get(move))throw new InvalidDataException("Unresolved Move To target");
        CaptureNetworkOwners();
        TrackDescriptor();
        CapturePlaybackInputs();
        CaptureLegacyBindings();
        BindSceneReferences();
        foreach(var obj in Objects.Values)
        {
            foreach(var component in obj.Components) RegisterEntity(component);
            if(obj.GetComponent<Renderer>() is {} renderer) originalRenderers.Add(obj.Node.Id,renderer);
        }
        CaptureBindings();
    }
    internal void Exit()
    {
        // PropCaches can otherwise retain scene keys across successive builds.
        nadena.dev.ndmf.preview.PropCacheDebug.InvalidateAllCaches();
        nadena.dev.ndmf.cs.ObjectWatcher.Instance.Hierarchy.InvalidateAll();
        // No editor frame loop runs between builds to release monitored assets.
        nadena.dev.ndmf.cs.ObjectWatcher.Instance.PropertyMonitor=new();
        nadena.dev.ndmf.preview.ComputeContext.FlushInvalidates();
        UnityEditor.EditorApplication.delayCall=null;
        if(previous==null)UnityEditor.Undo.ClearAll();
        ReleaseShaderProviders();
        ReleaseDefaultControllers();
        registry?.Dispose();
        registry=null;
        EditorContext.Active=previous;
        previous=null;
    }
    internal override SceneDocument Scene { get; }
    internal readonly AnimationIndex AnimationIndex=new();
    internal override void RegisterEntity(Object obj)
    {
        if(RegisterIdentity(obj) && obj is VRC.SDK3.Dynamics.PhysBone.Components.VRCPhysBone bone && bone.Source==null && !snapshots.ContainsKey(bone))
            ObserveGeneratedPhysBone(bone);
    }
    internal readonly Dictionary<long,Object> Local = new();
    internal override GameObject Root { get; }
    internal override void Register(GameObject obj)
    {
        RegisterEntity(obj);
        RegisterEntity(obj.transform);
        if (obj.Node.UnityIds() is {} ids)
        {
            Local.Add(ids.GameObject,obj);
            Local.Add(ids.Transform,obj.transform);
        }
    }
    readonly IReadOnlyDictionary<string,Type> extraBehaviours;
    readonly AvatarImportCache imports;
    internal SceneBinding(SceneDocument scene,string assets=null,IReadOnlyDictionary<string,Type> behaviours=null,
        IReadOnlyDictionary<string,Type> components=null,bool project=false,bool captureCubemapReferences=false,string localTestRoot=null,bool tolerateMissing=false,
        AvatarImportCache imports=null,bool allowUnsupportedComponents=false)
    {
        this.imports=imports;
        Build.EnsureInitialized();
        this.captureCubemapReferences=captureCubemapReferences;
        this.tolerateMissing=tolerateMissing;
        extraBehaviours=behaviours??new Dictionary<string,Type>();
        if(extraBehaviours.Values.Any(t=>!typeof(StateMachineBehaviour).IsAssignableFrom(t) || t.IsAbstract))
            throw new ArgumentException("Expected concrete StateMachineBehaviour bindings");
        if(assets!=null)
        {
            IndexAssetDirectory(assets,project);
            scene=ExpandPrefabs(scene);
            if(localTestRoot!=null)scene=SelectAvatar(scene,localTestRoot);
            BindModelRigs(scene);
        }
        RegisterProxies();
        Scene = scene;
        OpenScenes.Add(ActiveScene=new(this));
        // Capture the ID set before any build pass removes objects. Never recycle
        // an input reference for a generated object during the same build.
        _ = scene.AllocateId();
        if(scene.PrefabInstances.Count!=0)
            throw new InvalidDataException("Use --assets DIRECTORY to resolve prefab instances");
        if(scene.Roots.Count()!=1)
            throw new InvalidDataException("Expected one avatar root");
        foreach (var node in scene.Nodes)
        {
            var obj = new GameObject(node, Objects){RootScene=ActiveScene};
            Objects.Add(node.Id,obj);
            Register(obj);
        }
        Root = Objects[scene.Roots.Single().Id];
        foreach (var obj in Objects.Values)
            obj.transform.parent?.gameObject.Children.Add(obj);
        foreach(var (guid,model) in models)
            foreach(var source in model.Scene.Materials.Values)
                if(source.External==null)AddModelMaterial(guid,source,guid+"-"+source.Id);
        CaptureRenderResources();
        BindMeshes();
        var schemas = scene.MonoBehaviours.Where(b => b.Resolved).ToDictionary(b => b.Component,b => b.TypeName);
        // Allocate the complete hierarchy and all components before following references.
        foreach (var obj in Objects.Values)
        {
            var node = obj.Node;
            if (node.Data.MeshRendererFileId != 0 && obj.GetComponent<Renderer>() is {} renderer)
            {
                Local.Add(node.Data.MeshRendererFileId, renderer);
                if (obj.GetComponent<MeshFilter>() is {} filter) Local.Add(node.Data.MeshFilterFileId,filter);
            }
            foreach (var source in node.Components)
            {
                try
                {
                    var type = ScriptCatalog.Resolve(source,schemas.GetValueOrDefault(source),allowUnsupportedComponents);
                    // A host can supply already compiled component types for
                    // .cs script IDs. Never discover or load code from --assets.
                    if(type==typeof(StoredComponent) && source.ClassId==114 && components!=null &&
                        Field(source.ScriptReference,"fileID")?.Scalar=="11500000" &&
                        Field(source.ScriptReference,"guid") is {} guid &&
                        components.TryGetValue(guid.Scalar,out var known))
                    {
                        if(!typeof(MonoBehaviour).IsAssignableFrom(known) || known.IsAbstract)
                            throw new ArgumentException("Expected a concrete behaviour type");
                        type=known;
                    }
                    // Use NDMF's normal missing-script pass on the build copy. Never
                    // downgrade failures while binding or executing a supported tool.
                    bool missing = allowUnsupportedComponents && (source.ClassId == 114
                        ? type == typeof(StoredComponent) || type == typeof(VRC.SDK3.Avatars.Components.VRCImpostorEnvironment)
                            || type == typeof(VRC.SDK3.Avatars.Components.VRCImpostorSettings)
                        : Unilacrum.AssetBundle.ComponentLayout.Native(source.ClassId) == null);
                    if (missing)
                    {
                        var identity = type == typeof(StoredComponent)
                            ? Field(source.ScriptReference,"guid")?.Scalar ?? $"class {source.ClassId}"
                            : type.Name;
                        WarnMissing($"{node.Name}: treating unsupported component {identity} (fileID {source.FileId}) as a missing script.");
                        type = typeof(StoredComponent);
                    }
                    if(type==typeof(MergeSkinnedMesh) && !obj.GetComponent<Renderer>()) obj.AddComponent<SkinnedMeshRenderer>();
                    Component component = source.ClassId==137
                        ? obj.GetComponent<SkinnedMeshRenderer>() ?? obj.AddComponent<SkinnedMeshRenderer>()
                        : obj.AddComponent(type);
                    Local.Add(source.FileId,component);
                    component.Source = source;
                    if(component is StoredComponent placeholder)
                        placeholder.MissingScript=missing || (source.ClassId==114 &&
                            Field(source.ScriptReference,"fileID")?.Scalar is null or "0");
                }
                catch (NotSupportedException e) { throw new NotSupportedException($"{node.Name}: {e.Message}"); }
            }
        }
        LoadPlaybackDirectory(assets);
        ImportAudio();
        BindSnapshots();
        BindConstraints();
        foreach(var obj in Objects.Values)
        {
            var description=obj.Node.HumanoidAvatar ?? obj.Node.CopiedHumanDescription;
            if(description!=null || obj.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>() || obj.Node.GenericAvatar!=null)
            {
                var animator=obj.GetComponent<Animator>() ?? obj.AddComponent<Animator>();
                if(description!=null)animator.BindSkeleton(description);
                else if(obj.Node.GenericAvatar is {} generic)
                {
                    animator.avatar=UnityEngine.AvatarBuilder.BuildGenericAvatar(obj,generic.RootMotionTransform);
                    animator.avatar.name=generic.Name;
                }
                if(obj==Root && !obj.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>()) animator.runtimeAnimatorController??=new UnityEditor.Animations.AnimatorController();
            }
        }
        foreach (var obj in Objects.Values)
            foreach (var component in obj.Components)
            {
                if (component.Source == null || component is StoredComponent) continue;
                try { Bind(component,component.Source.Properties); }
                catch (Exception e) { throw new InvalidDataException($"{obj.name} / {component.GetType().Name}: {e.Message}",e); }
            }
        if(assets!=null)
        {
            BindLinkedGeometry();
            templates.Clear();
            variantBases.Clear();
            primaryRoots.Clear();
            models.Clear();
            modelIds.Clear();
            modelResources.Clear();
        }
    }

    internal readonly Dictionary<(Type,string,string),Object> Assets = new();
    private void Bind(Component component,ComponentValue fields)
    {
        if(component is Animator animator && Field(fields,"m_Controller") is {} ac)
        {
            animator.runtimeAnimatorController=(RuntimeAnimatorController)Read(typeof(RuntimeAnimatorController),ac);
            if(animator.runtimeAnimatorController && animator.runtimeAnimatorController.Origin==null) AnimationIndex.OpaqueController=true;
            if(!animator.runtimeAnimatorController && animator.gameObject==Root &&
                !Root.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>())
                animator.runtimeAnimatorController=new UnityEditor.Animations.AnimatorController();
        }
        if(component is Renderer renderer)
        {
            renderer.enabled=Flag(fields,"m_Enabled",renderer.enabled);
            BindRenderer(renderer,fields);
            if(renderer.Source!=null)TrackRawRenderer(renderer,fields);
            else if(snapshots.TryGetValue(renderer,out var snapshot))TrackProjectedRenderer(renderer,snapshot,fields);
            if(renderer is ParticleSystemRenderer particles)BindParticleMeshes(particles,fields);
            return;
        }
        if (component is Collider collider) collider.enabled=Flag(fields,"m_Enabled",true);
        if (component is Behaviour behaviour) behaviour.enabled = Flag(fields,"m_Enabled",true);
        if (component is TraceAndOptimize && (component.gameObject != Root || Root.GetComponents<TraceAndOptimize>().Length != 1))
            throw new InvalidDataException("Trace and Optimize must appear once on the avatar root");
        if (component is MergeBone && component.gameObject == Root)
            throw new InvalidDataException("Cannot merge avatar root");
        if (component is RemoveZeroSizedPolygon or EditSkinnedMeshComponent && !component.GetComponent<SkinnedMeshRenderer>())
            throw new InvalidDataException("Expected skinned mesh");
        if (component is MakeChildren && Field(fields,"children") == null)
            throw new InvalidDataException("Missing children set");
        if(component is ModularAvatarMenuItem item && Field(fields,"Control")==null)item.InitSettings();
        // Reset() enables this on a freshly created component. Loading an
        // older serialized component with the field absent leaves it off.
        if(component is VRC.Dynamics.VRCPhysBoneBase bone && Field(fields,"ignoreOtherPhysBones")==null)
            bone.ignoreOtherPhysBones=false;
        BeginManagedReferences(fields);
        Populate(component,fields);
        BindNativeDependencies(component,fields);
        if(component is ISerializationCallbackReceiver receiver)receiver.OnAfterDeserialize();
        if(component is ModularAvatarMergeAnimator ma && ma.animator && ma.animator.Origin==null)
            throw new InvalidDataException("Merge Animator requires an embedded AnimatorController snapshot");
        if(component is VRC.SDK3.Avatars.Components.VRCAvatarDescriptor descriptor)
            TrackExternalLayers(descriptor,fields);
        TrackSdkFields(component);
    }

    internal static ComponentValue Field(ComponentValue value,string name) =>
        value?.Kind == Kind.Mapping ? value.FieldOrDefault(name) : null;

    internal static bool Flag(ComponentValue value,string name,bool fallback = false) =>
        Field(value,name) is {} f ? ReadBool(f) : fallback;

    internal static long LocalId(ComponentValue value)
    {
        if (Field(value,"guid") is {} guid && guid.Scalar != new string('0',32))
            throw new NotSupportedException("External object reference");
        return value == null ? 0 : long.Parse(value["fileID"].Scalar,System.Globalization.CultureInfo.InvariantCulture);
    }

    Object LocalTarget(ComponentValue value)
    {
        if(Field(value,"$snapshot") is {} key)
            return (Object)snapshotTargets.GetValueOrDefault(key.Scalar) ?? Objects.GetValueOrDefault(key.Scalar);
        if(Field(value,"fileID") is {} ptr && (Field(value,"guid")?.Scalar is null or "00000000000000000000000000000000") &&
            long.TryParse(ptr.Scalar,out long id) && id!=0)return Local.GetValueOrDefault(id);
        return null;
    }

    IEnumerable<Object> LocalReferences(ComponentValue value)
    {
        if (value.Kind == Kind.Mapping)
        {
            if (Field(value,"fileID")!=null || Field(value,"$snapshot")!=null)
            {
                if (LocalTarget(value) is {} target) yield return target;
                yield break;
            }
            foreach (var (key,child) in value.Entries)
            {
                if (key.Scalar is "m_Script" or "m_GameObject") continue;
                foreach (var id in LocalReferences(child)) yield return id;
            }
        }
        else if (value.Kind == Kind.Sequence)
            foreach (var item in value.Items)
                foreach (var id in LocalReferences(item)) yield return id;
    }
}
