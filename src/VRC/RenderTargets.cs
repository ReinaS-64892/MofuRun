// SPDX-License-Identifier: AGPL-3.0-or-later
using System.IO;
using System.Linq;
using Unilacrum;
using Unilacrum.AssetBundle;
using Unilacrum.Yaml;
using V=Unilacrum.ComponentValue;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // Earlier camera records predate the physical lens settings. Match
    // the defaults in AAO's Anon scene, leaving authored values intact.
    static V CameraDefault(string name)=>name switch
    {
        "m_Iso"=>V.Text("200"),
        "m_ShutterSpeed"=>V.Text("0.005"),
        "m_Aperture"=>V.Text("16"),
        "m_FocusDistance"=>V.Text("10"),
        "m_BladeCount"=>V.Text("5"),
        "m_Curvature"=>V.Mapping(("x",V.Text("2")),("y",V.Text("11"))),
        "m_BarrelClipping"=>V.Text("0.25"),
        "m_Anamorphism"=>V.Text("0"),
        _=>null
    };

    static V RenderTargetDefault(V data,string name)=>name switch
    {
        "m_IsAlphaChannelOptional" or "m_EnableRandomWrite" or "m_UseDynamicScaleExplicit"=>V.Text("0"),
        "m_ShadowSamplingMode"=>V.Text("2"),
        // Legacy depth buffer selection to player depth/stencil format.
        "m_DepthStencilFormat"=>Field(data,"m_DepthFormat")?.Scalar switch
        {
            "0"=>V.Text("0"), "1"=>V.Text("90"), "2"=>V.Text("92"), "3"=>V.Text("94"),
            _=>null
        },
        _=>null
    };

    // A camera target has allocation and sampler settings, no image payload.
    // All cameras using a given subasset must reference the same allocation.
    string ProjectRenderTarget(string path,ResourceReference link)
    {
        string key="AvatarRenderTexture."+link.Guid+":"+link.FileId.ToString(Invariant);
        if(Root.Node.Snapshots.ContainsKey(key))return key;
        using var input=File.OpenRead(path);
        var doc=UnityYamlFile.Read(input).Documents.SingleOrDefault(d=>d.ClassId==84 && d.FileId==link.FileId)
            ??throw new InvalidDataException("Missing RenderTexture subasset.");
        var fields=V.FromDocument(YamlProtobuf.ToDocument(doc))["RenderTexture"];
        var target=ProjectLayout(key,ComponentLayout.RenderTarget,fields,true,
            _=>throw new InvalidDataException("Unexpected RenderTexture reference."));
        _=new RenderTargetAsset(target,0);
        Store(target);
        return key;
    }
}
