using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Unilacrum;
using nadena.dev.ndmf;
using nadena.dev.ndmf.platform;
using nadena.dev.modular_avatar.core;
using nadena.dev.modular_avatar.core.editor;
using Anatawa12.AvatarOptimizer;
using Anatawa12.AvatarOptimizer.Processors;

namespace MofuRun;

[RunsOnAllPlatforms]
internal class HierarchyPlugin : Plugin<HierarchyPlugin>
{
    protected override void Configure()
    {
        InPhase(BuildPhase.Resolving).Run(PlatformFilterPass.Instance)
            .Then.Run("Early Make Children", ctx => new MakeChildrenProcessor(true).Process(ctx));
        InPhase(BuildPhase.Transforming).Run(MoveToPluginPass.Instance).Then.Run(RemoveVertexColorPass.Instance);
        InPhase(BuildPhase.Optimizing).Run("Make Children", ctx => new MakeChildrenProcessor(false).Process(ctx))
            .Then.Run(RemoveZeroSizedPolygonProcessor.Instance);
    }
}

internal class Build
{
    internal const string RemovePolygon = "b87714a042f7485184e185edd88fec6c";
    internal const string RemoveColor = "dc5f8bfae24244aeaedcd6c2bb7264f9";
    internal const string Filter = "8c8a67d5c01849629fa90c3b2eded93f";
    internal const string Move = "4e6bb6a99e499d2489ccf296662fa3cd";
    internal const string Children = "e669ae62d2734783847b8ab34e452617";
    readonly Dictionary<long, GameObject> objects = new();
    readonly Dictionary<long, Transform> transforms = new();
    readonly GameObject root;

