using System.Linq;
using net.rs64.TexTransCoreEngineForUnity;
using net.rs64.TexTransTool;
using net.rs64.TexTransTool.MultiLayerImage;
using net.rs64.TexTransTool.TextureAtlas;
using net.rs64.TexTransTool.TextureAtlas.AAOCode;
using UnityEngine;

namespace MofuRun;

internal static class TexTrans
{
    static TexTrans()
    {
        using var manifest = typeof(TexTrans).Assembly.GetManifestResourceStream("TTT.package.json");
        using var json = System.Text.Json.JsonDocument.Parse(manifest);
        string version = json.RootElement.GetProperty("version").GetString();
        GokouKotori.FBXUVTextureTransfer.Editor.NDMF.TexTransToolCompatibility.Query = () =>
            new(version, UnitySurfaces.SupportsExternalLayers &&
                TTTProjectConfig.instance.TexTransCoreEngineBackend == TTTProjectConfig.TexTransCoreEngineBackendEnum.Wgpu);
        TTTProjectConfig.instance.TexTransCoreEngineBackend = TTTProjectConfig.TexTransCoreEngineBackendEnum.Wgpu;
        FrameMemoEvents.Init();
        YAxisFixedGradientLayer.Init();
        TexTransCoreRuntime.LoadAsset = (guid, type) => type == typeof(Shader)
            ? UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid))
            : null;
        TexTransCoreRuntime.LoadAssetsAtType = type => type == typeof(Shader) && SceneBinding.Active is { } scene
            ? scene.Materials.Values.Select(mat => mat.shader).Where(s => s).Distinct()
            : [];
    }

    internal static void BeginBuild()
    {
        ShaderInformationFromAAO.ShaderInformationRegistering();
        VRCSDKToonLitShaderInformation.Register();
    }

    internal static void EndBuild()
    {
        TTCEWgpuDeviceWithTTT4UnityHolder.EndBuild();
        TTShaderTextureUsageInformationRegistry.s_information.Clear();
        TexTransCoreRuntime.Update();
    }
}
