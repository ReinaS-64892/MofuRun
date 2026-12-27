using System;
using Unity.Collections;

namespace UnityEditor;

public class AssetPostprocessor {}
public static class AssemblyReloadEvents { public static Action beforeAssemblyReload; }

public enum ObjectChangeKind
{
    None, ChangeScene, CreateGameObjectHierarchy, ChangeGameObjectStructureHierarchy,
    ChangeGameObjectStructure, ChangeGameObjectParent, ChangeGameObjectOrComponentProperties,
    DestroyGameObjectHierarchy, CreateAssetObject, DestroyAssetObject, ChangeAssetObjectProperties,
    UpdatePrefabInstances, ChangeChildrenOrder
}

public readonly record struct CreateGameObjectHierarchyEventArgs(int instanceId);
public readonly record struct ChangeGameObjectStructureHierarchyEventArgs(int instanceId);
public readonly record struct ChangeGameObjectStructureEventArgs(int instanceId);
public readonly record struct ChangeGameObjectParentEventArgs(int instanceId);
public readonly record struct ChangeGameObjectOrComponentPropertiesEventArgs(int instanceId);
public readonly record struct DestroyGameObjectHierarchyEventArgs(int instanceId);
public readonly record struct DestroyAssetObjectEventArgs(int instanceId);
public readonly record struct ChangeAssetObjectPropertiesEventArgs(int instanceId);
public readonly record struct UpdatePrefabInstancesEventArgs(NativeArray<int>.ReadOnly instanceIds);
public readonly record struct ChangeChildrenOrderEventArgs(int instanceId);

// Headless mutations are synchronous. Submit one event to the NDMF change
// stream at a time, after a mutation has left the scene in a consistent state.
public readonly struct ObjectChangeEventStream(ObjectChangeKind kind,int id)
{
    public int length=>1;
    public ObjectChangeKind GetEventType(int index)=>index==0?kind:throw new IndexOutOfRangeException();
    int Get(int index,ObjectChangeKind expected)=>GetEventType(index)==expected?id:throw new InvalidOperationException();
    public void GetCreateGameObjectHierarchyEvent(int index,out CreateGameObjectHierarchyEventArgs data)=>data=new(Get(index,ObjectChangeKind.CreateGameObjectHierarchy));
    public void GetChangeGameObjectStructureHierarchyEvent(int index,out ChangeGameObjectStructureHierarchyEventArgs data)=>data=new(Get(index,ObjectChangeKind.ChangeGameObjectStructureHierarchy));
    public void GetChangeGameObjectStructureEvent(int index,out ChangeGameObjectStructureEventArgs data)=>data=new(Get(index,ObjectChangeKind.ChangeGameObjectStructure));
    public void GetChangeGameObjectParentEvent(int index,out ChangeGameObjectParentEventArgs data)=>data=new(Get(index,ObjectChangeKind.ChangeGameObjectParent));
    public void GetChangeGameObjectOrComponentPropertiesEvent(int index,out ChangeGameObjectOrComponentPropertiesEventArgs data)=>data=new(Get(index,ObjectChangeKind.ChangeGameObjectOrComponentProperties));
    public void GetDestroyGameObjectHierarchyEvent(int index,out DestroyGameObjectHierarchyEventArgs data)=>data=new(Get(index,ObjectChangeKind.DestroyGameObjectHierarchy));
    public void GetDestroyAssetObjectEvent(int index,out DestroyAssetObjectEventArgs data)=>data=new(Get(index,ObjectChangeKind.DestroyAssetObject));
    public void GetChangeAssetObjectPropertiesEvent(int index,out ChangeAssetObjectPropertiesEventArgs data)=>data=new(Get(index,ObjectChangeKind.ChangeAssetObjectProperties));
    public void GetUpdatePrefabInstancesEvent(int index,out UpdatePrefabInstancesEventArgs data)=>
        data=new(new NativeArray<int>([Get(index,ObjectChangeKind.UpdatePrefabInstances)],Allocator.Temp).AsReadOnly());
    public void GetChangeChildrenOrderEvent(int index,out ChangeChildrenOrderEventArgs data)=>data=new(Get(index,ObjectChangeKind.ChangeChildrenOrder));
}

public static class ObjectChangeEvents
{
    public delegate void ObjectChangeEventsHandler(ref ObjectChangeEventStream stream);
    public static event ObjectChangeEventsHandler changesPublished;
    internal static void Publish(ObjectChangeKind kind,int id)
    {
        var stream=new ObjectChangeEventStream(kind,id);
        changesPublished?.Invoke(ref stream);
    }
}
