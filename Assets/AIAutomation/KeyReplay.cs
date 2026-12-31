#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Gamekit2D
{
    // Drives the original Input System. Only the approach to each feature is shortened.
    [DefaultExecutionOrder(-200)]
    public sealed class KeyReplay : MonoBehaviour
    {
        readonly WaitForFixedUpdate tick = new WaitForFixedUpdate();
        Action<bool,string> check;
        Action sample;
        PlayerCharacter player;
        CharacterController2D motor;
        Rigidbody2D body;
        InventoryController inventory;
        int index;
        void Update() => EllenRun.ApplyInput();

        public static IEnumerator Exercise(bool transitions, Action<bool,string> assert, Action sample)
        {
            EllenRun.Open(transitions ? 1 : 6, true, replay:true, observeRecovery:true);
            assert(!EllenRun.Options.Assisted && !EllenRun.Options.FixedTime && Time.timeScale == 1 &&
                   Time.captureDeltaTime == 0, "SETUP expected normal keyboard playback");
            var driver = new GameObject("QA Key1 input").AddComponent<KeyReplay>();
            DontDestroyOnLoad(driver.gameObject);
            driver.check = assert;
            driver.sample = sample;
            try
            {
                yield return SceneManager.LoadSceneAsync("Assets/2DGamekit/Scenes/Zone2.unity");
                if (transitions) EllenRun.FollowKeyTransitions();
                yield return driver.Ready("Zone2", transitions ? 1 : 6);
                assert(driver.Items() == "", "SETUP expected empty inventory");
                if (transitions) yield return driver.Transfer(EllenRun.Options.FirstKey);
                else yield return driver.PickupAndWalk();
                assert(EllenRun.Active && EllenRun.SelectedModels.Length == 0, "SETUP unexpected policy");
                string id = transitions ? "PM-03" : "AI-04";
                Debug.Log($"ELLEN_QA GAMEPLAY id={id} completed=True actions={EllenRun.Actions} models=0");
            }
            finally { Destroy(driver.gameObject); }
        }

        string Items() => string.Join(",", new[] {"Staff","Gun","Key1","Key2","Key3"}.Where(inventory.HasItem));

        IEnumerator Ready(string zone, int stage)
        {
            index = stage;
            yield return null;
            var scene = SceneManager.GetActiveScene();
            check(scene.path == $"Assets/2DGamekit/Scenes/{zone}.unity", "EFFECT_MISSING arrival " + zone);
            player = FindAnyObjectByType<PlayerCharacter>();
            check(player && player.gameObject.scene == scene, "SETUP player " + zone);
            motor = player.GetComponent<CharacterController2D>();
            body = player.GetComponent<Rigidbody2D>();
            inventory = player.GetComponent<InventoryController>();
            int n = 0;
            while (n++ < 500 && (n < 20 || !PlayerInput.Instance.HaveControl || ScreenFader.IsFading || SceneController.Transitioning))
            {
                sample();
                yield return tick;
            }
            check(PlayerInput.Instance.HaveControl && !ScreenFader.IsFading && !SceneController.Transitioning, "CONTROL_TIMEOUT " + zone);
            sample();
            Debug.Log($"ELLEN_QA ENTRY scene={zone} player={body.position} items={Items()}");
        }

        void Keys(string phase, int direction=0, bool jump=false, bool melee=false)
        {
            sample();
            check(EllenRun.Active && player.damageable.CurrentHealth > 0, "SETUP invalid character state " + phase);
            EllenRun.Keys(direction,false,jump,melee,false);
            EllenRun.Trace?.Record(EllenStage.Route[index],EllenRun.Actions,player,inventory,motor.IsGrounded,
                -1,-1,-1,direction,false,jump,melee,false,replay:phase);
        }

        IEnumerator Approach(float x, float y)
        {
            var floor = Physics2D.RaycastAll(new Vector2(x,y+1), Vector2.down, 1.6f, motor.groundedLayerMask)
                .FirstOrDefault(h => !h.collider.isTrigger && h.normal.y>.8f && Mathf.Abs(h.point.y-y)<.4f
                    && !h.collider.GetComponentInParent<MovingPlatform>());
            check(floor.collider, $"SETUP no floor at {x},{y}");
            body.position = floor.point + Vector2.up*.02f;
            for (int i=0;i<25;i++) { Keys("Approach"); yield return tick; }
            check(motor.IsGrounded && Mathf.Abs(body.position.x-x)<.4f && Mathf.Abs(body.position.y-y)<.45f
                && PlayerInput.Instance.HaveControl, "SETUP invalid approach " + body.position);
            Debug.Log($"ELLEN_QA PREPARE scene={player.gameObject.scene.name} pos={body.position} items={Items()}");
        }

        void SupplyOtherItems()
        {
            foreach (var key in new[] {"Staff","Gun","Key2"}) inventory.AddItem(key);
            sample();
            check(inventory.HasItem("Staff") && inventory.HasItem("Gun") && inventory.HasItem("Key2"), "SETUP prerequisites");
            Debug.Log($"ELLEN_QA PREREQ scene={player.gameObject.scene.name} supplied=Staff,Gun,Key2 items={Items()}");
        }

        IEnumerator Collect(int dir)
        {
            var key = FindObjectsByType<InventoryItem>().Single(i => i.inventoryKey=="Key1");
            var trigger = key.GetComponent<CircleCollider2D>();
            check(trigger && trigger.isTrigger && trigger.enabled && !inventory.HasItem("Key1"), "SETUP Key1 unavailable");
            Debug.Log($"ELLEN_QA KEY_STAGE before={Items()} key1=False trigger={trigger.bounds.center}");
            bool jumped=false;
            for(int i=0;i<230 && !inventory.HasItem("Key1");i++)
            {
                float gap = (trigger.bounds.center.x-body.position.x)*dir;
                bool jump = !jumped && gap<2.7f && motor.IsGrounded && body.position.y < -6.8f;
                if (jump) jumped=true;
                Keys("Collect",dir,jump);
                yield return tick;
            }
            check(inventory.HasItem("Key1"), "ITEM_MISSING Key1 at " + body.position);
            for(int i=0;i<600;i++)
            {
                Keys("PickupWait");
                yield return tick;
                if (i>20 && motor.IsGrounded && PlayerInput.Instance.HaveControl && !ScreenFader.IsFading) break;
            }
            check(PlayerInput.Instance.HaveControl && motor.IsGrounded, "CONTROL_TIMEOUT Key1");
        }

        IEnumerator PickupAndWalk()
        {
            yield return Approach(35.68f,.75f);
            SupplyOtherItems();
            yield return Collect(-1);
            // Jump off the pedestal, then break the column in the lower passage with the staff.
            var exit = FindObjectsByType<TransitionPoint>().Single(t => t.newSceneName=="Zone4");
            var trigger = exit.GetComponent<Collider2D>();
            bool contacted = false;
            var listener = player.gameObject.AddComponent<StageSignal>();
            listener.Contact = other => { if (other == trigger) contacted = true; };
            for (int i=0;i<400 && !SceneController.Transitioning;i++)
            {
                bool column = body.position.x < 5 && body.position.x > 2;
                Keys(column ? "AttackColumn" : "ExitApproach",-1,i<22,column && i%10<3);
                yield return tick;
            }
            Keys("Stop");
            check(contacted && SceneController.Transitioning, "EFFECT_MISSING Zone4 exit contact " + body.position);
            Debug.Log($"ELLEN_QA EXIT_CONTACT destination=Zone4 player={body.position} items={Items()}");
            Destroy(listener);
        }

        IEnumerator Exit(string zone, SceneTransitionDestination.DestinationTag tag, int direction, int stage)
        {
            var point = FindObjectsByType<TransitionPoint>().Single(p => p.newSceneName==zone && p.transitionDestinationTag==tag);
            var area = point.GetComponent<Collider2D>();
            check(area.enabled && area.isTrigger && point.transitionWhen==TransitionPoint.TransitionWhen.OnTriggerEnter,
                  "SETUP transition trigger " + point.name);
            var scene = SceneManager.GetActiveScene();
            Debug.Log($"ELLEN_QA EXIT_APPROACH from={scene.name} to={zone} trigger={area.bounds.center} player={body.position}");
            for (int i=0;i<180 && !SceneController.Transitioning && SceneManager.GetActiveScene()==scene;i++)
            {
                Keys("Exit",direction);
                yield return tick;
            }
            EllenRun.Keys(0,false,false,false,false);
            for(int i=0;i<600 && SceneManager.GetActiveScene()==scene;i++) { sample(); yield return tick; }
            check(SceneManager.GetActiveScene()!=scene,"EFFECT_MISSING scene transition to " + zone);
            yield return Ready(zone,stage);
        }

        IEnumerator Transfer(bool first)
        {
            if (first)
            {
                yield return Approach(20.5f,-7.23f);
                yield return Collect(1);
            }
            yield return Approach(34f,-7.23f);
            check(inventory.HasItem("Key1")==first, "Unexpected Key1 before Zone3");
            yield return Exit("Zone3",SceneTransitionDestination.DestinationTag.A,1,2);
            check(inventory.HasItem("Key1")==first, "Unexpected Key1 after Zone3 restore");
            SupplyOtherItems();
            yield return Approach(-4f,8.78f);
            yield return Exit("Zone2",SceneTransitionDestination.DestinationTag.C,-1,6);
            check(inventory.HasItem("Key1")==first, "Unexpected Key1 on Zone2 return");
            if (!first) yield return Collect(-1);
            yield return Approach(-4f,-7.23f);
            yield return Exit("Zone4",SceneTransitionDestination.DestinationTag.A,-1,7);
        }
    }
}
#endif
