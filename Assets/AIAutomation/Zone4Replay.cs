#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Gamekit2D
{
    public sealed partial class GameplayReplay
    {
        Checkpoint LastCheckpoint => (Checkpoint)typeof(PlayerCharacter).GetField("m_LastCheckpoint",
            BindingFlags.NonPublic | BindingFlags.Instance).GetValue(player);

        public static IEnumerator RetryCrossing(Action<bool,string> assert)
        {
            GameplayReplay driver = null;
            EllenRun.Open(7,true,observeRecovery:true);
            try
            {
                yield return SceneManager.LoadSceneAsync("Assets/2DGamekit/Scenes/Zone4.unity");
                yield return null;
                var p=EllenRun.StagePlayer;
                assert(p && EllenRun.Active && !EllenRun.Options.FirstKey,"SETUP missing player or invalid options");
                driver=p.gameObject.AddComponent<GameplayReplay>();
                driver.player=p;
                driver.check=assert;
                driver.id="AI-08";
                yield return driver.Run();
            }
            finally
            {
                if(driver)
                {
                    foreach(var release in driver.cleanup) release();
                    Destroy(driver);
                }
                EllenRun.Stop();
            }
        }

        IEnumerator Crossing()
        {
            var cp=FindObjectsByType<Checkpoint>().Single(c=>Vector2.Distance(c.transform.position,new Vector2(-23.43f,4.76f))<.3f);
            var acid=FindObjectsByType<Damager>().Single(d=>d.forceRespawn && d.name=="Acid" && d.transform.position.y > -3);
            var box=FindObjectsByType<Pushable>().Single(b=>b.transform.position.y>3);
            var door=new Vector2(-7.47f,2.4f);
            bool Blocked()=>Physics2D.OverlapPointAll(door,motor.groundedLayerMask).Any(c=>!c.isTrigger && c.name=="DoorSprite");
            var needed=new[]{"Staff","Gun","Key1","Key2"};
            foreach(var item in needed) if(!inventory.HasItem(item)) inventory.AddItem(item);
            check(Blocked() && LastCheckpoint!=cp && box.transform.position.x> -28,"SETUP invalid entrance");
            Debug.Log($"ELLEN_QA PREREQ items={string.Join(",",needed)} pos={body.position} closed=True box={box.transform.position}");
            int acidHits=0,writes=0,deaths=0;
            void Damage(Damager d,Damageable t){if(d==acid)acidHits++;}
            void Changed(Damageable d)=>writes++;
            void Death(Damager d,Damageable t)=>deaths++;
            hp.OnTakeDamage.AddListener(Damage);
            hp.OnHealthSet.AddListener(Changed);
            hp.OnDie.AddListener(Death);
            cleanup.Add(()=>{if(hp){hp.OnTakeDamage.RemoveListener(Damage);hp.OnHealthSet.RemoveListener(Changed);hp.OnDie.RemoveListener(Death);}});
            EllenRun.StartPolicy(player);
            for(int i=0;i<1450 && EllenRun.Active && acidHits==0 && box.transform.position.y>3.45f;i++)yield return tick;
            Debug.Log($"ELLEN_QA CROSS open={!Blocked()} checkpoint={LastCheckpoint==cp} pos={body.position} box={box.transform.position} actions={EllenRun.Actions}");
            check(EllenRun.Active && EllenRun.SelectedModels.SequenceEqual(new[]{"Assets/MLAgents/Models/EllenZone4a.onnx"}) &&
                !Blocked() && LastCheckpoint==cp && box.transform.position.x< -30.5f && box.transform.position.y<=3.45f &&
                acidHits==0 && hp.CurrentHealth==5,"RUN_FAIL NOT_REACHED box after entrance");
            // Suspend inference once the policy has opened the door and pushed the box.
            // The remaining actions reproduce a fall and a second attempt with normal keys.
            Destroy(player.GetComponent<Unity.MLAgents.DecisionRequester>());
            Destroy(player.GetComponent<EllenAgent>());
            yield return null;
            Debug.Log("ELLEN_QA HANDOFF policy=EllenZone4a input=keyboard phase=fall_and_retry");
            yield return Hold("WaitForBox",28);
            Debug.Log($"ELLEN_QA CROSS settled={box.transform.position} player={body.position}");
            for(int i=0;i<130 && acidHits==0;i++)
            {
                Keys("MissLanding",Aim(-34.4f),i<12);
                yield return tick;
            }
            check(acidHits>0 && LastCheckpoint==cp,"RUN_FAIL NOT_REACHED acid after box "+body.position);
            check(!input.HaveControl,"EFFECT_MISSING control during forced respawn");
            Keys("Respawn");
            for(int i=0;i<520 && !input.HaveControl;i++)yield return tick;
            Debug.Log($"ELLEN_QA RETRY pos={body.position} hp={hp.CurrentHealth} control={input.HaveControl} open={!Blocked()} box={box.transform.position}");
            check(input.HaveControl && !ScreenFader.IsFading && Vector2.Distance(body.position,cp.transform.position)<.4f &&
                hp.CurrentHealth==4 && Hearts()==4 && !Blocked() && needed.All(inventory.HasItem),"EFFECT_MISSING restore after box");
            yield return Hold("Settle",12);
            for(int i=0;i<80 && body.position.x> -28.9f;i++){Keys("ApproachBox",-1);yield return tick;}
            for(int i=0;i<100 && !(motor.IsGrounded && motor.GroundColliders.Any(c=>c && c.GetComponentInParent<Pushable>()==box));i++)
            {
                Keys("LandOnBox",Aim(box.transform.position.x));
                yield return tick;
            }
            Debug.Log($"ELLEN_QA BOX player={body.position} grounded={motor.IsGrounded} box={box.transform.position}");
            check(motor.IsGrounded && motor.GroundColliders.Any(c=>c && c.GetComponentInParent<Pushable>()==box),"EFFECT_MISSING safe box landing");
            yield return Hold("PrepareJump",8);
            for(int i=0;i<15 && body.position.x>box.transform.position.x-.65f;i++){Keys("RunUp",-1);yield return tick;}
            yield return Leap("ClearAcid",-40.5f,32);
            yield return Hold("WalkToBank",14,-1);
            check(body.position.x< -38.5f && motor.IsGrounded && input.HaveControl && !Blocked() &&
                hp.CurrentHealth==4 && deaths==0 && writes==1,"EFFECT_MISSING crossing after respawn "+body.position);
            Debug.Log($"ELLEN_QA CROSS_RESULT hp=4 deaths={deaths} bank={body.position} open=True");
        }

        // Walk and jump via the keyboard. A position is never assigned after Place().
        int Aim(float targetX, float margin=.18f) =>
            Math.Abs(targetX-body.position.x) < margin ? 0 : Math.Sign(targetX-body.position.x);

        IEnumerator Leap(string phase, float x, int hold=25)
        {
            for (int t=0;t<70;t++)
            {
                Keys(phase,Aim(x),t<hold);
                yield return tick;
                if (t>7 && motor.IsGrounded) break;
            }
            Debug.Log($"ELLEN_QA LAND phase={phase} pos={body.position} grounded={motor.IsGrounded}");
        }

        IEnumerator ProtectedFall()
        {
            var cp=FindObjectsByType<Checkpoint>().Single(c=>Vector2.Distance(c.transform.position,new Vector2(-45.8f,-40.25f))<.3f);
            var acid=FindObjectsByType<Damager>().Single(d=>d.forceRespawn && d.name=="Acid" && d.transform.position.y < -40);
            var protection=typeof(Damageable).GetField("m_Invulnerable",BindingFlags.NonPublic|BindingFlags.Instance);
            int enemyHits=0,falls=0,writes=0,deaths=0;
            float hitAt=-1,delay=-1;
            bool protectedAtFall=false;
            int acidContacts=0;
            // Damager raises OnDamageableHit immediately before calling TakeDamage.
            // A previous fixed step can still show protection when this actual contact does not.
            void Contact(Damager d, Damageable target)
            {
                if (target!=hp || acidContacts++!=0) return;
                delay=Time.fixedTime-hitAt;
                protectedAtFall=(bool)protection.GetValue(hp);
                Debug.Log($"ELLEN_QA ACID_CONTACT elapsed={delay:F3} protected={protectedAtFall} hpBefore={hp.CurrentHealth}");
            }
            void Health(Damageable d) => writes++;
            void Death(Damager d,Damageable t) => deaths++;
            void Damage(Damager d,Damageable t)
            {
                if(d==acid && falls>0)return;
                if(d.GetComponentInParent<EnemyBehaviour>(true))
                {
                    enemyHits++;
                    hitAt=Time.fixedTime;
                }
                if(d==acid)falls++;
                Debug.Log($"ELLEN_QA CONTACT source={d.name} enemy={enemyHits} acid={falls} hp={hp.CurrentHealth} pos={body.position}");
            }
            acid.OnDamageableHit.AddListener(Contact);
            cleanup.Add(()=>{if(acid)acid.OnDamageableHit.RemoveListener(Contact);});
            hp.OnHealthSet.AddListener(Health);
            hp.OnDie.AddListener(Death);
            hp.OnTakeDamage.AddListener(Damage);
            cleanup.Add(()=>{if(hp){hp.OnHealthSet.RemoveListener(Health);hp.OnDie.RemoveListener(Death);hp.OnTakeDamage.RemoveListener(Damage);}});
            yield return Place(-49,-40.25f);
            for(int t=0;t<100 && body.position.x< -43;t++) { Keys("Register",1); yield return tick; }
            check(LastCheckpoint==cp,"RUN_FAIL NOT_REACHED lower checkpoint");
            yield return Leap("Climb",-40.3f);
            yield return Hold("Release",16);
            yield return Leap("ReachBridge",-34.5f);
            yield return Hold("Release",12);
            check(body.position.y> -32 && motor.IsGrounded,"RUN_FAIL NOT_REACHED bridge approach "+body.position);
            for(int t=0;t<90 && body.position.x< -31.9f;t++){ Keys("ApproachBridge",1); yield return tick; }
            yield return Leap("Bridge1",-25.5f);
            yield return Hold("Release",12);
            for(int t=0;t<30 && body.position.x< -24.8f;t++){Keys("RunUp",1); yield return tick;}
            yield return Leap("Bridge2",-18.2f);
            // Wait near the gap rather than pursuing a patrolling enemy past the return window.
            for(int t=0;t<480 && enemyHits==0 && acidContacts==0;t++)
            {
                Keys("SeekEnemy",Aim(t<145 ? -12.5f : -10.3f));
                yield return tick;
            }
            check(enemyHits==1 && falls==0 && hp.CurrentHealth==4,"RUN_FAIL NOT_REACHED first enemy hit at "+body.position);
            for(int t=0;t<150 && acidContacts==0;t++)
            {
                Keys("FallWhileProtected",Aim(-23.3f));
                yield return tick;
            }
            check(acidContacts>0 && protectedAtFall && delay>0 && delay<hp.invulnerabilityDuration,"RUN_FAIL NOT_REACHED acid during invulnerability "+body.position);
            check(falls>0,"EFFECT_MISSING protected contact did not trigger recovery");
            check(hp.CurrentHealth==4 && writes==1 && LastCheckpoint==cp,"EFFECT_MISSING extra damage or wrong checkpoint");
            yield return Recovery(cp.transform.position,4,false);
            check(writes==1 && deaths==0 && enemyHits==1 && Hearts()==4,"EFFECT_MISSING protected fall");
            Debug.Log($"ELLEN_QA PROTECTED_FALL elapsed={delay:F3} writes={writes} deaths={deaths} hp=4 icons=4");
        }

        IEnumerator PlatformTrial(bool reset)
        {
            var all=FindObjectsByType<MovingPlatform>();
            var lifts=Enumerable.Range(4,4).Select(i=>all.Single(p=>p.name==$"MovingPlatform ({i})")).ToArray();
            var home=lifts.Select(p=>p.worldNode[0]).ToArray();
            var pad=FindObjectsByType<PressurePad>().Single(p=>p.name=="PressurePad (2)");
            var lift=lifts[0];
            var trigger=FindObjectsByType<InteractOnTrigger2D>().Single(s=>s.name=="PlatformResetSwitch");
            int press=0,release=0,resets=0;
            bool aligned=false;
            bool Riding()=>motor.IsGrounded && motor.GroundColliders.Any(c=>c && c.GetComponentInParent<MovingPlatform>()==lift);
            float Offset()=>Vector3.Distance(lift.transform.position,home[0]);
            void Press(){press++;Debug.Log($"ELLEN_QA PAD pressed={press} x={lift.transform.position.x:F2} player={body.position}");}
            void Release(){release++;Debug.Log($"ELLEN_QA PAD released={release} x={lift.transform.position.x:F2} player={body.position}");}
            void ResetSeen()
            {
                var errors=lifts.Select((p,i)=>Vector3.Distance(p.transform.position,home[i])).ToArray();
                resets++;
                aligned=errors.All(e=>e<.08f);
                Debug.Log($"ELLEN_QA RESET count={resets} offsets={string.Join(",",errors)} player={body.position}");
            }
            pad.OnPressed.AddListener(Press);
            pad.OnRelease.AddListener(Release);
            trigger.OnEnter.AddListener(ResetSeen);
            cleanup.Add(()=>{if(pad){pad.OnPressed.RemoveListener(Press);pad.OnRelease.RemoveListener(Release);}if(trigger)trigger.OnEnter.RemoveListener(ResetSeen);});
            if(reset)inventory.AddItem("Gun");
            yield return Place(-1.5f,-22.2f);
            check(press==0 && resets==0 && Offset()<.08f,"SETUP initial state");
            yield return Leap("Board",home[0].x,12);
            for(int i=0;i<120 && Offset()<1.15f;i++) { Keys("Ride"); yield return tick; }
            Debug.Log($"ELLEN_QA RIDE offset={Offset()} riding={Riding()} player={body.position}");
            check(press==1 && Riding() && Offset()>1f && release==0,"EFFECT_MISSING first pad ride");
            if(reset)
            {
                // Move every pad-controlled platform. The fourth one carries spikes and moves on its own.
                for(int t=0;t<340 && lift.transform.position.x> -16.9f;t++){Keys("CrossSpikes");yield return tick;}
                yield return Leap("SecondPad",home[1].x);
                yield return Hold("Settle",12);
                for(int t=0;t<455 && lifts[1].transform.position.x< -1.95f;t++){Keys("ReturnRide",down:true);yield return tick;}
                yield return Hold("Stand",7);
                yield return Leap("ThirdPad",home[3].x,30);
                yield return Hold("TopRide",62);
                var before=lifts.Select((p,i)=>Vector3.Distance(p.transform.position,home[i])).ToArray();
                Debug.Log($"ELLEN_QA DISPLACED offsets={string.Join(",",before)} pos={body.position}");
                check(before.All(d=>d>.2f) && resets==0 && release==1,"RUN_FAIL NOT_REACHED moved platforms before reset");
                for(int t=0;t<125 && resets==0;t++)
                {
                    Keys("ReturnToSwitch",Aim(.16f));
                    yield return tick;
                    if(motor.IsGrounded && body.position.y< -21.5f)break;
                }
                Debug.Log($"ELLEN_QA SWITCH pos={body.position} hp={hp.CurrentHealth}");
                if(resets==0) yield return Hold("ShootReset",20,gun:true);
                yield return Hold("WaitSwitch",25);
                check(resets==1 && aligned && Offset()<.08f,"EFFECT_MISSING platform reset "+body.position);
                yield return Leap("BoardAfterReset",home[0].x,13);
            }
            else
            {
                yield return Hold("JumpOff",8,jump:true);
                check(release==1 && !Riding(),"EFFECT_MISSING release");
                Vector3 parked=lift.transform.position;
                float drift=0;
                for(int t=0;t<10;t++){
                    Keys("WaitAbovePad",Aim(parked.x));yield return tick;
                    drift=Mathf.Max(drift,Vector3.Distance(parked,lift.transform.position));
                }
                Debug.Log($"ELLEN_QA STOP drift={drift:F3} releases={release} presses={press}");
                check(drift<.04f && press==1,"EFFECT_MISSING platform stop");
            }
            for(int t=0;t<65 && press<2;t++){Keys("Reboard",Aim(lift.transform.position.x));yield return tick;}
            check(press==2 && Riding(),"EFFECT_MISSING reboard "+body.position);
            // Exclude the remaining horizontal velocity from the landing before comparing distances.
            yield return Hold("SettleOnPad",10);
            check(Riding() && hp.CurrentHealth==5,"RUN_FAIL NOT_REACHED stable second boarding");
            float start=lift.transform.position.x, rider=body.position.x;
            yield return Hold("RideAgain",25);
            float dx=lift.transform.position.x-start, carry=body.position.x-rider;
            Debug.Log($"ELLEN_QA REBOARD dx={dx:F2} carry={carry:F2} aboard={Riding()} press={press} release={release} reset={resets}");
            check(Riding() && dx<-.25f && carry<-.25f && Mathf.Abs(dx-carry)<.28f && press==2 && release==1 && resets==(reset?1:0),"EFFECT_MISSING second ride");
        }
    }
}
#endif
