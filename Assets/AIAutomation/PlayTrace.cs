#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Gamekit2D
{
    // One row per test input or policy action.
    // PlayerInput is sampled BEFORE the next Update applies the pending keyboard state.
    internal sealed class PlayTrace : IDisposable
    {
        [Serializable]
        sealed class Sample
        {
            public string runId, caseId, scene, stage, model, source, guide;
            public bool nextInteract, interactDown;
            public int frame, action, stageStep, hp, move, jumpAction, weapon;
            public double realSeconds, fixedTime;
            public float x, y, nextX, readX, readY;
            public bool nextDown, nextJump, nextMelee, nextGun, haveControl, jumpDown,
                jumpHeld, meleeDown, gunHeld, grounded, staff, gun, key1, key2, key3;
        }

        readonly StreamWriter writer;
        readonly Sample row;
        readonly double started;

        PlayTrace(string runId, string caseId, string file)
        {
            row = new Sample { runId = runId, caseId = caseId };
            started = Time.realtimeSinceStartupAsDouble;
            writer = new StreamWriter(new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read),
                                      new UTF8Encoding(false), 32768);
        }

        public static PlayTrace Open(string replayCase = null)
        {
            var args = EllenRun.LaunchArguments;
            int i = Array.IndexOf(args, "-ellenTrace");
            if (i < 0) return null;
            if (i + 2 >= args.Length || !Regex.IsMatch(args[i+1], @"^[A-Za-z0-9_-]+/[A-Za-z0-9_-]+$") ||
                !Regex.IsMatch(args[i+2], @"^[A-Za-z0-9_-]+$"))
                throw new ArgumentException("SETUP invalid trace identifiers");
            // A single-condition job uses the case ID from -ellenTrace.
            if (replayCase == "AI-08" && args[i+2] == replayCase) replayCase = null;
            if (replayCase != null && !Regex.IsMatch(replayCase, @"^PM-[0-9]+$"))
                throw new ArgumentException("SETUP invalid replay ID");
            string name = replayCase == null ? "trace.jsonl" : $"trace-{replayCase}.jsonl";
            string file = Path.Combine(Application.dataPath, "..", "TestResults", args[i+1], name);
            return new PlayTrace(args[i+1], replayCase ?? args[i+2], file);
        }

        public void Record(EllenStage stage, int step, PlayerCharacter player, InventoryController items,
                           bool grounded, int move, int jumpAction, int weapon,
                           float horizontal, bool down, bool jump, bool melee, bool gun,
                           string replay = null, bool interact = false, string guide = null)
        {
            var input = PlayerInput.Instance;
            var pos = player.transform.position;
            row.frame = Time.frameCount;
            row.action = EllenRun.Actions;
            row.stageStep = step;
            row.realSeconds = Time.realtimeSinceStartupAsDouble - started;
            row.fixedTime = Time.fixedTimeAsDouble;
            row.stage = stage.label;
            row.model = stage.behaviorName;
            row.source = !input.HaveControl ? "NoControl" : "Policy";
            row.guide = guide;
            if (guide != null) row.source = "RouteAssist";
            if (replay != null) { row.model = ""; row.source = replay; }
            row.scene = player.gameObject.scene.name;
            row.x = pos.x;
            row.y = pos.y;
            row.grounded = grounded;
            row.hp = player.damageable.CurrentHealth;
            row.staff = items.HasItem("Staff");
            row.gun = items.HasItem("Gun");
            row.key1 = items.HasItem("Key1");
            row.key2 = items.HasItem("Key2");
            row.key3 = items.HasItem("Key3");
            row.move = move;
            row.jumpAction = jumpAction;
            row.weapon = weapon;
            row.nextX = horizontal;
            row.nextDown = down;
            row.nextJump = jump;
            row.nextMelee = melee;
            row.nextGun = gun;
            row.nextInteract = interact;
            row.interactDown = input.Interact.Down;
            row.haveControl = input.HaveControl;
            row.readX = input.Horizontal.Value;
            row.readY = input.Vertical.Value;
            row.jumpDown = input.Jump.Down;
            row.jumpHeld = input.Jump.Held;
            row.meleeDown = input.MeleeAttack.Down;
            row.gunHeld = input.RangedAttack.Held;
            writer.WriteLine(JsonUtility.ToJson(row));
            if (row.action % 50 == 0) writer.Flush();
        }

        public void WriteReplay(BoxReplay.Sample sample)
        {
            sample.runId = row.runId;
            sample.caseId = row.caseId;
            sample.action = ++row.action;
            sample.realSeconds = Time.realtimeSinceStartupAsDouble - started;
            writer.WriteLine(JsonUtility.ToJson(sample));
        }

        public void Dispose() => writer.Dispose();
    }
}
#endif
