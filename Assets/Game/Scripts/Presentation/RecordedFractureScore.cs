using UnityEngine;

namespace BeneathTheVeil.Presentation
{
    [System.Serializable]
    public struct RecordedFractureEvent { public float time, intensity; }

    /// <summary>Fixed cinematic score analyzed from the supplied recordings, in their original sample clock.</summary>
    public sealed class RecordedFractureScore : ScriptableObject
    {
        public AudioClip cracking, breaking;
        [Min(0)] public float breakingPlaybackOffset=3.8f;
        [Min(0)] public float breakingImpactTime=.525f;
        [Tooltip("Applied to visual events only; recordings retain their original timing and pitch.")]
        public float visualEventOffset;
        [Range(.1f,2)] public float intensityMultiplier=1;
        [Range(0,1)] public float crackingGain=.45f, breakingGain=.32f;
        [Range(.04f,.5f)] public float schedulingLead=.1f;
        public RecordedFractureEvent[] events=new RecordedFractureEvent[0];
        [Range(.1f,1)] public float maximumSpinMultiplier=.4f;
        public float originalLiftTopSpeed=15.1f;
        [Min(0)] public float levitationRise=.075f, bobAmplitude=.014f;
        [Min(.1f)] public float bobFrequency=1.15f;
        [Min(1)] public int initialWaveParticles=6, initialWaveStreams=2;
        [Tooltip("Hold after full sky/fog brightness, independent of the later white overlay.")]
        [Range(0,2)] public float humWhiteHold=.5f;
        [Range(.2f,3)] public float humFadeDuration=1f;
        [Min(0)] public float endingWhiteHold=2;
        [Min(.1f)] public float endingWhiteFade=1;
        public float ExplosionTime => breakingPlaybackOffset+breakingImpactTime;
        public float SpinDistanceGain => (maximumSpinMultiplier*(32+150*originalLiftTopSpeed)-32)/originalLiftTopSpeed;
        private static RecordedFractureScore current;
        public static RecordedFractureScore Current
        {
            get { if(current==null) current=Resources.Load<RecordedFractureScore>("RestorationFractureScore"); return current; }
        }
    }
}
