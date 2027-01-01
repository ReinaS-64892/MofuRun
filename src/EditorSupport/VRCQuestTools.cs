// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using VRC.SDK3.Dynamics.PhysBone.Components;
using VRC.SDKBase;
using UnityEngine;

namespace KRT.VRCQuestTools.Utils
{
    // Only the in-memory clip utility is used. VQT must never persist editor assets here.
    public static class AssetUtility
    {
        public static bool CanLilToonBakeShadowRamp() => true;
        public static Shader GetLilToon2Ramp() => Shader.Find("Hidden/ltsother_bakeramp");
        public static T LoadAssetByGUID<T>(string guid) where T:Object =>
            UnityEditor.AssetDatabase.LoadAssetAtPath<T>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
        public static T CreateAsset<T>(T asset,string path,System.Action<T> initialize=null) where T:Object =>
            throw new System.NotSupportedException("VQT editor asset creation is unavailable.");
        public static Object[] GetAllObjectReferences(Object asset) =>
            throw new System.NotSupportedException("VQT editor asset enumeration is unavailable.");
    }

    public static partial class VRCSDKUtility
    {
        public static bool IsExampleAsset(Object asset)
        {
            var path = UnityEditor.AssetDatabase.GetAssetPath(asset);
            return path.StartsWith("Packages/com.vrchat.avatars/Samples/AV3 Demo Assets/") ||
                path.StartsWith("Assets/VRCSDK/Examples3/") ||
                (path.StartsWith("Assets/Samples/VRChat SDK - Avatars/") && path.Contains("/AV3 Demo Assets/"));
        }

        public static bool HasMissingNetworkIds(VRC_AvatarDescriptor descriptor)
        {
            var assigned = MofuRun.EditorContext.Current.SourceNetworkIds().Select(pair=>pair.Owner).ToHashSet();
            return descriptor.GetComponentsInChildren<VRCPhysBone>(true).Any(b=>!assigned.Contains(b.gameObject));
        }

        // VQT 3.0.4 VRCSDKUtility uses the SDK hierarchy path and ID range.
        public static void AssignNetworkIdsToPhysBonesByHierarchyHash(VRC_AvatarDescriptor descriptor)
        {
            const int min = 10, max = 100000;
            int Candidate(Transform transform)
            {
                var path = transform==descriptor.transform ? transform.name :
                    UnityEditor.AnimationUtility.CalculateTransformPath(transform,descriptor.transform);
                var hash = SHA1.HashData(Encoding.UTF8.GetBytes(path));
                return min + (BinaryPrimitives.ReadInt32LittleEndian(hash) & int.MaxValue) % (max-min+1);
            }

            var context = MofuRun.EditorContext.Current;
            var existing = context.SourceNetworkIds().ToArray();
            var used = existing.Select(pair=>pair.Id).ToHashSet();
            var assigned = existing.Select(pair=>pair.Owner).ToHashSet();
            var bones = descriptor.GetComponentsInChildren<VRCPhysBone>(true)
                .Select(b=>(Owner:b.gameObject,Id:Candidate(b.transform))).ToList();
            bones.Sort((a,b)=>a.Id.CompareTo(b.Id));
            foreach (var (owner,candidate) in bones)
            {
                if (!assigned.Add(owner)) continue;
                int id = candidate;
                while (!used.Add(id))
                {
                    id = id==max ? min : id+1;
                    if (id==candidate) throw new InvalidDataException("No available avatar network ID.");
                }
                context.GeneratedNetworkIds.Add(owner,id);
            }
        }

        // MofuRun keeps IDs in the source descriptor, not a live NetworkIDCollection.
        // SceneBinding.UpdateNetworkIds prunes removed PhysBones during projection.
        public static void StripeUnusedNetworkIds(VRC.SDKBase.VRC_AvatarDescriptor descriptor) {}
    }
}

namespace KRT.VRCQuestTools.Ndmf
{
    // Keep the two upstream mask failures fatal without loading inspector localization.
    public sealed record MeshFlipperMaskMissingError(Component Flipper);
    public sealed record MeshFlipperMaskNotReadableError(Component Flipper,object Texture);
    public sealed record MissingNetworkIDAssignerWarning;
    public static class NdmfErrorReport
    {
        public static void ReportError(MissingNetworkIDAssignerWarning warning) =>
            Debug.LogWarning("VQT found PhysBones without network IDs. Enable Assign Network IDs for consistent IDs across platforms.");
        public static void ReportError(MeshFlipperMaskMissingError error) =>
            throw new InvalidDataException($"VQT Mesh Flipper on {error.Flipper.name} needs a mask texture.");
        public static void ReportError(MeshFlipperMaskNotReadableError error) =>
            throw new InvalidDataException($"VQT Mesh Flipper on {error.Flipper.name} needs a readable mask texture.");
    }
}
