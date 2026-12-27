using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor.Animations;

namespace UnityEngine;

// Resolve entry and exit edges through the same hierarchy serialized in
// the controller. Synchronized layers only evaluate their source graph.
internal sealed partial class ControllerSampler
{
    readonly HashSet<string> triggers=new(StringComparer.Ordinal);
    readonly HashSet<string> consumed=new(StringComparer.Ordinal);
    readonly StateGraph[] graphs;
    readonly bool[] entered;
    readonly AnimatorState[] previousStates;

    sealed class StateGraph
    {
        readonly AnimatorStateMachine root;
        readonly Dictionary<AnimatorStateMachine,AnimatorStateMachine> parents=new();
        readonly Dictionary<AnimatorState,AnimatorStateMachine> owners=new();

        internal StateGraph(AnimatorStateMachine machine)
        {
            root=machine;
            Visit(root,null,0);
        }

        void Visit(AnimatorStateMachine machine,AnimatorStateMachine parent,int depth)
        {
            if(!machine)return;
            if(depth>128 || !parents.TryAdd(machine,parent))
                throw new InvalidOperationException("Invalid animator state machine hierarchy");
            foreach(var child in machine.states)
                if(child.state)owners.TryAdd(child.state,machine);
            foreach(var child in machine.stateMachines)Visit(child.stateMachine,machine,depth+1);
        }

        AnimatorState Resolve(ControllerSampler sampler,AnimatorStateMachine machine,AnimatorTransitionBase edge=null)
        {
            for(int depth=0;machine && depth<256;depth++)
            {
                if(!edge)edge=sampler.SelectTransition(machine.entryTransitions);
                if(!edge)return Default(machine);
                sampler.Consume(edge);
                if(edge.isExit)
                {
                    var child=machine;
                    machine=parents.GetValueOrDefault(child);
                    if(machine)
                    {
                        edge=sampler.SelectTransition(machine.GetStateMachineTransitions(child));
                        if(!edge)return Default(machine);
                    }
                    else
                    {
                        machine=root;
                        edge=null;
                    }
                }
                else if(edge.destinationState)return edge.destinationState;
                else
                {
                    machine=edge.destinationStateMachine;
                    edge=null;
                }
            }
            throw new InvalidOperationException("Invalid animator transition chain");
        }

        internal AnimatorState Step(ControllerSampler sampler,int index)
        {
            var state=sampler.states[index];
            sampler.entered[index]=!state;
            state??=Resolve(sampler,root);
            if(!state)return null;
            var active=sampler.transitions[index];
            bool blocked=false;
            AnimatorState Find(AnimatorState origin,float phase,AnimatorStateTransition[] edges,bool any=false)
            {
                if(blocked || edges.Length==0)return null;
                bool solo=edges.Any(t=>t && t.solo && !t.mute);
                foreach(var edge in edges)
                {
                    if(!edge || edge.mute || solo && !edge.solo)continue;
                    if(active?.Edge==edge)
                    {
                        if(active.Edge.orderedInterruption){blocked=true;return null;}
                        continue;
                    }
                    if(!edge.canTransitionToSelf && edge.destinationState==origin)continue;
                    if(!sampler.Applies(edge))continue;
                    float wait=0;
                    if(edge.hasExitTime && !sampler.Crosses(index,origin,phase,edge.exitTime,out wait))continue;
                    var next=Resolve(sampler,owners.GetValueOrDefault(origin,root),edge);
                    if(!next)continue;
                    sampler.StartTransition(index,origin,phase,edge,any,wait);
                    return next;
                }
                return null;
            }

            // Any State precedes the interruption queue of the current edge.
            var global=Find(state,sampler.times[index],root.anyStateTransitions,true);
            if(global)return global;
            AnimatorState Source()=>Find(active.Source,active.Phase,active.Source.transitions);
            AnimatorState Destination()=>Find(state,sampler.times[index],state.transitions);
            if(active==null)return Destination()??state;
            return (active.Edge.interruptionSource switch
            {
                TransitionInterruptionSource.Source=>Source(),
                TransitionInterruptionSource.Destination=>Destination(),
                TransitionInterruptionSource.SourceThenDestination=>Source()??Destination(),
                TransitionInterruptionSource.DestinationThenSource=>Destination()??Source(),
                _=>null
            })??state;
        }
    }

    AnimatorTransition SelectTransition(AnimatorTransition[] transitions)
    {
        if(transitions.Length==0)return null;
        bool solo=transitions.Any(t=>t && t.solo && !t.mute);
        return transitions.FirstOrDefault(edge=>edge && !edge.mute && (!solo || edge.solo) && Applies(edge));
    }

    void Consume(AnimatorTransitionBase transition)
    {
        foreach(var condition in transition.conditions)
            if(triggers.Contains(condition.parameter))consumed.Add(condition.parameter);
    }

    void AdvanceStates()
    {
        states.CopyTo(previousStates,0);
        for(int i=0;i<graphs.Length;i++)
            if(graphs[i]!=null)states[i]=graphs[i].Step(this,i);
        // All layers see the same pending triggers. Failed conditions
        // leave them armed for a later update.
        foreach(string trigger in consumed)Parameters[trigger]=0;
        consumed.Clear();
        for(int i=0;i<states.Length;i++)
        {
            states[i]=states[clock[i]];
            entered[i]=entered[clock[i]];
        }
    }
}
