#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Gamekit2D
{
    public sealed partial class EllenAgent
    {
        // Read the same destinations that PlayerCharacter.Respawn uses. Neither
        // the destination nor the player's health, inventory or position is set here.
        const BindingFlags PlayerFields = BindingFlags.NonPublic | BindingFlags.Instance;
        static readonly FieldInfo LastCheckpoint = typeof(PlayerCharacter).GetField("m_LastCheckpoint", PlayerFields);
        static readonly FieldInfo StartingPosition = typeof(PlayerCharacter).GetField("m_StartingPosition", PlayerFields);
        readonly Dictionary<int, bool[]> m_SeenInStage = new Dictionary<int, bool[]>();

        int m_SceneEntryStage, m_CurrentStage, m_CheckpointStage, m_CheckpointWaypoint;
        Checkpoint m_Checkpoint;
        bool m_WaitingForRespawn, m_SawControlRelease, m_LogResumeInput;
        int m_ReturnStage, m_ReturnWaypoint;
        Vector2 m_ReturnPosition;
        string m_ReturnReason;

        void ObserveCheckpoint()
        {
            var current = (Checkpoint)LastCheckpoint.GetValue(m_Character);
            if (current == m_Checkpoint) return;
            m_Checkpoint = current;
            if (!current) return;
            m_CheckpointStage = m_CurrentStage;
            m_CheckpointWaypoint = m_Waypoint;
            Debug.Log($"ELLEN_QA CHECKPOINT stage={S.label} wp={m_Waypoint} pos={current.transform.position}");
        }

        internal bool WaitForRespawn(string reason)
        {
            // Acid can hit again before the fade completes. A lethal hit during
            // that interval changes the destination, not the number of retries.
            bool first = !m_WaitingForRespawn;
            if (!first && (reason != "dead" || m_ReturnReason == "dead")) return false;
            ObserveCheckpoint();
            bool checkpoint = reason != "dead" && m_Checkpoint;
            m_ReturnStage = checkpoint ? m_CheckpointStage : m_SceneEntryStage;
            m_ReturnWaypoint = checkpoint ? m_CheckpointWaypoint : 0;
            m_ReturnPosition = checkpoint ? (Vector2)m_Checkpoint.transform.position : (Vector2)StartingPosition.GetValue(m_Character);
            m_ReturnReason = reason;
            m_WaitingForRespawn = true;
            m_SawControlRelease = (!first && m_SawControlRelease) || !PlayerInput.Instance.HaveControl;
            m_PendingStageSwitch = false;
            string evt = first ? "RESPAWNING" : "RESPAWN_CHANGE";
            Debug.Log($"ELLEN_QA {evt} reason={reason} stage={S.label} target={EllenStage.Route[m_ReturnStage].label} wp={m_ReturnWaypoint} expected={m_ReturnPosition}");
            return first;
        }

        void TryResume()
        {
            var input = PlayerInput.Instance;
            if (!input) return;
            if (!input.HaveControl) { m_SawControlRelease = true; return; }
            if (!m_SawControlRelease || ScreenFader.IsFading || m_Character.damageable.CurrentHealth <= 0) return;

            // Rebuild inference outside the damage callback, just as on a stage
            // change. This clears stale action buffers and observation dimensions.
            enabled = false;
            EllenRun.ResumeAt(m_ReturnStage);
            SelectStage();
            m_ChainDone = false;
            enabled = true;
            m_Waypoint = m_ReturnWaypoint;
            m_BestDistance = RemainingDistance();
            m_Dir = Target(m_Waypoint).x >= transform.position.x ? 1f : -1f;
            m_Facing = m_Character.GetFacing();
            m_FrozenPos = transform.position;
            m_HazardScanCountdown = m_EnemyScanCountdown = 0;
            for (int i = 0; i < S.objectives.Length; ++i)
                m_ObjectiveDone[i] = ObjectiveMet(S.objectives[i]);

            m_WaitingForRespawn = false;
            m_LogResumeInput = true;
            RequestDecision();
            Debug.Log($"ELLEN_QA RESUME reason={m_ReturnReason} stage={S.label} wp={m_Waypoint} expected={m_ReturnPosition} actual={transform.position} hp={m_Character.damageable.CurrentHealth} control={input.HaveControl} model={S.behaviorName}");
        }

        void RecordResumeInput(int move, int jump, int weapon)
        {
            m_LogResumeInput = false;
            EllenRun.RecordResumedAction();
            Debug.Log($"ELLEN_QA RESUMED_INPUT stage={S.label} action={EllenRun.Actions} raw={move},{jump},{weapon} pos={transform.position}");
        }
    }
}
#endif
