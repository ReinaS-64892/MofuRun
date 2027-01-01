// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading.Tasks;
using KRT.VRCQuestTools.Components;
using KRT.VRCQuestTools.Models;
using nadena.dev.ndmf.preview;
using UnityEngine;

namespace KRT.VRCQuestTools.Ndmf;

// Configure registers preview filters alongside build passes. No scene view exists in the CLI.
internal abstract class NoPreview : IRenderFilter
{
    public ImmutableList<RenderGroup> GetTargetGroups(ComputeContext context) => [];
    public Task<IRenderFilterNode> Instantiate(RenderGroup group, IEnumerable<(Renderer,Renderer)> proxyPairs,
        ComputeContext context) => throw new NotSupportedException();
}
internal sealed class PlatformGameObjectRemoverFilter : NoPreview {}
internal sealed class VertexColorRemoverFilter : NoPreview {}
internal sealed class MaterialConversionFilter : NoPreview
{
    internal MaterialConversionFilter(AvatarConverterNdmfPhase phase) {}
}
internal sealed class MeshFlipperFilter : NoPreview
{
    internal MeshFlipperFilter(MeshFlipperProcessingPhase phase) {}
}
