using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;
using nadena.dev.ndmf.platform;

namespace nadena.dev.ndmf.platform
{
    public static class PlatformRegistry
    {
        public static readonly Dictionary<string,INDMFPlatformProvider> PlatformProviders = new()
        {
            [WellKnownPlatforms.Generic]=new Platform(WellKnownPlatforms.Generic),
            [WellKnownPlatforms.VRChatAvatar30]=new Platform(WellKnownPlatforms.VRChatAvatar30)
        };
    }
}
namespace nadena.dev.ndmf
{
    public static partial class ObjectRegistry
    {
        public static bool TryRegisterReplacedObject(ObjectReference before,Object after)
        {
            if(before==null || !after) return false;
            RegisterReplacedObject(before.Object,after);
            return true;
        }
        public static int GetEntityId(this Object obj)=>obj.GetInstanceID();
    }
    public class AssetSaver
    {
        readonly HashSet<Object> assets=new();
        public void SaveAsset(Object asset)=>assets.Add(asset);
        public bool IsTemporaryAsset(Object asset)=>assets.Contains(asset);
    }
    public partial class BuildContext
    {
        public BuildContext(){}
        public BuildContext(GameObject root,string path,INDMFPlatformProvider platform)
        {
            AvatarRootObject=root;
            Scene=MofuRun.SceneBinding.Active;
            PlatformProvider=platform;
        }
        public BuildContext(VRC.SDK3.Avatars.Components.VRCAvatarDescriptor descriptor,string path)
            : this(descriptor.gameObject,path,PlatformRegistry.PlatformProviders[WellKnownPlatforms.VRChatAvatar30]){}
        public AssetSaver AssetSaver {get;} = new();
        public bool IsTemporaryAsset(Object obj) => obj is Mesh mesh ? IsTemporaryAsset(mesh)
            : obj is Material material ? IsTemporaryAsset(material) : AssetSaver.IsTemporaryAsset(obj);
        public IDisposable OpenSerializationScope()=>null;
    }
}
