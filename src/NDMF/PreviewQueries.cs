using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading.Tasks;
using UnityEngine;

namespace UnityEditor.Graphs { }

namespace nadena.dev.ndmf.preview
{
    // Build plans declare preview filters even though the build never renders.
    internal abstract class DisabledRenderFilter : IRenderFilter
    {
        public bool IsEnabled(ComputeContext context)=>false;
        public ImmutableList<RenderGroup> GetTargetGroups(ComputeContext context)=>[];
        public Task<IRenderFilterNode> Instantiate(RenderGroup group,IEnumerable<(Renderer,Renderer)> proxyPairs,
            ComputeContext context)=>throw new NotSupportedException("Preview rendering");
    }

    public sealed class TogglablePreviewNode
    {
        public bool IsEnabled {get; private init;}
        public static TogglablePreviewNode Create(Func<string> displayName,string qualifiedName=null,bool initialState=true)=>
            new(){IsEnabled=initialState};
    }

    public static class PreviewQueries
    {
        public static bool Observe(this ComputeContext context,bool value)=>value;
    }
}
