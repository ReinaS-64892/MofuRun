using nadena.dev.ndmf;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MofuRun;

// Keep package identities across AAO and NDMF asset clones. The upstream
// registry owns the reference graph, including duplicate registration checks.
internal sealed class SceneRegistry(Transform root):IObjectRegistry
{
    readonly IObjectRegistry registry=new ObjectRegistry(root);
    public ObjectReference GetReference(Object value,bool create=true)=>value is null ? null : registry.GetReference(value,create);
    public ObjectReference RegisterReplacedObject(Object before,Object after)=>RegisterReplacedObject(GetReference(before),after);
    public ObjectReference RegisterReplacedObject(ObjectReference before,Object after)
    {
        var result=registry.RegisterReplacedObject(before,after);
        Transfer(before.Object,after);
        return result;
    }
    public bool TryRegisterReplacedObject(ObjectReference before,Object after)
    {
        if(!registry.TryRegisterReplacedObject(before,after))return false;
        Transfer(before.Object,after);
        return true;
    }
    static void Transfer(Object before,Object after)
    {
        // Bind a generated SDK material before the registry inherits the original shader.
        if (before is Material input && after is Material { Origin:null, Id:null } generated &&
            generated.shader && generated.shader!=input.shader &&
            generated.shader.name.StartsWith("VRChat/Mobile/",System.StringComparison.Ordinal))
            SceneBinding.Current.BindMobileMaterial(generated);
        // A replacement with its own material schema (e.g. a VQT mobile shader)
        // shares the NDMF reference, but must retain its own serialized data.
        if(after is Material && after.Origin!=null && after.Origin!=before.Origin)return;
        if(before.Origin!=null)after.Origin=before.Origin;
        // An unmodified editing proxy can keep the package identity. Tools
        // can also register several already edited variants of the same
        // source (e.g. different queues for two slots). Each needs its own ID.
        if(before is Material source && after is Material clone && clone.Id==null)
        {
            clone.CopiedFromId??=source.Id;
            if(!clone.Modified)clone.Id=source.Id;
        }
        if(before is Mesh original && after is Mesh updated)updated.Id=original.Id;
    }
}
