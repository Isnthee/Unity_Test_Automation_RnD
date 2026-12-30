#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Gamekit2D
{
    // One virtual keyboard sequence per freshly loaded scene. No learned policy.
    [DefaultExecutionOrder(-200)]
    public sealed class BoxReplay : MonoBehaviour
    {
        [Serializable]
        public sealed class Sample
        {
            public string runId, caseId, scenario, phase, state;
            public double realSeconds;
            public int frame, action, step, hp;
            public float time, x, y, boxX, rawX, readX, readY, progress;
            public bool rawDown, rawGun, rawJump, gunHeld, jumpDown, jumpHeld, control, grounded,
                        touching, pushing, crouching, holdingGun, transition;
        }

        static PlayTrace trace;
        public static void Begin()
        {
            var options = new RunOptions(EllenRun.LaunchArguments);
            if (options.Assisted || options.FixedTime || options.FirstKey || Time.timeScale != 1f || Time.captureDeltaTime != 0f)
                throw new InvalidOperationException("SETUP expected real time with assists off");
            trace = PlayTrace.Open();
            UnityEditor.EditorApplication.playModeStateChanged += OnPlayState;
        }
        static void OnPlayState(UnityEditor.PlayModeStateChange state)
        {
            if (state == UnityEditor.PlayModeStateChange.ExitingPlayMode) End();
        }
        public static void End()
        {
            UnityEditor.EditorApplication.playModeStateChanged -= OnPlayState;
            EllenRun.Stop();
            trace?.Dispose();
            trace = null;
        }

        public static bool AirLoop { get; private set; }
        public static bool Eligible { get; private set; }
        public static bool Moved { get; private set; }
        public static bool Jumped { get; private set; }
        public static bool StatesReleased { get; private set; }
        Pushable box;
        bool touching;
        void OnTriggerEnter2D(Collider2D other) { if (other.GetComponent<Pushable>() == box && box) touching = true; }
        void OnTriggerExit2D(Collider2D other) { if (other.GetComponent<Pushable>() == box && box) touching = false; }
        void Update() { if (EllenRun.Active) EllenRun.ApplyInput(); }

        public static IEnumerator Run(string scenario)
        {
            AirLoop = Eligible = Moved = Jumped = false;
            EllenRun.Open(11, true, true);
            yield return SceneManager.LoadSceneAsync("Assets/2DGamekit/Scenes/Zone4.unity", LoadSceneMode.Single);
            var player = EllenRun.StagePlayer;
            if (!player || !EllenRun.Active || player.gameObject.scene.name != "Zone4")
                throw new InvalidOperationException("SETUP missing Zone4 player");
            var driver = player.gameObject.AddComponent<BoxReplay>();
            yield return driver.Exercise(player, scenario);
            EllenRun.Stop();
            Destroy(driver);
            yield return null;
        }

        static string State(AnimatorStateInfo info)
        {
            foreach (var name in new[] { "CrouchWithGun", "Crouch", "Pushing", "LocomotionWithGun", "Locomotion", "AirborneWithGun", "Airborne" })
                if (info.shortNameHash == Animator.StringToHash(name)) return name;
            return info.shortNameHash.ToString();
        }

        IEnumerator Exercise(PlayerCharacter player, string scenario)
        {
            var tick = new WaitForFixedUpdate();
            var body = GetComponent<Rigidbody2D>();
            var cc = GetComponent<CharacterController2D>();
            var anim = GetComponent<Animator>();
            var inv = GetComponent<InventoryController>();
            var input = PlayerInput.Instance;
            box = FindObjectsByType<Pushable>(FindObjectsSortMode.None).SingleOrDefault(b =>
                Vector2.Distance(b.transform.position, new Vector2(-20.11f, -7.19f)) < 0.5f);
            if (!box || !input || inv.HasItem("Gun")) throw new InvalidOperationException("SETUP unexpected box or inventory");
            bool armed = scenario != "Crouch";
            if (armed) inv.AddItem("Gun"); // Prerequisite only. Never used in route or weapon acquisition tests.
            var floor = Physics2D.RaycastAll(new Vector2(-17.45f, -6f), Vector2.down, 2f, cc.groundedLayerMask)
                .FirstOrDefault(h => !h.collider.isTrigger && h.normal.y > 0.8f);
            if (!floor.collider) throw new InvalidOperationException("SETUP Zone4e ground");
            body.position = floor.point + Vector2.up * 0.02f;
            for (int n = 0; n < 65; n++) yield return tick;
            if (!anim.GetCurrentAnimatorStateInfo(0).IsName("Locomotion") || !EllenRun.Active || !input.HaveControl || !cc.IsGrounded || !box.Grounded ||
                inv.HasItem("Gun") != armed || (armed && !input.RangedAttack.Enabled) ||
                Mathf.Abs(body.position.x + 17.45f) > 0.2f)
                throw new InvalidOperationException($"SETUP pos={body.position} ground={cc.IsGrounded} boxGround={box.Grounded} input={input.HaveControl} ranged={input.RangedAttack.Enabled}");
            Debug.Log($"ELLEN_QA BOX_START scenario={scenario} pos={body.position} box={box.transform.position} anchor={box.playerPushingLeftPosition.position} setupGun={armed} timeScale={Time.timeScale}");
            int hp = player.damageable.CurrentHealth;
            float startX = box.transform.position.x;
            bool valid = true, overlap = false, crouchContact = false, offBox = false, pushed = false;
            bool moveRead = false, jumpRead = false, clear = false, released = false;
            StatesReleased = false;
            float moveAt = -1, jumpAt = -1, baseX = 0, baseY = 0, maxX = 0, maxY = 0;
            bool chord = false, airborneContact = false;
            int alternations = 0, rightSamples = 0;
            float reverseX = 0;
            string previousState = "";
            const int release = 49;
            float dt = Time.fixedDeltaTime;
            int move = Mathf.RoundToInt(0.30f / dt), jump = Mathf.RoundToInt(1.0f / dt);
            var row = new Sample { scenario = scenario };
            for (int step = 0; step < release + Mathf.RoundToInt(2f / dt); step++)
            {
                int elapsed = step - release;
                bool approach = elapsed < 0;
                row.step = step;
                row.phase = approach ? "approach" : elapsed < move ? "release" : elapsed < jump ? "move" : "jump";
                row.rawX = approach ? (scenario == "Away" ? 0 : -1) : elapsed >= move && elapsed < move + 18 ? 1 : 0;
                if (scenario == "Reengage" && step >= 31 && step < 36) row.rawX = 0;
                if (scenario == "Contact" && touching) chord = true;
                if (scenario == "Reengage" && step >= 36) chord = true;
                row.rawDown = approach && (scenario == "Away" || ((scenario == "Crouch" || scenario == "GunFirst") && step >= 8) ||
                    (scenario == "PushFirst" && pushed && step >= 29) || chord);
                row.rawGun = approach && (scenario == "GunFirst" || scenario == "Away" || (scenario == "PushFirst" || chord) && row.rawDown);
                row.rawJump = elapsed >= jump && elapsed < jump + 12;
                if (elapsed == move)
                {
                    baseX = body.position.x;
                    clear = cc.IsGrounded && !Physics2D.RaycastAll(body.position + Vector2.up * 0.7f, Vector2.right, 0.6f, cc.groundedLayerMask)
                        .Any(h => !h.collider.isTrigger && h.rigidbody != body);
                }
                if (elapsed == jump)
                {
                    baseY = body.position.y;
                    clear &= cc.IsGrounded && !Physics2D.RaycastAll(body.position + Vector2.up, Vector2.up, 1.5f, cc.groundedLayerMask)
                        .Any(h => !h.collider.isTrigger && h.rigidbody != body);
                }
                EllenRun.Keys(row.rawX, row.rawDown, row.rawJump, false, row.rawGun);
                yield return tick;
                var state = anim.GetCurrentAnimatorStateInfo(0);
                row.frame = Time.frameCount;
                row.time = elapsed * dt;
                row.x = body.position.x;
                row.y = body.position.y;
                row.boxX = box.transform.position.x;
                row.hp = player.damageable.CurrentHealth;
                row.readX = input.Horizontal.Value;
                row.readY = input.Vertical.Value;
                row.jumpDown = input.Jump.Down;
                row.jumpHeld = input.Jump.Held;
                row.gunHeld = input.RangedAttack.Held;
                row.control = input.HaveControl;
                row.grounded = cc.IsGrounded;
                row.touching = touching;
                row.pushing = anim.GetBool("Pushing");
                row.crouching = anim.GetBool("Crouching");
                row.holdingGun = anim.GetBool("HoldingGun");
                row.state = State(state);
                row.progress = state.normalizedTime;
                row.transition = anim.IsInTransition(0);
                trace?.WriteReplay(row);
                valid &= row.control && row.hp == hp && EllenRun.Active && Time.timeScale == 1f;
                if (!approach && !row.grounded && row.crouching && row.pushing && row.holdingGun &&
                    ((row.state == "Crouch" && previousState == "AirborneWithGun") ||
                     (row.state == "AirborneWithGun" && previousState == "Crouch"))) alternations++;
                previousState = row.state;
                if (approach)
                {
                    airborneContact |= touching && !row.grounded && row.pushing && row.crouching && row.holdingGun;
                    pushed |= touching && row.pushing;
                    crouchContact |= touching && row.crouching && !row.holdingGun;
                    offBox |= !touching && row.crouching && row.holdingGun;
                    overlap |= touching && row.grounded && row.pushing && row.crouching && row.holdingGun;
                }
                else if (elapsed < move)
                {
                    released |= row.readX == 0 && row.readY == 0 && !row.jumpHeld && !row.gunHeld;
                    if (released && !row.pushing && !row.crouching && !row.holdingGun) StatesReleased = true;
                }
                else if (elapsed < jump)
                {
                    moveRead |= row.readX > 0.5f;
                    if (row.readX > 0.5f) { rightSamples++; reverseX = baseX - row.x; }
                    maxX = Mathf.Max(maxX, row.x - baseX);
                    if (moveRead && maxX >= 0.25f && moveAt < 0) moveAt = (elapsed - move + 1) * dt;
                }
                else
                {
                    jumpRead |= row.jumpDown;
                    maxY = Mathf.Max(maxY, row.y - baseY);
                    if (jumpRead && !row.grounded && maxY >= 0.25f && jumpAt < 0) jumpAt = (elapsed - jump + 1) * dt;
                }
            }
            bool condition = scenario == "Push" ? pushed && box.transform.position.x < startX - 0.05f :
                scenario == "Away" ? offBox && !pushed : scenario == "Crouch" ? crouchContact : overlap;
            // This separate symptom is observable in mid-air. Do not count it as a grounded lock.
            AirLoop = airborneContact && valid && released && jumpRead && rightSamples >= 10 && reverseX > 0.5f &&
                alternations >= 80 && !row.grounded;
            Eligible = condition && valid && released && clear && moveRead && jumpRead;
            Moved = moveAt >= 0;
            Jumped = jumpAt >= 0;
            Debug.Log($"ELLEN_QA BOX_OBSERVE scenario={scenario} condition={condition} overlap={overlap} pushed={pushed} valid={valid} released={released} clear={clear} moveRead={moveRead} jumpRead={jumpRead} dx={maxX:F2} dy={maxY:F2} airContact={airborneContact} alternations={alternations} rightSamples={rightSamples} reverseX={reverseX:F2} moveSec={moveAt:F2} jumpSec={jumpAt:F2}");
        }
    }
}
#endif
