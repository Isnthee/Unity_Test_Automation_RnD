#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Unity.MLAgents;
using Unity.MLAgents.Policies;
using ModelAsset = Unity.InferenceEngine.ModelAsset;

namespace Gamekit2D
{
    // Opt in before loading the requested original scene. Never persist these components.
    public static class EllenRun
    {
        // A single editor process can run many independent TestRunnerApi jobs.
        // SessionState survives the Edit -> Play domain reload. Never cache a
        // previous job's options, trace path or model connection credentials.
        static string EditorArguments => SessionState.GetString("EllenQA.Editor.Args", "");
        public static string[] LaunchArguments
        {
            get
            {
                string value = EditorArguments;
                return string.IsNullOrEmpty(value)
                    ? Environment.GetCommandLineArgs()
                    : value.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            }
        }

        public static bool Active { get; private set; }
        public static int Index { get; private set; }
        public static string Result { get; private set; }
        public static int Actions { get; private set; }
        public static Vector2 LastGoalPosition { get; private set; }
        public static bool SingleStage { get; private set; }
        public static string PolicyPath => behavior ? AssetDatabase.GetAssetPath(behavior.Model) : null;
        internal static PlayerCharacter StagePlayer { get; private set; }
        public static RunOptions Options { get; private set; }
        internal static PlayTrace Trace { get; private set; }
        public static string[] History => history.ToArray();
        public static string[] SelectedModels => modelsUsed.ToArray();
        static readonly List<string> modelsUsed = new List<string>();
        internal static void Selected(BehaviorParameters policy)
        {
            var path = AssetDatabase.GetAssetPath(policy.Model);
            if (IsJourney && Index < modelsUsed.Count)
            {
                if (modelsUsed[Index] != path) throw new InvalidOperationException($"Unexpected retry model {path}");
                return; // The route ledger records first visits. SELECT also logs every retry.
            }
            if (IsJourney && Index != modelsUsed.Count) throw new InvalidOperationException("Skipped route model");
            modelsUsed.Add(path);
        }
        public static int TestKeyboards
        {
            get
            {
                int count = 0;
                foreach (var device in InputSystem.devices)
                    if (device is Keyboard && device.name.StartsWith("EllenQAKeyboard", StringComparison.Ordinal)) count++;
                return count;
            }
        }
        public static string FocusSettings => $"{InputSystem.settings.backgroundBehavior}/{InputSystem.settings.editorInputBehaviorInPlayMode}";
        static bool waitForMusic;
        public static void BeginMusic()
        {
            Open(0, false);
            waitForMusic = true;
        }
        public static void StartMusicPolicy()
        {
            if (!waitForMusic || !StagePlayer) throw new InvalidOperationException("SETUP Zone1 not ready");
            waitForMusic = false;
            StartPolicy(StagePlayer);
            StagePlayer = null;
        }
        static readonly List<string> history = new List<string>();
        internal static readonly ModelAsset[] Models = new ModelAsset[16];
        static Keyboard keyboard;
        static InputSettings.BackgroundBehavior previousBackground;
        static InputSettings.EditorInputBehaviorInPlayMode previousFocus;
        static bool overrideFocus;
        static float capture;
        static KeyboardState pending;
        static bool repeatJump;
        // Only the independent AI-05 test opts in. The policy still handles
        // approach, combat and the exit. The ride uses an empty keyboard.
        internal static MovingPlatform RideTarget;
        internal static bool NeutralRide { get; private set; }
        internal static bool RideStartedAtRest;
        static bool waitForNewContact;
        static int rideStarted;
        internal static bool WaitOnPlatform(CharacterController2D controller)
        {
            if (!RideTarget || !SingleStage) return false;
            if (!NeutralRide)
            {
                bool onLift = false;
                if (controller.IsGrounded)
                {
                    foreach (var collider in controller.GroundColliders)
                    {
                        if (!collider || collider.GetComponentInParent<MovingPlatform>() != RideTarget) continue;
                        onLift = true;
                        break;
                    }
                }
                if (!onLift) { waitForNewContact = false; return false; }
                if (waitForNewContact) return false;
                NeutralRide = true;
                RideStartedAtRest = false;
                rideStarted = Actions;
                Debug.Log($"ELLEN_QA HANDOFF policy=EllenZone4b input=keyboard phase=neutral_ride action={Actions}");
            }
            // A finite observation window, never a wait for the assertion
            // itself. The test can fail if the platform does not carry Ellen.
            if (NeutralRide && Actions - rideStarted >= 32)
            {
                Debug.Log($"ELLEN_QA HANDOFF policy=EllenZone4b input=policy phase=after_ride action={Actions}");
                NeutralRide = false;
                // An edge touch can end before the character settles. Once
                // the measurement starts, even a failed ride consumes it.
                if (RideStartedAtRest) RideTarget = null;
                else
                {
                    waitForNewContact = true;
                    Debug.Log($"ELLEN_QA RIDE_UNSETTLED action={Actions}");
                }
            }
            return NeutralRide;
        }
        static EllenAgent agent;
        static DecisionRequester requester;
        static BehaviorParameters behavior;
        static Damageable health;

