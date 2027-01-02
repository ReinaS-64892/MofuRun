// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using Unilacrum;
using VRC.Dynamics;
using Object = UnityEngine.Object;

namespace MofuRun;

// One editor session per scene. Core supplies the operations that also need
// the source document's component mappings or the active build's settings.
internal abstract partial class EditorContext
{
    [field: ThreadStatic]
    internal static EditorContext Active { get; set; }
    internal static EditorContext Current => Active ?? throw new InvalidOperationException("No active scene");

    internal RenderPass Blits;
    internal RenderPass External;
    internal abstract SceneDocument Scene { get; }
    internal abstract GameObject Root { get; }
    internal abstract IEnumerable<(GameObject Owner,int Id)> SourceNetworkIds();
    internal readonly Dictionary<GameObject,int> GeneratedNetworkIds = new();
    internal readonly Dictionary<string, GameObject> Objects = new();
    readonly Dictionary<int, Object> entities = new();

    internal bool RegisterIdentity(Object obj) => entities.TryAdd(obj.InstanceId, obj);
    internal Object FindEntity(int id) => entities.TryGetValue(id, out var obj) && obj ? obj : null;
    internal abstract void RegisterEntity(Object obj);
    internal abstract void Register(GameObject obj);
    internal abstract void ConvertConstraint(Constraint source, VRCConstraintBase target);
    internal abstract void CopyParticleSettings(ParticleSystem source, ParticleSystem target);
    internal abstract string[] FindAssets(string filter);
}
