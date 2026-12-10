using UnityEngine;
using BeneathTheVeil.Environment;

namespace BeneathTheVeil.Player
{
    /// <summary>
    /// Footsteps paced by actual grounded distance (never when pushing into a wall), silent while paused, travelling,
    /// in cutscenes or recovering. recorded tile walk/run clips (<see cref="FootstepSet"/>), chosen at
    /// random without immediate repeats; the original synthesized stone impacts remain only as a fallback.
    /// </summary>
    [RequireComponent(typeof(FirstPersonController))]
    public sealed class StoneFootsteps : MonoBehaviour
    {
        private FirstPersonController controller;
        private CharacterController character;
        private AudioSource source;
        private AudioClip[] clips, walkClips, runClips;
        private int lastWalk=-1,lastRun=-1;
        private bool wasHalted;
        /// <summary>True when the recorded clip set is in use.</summary>
        public bool UsesRecordedClips => walkClips!=null && runClips!=null;
        /// <summary>The clip most recently played (for checks).</summary>
        public AudioClip LastClip { get; private set; }
        /// <summary>Whether the last footfall was a sprint step.</summary>
        public bool LastWasSprint { get; private set; }
        // clearly audible over music and ambience; sprinting louder and heavier (still scaled by Master
        // and Effects). The recorded tile clips are quiet (RMS about -28 dB, peaks -4 to -13 dB) and Unity's import
        // "Normalize" does nothing without Force To Mono, so loudness-matched copies are made at start (see Loud).
        public const float WalkVolume=.82f,RunVolume=1f;
        /// <summary>Saturation drive of the loudness copies: a little more for sprint steps (heavier, more body).</summary>
        public const float WalkDrive=2.2f,RunDrive=3f;
        private Vector3 lastPosition;
        private float distance;
        private int nextClip;
        private float stride=1.42f;
        /// <summary>Final footstep mix is trimmed by 5 dB while retaining audible impacts.</summary>
        public const float MixReductionDb=-5f, MixGain=.5623413f;
        public const float BaseVolume=.7f*MixGain;
        /// <summary>
        /// A light low-pass on the footstep source only, softening the
        /// highest frequencies while preserving the initial impact, stone texture and low-mid body. No
        /// resonance peak. The clips are untouched. To revert, set <see cref="SoftenFootsteps"/> to false.
        /// </summary>
        public static bool SoftenFootsteps=true;
        public const float SoftenCutoff=7500f,SoftenResonance=1f;
        /// <summary>The footstep low-pass filter (null when the experiment is switched off).</summary>
        public AudioLowPassFilter Softener {get;private set;}
        /// <summary>being still this long re-arms the immediate first step (brief stalls never double-step).</summary>
        public const float RestToRearm=.18f;
        private float stillFor=RestToRearm;
        private readonly System.Collections.Generic.List<AudioClip> madeClips=new System.Collections.Generic.List<AudioClip>();
        /// <summary>The authored source gain before mixer attenuation, for checks.</summary>
        public float SourceVolume => source!=null?source.volume:0;
        public void ResetStride() {lastPosition=transform.position;distance=0;stillFor=RestToRearm;}
        /// <summary>Fraction of the current stride walked since the last footfall (drives HeadBob's phase).</summary>
        public float StrideProgress => Mathf.Clamp01(distance/stride);
        public int PlayedCount { get; private set; }

        private void Start()
        {
            controller=GetComponent<FirstPersonController>();character=GetComponent<CharacterController>();lastPosition=transform.position;
            var sound=new GameObject("Stone footsteps SFX");sound.transform.SetParent(transform,false);
            source=sound.AddComponent<AudioSource>();source.playOnAwake=false;source.spatialBlend=0;source.volume=BaseVolume;
            // Registered with the SFX group, so master/effects settings still scale it.
            BeneathTheVeil.UI.AudioRouting.Configure(source, BeneathTheVeil.UI.AudioBus.Effects, BaseVolume);
            if(SoftenFootsteps){Softener=sound.AddComponent<AudioLowPassFilter>();Softener.cutoffFrequency=SoftenCutoff;Softener.lowpassResonanceQ=SoftenResonance;}
            var reverb=sound.AddComponent<AudioReverbFilter>();reverb.reverbPreset=AudioReverbPreset.User;
            reverb.dryLevel=0;reverb.room=-2200;reverb.roomHF=-1500;reverb.decayTime=1.05f;
            reverb.reflectionsLevel=-2600;reverb.reverbLevel=-2400;reverb.reverbDelay=.035f;
            var set=Resources.Load<FootstepSet>(FootstepSet.ResourcePath);
            if(set!=null && set.IsValid){walkClips=Loud(set.walk,WalkDrive);runClips=Loud(set.run,RunDrive);}
            clips=new AudioClip[4];var random=new System.Random(712);
            for(int n=0;n<clips.Length;n++)
            {
                const int rate=22050;var samples=new float[4410];float low=0;
                for(int i=0;i<samples.Length;i++)
                {
                    float t=i/(float)rate,noise=(float)(random.NextDouble()*2-1);
                    low=Mathf.Lerp(low,noise,.13f);
                    float attack=1-Mathf.Exp(-t*1600);
                    samples[i]=attack*(low*.75f*Mathf.Exp(-t*32)+Mathf.Sin(t*(88+n*5)*Mathf.PI*2)*.21f*Mathf.Exp(-t*45));
                }
                // Normalise each impact so the steps sit clearly above the ambience at the same base level.
                float peak=.001f;foreach(float s in samples) peak=Mathf.Max(peak,Mathf.Abs(s));
                for(int i=0;i<samples.Length;i++) samples[i]*=.92f/peak;
                clips[n]=AudioClip.Create("Original stone step "+n,samples.Length,1,rate,false);clips[n].SetData(samples,0);
            }
        }

