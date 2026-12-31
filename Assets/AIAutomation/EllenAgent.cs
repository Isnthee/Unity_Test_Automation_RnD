#if UNITY_EDITOR
// Inference-only adapter for the supplied Ellen policies. The player receives virtual keyboard events.
using System.Collections.Generic;
using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;

namespace Gamekit2D
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-200)]
    public sealed partial class EllenAgent : Agent
    {
        const int k_ObservationSizeV1 = 29;
        LayerMask groundMask;
        float maxPlayerSpeed;
        const float viewRange = 12f, detectRange = 18f, maxVerticalSpeed = 20f, maxPlatformSpeed = 3f;
        EllenStage S;
        bool m_PendingStageSwitch, m_ChainDone;
        int m_ChainSteps, m_Waypoint, m_LastProgressStep, m_DropSteps, m_AttackSteps;
        float[] m_RestLength;
        float m_BestDistance, m_Dir, m_Facing = 1f;
        PlayerCharacter m_Character;
        CharacterController2D m_Controller;
        InventoryController m_Inventory;
        Collider2D[] m_DestructibleColliders;
        bool[] m_ObjectiveDone, m_ObjectiveSeen;
        Vector2 m_FrozenPos;
        int m_FrozenSteps, m_StochasticBurst, m_ShotTurn;
        float m_ShotMacroFacing;
        const int k_PlatformSlots = 2;
        const int k_EnemySlots = 2;
        const float k_EnemyRange = 12f;
        const float k_RayHeight = 4f;
        const float k_RayLength = 10f;
        const float k_SideRayLength = 6f;
        const int k_HazardSlots = 2;
        const float k_HazardRange = 8f;
        const float k_BoxRange = 10f;
        static readonly float[] k_RayOffsets = { -1f, 0f, 1f, 2f, 3f, 4f, 6f, 8f };
        MovingPlatform[] m_Platforms;
        Collider2D[] m_PlatformColliders;
        Vector2[] m_PlatformPrevPos;
        Vector2[] m_PlatformVelocity;
        Vector2[] m_PlatformPathX;
        bool m_PlatformsReady;
        readonly List<int> m_Candidates = new List<int>();
        EnemyBehaviour[] m_Enemies = new EnemyBehaviour[0];
        Collider2D[] m_EnemyColliders = new Collider2D[0];
        int m_EnemyScanCountdown;
        readonly List<Vector2> m_EnemyRel = new List<Vector2>();
        Pushable[] m_Pushables = new Pushable[0];
        Rigidbody2D[] m_PushableBodies = new Rigidbody2D[0];
        Damager[] m_Hazards = new Damager[0];
        int m_HazardScanCountdown;
        readonly List<Vector2> m_HazardRel = new List<Vector2>();
        ContactFilter2D m_SolidFilter;
        readonly Collider2D[] m_Overlap = new Collider2D[4];
        int m_GunBurst;
        int m_ShotMacro;

        protected override void Awake()
        {
            base.Awake();
            m_Character = GetComponent<PlayerCharacter>();
            m_Controller = GetComponent<CharacterController2D>();
            m_Inventory = GetComponent<InventoryController>();
            groundMask = m_Controller.groundedLayerMask;
            maxPlayerSpeed = m_Character.maxSpeed;
            m_SceneEntryStage = EllenRun.Index;
            SelectStage();
        }

        void SelectStage()
        {
            m_CurrentStage = EllenRun.Index;
            S = EllenStage.Route[m_CurrentStage];
            BehaviorParameters bp = GetComponent<BehaviorParameters>();
            bp.BehaviorType = BehaviorType.InferenceOnly;
            bp.InferenceDevice = InferenceDevice.Burst;
            bp.DeterministicInference = true;
            bp.BehaviorName = S.behaviorName;
            bp.BrainParameters.VectorObservationSize = S.ObservationSize;
            bp.BrainParameters.ActionSpec = S.ActionSpec;
            bp.Model = EllenRun.Models[EllenRun.Index];
            EllenRun.Selected(bp);
            m_StochasticBurst = 0;
            ResetGuide();
            lastRaw = lastKeys = -1;
            int n = S.waypoints.Length;
            m_RestLength = new float[n + 1];
            for (int i = n - 1; i >= 0; i--)
                m_RestLength[i] = m_RestLength[i + 1] + Vector2.Distance(S.waypoints[i], Target(i + 1));
            m_ObjectiveDone = new bool[S.objectives.Length];
            m_ObjectiveSeen = new bool[S.objectives.Length];
            // Defeated enemies stay defeated on a real respawn. Keep the evidence
            // that the enemy existed, but evaluate the current world again.
            if (EllenRun.IsJourney && S.objectives.Length > 0)
            {
                if (m_SeenInStage.TryGetValue(m_CurrentStage, out var seen)) m_ObjectiveSeen = seen;
                else m_SeenInStage.Add(m_CurrentStage, m_ObjectiveSeen);
            }
            Debug.Log($"ELLEN_QA SELECT {S.label} scene={gameObject.scene.name} model={bp.Model.name}");
        }

        public override void Initialize()
        {
            m_ChainSteps = 0;
            if (m_Platforms != null) return;
            m_Platforms = FindObjectsByType<MovingPlatform>();
            System.Array.Sort(m_Platforms, (a, b) =>
            {
                int byX = a.transform.position.x.CompareTo(b.transform.position.x);
                return byX != 0 ? byX : a.transform.position.y.CompareTo(b.transform.position.y);
            });
            int n = m_Platforms.Length;
            m_PlatformColliders = new Collider2D[n];
            m_PlatformPrevPos = new Vector2[n];
            m_PlatformVelocity = new Vector2[n];
            m_PlatformPathX = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                m_PlatformColliders[i] = m_Platforms[i].GetComponentInChildren<Collider2D>();
                m_PlatformPrevPos[i] = m_Platforms[i].transform.position;
            }

            int destructableLayer = LayerMask.NameToLayer("Destructable");
            var destructibles = new List<Damageable>();
            foreach (Damageable d in FindObjectsByType<Damageable>(FindObjectsInactive.Include))
            {
                if (d.gameObject.layer == destructableLayer && d.GetComponent<Collider2D>() != null)
                    destructibles.Add(d);
            }
            m_DestructibleColliders = destructibles.ConvertAll(d => d.GetComponent<Collider2D>()).ToArray();
            m_Pushables = FindObjectsByType<Pushable>();
            m_PushableBodies = System.Array.ConvertAll(m_Pushables, b => b.GetComponent<Rigidbody2D>());
            m_SolidFilter = new ContactFilter2D { useLayerMask = true, layerMask = groundMask, useTriggers = false };
        }

        void SetStochasticBurst(int steps)
        {
            Debug.Log($"ELLEN_QA ASSIST stage={S.label} step={m_ChainSteps} stochasticSteps={steps}");
            m_StochasticBurst = steps;
            BehaviorParameters bp = GetComponent<BehaviorParameters>();
            bp.DeterministicInference = steps == 0;
            bp.InferenceDevice = steps > 0 ? InferenceDevice.Default : InferenceDevice.Burst;
        }

        void Update()
        {
            if (!EllenRun.Active) return;
            EllenRun.ApplyInput();
            if (EllenRun.IsJourney)
            {
                if (m_WaitingForRespawn) { TryResume(); return; }
                ObserveCheckpoint();
            }
            if (!m_PendingStageSwitch)
                return;
            // 다음 구간은 관측/행동 크기가 다를 수 있어서 에이전트를 껐다 켜서 정책을 새로 만든다
            m_PendingStageSwitch = false;
            enabled = false;
            SelectStage();
            m_ChainDone = false;
            enabled = true;
        }

        // Batch mode has no Game view. Render the real camera so the kit's
        // OnBecameVisible callbacks can start platforms without changing their settings.
        void LateUpdate()
        {
            if (!EllenRun.Active || !Application.isBatchMode || Time.frameCount % 10 != 0) return;
            var camera = Camera.main ?? GameObject.Find("MainCamera")?.GetComponent<Camera>() ?? FindAnyObjectByType<Camera>();
            if (!camera || !camera.isActiveAndEnabled || camera.targetTexture != null) return;
            var target = RenderTexture.GetTemporary(320, 180, 24);
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.Render();
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        void CachePlatformPaths()
        {
            // MovingPlatform.worldNode는 발판의 Start() 이후에만 유효
            for (int i = 0; i < m_Platforms.Length; i++)
            {
                Vector3[] nodes = m_Platforms[i].worldNode;
                if (nodes == null)
                    return;
                float min = float.MaxValue, max = float.MinValue;
                foreach (Vector3 node in nodes)
                {
                    min = Mathf.Min(min, node.x);
                    max = Mathf.Max(max, node.x);
                }
                m_PlatformPathX[i] = new Vector2(min, max);
            }
            m_PlatformsReady = true;
        }


        public override void OnEpisodeBegin()
        {
            m_ShotMacro = m_ShotTurn = m_GunBurst = m_FrozenSteps = 0;
            m_DropSteps = m_AttackSteps = m_Waypoint = m_LastProgressStep = 0;
            m_EnemyScanCountdown = 0;
            m_BestDistance = RemainingDistance();
            m_Dir = Target(m_Waypoint).x >= transform.position.x ? 1f : -1f;
        }

        void FixedUpdate()
        {
            if (m_Platforms == null)
                return;
            // MovingPlatform.Velocity는 대기/정지 중에 갱신되지 않으므로 실제 이동량으로 직접 계산
            for (int i = 0; i < m_Platforms.Length; i++)
            {
                Vector2 p = m_Platforms[i].transform.position;
                Vector2 v = (p - m_PlatformPrevPos[i]) / Time.fixedDeltaTime;
                m_PlatformVelocity[i] = v.sqrMagnitude > 400f ? Vector2.zero : v;   // 리셋 순간이동은 무시
                m_PlatformPrevPos[i] = p;
            }
        }

        Vector2 Target(int index)
        {
            return index < S.waypoints.Length ? S.waypoints[index] : S.goal;
        }

        // 경유 지점을 따라 목표까지 남은 거리
        float RemainingDistance()
        {
            return Vector2.Distance(transform.position, Target(m_Waypoint)) + m_RestLength[Mathf.Min(m_Waypoint, m_RestLength.Length - 1)];
        }

        void AdvanceWaypoints()
        {
            while (m_Waypoint < S.waypoints.Length)
            {
                Vector2 size = m_Waypoint < S.waypointSizes.Length ? S.waypointSizes[m_Waypoint] : new Vector2(1.2f, 1.5f);
                Vector2 d = S.waypoints[m_Waypoint] - (Vector2)transform.position;
                if (Mathf.Abs(d.x) > size.x || Mathf.Abs(d.y) > size.y)
                    return;
                // 적이 돌진하다 발판 아래로 떨어지면 살아 있어도 닿을 수 없으므로, 길 높이에 남은 적만 센다
                if (m_Waypoint == S.enemyGateWaypoint && GateEnemies() > 0)
                    return;
                if (ObjectiveBlocks(m_Waypoint))
                    return;
                m_Waypoint++;
            }
        }

        public override void CollectObservations(VectorSensor sensor)
        {
            if (m_WaitingForRespawn || m_Character == null || m_Controller == null || S == null || PlayerInput.Instance == null)
            {
                // 씬이 올라오거나 내려가는 중
                sensor.AddObservation(new float[S != null ? S.ObservationSize : k_ObservationSizeV1]);
                return;
            }

            // 에이전트가 발판보다 먼저 초기화되면 OnEpisodeBegin 시점에는 경로를 읽을 수 없다
            if (!m_PlatformsReady)
                CachePlatformPaths();
            bool v2 = S.obsVersion >= 2;
            Vector2 pos = transform.position;
            Vector2 toTarget = Target(m_Waypoint) - pos;
            if (v2)
            {
                // 바로 위/아래의 지점을 향할 때 좌우가 매 스텝 뒤집히지 않게 한다
                if (Mathf.Abs(toTarget.x) > 0.75f)
                    m_Dir = toTarget.x > 0f ? 1f : -1f;
            }
            else
            {
                m_Dir = toTarget.x >= 0f ? 1f : -1f;
            }
            float dir = m_Dir;

            Vector2 move = m_Character.GetMoveVector();
            sensor.AddObservation(Mathf.Clamp(move.x / maxPlayerSpeed, -1f, 1f));
            sensor.AddObservation(Mathf.Clamp(move.y / maxVerticalSpeed, -1f, 1f));
            sensor.AddObservation(m_Controller.IsGrounded);
            if (v2)
            {
                sensor.AddObservation(Mathf.Clamp(toTarget.x / 20f, -1f, 1f));
                sensor.AddObservation(Mathf.Clamp(toTarget.y / 10f, -1f, 1f));
            }
            else
            {
                sensor.AddObservation(Mathf.Clamp(toTarget.x / 80f, -1f, 1f));
                sensor.AddObservation(Mathf.Clamp(toTarget.y / 20f, -1f, 1f));
            }

            // 진행 방향 앞쪽 지형 높이 (위에서 아래로 쏜 레이의 거리. 구멍이면 1)
            foreach (float offset in k_RayOffsets)
            {
                Vector2 origin = pos + new Vector2(offset * dir, k_RayHeight);
                RaycastHit2D hit = Physics2D.Raycast(origin, Vector2.down, k_RayLength, groundMask);
                sensor.AddObservation(hit.collider != null ? hit.distance / k_RayLength : 1f);
            }

            // 진행 방향의 가까운 발판 2개
            m_Candidates.Clear();
            for (int i = 0; i < m_Platforms.Length; i++)
            {
                Vector2 rel = PlatformTop(i) - pos;
                if (rel.magnitude <= detectRange && rel.x * dir > -3f)
                    m_Candidates.Add(i);
            }
            m_Candidates.Sort((a, b) =>
                (PlatformTop(a) - pos).sqrMagnitude.CompareTo((PlatformTop(b) - pos).sqrMagnitude));

            for (int slot = 0; slot < k_PlatformSlots; slot++)
            {
                if (slot < m_Candidates.Count && (S.platformObsArea.width <= 0f || S.platformObsArea.Contains(PlatformTop(m_Candidates[slot]))))
                {
                    int i = m_Candidates[slot];
                    Collider2D col = m_PlatformColliders[i];
                    float halfWidth = col != null ? col.bounds.extents.x : 1f;
                    Vector2 rel = (PlatformTop(i) - pos) / viewRange;
                    Vector2 vel = m_PlatformVelocity[i] / maxPlatformSpeed;

                    sensor.AddObservation(1f);                                                  // 발판 있음
                    sensor.AddObservation(rel);                                                 // 윗면 중심의 상대 위치
                    sensor.AddObservation(Mathf.Clamp(vel.x, -1f, 1f));                         // 발판 속도
                    sensor.AddObservation(Mathf.Clamp(vel.y, -1f, 1f));
                    sensor.AddObservation(Mathf.Clamp01(halfWidth / 5f));                       // 발판 반폭
                    sensor.AddObservation(Mathf.Clamp((m_PlatformPathX[i].x - pos.x) / viewRange, -2f, 2f));   // 경로 왼쪽 끝
                    sensor.AddObservation(Mathf.Clamp((m_PlatformPathX[i].y - pos.x) / viewRange, -2f, 2f));   // 경로 오른쪽 끝
                }
                else
                {
                    sensor.AddObservation(new float[8]);
                }
            }

            if (!v2)
                return;

            // 앞/뒤 벽까지의 거리 (발 높이, 머리 높이)
            sensor.AddObservation(SideRay(pos + Vector2.up * 0.3f, dir));
            sensor.AddObservation(SideRay(pos + Vector2.up * 1.7f, dir));
            sensor.AddObservation(SideRay(pos + Vector2.up * 0.3f, -dir));
            sensor.AddObservation(SideRay(pos + Vector2.up * 1.7f, -dir));
            // 머리 위 천장/발판까지의 거리
            RaycastHit2D up = Physics2D.Raycast(pos + Vector2.up * 2.1f, Vector2.up, k_SideRayLength, groundMask);
            sensor.AddObservation(up.collider != null ? up.distance / k_SideRayLength : 1f);

            // 가장 가까운 부술 수 있는 장애물
            float best = 10f;
            Vector2 bestRel = Vector2.zero;
            bool found = false;
            for (int i = 0; i < m_DestructibleColliders.Length; i++)
            {
                Collider2D col = m_DestructibleColliders[i];
                if (col == null || !col.enabled || !col.gameObject.activeInHierarchy)
                    continue;
                Vector2 rel = (Vector2)col.bounds.ClosestPoint(pos + Vector2.up) - (pos + Vector2.up);
                if (rel.magnitude < best)
                {
                    best = rel.magnitude;
                    bestRel = rel;
                    found = true;
                }
            }
            sensor.AddObservation(found);
            sensor.AddObservation(bestRel / 10f);

            sensor.AddObservation(PlayerInput.Instance.MeleeAttack.Enabled);
            sensor.AddObservation(m_Facing);
            sensor.AddObservation(dir);

            if (m_Waypoint < S.waypoints.Length)
            {
                Vector2 next = Target(m_Waypoint + 1) - pos;
                sensor.AddObservation(Mathf.Clamp(next.x / 20f, -1f, 1f));
                sensor.AddObservation(Mathf.Clamp(next.y / 10f, -1f, 1f));
            }
            else
            {
                sensor.AddObservation(Vector2.zero);
            }

            if (S.obsVersion < 3)
                return;

            // 가까운 적 2마리 (몸 가운데 기준 상대 위치)
            ScanEnemies();
            m_EnemyRel.Clear();
            for (int i = 0; i < m_Enemies.Length; i++)
            {
                // 적이 없는 구간(v4)은 적과 체력을 관측하지 않는다. 다른 층을 돌아다니는 적이 범위 끝에 걸리거나
                // 앞 구간에서 체력이 깎인 채 오면 학습 때 본 적 없는 입력이 된다 (연결 실행에서 상자 점프를 놓치던 원인).
                if (!IsAlive(i) || (S.obsVersion >= 4 && !S.enemies))
                    continue;
                Vector2 rel = (Vector2)m_EnemyColliders[i].bounds.center - (pos + Vector2.up);
                if (rel.magnitude <= k_EnemyRange)
                    m_EnemyRel.Add(rel);
            }
            m_EnemyRel.Sort((a, b) => a.sqrMagnitude.CompareTo(b.sqrMagnitude));
            for (int slot = 0; slot < k_EnemySlots; slot++)
            {
                if (slot < m_EnemyRel.Count)
                {
                    sensor.AddObservation(1f);
                    sensor.AddObservation(m_EnemyRel[slot] / k_EnemyRange);
                }
                else
                {
                    sensor.AddObservation(new float[3]);
                }
            }
            sensor.AddObservation(S.obsVersion >= 4 && !S.enemies ? 1f : m_Character.damageable.CurrentHealth / (float)m_Character.damageable.startingHealth);

            if (S.obsVersion < 4)
                return;

            // 다음에 충족해야 할 조건의 목표물 (총알이 나가는 높이 기준 상대 위치)
            int objective = CurrentObjective();
            if (objective >= 0)
            {
                Vector2 rel = S.objectives[objective].focus - (pos + Vector2.up * 1.54f);
                sensor.AddObservation(1f);
                sensor.AddObservation(Mathf.Clamp(rel.x / 10f, -1f, 1f));
                sensor.AddObservation(Mathf.Clamp(rel.y / 5f, -1f, 1f));
            }
            else
            {
                sensor.AddObservation(new float[3]);
            }
            sensor.AddObservation(PlayerInput.Instance.RangedAttack.Enabled);

            // 가장 가까운 상자
            int nearBox = NearestBox(pos + Vector2.up, k_BoxRange);
            if (nearBox >= 0)
            {
                Vector2 rel = m_PushableBodies[nearBox].position - (pos + Vector2.up);
                sensor.AddObservation(1f);
                sensor.AddObservation(rel / k_BoxRange);
            }
            else
            {
                sensor.AddObservation(new float[3]);
            }

            // 가까운 위험물 2개 (가시, 산성 웅덩이, 적의 공격)
            ScanHazards();
            m_HazardRel.Clear();
            int playerBit = 1 << gameObject.layer;
            foreach (Damager hazard in m_Hazards)
            {
                if (hazard == null || !hazard.enabled || !hazard.gameObject.activeInHierarchy || (hazard.hittableLayers.value & playerBit) == 0)
                    continue;
                Vector2 scale = hazard.transform.lossyScale;
                Vector2 center = (Vector2)hazard.transform.position + Vector2.Scale(hazard.offset, scale);
                Vector2 half = Vector2.Scale(hazard.size, scale) * 0.5f;
                half = new Vector2(Mathf.Abs(half.x), Mathf.Abs(half.y));
                Vector2 body = pos + Vector2.up;
                Vector2 closest = new Vector2(Mathf.Clamp(body.x, center.x - half.x, center.x + half.x), Mathf.Clamp(body.y, center.y - half.y, center.y + half.y));
                Vector2 rel = closest - body;
                if (rel.magnitude <= k_HazardRange)
                    m_HazardRel.Add(rel);
            }
            m_HazardRel.Sort((a, b) => a.sqrMagnitude.CompareTo(b.sqrMagnitude));
            for (int slot = 0; slot < k_HazardSlots; slot++)
            {
                if (slot < m_HazardRel.Count)
                {
                    sensor.AddObservation(1f);
                    sensor.AddObservation(m_HazardRel[slot] / k_HazardRange);
                }
                else
                {
                    sensor.AddObservation(new float[3]);
                }
            }
            sensor.AddObservation(PlayerInput.Instance.HaveControl);
        }

        void ScanHazards()
        {
            if (m_HazardScanCountdown-- > 0)
                return;
            m_HazardScanCountdown = 12;
            m_Hazards = FindObjectsByType<Damager>();
        }

        bool IsAlive(int i)
        {
            // 풀에 들어가 있으면 비활성, 죽는 중이면 콜라이더가 꺼져 있다
            return m_Enemies[i] != null && m_Enemies[i].gameObject.activeInHierarchy && m_EnemyColliders[i] != null && m_EnemyColliders[i].enabled;
        }

        // 통과 조건에서 세는 적
        int GateEnemies()
        {
            if (S.enemyGateArea.width <= 0f)
                return AliveEnemies(S.waypoints[S.enemyGateWaypoint].y - 3f);
            ScanEnemies();
            int alive = 0;
            for (int i = 0; i < m_Enemies.Length; i++)
            {
                if (IsAlive(i) && S.enemyGateArea.Contains((Vector2)m_Enemies[i].transform.position))
                    alive++;
            }
            return alive;
        }

        int AliveEnemies(float minY = float.NegativeInfinity)
        {
            if (S.obsVersion < 3)
                return 0;
            ScanEnemies();
            int alive = 0;
            for (int i = 0; i < m_Enemies.Length; i++)
            {
                if (IsAlive(i) && m_Enemies[i].transform.position.y >= minY)
                    alive++;
            }
            return alive;
        }

        void ScanEnemies()
        {
            if (m_EnemyScanCountdown-- > 0)
                return;
            m_EnemyScanCountdown = 12;
            m_Enemies = FindObjectsByType<EnemyBehaviour>(FindObjectsInactive.Include);
            m_EnemyColliders = System.Array.ConvertAll(m_Enemies, e => e.GetComponent<Collider2D>());
        }

        float SideRay(Vector2 origin, float direction)
        {
            RaycastHit2D hit = Physics2D.Raycast(origin, new Vector2(direction, 0f), k_SideRayLength, groundMask);
            return hit.collider != null ? hit.distance / k_SideRayLength : 1f;
        }

        Vector2 PlatformTop(int i)
        {
            Collider2D col = m_PlatformColliders[i];
            if (col == null)
                return m_Platforms[i].transform.position;
            return new Vector2(col.bounds.center.x, col.bounds.max.y);
        }

        // 지금 쏴야 할 스위치가 가까이 있으면 true. aligned = 지금 쏘면 맞는 높이와 방향인지
        bool SwitchAim(out bool aligned)
        {
            aligned = false;
            int current = CurrentObjective();
            if (current < 0 || S.objectives[current].kind != 0)
                return false;
            Vector2 focus = S.objectives[current].focus;
            Vector2 position = transform.position;
            if (Mathf.Abs(focus.x - position.x) > 9f || Mathf.Abs(focus.y - position.y) > 8f)
                return false;
            ScanEnemies();
            for (int i = 0; i < m_Enemies.Length; i++)
            {
                if (IsAlive(i) && Vector2.Distance(m_Enemies[i].transform.position, position) < 8f && Mathf.Abs(m_Enemies[i].transform.position.y - position.y) < 3.5f)
                    return false;   // 적이 있으면 평소대로 쏜다
            }
            // 총알은 다음 화면 프레임에 나간다 (물리 스텝 0~1개 뒤). 0.5스텝 앞을 겨눈다.
            // 총구 높이는 자세에 따라 다르다 (서 있을 때 1.54, 총을 든 채 공중에 있으면 1.9쯤). 실제 총구 위치를 쓴다.
            float facing = m_Character.GetFacing();     // 실제로 바라보는 방향 (총알이 나가는 방향)
            Transform muzzle = facing < 0f ? m_Character.facingLeftBulletSpawnPoint : m_Character.facingRightBulletSpawnPoint;
            float bulletY = muzzle.position.y + m_Character.GetMoveVector().y * Time.fixedDeltaTime * 0.5f;
            // 총알은 몸에서 1.16 앞에서 생긴다. 스위치에 너무 붙으면 스위치를 지나친 곳에서 생겨 맞지 않는다.
            aligned = Mathf.Abs(focus.y - bulletY) < 0.15f && (focus.x - position.x) * facing > 0f && Mathf.Abs(focus.x - position.x) >= 2f;
            return true;
        }

        public override void OnActionReceived(ActionBuffers actions)
        {
            if (!EllenRun.Active || m_WaitingForRespawn || PlayerInput.Instance == null) return;
            int move = actions.DiscreteActions[0];
            int jumpAction = actions.DiscreteActions[1];
            bool jump = jumpAction == 1;
            bool drop = jumpAction == 2;    // 통과형 발판 아래로 내려가기 (아래 + 점프)
            bool attack = jumpAction == 3;  // 근접 공격
            bool gun = false;
            bool crouch = false;
            if (S.attackBranch > 0)
            {
                crouch = jumpAction == 3;
                attack = actions.DiscreteActions[2] == 1;
                gun = actions.DiscreteActions[2] == 2;
            }
            float horizontal = move == 1 ? -1f : move == 2 ? 1f : 0f;
            int weapon = S.attackBranch > 0 ? actions.DiscreteActions[2] : 0;
            if (!PlayerInput.Instance.HaveControl)
            {
                // 컷신 중에는 게임이 조작을 막는다. 사람과 같은 조건으로 기다린다.
                EllenRun.Keys(0, false, false, false, false);
                EllenRun.Trace?.Record(S, m_ChainSteps, m_Character, m_Inventory, m_Controller.IsGrounded,
                    move, jumpAction, weapon, 0, false, false, false, false);
                m_LastProgressStep++;
                AdvanceWaypoints();
                ChainStep();
                return;
            }
            if (EllenRun.RideTarget && S.label == "Zone4b" && EllenRun.WaitOnPlatform(m_Controller))
            {
                EllenRun.Keys(0, false, false, false, false);
                EllenRun.Trace?.Record(S, m_ChainSteps, m_Character, m_Inventory, m_Controller.IsGrounded,
                    move, jumpAction, weapon, 0, false, false, false, false, replay: "PlatformNeutral");
                AdvanceWaypoints();
                ChainStep();
                return;
            }
            // Baseline forwards held actions. Drop is the game's Down + Jump chord.
            var options = EllenRun.Options;
            if (options.ShotAssist)
                ApplyShotAssist(ref horizontal, ref jump, ref drop, ref crouch, ref attack, ref gun);
            string guide = null;
            if (EllenRun.IsJourney && options.RouteAssist)
            {
                guide = GuideTravel(ref horizontal, ref jump, ref drop, ref crouch, ref attack, ref gun);
                if (guide != null && guide != m_LastGuide)
                    Debug.Log($"ELLEN_QA GUIDE stage={S.label} mode={guide} step={m_ChainSteps} pos={transform.position}");
                m_LastGuide = guide;
            }
            if (horizontal != 0f) m_Facing = horizontal;
            bool pressJump = drop || (jump && !crouch);
            bool melee = attack;
            if (options.RepeatActions)
            {
                m_DropSteps = drop ? m_DropSteps + 1 : 0;
                if (drop) pressJump = m_DropSteps >= 6 && m_Controller.IsGrounded;
                melee = attack && m_AttackSteps % 4 == 0;
                m_AttackSteps = attack ? m_AttackSteps + 1 : 0;
            }
            // Explicit PM-03 branch. Only the outgoing keyboard state changes.
            float x = transform.position.x;
            bool scripted = options.FirstKey && S.label == "Zone2" && x >= 19.2f && x < 26f;
            if (scripted)
            {
                horizontal = 1f;
                drop = crouch = melee = gun = false;
                pressJump = x >= 22.6f && x < 23.35f;
            }
            EllenRun.Keys(horizontal, drop || crouch, pressJump, melee, gun, m_Controller.IsGrounded && !scripted);
            if (m_LogResumeInput) RecordResumeInput(move, jumpAction, weapon);
            EllenRun.Trace?.Record(S, m_ChainSteps, m_Character, m_Inventory, m_Controller.IsGrounded,
                move, jumpAction, weapon, horizontal, drop || crouch, pressJump, melee, gun, scripted, guide: guide);
            int raw = move | (jumpAction << 2) | (weapon << 4);
            int keys = ((int)horizontal + 1) | ((drop || crouch) ? 4 : 0) | (pressJump ? 8 : 0)
                | (melee ? 16 : 0) | (gun ? 32 : 0);
            if (raw != lastRaw || keys != lastKeys || m_ChainSteps % 100 == 0)
                Debug.Log($"ELLEN_QA INPUT stage={S.label} step={m_ChainSteps} raw={move},{jumpAction},{weapon} x={horizontal} down={drop || crouch} jump={pressJump} melee={melee} gun={gun} macro={m_ShotMacro} grounded={m_Controller.IsGrounded} pos={transform.position}");
            lastRaw = raw;
            lastKeys = keys;
            if (options.StochasticRecovery) UpdateRecovery();

            for (int i = 0; i < S.objectives.Length; i++)
            {
                if (m_ObjectiveDone[i] || !ObjectiveMet(S.objectives[i])) continue;
                m_ObjectiveDone[i] = true;
                Debug.Log($"ELLEN_QA OBJECTIVE {S.label} {S.objectives[i].label} step={m_ChainSteps}");
            }
            AdvanceWaypoints();
            ChainStep();
        }

        int lastRaw = -1, lastKeys = -1;

        void ApplyShotAssist(ref float horizontal, ref bool jump, ref bool drop, ref bool crouch,
                             ref bool attack, ref bool gun)
        {
            // 점프-사격 매크로: 쏴야 할 스위치 앞(가로 2 이상 떨어진 곳)의 땅에서 총 행동을 고르면
            // 스위치 쪽을 보고 끝까지 뛰어오르면서 높이가 맞는 순간에 쏘는 것까지를 한 동작으로 한다.
            if (m_ShotMacro == 0 && m_Controller.IsGrounded && SwitchAim(out _) && (gun || S.objectives[CurrentObjective()].autoShoot > 0f))
            {
                Vector2 focus = S.objectives[CurrentObjective()].focus;
                float autoRange = S.objectives[CurrentObjective()].autoShoot;
                if (Mathf.Abs(focus.x - transform.position.x) >= 2f && focus.y - (transform.position.y + 1.54f) > -0.2f
                    && (autoRange > 0f ? Mathf.Abs(focus.x - transform.position.x) <= autoRange : gun))
                {
                    m_ShotMacro = 60;
                    m_ShotTurn = 0;
                    m_ShotMacroFacing = Mathf.Sign(focus.x - transform.position.x);
                }
            }
            if (m_ShotMacro == 60 && m_Controller.IsGrounded && m_Character.GetFacing() != m_ShotMacroFacing && m_ShotTurn < 12)
            {
                // 먼저 스위치 쪽으로 돌아선다. 한 스텝만 누르면 방향이 안 바뀔 때가 있어 실제 방향을 확인한다
                // (왼쪽을 본 채 쏴서 총알이 반대로 날아가던 문제).
                m_ShotTurn++;
                horizontal = m_ShotMacroFacing;
                jump = false;
                drop = false;
                crouch = false;
                attack = false;
                gun = false;
                m_Facing = m_ShotMacroFacing;
            }
            else if (m_ShotMacro > 0)
            {
                int current = CurrentObjective();
                bool first = m_ShotMacro == 60;
                m_ShotMacro--;
                if (current < 0 || S.objectives[current].kind != 0 || (!first && m_Controller.IsGrounded && m_ShotMacro < 50))
                    m_ShotMacro = 0;    // 문이 열렸거나 다시 땅에 내려왔다
                else
                {
                    horizontal = first ? m_ShotMacroFacing : 0f;    // 첫 스텝에 스위치 쪽으로 돌아선다
                    jump = true;
                    drop = false;
                    crouch = false;
                    attack = false;
                    gun = true;
                    m_Facing = m_ShotMacroFacing;
                }
            }
            if (SwitchAim(out bool aligned))
            {
                if (aligned) m_GunBurst = 4;
                gun = m_GunBurst > 0;
            }
            if (m_GunBurst > 0) m_GunBurst--;
            if (m_ShotMacro >= 56 && m_ShotMacro <= 59) gun = true;
        }

        void UpdateRecovery()
        {
            if (((Vector2)transform.position - m_FrozenPos).sqrMagnitude > 1e-6f)
            {
                m_FrozenPos = transform.position;
                m_FrozenSteps = 0;
            }
            else
            {
                m_FrozenSteps++;
                // 결정적 추론은 같은 관측에 같은 행동만 내므로 한번 멈추면 영영 멈춘다.
                // 60스텝 동안 제자리면 잠깐 학습 때처럼 확률적으로 행동을 골라 빠져나온다 (추론 전용).
                if (m_StochasticBurst == 0 && m_FrozenSteps % 60 == 0 && !Academy.Instance.IsCommunicatorOn)
                    SetStochasticBurst(80);
            }
            if (m_StochasticBurst > 0 && --m_StochasticBurst == 0)
                SetStochasticBurst(0);
            int sinceProgress = m_ChainSteps - m_LastProgressStep;
            if (m_StochasticBurst == 0 && sinceProgress >= 240 && sinceProgress % 160 == 80)
                SetStochasticBurst(80);
        }

        int NearestBox(Vector2 point, float range)
        {
            int best = -1;
            for (int i = 0; i < m_Pushables.Length; i++)
            {
                if (m_Pushables[i] == null)
                    continue;
                float d = Vector2.Distance(m_PushableBodies[i].position, point);
                if (d < range)
                {
                    range = d;
                    best = i;
                }
            }
            return best;
        }

        // area 안에 살아 있는 적의 수
        int EnemiesIn(Rect area)
        {
            ScanEnemies();
            int alive = 0;
            for (int i = 0; i < m_Enemies.Length; i++)
            {
                if (IsAlive(i) && area.Contains((Vector2)m_Enemies[i].transform.position))
                    alive++;
            }
            return alive;
        }

        bool ObjectiveMet(EllenObjective o)
        {
            if (o.kind == 3)
            {
                // 적이 아직 안 나온 첫 순간에 충족된 것으로 치지 않게, 한 번이라도 본 뒤에만 인정
                int index = System.Array.IndexOf(S.objectives, o);
                int alive = EnemiesIn(o.area);
                if (alive > 0)
                    m_ObjectiveSeen[index] = true;
                return alive == 0 && m_ObjectiveSeen[index];
            }
            if (o.kind == 1)
            {
                for (int i = 0; i < m_Pushables.Length; i++)
                {
                    if (m_Pushables[i] != null && o.area.Contains(m_PushableBodies[i].position))
                        return true;
                }
                return false;
            }
            if (o.kind == 2)
            {
                foreach (MovingPlatform platform in m_Platforms)
                {
                    if (o.area.Contains((Vector2)platform.transform.position))
                        return true;
                }
                return false;
            }
            bool solid = Physics2D.OverlapPoint(o.probe, m_SolidFilter, m_Overlap) > 0;
            return solid == o.wantSolid;
        }

        // 아직 끝나지 않은 조건 중 가장 먼저 해야 할 것 (-1 = 없음)
        int CurrentObjective()
        {
            int best = -1;
            for (int i = 0; i < S.objectives.Length; i++)
            {
                if (m_ObjectiveDone[i] || S.objectives[i].waypoint < 0)
                    continue;
                if (best < 0 || S.objectives[i].waypoint < S.objectives[best].waypoint)
                    best = i;
            }
            return best;
        }

        bool ObjectiveBlocks(int waypoint)
        {
            for (int i = 0; i < S.objectives.Length; i++)
            {
                if (!m_ObjectiveDone[i] && S.objectives[i].waypoint == waypoint)
                    return true;
            }
            return false;
        }

        bool AtGoal()
        {
            if (m_Waypoint < S.waypoints.Length)
                return false;
            Vector2 toGoal = S.goal - (Vector2)transform.position;
            return Mathf.Abs(toGoal.x) < S.goalRadius && Mathf.Abs(toGoal.y) < S.goalHalfHeight;
        }

        // 연결 실행: 에피소드를 리셋하지 않고, 결과만 로그로 남긴다.
        void ChainStep()
        {
            if (m_ChainDone)
                return;     // 목표에 닿은 뒤에도 씬 전환이 일어날 때까지 계속 조작한다
            m_ChainSteps++;

            float distance = RemainingDistance();
            if (distance < m_BestDistance - 0.25f)
            {
                m_BestDistance = distance;
                m_LastProgressStep = m_ChainSteps;
            }

            if (AtGoal())
            {
                m_ChainDone = true;
                // Only report the observation. The test owns item and retention rules.
                EllenRun.Reached(S, m_Character, m_Inventory);
                if (EllenRun.Active && !S.exitsScene && !S.isFinal) m_PendingStageSwitch = true;
            }
            else if (transform.position.y < S.killY) EllenRun.End($"fell {S.label} wp={m_Waypoint}");
            else if (m_ChainSteps - m_LastProgressStep > S.stallSteps * 2)
                EllenRun.End($"stalled {S.label} wp={m_Waypoint} pos={transform.position}");
        }
    }
}
#endif
