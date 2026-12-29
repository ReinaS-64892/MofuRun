using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor.Animations;
using Unilacrum;
using F=Unilacrum.SnapshotField;
using static MofuRun.PlaybackFields;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    ObjectSnapshot WriteController(AnimatorController controller,string key)
    {
        var clips=new List<F>();
        var parameters=controller.parameters.Select(p=>Row("Parameter",S("name",p.name),I("type",(int)p.type),
            N("float",p.defaultFloat),I("int",p.defaultInt),B("bool",p.defaultBool)));
        var layers=controller.layers.Select(l=>WriteLayer(l,controller.layers,clips)).ToArray();
        return new(key,"AnimatorController",[S("name",controller.name),Vec("parameters","Parameter",parameters),
            Vec("layers","Layer",layers),Vec("clips","PPtr<AnimationClip>",clips)]);
    }

    F WriteLayer(AnimatorControllerLayer layer,AnimatorControllerLayer[] layers,List<F> clips)
    {
        bool sync=layer.syncedLayerIndex>=0;
        var source=sync?layers.At(layer.syncedLayerIndex,"synchronized layer"):layer;
        if(source.syncedLayerIndex>=0)throw new InvalidDataException("Chained synchronized layers");
        var machines=new List<(AnimatorStateMachine Machine,int Parent,string Path)>();
        var states=new List<(AnimatorState State,int Parent)>();
        var stateIds=new Dictionary<AnimatorState,int>();
        var machineIds=new Dictionary<AnimatorStateMachine,int>();
        void Visit(AnimatorStateMachine m,int parent,string path,int depth)
        {
            int i=machines.Count;
            if(!m || depth>128 || !machineIds.TryAdd(m,i))throw new InvalidDataException("Invalid output animator hierarchy");
            machines.Add((m,parent,path));
            foreach(var child in m.states)
            {
                stateIds.Add(child.state,states.Count);
                states.Add((child.state,i));
            }
            foreach(var child in m.stateMachines) Visit(child.stateMachine,i,path+"."+child.stateMachine.name,depth+1);
        }
        Visit(source.stateMachine,-1,layer.name,0);

        F Behaviours(StateMachineBehaviour[] items)=>Vec("behaviours","PPtr<StateMachineBehaviour>",
            // MA MMD layer markers have already been consumed by MMDRelayPass.
            items.Where(b=>b && b is not nadena.dev.modular_avatar.core.ModularAvatarMMDLayerControl).Select(b=>Link("data","StateMachineBehaviour",AssetKey(b))));
        F Transitions(string name,IEnumerable<AnimatorTransitionBase> items)
        {
            var live=items.Where(t=>t && !t.mute).ToArray();
            bool solo=live.Any(t=>t.solo);
            var output=new List<F>();
            foreach(var t in live)
            {
                if(solo && !t.solo)continue;
                string kind;
                int dest;
                if(t.isExit){kind="exit";dest=-1;}
                else if(t.destinationState){kind="state";dest=stateIds[t.destinationState];}
                else if(t.destinationStateMachine){kind="entry";dest=machineIds[t.destinationStateMachine];}
                else continue;
                var s=t as AnimatorStateTransition;
                output.Add(Row("Transition",S("name",t.name),S("kind",kind),I("target",dest),
                    N("duration",s?.duration??0),N("offset",s?.offset??0),N("exitTime",s?.exitTime??0),
                    B("hasExitTime",s?.hasExitTime??false),B("fixedDuration",s?.hasFixedDuration??false),
                    I("interruption",(int)(s?.interruptionSource??0)),B("ordered",s?.orderedInterruption??false),
                    B("self",s?.canTransitionToSelf??false),
                    Vec("conditions","Condition",t.conditions.Select(c=>Row("Condition",I("mode",(int)c.mode),
                        S("parameter",c.parameter),N("threshold",c.threshold))))));
            }
            return Vec(name,"Transition",output);
        }
        F Machine((AnimatorStateMachine Machine,int Parent,string Path) row)
        {
            var m=row.Machine;
            return Row("Machine",S("path",row.Path),I("parent",row.Parent),I("default",m.defaultState?stateIds[m.defaultState]:-1),
                Transitions("entry",m.entryTransitions),Transitions("any",m.anyStateTransitions),
                Transitions("exit",row.Parent<0 ? [] : machines[row.Parent].Machine.GetStateMachineTransitions(m)),Behaviours(m.behaviours));
        }
        F State((AnimatorState State,int Parent) row)
        {
            var s=row.State;
            bool changeMotion=sync && layer.HasOverrideMotion(s);
            var behaviourOverride=sync && layer.HasOverrideBehaviours(s)?layer.GetOverrideBehaviours(s):null;
            var motions=WriteMotion(changeMotion?layer.GetOverrideMotion(s):s.motion,clips,out bool loop);
            var state=Row("State",S("name",s.name),I("machine",row.Parent),S("tag",s.tag),N("speed",s.speed),N("cycle",s.cycleOffset),
                B("mirror",s.mirror),B("ik",s.iKOnFeet),B("writeDefault",s.writeDefaultValues),
                S("speedParam",s.speedParameterActive?s.speedParameter:""),S("timeParam",s.timeParameterActive?s.timeParameter:""),
                S("mirrorParam",s.mirrorParameterActive?s.mirrorParameter:""),S("cycleParam",s.cycleOffsetParameterActive?s.cycleOffsetParameter:""),
                B("loop",loop),motions,Transitions("transitions",s.transitions),Behaviours(behaviourOverride??s.behaviours));
            if(!sync)return state;
            return F.Group("data","State",state.Children.Append(B("motionOverride",changeMotion))
                .Append(B("behaviourOverride",behaviourOverride!=null)));
        }
        var result=Row("Layer",S("name",layer.name),S("rootMachineName",source.stateMachine.name),
            N("weight",layer.defaultWeight),I("mode",(int)layer.blendingMode),B("ik",layer.iKPass),
            Link("mask","AvatarMask",AssetKey(layer.avatarMask)),
            Vec("machines","Machine",machines.Select(Machine)),Vec("states","State",states.Select(State)));
        if(!sync)return result;
        return F.Group("data","Layer",result.Children.Append(I("syncedLayerIndex",layer.syncedLayerIndex))
            .Append(B("syncedLayerAffectsTiming",layer.syncedLayerAffectsTiming)));
    }

    AnimationClip emptyMotion;
    F WriteMotion(Motion motion,List<F> clips,out bool loop)
    {
        bool looping=true;
        var rows=new List<F>();
        var active=new HashSet<Motion>();
        int Visit(Motion m,float speed,float cycle,bool mirror)
        {
            // An empty root tree has no motion. Under another blend tree
            // preserve the child's weight, position and threshold with an
            // empty clip. A negative index is not a valid player child.
            if(!m || m is BlendTree {ChildCount:0})
            {
                if(active.Count==0)return -1;
                m=emptyMotion??=new AnimationClip{name="Empty"};
                speed=1;
            }
            if(active.Count>=128 || !active.Add(m))throw new InvalidDataException("Invalid output blend tree");
            int i=rows.Count;
            rows.Add(null);
            string key="";
            var children=new List<F>();
            var tree=m as BlendTree;
            if(m is AnimationClip clip)
            {
                key=AssetKey(clip);
                clips.Add(Link("data","AnimationClip",key));
                looping &= clip.settings.loopTime;
            }
            else if(tree)
            {
                foreach(var child in tree.children)
                {
                    int id=Visit(child.motion,child.timeScale,child.cycleOffset,child.mirror);
                    children.Add(Row("Child",I("index",id),N("threshold",child.threshold),N("x",child.position.x),
                        N("y",child.position.y),S("parameter",child.directBlendParameter)));
                }
            }
            else throw new NotSupportedException(m.GetType().FullName);
            var fields=new List<F>
            {
                Link("clip","AnimationClip",key),I("type",tree?(int)tree.blendType:-1),
                S("x",tree?.blendParameter),S("y",tree?.blendParameterY),B("normalized",tree?.m_NormalizedBlendValues??false),
                N("speed",speed),N("cycle",cycle),B("mirror",mirror),Vec("children","Child",children)
            };
            if(tree)fields.AddRange([S("name",tree.name),B("automaticThresholds",tree.useAutomaticThresholds),
                N("minThreshold",tree.minThreshold),N("maxThreshold",tree.maxThreshold)]);
            rows[i]=F.Group("data","Motion",fields);
            active.Remove(m);
            return i;
        }
        Visit(motion,1,0,false);
        loop=looping;
        return Vec("motions","Motion",rows);
    }
}
