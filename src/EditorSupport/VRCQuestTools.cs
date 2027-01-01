// SPDX-License-Identifier: AGPL-3.0-or-later
using System.IO;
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
    public static class NdmfErrorReport
    {
        public static void ReportError(MeshFlipperMaskMissingError error) =>
            throw new InvalidDataException($"VQT Mesh Flipper on {error.Flipper.name} needs a mask texture.");
        public static void ReportError(MeshFlipperMaskNotReadableError error) =>
            throw new InvalidDataException($"VQT Mesh Flipper on {error.Flipper.name} needs a readable mask texture.");
    }
}
