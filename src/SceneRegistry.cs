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
        if(before.Origin!=null)after.Origin=before.Origin;
        if(before is Material source && after is Material clone)clone.Id=source.Id;
        if(before is Mesh original && after is Mesh updated)updated.Id=original.Id;
    }
}
