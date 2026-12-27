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
            var owner=owners.GetValueOrDefault(state,root);
            var edge=sampler.SelectTransition(root.anyStateTransitions,state,sampler.times[index]) ??
                sampler.SelectTransition(state.transitions,state,sampler.times[index]);
            if(!edge)return state;
            sampler.times[index]=edge.offset;
            sampler.entered[index]=true;
            return Resolve(sampler,owner,edge);
        }
    }

    T SelectTransition<T>(T[] transitions,AnimatorState current=null,float time=0) where T:AnimatorTransitionBase
    {
        if(transitions.Length==0)return null;
        bool solo=transitions.Any(t=>t && t.solo && !t.mute);
        foreach(var edge in transitions)
        {
            if(!edge || edge.mute || solo && !edge.solo)continue;
            if(edge is AnimatorStateTransition state)
            {
                if(!state.canTransitionToSelf && state.destinationState==current)continue;
                if(state.hasExitTime && time<state.exitTime)continue;
            }
            if(Applies(edge))return edge;
        }
        return null;
    }

    void Consume(AnimatorTransitionBase transition)
    {
        foreach(var condition in transition.conditions)
            if(triggers.Contains(condition.parameter))consumed.Add(condition.parameter);
    }

    void AdvanceStates()
    {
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
