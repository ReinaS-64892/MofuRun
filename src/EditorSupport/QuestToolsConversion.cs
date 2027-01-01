// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.PhysBone.Components;
using VRC.SDKBase.Validation.Performance;
using VRC.SDKBase.Validation.Performance.Stats;

namespace KRT.VRCQuestTools.Utils
{
    public static class VRCQuestTools
    {
        public const string Name = "VRCQuestTools";
    }

    public static class SystemUtility
    {
        public static Type GetTypeByName(string name) =>
            MofuRun.EditorPackages.Current.Assemblies.Select(a=>a.GetType(name)).FirstOrDefault(t=>t!=null);
    }

    public static partial class VRCSDKUtility
    {
        internal static Func<Material,bool> MobileMaterial;
        public static bool IsMaterialAllowedForQuestAvatar(Material material) =>
            material && material.shader && MobileMaterial(material);

        public static bool IsProxyAnimationClip(AnimationClip clip)
        {
            var path = UnityEditor.AssetDatabase.GetAssetPath(clip);
            return path.StartsWith("Assets/VRChat Examples/Examples2/Animation/") ||
                (IsExampleAsset(clip) && path.Contains("/Animation/ProxyAnim/") && path.EndsWith(".anim"));
        }

        public static bool IsEditorOnlyInHierarchy(GameObject root,GameObject obj)
        {
            for (var t=obj.transform;t;t=t.parent)
            {
                if (t.gameObject.tag=="EditorOnly") return true;
                if (!t.parent || t.parent.gameObject==root) break;
            }
            return false;
        }

        public static AvatarPerformanceStats CalculatePerformanceStats(GameObject root,bool mobile)
        {
            var stats = new AvatarPerformanceStats(mobile);
            AvatarPerformance.CalculatePerformanceStats(root.name,root,stats,mobile);
            return stats;
        }

        // VQT invokes this only for legacy keep lists. The build context owns one avatar.
        public static void DeleteAvatarDynamicsComponents(object avatar,VRCPhysBone[] bones,
            VRCPhysBoneCollider[] colliders,ContactBase[] contacts)
        {
            var root = MofuRun.EditorContext.Current.Root;
            foreach (var bone in root.GetComponentsInChildren<VRCPhysBone>(true).Except(bones))
                UnityEngine.Object.DestroyImmediate(bone);
            var removed = root.GetComponentsInChildren<VRCPhysBoneCollider>(true).Except(colliders).ToHashSet();
            foreach (var bone in root.GetComponentsInChildren<VRCPhysBone>(true))
                for (int i=0;i<bone.colliders.Count;i++)
                    if (bone.colliders[i] is VRCPhysBoneCollider c && removed.Contains(c)) bone.colliders[i]=null;
            foreach (var collider in removed) UnityEngine.Object.DestroyImmediate(collider);
            foreach (var contact in root.GetComponentsInChildren<ContactBase>(true).Except(contacts))
                UnityEngine.Object.DestroyImmediate(contact);
        }
    }
}

namespace KRT.VRCQuestTools.Models
{
    public static class VRCQuestToolsSettings
    {
        public static I18n.I18nEnglish I18nResource { get; } = new();
        public static bool IsCheckTextureFormatOnStandaloneEnabled => false;
        public static int TextureCacheSize => 0;
    }

    // Generated textures live in the current scene only. No persistent preview cache.
    public static class CacheManager
    {
        public static class Texture
        {
            public static void Clear(int limit) {}
        }
    }
}

namespace KRT.VRCQuestTools.I18n
{
    public sealed class I18nEnglish
    {
        public string LegacyPackageExceptionMessage(string package,string version) => $"{package} requires version {version} or newer.";
        public string BreakingPackageExceptionMessage(string package,string version) => $"{package} version {version} or newer is incompatible.";
    }
}

// These operations belong to manual conversion in the Unity editor.
namespace KRT.VRCQuestTools.Importers
{
    public static class MeshModifierImporter
    {
        public static void CreateAsset(Mesh mesh,string path,bool removeColors) =>
            throw new NotSupportedException("VQT mesh asset creation is unavailable.");
    }
}

namespace UnityEditor
{
    public static class Unsupported
    {
        public static void DuplicateGameObjectsUsingPasteboard() =>
            throw new NotSupportedException("VQT requires in-place conversion.");
    }
}
