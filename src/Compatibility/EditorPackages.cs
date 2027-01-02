// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.Dynamics;
using Object = UnityEngine.Object;

namespace MofuRun;

// The host binds these operations to the compiled packages before the first
// editor tick. No loader or plug-in assembly is needed by the compatibility API.
internal abstract class EditorPackages
{
    internal static EditorPackages Current { get; set; }
    [field: ThreadStatic]
    internal static RenderPass Rendering { get; set; }
    internal abstract IReadOnlyList<Assembly> Assemblies { get; }

    internal virtual Object LoadResource(Type type,string path)=>null;
    internal virtual Shader FindShader(string name)=>null;
    internal abstract string PackagePath(string guid);
    internal abstract Object LoadAsset(Type type, string path, string guid);
    internal abstract void InitializeComponent(Component component);
    internal abstract void InitializeEditor(Editor editor);
    internal abstract VisualElement CreateElement(string name);

    internal abstract bool DeferLog(LogType type, string message);
    internal abstract void NotifyObjectUpdate(Object obj);
    internal abstract void FlushChanges();

    internal abstract IEnumerable<GameObject> ResolveAnimationPath(GameObject root, string path);
    internal abstract string RelativePath(Transform root, Transform target);
    internal abstract bool IsReservedParameter(string name);
    internal abstract float ClampParameter(float value, bool integer, int bits, bool flipped);
    internal abstract int CountAffectedTransforms(VRCPhysBoneBase bone, HashSet<Transform> ignored);
}
