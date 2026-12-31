using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EllenQA
{
    // Read-only. The kit hands the playback position to a new source during Start.
    internal sealed class FinalMusicProbe
    {
        static readonly string[] Visits = { "Zone1", "Zone2", "Zone3", "Zone2", "Zone4", "Zone2" };
        const float Signal = 0.00001f;
        readonly float[] samples = new float[1024];
        Scene scene;
        AudioSource music;
        int visit, verified, firstFrame, firstSample, previousSample;
        double firstDsp, nextCheck, lastProgress;
        float sourcePeak, listenerPeak;

        float Peak()
        {
            float peak = 0;
            foreach (var sample in samples) peak = Mathf.Max(peak, Mathf.Abs(sample));
            return peak;
        }

        static AudioSource FindMusic()
        {
            AudioSource found = null;
            foreach (var source in Object.FindObjectsByType<AudioSource>())
            {
                if (!source.isPlaying || !source.clip || source.clip.name != "MusicGameplay") continue;
                if (found) return null; // Allow the old source to finish its handoff.
                found = source;
            }
            return found;
        }

        string Evidence()
        {
            string state = music
                ? System.FormattableString.Invariant($"clip={music.clip?.name} playing={music.isPlaying} loop={music.loop} mute={music.mute} volume={music.volume:F3} samples={firstSample}->{music.timeSamples}")
                : "clip=missing_or_duplicate";
            return System.FormattableString.Invariant($"FINAL_MUSIC visit={visit} zone={scene.name} {state} listenerVolume={AudioListener.volume:F3} paused={AudioListener.pause} dspDelta={AudioSettings.dspTime - firstDsp:F3} sourcePeak={sourcePeak:E4} listenerPeak={listenerPeak:E4}");
        }

        public void Observe()
        {
            var current = SceneManager.GetActiveScene();
            if (!current.isLoaded || !current.name.StartsWith("Zone", System.StringComparison.Ordinal)) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (scene != current)
            {
                VerifyVisit();
                scene = current;
                Assert.Less(visit, Visits.Length, "Unexpected extra zone during BGM check");
                Assert.AreEqual(Visits[visit], scene.name, "BGM scene order");
                ++visit;
                firstFrame = Time.frameCount;
                lastProgress = nextCheck = now;
                firstDsp = AudioSettings.dspTime;
                sourcePeak = listenerPeak = 0;
                music = null;
            }
            if (Time.frameCount - firstFrame < 2 || now < nextCheck) return;
            nextCheck = now + (verified == visit ? 0.25 : 0.08);
            if (!music)
            {
                music = FindMusic();
                if (music)
                {
                    firstSample = previousSample = music.timeSamples;
                    firstDsp = AudioSettings.dspTime;
                    sourcePeak = listenerPeak = 0;
                }
            }
            if (music && music.clip && music.clip.name == "MusicGameplay" && music.isActiveAndEnabled &&
                music.isPlaying && music.loop && !music.mute && music.volume > 0 &&
                !AudioListener.pause && AudioListener.volume > 0 && AudioSettings.dspTime > firstDsp &&
                music.timeSamples != previousSample)
            {
                previousSample = music.timeSamples;
                lastProgress = now;
                if (verified == visit) return;
                music.GetOutputData(samples, 0);
                sourcePeak = Mathf.Max(sourcePeak, Peak());
                AudioListener.GetOutputData(samples, 0);
                listenerPeak = Mathf.Max(listenerPeak, Peak());
                if (sourcePeak > Signal && listenerPeak > Signal)
                {
                    verified = visit;
                    Debug.Log(Evidence());
                }
            }
            if (now - lastProgress > 3.0) Assert.Fail(Evidence() + " playback stalled");
        }

        void VerifyVisit()
        {
            if (verified != visit) Assert.Fail(Evidence() + " no verified audio during visit");
        }

        public void Verify()
        {
            VerifyVisit();
            Assert.AreEqual(Visits.Length, verified, "Expected BGM playback across six visits");
        }

        // Each PM-06 phase requires fresh output from the same single advancing track.
        // Never carry a peak or a sample cursor across a phase or a change of scene.
        string phase;
        AudioSource phaseSource;
        int phaseStart;
        double phaseDsp;
        public bool CheckPhase(string name, out string details)
        {
            details = null;
            var source = FindMusic();
            if (!source || !source.isActiveAndEnabled || !source.loop || source.mute || source.volume <= 0 ||
                AudioListener.pause || AudioListener.volume <= 0)
            {
                phaseSource = null;
                return false;
            }
            if (phase != name || phaseSource != source)
            {
                phase = name;
                phaseSource = source;
                phaseStart = source.timeSamples;
                phaseDsp = AudioSettings.dspTime;
                // Prime Unity's sample buffers before checking the next audio block.
                source.GetOutputData(samples, 0);
                AudioListener.GetOutputData(samples, 0);
                return false;
            }
            if (AudioSettings.dspTime <= phaseDsp || source.timeSamples == phaseStart) return false;
            source.GetOutputData(samples, 0);
            float track = Peak();
            AudioListener.GetOutputData(samples, 0);
            float output = Peak();
            if (track <= Signal || output <= Signal) return false;
            details = System.FormattableString.Invariant($"samples={phaseStart}->{source.timeSamples} source={track:E4} listener={output:E4}");
            return true;
        }
    }
}
