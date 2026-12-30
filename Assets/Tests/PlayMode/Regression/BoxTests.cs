#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace EllenQA
{
    public sealed class BoxTests
    {
        static Type Replay => Type.GetType("Gamekit2D.BoxReplay, Assembly-CSharp", true);
        static bool Read(string name) => (bool)Replay.GetProperty(name).GetValue(null);

        [UnityTearDown]
        public IEnumerator Close()
        {
            FailureCapture.Freeze();
            Replay.GetMethod("End").Invoke(null, null);
            yield return null;
        }

        [UnityTest, Category("BoxReplay")]
        public IEnumerator Zone4e_ReleaseMoveAndJump()
        {
            Replay.GetMethod("Begin").Invoke(null, null);
            var blocked = new List<string>();
            bool controls = true;
            bool reengaged = false;
            foreach (var scenario in new[] { "Push", "Crouch", "Away", "GunFirst", "PushFirst", "Contact", "Reengage" })
            {
                yield return (IEnumerator)Replay.GetMethod("Run").Invoke(null, new object[] { scenario });
                bool control = scenario == "Push" || scenario == "Crouch" || scenario == "Away";
                bool valid = Read("Eligible"), moved = Read("Moved"), jumped = Read("Jumped");
                if (control) controls &= valid && moved && jumped;
                string outcome = !control && controls && Read("AirLoop") ? "AIR_LOOP" : !valid ? "UNMET" : control ? (moved && jumped ? "CONTROL_OK" : "CONTROL_FAILED") :
                    !controls ? "UNMET" : !moved && !jumped ? "BLOCKED" : moved && jumped ? "RECOVERED" : "PARTIAL";
                if (scenario == "Reengage")
                {
                    reengaged = valid && controls;
                    Debug.Log($"ELLEN_QA BOX_RELEASE eligible={reengaged} statesCleared={Read("StatesReleased")}");
                    if (reengaged && !Read("StatesReleased")) blocked.Add("Reengage=STATES_HELD");
                }
                if (outcome == "AIR_LOOP" || outcome == "BLOCKED" || outcome == "PARTIAL") blocked.Add(scenario + "=" + outcome);
                Debug.Log($"ELLEN_QA BOX_RESULT scenario={scenario} moved={moved} jumped={jumped} status={outcome}");
            }
            Assert.IsTrue(controls, "SETUP control group invalid");
            Assert.IsTrue(reengaged, "RUN_FAIL NOT_REACHED Reengage overlap");
            Assert.IsEmpty(blocked, "BOX_RESPONSE " + string.Join(",", blocked));
        }
    }
}
#endif
