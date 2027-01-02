// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Anatawa12.AvatarOptimizer;
using nadena.dev.ndmf;
using Unilacrum;
using Unilacrum.AssetBundle;
using BuildTarget = UnityEditor.BuildTarget;

namespace MofuRun;

public enum AvatarBuildTarget { PC, Android, IOS }
public enum AvatarBuildDump { None, AvatarOptimizer, ReactiveObjects }

/// <summary>Options for a single build. All file and directory names are local paths.</summary>
public sealed record AvatarBuildOptions
{
    public string? Platform { get; init; }
    public AvatarBuildTarget Target { get; init; }
    public string? ProjectDirectory { get; init; }
    public AvatarImportCache? Imports { get; init; }
    public string? AssetDirectory { get; init; }
    public string? SyncFrom { get; init; }
    public bool TraceAndOptimize { get; init; }
    public string? TraceSettings { get; init; }
    public string? OptimizerSettings { get; init; }
    public string? TraceAreas { get; init; }
    public bool ProjectComponents { get; init; }
    public Action<string>? StageStarted { get; init; }
    /// <summary>Stage, current operation and estimated fraction of the whole build (0 to 1).
    /// Callbacks are serialized and may run on shader compiler workers.</summary>
    public Action<string, string, float>? Progress { get; init; }
    /// <summary>Plugin display name and pass execution time in milliseconds as measured by NDMF.</summary>
    public Action<string, double>? NdmfPassCompleted { get; init; }
    public string? LocalTestRoot { get; init; }
    public bool LocalTest { get; init; }
    /// <summary>Let NDMF remove unsupported components as missing scripts during avatar export.</summary>
    public bool AllowUnsupportedComponents { get; init; }
    public AvatarBundleOptions? AvatarBundle { get; init; }
    public bool PreviewShaders { get; init; }
    bool? surfaceShaders;
    /// <summary>Compile trusted project ShaderLab programs. Defaults to true only for PC Local Test.</summary>
    public bool SurfaceShaders { get => surfaceShaders ?? (LocalTest && Target == AvatarBuildTarget.PC); init => surfaceShaders = value; }
    public AvatarBuildDump Dump { get; init; }

    internal TracingArea Tracing
    {
        get
        {
            if (TraceAreas == null) return TracingArea.None;
            if (BuildLogging.Areas(TraceAreas, out var areas)) return areas;
            throw new ArgumentException("Unknown AAO tracing area.", nameof(TraceAreas));
        }
    }

    /// <summary>Checks option combinations without opening the input or starting a build.</summary>
    public void Validate()
    {
        if (!Enum.IsDefined(Target)) throw new ArgumentOutOfRangeException(nameof(Target));
        if (!Enum.IsDefined(Dump)) throw new ArgumentOutOfRangeException(nameof(Dump));
        if (ProjectDirectory != null && AssetDirectory != null)
            throw new ArgumentException("Specify only one of ProjectDirectory and AssetDirectory.");
        if (LocalTestRoot != null && !LocalTest) throw new ArgumentException("Root selection requires Local Test.");
        if (AllowUnsupportedComponents && !LocalTest && AvatarBundle == null)
            throw new ArgumentException("AllowUnsupportedComponents requires Local Test or an avatar export.");
        if (LocalTest && AvatarBundle != null)
            throw new ArgumentException("Choose either Local Test or an avatar bundle.");
        if (PreviewShaders && !LocalTest && AvatarBundle?.Anonymous != true)
            throw new ArgumentException("Preview shaders require Local Test or an anonymous check.");
        if (SurfaceShaders && !LocalTest && AvatarBundle == null)
            throw new ArgumentException("Surface shaders require Local Test or an avatar export.");
        if ((LocalTest || AvatarBundle != null) && (ProjectDirectory == null ||
            Platform != null && Platform != WellKnownPlatforms.VRChatAvatar30))
            throw new ArgumentException("Avatar export requires a project directory and the VRChat avatar platform.");
        if (LocalTest && Target == AvatarBuildTarget.IOS)
            throw new ArgumentException("iOS Local Test is not supported.");
        if (Target != AvatarBuildTarget.PC && (PreviewShaders || SurfaceShaders))
            throw new ArgumentException("Preview shaders and surface shaders require the PC target.");
        _ = Tracing;
    }
}

