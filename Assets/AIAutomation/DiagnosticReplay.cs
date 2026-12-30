#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Gamekit2D
{
    // Two controlled keyboard challenges. Neither fabricates a policy completion.
    [DefaultExecutionOrder(-200)]
    public sealed class DiagnosticReplay : MonoBehaviour
    {
        public static string Failure { get; private set; }
        void Update() => EllenRun.ApplyInput();

        public static IEnumerator Exercise(string mode)
        {
            Failure = null;
            bool gap = mode.StartsWith("Gap", StringComparison.Ordinal);
            int index = gap ? 5 : 14;
            EllenRun.Open(index, true, true, true);
            string scene = gap ? "Zone3" : "Zone4";
            yield return SceneManager.LoadSceneAsync($"Assets/2DGamekit/Scenes/{scene}.unity");
            yield return null;
            var p = EllenRun.StagePlayer;
            if (!p || !EllenRun.Active || EllenRun.Options.Assisted)
                throw new InvalidOperationException("SETUP missing replay player");
            var driver = p.gameObject.AddComponent<DiagnosticReplay>();
            var cc = p.GetComponent<CharacterController2D>();
            var body = p.GetComponent<Rigidbody2D>();
            var inv = p.GetComponent<InventoryController>();
            var tick = new WaitForFixedUpdate();
            if (gap)
            {
                var floor = Physics2D.RaycastAll(new Vector2(46f,16f),Vector2.down,3f,cc.groundedLayerMask)
                    .FirstOrDefault(h => !h.collider.isTrigger && h.normal.y>.8f && !h.collider.GetComponentInParent<MovingPlatform>());
                if (!floor.collider) throw new InvalidOperationException("SETUP Zone3d gap");
                body.position = floor.point + Vector2.up * .02f;
            }
            for (int i=0; i<80; ++i) yield return tick;
            if (!cc.IsGrounded || !PlayerInput.Instance.HaveControl || !EllenRun.Active || ScreenFader.IsFading)
                throw new InvalidOperationException("SETUP need grounded control");
            Debug.Log($"ELLEN_QA CHALLENGE mode={mode} pos={body.position} hp={p.damageable.CurrentHealth}");
            using (var evidence = new StageEvidence(gap ? "Zone3d" : "Zone4h"))
            {
                try
                {
                    int jumpAt = mode=="GapEarly" ? 14 : 34;
                    float peak = body.position.y;
                    bool jumpRead = false, landed = false, fell = false;
                    float prev = body.position.x;
                    for (int i=0; i<(gap ? 105 : 240) && p; ++i)
                    {
                        var input = PlayerInput.Instance;
                        int x = gap ? -1 : mode=="ExitPulse" && body.position.x >= 5.4f && i%5 >= 2 ? 0 : 1;
                        bool jump = gap && i>=jumpAt && i<jumpAt+22;
                        if (gap && i==jumpAt)
                        {
                            var enemies = FindObjectsByType<EnemyBehaviour>().Where(e => e.transform.position.y>11)
                                .Select(e => e.transform.position.ToString()).ToArray();
                            Debug.Log($"ELLEN_QA JUMP step={i} pos={body.position} grounded={cc.IsGrounded} vx={(body.position.x-prev)/Time.fixedDeltaTime:F2} enemies={string.Join(",",enemies)}");
                        }
                        prev = body.position.x;
                        if (!input.HaveControl) { x=0; jump=false; }
                        EllenRun.Keys(x,false,jump,false,false);
                        EllenRun.Trace?.Record(EllenStage.Route[index],i,p,inv,cc.IsGrounded,-1,-1,-1,x,false,jump,false,false,false,mode);
                        yield return tick;
                        evidence.Poll();
                        if (!p) break;
                        jumpRead |= input.Jump.Held;
                        peak = Mathf.Max(peak,body.position.y);
                        if (gap)
                        {
                            landed = body.position.x<39 && cc.IsGrounded && body.position.y>=13;
                            fell = body.position.y<8;
                            if (landed || fell) break;
                        }
                        else if (evidence.Facts.Contains("exitContact")) break;
                    }
                    if (gap)
                    {
                        Debug.Log($"ELLEN_QA GAP mode={mode} jumpRead={jumpRead} peak={peak:F2} landed={landed} fell={fell} pos={body.position} hp={p.damageable.CurrentHealth}");
                        if (!jumpRead || !landed) Failure = "RUN_FAIL gap crossing " + mode;
                    }
                    else
                    {
                        if (!evidence.Facts.Contains("exitContact")) { Failure = "RUN_FAIL NOT_REACHED exit trigger"; yield break; }
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        while (!evidence.Ready && clock.Elapsed.TotalSeconds < 12)
                        {
                            if (p)
                            {
                                EllenRun.Keys(0,false,false,false,false);
                                EllenRun.Trace?.Record(EllenStage.Route[index],EllenRun.Actions-1,p,inv,cc.IsGrounded,-1,-1,-1,0,false,false,false,false,false,"ExitFade");
                            }
                            yield return null;
                            evidence.Poll();
                        }
                        Debug.Log($"ELLEN_QA EXIT mode={mode} scene={SceneManager.GetActiveScene().name} facts={string.Join(",",evidence.Facts)} policies={EllenRun.SelectedModels.Length}");
                        if (!evidence.Facts.Contains("goalArea")) Failure = "ROUTE_SIGNAL missed geometric goal";
                        else if (!evidence.Ready || !evidence.Facts.Contains("zone2")) Failure = "EFFECT_MISSING Zone2 restoration";
                    }
                    if (evidence.Failure != null) Failure = evidence.Failure;
                }
                finally { if (driver) Destroy(driver); EllenRun.Stop(); }
            }
        }
    }
}
#endif
