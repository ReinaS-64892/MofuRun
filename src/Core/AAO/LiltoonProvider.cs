using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Anatawa12.AvatarOptimizer.API;
using Anatawa12.AvatarOptimizer.APIInternal;
using UnityEngine;
using static MofuRun.PlaybackFields;

namespace MofuRun;

// AAO's static registration reads lilConstants from an editor assembly.
// We have the ShaderLab declaration for this particular shader instead.
// Bind directly to the pinned AAO source's variant table and version ceiling.
// A per-shader registration keeps unrelated scenes and versions independent.
internal sealed class LiltoonProvider : ShaderInformation
{
    [UnsafeAccessor(UnsafeAccessorKind.StaticField,Name="guids")]
    static extern ref (string Guid,string Name)[] Variants(LiltoonShaderInformation owner);
    [UnsafeAccessor(UnsafeAccessorKind.StaticField,Name="supportedLiltoon")]
    static extern ref int MaxVersion(LiltoonShaderInformation owner);
    [UnsafeAccessor(UnsafeAccessorKind.Constructor)]
    static extern LiltoonShaderInformation Create(string name);

    readonly LiltoonShaderInformation provider;
    LiltoonProvider(string name)=>provider=Create(name);
    public override ShaderInformationKind SupportedInformationKind=>provider.SupportedInformationKind;
    public override void GetMaterialInformation(MaterialInformationCallback matInfo)=>provider.GetMaterialInformation(matInfo);

    internal static IDisposable Register(Shader shader,bool capturedLiltoon)
    {
        if(!shader.DefaultFloats.TryGetValue(Shader.PropertyToID("_lilToonVersion"),out float version) ||
            version<1 || version!=MathF.Truncate(version) || version>MaxVersion(null))return null;
        foreach(var (guid,name) in Variants(null))
            if((shader.Guid==guid || capturedLiltoon) && shader.name==name)
                return ShaderInformationRegistry.RegisterShaderInformation(shader,new LiltoonProvider(name));
        return null;
    }
}

internal sealed partial class SceneBinding
{
    readonly List<IDisposable> shaderProviders=new();

    void RegisterShaderProviders()
    {
        foreach(var (key,shader) in capturedShaders)
        {
            // Unilacrum.Prefabs does not store the GUID in AvatarShader.
            // Require its editor identifier as well as AAO's name and version.
            bool capturedLiltoon=key.StartsWith("AvatarShader.",StringComparison.Ordinal) &&
                Root.Node.Snapshots.TryGetValue(key,out var source) && source.Fields.Find("guid")==null &&
                source.Fields.TextOf("m_CustomEditorName")=="lilToon.lilToonInspector";
            if(LiltoonProvider.Register(shader,capturedLiltoon) is {} provider)shaderProviders.Add(provider);
        }
    }

    void ReleaseShaderProviders()
    {
        foreach(var provider in shaderProviders)provider.Dispose();
        shaderProviders.Clear();
    }
}
