using System;
using System.IO;
using System.Linq;
using Unilacrum;
using Layer=net.rs64.TexTransTool.MultiLayerImage;
using Tuning=net.rs64.TexTransTool.TextureAtlas.FineTuning;
using Priority=net.rs64.TexTransTool.TextureAtlas.IslandSizePriorityTuner;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // Resolve only settings compiled into the pinned TTT runtime. The input
    // cannot load assemblies or select arbitrary constructors by CLR name.
    static readonly Type[] TexTransSettings=
    [
        typeof(Layer.LayerMask),typeof(Layer.IslandSelectAsLayerMask),typeof(Layer.TTTImportedLayerMask),
        typeof(Priority.SetFromMaterial),typeof(Priority.SetFromIslandSelector),
        // V6 data can remain alongside current settings. TTT marks this type
        // obsolete with error=true, so use its fixed name in the pinned assembly.
        typeof(Priority.SetFromMaterial).Assembly.GetType(
            "net.rs64.TexTransTool.TextureAtlas.IslandFineTuner.SizePriority",throwOnError:true),
        typeof(Tuning.Resize),typeof(Tuning.ReferenceCopy),typeof(Tuning.MipMap),
        typeof(Tuning.ColorSpace),typeof(Tuning.Compress),typeof(Tuning.DiscardAlphaChannel),
        typeof(Tuning.MergeTexture),typeof(Tuning.Remove),
#pragma warning disable CS0612 // Legacy TTT scenes can still contain this setting.
        typeof(Tuning.MipMapRemove)
#pragma warning restore CS0612
    ];

    static Type TexTransSetting(Type contract,ComponentValue tag)
    {
        if(Field(tag,"asm")?.Scalar=="net.rs64.tex-trans-tool.runtime" &&
            TexTransSettings.FirstOrDefault(type=>type.Name==Field(tag,"class")?.Scalar &&
                type.Namespace==Field(tag,"ns")?.Scalar && contract.IsAssignableFrom(type)) is {} setting)
            return setting;
        throw new InvalidDataException($"Unsupported TTT managed setting for {contract.Name}");
    }
}
