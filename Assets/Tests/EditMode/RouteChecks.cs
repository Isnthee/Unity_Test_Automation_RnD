using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace EllenQA
{
    public class RouteChecks
    {
        [Test]
        public void MissingModel()
        {
            var spec = RouteSpec.Load();
            var files = spec.stages.Where(s => s.stage != "Zone4f").Select(s => s.model);
            Assert.AreEqual("MODEL_MISSING Zone4f", spec.CheckModels(files));
        }

        [Test]
        public void OriginalConnections()
        {
            Type Kit(string name) => Type.GetType("Gamekit2D." + name + ", Assembly-CSharp", true);
            object Field(object obj, string name) => obj.GetType().GetField(name).GetValue(obj);
            var expected = new[] { "Zone2", "Zone1,Zone3,Zone3,Zone4,Zone5", "Zone2,Zone2", "Zone2" };
            for (int i = 0; i < 4; ++i)
            {
                var path = $"Assets/2DGamekit/Scenes/Zone{i+1}.unity";
                var scene = EditorSceneManager.OpenPreviewScene(path);
                try
                {
                    Behaviour[] All(string type) => scene.GetRootGameObjects().SelectMany(go =>
                        go.GetComponentsInChildren(Kit(type),true)).Cast<Behaviour>().ToArray();
                    var gates = All("TransitionPoint").Where(g => Field(g,"transitionType").ToString()=="DifferentZone").ToArray();
                    var destinations = gates.Select(g => (string)Field(g,"newSceneName")).ToArray();
                    Debug.Log($"ELLEN_QA DESTINATION scene={scene.name} targets={string.Join(",",destinations)}");
                    CollectionAssert.AreEquivalent(expected[i].Split(','), destinations, path);
                    Assert.IsTrue(gates.All(g => g.enabled && g.gameObject.activeInHierarchy));
                    if (i != 1) continue;
                    var key = All("InventoryItem").Single(c => (string)Field(c,"inventoryKey")=="Key1");
                    Assert.IsTrue(key.enabled && key.gameObject.activeInHierarchy && key.GetComponent<CircleCollider2D>().enabled);
                    var boss = gates.Single(g => (string)Field(g,"newSceneName")=="Zone5");
                    Assert.IsTrue((bool)Field(boss,"requiresInventoryCheck"));
                    CollectionAssert.AreEquivalent(RouteSpec.Load().bossDoorRequiredKeys,
                        (string[])Field(Field(boss,"inventoryCheck"),"inventoryItems"));
                }
                finally { EditorSceneManager.ClosePreviewScene(scene); }
            }
        }

        [Test]
        public void CompletionOrder()
        {
            string Check(string[] entries)
            {
                var ledger = new RouteInventory(RouteSpec.Load());
                foreach (string entry in entries) ledger.Reach(entry);
                return ledger.Completion?.Split(' ')[0];
            }
            var full = RouteInventoryTests.Journey(false);
            Assert.IsNull(Check(full));
            Assert.AreEqual("ROUTE_INCOMPLETE", Check(full.Take(12).ToArray()));
            Assert.AreEqual("DUPLICATE", Check(full.Concat(new[] { full.Last() }).ToArray()));
            (full[4], full[5]) = (full[5], full[4]);
            Assert.AreEqual("ORDER", Check(full));
        }

        [Serializable]
        sealed class TransitionSamples
        {
            public string[] normal = Array.Empty<string>();
            public string[] missingExit = Array.Empty<string>();
            public string[] lateExit = Array.Empty<string>();
        }

        // Keep the NUnit name stable for previously exported EM-05 results.
        [Test]
        public void HistoricalTransitions()
        {
            var spec = RouteSpec.Load();
            var samples = JsonUtility.FromJson<TransitionSamples>(
                File.ReadAllText("Config/EllenQA/TransitionSamples.json"));
            var journey = RouteInventoryTests.Journey(false);
            var prefix = journey.TakeWhile(e => !e.StartsWith("Zone4g|")).ToArray();
            var entries = journey.ToDictionary(e => e.Split('|')[0]);

            void Check(string name, string[] tail, bool valid)
            {
                var ledger = new RouteInventory(spec);
                foreach (var entry in prefix) ledger.Reach(entry);
                foreach (var stage in tail) ledger.Reach(entries[stage]);
                Debug.Log($"ELLEN_QA SAMPLE {name} completed={ledger.Completed} error={ledger.Completion ?? "none"}");
                if (valid)
                {
                    Assert.IsNull(ledger.Completion, name);
                    Assert.AreEqual(16, ledger.Completed, name);
                }
                else
                {
                    // A late Zone4h signal must not clear an earlier order violation.
                    Assert.AreEqual(14, ledger.Completed, name);
                    StringAssert.StartsWith("ORDER expected=Zone4h/Zone4 actual=Zone2c|Zone2|", ledger.Failure, name);
                }
            }
            Check("normal", samples.normal, true);
            Check("missingExit", samples.missingExit, false);
            Check("lateExit", samples.lateExit, false);
        }

        [Test]
        public void FinalBoundaries()
        {
            var spec = RouteSpec.Load();
            var center = new Vector2(12.6f,-7.1f);
            foreach (float sign in new[] { -1f,1f })
            foreach (float offset in new[] { -.01f,0,.01f })
            {
                Assert.AreEqual(offset < 0, spec.AtGoal(center + Vector2.right * sign * (1f+offset),1,599.99));
                Assert.AreEqual(offset < 0, spec.AtGoal(center + Vector2.up * sign * (2f+offset),1,599.99));
            }
            Assert.IsFalse(spec.AtGoal(center,0,599));
            Assert.IsTrue(spec.AtGoal(center,1,599.99));
            Assert.IsFalse(spec.AtGoal(center,1,600));
            Assert.IsFalse(spec.AtGoal(center,1,600.01));
        }
    }
}
