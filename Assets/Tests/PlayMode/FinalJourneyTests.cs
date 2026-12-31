using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace EllenQA
{
    // E2E-01 single-policy run. This fixture observes inventory and door state independently.
    public sealed class FinalJourneyTests
    {
        const string Identity = "1645b76e7992a7e87d2047780379e4abf47513a1db52ebd06be2638cad087516";
        static Type Driver => Type.GetType("EllenQA.Final.FinalBridge, Assembly-CSharp", true);
        static T Read<T>(string key) => (T)Driver.GetProperty(key).GetValue(null);
        static void Call(string name) => Driver.GetMethod(name).Invoke(null, null);
        static int Hp(Component p)
        {
            var t = Type.GetType("Gamekit2D.Damageable, Assembly-CSharp", true);
            return (int)t.GetProperty("CurrentHealth").GetValue(p.GetComponent(t));
        }
        static string Arg(string name)
        {
#if UNITY_EDITOR
            var args = OriginalSceneTests.LaunchArguments;
#else
            var args = Environment.GetCommandLineArgs();
#endif
            int i = Array.IndexOf(args, name);
            return i >= 0 && i+1 < args.Length ? args[i+1] : "";
        }
        static string Sha(string path)
        {
            using (var f = File.OpenRead(path))
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
        }

        [UnityTest, Category("FinalJourney"), Timeout(660000)]
        public IEnumerator OriginalRoute_9034()
        {
#if UNITY_EDITOR
            if (Arg("-zeroPort") == "") Assert.Ignore("Use the QA editor launcher or Run-FinalJourney for the signed-off Python model.");
#endif
            string model = Arg("-zeroModel");
            Assert.AreEqual(Identity, Arg("-zeroIdentity"));
            Assert.AreEqual(Identity, Sha(model));
            Assert.IsFalse(Environment.GetCommandLineArgs().Any(a => a == "-noaudio" || a == "-nographics"));
            var spec = RouteSpec.Load();
            var route = new RouteInventory(spec);
            var music = new FinalMusicProbe();
            var paths = spec.sceneSequence.Select(s => "Assets/2DGamekit/Scenes/" + s + ".unity").ToArray();
            var clock = new System.Diagnostics.Stopwatch();
            float initialVolume = AudioListener.volume;
            using (var probe = new InventoryProbe(spec))
            using (var checks = new FinalJourneyChecks(probe, music))
            try
            {
                int count = int.Parse(Arg("-qaVoices"));
                Assert.That(count, Is.InRange(1, 32));
                // Keep the combined output of concurrent players within one player's volume.
                AudioListener.volume = initialVolume / count;
                Call("Begin");
                yield return SceneManager.LoadSceneAsync(paths[0]);
                clock.Start();
                Assert.AreEqual(spec.initialState.hp, Hp(probe.Target));
                Assert.AreEqual(string.Join(",",spec.initialState.items), probe.Snapshot());
                while (Read<string>("Result") == null && clock.Elapsed.TotalSeconds < 600)
                {
                    Assert.AreEqual(1f, Time.timeScale);
                    Assert.AreEqual(0f, Time.captureDeltaTime, .000001f);
                    probe.Sample();
                    Assert.IsNull(probe.Failure, probe.Failure);
                    music.Observe();
                    checks.Poll(Read<int>("Completed"));
                    yield return null;
                }
                double elapsed = clock.Elapsed.TotalSeconds;
                probe.Sample();
                checks.Poll(Read<int>("Completed"));
                string reason = Read<string>("Result") ?? "timeout";
                Debug.Log(FormattableString.Invariant($"FINAL_ROUTE result={reason} elapsed={elapsed:F3} stages={Read<int>("Completed")} actions={Read<int>("Actions")} deaths={Read<int>("Deaths")} forced={Read<int>("Forced")} resumed={Read<int>("Resumed")} mismatches={Read<int>("Mismatches")} arrivals={Read<int>("Arrivals")} graces={Read<int>("Graces")} scenes={Read<string>("SceneOrder")}"));
                Assert.AreEqual("success",reason);
                Assert.IsNull(probe.Failure,probe.Failure);
                Assert.AreEqual(16, Read<int>("Completed"));
                Assert.AreEqual(0, Read<int>("Mismatches"));
                Assert.Greater(Read<int>("Actions"), 0);
                Assert.AreEqual(Read<int>("Recoveries"),Read<int>("Resumed"));
                Assert.AreEqual(31, Read<int>("Items"));
                foreach (var row in Read<string[]>("History"))
                {
                    var f = row.Split('|');
                    int index = int.Parse(f[0]), bits = int.Parse(f[3]);
                    var csv = string.Join(",", spec.trackedItems.Where((key,i) => (bits & (1 << i)) != 0));
                    route.Reach($"{spec.stages[index].stage}|Zone{f[1]}|{f[2]}|{csv}");
                    Assert.IsNull(route.Failure,route.Failure);
                }
                Assert.IsNull(route.Completion,route.Completion);
                music.Verify();
                CollectionAssert.AreEqual(paths, probe.Scenes);
                Assert.IsNotNull(probe.Restored);
                Assert.AreEqual(paths.Last(), SceneManager.GetActiveScene().path);
                Assert.IsTrue(probe.Ready);
                Assert.IsTrue(spec.AtGoal(probe.Target.transform.position,Hp(probe.Target),elapsed));
                CollectionAssert.AreEquivalent(spec.trackedItems,probe.Snapshot().Split(','));
                DoorTests.VerifyFinalDoor(probe.Target);
                Assert.AreEqual(Identity,Sha(model));
                yield return checks.ObserveStopped();
            }
            finally
            {
                FailureCapture.Freeze();
                checks.Report();
                Call("Stop");
                AudioListener.volume = initialVolume;
            }
        }
    }
}
