#if UNITY_EDITOR
using UnityEngine;

namespace Gamekit2D
{
    public sealed partial class EllenAgent
    {
        string m_LastGuide;
        int m_LandingFrames, m_LeapFrames, m_RecoverSteps;

        void ResetGuide()
        {
            m_LastGuide = null;
            m_LandingFrames = m_LeapFrames = m_RecoverSteps = 0;
        }

        // E2E only. All corrections are submitted through the same virtual keyboard.
        // The raw action, outgoing keys and guide name remain in the trace.
        string GuideTravel(ref float x, ref bool jump, ref bool drop, ref bool crouch, ref bool attack, ref bool gun)
        {
            Vector2 pos = transform.position;
            // A contact hit after crossing the gap can send Ellen back towards
            // the pit. Steer back on landing, without bypassing combat or damage.
            if (S.label == "Zone3d" && m_Waypoint == 3 && pos.x > 37 && pos.x < 40.6f &&
                pos.y > 13.4f && pos.y < 15.4f && m_Character.damageable.CurrentHealth < 5 &&
                m_Character.GetMoveVector().x > 0f)
            {
                x = -1;
                jump = true;
                attack = drop = false;
                return "RecoverFooting";
            }
            if (S.label == "Zone4a" && m_Waypoint >= 4 && pos.x < -22f && pos.x > -38.6f && pos.y > 0.3f)
            {
                int i = NearestBox(S.objectives[1].focus, 6.5f);
                if (i >= 0)
                {
                    var box = m_PushableBodies[i].position;
                    // Do not begin the crossing until the policy has brought Ellen to
                    // the ledge. A box left in the pool after a death can be reused.
                    if (box.x < -25f && box.x > -33.5f && m_LeapFrames < 90)
                    {
                        drop = crouch = attack = gun = false;
                        jump = false;
                        x = -1;
                        // After a death the box can already be floating. Land on
                        // the approach before committing to the next drop.
                        if (m_Waypoint == 4 && pos.x <= S.waypoints[4].x + .35f)
                        {
                            x = pos.x < S.waypoints[4].x - .35f ? 1 : 0;
                            return "SettleOnLedge";
                        }
                        if (box.y > 2.3f && box.x > -30.45f)
                            return "PushToPool";
                        if (m_LeapFrames > 0)
                        {
                            jump = ++m_LeapFrames <= 32;
                            return "JumpToBank";
                        }
                        bool onBox = false;
                        if (m_Controller.IsGrounded)
                            foreach (var c in m_Controller.GroundColliders)
                                if (c && c.GetComponentInParent<Pushable>() == m_Pushables[i]) onBox = true;
                        if (!onBox)
                        {
                            m_LandingFrames = 0;
                            float dx = box.x - pos.x;
                            x = Mathf.Abs(dx) < .16f ? 0 : Mathf.Sign(dx);
                            return "LandOnBox";
                        }
                        if (++m_LandingFrames <= 8)
                        {
                            x = 0;
                            return "Balance";
                        }
                        if (pos.x > box.x - .55f) return "RunUp";
                        jump = true;
                        m_LeapFrames = 1;
                        return "JumpToBank";
                    }
                }
            }
            // Preserve model steering and jumps at the two push puzzles. Avoid
            // combining a push with ducking, drop-through or weapon use.
            if ((S.label == "Zone4b" || S.label == "Zone4e") &&
                (attack || gun || drop || crouch) && NearestBox(pos, 2.4f) >= 0)
            {
                drop = crouch = attack = gun = false;
                return "PushOnly";
            }
            // In the lower corridor a low-health policy sometimes keeps crouching
            // outside melee range. Try a short approach, then hand back control.
            if (S.label == "Zone4e" && m_Waypoint == 2 && S.enemyGateArea.Contains(pos))
            {
                int stalled = m_ChainSteps - m_LastProgressStep;
                if (stalled >= 140 && (stalled - 140) % 200 == 0) m_RecoverSteps = 85;
                if (m_RecoverSteps > 0)
                {
                    --m_RecoverSteps;
                    ScanEnemies();
                    float distance = float.PositiveInfinity;
                    for (int i = 0; i < m_Enemies.Length; i++)
                    {
                        if (!IsAlive(i)) continue;
                        Vector2 foe = m_Enemies[i].transform.position;
                        if (!S.enemyGateArea.Contains(foe)) continue;
                        if (Mathf.Abs(foe.x - pos.x) < Mathf.Abs(distance)) distance = foe.x - pos.x;
                    }
                    if (!float.IsInfinity(distance))
                    {
                        x = Mathf.Sign(distance);
                        drop = crouch = jump = gun = false;
                        attack = Mathf.Abs(distance) < 4f;
                        return "ApproachEnemy";
                    }
                }
            }
            return null;
        }
    }
}
#endif
