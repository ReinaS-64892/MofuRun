using System;
using System.Collections.Generic;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using VRC.SDKBase;

namespace UnityEngine;

// A clock for explicit Animator.Update calls. No sound device, decoder
// or wall-clock callback runs while importing or building an avatar.
public partial class AudioSource
{
    float delay;
    bool scheduled;
    public bool isPlaying {get; private set;}
    public float time {get; private set;}
    public bool loop {get=>Loop;set=>Loop=value;}
    public bool mute {get=>Mute;set=>Mute=value;}
    public float volume {get=>m_Volume;set=>m_Volume=Math.Clamp(value,0,1);}
    public float pitch {get=>m_Pitch;set=>m_Pitch=Math.Clamp(value,-3,3);}
    public bool playOnAwake {get=>m_PlayOnAwake;set=>m_PlayOnAwake=value;}

    public void Play()=>PlayDelayed(0);
    public void PlayDelayed(float seconds)
    {
        Stop();
        if(!clip || clip.length<=0 || !enabled || !gameObject.activeInHierarchy)return;
        delay=Math.Max(0,seconds);
        scheduled=delay>0;
        isPlaying=!scheduled;
        if(pitch<0)time=clip.length;
    }

    public void Stop()
    {
        scheduled=isPlaying=false;
        time=delay=0;
    }

    internal void AdvanceTime(float delta)
    {
        if(!isPlaying && !scheduled)return;
        if(!clip || clip.length<=0 || !enabled || !gameObject.activeInHierarchy){Stop();return;}
        if(delta<=0)return;
        if(scheduled)
        {
            if(delta<delay){delay-=delta;return;}
            delta-=delay;
            scheduled=false;
            isPlaying=true;
        }
        time+=pitch*delta;
        if(time<0 || time>=clip.length && pitch>=0)
        {
            if(loop)time=Mathf.Repeat(time,clip.length);
            else Stop();
        }
    }
}

internal sealed partial class ControllerSampler
{
    sealed class AudioTarget
    {
        internal AudioSource Source;
        internal int Last=-1;
    }
    readonly Dictionary<VRC_AnimatorPlayAudio,AudioTarget> audioTargets=new();
    readonly Dictionary<AudioSource,float> audioTimes=new();
    readonly HashSet<AudioSource> audioSources=new();
    readonly System.Random audioRandom=new(0);

    // https://creators.vrchat.com/avatars/state-behaviors/#animator-play-audio
    void AudioCue(VRC_AnimatorPlayAudio cue,bool enter,float offset)
    {
        if(!audioTargets.TryGetValue(cue,out var target))
        {
            var source=animator.avatarRoot.Find(cue.SourcePath??"")?.GetComponent<AudioSource>();
            target=new(){Source=source};
            audioTargets.Add(cue,target);
            if(source)audioSources.Add(source);
        }
        var player=target.Source;
        if(!player)return;
        // Account for an exit-time crossing partway through the frame.
        float at=audioTimes.GetValueOrDefault(player);
        if(offset>at)
        {
            player.AdvanceTime(offset-at);
            audioTimes[player]=offset;
        }
        if(!enter)
        {
            if(cue.StopOnExit)player.Stop();
            if(cue.PlayOnExit)player.Play();
            return;
        }
        if(cue.StopOnEnter)player.Stop();
        bool playing=player.isPlaying;
        bool Apply(int option)=>option==0 || option==1 && !playing;
        float Range(Vector2 range)=>range.x==range.y?range.x:Mathf.Lerp(range.x,range.y,audioRandom.NextSingle());
        if(Apply(cue.VolumeApplySettings))player.volume=Range(cue.Volume);
        if(Apply(cue.PitchApplySettings))player.pitch=Range(cue.Pitch);
        if(Apply(cue.LoopApplySettings))player.loop=cue.Loop;
        if(Apply(cue.ClipsApplySettings) && cue.Clips is {Length:>0})
        {
            int count=cue.Clips.Length;
            int index;
            switch(cue.PlaybackOrder)
            {
                case 1 when count>1 && target.Last>=0 && target.Last<count:
                    index=audioRandom.Next(count-1);
                    if(index>=target.Last)index++;
                    break;
                case 2:
                    index=(target.Last+1)%count;
                    break;
                case 3:
                    var parameters=animator.avatarRoot.GetComponent<VRCAvatarDescriptor>()?.expressionParameters;
                    var parameter=parameters?.FindParameter(cue.ParameterName);
                    index=parameter?.valueType==VRCExpressionParameters.ValueType.Int?
                        (int)Parameters.GetValueOrDefault(parameter.name,parameter.defaultValue):0;
                    if((uint)index>=(uint)count)index=0;
                    break;
                default:index=audioRandom.Next(count);break;
            }
            target.Last=index;
            player.clip=cue.Clips[index];
        }
        if(cue.PlayOnEnter)player.PlayDelayed(Math.Clamp(cue.DelayInSeconds,0,60));
    }

    void AdvanceAudio(float delta)
    {
        foreach(var player in audioSources)
            if(player)player.AdvanceTime(delta-audioTimes.GetValueOrDefault(player));
        audioTimes.Clear();
    }
}
