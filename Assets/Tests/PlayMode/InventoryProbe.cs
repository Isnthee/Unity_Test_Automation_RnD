using System;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EllenQA
{
    // Subscribe before SceneController resumes after LoadSceneAsync.
    internal sealed class InventoryProbe : IDisposable
    {
        static readonly Type Inventory = Type.GetType("Gamekit2D.InventoryController, Assembly-CSharp", true);
        static readonly Type Player = Type.GetType("Gamekit2D.PlayerCharacter, Assembly-CSharp", true);
        static readonly Type Input = Type.GetType("Gamekit2D.PlayerInput, Assembly-CSharp", true);
        static readonly System.Reflection.MethodInfo HasItem = Inventory.GetMethod("HasItem");
        static readonly System.Reflection.EventInfo Loaded = Inventory.GetEvent("OnInventoryLoaded");
        readonly RouteInventory live;
        readonly object[][] keys;
        Component inventory, input;
        int visit, lastFrame;
        KeyContactProbe contact;
        public int ContactVisit { get; private set; }
        public int AcquiredVisit { get; private set; }
        public string FirstExit { get; private set; }
        public string SecondExit { get; private set; }
        public string Zone3Restore { get; private set; }
        public string ReturnRestore { get; private set; }
        CircleCollider2D firstKey;
        bool watchKey;
        string sceneName, previous, setupFailure;
        bool canSample;
        public string Failure => live.Failure ?? setupFailure;
        public bool Arrived => sceneName == "Zone4" && inventory != null;
        public string Restored { get; private set; }
        public bool Ready => Restored != null && input && (bool)Input.GetProperty("HaveControl").GetValue(input);
        public Component Target => inventory;
        internal Component Controls => input;
        public readonly System.Collections.Generic.List<string> Scenes = new System.Collections.Generic.List<string>();

        readonly bool startsInZone2;
        public InventoryProbe(RouteSpec spec, bool startsInZone2 = false)
        {
            this.startsInZone2 = startsInZone2;
            live = new RouteInventory(spec);
            keys = spec.trackedItems.Select(k => new object[] { k }).ToArray();
            SceneManager.sceneLoaded += Observe;
        }

        void Observe(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive) return;
            Scenes.Add(scene.path);
            if (canSample && previous != null)
            {
                Debug.Log($"ELLEN_QA EXIT scene={sceneName} to={scene.name} lastValidFrame={lastFrame} items={previous}");
                if (sceneName == "Zone2" && visit == 1) FirstExit = previous;
                if (sceneName == "Zone2" && visit == 2) SecondExit = previous;
            }
            if (sceneName != null && !canSample) setupFailure = "RESTORE_TIMEOUT " + sceneName;
            if (inventory) Loaded.RemoveEventHandler(inventory, (Action)OnLoaded);
            sceneName = scene.name;
            watchKey = false;
            if (sceneName == "Zone2")
            {
                visit++;
                watchKey = AcquiredVisit == 0;
                var itemType = Type.GetType("Gamekit2D.InventoryItem, Assembly-CSharp", true);
                var key = UnityEngine.Object.FindObjectsByType(itemType, FindObjectsInactive.Include)
                    .Cast<Component>().FirstOrDefault(i => i.gameObject.scene == scene &&
                        (string)itemType.GetField("inventoryKey").GetValue(i) == "Key1");
                firstKey = key ? key.GetComponent<CircleCollider2D>() : null;
            }
            previous = Restored = null;
            canSample = sceneName == "Zone1" || (startsInZone2 && Scenes.Count == 1 && sceneName == "Zone2");
            var player = UnityEngine.Object.FindAnyObjectByType(Player) as Component;
            if (!player || player.gameObject.scene != scene)
            {
                setupFailure = "SETUP missing player " + sceneName;
                return;
            }
            inventory = player.GetComponent(Inventory);
            input = UnityEngine.Object.FindAnyObjectByType(Input) as Component;
            if (!inventory || !input)
            {
                setupFailure = "SETUP missing input or inventory " + sceneName;
                return;
            }
            Loaded.AddEventHandler(inventory, (Action)OnLoaded);
            if (watchKey)
            {
                contact = player.gameObject.AddComponent<KeyContactProbe>();
                contact.Target = firstKey;
                contact.Contact = () => { if (ContactVisit == 0) ContactVisit = visit; };
            }
        }

        void OnLoaded()
        {
            canSample = true;
            Restored = Snapshot();
            if (sceneName == "Zone3") Zone3Restore = Restored;
            if (sceneName == "Zone2" && visit == 2) ReturnRestore = Restored;
            Record("restored", Restored);
            if (watchKey) Debug.Log($"ELLEN_QA KEY1 visit={visit} activeTrigger={KeyAvailable}");
        }

        // Scene loads briefly expose an empty inventory before LoadAllData finishes.
        public void Sample()
        {
            if (!inventory || !canSample) return;
            lastFrame = Time.frameCount;
            var items = Snapshot();
            if (watchKey)
            {
                if (items.Split(',').Contains("Key1"))
                {
                    watchKey = false;
                    AcquiredVisit = visit;
                    Debug.Log($"ELLEN_QA ACQUIRED key=Key1 visit={visit} contactVisit={ContactVisit} frame={Time.frameCount}");
                }
                else if (!KeyAvailable) setupFailure = "SETUP Key1 trigger unavailable on visit " + visit;
            }
            if (previous != items) Record("observed", items);
        }

        bool KeyAvailable => firstKey && firstKey.enabled && firstKey.isTrigger && firstKey.gameObject.activeInHierarchy;

        void Record(string point, string items)
        {
            previous = items;
            live.Observe(sceneName + "." + point, items);
            Debug.Log($"ELLEN_QA INVENTORY scene={sceneName} phase={point} items={items} frame={Time.frameCount}");
        }

        public string Snapshot() => string.Join(",", keys.Where(k =>
            (bool)HasItem.Invoke(inventory, k)).Select(k => (string)k[0]));

        public void Dispose()
        {
            SceneManager.sceneLoaded -= Observe;
            if (contact) UnityEngine.Object.Destroy(contact);
            if (inventory) Loaded.RemoveEventHandler(inventory, (Action)OnLoaded);
        }
    }
}
