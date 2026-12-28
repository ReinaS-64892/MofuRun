// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Runtime.InteropServices;
using net.rs64.TexTransCoreEngineForWgpu;

namespace MofuRun;

public static class WgpuRuntime
{
    private static readonly object Gate = new();
    private static bool initialized;

    // Both the DXC loader and ShaderFinder recursively search the current
    // directory. Only expose the installed TTC files, never the user's assets.
    public static T Open<T>(Func<T> create) where T : TTCEWgpuDevice
    {
        lock (Gate)
        {
            string folder = Path.Combine(AppContext.BaseDirectory, "TexTransCore");
            if (!initialized)
            {
                if (!OperatingSystem.IsLinux() ||
                    !File.Exists(Path.Combine(AppContext.BaseDirectory, "libttce_wgpu_rust_core.so")) ||
                    !File.Exists(Path.Combine(folder, "libdxcompiler.so")))
                    throw new InvalidOperationException("TexTransTool requires TTCE-Wgpu. Run ./build-ttce.sh and rebuild MofuRun on Linux x86_64.");
                if (!File.Exists(Path.Combine(folder, "ColorFill.ttcomp")))
                    throw new FileNotFoundException("Missing TexTransCore shaders", folder);
                if (!HasVulkanDevice())
                    throw new InvalidOperationException("No Vulkan device. Install Mesa Lavapipe and run MofuRun with ./with-lavapipe.sh.");
                // DirectXCompilerContext drops its module before releasing its COM
                // objects. Keep one process-wide reference so Release remains callable.
                NativeLibrary.Load(Path.Combine(folder, "libdxcompiler.so"));
                TTCEWgpuRustCoreDebug.DebugLog += s => Console.Error.WriteLine($"[TTCE-Wgpu] {s}");
                TTCEWgpuRustCoreDebug.LogHandlerInitialize();
                initialized = true;
            }
            string previous = Environment.CurrentDirectory;
            try
            {
                Environment.CurrentDirectory = folder;
                return create();
            }
            finally { Environment.CurrentDirectory = previous; }
        }
    }

    // Upstream unwraps the device request in a non-unwinding FFI call. Detect
    // machines with a loader but no installed/working ICD before entering Rust.
    private static bool HasVulkanDevice()
    {
        try
        {
            var info = new InstanceCreateInfo { Type = 1 }; // VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO
            if (vkCreateInstance(ref info, 0, out var instance) != 0) return false;
            try { return vkEnumeratePhysicalDevices(instance, out var count, 0) == 0 && count > 0; }
            finally { vkDestroyInstance(instance, 0); }
        }
        catch (DllNotFoundException) { return false; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InstanceCreateInfo
    {
        public uint Type;
        public nint Next;
        public uint Flags;
        public nint Application;
        public uint LayerCount;
        public nint Layers;
        public uint ExtensionCount;
        public nint Extensions;
    }

    [DllImport("libvulkan.so.1")]
    private static extern int vkCreateInstance(ref InstanceCreateInfo info, nint allocator, out nint instance);
    [DllImport("libvulkan.so.1")]
    private static extern int vkEnumeratePhysicalDevices(nint instance, out uint count, nint devices);
    [DllImport("libvulkan.so.1")]
    private static extern void vkDestroyInstance(nint instance, nint allocator);
}
