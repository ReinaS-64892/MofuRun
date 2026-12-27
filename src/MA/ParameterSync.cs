#if !MA_VRCSDK3_AVATARS_3_11_0_BETA_1_OR_NEWER
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using nadena.dev.modular_avatar.core;
using nadena.dev.modular_avatar.core.editor.SyncParameterSequence;
using ParameterType = nadena.dev.modular_avatar.core.editor.SyncParameterSequence.ValueType;
using PrimaryPlatform = nadena.dev.modular_avatar.core.ModularAvatarSyncParameterSequence.Platform;
using UnityEditor;
using Unilacrum;
using VRC.Core;
using static MofuRun.PlaybackFields;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    internal const string ParameterSyncKey="MofuRun.ParameterSync";

    internal void SyncParameters(ObjectSnapshot source,Action run)
    {
        using var library=new ParameterLibrary();
        var component=Root.GetComponentInChildren<ModularAvatarSyncParameterSequence>(true);
        if(!component)
        {
            if(source!=null)throw new InvalidDataException("--sync-from requires MA Sync Parameter Sequence on this avatar.");
            run();
            return;
        }
        var pipeline=Root.GetComponent<PipelineManager>();
        var blueprint=pipeline?.blueprintId;
        if(string.IsNullOrWhiteSpace(blueprint))
        {
            if(source!=null)throw new InvalidDataException("--sync-from requires a blueprint ID.");
            // MA checks for null to skip recording an unassigned avatar.
            if(pipeline)pipeline.blueprintId=null;
            try {run();}
            finally {if(pipeline)pipeline.blueprintId=blueprint;}
            return;
        }
        var target=component.PrimaryPlatform switch
        {
            PrimaryPlatform.PC=>BuildTarget.StandaloneWindows64,
            PrimaryPlatform.Android=>BuildTarget.Android,
            PrimaryPlatform.iOS=>BuildTarget.iOS,
            _=>throw new InvalidDataException("Unknown MA parameter sync primary platform.")
        };
        bool primary=target==EditorUserBuildSettings.activeBuildTarget;
        var store=ParameterInfoStore.Instance;
        if(source!=null)
        {
            var fields=source.Fields;
            if(primary || fields.IntOf("target")!=(int)target)
                throw new InvalidDataException("--sync-from must match the MA primary platform. Select a different --build-target for the secondary build.");
            if(fields.TextOf("blueprintId")!=blueprint)
                throw new InvalidDataException("--sync-from blueprint ID does not match this avatar.");
            var parameters=fields.Rows("parameters").Select(row=>new ParameterDefinition
            {
                Name=row.Children.TextOf("name"),
                ValueType=(ParameterType)row.Children.IntOf("type",-1),
                DefaultValue=row.Children.FloatOf("defaultValue"),
                Saved=row.Children.FlagOf("saved")
            }).ToList();
            if(fields.Find("parameters")==null || parameters.Any(p=>!Enum.IsDefined(p.ValueType) || !float.IsFinite(p.DefaultValue)))
                throw new InvalidDataException("Invalid primary MA parameter record.");
            store.UpdateRecordForPlatform(blueprint,true,new ParameterInfoRecord
                {Target=target,WantedParameters=parameters,ActualParameters=parameters});
        }
        run();
        if(Root.Node.Snapshots.TryGetValue(ParameterSyncKey,out var old))Root.Node.RemoveSnapshot(old);
        if(!primary)return;
        var record=store.GetRecordForBlueprintId(blueprint).PrimaryPlatformRecord;
        if(record==null)throw new InvalidDataException("MA did not record primary parameters.");
        Store(new(ParameterSyncKey,"ParameterSync",[
            S("blueprintId",blueprint),I("target",(int)record.Target),
            Vec("parameters","Parameter",record.ActualParameters.Select(p=>Row("Parameter",
                S("name",p.Name),I("type",(int)p.ValueType),N("defaultValue",p.DefaultValue),B("saved",p.Saved))))
        ]));
    }
}
#endif
