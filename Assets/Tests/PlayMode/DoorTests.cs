using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace EllenQA
{
    [Category("OriginalDoor")]
    public sealed class DoorTests
    {
        static Type Kit(string name) => Type.GetType("Gamekit2D." + name + ", Assembly-CSharp", true);
        static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name).GetValue(owner);

#if UNITY_EDITOR
        [UnityTest] public IEnumerator AllKeys() => Check(null);
        [UnityTest] public IEnumerator WithoutKey1() => Check("Key1");
        [UnityTest] public IEnumerator WithoutKey2() => Check("Key2");
        [UnityTest] public IEnumerator WithoutKey3() => Check("Key3");

#endif
        // Passive observation only. Do not run CheckInventory or cross the Zone5 portal.
        internal static void VerifyFinalDoor(Component inventory)
        {
            var door = UnityEngine.Object.FindAnyObjectByType(Kit("HubDoor")) as Component;
            Assert.IsTrue(door, "EFFECT_MISSING final door");
            Assert.AreEqual(inventory, Field<Component>(door, "characterInventory"));
            var prompt = Field<UnityEvent>(door, "onUnlocked").GetPersistentTarget(0) as GameObject;
            Assert.IsTrue(prompt && prompt.activeInHierarchy && prompt.name=="PortalInfoPost", "EFFECT_MISSING final prompt");
            var sprite = door.GetComponent<SpriteRenderer>().sprite;
            Assert.AreEqual(Field<Sprite[]>(door, "unlockStateSprites")[2], sprite, "EFFECT_MISSING final door image");
            Debug.Log($"ELLEN_QA FINAL_DOOR prompt={prompt.activeInHierarchy} sprite={sprite.name}");
        }

        static IEnumerator Check(string missing)
        {
            Debug.Log("ELLEN_QA CONFIG profile=Fixture model=none input=none");
            const string path = "Assets/2DGamekit/Scenes/Zone2.unity";
            yield return SceneManager.LoadSceneAsync(path, LoadSceneMode.Single);
            yield return null;
            var scene = SceneManager.GetActiveScene();
            Assert.AreEqual(path, scene.path);
            Behaviour Find(string type, Func<Behaviour, bool> match) =>
                UnityEngine.Object.FindObjectsByType(Kit(type), FindObjectsInactive.Include)
                    .Cast<Behaviour>().Single(b => b.gameObject.scene == scene && match(b));
            var door = Find("HubDoor", b => true);
            var gate = Find("TransitionPoint", b => Field<string>(b, "newSceneName") == "Zone5");
            var inventory = Field<Component>(door, "characterInventory");
            var checker = Field<object>(gate, "inventoryCheck");
            var unlocked = Field<UnityEvent>(door, "onUnlocked");
            var prompt = unlocked.GetPersistentTarget(0) as GameObject;
            var keys = RouteSpec.Load().bossDoorRequiredKeys;
            CollectionAssert.AreEquivalent(new[] { "Key1", "Key2", "Key3" }, keys);
            CollectionAssert.AreEquivalent(keys, Field<string[]>(door, "requiredInventoryItemKeys"));
            CollectionAssert.AreEquivalent(keys, Field<string[]>(checker, "inventoryItems"));
            Assert.IsTrue(door.isActiveAndEnabled && gate.isActiveAndEnabled);
            Assert.IsTrue(Field<bool>(gate, "requiresInventoryCheck"));
            Assert.AreEqual("InteractPressed", Field<object>(gate, "transitionWhen").ToString());
            Assert.AreEqual("DifferentZone", Field<object>(gate, "transitionType").ToString());
            var trigger = gate.GetComponent<Collider2D>();
            Assert.IsTrue(trigger && trigger.isTrigger && trigger.enabled);
            Assert.AreEqual(inventory, Field<Component>(gate, "inventoryController"));
            Assert.AreEqual(inventory.gameObject, Field<GameObject>(gate, "transitioningGameObject"));
            Assert.IsTrue(prompt && prompt.name == "PortalInfoPost" && !prompt.activeSelf, "SETUP prompt");
            bool Has(string k) => (bool)inventory.GetType().GetMethod("HasItem").Invoke(inventory, new object[] { k });
            bool Allows() => (bool)checker.GetType().GetMethod("CheckInventory").Invoke(checker, new object[] { inventory });
            Assert.IsFalse(keys.Any(Has), "SETUP carried keys");
            Assert.IsFalse(Allows(), "Empty inventory allowed entry");
            int events = 0;
            UnityAction handler = () => events++;
            unlocked.AddListener(handler);
            try
            {
                var setup = keys.Where(k => k != missing).ToArray();
                foreach (var key in setup) inventory.GetType().GetMethod("AddItem").Invoke(inventory, new object[] { key });
                for (int frame = 0; frame < 5; frame++) yield return null;
                CollectionAssert.AreEquivalent(setup, keys.Where(Has).ToArray());
                bool expected = missing == null, allowed = Allows();
                var sprite = door.GetComponent<SpriteRenderer>().sprite;
                Debug.Log($"ELLEN_QA DOOR setup={string.Join(",", setup)} missing={missing ?? "none"} expected={expected} events={events} prompt={prompt.activeInHierarchy} allowed={allowed} sprite={sprite.name} scene={scene.handle}");
                Assert.AreEqual(expected, events > 0, "HubDoor.onUnlocked");
                Assert.AreEqual(expected, prompt.activeInHierarchy, "Portal prompt");
                Assert.AreEqual(expected, allowed, "Zone5 TransitionPoint inventory check");
                Assert.AreEqual(Field<Sprite[]>(door, "unlockStateSprites")[setup.Length-1], sprite);
                Assert.AreEqual(scene, SceneManager.GetActiveScene());
            }
            finally { unlocked.RemoveListener(handler); }
        }
    }
}