        public static void Begin() => Open(0, false);
        public static void BeginJourney() => Open(0, false, journey: true);
        internal static bool IsJourney { get; private set; }
        public static int Recoveries { get; private set; }
        public static int ResumedActions { get; private set; }
        public static int Completed => history.Count;

        static bool recoveryTest;
        static int stopIndex;
        internal static void Open(int startIndex, bool single, bool replay = false, bool observeRecovery = false, int through = -1, string replayCase = null, bool journey = false)
        {
            if (!Application.isPlaying || Active) throw new InvalidOperationException("Expected idle Play Mode");
            Options = new RunOptions(LaunchArguments);
            Array.Clear(Models, 0, Models.Length);
            recoveryTest = observeRecovery;
            IsJourney = journey;
            Recoveries = ResumedActions = 0;
            stopIndex = through < 0 ? startIndex : through;
            for (int i = startIndex; !replay && i < (single && startIndex != 14 ? stopIndex + 1 : Models.Length); i++)
            {
                var file = $"Assets/MLAgents/Models/{EllenStage.Route[i].behaviorName}.onnx";
                Models[i] = AssetDatabase.LoadAssetAtPath<ModelAsset>(file);
                if (Models[i] == null) throw new InvalidOperationException("SETUP Missing ONNX: " + file);
            }
            history.Clear();
            modelsUsed.Clear();
            waitForMusic = false;
            Index = startIndex;
            Actions = 0;
            LastGoalPosition = default;
            SingleStage = single;
            StagePlayer = null;
            agent = null;
            requester = null;
            behavior = null;
            health = null;
            Result = null;
            capture = Time.captureDeltaTime;
            pending = default;
            repeatJump = false;
            RideTarget = null;
            NeutralRide = false;
            RideStartedAtRest = waitForNewContact = false;
            // A launcher or another editor tab can have focus while the Game view is running.
            var settings = InputSystem.settings;
            previousBackground = settings.backgroundBehavior;
            previousFocus = settings.editorInputBehaviorInPlayMode;
            overrideFocus = Application.isBatchMode || recoveryTest || IsJourney || !string.IsNullOrEmpty(EditorArguments);
            Active = true;
            try
            {
                Trace = replay && !observeRecovery ? null : PlayTrace.Open(replayCase);
                if (overrideFocus)
                {
                    settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                    settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                }
                keyboard = InputSystem.AddDevice<Keyboard>("EllenQAKeyboard");
                InputSystem.EnableDevice(keyboard);
                SceneManager.sceneLoaded += Attach;
                EditorApplication.playModeStateChanged += OnPlayState;
                if (Options.FixedTime) Time.captureDeltaTime = Time.fixedDeltaTime;
                string profile = replay ? "profile=Replay model=none assists=off" : Options.ToString();
                Debug.Log($"ELLEN_QA CONFIG {profile} captureDeltaTime={Time.captureDeltaTime} fixedDeltaTime={Time.fixedDeltaTime} batch={Application.isBatchMode}");
            }
            catch
            {
                Stop();
                throw;
            }
        }

        static void OnPlayState(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode) Stop();
        }

        static void Attach(Scene scene, LoadSceneMode mode)
        {
            if (!Active || mode == LoadSceneMode.Additive) return;
            if (SingleStage && !ReferenceEquals(StagePlayer, null))
            {
                End("unexpected scene transition during isolated stage");
                return;
            }
            var stage = EllenStage.Route[Index];
            if (scene.path != $"Assets/2DGamekit/Scenes/{stage.label.Substring(0,5)}.unity")
            {
                End($"wrong_scene {scene.name} expectedStage={Index}");
                return;
            }
            var player = UnityEngine.Object.FindAnyObjectByType<PlayerCharacter>();
            if (player == null || player.gameObject.scene != scene || player.GetComponent<Agent>() != null)
            {
                End("unexpected player setup");
                return;
            }
            Debug.Log($"ELLEN_QA ORIGINAL {scene.path}");
            health = player.GetComponent<Damageable>();
            if (!recoveryTest)
            {
                health.OnTakeDamage.AddListener(Damage);
                health.OnDie.AddListener(Death);
            }
            if (SingleStage || waitForMusic)
            {
                StagePlayer = player;
                // DG-04 observes a real exit without running either policy.
                if (recoveryTest && Index == 14) SceneManager.sceneLoaded -= Attach;
                return; // StageRunner waits for safe ground and independent precondition checks.
            }
            StartPolicy(player);
        }

