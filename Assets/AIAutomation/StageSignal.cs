using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Gamekit2D
{
    // Listeners observe original components only. They never forward hits or change gameplay.
    public sealed class StageSignal : MonoBehaviour
    {
        internal Action<Collider2D> Contact;
        internal Action Sample;
        void OnTriggerEnter2D(Collider2D other) => Contact?.Invoke(other);
        void FixedUpdate() => Sample?.Invoke();
    }

    public sealed class StageEvidence : IDisposable
    {
        readonly string stage;
        readonly PlayerCharacter player;
        readonly InventoryController items;
        readonly List<Action> cleanup = new List<Action>();
        readonly HashSet<string> facts = new HashSet<string>();
        readonly HashSet<Damageable> tracked = new HashSet<Damageable>();
        readonly string[] prerequisites;
        readonly StageSignal sensor;
        readonly string key;
        readonly Action<string, string> observed;
        Collider2D pickup;
        Collider2D exit;
        Pushable box;
        PressurePad pad;
        MovingPlatform lift;
        Vector2 liftAtPress;
        Vector2 door;
        Collider2D obstacle;
        int seen, kills;
        InventoryController restored;
        public string[] Facts => facts.ToArray();
        public bool Ready => facts.Contains("movedAfterRestore");
        Vector2 rideStart, riderStart;
        float restoredX;
        int restoredDirection;
        bool riding;
#if UNITY_EDITOR
        bool platformCheck;
#endif
        public string Failure { get; private set; }
        public int Kills => kills;
        public int Seen => seen;

        void Mark(string name, string detail = "")
        {
            if (!facts.Add(name)) return;
            if (observed != null) observed(name, detail);
#if UNITY_EDITOR
            else Debug.Log($"ELLEN_QA OBS {name} frame={Time.frameCount} step={EllenRun.Actions} {detail}");
#endif
        }

        int Index
        {
            get
            {
#if UNITY_EDITOR
                if (observed == null) return EllenRun.Index;
#endif
                return EllenQA.Final.FinalBridge.Completed;
            }
        }

        StageSignal Observe(GameObject target)
        {
            var signal = target.AddComponent<StageSignal>();
            cleanup.Add(() => { if (signal) UnityEngine.Object.Destroy(signal); });
            return signal;
        }

        static void Require(bool ok, string msg)
        {
            if (!ok) throw new InvalidOperationException("SETUP " + msg);
        }

#if UNITY_EDITOR
        public StageEvidence(string label) : this(label, EllenRun.StagePlayer, null) {}
#endif

        internal StageEvidence(string label, PlayerCharacter character, Action<string, string> record)
        {
            stage = label;
            observed = record;
            player = character;
            items = player.GetComponent<InventoryController>();
            var all = new[] { "Staff", "Gun", "Key1", "Key2", "Key3" };
            var present = all.Where(items.HasItem).ToArray();
            prerequisites = all.Take(stage.StartsWith("Zone3") ? 2 : stage == "Zone4h" ? 5 : 4).ToArray();
#if UNITY_EDITOR
            // Only the legacy isolated test supplies inventory. The full route must earn every item.
            if (observed == null)
            {
                Require(present.Length == 0 || (stage == "Zone3c" && present.SequenceEqual(prerequisites)), "unexpected inventory " + string.Join(",",present));
                foreach (var item in prerequisites.Except(present)) items.AddItem(item);
                int previousHp = player.damageable.CurrentHealth;
                Require(prerequisites.All(items.HasItem) && EllenRun.Actions == 0, "prerequisites");
                Debug.Log($"ELLEN_QA PREREQ stage={stage} already={string.Join(",",present)} items={string.Join(",",prerequisites)} hp={previousHp} pos={player.transform.position}");
            }
#endif
            Require(prerequisites.All(items.HasItem), "missing prerequisites " + string.Join(",",present));
            key = stage == "Zone3d" ? "Key2" : stage == "Zone4g" ? "Key3" : null;
            sensor = Observe(player.gameObject);
            try
            {
                if (key != null)
                {
                    pickup = UnityEngine.Object.FindObjectsByType<InventoryItem>().Single(i => i.inventoryKey == key)
                        .GetComponent<CircleCollider2D>();
                    Require(pickup && pickup.enabled && pickup.isTrigger && !items.HasItem(key), "pickup " + key);
                    Mark("pickupReady", $"{key} pos={pickup.bounds.center}");
                }
                if (stage == "Zone3c") Columns();
                if (stage == "Zone4g")
                {
                    foreach (var name in new[] { "BridgeSwitch1", "BridgeSwitch2" })
                    {
                        var bridge = UnityEngine.Object.FindObjectsByType<InteractOnTrigger2D>().Single(t => t.name == name);
                        void Activated() => Mark(name, $"index={Index} player={player.transform.position}");
                        bridge.OnEnter.AddListener(Activated);
                        cleanup.Add(() => { if (bridge) bridge.OnEnter.RemoveListener(Activated); });
                    }
                }
                if (stage == "Zone4b")
                {
                    PressurePlate();
                    Switch(new Vector2(-71.36f,14.28f));
                }
                if (stage == "Zone4f") Switch(new Vector2(-37.37f,-11.74f));
                if (stage == "Zone4h")
                {
                    Switch(new Vector2(-4.51f,-34.7f));
                    exit = UnityEngine.Object.FindObjectsByType<TransitionPoint>().Single(t => t.newSceneName == "Zone2").GetComponent<BoxCollider2D>();
                    Require(exit && exit.enabled && exit.isTrigger, "Zone2 exit");
                    Mark("exitReady", $"center={exit.bounds.center} size={exit.bounds.size}");
#if UNITY_EDITOR
                    if (observed == null) SceneManager.sceneLoaded += Loaded;
#endif
                }
                if (stage == "Zone4b" || stage == "Zone4f" || stage == "Zone4h")
                {
                    door = stage == "Zone4b" ? new Vector2(-71.5f,2.4f) : stage == "Zone4f"
                        ? new Vector2(-36.9f,-14.5f) : new Vector2(1.97f,-38.6f);
                    obstacle = Blocker();
                    Require(obstacle, "door already open " + door);
                    Mark("closed", $"{obstacle.name} probe={door}");
                }
                sensor.Contact = Contact;
                sensor.Sample = () => Sample(true);
                Sample();
            }
            catch { Dispose(); throw; }
        }

        Collider2D Blocker() => Physics2D.OverlapPointAll(door, player.GetComponent<CharacterController2D>().groundedLayerMask)
            .FirstOrDefault(c => !c.isTrigger && !c.GetComponentInParent<PlayerCharacter>());

        void Columns()
        {
            var columns = UnityEngine.Object.FindObjectsByType<Damageable>()
                .Where(d => d.gameObject.layer == LayerMask.NameToLayer("Destructable"))
                .OrderByDescending(d => d.transform.position.x).ToArray();
            Require(columns.Length == 2, "expected two columns, got " + columns.Length);
            int i = 0;
            foreach (var d in columns)
            {
                string id = "column" + ++i;
                var solid = d.GetComponent<Collider2D>();
                Require(d.CurrentHealth > 0 && solid && solid.enabled && !solid.isTrigger, "intact " + id);
                var pos = solid.bounds.center;
                Mark(id+"Ready", $"pos={pos} hp={d.CurrentHealth}");
                void Hit(Damager source, Damageable target)
                {
                    if (source == player.meleeDamager && target == d)
                        Mark(id+"Hit", $"hp={target.CurrentHealth} attack={source.name}");
                }
                void Broken(Damager source, Damageable target)
                {
                    if (target.CurrentHealth <= 0) Mark(id+"Broken");
                }
                d.OnTakeDamage.AddListener(Hit);
                d.OnDie.AddListener(Broken);
                cleanup.Add(() => { if (d) { d.OnTakeDamage.RemoveListener(Hit); d.OnDie.RemoveListener(Broken); } });
                checks.Add(() =>
                {
                    if (!facts.Contains(id+"Broken") || (solid && solid.enabled && solid.gameObject.activeInHierarchy)) return;
                    Mark(id+"Clear");
                    if (player.transform.position.x < pos.x - .5f) Mark(id+"Passed");
                });
            }
        }

        readonly List<Action> checks = new List<Action>();

        void PressurePlate()
        {
            box = UnityEngine.Object.FindObjectsByType<Pushable>().Single(b =>
                Mathf.Abs(b.transform.position.x + 45.94f) < .5f);
            pad = UnityEngine.Object.FindObjectsByType<PressurePad>().Single(p =>
                Vector2.Distance(p.transform.position,new Vector2(-51.24f,.56f)) < .5f);
            var evt = pad.OnPressed;
            for (int i=0; i<evt.GetPersistentEventCount(); ++i)
                if (evt.GetPersistentMethodName(i) == "StartMoving")
                    lift = evt.GetPersistentTarget(i) as MovingPlatform;
            Require(lift && !pad.platformCatcher.HasCaughtObject(box.gameObject), "pad or linked moving platform");
            Mark("padReady", $"box={box.transform.position} lift={lift.transform.position}");
            void Pressed()
            {
                if (!pad.platformCatcher.HasCaughtObject(box.gameObject)) return;
                liftAtPress = lift.transform.position;
                Mark("pressed", $"box={box.transform.position} lift={liftAtPress}");
#if UNITY_EDITOR
                if (observed == null && !platformCheck && EllenRun.SingleStage &&
                    EllenRun.LaunchArguments.Contains("-ellenPlatformCheck"))
                {
                    platformCheck = true;
                    EllenRun.RideTarget = lift;
                }
#endif
            }
            evt.AddListener(Pressed);
            cleanup.Add(() => evt.RemoveListener(Pressed));
        }

        void Switch(Vector2 location)
        {
            var trigger = UnityEngine.Object.FindObjectsByType<InteractOnTrigger2D>().Single(t =>
                Vector2.Distance(t.GetComponent<Collider2D>().bounds.center, location) < .4f);
            var initial = trigger.GetComponent<SpriteRenderer>().sprite;
            Require(trigger.enabled && trigger.GetComponent<Collider2D>().enabled, "switch");
            Mark("switchReady", $"name={trigger.name} pos={location}");
            Observe(trigger.gameObject).Contact = other =>
            {
                var b = other.GetComponentInParent<Bullet>();
                if (b && b.bulletPoolObject?.objectPool == player.bulletPool) Mark("bulletHit", $"bullet={b.name}");
            };
            void Enter() => Mark("switchEvent", $"name={trigger.name}");
            trigger.OnEnter.AddListener(Enter);
            cleanup.Add(() => { if (trigger) trigger.OnEnter.RemoveListener(Enter); });
            checks.Add(() =>
            {
                if (trigger && trigger.GetComponent<SpriteRenderer>().sprite != initial) Mark("switchChanged");
            });
        }

        void Contact(Collider2D other)
        {
            if (other == pickup) Mark("pickupContact", $"{key} pos={player.transform.position}");
            if (box && other.GetComponent<Pushable>() == box) Mark("boxContact", $"pos={box.transform.position}");
            if (other == exit)
            {
                Mark("exitContact", $"pos={player.transform.position} vx={velocity:F2} index={Index}");
                if (!prerequisites.All(items.HasItem)) Failure = "INVENTORY_LOST before exit";
            }
        }

        float velocity, lastX;
        void Sample(bool physics = false)
        {
            if (!player) return;
            var pos = player.transform.position;
            if (!prerequisites.All(items.HasItem)) Failure = "INVENTORY_LOST prerequisites";
            if (key != null)
            {
                if (items.HasItem(key)) Mark("pickedUp", key);
                else if (facts.Contains("pickedUp")) Failure = "INVENTORY_LOST " + key;
            }
            if (box && pad.platformCatcher.HasCaughtObject(box.gameObject)) Mark("onPad");
            if (lift && facts.Contains("pressed") && Vector2.Distance(lift.transform.position,liftAtPress) > .25f)
                Mark("liftMoved", $"pos={lift.transform.position}");
            if (lift && facts.Contains("pressed") && !facts.Contains("carried"))
            {
                var cc=player.GetComponent<CharacterController2D>();
                bool aboard=cc.IsGrounded && cc.GroundColliders.Any(c=>c && c.GetComponentInParent<MovingPlatform>()==lift);
#if UNITY_EDITOR
                if (platformCheck)
                {
                    // Exclude momentum from the landing and all model-driven
                    // movement. Both distances start at the same resting pose.
                    aboard = aboard && EllenRun.NeutralRide && PlayerInput.Instance &&
                        PlayerInput.Instance.HaveControl && Mathf.Abs(PlayerInput.Instance.Horizontal.Value) < .01f &&
                        Mathf.Abs(player.GetMoveVector().x) < .01f && lift.platformCatcher &&
                        lift.platformCatcher.HasCaughtObject(player.gameObject);
                    if (aboard)
                    {
                        EllenRun.RideStartedAtRest = true;
                        Mark("neutralAboard", $"platform={lift.transform.position} player={pos}");
                    }
                }
#endif
                if (aboard && !riding)
                {
                    rideStart=lift.transform.position;
                    riderStart=pos;
                    Mark("aboard", $"pos={pos}");
                }
                if (observed != null && aboard && PlayerInput.Instance)
                {
                    float direction = PlayerInput.Instance.Horizontal.Value;
                    if (Mathf.Abs(direction) > .5f)
                        Mark(direction < 0 ? "rideLeft" : "rideRight", $"axis={direction}");
                    if (lift.platformCatcher && lift.platformCatcher.HasCaughtObject(player.gameObject))
                        Mark("caughtByLift");
                }
                // Zone4's pad starts a horizontally travelling platform.
                var platformDelta=(Vector2)lift.transform.position-rideStart;
                var riderDelta=(Vector2)pos-riderStart;
                if (aboard && platformDelta.magnitude>.25f)
                {
                    if (observed != null) Mark("rideDistance", $"platform={platformDelta} player={riderDelta}");
                    if (Vector2.Dot(riderDelta,platformDelta.normalized)>.25f)
                        Mark("carried", $"platform={platformDelta} player={riderDelta}");
                }
                if (observed != null && !aboard && riding && facts.Contains("rideDistance"))
                    Mark("leftLift", $"platform={platformDelta} player={riderDelta}");
                riding=aboard;
            }
            if (facts.Contains("closed"))
            {
                if (!facts.Contains("opened") && !Blocker()) Mark("opened", $"probe={door}");
                if (facts.Contains("opened") && pos.x > door.x + .5f && stage != "Zone4b") Mark("through", $"pos={pos}");
                if (stage=="Zone4b" && facts.Contains("opened") && Mathf.Abs(pos.y-door.y)<2.6f)
                {
                    if(pos.x>door.x+.5f) Mark("rightOfDoor");
                    if(facts.Contains("rightOfDoor") && pos.x<door.x-.5f) Mark("through",$"pos={pos}");
                }
            }
            if (stage == "Zone4h")
            {
                if (physics) { velocity = (pos.x - lastX) / Time.fixedDeltaTime; lastX = pos.x; }
                if (Mathf.Abs(pos.x-7.4f)<.9f && Mathf.Abs(pos.y-.9f)<2.5f)
                    Mark("goalArea", $"pos={pos} vx={velocity:F2} index={Index}");
            }
            if (stage == "Zone3d" || stage == "Zone4b")
            {
#if UNITY_EDITOR
                if (observed == null) { if (EllenRun.Actions % 4 == 0) Enemies(); }
                else
#endif
                if (physics) Enemies();
            }
            foreach (var check in checks) check();
        }

        void Enemies()
        {
            foreach (var enemy in UnityEngine.Object.FindObjectsByType<EnemyBehaviour>())
            {
                var pos = enemy.transform.position;
                if (stage == "Zone3d" ? pos.y < 11 || pos.x < 12 || pos.x > 52 :
                    pos.x < -70 || pos.x > -56 || pos.y < 8) continue;
                var d = enemy.GetComponent<Damageable>();
                if (!d || d.CurrentHealth < 1 || !tracked.Add(d)) continue;
                Mark("enemy" + ++seen, $"pos={pos} name={enemy.name} hp={d.CurrentHealth}");
                void Killed(Damager source, Damageable target)
                {
                    if (target.CurrentHealth <= 0)
                        Mark("kill" + ++kills, $"pos={target.transform.position} name={target.name} source={source?.name}");
                }
                d.OnDie.AddListener(Killed);
                cleanup.Add(() => { if (d) d.OnDie.RemoveListener(Killed); });
            }
        }

#if UNITY_EDITOR
        void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != "Assets/2DGamekit/Scenes/Zone2.unity") { Failure = "unexpected transition " + scene.path; return; }
            Mark("zone2", $"index={EllenRun.Index} completions={EllenRun.History.Length}");
            restored = UnityEngine.Object.FindAnyObjectByType<PlayerCharacter>().GetComponent<InventoryController>();
            restored.OnInventoryLoaded += Restored;
        }

        void Restored()
        {
            Mark("loaded", "items=" + string.Join(",", prerequisites.Where(restored.HasItem)));
            if (!prerequisites.All(restored.HasItem)) Failure = "RESTORE_MISSING inventory";
        }
#endif

        public void Poll()
        {
            if (player) Sample();
            if (restored && facts.Contains("loaded"))
            {
                if (!prerequisites.All(restored.HasItem)) Failure = "INVENTORY_LOST after load";
                var input=PlayerInput.Instance;
                if (!input || !input.HaveControl) { restoredDirection=0; return; }
                Mark("control");
                float axis=input.Horizontal.Value;
                float x=restored.transform.position.x;
                int direction=axis>.5f ? 1 : axis<-.5f ? -1 : 0;
                if (restoredDirection!=direction) { restoredDirection=direction; restoredX=x; }
                if (direction*(x-restoredX)>=.25f)
                    Mark("movedAfterRestore",$"axis={axis} dx={x-restoredX:F2}");
            }
        }

        public void Dispose()
        {
#if UNITY_EDITOR
            SceneManager.sceneLoaded -= Loaded;
            if (restored) restored.OnInventoryLoaded -= Restored;
#endif
            if (sensor) { sensor.Sample = null; sensor.Contact = null; }
            foreach (var release in cleanup) release();
            cleanup.Clear();
        }
    }
}
