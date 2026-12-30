#if UNITY_EDITOR
using System;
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
        // The kit is in Assembly-CSharp. Keep reflection confined to this boundary.
        static Type Session => Type.GetType("Gamekit2D.EllenRun, Assembly-CSharp", true);
        static T Read<T>(string key) => (T)Session.GetProperty(key).GetValue(null);
        internal static string[] LaunchArguments => Read<string[]>("LaunchArguments");
        static void Invoke(string method) => Session.GetMethod(method).Invoke(null, null);

        static Type Kit(string name) => Type.GetType("Gamekit2D." + name + ", Assembly-CSharp", true);
        static int Hp(Component player)
        {
            var hp = player.GetComponent(Kit("Damageable"));
            return (int)hp.GetType().GetProperty("CurrentHealth").GetValue(hp);
        }

        float initialCapture, initialScale;
        int initialKeyboards;
        string focus;

        [SetUp]
        public void SaveTimeSettings()
        {
            initialCapture = Time.captureDeltaTime;
            initialScale = Time.timeScale;
            initialKeyboards = Read<int>("TestKeyboards");
            focus = Read<string>("FocusSettings");
        }

        static void VerifyInventory(InventoryProbe probe, RouteInventory route)
        {
            probe.Sample();
            Assert.IsNull(probe.Failure, probe.Failure);
            if (Read<int>("Completed") <= route.Completed) return;
            var history = Read<string[]>("History");
            for (int i = route.Completed; i < history.Length; i++)
            {
                route.Reach(history[i]);
                Assert.IsNull(route.Failure, route.Failure);
            }
        }

        [UnityTearDown]
        public IEnumerator Close()
        {
            FailureCapture.Freeze();
            Invoke("Stop");
            RestoreEditorMute();
            yield return null;
            Debug.Log($"ELLEN_QA CLEANUP keyboards={initialKeyboards}->{Read<int>("TestKeyboards")} focusRestored={focus == Read<string>("FocusSettings")} scale={Time.timeScale} capture={Time.captureDeltaTime}");
            Assert.IsFalse(Read<bool>("Active"));
            Assert.AreEqual(initialKeyboards, Read<int>("TestKeyboards"));
            Assert.AreEqual(focus, Read<string>("FocusSettings"));
            Assert.AreEqual(initialScale, Time.timeScale);
            Assert.AreEqual(initialCapture, Time.captureDeltaTime, 0.000001f, "Session leaked timing settings");
        }

        [UnityTest, Category("OriginalSmoke")]
        public IEnumerator RealZone1_KeyboardPolicy_ReachesZone2()
        {
            Invoke("Begin");
            yield return SceneManager.LoadSceneAsync("Assets/2DGamekit/Scenes/Zone1.unity");
            var player = GameObject.FindAnyObjectByType(Type.GetType("Gamekit2D.PlayerCharacter, Assembly-CSharp", true)) as Component;
            Assert.IsNotNull(player);
            var start = player.transform.position;
            Assert.AreEqual(initialKeyboards + 1, Read<int>("TestKeyboards"));
            Assert.AreEqual("Assets/MLAgents/Models/EllenZone1.onnx", Read<string>("PolicyPath"));
            var input = GameObject.FindAnyObjectByType(Kit("PlayerInput"));
            var axis = input.GetType().GetField("Horizontal").GetValue(input);
            var value = axis.GetType().GetProperty("Value");
            bool right = false;
            float distance = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (Read<bool>("Active") && SceneManager.GetActiveScene().name == "Zone1" && clock.Elapsed.TotalSeconds < 60)
            {
                if (player && input)
                {
                    right |= (float)value.GetValue(axis) > 0.5f;
                    if (right) distance = Mathf.Max(distance, player.transform.position.x - start.x);
                }
                yield return null;
            }
            Debug.Log($"ELLEN_QA SMOKE right={right} maxDx={distance:F2} completed={Read<string[]>("History").Length} scene={SceneManager.GetActiveScene().path}");
            Assert.IsNull(Read<string>("Result"), "RUN_FAIL " + Read<string>("Result"));
            Assert.IsTrue(right && distance > 2f, "No input or displacement");
            Assert.AreEqual(1, Read<string[]>("History").Length);
            Assert.Greater(Read<int>("Actions"), 0);
            Assert.AreEqual("Assets/2DGamekit/Scenes/Zone2.unity", SceneManager.GetActiveScene().path);
            Assert.AreEqual(1, Read<int>("Index"));
            StringAssert.StartsWith("Zone1|Zone1|5|", Read<string[]>("History")[0]);
        }

        [UnityTest, Category("OriginalKey1")]
        public IEnumerator Zone2b_To_Zone4a_KeepsKey1()
        {
            bool inject = Application.isBatchMode && LaunchArguments.Contains("-ellenRemoveKey1");
            var route = new RouteInventory(RouteSpec.Load());
            using (var probe = new InventoryProbe(route.Spec))
            {
                Invoke("Begin");
                yield return SceneManager.LoadSceneAsync("Assets/2DGamekit/Scenes/Zone1.unity");
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (Read<bool>("Active") && !probe.Arrived && clock.Elapsed.TotalSeconds < 180)
                {
                    VerifyInventory(probe, route);
                    yield return null;
                }
                VerifyInventory(probe, route);
                var history = Read<string[]>("History");
                Assert.IsTrue(probe.Arrived && history.Length >= 7, "ROUTE_INCOMPLETE " + Read<string>("Result"));
                StringAssert.StartsWith("Zone2b|Zone2|", history[6]);
                bool first = probe.AcquiredVisit == 1;
                string path = first ? "First" : "Return";
                Debug.Log($"ELLEN_QA PATH key=Key1 acquired={path} contactVisit={probe.ContactVisit} firstExit={probe.FirstExit} zone3={probe.Zone3Restore} return={probe.ReturnRestore} secondExit={probe.SecondExit}");
                Assert.That(probe.AcquiredVisit, Is.InRange(1, 2), "ITEM_MISSING Key1");
                Assert.AreEqual(probe.AcquiredVisit, probe.ContactVisit, "SETUP Key1 contact missing");
                foreach (string snapshot in new[] { probe.FirstExit, probe.Zone3Restore, probe.ReturnRestore })
                {
                    Assert.IsNotNull(snapshot, "RESTORE_MISSING transition");
                    Assert.AreEqual(first, snapshot.Split(',').Contains("Key1"), "Key1 visit mismatch");
                }
                var args = LaunchArguments;
                if (args.Contains("-ellenFirstKey")) Assert.IsTrue(first, "RUN_FAIL NOT_REACHED First visit");
                if (args.Contains("-ellenReturnKey")) Assert.IsFalse(first, "RUN_FAIL NOT_REACHED Return visit");
                string before = probe.SecondExit;
                Assert.IsNotNull(before, "SETUP missing Zone2 exit");
                Assert.IsTrue(before.Split(',').Contains("Key1"), "PRECONDITION_FAILED " + before);
                clock.Restart();
                while (Read<bool>("Active") && !probe.Ready && clock.Elapsed.TotalSeconds < 10)
                    yield return null;
                Assert.IsNotNull(probe.Restored, "RESTORE_TIMEOUT");
                Assert.IsTrue(probe.Ready, "CONTROL_TIMEOUT");
                VerifyInventory(probe, route);
                var required = route.Spec.stages[6].minimumItems;
                CollectionAssert.AreEquivalent(required, before.Split(','), "Inventory at last valid Zone2 sample");
                CollectionAssert.AreEquivalent(required, probe.Restored.Split(','), "Unexpected inventory at restore");
                CollectionAssert.AreEquivalent(required, probe.Snapshot().Split(','), "Unexpected inventory before injection");
                Debug.Log($"ELLEN_QA CONTROL ready={probe.Ready} items={probe.Snapshot()} frame={Time.frameCount}");
                if (inject)
                {
                    probe.Target.GetType().GetMethod("RemoveItem").Invoke(probe.Target, new object[] { "Key1" });
                    Debug.Log($"ELLEN_QA INJECT remove=Key1 frame={Time.frameCount}");
                }
                string actual = probe.Snapshot();
                Debug.Log($"ELLEN_QA KEY1 before={before} restored={probe.Restored} injected={inject} checked={actual}");
                Assert.IsTrue(actual.Split(',').Contains("Key1"), "INVENTORY_LOST Key1 remaining=" + actual);
                CollectionAssert.AreEquivalent(required, actual.Split(','));
            }
        }

        // Leave time for scene loading and cleanup outside the route's 10-minute clock.
        const int JourneySeconds = 600;

        [UnityTest, Category("OriginalJourney"), Timeout((JourneySeconds + 60) * 1000)]
        public IEnumerator OriginalRoute_All16Stages()
        {
            var route = new RouteInventory(RouteSpec.Load());
            using (var probe = new InventoryProbe(route.Spec))
            {
                Invoke("BeginJourney");
                yield return SceneManager.LoadSceneAsync("Assets/2DGamekit/Scenes/Zone1.unity");
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var spec = route.Spec;
                Assert.AreEqual(spec.initialState.hp, Hp(probe.Target), "SETUP initial health");
                Assert.AreEqual(string.Join(",", spec.initialState.items), probe.Snapshot(), "SETUP initial inventory");
                Debug.Log($"ELLEN_QA START hp={Hp(probe.Target)} items={probe.Snapshot()}");
                while (Read<bool>("Active") && clock.Elapsed.TotalSeconds < JourneySeconds)
                {
                    VerifyInventory(probe, route);
                    yield return null;
                }
                VerifyInventory(probe, route);
                double elapsed = clock.Elapsed.TotalSeconds;
                string reason = Read<string>("Result") ?? "timeout";
                var models = Read<string[]>("SelectedModels");
                var paths = spec.sceneSequence.Select(s => $"Assets/2DGamekit/Scenes/{s}.unity").ToArray();
                int recoveries = Read<int>("Recoveries"), resumed = Read<int>("ResumedActions");
                Debug.Log($"ELLEN_QA JOURNEY result={reason} completed={route.Completed} models={models.Length} transitions={probe.Scenes.Count - 1} recoveries={recoveries} resumed={resumed} scenes={string.Join(",", probe.Scenes)}");
                CollectionAssert.AreEqual(paths.Take(probe.Scenes.Count).ToArray(), probe.Scenes, "Scene order");
                CollectionAssert.AreEqual(spec.stages.Take(models.Length).Select(s => "Assets/MLAgents/Models/" + s.model).ToArray(), models, "Model order");
                Assert.AreEqual("success", reason, $"RUN_FAIL completed={route.Completed} reason={reason}");
                Assert.AreEqual(recoveries, resumed, "Missing model action after respawn");
                Assert.IsNull(route.Completion, route.Completion);
                Assert.AreEqual(16, route.Completed);
                Assert.AreEqual(16, models.Length);
                Assert.AreEqual(6, probe.Scenes.Count);
                Assert.IsNotNull(probe.Restored, "RESTORE_TIMEOUT final scene");
                var goal = spec.finalGoal;
                Vector2 pos = Read<Vector2>("LastGoalPosition");
                yield return new WaitForFixedUpdate();
                yield return null;
                Assert.AreEqual(6, probe.Scenes.Count);
                Assert.AreEqual(paths.Last(), SceneManager.GetActiveScene().path);
                Assert.IsTrue(probe.Target, "Missing final player");
                var current = probe.Target.transform.position;
                Debug.Log($"ELLEN_QA FINAL reported={pos} observed={current} hp={Hp(probe.Target)} items={probe.Snapshot()}");
                foreach (Vector2 location in new[] { pos, (Vector2)current })
                {
                    Assert.IsTrue(spec.AtGoal(location, Hp(probe.Target), elapsed), $"Outside final goal or deadline at {location} t={elapsed:F3}");
                }
                Assert.GreaterOrEqual(Hp(probe.Target), goal.minHp);
                CollectionAssert.AreEquivalent(spec.trackedItems, probe.Snapshot().Split(','));
                Assert.IsTrue(probe.Ready, "EFFECT_MISSING final input control");
                DoorTests.VerifyFinalDoor(probe.Target);
            }
        }
    }
}
#endif
