#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace EllenQA
{
    public partial class OriginalSceneTests
    {
        static float Peak(float[] samples)
        {
            float peak = 0;
            foreach (float value in samples) peak = Mathf.Max(peak, Mathf.Abs(value));
            return peak;
        }

        static readonly System.Reflection.PropertyInfo EditorMute = typeof(UnityEditor.EditorUtility)
            .GetProperty("audioMasterMute", System.Reflection.BindingFlags.Static |
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        bool? previousEditorMute;
        void RestoreEditorMute()
        {
            if (!previousEditorMute.HasValue) return;
            bool original = previousEditorMute.Value;
            EditorMute.SetValue(null, original);
            bool restored = (bool)EditorMute.GetValue(null);
            Debug.Log($"ELLEN_QA AUDIO_RESTORE original={original} restored={restored}");
            Assert.AreEqual(original, restored, "Editor mute was not restored");
            previousEditorMute = null;
        }
        readonly System.Collections.Generic.List<string> silentPhases = new System.Collections.Generic.List<string>();
        IEnumerator MeasureMusic(string phase, string zone)
        {
            yield return null;
            yield return null; // The kit hands the previous player off in Start.
            var type = Kit("BackgroundMusicPlayer");
            var players = Object.FindObjectsByType(type).Cast<Behaviour>().Where(p => p.isActiveAndEnabled).ToArray();
            Assert.AreEqual(1, players.Length, "Expected one active music player");
            var owner = players[0];
            var clip = (AudioClip)type.GetField("musicAudioClip").GetValue(owner);
            Assert.IsTrue(clip && clip.name == "MusicGameplay", "Missing gameplay clip");
            var music = owner.GetComponents<AudioSource>().Single(s => s.clip == clip);
            Assert.IsTrue(music.isActiveAndEnabled && music.loop && !music.mute && music.volume > 0, "Music muted or disabled");
            Assert.AreEqual((float)type.GetField("musicVolume").GetValue(owner), music.volume, 0.001f);
            var buffer = new float[1024];
            float source = 0, listener = 0;
            int start = music.timeSamples;
            double dsp = AudioSettings.dspTime;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            do
            {
                yield return null;
                music.GetOutputData(buffer, 0);
                source = Mathf.Max(source, Peak(buffer));
                AudioListener.GetOutputData(buffer, 0);
                listener = Mathf.Max(listener, Peak(buffer));
            } while ((timer.Elapsed.TotalSeconds < 0.20 || source < 0.00001f || listener < 0.00001f) && timer.Elapsed.TotalSeconds < 2);
            var active = Object.FindObjectsByType<AudioSource>().Count(s => s.clip == clip && s.isPlaying);
            var mixer = music.outputAudioMixerGroup.audioMixer;
            mixer.GetFloat("MasterVolume", out float master);
            mixer.GetFloat("MusicVolume", out float gain);
            Debug.Log($"ELLEN_QA OUTPUT phase={phase} focus={Application.isFocused} editorMute={EditorMute?.GetValue(null)} listeners={Object.FindObjectsByType<AudioListener>().Count(a => a.isActiveAndEnabled)} masterDb={master:F2} musicDb={gain:F2} peak={listener:E3}");
            Debug.Log($"ELLEN_QA MUSIC phase={phase} scene={SceneManager.GetActiveScene().name} clip={clip.name} playing={music.isPlaying} active={active} volume={music.volume} muted={music.mute} listenerVolume={AudioListener.volume} samples={start}->{music.timeSamples} dspDelta={AudioSettings.dspTime - dsp:F3} sourcePeak={source:F6} listenerPeak={listener:F6} actions={Read<int>("Actions")}");
            Assert.AreEqual(zone, SceneManager.GetActiveScene().name);
            Assert.IsTrue(AudioSettings.dspTime > dsp && AudioListener.volume > 0 && !AudioListener.pause, "SETUP audio output unavailable");
            Assert.IsTrue(music.isPlaying && music.timeSamples != start, "Music not advancing");
            Assert.AreEqual(1, active, "Duplicate or missing music sources");
            Assert.Greater(source, 0.00001f, "Silent music signal");
            if (listener <= 0.00001f) silentPhases.Add(phase);
        }

        [UnityTest, Category("OriginalMusic")]
        public IEnumerator MusicBeforeDuringAndAfterTransition()
        {
            Assert.IsFalse(Application.isBatchMode, "SETUP run Music in regular Play Mode");
            bool monitor = LaunchArguments.Contains("-ellenMonitorMusic");
            Assert.IsNotNull(EditorMute, "SETUP Editor mute state unavailable");
            bool initial = (bool)EditorMute.GetValue(null);
            Debug.Log($"ELLEN_QA AUDIO_SETUP editorMute={initial} monitor={monitor}");
            if (monitor && initial)
            {
                Assert.IsTrue(EditorMute.CanWrite, "SETUP Editor mute cannot be restored");
                previousEditorMute = initial;
                EditorMute.SetValue(null, false);
            }
            try { yield return MusicSequence(); }
            finally { RestoreEditorMute(); }
        }

        IEnumerator MusicSequence()
        {
            silentPhases.Clear();
            Invoke("BeginMusic");
            yield return SceneManager.LoadSceneAsync("Assets/2DGamekit/Scenes/Zone1.unity");
            yield return MeasureMusic("before", "Zone1");
            Assert.AreEqual(0, Read<int>("Actions"));
            Invoke("StartMusicPolicy");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (Read<bool>("Active") && Read<int>("Actions") < 15 && clock.Elapsed.TotalSeconds < 8)
                yield return null;
            Assert.Greater(Read<int>("Actions"), 0);
            yield return MeasureMusic("during", "Zone1");
            while (Read<bool>("Active") && SceneManager.GetActiveScene().name == "Zone1" && clock.Elapsed.TotalSeconds < 60)
                yield return null;
            Assert.AreEqual("Zone2", SceneManager.GetActiveScene().name, "RUN_FAIL NOT_REACHED Zone2 " + Read<string>("Result"));
            yield return MeasureMusic("transition", "Zone2");
            Invoke("Stop");
            yield return MeasureMusic("stopped", "Zone2");
            Assert.IsFalse((bool)EditorMute.GetValue(null), "SETUP Editor audio muted, listener output not verified");
            Assert.IsEmpty(silentPhases, "Listener output below threshold: " + string.Join(",", silentPhases));
        }
    }
}
#endif
