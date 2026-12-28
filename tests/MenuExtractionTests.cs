using System;
using System.Linq;
using MofuRun;
using nadena.dev.modular_avatar.core;
using nadena.dev.modular_avatar.core.editor;
using nadena.dev.ndmf.vrchat;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Control=VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu.Control;

internal static class MenuExtractionTests
{
    internal static void Verify(Action<bool,string> check)
    {
        Verify(true,check);
        Verify(false,check);
    }
    static void Verify(bool declared,Action<bool,string> check)
    {
        var build=new Build(PlaybackTests.Fixture().Scene);
        var scene=build.Binding;
        VRCAvatarDescriptor descriptor;
        try
        {
            scene.Enter();
            var avatar=scene.Root;
            descriptor=avatar.AddComponent<VRCAvatarDescriptor>();
            avatar.AddComponent<UnityEngine.Animator>();
            descriptor.customExpressions=true;
            if(declared)descriptor.expressionParameters=new VRCExpressionParameters
            {
                parameters=[new(){name="Amount",valueType=VRCExpressionParameters.ValueType.Float}]
            };
            var controls=new VRCExpressionsMenu
            {
                controls=[
                    new(){name="Hat",type=Control.ControlType.Toggle,parameter=new(){name="Clothes"},value=3},
                    new(){name="Face",type=Control.ControlType.SubMenu,subMenu=new(){controls=[
                        new(){name="Smile",type=Control.ControlType.RadialPuppet,subParameters=[new(){name="Amount"}]}]}}
                ]
            };
            var container=MenuExtractor.ExtractSingleLayerMenu(controls,avatar,"Menu");
            container.AddComponent<ModularAvatarMenuInstaller>();
            container.AddComponent<ModularAvatarMenuGroup>();
            var items=container.GetComponentsInChildren<ModularAvatarMenuItem>();
            check(items.Length==2 && !ReferenceEquals(items[0].Control.parameter,controls.controls[0].parameter) &&
                items[1].Control.subMenu==controls.controls[1].subMenu,"Menu extraction clones fields and links child assets");
        }
        finally {scene.Exit();}
        // Use the host's plugin selection and diagnostics for the rebuild.
        // The unfiltered AvatarProcessor also ran TTT on this menu-only scene.
        build.Run(VRChatPlatform.Instance.QualifiedName);
        NdmfExecutionTests.VerifyPasses(check,VRChatPlatform.Instance,false);
        var rebuilt=descriptor.expressionsMenu.controls;
        var hat=rebuilt.Single(c=>c.name=="Hat");
        var face=rebuilt.Single(c=>c.name=="Face").subMenu.controls.Single();
        check(hat.type==Control.ControlType.Toggle && hat.parameter.name=="Clothes" && hat.value==3 &&
            face.type==Control.ControlType.RadialPuppet && face.subParameters.Single().name==(declared?"Amount":""),$"Rebuild extracted menu {hat.type} {hat.parameter.name} {hat.value} {face.type} {face.subParameters.Single().name}");
    }
}
