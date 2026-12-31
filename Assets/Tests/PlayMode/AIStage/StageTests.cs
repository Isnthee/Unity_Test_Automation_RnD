#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace EllenQA
{
    public partial class OriginalSceneTests
    {
        [UnityTest, Category("AIStage_Zone3c")] public IEnumerator Zone3c_Columns() => Stage("Zone3c");
        [UnityTest, Category("AIStage_Zone3d")] public IEnumerator Zone3d_CombatAndKey2() => Stage("Zone3d");
        [UnityTest, Category("AIStage_Zone4b")] public IEnumerator Zone4b_BoxAndPad()
        {
            Action<bool,string> check = (ok, reason) => Assert.IsTrue(ok, reason);
            Invoke("BeginPlatform");
            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync("Assets/2DGamekit/Scenes/Zone4.unity");
            yield return null;
            Assert.IsTrue(Read<bool>("Active") && Time.timeScale == 1 && Time.captureDeltaTime == 0, "SETUP Zone4");
            yield return (IEnumerator)Kit("PlatformCondition").GetMethod("Run").Invoke(null, new object[]{check});
            Assert.IsTrue(Read<bool>("Active"), "Unexpected termination " + Read<string>("Result"));
            CollectionAssert.IsEmpty(Read<string[]>("SelectedModels"));
            Debug.Log($"ELLEN_QA GAMEPLAY id=AI-05 completed=True actions={Read<int>("Actions")} models=0");
        }
        [UnityTest, Category("AIStage_Zone4c")] public IEnumerator Zone4c_Hazards() => Stage("Zone4c");
        [UnityTest, Category("AIStage_Zone4f")] public IEnumerator Zone4f_SwitchAndDoor() => Stage("Zone4f");
        [UnityTest, Category("AIStage_Zone4g")] public IEnumerator Zone4g_Key3() => Stage("Zone4g");
        [UnityTest, Category("AIStage_Zone4h")] public IEnumerator Zone4h_ExitToZone2() => Stage("Zone4h");

        static IEnumerator Stage(string name)
        {
            var runner = Kit("StageRunner");
            var spec = RouteSpec.Load();
            var stage = spec.stages.Single(s => s.stage == name);
            int first = name == "Zone4g" ? 11 : stage.index;
            if (name == "Zone4c" && LaunchArguments.Contains("-ellenFromZone4b")) first = 8;
            yield return (IEnumerator)runner.GetMethod("Prepare").Invoke(null, new object[] { name });
            var type = Kit("StageEvidence");
            using (var observation = (IDisposable)Activator.CreateInstance(type, new object[] { name }))
            {
                T Value<T>(string property) => (T)type.GetProperty(property).GetValue(observation);
                var sample = type.GetMethod("Poll");
                runner.GetMethod("StartPolicy").Invoke(null, null);
                Assert.AreEqual("Assets/MLAgents/Models/" + spec.stages[first].model, Read<string>("PolicyPath"));
                var clock = System.Diagnostics.Stopwatch.StartNew();
                double exitAt = -1;
                do
                {
                    yield return null;
                    sample.Invoke(observation, null);
                    if (Value<string>("Failure") != null || Value<bool>("Ready")) break;
                    if (name == "Zone4h" && exitAt < 0 && Value<string[]>("Facts").Contains("exitContact"))
                        exitAt = clock.Elapsed.TotalSeconds;
                    if (exitAt >= 0 && clock.Elapsed.TotalSeconds - exitAt > 12) break;
                } while (Read<bool>("Active") && clock.Elapsed.TotalSeconds < 100);
                string reason = Read<string>("Result") ?? (Value<bool>("Ready") ? "control" : "timeout");
                var facts = Value<string[]>("Facts");
                var history = Read<string[]>("History");
                Debug.Log($"ELLEN_QA SUMMARY {name} result={reason} seen={Value<int>("Seen")} killed={Value<int>("Kills")} facts={string.Join(",",facts)}");
                Assert.IsNull(Value<string>("Failure"), Value<string>("Failure"));
                void Arrived(string fact) => Assert.Contains(fact, facts, $"RUN_FAIL NOT_REACHED {fact} {reason}");
                void Effect(string fact) => Assert.Contains(fact, facts, $"EFFECT_MISSING {fact} {reason}");
                switch (name)
                {
                    case "Zone3c":
                        foreach (var id in new[] { "column1", "column2" })
                        {
                            Arrived(id+"Hit"); Effect(id+"Broken"); Effect(id+"Clear"); Arrived(id+"Passed");
                        }
                        break;
                    case "Zone3d":
                        Arrived("enemy1"); Arrived("kill1");
                        goto case "Zone4g";
                    case "Zone4g":
                        if (name == "Zone4g")
                        {
                            Effect("BridgeSwitch1"); Effect("BridgeSwitch2");
                        }
                        Arrived("pickupContact"); Effect("pickedUp");
                        break;
                    case "Zone4f":
                        Arrived("bulletHit"); Effect("switchEvent"); Effect("switchChanged"); Effect("opened"); Arrived("through");
                        break;
                    case "Zone4h":
                        Arrived("exitContact");
                        Assert.Contains("goalArea", facts, "ROUTE_SIGNAL missed goal area at exit");
                        Assert.AreEqual(1, history.Count(h => h.StartsWith("Zone4h|")), "ROUTE_SIGNAL expected one 4h completion");
                        Effect("zone2");
                        Assert.AreEqual(15, Read<int>("Index"), "ROUTE_SIGNAL Zone2c");
                        CollectionAssert.AreEqual(new[] { "Assets/MLAgents/Models/EllenZone4h.onnx", "Assets/MLAgents/Models/EllenZone2c.onnx" }, Read<string[]>("SelectedModels"));
                        Effect("loaded"); Effect("control");
                        Effect("movedAfterRestore");
                        yield break;
                }
                Assert.AreEqual("stage_goal", reason, "RUN_FAIL " + name);
                var path = spec.stages.Skip(first).Take(stage.index - first + 1).ToArray();
                CollectionAssert.AreEqual(path.Select(x => x.stage).ToArray(), history.Select(h => h.Split('|')[0]).ToArray());
                CollectionAssert.AreEqual(path.Select(x => "Assets/MLAgents/Models/" + x.model).ToArray(), Read<string[]>("SelectedModels"));
                Assert.AreEqual(stage.index, Read<int>("Index"));
                CollectionAssert.AreEquivalent(stage.minimumItems, history.Last().Split('|')[3].Split(','));
            }
        }
    }
}
#endif
