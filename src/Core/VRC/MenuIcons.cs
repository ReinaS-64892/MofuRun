using System;
using System.IO;
using System.Linq;
using UnityEngine;
using Unilacrum;
using V=Unilacrum.ComponentValue;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // An optional menu image can be supplied on a later build. Keep the
    // external identity through MA's menu copies without inventing pixels.
    const string ExternalIcon="MofuRun.MenuIcon.";

    Texture2D MenuIcon(V pointer)
    {
        if(Field(pointer,"$snapshot") is {} snapshot)
        {
            string key=snapshot.Scalar;
            if(!key.StartsWith(ExternalIcon,StringComparison.Ordinal) || Scene.Textures.ContainsKey(key))
                return (Texture2D)SnapshotTarget(key,typeof(Texture2D));
            var parts=key[ExternalIcon.Length..].Split(':');
            if(parts.Length!=3 || !Guid.TryParseExact(parts[0],"N",out _) ||
                !long.TryParse(parts[1],Invariant,out var id) || !int.TryParse(parts[2],Invariant,out var type))
                throw new InvalidDataException("Invalid external menu icon "+key);
            pointer=V.Reference(id,parts[0],type);
        }
        var reference=new ResourceReference(pointer);
        if(reference.IsNull)return null;
        if(reference.IsLocal)throw new InvalidDataException("Unresolved local menu icon "+reference.FileId);
        if(EmbeddedImage(reference) is {} image)return image;
        string guid=reference.Guid;
        if(MissingOptionalAsset(reference,"menu icon"))return null;
        if(resourceFiles.ContainsKey(guid))return LoadTexture(guid,reference.FileId);
        string alias=FormattableString.Invariant($"{ExternalIcon}{guid}:{reference.FileId}:{reference.Type??3}");
        if(textures.TryGetValue(alias,out var known))return known;
        Console.Error.WriteLine($"[MofuRun] Keeping unresolved expression menu icon {guid}:{reference.FileId}. Supply its image and .meta with --assets.");
        return textures[alias]=new Texture2D(alias);
    }

    void RequireMenuIcons()
    {
        var keys=Root.Node.Snapshots.Values.Where(s=>s.TypeName=="VRCExpressionsMenu").SelectMany(s=>Links(s.Fields));
        foreach(string key in keys)
            if(key.StartsWith(ExternalIcon,StringComparison.Ordinal) && !Scene.Textures.ContainsKey(key))
                throw new InvalidDataException("Missing menu icon for --project-components: "+key);
    }
}
