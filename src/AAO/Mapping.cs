using System;
using nadena.dev.ndmf;
using UnityEngine;

namespace Anatawa12.AvatarOptimizer;

internal class ObjectMappingContext : IExtensionContext
{
    public ObjectMappingContext MappingBuilder => this;
    public void OnActivate(BuildContext context) {}
    public void OnDeactivate(BuildContext context) {}
    public void RecordCopyProperty(UnityEngine.Object from,string source,Component target,string destination) =>
        throw new NotSupportedException($"Cannot copy {source} to {destination}");
}