        internal static void StartPolicy(PlayerCharacter player)
        {
            if (!Active || !player || agent != null) throw new InvalidOperationException("SETUP invalid policy start");
            if (Index == 14 && SingleStage) SingleStage = false; // PM-02 must await the real Zone2 scene.
            behavior = player.gameObject.AddComponent<BehaviorParameters>();
            agent = player.gameObject.AddComponent<EllenAgent>();
            requester = player.gameObject.AddComponent<DecisionRequester>();
            requester.DecisionPeriod = 4;
            requester.TakeActionsBetweenDecisions = true;
        }

        static void Damage(Damager source, Damageable target)
        {
            Debug.Log($"ELLEN_QA DAMAGE stage={EllenStage.Route[Index].label} source={(source ? source.name : "unknown")} respawn={source && source.forceRespawn} hp={target.CurrentHealth} pos={target.transform.position}");
            if (target.CurrentHealth <= 0) Death(source, target);
            else if (source != null && source.forceRespawn) Interrupt("forced_respawn");
        }

        static void Death(Damager source, Damageable target) => Interrupt("dead");

        static void Interrupt(string reason)
        {
            if (!Active) return;
            if (!IsJourney || !agent) { End(reason); return; }
            if (!agent.WaitForRespawn(reason)) return; // TakeDamage and OnDie can report the same hit.
            Recoveries++;
            pending = default;
            repeatJump = false;
        }

        internal static void ResumeAt(int stage)
        {
            // A death returns to the scene entrance but does not clear the
            // game's last checkpoint. A later fall can return there again.
            if (!IsJourney || stage < 0 || stage >= modelsUsed.Count || stage > history.Count)
                throw new InvalidOperationException("Invalid journey restart");
            Index = stage;
        }

        internal static void RecordResumedAction() => ResumedActions++;

        // Original PlayerInput reads these through its own bindings on the next input update.
        internal static void Keys(float x, bool down, bool jump, bool melee, bool gun, bool grounded = false, bool interact = false)
        {
            if (!Active) return;
            var state = new KeyboardState();
            state.Set(Key.A, x < 0);
            state.Set(Key.D, x > 0);
            state.Set(Key.S, down);
            state.Set(Key.Space, jump);
            state.Set(Key.K, melee);
            state.Set(Key.O, gun);
            state.Set(Key.E, interact);
            pending = state;
            repeatJump = Options.RepeatActions && grounded && jump;
            Actions++;
        }

        internal static void ApplyInput()
        {
            if (!Active) return;
            if (!keyboard.enabled) InputSystem.EnableDevice(keyboard);
            if (repeatJump && keyboard.spaceKey.isPressed)
            {
                var release = pending;
                release.Set(Key.Space, false);
                InputState.Change(keyboard, release);
            }
            InputState.Change(keyboard, pending);
        }

        internal static void Reached(EllenStage stage, PlayerCharacter player, InventoryController inventory)
        {
            var items = new List<string>();
            foreach (var key in new[] { "Staff", "Gun", "Key1", "Key2", "Key3" })
                if (inventory.HasItem(key)) items.Add(key);
            string entry = $"{stage.label}|{player.gameObject.scene.name}|{player.damageable.CurrentHealth}|{string.Join(",", items)}";
            if (IsJourney && Index < history.Count)
            {
                if (!history[Index].StartsWith(stage.label + "|", StringComparison.Ordinal))
                    throw new InvalidOperationException("Unexpected retry stage " + stage.label);
                Debug.Log($"ELLEN_QA REVISIT {Index} {entry} pos={player.transform.position}");
                Index++;
                return;
            }
            history.Add(entry);
            LastGoalPosition = player.transform.position;
            Debug.Log($"ELLEN_QA REACHED {Index} {entry} pos={player.transform.position}");
            if (SingleStage && Index == stopIndex)
            {
                End("stage_goal");
                return;
            }
            Index++;
            if (stage.isFinal) End("success");
        }

        internal static void End(string reason)
        {
            if (!Active) return;
            Result = reason;
            Debug.Log($"ELLEN_QA END {reason} completed={history.Count} actions={Actions}");
            Stop();
        }

        public static void Stop()
        {
            if (!Active) return;
            Active = false;
            RideTarget = null;
            NeutralRide = false;
            RideStartedAtRest = waitForNewContact = false;
            StagePlayer = null;
            SceneManager.sceneLoaded -= Attach;
            EditorApplication.playModeStateChanged -= OnPlayState;
            if (health != null)
            {
                health.OnTakeDamage.RemoveListener(Damage);
                health.OnDie.RemoveListener(Death);
            }
            if (requester != null) UnityEngine.Object.Destroy(requester);
            if (agent != null) UnityEngine.Object.Destroy(agent);
            if (behavior != null) UnityEngine.Object.Destroy(behavior);
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            keyboard = null;
            if (overrideFocus)
            {
                InputSystem.settings.backgroundBehavior = previousBackground;
                InputSystem.settings.editorInputBehaviorInPlayMode = previousFocus;
                overrideFocus = false;
            }
            if (Options.FixedTime) Time.captureDeltaTime = capture;
            Trace?.Dispose();
            Trace = null;
        }
    }
}
#endif
