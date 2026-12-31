#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Gamekit2D
{
    [DefaultExecutionOrder(-200)]
    public sealed class RecoveryReplay : MonoBehaviour
    {
        public static string Failure { get; private set; }
        void Update() => EllenRun.ApplyInput();

        public static IEnumerator Exercise(string mode)
        {
            Failure = null;
            EllenRun.Open(11, true, true, true);
            yield return SceneManager.LoadSceneAsync("Assets/2DGamekit/Scenes/Zone4.unity");
            yield return null; // PlayerCharacter.Start must capture its own original spawn first.
            var p = EllenRun.StagePlayer;
            if (!p || !EllenRun.Active || EllenRun.Options.Assisted || Time.timeScale != 1)
                throw new InvalidOperationException("SETUP expected unassisted Zone4");
            var driver = p.gameObject.AddComponent<RecoveryReplay>();
            try { yield return driver.Run(p, mode); }
            finally { Destroy(driver); EllenRun.Stop(); }
        }

        IEnumerator Run(PlayerCharacter p, string mode)
        {
            var body = p.GetComponent<Rigidbody2D>();
            var cc = p.GetComponent<CharacterController2D>();
            var inv = p.GetComponent<InventoryController>();
            var hp = p.damageable;
            var tick = new WaitForFixedUpdate();
            var input = PlayerInput.Instance;
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var last = typeof(PlayerCharacter).GetField("m_LastCheckpoint", flags);
            var start = (Vector2)typeof(PlayerCharacter).GetField("m_StartingPosition", flags).GetValue(p);
            var check = FindObjectsByType<Checkpoint>().Single(c =>
                Vector2.Distance(c.transform.position, new Vector2(-15.51f, -8.23f)) < .3f);
            var floor = Physics2D.RaycastAll(new Vector2(-17.45f, -6f), Vector2.down, 2.4f, cc.groundedLayerMask)
                .FirstOrDefault(h => !h.collider.isTrigger && h.normal.y > .8f && !h.collider.GetComponentInParent<MovingPlatform>());
            if (!floor.collider) throw new InvalidOperationException("SETUP Zone4e floor");
            body.position = floor.point + Vector2.up * .02f;
            for (int i = 0; i < 75; ++i) yield return tick;
            if (!input || !input.HaveControl || !cc.IsGrounded || (Checkpoint)last.GetValue(p) == check ||
                hp.CurrentHealth != hp.startingHealth || ScreenFader.IsFading)
                throw new InvalidOperationException($"SETUP pos={body.position} control={input.HaveControl} hp={hp.CurrentHealth} last={last.GetValue(p)}");
            int n = 0;
            void Send(int x, bool jump, string phase)
            {
                EllenRun.Keys(x, false, jump, false, false);
                EllenRun.Trace?.Record(EllenStage.Route[11], n++, p, inv, cc.IsGrounded, -1, -1, -1,
                    x, false, jump, false, false, false, phase);
            }

            if (mode == "Frame")
            {
                int first = Time.frameCount;
                var origin = body.position;
                bool right = false, jump = false;
                float rise = 0;
                for (int i = 0; i < 110; ++i)
                {
                    Send(i < 7 ? 1 : 0, i >= 34 && i < 46, "Frame");
                    yield return tick;
                    rise = Mathf.Max(rise, body.position.y - origin.y);
                    right |= input.Horizontal.Value > .5f;
                    jump |= input.Jump.Held;
                }
                Debug.Log($"ELLEN_QA FRAME physics={n} frames={Time.frameCount-first} origin={origin} end={body.position} right={right} jump={jump} rise={rise:F3}");
                if (!right || !jump || rise < .2f || body.position.x < origin.x + .4f) Failure = "RUN_FAIL replay input or motion missing";
                yield break;
            }

            // Walk into the real checkpoint, then away so staying at the hit position cannot pass.
            var point = (Vector2)check.transform.position;
            // A slow frame can contain several physics ticks before Update
            // delivers the requested key. Read back the actual approach and
            // walk away before applying damage. Never move the checkpoint.
            for (int i = 0; i < 50 && (Checkpoint)last.GetValue(p) != check; ++i)
            {
                Send(1, false, "Approach");
                yield return tick;
            }
            bool leftRead = false;
            for (int i = 0; i < 50; ++i)
            {
                Send(-1, false, "Return");
                yield return tick;
                leftRead |= input.Horizontal.Value < -.5f;
                if (leftRead && body.position.x <= point.x - .9f) break;
            }
            for (int i = 0; i < 50; ++i)
            {
                Send(0, false, "Release");
                yield return tick;
                if (i >= 19 && Mathf.Abs(input.Horizontal.Value) < .01f && cc.IsGrounded) break;
            }
            bool lethal = mode == "Death";
            int before = hp.CurrentHealth;
            var expected = lethal ? start : point;
            var hit = body.position;
            Debug.Log($"ELLEN_QA CHECKPOINT start={start} checkpoint={point} registered={(Checkpoint)last.GetValue(p)==check} hit={hit} hp={before} control={input.HaveControl}");
            if (!leftRead || Mathf.Abs(input.Horizontal.Value) >= .01f || (Checkpoint)last.GetValue(p) != check ||
                Vector2.Distance(point, hit) < .7f ||
                before != hp.startingHealth || !input.HaveControl || !cc.IsGrounded || Application.isBatchMode)
                throw new InvalidOperationException("SETUP checkpoint approach or Play environment");

            int deaths = 0;
            void CountDeath(Damager d, Damageable target) => deaths++;
            hp.OnDie.AddListener(CountDeath);
            var source = new GameObject("QA single damage stimulus");
            try
            {
                var d = source.AddComponent<Damager>();
                d.enabled = false;
                d.forceRespawn = true;
                d.damage = lethal ? before : 1;
                source.transform.position = p.transform.position + Vector3.right;
                hp.TakeDamage(d);
                Debug.Log($"ELLEN_QA HIT force={d.forceRespawn} damage={d.damage} hp={hp.CurrentHealth} deaths={deaths} control={input.HaveControl}");
                if (hp.CurrentHealth != before - d.damage || input.HaveControl || deaths != (lethal ? 1 : 0))
                { Failure = "Incorrect damage, death count or control release"; yield break; }

                var group = lethal ? ScreenFader.Instance.gameOverCanvasGroup : ScreenFader.Instance.faderCanvasGroup;
                float peak = 0;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (!input.HaveControl && clock.Elapsed.TotalSeconds < 14)
                {
                    Send(0, false, "WaitForFade");
                    yield return null;
                    peak = Mathf.Max(peak, group.alpha);
                }
                Debug.Log($"ELLEN_QA RECOVER kind={mode} expected={expected} actual={body.position} hp={hp.CurrentHealth} deaths={deaths} peak={peak:F2} alpha={group.alpha:F2} control={input.HaveControl}");
                if (!input.HaveControl || peak < .98f || group.alpha > .02f || ScreenFader.IsFading ||
                    Vector2.Distance(expected, body.position) > .35f || deaths != (lethal ? 1 : 0) ||
                    hp.CurrentHealth != (lethal ? hp.startingHealth : before - 1))
                { Failure = "Incorrect respawn position, HP, fade or control"; yield break; }
                var restored = body.position;
                bool read = false;
                for (int i = 0; i < 60 && body.position.x < restored.x + .3f; ++i)
                {
                    Send(1, false, "PostRecovery");
                    yield return tick;
                    read |= input.Horizontal.Value > .5f;
                }
                Debug.Log($"ELLEN_QA MOVE read={read} dx={body.position.x-restored.x:F3}");
                if (!read || body.position.x < restored.x + .25f) Failure = "Movement not restored";
            }
            finally { hp.OnDie.RemoveListener(CountDeath); Destroy(source); }
        }
    }
}
#endif