    static Dictionary<string, string> ScriptNames()
    {
        var assembly = typeof(Build).Assembly;
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".cs.meta")))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name));
            while (reader.ReadLine() is string line)
                if (line.StartsWith("guid: ")) { names.Add(line[6..].Trim(), name); break; }
        }
        return names;
    }
    static readonly Dictionary<string, string> Scripts = ScriptNames();

    internal Build(SceneDocument scene)
    {
        if (scene.PrefabInstances.Count != 0 || scene.Roots.Count() != 1)
            throw new InvalidDataException("Expected one flattened avatar root");
        var map = new Dictionary<string, GameObject>();
        foreach (var n in scene.Nodes)
        {
            var obj = new GameObject(n, map);
            map.Add(n.Id, obj);
            if (n.UnityIds() is { } ids)
            {
                objects.Add(ids.GameObject, obj);
                transforms.Add(ids.Transform, obj.transform);
            }
        }
        root = map[scene.Roots.Single().Id];
        foreach (var id in new[] { Filter, Move, Children, RemoveColor, RemovePolygon })
            if (!Scripts.ContainsKey(id)) throw new InvalidDataException($"Missing upstream metadata {id}");
        foreach (var obj in map.Values)
            obj.transform.parent?.gameObject.Children.Add(obj);
        Mesh.Bind(scene, map.Values);
        foreach (var obj in map.Values)
            foreach (var source in obj.Node.Components)
            {
                string guid = Field(source.ScriptReference, "guid")?.Scalar.ToLowerInvariant();
                if (guid == null || !Scripts.TryGetValue(guid, out var name)) continue;
                var fields = source.Properties;
                Component component = guid switch
                {
                    RemovePolygon => obj.Components.OfType<SkinnedMeshRenderer>().Any()
                        ? new RemoveZeroSizedPolygon() : throw new InvalidDataException("Expected skinned mesh"),
                    RemoveColor => new ModularAvatarRemoveVertexColor
                    {
                        Mode = Flag(fields, "Mode") ? ModularAvatarRemoveVertexColor.RemoveMode.DontRemove
                            : ModularAvatarRemoveVertexColor.RemoveMode.Remove
                    },
                    Filter => new ModularAvatarPlatformFilter
                    {
                        Platform = fields["m_platform"].Scalar,
                        ExcludePlatform = Flag(fields, "m_excludePlatform", true)
                    },
                    Move => new ModularAvatarMoveTo
                    {
                        target = new AvatarObjectReference(Target(fields["target"])),
                        matchPosition = Flag(fields, "matchPosition", true),
                        matchRotation = Flag(fields, "matchRotation", true),
                        matchScale = Flag(fields, "matchScale")
                    },
                    Children => Make(fields),
                    _ => throw new NotSupportedException($"{obj.Node.Name}: unsupported script {name}")
                };
                component.gameObject = obj;
                component.Source = source;
                obj.Components.Add(component);
            }
    }

    static ComponentValue Field(ComponentValue v, string key) => v?.Values(key).SingleOrDefault();
    static bool Flag(ComponentValue v, string key, bool fallback = false) => Field(v, key)?.Scalar switch
    {
        null => fallback,
        "0" or "false" => false,
        "1" or "true" => true,
        _ => throw new InvalidDataException(key)
    };
    static long LocalId(ComponentValue value)
    {
        if (Field(value, "guid") is { } guid && guid.Scalar != new string('0', 32)) throw new NotSupportedException("External object reference");
        return value == null ? 0 : long.Parse(value["fileID"].Scalar);
    }
    GameObject Target(ComponentValue value)
    {
        long id = LocalId(Field(value, "targetObject"));
        if (id != 0 && objects.TryGetValue(id, out var obj)) return obj;
        string path = Field(value, "referencePath")?.Scalar;
        if (path == "$$$AVATAR_ROOT$$$") return root;
        if (!string.IsNullOrEmpty(path) && root.Node.Find(path) is { } node) return root.Objects[node.Id];
        throw new InvalidDataException($"Unresolved Move To target {id} {path}");
    }
    MakeChildren Make(ComponentValue fields)
    {
        var result = new MakeChildren { executeEarly = Flag(fields, "executeEarly") };
        var set = result.children.Values;
        void Apply(ComponentValue list, bool remove = false)
        {
            if (list == null) return;
            foreach (var reference in list.Items)
            {
                long id = LocalId(reference);
                if (id == 0) continue;
                if (!transforms.TryGetValue(id, out var t)) throw new InvalidDataException($"Missing transform {id}");
                if (remove) set.Remove(t);
                else set.Add(t);
            }
        }
        void Layer(ComponentValue layer)
        {
            Apply(Field(layer, "removes"), true);
            Apply(Field(layer, "additions"));
        }
        var children = fields["children"];
        Apply(Field(children, "mainSet"));
        if (Field(children, "prefabLayers") is { } layers)
            foreach (var layer in layers.Items) Layer(layer);
        if (Flag(children, "usingOnSceneLayer")) Layer(children["onSceneLayer"]);
        return result;
    }

    internal void Run(string platform)
    {
        var ctx = new BuildContext { AvatarRootObject = root, PlatformProvider = new Platform(platform) };
        var resolver = new PluginResolver(new IPluginInternal[] { InternalPasses.Instance, HierarchyPlugin.Instance }, ctx.PlatformProvider);
        foreach (var step in new BuildStepPlan(resolver).Steps)
        {
            if (step.Kind == BuildStepKind.Complete) break;
            if (step.Kind != BuildStepKind.ExecutePass) throw new NotSupportedException(step.DisplayName);
            var pass = step.Pass;
            Console.Error.WriteLine($"{step.PhaseName} / {pass.Description}");
            if (pass.Skipped) throw new NotSupportedException(pass.Description);
            pass.Execute(ctx);
            if (!root) throw new InvalidDataException("Avatar root was removed");
        }
        foreach (var remover in ctx.GetComponents<ModularAvatarRemoveVertexColor>())
            UnityEngine.Object.DestroyImmediate(remover);
        foreach (var filter in ctx.GetComponents<ModularAvatarPlatformFilter>())
            UnityEngine.Object.DestroyImmediate(filter);
    }

    public static int Main(string[] args)
    {
        if (args.Length is < 2 or > 3)
        {
            Console.Error.WriteLine("MofuRun INPUT OUTPUT [PLATFORM]");
            return 2;
        }
        try
        {
            SceneDocument scene;
            using (var input = File.OpenRead(args[0])) scene = ScenePackage.Read(input, ScenePackage.AvatarSceneLimit);
            new Build(scene).Run(args.Length == 3 ? args[2] : WellKnownPlatforms.Generic);
            using var buffer = new MemoryStream();
            ScenePackage.Write(buffer, scene, ScenePackage.AvatarSceneLimit);
            using var output = new FileStream(args[1], FileMode.CreateNew);
            buffer.WriteTo(output);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.GetBaseException().Message);
            return 1;
        }
    }
}
