using System.IO;
using UnityEditor;
using UnityEngine;
using BeneathTheVeil.Presentation;
using BeneathTheVeil.EditorTools.Builder;

namespace BeneathTheVeil.EditorTools
{
    public static class RecordedFractureAudioSetup
    {
        public static void RemoveLegacyAscentSwell()
        {
            var timeline=AssetDatabase.LoadAssetAtPath<UnityEngine.Timeline.TimelineAsset>(AscentTimelineBuilder.TimelinePath);
            int removed=0;
            foreach(var track in timeline.GetOutputTracks())
            {
                var clips=new System.Collections.Generic.List<UnityEngine.Timeline.TimelineClip>(track.GetClips());
                foreach(var clip in clips)
                    if(clip.asset is UnityEngine.Timeline.AudioPlayableAsset audio && audio.clip!=null && audio.clip.name=="sfx_ascent_swell")
                    {timeline.DeleteClip(clip);removed++;}
            }
            EditorUtility.SetDirty(timeline);AssetDatabase.SaveAssets();
            Debug.Log($"[Ending audio correction] Removed {removed} obsolete ascent swell clip(s); Heart hum is the sole ascent tone.");
            if(Application.isBatchMode)EditorApplication.Exit(0);
        }
        [System.Serializable] private class Analysis
        {
            public float breakingImpactTime, breakingPlaybackOffset;
            public RecordedFractureEvent[] events;
        }
        public static void Apply()
        {
            var analysis=JsonUtility.FromJson<Analysis>(File.ReadAllText("Logs/RecordedFractures/score.json"));
            const string path="Assets/Game/Resources/RestorationFractureScore.asset";
            var score=AssetDatabase.LoadAssetAtPath<RecordedFractureScore>(path);
            if(score==null){score=ScriptableObject.CreateInstance<RecordedFractureScore>();AssetDatabase.CreateAsset(score,path);}
            score.cracking=AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Game/Audio/SFX/Restoration/rock_cracking.mp3");
            score.breaking=AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Game/Audio/SFX/Restoration/rock_breaking.mp3");
            score.breakingImpactTime=analysis.breakingImpactTime;score.breakingPlaybackOffset=analysis.breakingPlaybackOffset;
            score.events=analysis.events;
            EditorUtility.SetDirty(score);AssetDatabase.SaveAssets();
            score.originalLiftTopSpeed=AscentTimelineBuilder.LiftTopSpeed;
            EditorUtility.SetDirty(score);AssetDatabase.SaveAssets();
            FinalVisualRefinements.ApplyTowersHeartAscent();
            Debug.Log($"[Recorded score] {score.events.Length} Audio A transients; B offset {score.breakingPlaybackOffset:F6}s; B attack {score.breakingImpactTime:F6}s; visual burst {AscentTiming.Burst:F6}s; lift {AscentTiming.LiftStart:F6}s.");
            EditorApplication.Exit(0);
        }
        public static void Retime()
        {
            FinalVisualRefinements.ApplyTowersHeartAscent();
            Debug.Log($"[Cinematic polish] score anchor {AscentTiming.FractureStart:F3}, burst {AscentTiming.Burst:F3}, lift {AscentTiming.LiftStart:F3}, white {AscentTiming.WhiteEnd:F3}, white hold {AscentTiming.EndingWhiteHold:F3}, duration {AscentTiming.Duration:F3}");
            EditorApplication.Exit(0);
        }
        public static void ExportForAnalysis()
        {
            Directory.CreateDirectory("Logs/RecordedFractures");
            foreach (string name in new[] { "rock_cracking", "rock_breaking" })
            {
                string path=$"Assets/Game/Audio/SFX/Restoration/{name}.mp3";
                var importer=(AudioImporter)AssetImporter.GetAtPath(path);
                var settings=importer.defaultSampleSettings;
                settings.loadType=AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat=AudioCompressionFormat.PCM;
                settings.sampleRateSetting=AudioSampleRateSetting.PreserveSampleRate;settings.preloadAudioData=true;
                importer.defaultSampleSettings=settings;importer.loadInBackground=false;
                importer.SaveAndReimport();
                var clip=AssetDatabase.LoadAssetAtPath<AudioClip>(path);clip.LoadAudioData();
                var data=new float[clip.samples*clip.channels];
                if(!clip.GetData(data,0)) throw new System.InvalidOperationException("Cannot decode "+path);
                using(var stream=new BinaryWriter(File.Create($"Logs/RecordedFractures/{name}.wav")))
                {
                    int bytes=data.Length*2;
                    stream.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));stream.Write(36+bytes);
                    stream.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));stream.Write(16);
                    stream.Write((short)1);stream.Write((short)clip.channels);stream.Write(clip.frequency);
                    stream.Write(clip.frequency*clip.channels*2);stream.Write((short)(clip.channels*2));stream.Write((short)16);
                    stream.Write(System.Text.Encoding.ASCII.GetBytes("data"));stream.Write(bytes);
                    foreach(float sample in data) stream.Write((short)Mathf.RoundToInt(Mathf.Clamp(sample,-1,1)*32767));
                }
                Debug.Log($"[Recorded audio] {name}: {clip.samples} samples/channel, {clip.frequency} Hz, {clip.channels} channels, {clip.length:F6}s");
            }
            AssetDatabase.SaveAssets();EditorApplication.Exit(0);
        }
    }
}
