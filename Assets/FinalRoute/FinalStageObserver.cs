using System;
using System.Collections.Generic;
using System.Linq;
using EllenQA.Final;
using UnityEngine;
using UnityEngine.Scripting;

namespace Gamekit2D
{
    // Each observation window starts at the route boundary, not at the beginning of the
    // scene. In particular the bridge switches can fire two stages before the Key3 pickup.
    [Preserve]
    public sealed class FinalStageObserver : IDisposable
    {
        sealed class Window
        {
            internal readonly string Id, Stage;
            internal readonly int First, Last;
            internal readonly string[] Required, Optional;
            internal readonly List<string> Facts = new List<string>();
            internal string Error;
            internal Action Sample, Release;
            internal bool Done;

            internal Window(string id, string stage, int first, int last, string effects, string conditions = "")
            {
                Id = id;
                Stage = stage;
                First = first;
                Last = last;
                Required = ("stageStarted " + effects + " stageComplete").Split(' ');
                Optional = ("stageStarted " + conditions).Trim().Split(' ');
            }

            internal void Mark(string fact, string detail = "")
            {
                if (Done || Facts.Contains(fact)) return;
                Facts.Add(fact);
                Debug.Log($"FINAL_OBS {Id} {fact} frame={Time.frameCount} step={FinalBridge.Actions} {detail}");
            }

            internal void Stop()
            {
                if (Done) return;
                Done = true;
                Release?.Invoke();
                Release = Sample = null;
            }
        }

        readonly Window[] windows = {
            new Window("AI-02", "Zone3c", 4, 4,
                "column1Hit column1Broken column1Clear column1Passed column2Hit column2Broken column2Clear column2Passed"),
            new Window("AI-03", "Zone3d", 5, 5, "enemy1 kill1 pickupContact pickedUp"),
            new Window("AI-07", "Zone4g", 11, 13, "BridgeSwitch1 BridgeSwitch2 pickupContact pickedUp"),
            new Window("AI-06", "Zone4f", 12, 12, "bulletHit switchEvent switchChanged opened through"),
            new Window("PM-02", "Zone4h", 14, 14, "bulletHit switchEvent switchChanged opened through exitContact goalArea")
        };

        [Preserve] public FinalStageObserver() {}
        Window Find(string id) => windows.Single(w => w.Id == id);
        [Preserve] public string[] Facts(string id) => Find(id).Facts.ToArray();
        [Preserve] public string[] Required(string id) => Find(id).Required;
        [Preserve] public string[] Optional(string id) => Find(id).Optional;
        [Preserve] public string Error(string id) => Find(id).Error;

        [Preserve]
        public void Poll()
        {
            if (!FinalBridge.Current) return;
            int at = FinalBridge.Completed;
            foreach (var w in windows)
            {
                if (w.Done || at < w.First) continue;
                try
                {
                    if (w.Sample == null)
                    {
                        if (at > w.First) throw new InvalidOperationException("missed observation window " + w.Stage);
                        var player = PlayerCharacter.PlayerInstance;
                        if (!player || !w.Stage.StartsWith(player.gameObject.scene.name, StringComparison.Ordinal)
                            || SceneController.Transitioning) continue;
                        w.Mark("stageStarted", w.Stage);
                        var stage = new StageEvidence(w.Stage, player, w.Mark);
                        w.Release = stage.Dispose;
                        w.Sample = () => {
                            stage.Poll();
                            if (stage.Failure != null) w.Error = stage.Failure;
                        };
                    }
                    w.Sample();
                    if (at > w.Last)
                    {
                        w.Mark("stageComplete", w.Stage);
                        // The last Zone 4 waypoint starts before the actual
                        // exit trigger. Keep its listener until the scene changes.
                        if (w.Id == "PM-02" && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Zone4")
                            continue;
                        w.Stop();
                    }
                }
                catch (Exception e)
                {
                    w.Error = "SETUP " + e.Message;
                    Debug.Log($"FINAL_OBS {w.Id} {w.Error}");
                    w.Stop();
                }
            }
        }

        [Preserve] public void Dispose()
        {
            foreach (var w in windows) w.Stop();
        }
    }
}