/// <summary>Builds avatars using the bundled NDMF tools. Run builds sequentially in a process.</summary>
public static class AvatarBuilder
{
    static AvatarBuilder() => MofuRun.Build.EnsureInitialized();

    public static IEnumerable<(string Guid, string Name)> BuildScripts => ScriptCatalog.BuildScripts;
    public static string DefaultTraceSettings() => SceneBinding.DefaultTraceSettings();

    /// <summary>
    /// Builds a ScenePackage or project prefab into a new .ulac file, preserving license notices.
    /// Local Test and AvatarBundle also accept a .vrca destination and pass the scene to Unilacrum in process.
    /// Returns the requested JSON diagnostic dump, or null when no dump was requested.
    /// </summary>
    public static string? Build(string input, string output, AvatarBuildOptions? options = null)
    {
        options ??= new AvatarBuildOptions();
        options.Validate();
        bool bundle = output.EndsWith(".vrca", StringComparison.OrdinalIgnoreCase);
        if (bundle && options.LocalTest && options.Target == AvatarBuildTarget.Android &&
            !output.EndsWith(".android.vrca", StringComparison.Ordinal))
            throw new ArgumentException("Android Local Test requires a filename ending in .android.vrca.");
        if (bundle && !options.LocalTest && options.AvatarBundle == null)
            throw new ArgumentException("A .vrca destination requires an explicit avatar export mode.");
        var (target, bundleTarget) = options.Target switch
        {
            AvatarBuildTarget.PC => (BuildTarget.StandaloneWindows64, BundleTarget.StandaloneWindows64),
            AvatarBuildTarget.Android => (BuildTarget.Android, BundleTarget.Android),
            AvatarBuildTarget.IOS => (BuildTarget.iOS, BundleTarget.iOS),
            _ => throw new ArgumentOutOfRangeException(nameof(options.Target))
        };
        var progress = options.Progress;
        progress?.Invoke("Import", "Read input", 0);
        ObjectSnapshot syncFrom = null;
        if (options.SyncFrom != null)
        {
#if MA_VRCSDK3_AVATARS_3_11_0_BETA_1_OR_NEWER
            throw new InvalidDataException("--sync-from requires a Legacy build (dotnet run -c Legacy).");
#else
            using var source = File.OpenRead(options.SyncFrom);
            var primary = ScenePackage.Read(source, ScenePackage.ExtendedAvatarSceneLimit).Roots.Single();
            if (!primary.Snapshots.TryGetValue(SceneBinding.ParameterSyncKey, out syncFrom))
                throw new InvalidDataException("--sync-from needs a primary build with MA Sync Parameter Sequence and a blueprint ID.");
#endif
        }

        options.StageStarted?.Invoke("import");
        bool project = options.ProjectDirectory != null;
        SceneDocument scene;
        using (var stream = File.OpenRead(input))
            scene = project && (input.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) ||
                options.LocalTestRoot != null && input.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
                ? ImportCache.Yaml.ReadScene(stream, options.LocalTest ? SceneBinding.WarnMissing : null)
                : ScenePackage.Read(stream, ScenePackage.ExtendedAvatarSceneLimit);
        using var logging = new BuildLogging(options.Tracing, options.Dump == AvatarBuildDump.ReactiveObjects,
            target, options.Dump == AvatarBuildDump.AvatarOptimizer);
        bool captureCubemaps = options.LocalTest || options.PreviewShaders || options.SurfaceShaders;
        bool export = options.AvatarBundle != null;
        progress?.Invoke("Import", "Resolve assets and bind components", .05f);
        var build = new Build(scene, options.ProjectDirectory ?? options.AssetDirectory, project,
            captureCubemapReferences: captureCubemaps, localTestRoot: options.LocalTestRoot, tolerateMissing: options.LocalTest,
            imports: options.Imports, allowUnsupportedComponents: options.AllowUnsupportedComponents)
        {
            NdmfPassCompleted = options.NdmfPassCompleted
        };
        if (options.OptimizerSettings != null) build.Binding.ReadOptimizerSettings(options.OptimizerSettings);
        if (options.TraceSettings != null) build.Binding.ReadTraceSettings(options.TraceSettings);
        options.StageStarted?.Invoke("ndmf");
        progress?.Invoke("NDMF", "Prepare avatar", .2f);
        build.Run(options.Platform, options.ProjectComponents, options.TraceAndOptimize, syncFrom, options.LocalTest,
            avatarBundle: export, preview: options.PreviewShaders, progress: progress);
        var profile = options.AvatarBundle?.Prepare(build.Output.Roots.Single());
        options.StageStarted?.Invoke("materials");
        bool mobileMaterials = bundleTarget.IsMobile() &&
            (options.LocalTest || (bundle && build.Output.Materials.Count != 0));
        string licenses = options.LocalTest || (export && !bundleTarget.IsMobile()) || mobileMaterials
            ? build.Binding.CompileAvatarMaterials(options.PreviewShaders, options.LocalTest, options.SurfaceShaders, progress,
                mobileMaterials, bundleTarget == BundleTarget.iOS ? profile : null) : null;
        scene = build.Output;
        // Reindex wire edits made by the projection without serializing the
        // scene. Unilacrum validates it in PrefabPlan or ScenePackage.Write.
        options.StageStarted?.Invoke("write");
        progress?.Invoke("Write", "Index scene", .9f);
        var projected = new SceneDocument(scene.Manifest, scene.Data);
        var json = logging.ReadDump();
        progress?.Invoke("Write", bundle ? "Write AssetBundle" : "Write ScenePackage", .94f);
        Func<SceneTexture, TextureBlockFormat, bool, byte[]>? encodeTexture = null;
        if (bundle && bundleTarget.IsMobile() && !TextureBlockEncoder.NativeAvailable)
        {
            // Share the managed ASTC fallback between export and Local Test.
            encodeTexture = (image, format, _) => TexturePixels.Encode(image.Width, image.Height,
                image.MipCount, (UnityEngine.TextureFormat)format,
                System.Runtime.InteropServices.MemoryMarshal.Cast<byte, UnityEngine.Color32>(image.Rgba32), !image.Linear);
        }
        if (bundle && profile != null)
        {
            profile.EncodeTexture = encodeTexture;
            WriteOutput(input, output, stream =>
                AvatarBundleWriter.Write(stream, projected, profile, bundleTarget), licenses);
        }
        else if (bundle)
        {
            string metadata = Path.Combine(SceneBinding.LocalAvatarDirectory, "local-test.json");
            WriteOutput(input, output, stream =>
                Unilacrum.AssetBundle.LocalAvatarWriter.WriteCompiled(stream, projected, metadata, bundleTarget, encodeTexture), licenses);
        }
        else
        {
            using var buffer = new MemoryStream();
            ScenePackage.Write(buffer, projected, ScenePackage.ExtendedAvatarSceneLimit);
            WriteOutput(input, output, buffer.WriteTo, licenses);
        }
        progress?.Invoke("Complete", "Build finished", 1);
        return json;
    }

    static void WriteOutput(string input,string output,Action<Stream> write,string licenses)
    {
        const string suffix=".licenses.txt";
        bool includeNotices=File.Exists(input+suffix);
        // A pre-existing output or companion file belongs to the caller.
        // Clean up only files this invocation successfully created.
        bool created=false,companion=false;
        try
        {
            using var stream=new FileStream(output,FileMode.CreateNew,FileAccess.Write);
            created=true;
            if(includeNotices || licenses!=null)
            {
                using var notices=new FileStream(output+suffix,FileMode.CreateNew,FileAccess.Write);
                companion=true;
                if(includeNotices)
                {
                    using var source=File.OpenRead(input+suffix);
                    source.CopyTo(notices);
                    if(licenses!=null)notices.WriteByte(10);
                }
                if(licenses!=null)notices.Write(System.Text.Encoding.UTF8.GetBytes(licenses));
            }
            write(stream);
        }
        catch
        {
            if(created)File.Delete(output);
            if(companion)File.Delete(output+suffix);
            throw;
        }
    }
}
