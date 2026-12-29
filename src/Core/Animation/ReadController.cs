using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEditor.Animations;
using F=Unilacrum.SnapshotField;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    void ReadController(AnimatorController controller,IReadOnlyList<F> data)
    {
        controller.parameters=data.Rows("parameters").Select(p=>new AnimatorControllerParameter
        {
            name=p.Children.TextOf("name"),type=(AnimatorControllerParameterType)p.Children.IntOf("type"),
            defaultBool=p.Children.FlagOf("bool"),defaultFloat=p.Children.FloatOf("float"),defaultInt=p.Children.IntOf("int")
        }).ToArray();
        var layers=data.Rows("layers");
        controller.layers=new AnimatorControllerLayer[layers.Count];
        var tables=new AnimatorState[layers.Count][];
        for(int i=0;i<layers.Count;i++)controller.layers[i]=ReadLayer(layers[i].Children,out tables[i]);
        for(int i=0;i<layers.Count;i++)
        {
            var layer=controller.layers[i];
            int source=layer.syncedLayerIndex;
            if(source<0)continue;
            if(source>=layers.Count || controller.layers[source].syncedLayerIndex>=0 || tables[source].Length!=tables[i].Length)
                throw new InvalidDataException("Invalid synchronized layer source or state count");
            var states=layers[i].Children.Rows("states");
            for(int j=0;j<states.Count;j++)
            {
                var fields=states[j].Children;
                if(fields.FlagOf("motionOverride"))layer.SetOverrideMotion(tables[source][j],tables[i][j].motion);
                if(fields.FlagOf("behaviourOverride"))layer.SetOverrideBehaviours(tables[source][j],tables[i][j].behaviours);
            }
            layer.stateMachine=new AnimatorStateMachine{name=layer.name};
        }
    }

    AnimatorControllerLayer ReadLayer(IReadOnlyList<F> data,out AnimatorState[] table)
    {
        var layer=new AnimatorControllerLayer
        {
            syncedLayerIndex=data.IntOf("syncedLayerIndex",-1),syncedLayerAffectsTiming=data.FlagOf("syncedLayerAffectsTiming"),
            name=data.TextOf("name"),defaultWeight=data.FloatOf("weight"),iKPass=data.FlagOf("ik"),
            blendingMode=(AnimatorLayerBlendingMode)data.IntOf("mode"),avatarMask=PlaybackAsset<AvatarMask>(data.TextOf("mask"))
        };
        StateMachineBehaviour[] Behaviours(IReadOnlyList<F> row) => row.Rows("behaviours")
            .Select(f=>PlaybackAsset<StateMachineBehaviour>(f.GetValue<string>()) ?? throw new InvalidDataException("Null state behaviour")).ToArray();
        var groups=data.Rows("machines");
        var states=data.Rows("states");
        var machines=new AnimatorStateMachine[groups.Count];
        var nodes=new AnimatorState[states.Count];
        var depths=new int[groups.Count];
        for(int i=0;i<machines.Length;i++)
        {
            var entry=groups[i].Children;
            int parent=entry.IntOf("parent",-1);
            var path=i==0 ? data.TextOf("rootMachineName",entry.TextOf("path")) : entry.TextOf("path");
            if(i==0 ? parent!=-1 : parent<0 || parent>=i) throw new InvalidDataException("Invalid state machine hierarchy");
            if(i>0)
            {
                if((depths[i]=depths[parent]+1)>128) throw new InvalidDataException("State machine nesting exceeds 128");
                var prefix=groups[parent].Children.TextOf("path")+".";
                if(path.StartsWith(prefix,StringComparison.Ordinal)) path=path[prefix.Length..];
            }
            var m=machines[i]=new(){name=path,behaviours=Behaviours(entry)};
            if(i==0) layer.stateMachine=m;
            else UnityEditor.ArrayUtility.Add(ref machines[parent].stateMachines,new(m,default));
        }
        layer.stateMachine??=new(){name=layer.name};
        for(int i=0;i<states.Count;i++)
        {
            var entry=states[i].Children;
            var state=nodes[i]=new()
            {
                name=entry.TextOf("name"),tag=entry.TextOf("tag"),
                speed=entry.FloatOf("speed",1),cycleOffset=entry.FloatOf("cycle"),
                mirror=entry.FlagOf("mirror"),iKOnFeet=entry.FlagOf("ik"),writeDefaultValues=entry.FlagOf("writeDefault",true),
                speedParameter=entry.TextOf("speedParam"),timeParameter=entry.TextOf("timeParam"),
                mirrorParameter=entry.TextOf("mirrorParam"),cycleOffsetParameter=entry.TextOf("cycleParam"),
                motion=ReadMotion(entry.Rows("motions")),behaviours=Behaviours(entry)
            };
            state.speedParameterActive=state.speedParameter.Length>0;
            state.timeParameterActive=state.timeParameter.Length>0;
            state.mirrorParameterActive=state.mirrorParameter.Length>0;
            state.cycleOffsetParameterActive=state.cycleOffsetParameter.Length>0;
            machines.At(entry.IntOf("machine"),"machine").AddState(state,default);
        }
        T[] Transitions<T>(IReadOnlyList<F> rows) where T:AnimatorTransitionBase,new() => rows.Select(item=>
        {
            var t=item.Children;
            var result=new T {name=t.TextOf("name")};
            int index=t.IntOf("target",-1);
            switch(t.TextOf("kind"))
            {
                case "state":result.destinationState=nodes.At(index,"state");break;
                case "entry":result.destinationStateMachine=machines.At(index,"machine");break;
                case "exit":result.isExit=true;break;
                default:throw new InvalidDataException("Unknown animator transition kind");
            }
            result.conditions=t.Rows("conditions").Select(c=>new AnimatorCondition(
                (AnimatorConditionMode)c.Children.IntOf("mode"),c.Children.TextOf("parameter"),c.Children.FloatOf("threshold"))).ToArray();
            if(result is AnimatorStateTransition s)
            {
                s.duration=t.FloatOf("duration");s.offset=t.FloatOf("offset");s.exitTime=t.FloatOf("exitTime");
                s.hasExitTime=t.FlagOf("hasExitTime");s.hasFixedDuration=t.FlagOf("fixedDuration");
                s.interruptionSource=(TransitionInterruptionSource)t.IntOf("interruption");
                s.orderedInterruption=t.FlagOf("ordered");s.canTransitionToSelf=t.FlagOf("self");
            }
            return result;
        }).ToArray();
        for(int i=0;i<machines.Length;i++)
        {
            var m=machines[i];
            var entry=groups[i].Children;
            int initial=entry.IntOf("default",-1);
            m.defaultState=initial<0?null:nodes.At(initial,"default state");
            m.entryTransitions=Transitions<AnimatorTransition>(entry.Rows("entry"));
            m.anyStateTransitions=Transitions<AnimatorStateTransition>(entry.Rows("any"));
            if(i!=0)
                machines[entry.IntOf("parent")].SetStateMachineTransitions(m,Transitions<AnimatorTransition>(entry.Rows("exit")));
        }
        for(int i=0;i<nodes.Length;i++) nodes[i].transitions=Transitions<AnimatorStateTransition>(states[i].Children.Rows("transitions"));
        table=nodes;
        return layer;
    }

    Motion ReadMotion(IReadOnlyList<F> rows)
    {
        if(rows.Count==0)return null;
        var seen=new HashSet<int>();
        Motion Visit(int index,int depth)
        {
            if(depth>128 || !seen.Add(index))throw new InvalidDataException("Invalid blend tree");
            var row=rows.At(index,"motion").Children;
            int type=row.IntOf("type",-1);
            if(type<0)
            {
                var clip=PlaybackAsset<AnimationClip>(row.TextOf("clip"));
                if(clip && clip.legacy)throw new InvalidDataException($"Legacy clip {clip.name} requires an Animation component");
                return clip;
            }
            var tree=new BlendTree
            {
                name=row.TextOf("name","Blend Tree"),blendType=(BlendTreeType)type,
                useAutomaticThresholds=row.FlagOf("automaticThresholds"),
                blendParameter=row.TextOf("x"),blendParameterY=row.TextOf("y"),m_NormalizedBlendValues=row.FlagOf("normalized")
            };
            var children=row.Rows("children").Select(child=>
            {
                var c=child.Children;
                int n=c.IntOf("index",-1);
                var m=n<0?Array.Empty<F>():rows.At(n,"child motion").Children;
                return new ChildMotion
                {
                    motion=n<0 ? null : Visit(n,depth+1),
                    threshold=c.FloatOf("threshold"),timeScale=m.FloatOf("speed",1),cycleOffset=m.FloatOf("cycle"),mirror=m.FlagOf("mirror"),
                    directBlendParameter=c.TextOf("parameter"),position=new(c.FloatOf("x"),c.FloatOf("y"))
                };
            }).ToArray();
            tree.minThreshold=row.FloatOf("minThreshold",children.Length==0?0:children.Min(c=>c.threshold));
            tree.maxThreshold=row.FloatOf("maxThreshold",children.Length==0?1:children.Max(c=>c.threshold));
            tree.children=children;
            return tree;
        }
        return Visit(0,0);
    }
}
