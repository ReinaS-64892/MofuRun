// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using UnityEngine.SceneManagement;

namespace UnityEngine;

public enum CameraClearFlags { SolidColor = 2 }
public enum LightType { Directional = 1 }
public enum LightRenderMode { ForceVertex = 2 }
public partial class Light
{
    public LightType type { get; set; }
    public LightRenderMode renderMode { get; set; }
    public Color color { get; set; }
    public float intensity { get; set; }
}

public partial class Camera
{
    public Scene scene { get; set; }
    public bool orthographic { get; set; }
    public float orthographicSize { get; set; }
    public float nearClipPlane { get; set; }
    public float farClipPlane { get; set; }
    public int cullingMask { get; set; } = -1;
    public bool allowHDR { get; set; }
    public bool allowMSAA { get; set; }
    public bool useOcclusionCulling { get; set; }
    public CameraClearFlags clearFlags { get; set; }
    public Color backgroundColor { get; set; }

    // FaceTune requests an orthographic thumbnail of the current expression.
    // Sample base color and alpha on the CPU. No shader or camera callbacks run.
    public void Render()
    {
        if (!orthographic || !(orthographicSize > 0) || clearFlags != CameraClearFlags.SolidColor ||
            !scene.isLoaded || !targetTexture) throw new NotSupportedException("Expected a thumbnail camera");
        int width = targetTexture.width, height = targetTexture.height;
        var depths = new float[width * height];
        Array.Fill(depths, farClipPlane);
        Array.Fill(targetTexture.pixels, targetTexture.Encode(backgroundColor));
        var view = transform.worldToLocalMatrix;
        float scale = height / (2 * orthographicSize);
        foreach (var renderer in scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Renderer>()))
        {
            if (!renderer.enabled || renderer.forceRenderingOff || (cullingMask & (1 << renderer.gameObject.layer)) == 0)
                continue;
            if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh)
            {
                var baked = new Mesh();
                try
                {
                    skin.BakeMesh(baked);
                    Draw(renderer, baked);
                }
                finally { DestroyImmediate(baked); }
            }
            else if (renderer is MeshRenderer && renderer.GetComponent<MeshFilter>()?.sharedMesh is { } mesh && mesh)
                Draw(renderer, mesh);
        }

        void Draw(Renderer renderer, Mesh mesh)
        {
            var matrix = view * renderer.localToWorldMatrix;
            var points = new Vector3[mesh.vertexCount];
            for (int i = 0; i < points.Length; i++)
            {
                var p = matrix.MultiplyPoint3x4(mesh.vertices[i]);
                points[i] = new(p.x * scale + width * .5f, p.y * scale + height * .5f, p.z);
            }
            var uv = mesh.uv;
            var materials = renderer.sharedMaterials;
            for (int part = 0; part < Math.Min(mesh.subMeshCount, materials.Length); part++)
            {
                var material = materials[part];
                if (!material || mesh.GetTopology(part) != MeshTopology.Triangles) continue;
                var texture = material.mainTexture;
                var tint = material.HasColor("_Color") ? material.GetColor("_Color") : Color.white;
                var factor = material.GetTextureScale("_MainTex");
                var offset = material.GetTextureOffset("_MainTex");
                var indices = mesh.GetTriangles(part);
                for (int i = 2; i < indices.Length; i += 3)
                {
                    int a = indices[i-2], b = indices[i-1], c = indices[i];
                    var v = points[a];
                    var d = points[b] - v;
                    var e = points[c] - v;
                    float det = d.x * e.y - e.x * d.y;
                    if (Math.Abs(det) < 1e-7f) continue;
                    var min = Vector3.Min(v, Vector3.Min(points[b], points[c]));
                    var max = Vector3.Max(v, Vector3.Max(points[b], points[c]));
                    if (max.z < nearClipPlane || min.z > farClipPlane) continue;
                    int xEnd = Math.Min(width, (int)MathF.Ceiling(max.x));
                    int yEnd = Math.Min(height, (int)MathF.Ceiling(max.y));
                    for (int y = Math.Max(0, (int)min.y); y < yEnd; y++)
                    for (int x = Math.Max(0, (int)min.x); x < xEnd; x++)
                    {
                        float px = x + .5f - v.x, py = y + .5f - v.y;
                        float s = (px * e.y - py * e.x) / det;
                        float t = (py * d.x - px * d.y) / det;
                        if (s < 0 || t < 0 || s + t > 1) continue;
                        int index = y * width + x;
                        float z = v.z + s * d.z + t * e.z;
                        if (z < nearClipPlane || z >= depths[index]) continue;
                        var color = tint;
                        if (texture && texture.pixels != null && uv.Length == points.Length)
                        {
                            float u = (1-s-t) * uv[a].x + s * uv[b].x + t * uv[c].x;
                            float w = (1-s-t) * uv[a].y + s * uv[b].y + t * uv[c].y;
                            var texel = texture.Sample(u * factor.x + offset.x, w * factor.y + offset.y);
                            color = new(color.r * texel.r, color.g * texel.g, color.b * texel.b, color.a * texel.a);
                        }
                        if (color.a < .5f) continue;
                        depths[index] = z;
                        targetTexture.pixels[index] = targetTexture.Encode(color);
                    }
                }
            }
        }
    }
}
