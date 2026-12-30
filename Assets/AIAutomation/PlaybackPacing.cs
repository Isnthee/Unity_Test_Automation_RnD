#if UNITY_EDITOR
using System;
using System.Globalization;
using System.Threading;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Gamekit2D
{
    // EllenRun keeps a physics step per rendered frame. Pace those frames against a
    // monotonic clock, leaving the model, input sampling, physics and timeScale alone.
    internal sealed class PlaybackPacing : MonoBehaviour
    {
        double speed;
        double lastStep;
        double deadline;
        bool running;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            string[] args = EllenRun.LaunchArguments;
            int i = Array.IndexOf(args, "-ellenSpeed");
            if (i < 0) return;
            string value = args[i + 1];
            double rate = value == "Max" ? 0 : double.Parse(value, CultureInfo.InvariantCulture);
            if (rate != 0 && rate != 0.5 && rate != 1 && rate != 2 && rate != 4)
                throw new ArgumentException("SETUP invalid playback speed");
            if (rate == 0) return;
            var host = new GameObject("EllenQA Playback") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(host);
            host.AddComponent<PlaybackPacing>().speed = rate;
        }

        void LateUpdate()
        {
            if (!EllenRun.Active || !EllenRun.Options.FixedTime)
            {
                running = false;
                return;
            }
            double now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
            double step = Time.fixedTimeAsDouble;
            if (!running)
            {
                running = true;
                lastStep = step;
                deadline = now;
                Debug.Log("ELLEN_QA SPEED target=" + speed.ToString(CultureInfo.InvariantCulture));
                return;
            }
            // Accumulate absolute deadlines to correct timer rounding. Never try to
            // catch up a long loading screen, pause or sustained GPU slowdown.
            deadline += (step - lastStep) / speed;
            lastStep = step;
            double delay = deadline - now;
            if (delay < -0.05 || delay > 0.05) deadline = now;
            else if (delay > 0) Thread.Sleep((int)Math.Ceiling(delay * 1000));
        }
    }
}
#endif
