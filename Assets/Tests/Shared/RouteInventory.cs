using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace EllenQA
{
    // Independent fixture. This assembly does not reference the game or its policy.
    [Serializable]
    public sealed class RouteSpec
    {
        [Serializable] public sealed class Stage
        {
            public int index;
            public string stage, scene, model, behavior;
            public int observations;
            public int[] branches;
            public string[] minimumItems, optionalItems;
        }

        [Serializable] public sealed class Rules
        {
            public string[] retainOnceAcquired;
        }

        public string version;
        [Serializable] public sealed class Initial { public int hp; public string[] items; }
        [Serializable] public sealed class Goal { public float x, y, halfWidth, halfHeight; public int minHp; }
        public Initial initialState;
        public Goal finalGoal;
        public string[] sceneSequence, bossDoorRequiredKeys;
        public string[] trackedItems;
        public Stage[] stages;
        public Rules inventoryRules;

        public string CheckModels(IEnumerable<string> names)
        {
            var files = new HashSet<string>(names);
            var missing = stages.FirstOrDefault(s => !files.Contains(s.model));
            return missing == null ? null : "MODEL_MISSING " + missing.stage;
        }

        public bool AtGoal(Vector2 pos, int hp, double elapsed) =>
            elapsed < 600 && hp >= finalGoal.minHp &&
            pos.x > finalGoal.x - finalGoal.halfWidth && pos.x < finalGoal.x + finalGoal.halfWidth &&
            pos.y > finalGoal.y - finalGoal.halfHeight && pos.y < finalGoal.y + finalGoal.halfHeight;

        public static RouteSpec Load()
        {
            string path = Path.Combine(Application.dataPath, "..", "Config", "EllenQA", "RouteSpec.json");
            var spec = JsonUtility.FromJson<RouteSpec>(File.ReadAllText(path));
            if (spec.version != "2.0" || spec.stages.Length != 16 ||
                spec.stages.Where((s,i) => i != s.index).Any() ||
                !spec.inventoryRules.retainOnceAcquired.Contains("Key1"))
                throw new InvalidDataException("SETUP Invalid route specification: " + path);
            return spec;
        }
    }

    // Use one ledger per run. Only valid snapshots after restoration enter Observe.
    public sealed class RouteInventory
    {
        public readonly RouteSpec Spec;
        readonly HashSet<string> acquired = new HashSet<string>();
        public string Failure { get; private set; }
        public int Completed { get; private set; }

        public RouteInventory(RouteSpec spec) => Spec = spec;

        public string Completion => Failure ?? (Completed == Spec.stages.Length ? null : "ROUTE_INCOMPLETE");

        public void Observe(string point, string csv)
        {
            if (Failure != null) return;
            var actual = new HashSet<string>(csv.Split(','));
            foreach (var key in Spec.inventoryRules.retainOnceAcquired)
            {
                if (actual.Contains(key)) acquired.Add(key);
                else if (acquired.Contains(key))
                {
                    Failure = $"INVENTORY_LOST {key} at={point} remaining={csv}";
                    return;
                }
            }
        }

        public void Reach(string entry)
        {
            if (Failure != null) return;
            var fields = entry.Split('|');
            if (Spec.stages.Take(Completed).Any(s => s.stage == fields[0]))
            {
                Failure = "DUPLICATE " + fields[0];
                return;
            }
            if (fields.Length != 4 || Completed >= Spec.stages.Length)
            {
                Failure = "ORDER unexpected entry " + entry;
                return;
            }
            var stage = Spec.stages[Completed];
            if (fields[0] != stage.stage || fields[1] != stage.scene)
            {
                Failure = $"ORDER expected={stage.stage}/{stage.scene} actual={entry}";
                return;
            }
            if (!int.TryParse(fields[2], out int hp) || hp < 1)
            {
                Failure = "INVALID_HP " + entry;
                return;
            }
            Observe(stage.stage, fields[3]);
            if (Failure != null) return;
            var actual = new HashSet<string>(fields[3].Split(','));
            actual.IntersectWith(Spec.trackedItems);
            string missing = stage.minimumItems.FirstOrDefault(key => !actual.Contains(key));
            string extra = actual.Except(stage.minimumItems).Except(stage.optionalItems).FirstOrDefault();
            if (missing != null) Failure = $"ITEM_MISSING {missing} at={stage.stage}";
            else if (extra != null) Failure = $"UNEXPECTED_ITEM {extra} at={stage.stage}";
            else Completed++;
        }
    }
}
