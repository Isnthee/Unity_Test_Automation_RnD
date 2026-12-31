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
        static IEnumerator ExerciseKeys(InventoryProbe probe, bool transitions)
        {
            Action sample = () =>
            {
                probe.Sample();
                Assert.IsNull(probe.Failure, probe.Failure);
            };
            Action<bool,string> check = (ok, reason) => Assert.IsTrue(ok, reason);
            yield return (IEnumerator)Kit("KeyReplay").GetMethod("Exercise")
                .Invoke(null, new object[] { transitions, check, sample });
            sample();
            CollectionAssert.IsEmpty(Read<string[]>("SelectedModels"));
            Assert.IsTrue(Read<bool>("Active"), "SETUP lost input session");
        }

        [UnityTest, Category("AIStage_Zone2b")]
        public IEnumerator Zone2b_PickupKey1AndKeepKey2()
        {
            var spec = RouteSpec.Load();
            using (var probe = new InventoryProbe(spec, startsInZone2:true))
            {
                yield return ExerciseKeys(probe, false);
                Assert.AreEqual(1, probe.Scenes.Count, "Unexpected scene transition");
                Assert.AreEqual(1, probe.ContactVisit, "EFFECT_MISSING Key1 contact");
                Assert.AreEqual(1, probe.AcquiredVisit, "ITEM_MISSING Key1");
                CollectionAssert.AreEquivalent(spec.stages.Single(s => s.stage == "Zone2b").minimumItems,
                    probe.Snapshot().Split(','));
                Assert.Greater(Hp(probe.Target), 0);
                Vector2 pos = probe.Target.transform.position;
                Debug.Log($"ELLEN_QA KEY_STAGE after={probe.Snapshot()} touched=True acquired=True result=stage_goal player={pos}");
            }
        }
    }
}
#endif
