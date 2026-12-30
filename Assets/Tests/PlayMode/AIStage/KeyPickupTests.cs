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
        [UnityTest, Category("AIStage_Zone2b")]
        public IEnumerator Zone2b_PickupKey1AndKeepKey2()
        {
            var runner = Kit("StageRunner");
            var spec = RouteSpec.Load();
            var stage = spec.stages.Single(s => s.stage == "Zone2b");
            yield return (IEnumerator)runner.GetMethod("Prepare").Invoke(null, new object[] { stage.stage });
            var scene = SceneManager.GetActiveScene();
            Assert.AreEqual("Assets/2DGamekit/Scenes/Zone2.unity", scene.path);
            var player = Object.FindAnyObjectByType(Kit("PlayerCharacter")) as Component;
            Assert.IsTrue(player && player.gameObject.scene == scene, "SETUP Zone2 player");
            var inventory = player.GetComponent(Kit("InventoryController"));
            bool Has(string key) => (bool)inventory.GetType().GetMethod("HasItem").Invoke(inventory, new object[] { key });
            string Items() => string.Join(",", spec.trackedItems.Where(Has));
            Assert.AreEqual("", Items(), "SETUP unexpected inventory");
            foreach (var item in new[] { "Staff", "Gun", "Key2" })
                inventory.GetType().GetMethod("AddItem").Invoke(inventory, new object[] { item });
            var itemType = Kit("InventoryItem");
            var pickup = Object.FindObjectsByType(itemType).Cast<Behaviour>().Single(i =>
                i.isActiveAndEnabled && i.gameObject.scene == scene &&
                (string)itemType.GetField("inventoryKey").GetValue(i) == "Key1");
            var trigger = pickup.GetComponent<CircleCollider2D>();
            Assert.IsTrue(trigger && trigger.isTrigger && trigger.enabled, "SETUP Key1 trigger");
            Assert.AreEqual("Staff,Gun,Key2", Items(), "SETUP prerequisites");
            Assert.AreEqual(0, Read<int>("Actions"));
            Debug.Log($"ELLEN_QA KEY_STAGE before={Items()} key1={Has("Key1")} trigger={trigger.bounds.center}");
            var sensor = player.gameObject.AddComponent<KeyContactProbe>();
            bool touched = false, acquired = false;
            sensor.Target = trigger;
            sensor.Contact = () => touched = true;
            try
            {
                runner.GetMethod("StartPolicy").Invoke(null, null);
                Assert.AreEqual("Assets/MLAgents/Models/" + stage.model, Read<string>("PolicyPath"));
                var clock = System.Diagnostics.Stopwatch.StartNew();
                do
                {
                    yield return null;
                    Assert.AreEqual(scene, SceneManager.GetActiveScene(), "Unexpected scene transition");
                    Assert.IsTrue(Has("Key2"), "INVENTORY_LOST Key2");
                    bool key1 = Has("Key1");
                    if (acquired) Assert.IsTrue(key1, "INVENTORY_LOST Key1");
                    if (!acquired && key1)
                    {
                        Assert.IsTrue(touched, "Key1 appeared without contact");
                        acquired = true;
                        Debug.Log($"ELLEN_QA ACQUIRED key=Key1 frame={Time.frameCount} items={Items()}");
                    }
                } while (Read<bool>("Active") && clock.Elapsed.TotalSeconds < 90);
                string reason = Read<string>("Result") ?? "timeout";
                Vector2 pos = Read<Vector2>("LastGoalPosition");
                Debug.Log($"ELLEN_QA KEY_STAGE after={Items()} touched={touched} acquired={acquired} result={reason} player={player.transform.position}");
                Assert.IsTrue(touched, "RUN_FAIL NOT_REACHED Key1 " + reason);
                Assert.IsTrue(acquired, "ITEM_MISSING Key1");
                Assert.AreEqual("stage_goal", reason, "RUN_FAIL Zone4 exit");
                CollectionAssert.AreEquivalent(stage.minimumItems, Items().Split(','));
                Assert.AreEqual(stage.index, Read<int>("Index"));
                Assert.AreEqual(1, Read<string[]>("History").Length);
                Assert.AreEqual(1, Read<string[]>("SelectedModels").Length);
                Assert.GreaterOrEqual(Hp(player), 1);
                Assert.Less(Mathf.Abs(pos.x + 7.7f), 0.6f);
                Assert.Less(Mathf.Abs(pos.y + 7.1f), 2.5f);
            }
            finally { if (sensor) Object.Destroy(sensor); }
        }
    }
}
#endif
