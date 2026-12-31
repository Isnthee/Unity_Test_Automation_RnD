using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EllenQA
{
    // Read only the current journey. No inventory setup, input replay or scene changes.
    internal sealed class FinalEarlyObserver : IDisposable
    {
        static readonly Dictionary<string,string[]> Checks = new Dictionary<string,string[]>
        {
            ["PM-01"] = new[] { "zone1Start", "rightInput", "rightDisplacement", "zone1FullHealth", "firstZone2" },
            ["PM-02"] = new[] { "zone4ReturnRoute", "zone4ExitOnce", "zone2Return", "allItemsRestored", "control", "movedAfterRestore" },
            ["PM-06"] = new[] { "reachedZone2", "beforePolicy", "movingRight", "zone2Entry", "stopObserved", "afterStop" },
            ["AI-01"] = new[] { "weaponsInitiallyOff", "platformRise", "weaponContact", "bothWeapons", "attacksEnabled", "weaponGoal" },
        };
        static Type Kit(string name) => Type.GetType("Gamekit2D." + name + ", Assembly-CSharp", true);
        static readonly Type Bridge = Type.GetType("EllenQA.Final.FinalBridge, Assembly-CSharp", true);
        static T Read<T>(string name) => (T)Bridge.GetProperty(name).GetValue(null);
        static readonly string[] AtEnd = { "Staff", "Gun", "Key1", "Key2", "Key3" };
        readonly Dictionary<string,HashSet<string>> seen = Checks.Keys.ToDictionary(k => k, k => new HashSet<string>());
        readonly Dictionary<string,string> errors = new Dictionary<string,string>();
        readonly InventoryProbe probe;
        readonly FinalMusicProbe music;
        WeaponContactProbe weapons;
        int visit, direction;
        float origin, lastX, controlX;
        double firstArrivalTime;
        bool moved, sampledZone2;

        public FinalEarlyObserver(InventoryProbe probe, FinalMusicProbe music)
        {
            this.probe = probe;
            this.music = music;
        }

        public string[] Facts(string id) => seen[id].OrderBy(x => x).ToArray();
        public string[] Required(string id) => Checks[id];
        public string[] Optional(string id)
        {
            switch (id)
            {
                case "PM-01": return new[] { "zone1Start" };
                case "PM-02": return new[] { "zone4ReturnRoute" };
                case "PM-06": return new[] { "reachedZone2", "stopObserved" };
                case "AI-01": return new[] { "weaponContact" };
                default: return Array.Empty<string>();
            }
        }
        public string Error(string id) => errors.TryGetValue(id, out string value) ? value : null;

        void Mark(string id, string name, string details = "")
        {
            if (seen[id].Add(name))
                Debug.Log($"FINAL_OBS {id} {name} frame={Time.frameCount} {details}");
        }

        void Check(string id, Action observe)
        {
            if (errors.ContainsKey(id)) return;
            try { observe(); }
            catch (Exception ex) { errors[id] = ex.GetBaseException().Message; }
        }

        static bool Has(string snapshot, string key) => snapshot != null && snapshot.Split(',').Contains(key);
        static bool Matches(string snapshot, params string[] items) =>
            snapshot != null && snapshot.Split(',').SequenceEqual(items); // InventoryProbe always emits trackedItems order.

        float Horizontal()
        {
            var axis = probe.Controls.GetType().GetField("Horizontal").GetValue(probe.Controls);
            return (float)axis.GetType().GetProperty("Value").GetValue(axis);
        }

        bool Enabled(string key)
        {
            var button = probe.Controls.GetType().GetField(key).GetValue(probe.Controls);
            return (bool)button.GetType().GetProperty("Enabled").GetValue(button);
        }

        public void Poll()
        {
            if (!probe.Target || !probe.Controls) return;
            var scene = SceneManager.GetActiveScene();
            if (!scene.isLoaded || probe.Target.gameObject.scene != scene) return;
            if (visit != probe.Scenes.Count)
            {
                visit = probe.Scenes.Count;
                origin = lastX = probe.Target.transform.position.x;
                if (visit == 1 && scene.name == "Zone1") Mark("PM-01", "zone1Start");
                if (visit == 2 && scene.name == "Zone2")
                {
                    firstArrivalTime = Time.realtimeSinceStartupAsDouble;
                    Mark("PM-06", "reachedZone2");
                }
                if (visit == 3 && scene.name == "Zone3") Check("AI-01", BindWeapons);
                if (visit == 5 && scene.name == "Zone4")
                {
                    Mark("PM-02", "zone4ReturnRoute");
                }
            }
            switch (visit)
            {
                case 1 when scene.name == "Zone1":
                    Check("PM-01", Smoke);
                    break;
                case 2 when scene.name == "Zone2":
                    Check("PM-01", FirstArrival);
                    Check("PM-06", EntryMusic);
                    break;
                case 3 when scene.name == "Zone3":
                    Check("AI-01", Weapons);
                    break;
                case 6 when scene.name == "Zone2":
                    Check("PM-02", FinalReturn);
                    break;
            }
        }

        void Smoke()
        {
            float x = probe.Target.transform.position.x;
            float axis = Horizontal();
            bool right = axis > .5f;
            if (right) Mark("PM-01", "rightInput");
            if (seen["PM-01"].Contains("rightInput") && x - origin > 2f) Mark("PM-01", "rightDisplacement");
            if (Mathf.Abs(x - origin) > .01f || Mathf.Abs(axis) > .5f) moved = true;
            if (!moved && Read<int>("Actions")==0) Check("PM-06", StartupMusic);
            else if (right && x > lastX) Check("PM-06", MovementMusic);
            lastX = x;
        }

        void FirstArrival()
        {
            if (sampledZone2) return;
            sampledZone2 = true;
            if (Read<int>("Actions") > 0 && probe.Scenes[0] == "Assets/2DGamekit/Scenes/Zone1.unity" &&
                probe.Scenes[1] == "Assets/2DGamekit/Scenes/Zone2.unity") Mark("PM-01", "firstZone2");
            var history = Read<string[]>("History");
            if (history.Length == 1 && history[0] == "0|1|5|0") Mark("PM-01", "zone1FullHealth");
        }

        void Music(string phase)
        {
            if (!seen["PM-06"].Contains(phase) && music.CheckPhase(phase, out var details))
                Mark("PM-06", phase, details + " actions=" + Read<int>("Actions"));
        }

        void StartupMusic() => Music("beforePolicy");
        void MovementMusic() => Music("movingRight");
        void EntryMusic()
        {
            if (Time.realtimeSinceStartupAsDouble - firstArrivalTime <= 2.0) Music("zone2Entry");
        }
        void StopMusic() => Music("afterStop");

        // FinalBridge.End releases the virtual keyboard before setting the test result visible to the coroutine.
        public IEnumerator ObserveStopped()
        {
            if (Read<string>("Result") == null || SceneManager.GetActiveScene().name != "Zone2") yield break;
            Mark("PM-06", "stopObserved");
            double end = Time.realtimeSinceStartupAsDouble + 2.0;
            while (Time.realtimeSinceStartupAsDouble < end && !seen["PM-06"].Contains("afterStop") && Error("PM-06") == null)
            {
                yield return null;
                Check("PM-06", StopMusic);
            }
        }

        void BindWeapons()
        {
            var type = Kit("InventoryItem");
            var items = UnityEngine.Object.FindObjectsByType(type).Cast<Behaviour>()
                .Where(i => i.gameObject.scene == probe.Target.gameObject.scene && i.isActiveAndEnabled).ToArray();
            Behaviour Find(string key) => items.Single(i => (string)type.GetField("inventoryKey").GetValue(i) == key);
            var staff = Find("Staff");
            var trigger = staff.GetComponent<CircleCollider2D>();
            if (staff.gameObject != Find("Gun").gameObject || !trigger || !trigger.isTrigger || !trigger.enabled)
                throw new InvalidOperationException("SETUP shared WeaponPickup trigger");
            weapons = probe.Target.gameObject.AddComponent<WeaponContactProbe>();
            weapons.LogPrefix = "FINAL_OBS AI-01";
            weapons.Target = trigger;
            weapons.TrackGround(probe.Target.GetComponent(Kit("CharacterController2D")), Kit("MovingPlatform"));
        }

        void Weapons()
        {
            if (!weapons || probe.Restored == null || seen["AI-01"].Count == Checks["AI-01"].Length) return;
            if (weapons.PlatformRise > .25f && !seen["AI-01"].Contains("platformRise"))
                Mark("AI-01", "platformRise", $"dy={weapons.PlatformRise:F3}");
            if (!weapons.Touched)
            {
                if (!seen["AI-01"].Contains("weaponsInitiallyOff") && probe.Ready &&
                    !Has(probe.Restored, "Staff") && !Has(probe.Restored, "Gun") && !Enabled("MeleeAttack") && !Enabled("RangedAttack"))
                    Mark("AI-01", "weaponsInitiallyOff");
                return;
            }
            Mark("AI-01", "weaponContact");
            var live = probe.Snapshot();
            if (Has(live, "Staff") && Has(live, "Gun"))
            {
                Mark("AI-01", "bothWeapons");
                if (probe.Ready && Enabled("MeleeAttack") && Enabled("RangedAttack"))
                    Mark("AI-01", "attacksEnabled");
                if (Read<int>("Completed") >= 4) Mark("AI-01", "weaponGoal");
            }
        }

        void FinalReturn()
        {
            if (seen["PM-02"].Contains("movedAfterRestore")) return;
            if (!seen["PM-02"].Contains("zone2Return"))
            {
                Mark("PM-02", "zone2Return");
                if (probe.Scenes[4] == "Assets/2DGamekit/Scenes/Zone4.unity" &&
                    Read<string[]>("History").Count(row => row.StartsWith("14|4|", StringComparison.Ordinal)) == 1)
                    Mark("PM-02", "zone4ExitOnce");
            }
            if (!Matches(probe.Restored, AtEnd)) return;
            Mark("PM-02", "allItemsRestored");
            if (!probe.Ready || !Matches(probe.Snapshot(), AtEnd)) { direction = 0; return; }
            Mark("PM-02", "control");
            float axis = Horizontal();
            int next = axis > .5f ? 1 : axis < -.5f ? -1 : 0;
            float x = probe.Target.transform.position.x;
            if (direction != next) { direction = next; controlX = x; }
            if (direction * (x - controlX) >= .25f) Mark("PM-02", "movedAfterRestore", $"axis={axis} dx={x-controlX:F2}");
        }

        public void Dispose()
        {
            if (weapons) UnityEngine.Object.Destroy(weapons);
        }
    }
}
