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
    public sealed class WeaponPickupTests
    {
        static Type Kit(string name) => Type.GetType("Gamekit2D." + name + ", Assembly-CSharp", true);
        static T Read<T>(string name) => (T)Kit("EllenRun").GetProperty(name).GetValue(null);
        static Component Find(string name) => UnityEngine.Object.FindAnyObjectByType(Kit(name)) as Component;
        static bool Enabled(Component input, string name)
        {
            var button = input.GetType().GetField(name).GetValue(input);
            return (bool)button.GetType().GetProperty("Enabled").GetValue(button);
        }

        WeaponContactProbe probe;
        float initialCapture;

        [SetUp]
        public void SaveTime() => initialCapture = Time.captureDeltaTime;

        [UnityTearDown]
        public IEnumerator Release()
        {
            FailureCapture.Freeze();
            Kit("EllenRun").GetMethod("Stop").Invoke(null, null);
            if (probe) UnityEngine.Object.Destroy(probe);
            yield return null;
            Assert.IsFalse(Read<bool>("Active"));
            Assert.AreEqual(initialCapture, Time.captureDeltaTime, 0.000001f);
        }

        [UnityTest, Category("AIStage_Zone3b")]
        public IEnumerator AI01_Zone3b_ContactGrantsBothWeapons()
        {
            const string stage = "Zone3b";
            var spec = RouteSpec.Load().stages.Single(s => s.stage == stage);
            var runner = Kit("StageRunner");
            yield return (IEnumerator)runner.GetMethod("Prepare").Invoke(null, new object[] { stage });
            var scene = SceneManager.GetActiveScene();
            Assert.AreEqual($"Assets/2DGamekit/Scenes/{spec.scene}.unity", scene.path, "SETUP scene");
            Assert.AreEqual(spec.index, Read<int>("Index"), "SETUP stage");
            Assert.IsTrue(Read<bool>("SingleStage"), "SETUP not isolated");
            Assert.AreEqual(0, Read<int>("Actions"), "SETUP early policy");
            var player = Find("PlayerCharacter");
            var input = Find("PlayerInput");
            Assert.IsTrue(player && input && player.gameObject.scene == scene, "SETUP player");
            var inventory = player.GetComponent(Kit("InventoryController"));
            var has = inventory.GetType().GetMethod("HasItem");
            bool Has(string key) => (bool)has.Invoke(inventory, new object[] { key });
            bool Melee() => Enabled(input, "MeleeAttack");
            bool Ranged() => Enabled(input, "RangedAttack");

            var itemType = Kit("InventoryItem");
            var items = UnityEngine.Object.FindObjectsByType(itemType).Cast<Behaviour>()
                .Where(i => i.gameObject.scene == scene && i.isActiveAndEnabled).ToArray();
            Behaviour Pickup(string key) => items.SingleOrDefault(i =>
                (string)itemType.GetField("inventoryKey").GetValue(i) == key);
            var staff = Pickup("Staff");
            var gun = Pickup("Gun");
            Assert.IsTrue(staff && gun && staff.gameObject == gun.gameObject, "SETUP expected shared WeaponPickup");
            var trigger = staff.GetComponent<CircleCollider2D>();
            Assert.IsTrue(trigger && trigger.enabled && trigger.isTrigger, "SETUP inactive weapon trigger");
            Debug.Log($"ELLEN_QA WEAPONS before staff={Has("Staff")} gun={Has("Gun")} melee={Melee()} ranged={Ranged()} trigger={trigger.bounds.center}");
            Assert.IsFalse(Has("Staff") || Has("Gun") || Melee() || Ranged(), "SETUP weapons already present");
            probe = player.gameObject.AddComponent<WeaponContactProbe>();
            probe.Target = trigger;
            probe.TrackGround(player.GetComponent(Kit("CharacterController2D")), Kit("MovingPlatform"));
            runner.GetMethod("StartPolicy").Invoke(null, null);
            Assert.AreEqual("Assets/MLAgents/Models/" + spec.model, Read<string>("PolicyPath"), "SETUP wrong ONNX");

            var timeout = System.Diagnostics.Stopwatch.StartNew();
            while (Read<bool>("Active") && timeout.Elapsed.TotalSeconds < 90)
            {
                if (!probe.Touched && (Has("Staff") || Has("Gun")))
                    Assert.Fail("WEAPON_BEFORE_CONTACT");
                yield return null;
            }
            var reason = Read<string>("Result") ?? "timeout";
            if (Read<bool>("Active")) Kit("EllenRun").GetMethod("Stop").Invoke(null, null);
            Assert.AreEqual(scene, SceneManager.GetActiveScene(), "Unexpected scene change");
            // Allow the physical trigger response to finish even if the goal was reached this step.
            yield return new WaitForFixedUpdate();
            yield return null;
            Debug.Log($"ELLEN_QA WEAPONS after contact={probe.Touched} staff={Has("Staff")} gun={Has("Gun")} melee={Melee()} ranged={Ranged()} platformRise={probe.PlatformRise:F2} result={reason}");
            Assert.IsTrue(probe.Touched, "RUN_FAIL NOT_REACHED WeaponPickup " + reason);
            Assert.Greater(probe.PlatformRise, .25f, "RUN_FAIL NOT_REACHED moving platform ride");
            Assert.IsTrue(Has("Staff"), "WEAPON_MISSING Staff");
            Assert.IsTrue(Has("Gun"), "WEAPON_MISSING Gun");
            Assert.IsTrue(Melee(), "WEAPON_DISABLED MeleeAttack");
            Assert.IsTrue(Ranged(), "WEAPON_DISABLED RangedAttack");
            Assert.AreEqual("stage_goal", reason, "RUN_FAIL stage goal");
            Assert.Greater(Read<int>("Actions"), 0);
            Assert.AreEqual(spec.index, Read<int>("Index"), "Advanced to another policy");
            var history = Read<string[]>("History");
            Assert.AreEqual(1, history.Length);
            StringAssert.StartsWith("Zone3b|Zone3|", history[0]);
            Vector2 goal = Read<Vector2>("LastGoalPosition");
            Assert.Less(Mathf.Abs(goal.x - 86.8f), 1.2f, "Goal X");
            Assert.Less(Mathf.Abs(goal.y - 20.1f), 1.2f, "Goal Y");
        }
    }
}
#endif
