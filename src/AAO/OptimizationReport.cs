using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Anatawa12.AvatarOptimizer;
using Anatawa12.AvatarOptimizer.AnimatorParsersV2;
using Anatawa12.AvatarOptimizer.Processors;
using Anatawa12.AvatarOptimizer.Processors.SkinnedMeshes;
using Anatawa12.AvatarOptimizer.Processors.TraceAndOptimizes;
using nadena.dev.ndmf;
using nadena.dev.ndmf.runtime;
using UnityEngine;

namespace MofuRun;

// Consume the same callbacks as AAO's editor reports, snapshotting live objects
// before the next optimization pass can modify or destroy them.
internal sealed class OptimizationReport : Anatawa12.AvatarOptimizer.BugReportHelper.Context
{
    readonly List<object> stages = [];
    object configuration;
    string animation;

    public override void AddTraceAndOptimizeStateReport(BuildContext context)
    {
        var state = context.GetState<TraceAndOptimizeState>();
        var flags = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (var field in typeof(TraceAndOptimizeState).GetFields())
            if (!field.IsStatic && (field.FieldType == typeof(bool) || field.FieldType == typeof(int)))
                flags.Add(field.Name, field.GetValue(state));
        var root = context.AvatarRootObject;
        configuration = new
        {
            flags,
            exclusions = state.Exclusions.Where(x => x).Select(x => RuntimeUtil.RelativePath(root, x))
                .Order(StringComparer.Ordinal).ToArray(),
            preserveBlendShapes = state.PreserveBlendShapes.Where(x => x.Key).Select(x => new
            {
                path = RuntimeUtil.RelativePath(root, x.Key.gameObject),
                names = x.Value.Order(StringComparer.Ordinal).ToArray()
            }).ToArray()
        };
    }

    public override void AnimatorParserResult(BuildContext context, RootPropModNodeContainer modifications)
    {
        animation = AnimatorParserDebugWindow.CreateText(modifications, context.AvatarRootObject, detailed: true);
    }

    static object ShaderInfo(MaterialInformation.ShaderInformationResult result) => result == null ? null : new
    {
        useVertexIndex = result.UseVertexIndex,
        otherUVUsage = result.OtherUVUsage.ToString(),
        textures = result.TextureUsageInformationList?.Select(t => new
        {
            property = t.MaterialPropertyName,
            channel = t.UVChannel.ToString(),
            wrapU = t.WrapModeU?.ToString(),
            wrapV = t.WrapModeV?.ToString()
        }).ToArray()
    };

    public override void AddGcDebugInfo(InternalGcDebugPosition position, string text, GameObject root,
        Func<Renderer, MeshInfo2> mesh, IEnumerable<MaterialInformation> info, AnimatorAvatarRootState state)
    {
        string Path(Component c) => c ? RuntimeUtil.RelativePath(root, c.gameObject) : null;
        stages.Add(new
        {
            stage = position.ToString(),
            dependencies = text,
            animators = state.AvatarRoots.Where(pair => pair.Key)
                .Select(pair => new { path = Path(pair.Key), bindingRoot = Path(pair.Value) }).ToArray(),
            renderers = root.GetComponentsInChildren<Renderer>(true).Select(renderer =>
            {
                var m = mesh(renderer);
                return new
                {
                    path = Path(renderer),
                    type = renderer.GetType().Name,
                    vertices = m?.Vertices.Count,
                    subMeshes = m?.SubMeshes.Count,
                    bones = m?.Bones.Count,
                    blendShapes = m?.BlendShapes.Select(x => x.name).ToArray()
                };
            }).ToArray(),
            materials = info.Where(i => i.Material).Select(i => new
            {
                name = i.Material.name,
                shader = i.Material.shader?.name,
                users = i.UserRenderers.Where(r => r).Select(Path).ToArray(),
                analysis = ShaderInfo(i.DefaultResult),
                fallback = ShaderInfo(i.FallbackResult)
            }).ToArray()
        });
    }

    internal string Serialize() => JsonSerializer.Serialize(new
    {
        formatVersion = 1,
        enabled = stages.Count != 0,
        configuration,
        animation,
        stages
    }, new JsonSerializerOptions { WriteIndented = true });
}
