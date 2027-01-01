// SPDX-License-Identifier: AGPL-3.0-or-later
using System.IO;
using UnityEngine;
using nadena.dev.ndmf;

namespace KRT.VRCQuestTools.Ndmf
{
    internal static class NdmfPluginUtility
    {
        internal static void HandleConversionException(System.Exception error) =>
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    internal sealed record NdmfComponentRemoverWarning(System.Type Type,ObjectReference Reference);
    internal sealed record UnsupportedTextureFormatError(TextureFormat Format,UnityEditor.BuildTarget Target,Texture2D[] Textures);
    internal sealed record UnknownTextureFormatError(TextureFormat Format,UnityEditor.BuildTarget Target,Texture2D[] Textures);

    // Keep the two upstream mask failures fatal without loading inspector localization.
    internal sealed record MeshFlipperMaskMissingError(Component Flipper);
    internal sealed record MeshFlipperMaskNotReadableError(Component Flipper,object Texture);
    internal sealed record MissingNetworkIDAssignerWarning;
    internal static class NdmfErrorReport
    {
        internal static void ReportError(NdmfComponentRemoverWarning warning) =>
            Debug.LogWarning($"VQT Converted Avatar removes unsupported {warning.Type.Name} on {warning.Reference.Object?.name}.");
        internal static void ReportError(UnsupportedTextureFormatError error) =>
            Debug.LogWarning($"VQT unsupported texture format {error.Format} on {error.Target}: {string.Join(", ", System.Array.ConvertAll(error.Textures,t=>t.name))}");
        internal static void ReportError(UnknownTextureFormatError error) =>
            Debug.LogWarning($"VQT unknown texture format {error.Format} on {error.Target}: {string.Join(", ", System.Array.ConvertAll(error.Textures,t=>t.name))}");
        internal static void ReportError(MissingNetworkIDAssignerWarning warning) =>
            Debug.LogWarning("VQT found PhysBones without network IDs. Enable Assign Network IDs for consistent IDs across platforms.");
        internal static void ReportError(MeshFlipperMaskMissingError error) =>
            throw new InvalidDataException($"VQT Mesh Flipper on {error.Flipper.name} needs a mask texture.");
        internal static void ReportError(MeshFlipperMaskNotReadableError error) =>
            throw new InvalidDataException($"VQT Mesh Flipper on {error.Flipper.name} needs a readable mask texture.");
    }
}
