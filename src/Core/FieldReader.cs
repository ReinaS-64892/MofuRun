using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using nadena.dev.modular_avatar.core;
using Unilacrum;
using UnityEngine;
using UnityEngine.Serialization;
using Control=VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu.Control;
using Object = UnityEngine.Object;
using Kind = Unilacrum.Yaml.Wire.Node.KindOneofCase;
using Quest=KRT.VRCQuestTools.Models;
using Shapes=net.nekobako.BlendShapeModifier.Runtime;
using Bones=net.nekobako.BoneWeightModifier.Runtime;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    static bool ReadBool(ComponentValue value) => ReadBoolText(value.Scalar);
    static bool ReadBoolText(string text) => text switch
    {
        "0" or "false" or "False" => false,
        "1" or "true" or "True" => true,
        _ => throw new InvalidDataException($"Expected a boolean, got '{text}'")
    };
    static float Number(ComponentValue v,string key,float fallback = 0) =>
        Field(v,key) is {} item ? float.Parse(item.Scalar, Invariant) : fallback;
    static IEnumerable<ComponentValue> Items(ComponentValue value)
    {
        if (value == null || (value.Kind == Kind.Scalar && value.Scalar == "")) return [];
        if (value.Kind != Kind.Sequence) throw new InvalidDataException("Expected a sequence");
        return value.Items;
    }

    // IDs are scoped to the host component, including nested fields.
    readonly Dictionary<string,ComponentValue> managedData=new(StringComparer.Ordinal);
    readonly Dictionary<string,object> managedInstances=new(StringComparer.Ordinal);
    readonly HashSet<string> pendingExpressions=new(StringComparer.Ordinal);
    void BeginManagedReferences(ComponentValue data)
    {
        managedData.Clear();
        managedInstances.Clear();
        pendingExpressions.Clear();
        foreach(var entry in Items(Field(Field(data,"references"),"RefIds")))
        {
            string id=entry["rid"].Scalar;
            if(id is "-1" or "-2")continue;
            managedData.Add(id,entry);
        }
    }

    // Both modifiers use the namespace as the original runtime assembly name.
    // Only their declared alternatives may populate a polymorphic field.
    static readonly Type[] modifierSettings=[
        typeof(Shapes.BlendShapeSampleExpression), typeof(Shapes.BlendShapeMergeExpression),
        typeof(Shapes.BlendShapeFilterByAxisExpression), typeof(Shapes.BlendShapeFilterByMaskExpression),
        typeof(Bones.BoneWeightByVolume), typeof(Bones.BoneWeightByMask)
    ];
    static Type ManagedSetting(Type contract,ComponentValue tag)
    {
        if (contract==typeof(Quest.IMaterialConvertSettings))
        {
            if (Field(tag,"asm")?.Scalar=="VRCQuestTools" && Field(tag,"ns")?.Scalar==contract.Namespace)
                return Field(tag,"class")?.Scalar switch
                {
                    nameof(Quest.ToonLitConvertSettings) => typeof(Quest.ToonLitConvertSettings),
                    nameof(Quest.MatCapLitConvertSettings) => typeof(Quest.MatCapLitConvertSettings),
                    nameof(Quest.MaterialReplaceSettings) => typeof(Quest.MaterialReplaceSettings),
                    nameof(Quest.ToonStandardConvertSettings) => typeof(Quest.ToonStandardConvertSettings),
                    _ => throw new InvalidDataException("Unsupported VQT material setting "+Field(tag,"class")?.Scalar)
                };
            throw new InvalidDataException("Unexpected VQT material setting namespace or assembly.");
        }
        if(contract!=typeof(Shapes.IBlendShapeExpression) && contract!=typeof(Bones.IBoneWeight))
            return TexTransSetting(contract,tag);
        return modifierSettings.FirstOrDefault(t=>t.Name==Field(tag,"class")?.Scalar &&
            t.Namespace==Field(tag,"ns")?.Scalar && t.Namespace==Field(tag,"asm")?.Scalar &&
            contract.IsAssignableFrom(t)) ?? throw new InvalidDataException($"Unsupported setting for {contract.Name}");
    }

    object ReadManaged(Type type,ComponentValue value,object existing=null)
    {
        if(type.IsGenericType && type.GetGenericTypeDefinition()==typeof(List<>))
        {
            var list=(IList)System.Activator.CreateInstance(type);
            var element=type.GenericTypeArguments.Single();
            foreach(var item in Items(value))list.Add(ReadManaged(element,item));
            return list;
        }
        if(Field(value,"rid") is not {} id)
        {
            // Inline values have no managed type tag. For a polymorphic field
            // only the component's own initializer can supply the concrete type.
            if(!type.IsAbstract && !type.IsInterface)return Read(type,value);
            if(existing==null)
                throw new InvalidDataException($"No concrete default for inline {type.Name}");
            Populate(existing,value);
            return existing;
        }
        if(id.Scalar is "-2" or "-1")return null;
        // The blend shape processor recursively visits an expression tree.
        // Shared operands are valid, references back into an ancestor are not.
        if(pendingExpressions.Contains(id.Scalar))
            throw new InvalidDataException("Cyclic blend shape expression");
        if(managedInstances.TryGetValue(id.Scalar,out var obj))
            return type.IsInstanceOfType(obj)?obj:throw new InvalidDataException($"Incompatible managed reference {id.Scalar}");
        if(!managedData.TryGetValue(id.Scalar,out var entry))
            throw new InvalidDataException($"Missing managed reference {id.Scalar}");
        bool expression=type==typeof(Shapes.IBlendShapeExpression);
        if(type.IsInterface)type=ManagedSetting(type,entry["type"]);
        obj=type==typeof(net.rs64.TexTransTool.MultiLayerImage.TTTImportedLayerMask)
            ? new net.rs64.TexTransTool.MultiLayerImage.TTTImportedLayerMask(false,null)
            : System.Activator.CreateInstance(type,true);
        managedInstances.Add(id.Scalar,obj);
        if(long.TryParse(id.Scalar,NumberStyles.None,Invariant,out var rid))
            ManagedReferenceUtility.SetManagedReferenceIdForObject(null,obj,rid);
        if(expression)pendingExpressions.Add(id.Scalar);
        try
        {
            Populate(obj,entry["data"]);
            if (obj is Quest.ToonStandardConvertSettings settings) settings.OnAfterDeserialize();
        }
        finally { if(expression)pendingExpressions.Remove(id.Scalar); }
        return obj;
    }

    // Fields and types are selected by the compiled component, never by a serialized type name.
    private void Populate(object instance,ComponentValue data)
    {
        if (data.Kind != Kind.Mapping) throw new InvalidDataException($"Expected {instance.GetType().Name} fields");
        for (var type = instance.GetType(); type != null && type != typeof(Component) && type != typeof(Object); type = type.BaseType)
        {
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                // MA 1.16+ uses the primary build's parameter registry instead of this asset.
                if(instance is ModularAvatarSyncParameterSequence && field.Name=="Parameters")continue;
                bool managed=field.IsDefined(typeof(SerializeReference));
                if (field.IsInitOnly || field.IsDefined(typeof(NonSerializedAttribute))
                    || !(managed || field.IsPublic || field.IsDefined(typeof(SerializeField)))) continue;
                var value = Field(data,field.Name);
                foreach (var alias in field.GetCustomAttributes<FormerlySerializedAsAttribute>())
                    value ??= Field(data,alias.oldName);
                if (value == null) continue;
                try
                {
                    if(instance is GokouKotori.FBXUVTextureTransfer.FBXUVTransferLayerBase && field.FieldType==typeof(GameObject) &&
                        Field(value,"guid")!=null && new ResourceReference(value) is { IsLocal:false, IsNull:false } model)
                    {
                        field.SetValue(instance,TransferModel(model));
                        continue;
                    }
                    if(field.FieldType==typeof(Transform) &&
                        instance is UnityEngine.Animations.ConstraintSource or UnityEngine.Animations.Constraint
                            or VRC.Dynamics.VRCConstraintSource or VRC.Dynamics.VRCConstraintBase &&
                        Field(value,"guid")!=null && new ResourceReference(value) is { IsLocal:false, IsNull:false } source)
                    {
                        field.SetValue(instance,ExternalConstraintSource(source));
                        continue;
                    }
                    // Preserve an inactive selector as a material identity. TTT
                    // skips it unless the hierarchy or an inheritance breaker
                    // activates it. Active modifiers still require a real asset.
                    if(instance is net.rs64.TexTransTool.MaterialModifier modifier &&
                        field.Name==nameof(modifier.TargetMaterial) && Field(value,"guid")!=null &&
                        !net.rs64.TexTransTool.TexTransBehaviorSearch.CheckIsActiveBehavior(modifier,Root))
                    {
                        field.SetValue(instance,LinkedMaterial(value));
                        continue;
                    }
                    var item=field.Name=="icon" && instance is Control or Control.Label ? MenuIcon(value) :
                        managed ? ReadManaged(field.FieldType,value,field.GetValue(instance)) :
                        Read(field.FieldType,value,field.GetValue(instance));
                    field.SetValue(instance,item);
                }
                catch (Exception e) { throw new InvalidDataException($"{field.Name}: {e.Message}", e); }
            }
        }
    }

    private object Read(Type type,ComponentValue value,object existing = null)
    {
        if(type==typeof(List<VRC.Dynamics.VRCConstraintSource>) && value.Kind==Kind.Mapping)return ReadSources(value);
        if (type == typeof(bool)) return ReadBool(value);
        if(type==typeof(LayerMask))return new LayerMask(unchecked((int)long.Parse((Field(value,"m_Bits")??value).Scalar,Invariant)));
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
        if (type == typeof(Gradient)) return ReadGradient(value);
        if (type == typeof(Color)) return new Color(Number(value,"r"),Number(value,"g"),Number(value,"b"),Number(value,"a",1));
        if (type == typeof(Vector3)) return new Vector3(Number(value,"x"),Number(value,"y"),Number(value,"z"));
        if (type == typeof(Matrix4x4)) return ReadMatrix(value);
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
                if((type==typeof(Shader) || type==typeof(ComputeShader)) && TransferShaders.Asset(type,assetId) is {} baked)return baked;
                if(type==typeof(Shader))return SourceShader(new ResourceReference(value));
                if((type==typeof(net.rs64.TexTransTool.MultiLayerImage.TTTImportedImage) ||
                    type==typeof(net.rs64.TexTransTool.MultiLayerImage.TTTImportedCanvasDescription)) &&
                    !templates.ContainsKey(assetId) && resourceFiles.TryGetValue(assetId,out var path) &&
                    Importers.Supports(path))ResolvePrefab(assetId);
                if((assetAliases.TryGetValue(assetId+":"+value["fileID"].Scalar,out var candidate) || assetAliases.TryGetValue(assetId,out candidate)) && type.IsInstanceOfType(candidate))return candidate;
                if(type==typeof(AvatarMask))
                {
                    var mask=new ResourceReference(value);
                    if(mask.IsNull || MissingOptionalAsset(mask,"AvatarMask"))return null;
                    if(!mask.IsLocal)throw new InvalidDataException($"Unresolved AvatarMask {mask.Guid}:{mask.FileId}. Check the .mask and its .meta in Assets or Packages.");
                }
                if(type==typeof(AnimationClip) && MissingOptionalAsset(new ResourceReference(value),"AnimationClip"))return null;
                if(type==typeof(VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu) &&
                    MissingOptionalAsset(new ResourceReference(value),"expressions menu"))return null;
                if(type==typeof(VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters) &&
                    MissingOptionalAsset(new ResourceReference(value),"expression parameters"))return null;
                // Untyped object replacement pairs still carry the asset kind
                // in their main asset file ID. Restrict this to known readers.
                if(type==typeof(Object))
                {
                    var asset=new ResourceReference(value);
                    if(asset.FileId==2100000)return ResolveRenderingAsset(typeof(Material),asset);
                    if(asset.FileId==2800000)return ResolveRenderingAsset(typeof(Texture2D),asset);
                    if(asset.FileId==4800000)return SourceShader(asset);
                }
                if(type==typeof(Mesh) && LinkedMesh(Root.Node,value) is {} mesh)return mesh;
            }
            // Unknown audio formats retain their original external pointers.
            if(type==typeof(AudioClip))return null;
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
            if(tolerateMissing && !Local.ContainsKey(id))
            {
                WarnMissing($"Missing {type.Name} object {id}. Using a null reference for Local Test.");
                return null;
            }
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
        if (type == typeof(AnimationCurve)) return ReadCurve(value);
        // The serialized MMD mapping has no parameterless constructor.
        if (existing == null && type == typeof(enitimeago.NonDestructiveMMD.MMDToAvatarBlendShape))
            existing = new enitimeago.NonDestructiveMMD.MMDToAvatarBlendShape("", []);
        var obj = existing ?? System.Activator.CreateInstance(type,true);
        Populate(obj,value);
        return obj;
    }
}
