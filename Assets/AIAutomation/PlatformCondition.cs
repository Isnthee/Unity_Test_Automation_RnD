#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Gamekit2D
{
    // AI-05 uses the original box, pressure pad, lift and door. Only the
    // initial player position and the four prerequisite items are fixtures.
    [DefaultExecutionOrder(-200)]
    public sealed class PlatformCondition : MonoBehaviour
    {
        readonly WaitForFixedUpdate tick = new WaitForFixedUpdate();
        Action<bool, string> check;
        PlayerCharacter player;
        CharacterController2D motor;
        Rigidbody2D body;
        InventoryController items;
        PlayTrace trace;
        StageEvidence evidence;
        int step;

        void Update() => EllenRun.ApplyInput();

        public static IEnumerator Run(Action<bool, string> check)
        {
            var p = EllenRun.StagePlayer;
            check(p && EllenRun.Active && EllenRun.SingleStage && EllenRun.Actions == 0 &&
                  !EllenRun.SelectedModels.Any() && p.gameObject.scene.name == "Zone4", "SETUP Zone4 for AI-05");
            var driver = p.gameObject.AddComponent<PlatformCondition>();
            try
            {
                driver.check = check;
                driver.player = p;
                driver.motor = p.GetComponent<CharacterController2D>();
                driver.body = p.GetComponent<Rigidbody2D>();
                driver.items = p.GetComponent<InventoryController>();
                yield return driver.Prepare();
                using (driver.trace = PlayTrace.Open())
                using (driver.evidence = new StageEvidence("Zone4b"))
                {
                    yield return driver.Exercise();
                    check(driver.evidence.Failure == null, driver.evidence.Failure);
                    Debug.Log($"ELLEN_QA SUMMARY Zone4b seen={driver.evidence.Seen} killed={driver.evidence.Kills} facts={string.Join(",",driver.evidence.Facts)}");
                }
            }
            finally
            {
                EllenRun.NeutralRide = false;
                if (driver) Destroy(driver);
            }
        }

        IEnumerator Prepare()
        {
            for (int i=0; i<450 && (!PlayerInput.Instance || !PlayerInput.Instance.HaveControl || ScreenFader.IsFading); i++)
                yield return tick;
            var floor = Physics2D.RaycastAll(new Vector2(-40.5f,3f), Vector2.down, 3f, motor.groundedLayerMask)
                .FirstOrDefault(h => !h.collider.isTrigger && h.normal.y > .8f && Mathf.Abs(h.point.y-.75f) < .3f &&
                                     !h.collider.GetComponentInParent<MovingPlatform>());
            check(floor.collider && PlayerInput.Instance && PlayerInput.Instance.HaveControl && !ScreenFader.IsFading,
                "SETUP missing static bank or player control");
            body.position = floor.point + Vector2.up*.02f;
            for (int i=0; i<25; i++) yield return tick;
            check(motor.IsGrounded && Vector2.Distance(body.position,floor.point)<.3f &&
                  player.damageable.CurrentHealth==5 && PlayerInput.Instance.HaveControl, "SETUP unsafe bank");
        }

        void InputStep(string phase, int x=0, bool jump=false, bool melee=false, bool gun=false)
        {
            check(EllenRun.Active && player && PlayerInput.Instance.HaveControl, "RUN_FAIL lost control "+phase+" "+EllenRun.Result);
            EllenRun.Keys(x,false,jump,melee,gun);
            trace?.Record(EllenStage.Route[8],step++,player,items,motor.IsGrounded,
                          -1,-1,-1,x,false,jump,melee,gun,replay:phase);
        }

        IEnumerator Hold(string phase,int ticks,int x=0,bool gun=false)
        {
            for (int i=0; i<ticks; i++)
            {
                InputStep(phase,x,gun:gun);
                yield return tick;
            }
        }

        bool Seen(string fact) => evidence.Facts.Contains(fact);
        void Require(string fact) => check(Seen(fact),"EFFECT_MISSING "+fact+" "+body.position);

        IEnumerator Leap(string phase, float targetX, bool melee=false, bool shoot=false)
        {
            float startY = body.position.y;
            bool airborne = false;
            for (int i=0; i<78; i++)
            {
                float dx = targetX-body.position.x;
                int direction = Mathf.Abs(dx)<.18f ? 0 : Math.Sign(dx);
                InputStep(phase,direction,i<32,melee && i>=7 && i<32 && i%8<3,shoot && i>=11 && i<19);
                yield return tick;
                airborne |= !motor.IsGrounded && body.position.y > startY+.35f;
                if (airborne && motor.IsGrounded && i>10) break;
            }
            Debug.Log($"ELLEN_QA LAND phase={phase} pos={body.position} grounded={motor.IsGrounded} hp={player.damageable.CurrentHealth}");
            check(airborne && motor.IsGrounded,"RUN_FAIL NOT_REACHED "+phase+" "+body.position);
        }

        IEnumerator Exercise()
        {
            yield return Hold("Ready",45);
            yield return Leap("ApproachBox",-43.65f);
            for (int i=0; i<180 && body.position.x > -48.9f; i++)
            {
                InputStep("PushBox",-1);
                yield return tick;
            }
            yield return Hold("ReleaseBox",14);
            Require("boxContact");
            Require("onPad");
            Require("pressed");
            Require("liftMoved");
            var lift = EllenRun.RideTarget;
            check(lift,"SETUP missing pressure pad lift");

            yield return Leap("MountBox",-50.95f);
            check(motor.GroundColliders.Any(c=>c && c.GetComponentInParent<Pushable>()),
                "RUN_FAIL NOT_REACHED top of the box "+body.position);
            // Launch while the lift travels towards the box. No fixture or
            // platform state changes are made after the initial placement.
            for (int i=0; i<220 && lift.transform.position.x < -57.85f; i++)
            {
                InputStep("WaitForLift");
                yield return tick;
            }
            Debug.Log($"ELLEN_QA BOARD from={body.position} lift={lift.transform.position}");
            yield return Leap("BoardLift",-56.35f);
            check(motor.GroundColliders.Any(c=>c && c.GetComponentInParent<MovingPlatform>()==lift),
                "RUN_FAIL NOT_REACHED linked platform "+body.position+" lift="+lift.transform.position);

            // One fixed window. StageEvidence only starts measuring once the
            // original input axis and the character's own velocity reach zero.
            Debug.Log($"ELLEN_QA HANDOFF input=keyboard phase=neutral_ride action={EllenRun.Actions}");
            EllenRun.NeutralRide = true;
            yield return Hold("PlatformNeutral",32);
            EllenRun.NeutralRide = false;
            Debug.Log($"ELLEN_QA HANDOFF input=keyboard phase=after_ride action={EllenRun.Actions}");
            Require("neutralAboard");
            Require("aboard");
            Require("carried");

            // Shoot across the lower ledge while rising. A melee swing can miss
            // when the enemy spawns near the far end of its patrol area.
            yield return Leap("FirstLedge",-60.5f,shoot:true);
            yield return Hold("ReleaseAttack",18);
            Require("enemy1");
            Require("kill1");
            yield return Leap("UpperLedge",-65f,melee:true);
            yield return Hold("Recover",26);
            check(body.position.y>12 && body.position.y<13.5f,"RUN_FAIL NOT_REACHED upper ledge "+body.position);
            yield return Hold("FaceSwitch",4,-1);
            yield return Hold("Stop",10);
            yield return Hold("Fire",22,gun:true);
            for (int i=0; i<180 && !Seen("opened"); i++)
            {
                InputStep("WaitForDoor");
                yield return tick;
            }
            Require("bulletHit");
            Require("switchEvent");
            Require("switchChanged");
            Require("opened");
            for (int i=0; i<175 && body.position.x > -73.5f; i++)
            {
                InputStep("ThroughDoor",-1);
                yield return tick;
            }
            yield return Hold("Release",6);
            Require("rightOfDoor");
            Require("through");
        }
    }
}
#endif
