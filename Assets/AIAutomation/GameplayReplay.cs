#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Gamekit2D
{
    // Test input and observers only. Each scenario starts on an original floor, outside
    // the target. The only position assignment is in Place, before the first action.
    [DefaultExecutionOrder(-200)]
    public sealed partial class GameplayReplay : MonoBehaviour
    {
        readonly WaitForFixedUpdate tick = new WaitForFixedUpdate();
        readonly List<Action> cleanup = new List<Action>();
        PlayerCharacter player;
        CharacterController2D motor;
        Rigidbody2D body;
        InventoryController inventory;
        Damageable hp;
        PlayerInput input;
        Action<bool,string> check;
        int step;
        string id;
        Vector2 origin;
        Collider2D target;
        int entries;
        bool interactRead, meleeRead, shotRead, jumpRead;
        void Update() => EllenRun.ApplyInput();
        void LateUpdate()
        {
            if (!input) return;
            interactRead |= input.Interact.Down;
            meleeRead |= input.MeleeAttack.Down;
            shotRead |= input.RangedAttack.Held;
            jumpRead |= input.Jump.Down;
        }
        void OnTriggerEnter2D(Collider2D other)
        {
            if (target && other == target) entries++;
        }

        public static IEnumerator Exercise(string id, Action<bool,string> assert)
        {
            int index = id switch {
                "PM-07" or "PM-12" => 11, "PM-08" or "PM-09" => 5, "PM-10" => 3,
                "PM-11" => 13, "PM-13" => 1, "PM-14" => 12,
                "PM-15" => 9, "PM-16" or "PM-17" => 10, "AI-08" => 7,
                _ => throw new ArgumentException("SETUP unknown gameplay ID")
            };
            GameplayReplay driver = null;
            EllenRun.Open(index, true, true, true, replayCase:id);
            try
            {
                var options = EllenRun.Options;
                assert(!options.Assisted && !options.FixedTime && !options.FirstKey && Time.timeScale == 1,
                    "SETUP replay requires normal time and no assistance");
                string zone = EllenStage.Route[index].label.Substring(0,5);
                yield return SceneManager.LoadSceneAsync($"Assets/2DGamekit/Scenes/{zone}.unity");
                yield return null;
                var p = EllenRun.StagePlayer;
                assert(p && EllenRun.Active && !EllenRun.SelectedModels.Any(), "SETUP expected original player without policy");
                driver = p.gameObject.AddComponent<GameplayReplay>();
                driver.player = p;
                driver.check = assert;
                driver.id = id;
                yield return driver.Run();
                assert(EllenRun.Active && !EllenRun.SelectedModels.Any() && SceneManager.GetActiveScene().name == zone,
                    "Unexpected scene or policy " + EllenRun.Result);
                Debug.Log($"ELLEN_QA GAMEPLAY id={id} completed=True actions={EllenRun.Actions} models=0");
            }
            finally
            {
                if (driver)
                {
                    foreach (var release in driver.cleanup) release();
                    Destroy(driver);
                }
                EllenRun.Stop();
            }
        }

        IEnumerator Run()
        {
            body = player.GetComponent<Rigidbody2D>();
            motor = player.GetComponent<CharacterController2D>();
            hp = player.damageable;
            input = PlayerInput.Instance;
            inventory = player.GetComponent<InventoryController>();
            origin = (Vector2)typeof(PlayerCharacter).GetField("m_StartingPosition",
                BindingFlags.NonPublic | BindingFlags.Instance).GetValue(player);
            for (int i=0; i<450 && (!input.HaveControl || ScreenFader.IsFading || i<20); i++) yield return tick;
            check(input.HaveControl && !ScreenFader.IsFading && hp.CurrentHealth == 5 && hp.startingHealth == 5,
                $"SETUP expected control and HP 5, hp={hp.CurrentHealth} pos={body.position}");
            switch (id)
            {
                case "AI-08": yield return Crossing(); break;
                case "PM-07": case "PM-12": yield return Combat(id == "PM-12"); break;
                case "PM-08": case "PM-09": yield return Pickup(id == "PM-09"); break;
                case "PM-10": yield return Weapons(); break;
                case "PM-11": yield return Acid(); break;
                case "PM-13": yield return Door(); break;
                case "PM-14": yield return Switch(); break;
                case "PM-15": yield return ProtectedFall(); break;
                case "PM-16": case "PM-17": yield return PlatformTrial(id == "PM-16"); break;
            }
        }

        IEnumerator Place(float x, float y, int settleTicks=45)
        {
            var floor = Physics2D.RaycastAll(new Vector2(x,y+1.2f), Vector2.down, 1.6f, motor.groundedLayerMask)
                .FirstOrDefault(h => !h.collider.isTrigger && h.normal.y>.8f && Mathf.Abs(h.point.y-y)<.38f
                    && !h.collider.GetComponentInParent<MovingPlatform>());
            check(floor.collider && step==0, $"SETUP static floor missing at {x},{y}");
            body.position = floor.point + Vector2.up * .02f;
            for(int i=0;i<settleTicks;i++) yield return tick;
            Debug.Log($"ELLEN_QA START id={id} pos={body.position} hp={hp.CurrentHealth} control={input.HaveControl} grounded={motor.IsGrounded}");
            check(motor.IsGrounded && input.HaveControl && entries==0 && hp.CurrentHealth==5 &&
                Mathf.Abs(body.position.x-x)<.3f, "SETUP unsafe spawn or target already touched");
        }

        void Keys(string phase, int x=0, bool jump=false, bool melee=false, bool gun=false, bool interact=false, bool down=false)
        {
            EllenRun.Keys(x,down,jump,melee,gun,interact:interact);
            EllenRun.Trace?.Record(EllenStage.Route[EllenRun.Index],step++,player,inventory,motor.IsGrounded,
                -1,-1,-1,x,down,jump,melee,gun,phase,interact);
        }

        IEnumerator Hold(string phase, int frames, int x=0, bool jump=false, bool gun=false, bool interact=false)
        {
            for (int i=0;i<frames;i++)
            {
                Keys(phase,x,jump,gun:gun,interact:interact);
                yield return tick;
            }
        }

        int Hearts()
        {
            var ui = FindObjectsByType<HealthUI>().Single(h=>h.representedDamageable==hp);
            var icons = ui.GetComponentsInChildren<Animator>();
            check(icons.Length==5, "SETUP expected 5 health icons");
            return icons.Count(a=>a.GetBool("Active"));
        }

        IEnumerator Pickup(bool full)
        {
            var item = FindObjectsByType<HealthPickup>().Single(h=>Mathf.Abs(h.transform.position.x-14.78f)<.3f);
            target = item.GetComponent<CircleCollider2D>();
            check(target && target.isTrigger && target.enabled && item.healthAmount==1, "SETUP Zone3 heart");
            int grants=0;
            void Given() => grants++;
            item.OnGivingHealth.AddListener(Given);
            cleanup.Add(()=>{if(item) item.OnGivingHealth.RemoveListener(Given);});
            yield return Place(12.6f,13.74f);
            if (!full) hp.SetHealth(4); // Explicit precondition only. No manual heal or pickup event.
            int before = full ? 5 : 4;
            check(hp.CurrentHealth==before && Hearts()==before, "SETUP starting health / HUD");
            for (int i=0;i<60 && body.position.x<15.8f;i++) { Keys("ApproachHeart",1); yield return tick; }
            yield return Hold("LeaveHeart",8);
            bool Available() => target && target.enabled && target.gameObject.activeInHierarchy;
            Debug.Log($"ELLEN_QA HEART before={before} entries={entries} grants={grants} hp={hp.CurrentHealth} icons={Hearts()} available={Available()} pos={body.position}");
            check(entries==1, "RUN_FAIL NOT_REACHED original HealthPickup");
            check(hp.CurrentHealth==5 && Hearts()==5 && grants==(full?0:1) && Available()==full, "EFFECT_MISSING HP, hearts or pickup consumption");
            check(body.position.x>15.5f && body.position.x<16.75f,"RUN_FAIL did not leave first heart cleanly");
            for(int i=0;i<60 && body.position.x>13.6f;i++) { Keys("RevisitHeart",-1); yield return tick; }
            yield return Hold("Release",5);
            Debug.Log($"ELLEN_QA REVISIT entries={entries} grants={grants} hp={hp.CurrentHealth} icons={Hearts()} available={Available()} pos={body.position}");
            check(body.position.x<14 && entries==(full?2:1), "RUN_FAIL expected second crossing");
            check(hp.CurrentHealth==5 && Hearts()==5 && grants==(full?0:1) && Available()==full,"EFFECT_MISSING repeated pickup");
        }

        IEnumerator Combat(bool lethal)
        {
            var sources=new HashSet<Damager>();
            check(Mathf.Abs(hp.invulnerabilityDuration-3f)<.001f, "SETUP expected 3s timer");
            int hits=0, deaths=0, contacts=0;
            float first=-1, previous=-1, lastBlocked=-1, second=-1;
            bool separated=false, invalid=false;
            void Contact(Damager d, Damageable t)
            {
                if(t!=hp) return;
                float now=Time.fixedTime;
                if (previous>=0 && now-previous>.1f) separated=true;
                if (first>=0 && now-first<2.98f && now-first>.20f && hits==1 && hp.CurrentHealth==4 && Hearts()==4)
                    lastBlocked=now-first;
                if(contacts==0 || now-previous>.1f) Debug.Log($"ELLEN_QA CONTACT enemy={d.name} t={now:F3} hp={hp.CurrentHealth}");
                previous=now;
                contacts++;
            }
            void Hurt(Damager d,Damageable t)
            {
                hits++;
                invalid |= !sources.Contains(d) || hp.CurrentHealth!=5-hits || previous!=Time.fixedTime;
                if(hits==1) first=Time.fixedTime;
                if(hits==2) second=Time.fixedTime-first;
                Debug.Log($"ELLEN_QA HURT number={hits} source={d.name} parent={d.transform.parent?.name} tracked={sources.Contains(d)} force={d.forceRespawn} ignore={d.ignoreInvincibility} hp={hp.CurrentHealth} elapsed={Time.fixedTime-first:F3} pos={body.position}");
            }
            void Die(Damager d,Damageable t) => deaths++;
            void Track()
            {
                foreach(var source in FindObjectsByType<Damager>(FindObjectsInactive.Include))
                    if (!source.forceRespawn && !source.ignoreInvincibility && source.damage==1 &&
                        (source.GetComponentInParent<EnemyBehaviour>(true) ||
                         source.name.StartsWith("SpitProjectille",StringComparison.Ordinal)) && sources.Add(source))
                        source.OnDamageableHit.AddListener(Contact);
            }
            Track();
            hp.OnTakeDamage.AddListener(Hurt);
            hp.OnDie.AddListener(Die);
            cleanup.Add(()=>{
                foreach(var s in sources) if(s) s.OnDamageableHit.RemoveListener(Contact);
                if(hp){hp.OnTakeDamage.RemoveListener(Hurt);hp.OnDie.RemoveListener(Die);}
            });
            // Approach from the checkpoint side. A patrolling Chomper can reach -38.7 while settling.
            yield return Place(-35.8f,-8.25f,12);
            int count=lethal?5:2;
            for(int i=0;i<(lethal?1300:450) && hits<count;i++)
            {
                if(i%12==0) Track();
                int move=body.position.x > -47 ? -1 : body.position.x < -51 ? 1 : 0;
                Keys("EnemyContact",move);
                yield return tick;
                if(invalid || (!lethal && hits==2 && second<2.96f)) break;
            }
            Debug.Log($"ELLEN_QA COMBAT hits={hits} deaths={deaths} contacts={contacts} separated={separated} blockedAt={lastBlocked:F3} secondAt={second:F3} icons={Hearts()} pos={body.position}");
            check(!invalid,"EFFECT_MISSING unexpected source or HP reduction");
            check(contacts>0, "RUN_FAIL NOT_REACHED enemy hitbox");
            check(hits>0,"EFFECT_MISSING enemy hit did not reduce HP");
            if(!lethal)
            {
                check(hits<2 || second>=2.96f,"EFFECT_MISSING repeated damage during protection");
                check(separated && lastBlocked>.2f,"RUN_FAIL NOT_REACHED independent contact during protection");
                check(previous-first>=2.96f, "RUN_FAIL NOT_REACHED enemy contact after protection");
                check(hits==2 && hp.CurrentHealth==3 && Hearts()==3 && deaths==0, "EFFECT_MISSING protection expiry or HUD");
            }
            else
            {
                check(hits==5, "RUN_FAIL NOT_REACHED fifth enemy hit");
                check(deaths==1 && hp.CurrentHealth==0,"EFFECT_MISSING death");
                yield return Recovery(origin,5,true);
                check(deaths==1,"EFFECT_MISSING duplicate death");
            }
        }

        IEnumerator Acid()
        {
            var cp=FindObjectsByType<Checkpoint>().Single(c=>Vector2.Distance(c.transform.position,new Vector2(-45.8f,-40.25f))<.3f);
            var last=typeof(PlayerCharacter).GetField("m_LastCheckpoint",BindingFlags.NonPublic|BindingFlags.Instance);
            var acid=FindObjectsByType<Damager>().Single(d=>d.forceRespawn && d.name=="Acid" && d.transform.position.y < -40);
            int contacts=0, deaths=0, hits=0, changes=0;
            bool valid=true;
            void Touch(Damager d,Damageable t) { if(t==hp) contacts++; }
            // Acid sends hit callbacks even while invulnerable. Count actual HP changes separately.
            void Hit(Damager d,Damageable t) { hits++; valid &= d==acid && d.damage==1 && t.CurrentHealth==4; }
            void Changed(Damageable t) { changes++; valid &= t.CurrentHealth==4; }
            void Die(Damager d,Damageable t) => deaths++;
            acid.OnDamageableHit.AddListener(Touch);
            hp.OnHealthSet.AddListener(Changed);
            hp.OnTakeDamage.AddListener(Hit);
            hp.OnDie.AddListener(Die);
            cleanup.Add(()=>{ if(acid) acid.OnDamageableHit.RemoveListener(Touch);
                if(hp) hp.OnHealthSet.RemoveListener(Changed);
                if(hp){hp.OnTakeDamage.RemoveListener(Hit); hp.OnDie.RemoveListener(Die);} });
            yield return Place(-49f,-40.25f);
            check((Checkpoint)last.GetValue(player)!=cp,"SETUP checkpoint already active");
            bool registered=false;
            for(int i=0;i<200 && hits==0;i++)
            {
                Keys("WalkIntoAcid",1);
                yield return tick;
                if (hits==0 && (Checkpoint)last.GetValue(player)==cp) registered=true;
            }
            Debug.Log($"ELLEN_QA ACID registered={registered} contacts={contacts} hits={hits} hp={hp.CurrentHealth} deaths={deaths} pos={body.position}");
            check(registered && contacts>0,"RUN_FAIL NOT_REACHED checkpoint or acid");
            check(valid && deaths==0 && hits==1 && hp.CurrentHealth==4,"EFFECT_MISSING acid damage");
            yield return Recovery(cp.transform.position,4,false);
            Debug.Log($"ELLEN_QA ACID_RESULT contacts={contacts} callbacks={hits} hpWrites={changes} deaths={deaths} hp={hp.CurrentHealth}");
            check(valid && deaths==0 && changes==1 && hp.CurrentHealth==4,"EFFECT_MISSING unexpected death or damage");
        }

        IEnumerator Recovery(Vector2 expected,int health,bool death)
        {
            check(!input.HaveControl,"EFFECT_MISSING expected control suspended");
            var fade=death?ScreenFader.Instance.gameOverCanvasGroup:ScreenFader.Instance.faderCanvasGroup;
            float peak=0;
            Keys("WaitForRecovery");
            double deadline=Time.realtimeSinceStartupAsDouble+15;
            while(!input.HaveControl && Time.realtimeSinceStartupAsDouble<deadline)
            {
                yield return null;
                peak=Mathf.Max(peak,fade.alpha);
            }
            Vector2 pos=body.position;
            Debug.Log($"ELLEN_QA RECOVER expected={expected} pos={pos} hp={hp.CurrentHealth} icons={Hearts()} peak={peak:F2} alpha={fade.alpha:F2} control={input.HaveControl}");
            check(input.HaveControl && !ScreenFader.IsFading && peak>=.98f && fade.alpha<=.02f &&
                Vector2.Distance(pos,expected)<.35f && hp.CurrentHealth==health && Hearts()==health,"EFFECT_MISSING recovery");
            bool right=false;
            for(int i=0;i<50 && body.position.x-pos.x<.4f;i++)
            {
                Keys("MoveAfterRecovery",1);
                yield return tick;
                right |= input.Horizontal.Value>.5f;
            }
            yield return Hold("Release",10);
            jumpRead=false;
            float ground=body.position.y;
            yield return Hold("JumpAfterRecovery",14,jump:true);
            Debug.Log($"ELLEN_QA MOVE right={right} dx={body.position.x-pos.x:F2} jump={jumpRead} dy={body.position.y-ground:F2}");
            check(right && body.position.x-pos.x>=.25f && jumpRead && !motor.IsGrounded && body.position.y-ground>=.25f,
                "EFFECT_MISSING movement or jump after recovery");
        }

        IEnumerator Door()
        {
            var gate=FindObjectsByType<TransitionPoint>().Single(t=>t.newSceneName=="Zone5");
            target=gate.GetComponent<Collider2D>();
            check(gate.requiresInventoryCheck && !new[]{"Key1","Key2","Key3"}.Any(inventory.HasItem),
                "SETUP locked central door");
            int denied=0, allowed=0;
            void Rejected() => denied++;
            void Accepted() => allowed++;
            gate.inventoryCheck.OnDoesNotHaveItem.AddListener(Rejected);
            gate.inventoryCheck.OnHasItem.AddListener(Accepted);
            cleanup.Add(()=>{ if(gate) {
                gate.inventoryCheck.OnDoesNotHaveItem.RemoveListener(Rejected);
                gate.inventoryCheck.OnHasItem.RemoveListener(Accepted);
            }});
            yield return Place(10,-7.23f);
            for(int i=0;i<180 && body.position.x<13.1f;i++) { Keys("ApproachDoor",1); yield return tick; }
            for(int i=0;i<400 && (!input.HaveControl || i<20);i++) { Keys("WaitForDoor"); yield return tick; }
            check(entries>0 && input.HaveControl && denied==0 && allowed==0,"RUN_FAIL NOT_REACHED locked door");
            yield return Hold("PressE",6,interact:true);
            yield return Hold("ReleaseE",45);
            Debug.Log($"ELLEN_QA INTERACT entries={entries} key={interactRead} denied={denied} allowed={allowed} scene={SceneManager.GetActiveScene().name}");
            check(interactRead,"RUN_FAIL NOT_REACHED E input");
            check(denied>0 && allowed==0 && !SceneController.Transitioning && !ScreenFader.IsFading &&
                SceneManager.GetActiveScene().name=="Zone2","EFFECT_MISSING locked door rejection");
        }

        bool Own(Bullet b) => b && b.bulletPoolObject?.objectPool==player.bulletPool;
        IEnumerator Weapons()
        {
            var pickup=FindObjectsByType<InventoryItem>().Single(i=>i.inventoryKey=="Staff");
            target=pickup.GetComponent<CircleCollider2D>();
            var column=FindObjectsByType<Damageable>().Where(d=>d.gameObject.layer==LayerMask.NameToLayer("Destructable"))
                .OrderByDescending(d=>d.transform.position.x).First();
            bool struck=false;
            int start=column.CurrentHealth;
            void Hit(Damager d,Damageable t) { if(d==player.meleeDamager && t.CurrentHealth<start) struck=true; }
            column.OnTakeDamage.AddListener(Hit);
            cleanup.Add(()=>{ if(column) column.OnTakeDamage.RemoveListener(Hit); });
            yield return Place(83.5f,19.74f);
            check(start>0 && !inventory.HasItem("Staff") && !inventory.HasItem("Gun") &&
                !input.MeleeAttack.Enabled && !input.RangedAttack.Enabled,"SETUP unarmed");
            for(int i=0;i<90 && entries==0;i++) { Keys("ApproachWeapon",1); yield return tick; }
            check(entries==1, "RUN_FAIL NOT_REACHED weapon");
            for(int i=0;i<500 && (i<45 || !input.HaveControl);i++) { Keys("WaitForControl"); yield return tick; }
            Debug.Log($"ELLEN_QA ARMED contact={entries} staff={inventory.HasItem("Staff")} gun={inventory.HasItem("Gun")} control={input.HaveControl}");
            check(inventory.HasItem("Staff") && inventory.HasItem("Gun") && input.HaveControl &&
                input.MeleeAttack.Enabled && input.RangedAttack.Enabled, "EFFECT_MISSING weapons");
            Bullet projectile=null;
            float at=0, distance=0;
            for(int i=0;i<45 && distance<.25f;i++)
            {
                Keys("Fire",gun:true);
                yield return tick;
                if(!projectile)
                {
                    projectile=FindObjectsByType<Bullet>().FirstOrDefault(Own);
                    if(projectile) at=projectile.transform.position.x;
                }
                else if(projectile.isActiveAndEnabled) distance=Mathf.Abs(at-projectile.transform.position.x);
            }
            Debug.Log($"ELLEN_QA FIRE input={shotRead} travel={distance:F3}");
            check(shotRead && distance>=.25f,"EFFECT_MISSING projectile movement");
            yield return Hold("ReleaseGun",30);
            for(int i=0;i<150 && !struck;i++)
            {
                Keys("Strike",-1,melee:i%12<5);
                yield return tick;
            }
            Debug.Log($"ELLEN_QA STRIKE input={meleeRead} hit={struck} pos={body.position}");
            check(meleeRead && struck,"EFFECT_MISSING melee damage to column");
        }

        IEnumerator Switch()
        {
            yield return Place(-40.5f,-17.25f);
            inventory.AddItem("Gun"); // Narrow fixture for the shot, not a pickup assertion.
            yield return ShootSwitch(new Vector2(-37.37f,-11.74f),new Vector2(-36.9f,-14.5f),1,4,17);
            for(int i=0;i<90 && body.position.x< -36.1f;i++) {Keys("ThroughDoor",1);yield return tick;}
            check(body.position.x> -36.4f,"EFFECT_MISSING door passage");
        }

        IEnumerator ShootSwitch(Vector2 switchCenter, Vector2 door, int direction, int approach, int jumpTicks)
        {
            using(var signals=new StageEvidenceForShot(player,switchCenter,door))
            {
                yield return Hold("WaitForLocomotion",45);
                yield return Hold(direction>0?"FaceRight":"FaceLeft",approach,direction);
                yield return Hold("Stop",12);
                // Fixed input sequence, independent of aim, projectile position or switch state.
                yield return Hold("Jump",jumpTicks,jump:true);
                for(int frame=0;frame<12;frame++)
                {
                    Keys("JumpFire",jump:true,gun:true);
                    yield return tick;
                    foreach(var bullet in FindObjectsByType<Bullet>().Where(Own))
                        Debug.Log($"ELLEN_QA BULLET frame={frame} pos={bullet.transform.position}");
                }
                // The door collider moves during its opening animation. Observe it for up to 4 seconds.
                yield return Hold("Release",40);
                for (int i=0; i<160 && signals.Hit && signals.Blocked; i++)
                {
                    Keys("WaitForDoor");
                    yield return tick;
                }
                Debug.Log($"ELLEN_QA SHOT jump={jumpRead} fire={shotRead} hit={signals.Hit} events={signals.Events} changed={signals.Changed} blocked={signals.Blocked} pos={body.position}");
                check(jumpRead && shotRead && signals.Hit, "RUN_FAIL NOT_REACHED switch by player bullet");
                check(signals.Events>0 && signals.Changed && !signals.Blocked,"EFFECT_MISSING switch or door");
            }
        }

        sealed class StageEvidenceForShot : IDisposable
        {
            readonly InteractOnTrigger2D trigger;
            readonly Sprite initial;
            readonly StageSignal observer;
            readonly int mask;
            readonly Vector2 door;
            public int Events {get; private set;}
            public bool Hit {get; private set;}
            public bool Changed => trigger && trigger.GetComponent<SpriteRenderer>().sprite!=initial;
            public bool Blocked => Physics2D.OverlapPointAll(door,mask)
                .Any(c=>!c.isTrigger && !c.GetComponentInParent<PlayerCharacter>());
            public StageEvidenceForShot(PlayerCharacter p, Vector2 switchCenter, Vector2 door)
            {
                this.door=door;
                trigger=FindObjectsByType<InteractOnTrigger2D>().Single(t=>Vector2.Distance(
                    t.GetComponent<Collider2D>().bounds.center,switchCenter)<.4f);
                mask=p.GetComponent<CharacterController2D>().groundedLayerMask;
                if(!Blocked) throw new InvalidOperationException("SETUP expected closed door");
                initial=trigger.GetComponent<SpriteRenderer>().sprite;
                observer=trigger.gameObject.AddComponent<StageSignal>();
                observer.Contact=other=>{
                    var b=other.GetComponentInParent<Bullet>();
                    if(b && b.bulletPoolObject?.objectPool==p.bulletPool) Hit=true;
                };
                trigger.OnEnter.AddListener(Entered);
            }
            void Entered() => Events++;
            public void Dispose()
            {
                if(trigger) trigger.OnEnter.RemoveListener(Entered);
                if(observer) Destroy(observer);
            }
        }
    }
}
#endif
