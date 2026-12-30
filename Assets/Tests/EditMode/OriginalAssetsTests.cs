using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;

namespace EllenQA
{
    public class OriginalAssetsTests
    {
        [Test]
        public void GameScriptsAndScenes_MatchAssetStore5()
        {
            int scripts = 0, scenes = 0;
            var expected = new HashSet<string>();
            using (var hash = SHA256.Create())
            foreach (string row in File.ReadLines("Config/EllenQA/KitScriptsAndScenes.sha256"))
            {
                var path = row.Substring(66);
                if (path.EndsWith(".cs")) scripts++;
                else if (path.EndsWith(".unity")) scenes++;
                else continue;
                Assert.IsTrue(expected.Add(path), "Repeated hash row " + path);
                var digest = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
                Assert.AreEqual(row.Substring(0,64), digest, path);
            }
            Assert.AreEqual(166, scripts);
            Assert.AreEqual(9, scenes);
            var files = Directory.EnumerateFiles("Assets/2DGamekit", "*", SearchOption.AllDirectories)
                .Where(f => f.EndsWith(".cs") || f.EndsWith(".unity"))
                .Select(f => f.Replace('\\', '/'));
            CollectionAssert.AreEquivalent(expected, files);
        }

        [Test]
        public void OriginalScenesAndPolicies_AreReady()
        {
            var enabled = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            for (int i = 1; i <= 5; i++)
                CollectionAssert.Contains(enabled, $"Assets/2DGamekit/Scenes/Zone{i}.unity");
            Assert.IsFalse(enabled.Any(x => x.Contains("EllenRun_") || x.Contains("EllenTrain_")));
            var spec = RouteSpec.Load();
            Assert.IsNull(spec.CheckModels(Directory.GetFiles("Assets/MLAgents/Models", "*.onnx").Select(Path.GetFileName)));
            var policy = Type.GetType("Gamekit2D.EllenStage, Assembly-CSharp", true);
            var route = (Array)policy.GetField("Route").GetValue(null);
            Assert.AreEqual(spec.stages.Length, route.Length);
            foreach (var stage in spec.stages)
            {
                object entry = route.GetValue(stage.index);
                object Field(string field) => policy.GetField(field).GetValue(entry);
                Assert.AreEqual(stage.stage, Field("label"));
                Assert.AreEqual(stage.behavior, Field("behaviorName"));
                Assert.AreEqual(stage.model, stage.behavior + ".onnx");
                Assert.AreEqual(stage.observations, policy.GetProperty("ObservationSize").GetValue(entry));
                var actions = policy.GetProperty("ActionSpec").GetValue(entry);
                var sizes = actions.GetType().GetField("BranchSizes");
                CollectionAssert.AreEqual(stage.branches, (int[])(sizes != null ? sizes.GetValue(actions)
                    : actions.GetType().GetProperty("BranchSizes").GetValue(actions)));
                var file = "Assets/MLAgents/Models/" + stage.model;
                var asset = AssetDatabase.LoadMainAssetAtPath(file);
                Assert.IsNotNull(asset, file);
                Assert.AreEqual("ModelAsset", asset.GetType().Name, file);
            }
        }
    }
}