        private void LateUpdate()
        {
            Vector3 delta=transform.position-lastPosition;lastPosition=transform.position;delta.y=0;
            var game=GameSession.Active;
            // Pause/menus, elevator travel, cutscenes and recovery cut a ringing step at once; merely stopping lets it finish.
            bool halted=Time.deltaTime<=0 || (game!=null && (game.Travelling || game.Cinematic || game.Recovering || game.Interface.IsModal || game.Player.Suspended));
            if(halted && !wasHalted) Silence();
            wasHalted=halted;
            bool allowed=!halted && controller!=null && controller.ControlsEnabled && !controller.MovementSuspended && !controller.WalkingLocked
                && character.isGrounded;
            float maximumMotion=Mathf.Max(.65f,Time.deltaTime*controller.SprintSpeed*1.5f);
            float speed=delta.magnitude/Mathf.Max(1e-4f,Time.deltaTime);
            // Still = slower than a shuffle (frame-rate independent); a jump in position (teleport) is never a step.
            if(!allowed || speed<.35f || delta.magnitude>maximumMotion)
            {
                distance=0;
                if(!halted) stillFor+=Time.deltaTime; else stillFor=RestToRearm;
                return;
            }
            bool sprinting=speed>4.4f || (stillFor>=RestToRearm && controller.SprintHeld);
            stride=sprinting?1.65f:1.42f;
            if(stillFor>=RestToRearm)
            {
                // the first footfall lands the moment the player starts moving; the stride counts from it.
                stillFor=0;distance=0;Step(sprinting);return;
            }
            stillFor=0;
            distance+=delta.magnitude;
            if(distance<stride) return;
            distance-=stride;
            Step(sprinting);
        }

        private void Step(bool sprinting)
        {
            LastWasSprint=sprinting;
            if(UsesRecordedClips)
            {
                // A random recorded variation (never the same one twice in a row), slight pitch and level variation.
                var pool=sprinting?runClips:walkClips;
                int pick=Pick(pool.Length,sprinting?lastRun:lastWalk);
                if(sprinting) lastRun=pick; else lastWalk=pick;
                // Sprint steps sit a touch lower (heavier); walking keeps the clip's own pitch range.
                source.pitch=sprinting?Random.Range(.92f,.99f):Random.Range(.96f,1.05f);
                LastClip=pool[pick];
                source.PlayOneShot(LastClip,(sprinting?RunVolume:WalkVolume)*Random.Range(.9f,1f));PlayedCount++;
                return;
            }
            // Fallback: sprint steps land harder and lower; walking steps are lighter and a little brighter.
            source.pitch=sprinting?Random.Range(.86f,.94f):Random.Range(.98f,1.08f);
            LastClip=clips[nextClip++%clips.Length];
            source.PlayOneShot(LastClip,sprinting?Random.Range(.95f,1f):Random.Range(.62f,.72f));PlayedCount++;
        }

        /// <summary>
        /// Loudness-matched copies: each clip is peak-normalised and gently saturated (tanh), which lifts its body by about
        /// 8-10 dB without clipping, so every variation lands at the same, clearly audible level. Falls back to the
        /// original clip if its samples cannot be read.
        /// </summary>
        private AudioClip[] Loud(AudioClip[] source,float drive)
        {
            var result=new AudioClip[source.Length];
            for(int c=0;c<source.Length;c++)
            {
                var clip=source[c];result[c]=clip;
                if(clip==null) continue;
                if(clip.loadState!=AudioDataLoadState.Loaded) clip.LoadAudioData();
                var data=new float[clip.samples*clip.channels];
                if(data.Length==0 || !clip.GetData(data,0)) continue;
                float peak=0;foreach(float s in data) peak=Mathf.Max(peak,Mathf.Abs(s));
                if(peak<1e-4f) continue;
                float norm=1f/peak,limit=(float)System.Math.Tanh(drive);
                for(int i=0;i<data.Length;i++) data[i]=.97f*(float)System.Math.Tanh(drive*data[i]*norm)/limit;
                var loud=AudioClip.Create(clip.name+" (loud)",clip.samples,clip.channels,clip.frequency,false);
                loud.SetData(data,0);madeClips.Add(loud);result[c]=loud;
            }
            return result;
        }

        private static int Pick(int count,int previous)
        {
            if(count<=1) return 0;
            if(previous<0) return Random.Range(0,count);
            int pick=Random.Range(0,count-1);
            return pick>=previous && previous>=0 ? pick+1 : pick;
        }

        /// <summary>Silences any step still ringing (pause, elevator, cutscene).</summary>
        public void Silence(){if(source!=null) source.Stop();distance=0;}

        private void OnDestroy() {if(clips!=null) foreach(var clip in clips) if(clip!=null) Destroy(clip);foreach(var clip in madeClips) if(clip!=null) Destroy(clip);}
    }
}
