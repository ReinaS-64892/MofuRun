using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Anatawa12.AvatarOptimizer;
using Anatawa12.AvatarOptimizer.AnimatorParsersV2;
using Anatawa12.AvatarOptimizer.Processors;
using Anatawa12.AvatarOptimizer.Processors.OptimizationMetrics;
using Anatawa12.AvatarOptimizer.Processors.SkinnedMeshes;
using Anatawa12.AvatarOptimizer.Processors.TraceAndOptimizes;
using nadena.dev.ndmf;
using nadena.dev.ndmf.runtime;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace MofuRun;

// Consume the same callbacks as AAO's editor reports, snapshotting live objects
// before the next optimization pass can modify or destroy them.
internal sealed class OptimizationReport : Anatawa12.AvatarOptimizer.BugReportHelper.Context
{
    readonly List<object> stages = [];
    object configuration;
    string animation;
    object metrics;
    object texturesBefore, texturesAfter;

    static object TextureUsage(GameObject root)
    {
        var uses = from material in root.GetComponentsInChildren<Renderer>(true)
                .SelectMany(r => r.sharedMaterials).Where(m => m).Distinct()
            from property in material.GetTexturePropertyNames()
            let texture = material.GetTexture(property) as Texture2D
            where texture
            group new { material = material.name, property } by texture;
        return uses.Select(group =>
        {
            var t = group.Key;
            long size = 0;
            for (int level = 0; level < t.mipmapCount; level++)
                size += GraphicsFormatUtility.ComputeMipmapSize(Math.Max(1, t.width >> level),
                    Math.Max(1, t.height >> level), t.format);
            return new
            {
                name = t.name, t.width, t.height, mipCount = t.mipmapCount,
                format = t.format.ToString(), srgb = t.isDataSRGB, bytes = size,
                rgbaBytes = 4L * t.pixels.Length, uses = group.ToArray()
            };
        }).ToArray();
    }

    internal void CaptureTexturesBefore(GameObject root) => texturesBefore = TextureUsage(root);

    // AAO keeps the initial snapshot but only logs the final one. Capture at
    // the same boundary, filtering the entries its log also marks as hidden.
    internal void CaptureMetrics(BuildContext context)
    {
        texturesAfter = TextureUsage(context.AvatarRootObject);
        var before = context.GetState<OptimizationMetricsState>().Before;
        if (before == null) return;
        var tracing = Tracing.Enabled;
        try
        {
            Tracing.Enabled &= ~TracingArea.OptimizationMetrics;
            var after = OptimizationMetricsImpl.Capture(context.AvatarRootObject);
            metrics = before.ResultsByKey.Keys
                .Where(k => !k.StartsWith("Hidden", StringComparison.Ordinal) && after.ResultsByKey.ContainsKey(k))
                .Order(StringComparer.Ordinal)
                .ToDictionary(k => k, k => new { before = before.ResultsByKey[k], after = after.ResultsByKey[k] });
        }
        finally { Tracing.Enabled = tracing; }
    }

    public override void AddTraceAndOptimizeStateReport(object build)
    {
        var context = (BuildContext)build;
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

    public override void AnimatorParserResult(object build, object modifications)
    {
        animation = AnimatorParserDebugWindow.CreateText((RootPropModNodeContainer)modifications,
            ((BuildContext)build).AvatarRootObject, detailed: true);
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

    public override void AddGcDebugInfo(Enum position, string text, GameObject root,
        Func<Renderer, object> mesh, IEnumerable<object> info, object animatorState)
    {
        var state = (AnimatorAvatarRootState)animatorState;
        var materials = (IEnumerable<MaterialInformation>)info;
        string Path(Component c) => c ? RuntimeUtil.RelativePath(root, c.gameObject) : null;
        stages.Add(new
        {
            stage = position.ToString(),
            dependencies = text,
            animators = state.AvatarRoots.Where(pair => pair.Key)
                .Select(pair => new { path = Path(pair.Key), bindingRoot = Path(pair.Value) }).ToArray(),
            renderers = root.GetComponentsInChildren<Renderer>(true).Select(renderer =>
            {
                var m = (MeshInfo2)mesh(renderer);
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
            materials = materials.Where(i => i.Material).Select(i => new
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
        metrics,
        textures = new { before = texturesBefore, after = texturesAfter },
        animation,
        stages
    }, new JsonSerializerOptions { WriteIndented = true });
}
