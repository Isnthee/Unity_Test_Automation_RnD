#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace EllenQA
{
    public partial class OriginalSceneTests
    {
        // No policy is attached. The game-side driver reports each check to NUnit.
        static IEnumerator Gameplay(string id)
        {
            Action<bool, string> check = (ok, reason) => Assert.IsTrue(ok, reason);
            yield return (IEnumerator)Kit("GameplayReplay").GetMethod("Exercise")
                .Invoke(null, new object[] { id, check });
        }

        [UnityTest, Category("OriginalGameplay")]
        public IEnumerator TimedProtection() => Gameplay("PM-07");

        [UnityTest, Category("OriginalGameplay")]
        public IEnumerator HealOnContact() => Gameplay("PM-08");

        [UnityTest, Category("OriginalGameplay")]
        public IEnumerator FullHealthPickup() => Gameplay("PM-09");

        [UnityTest, Category("OriginalGameplay")]
        public IEnumerator UseNewWeapons() => Gameplay("PM-10");

        [UnityTest, Category("OriginalGameplay")]
        public IEnumerator AcidRecovery() => Gameplay("PM-11");

        [UnityTest, Category("OriginalGameplay")]
        public IEnumerator EnemyDeath() => Gameplay("PM-12");

        [UnityTest, Category("OriginalGameplay")]
        public IEnumerator LockedDoorInput() => Gameplay("PM-13");

        [UnityTest, Category("OriginalGameplay")]
        public IEnumerator ManualSwitch() => Gameplay("PM-14");

        [UnityTest, Category("OriginalZone4Input")]
        public IEnumerator ProtectedAcidFall() => Gameplay("PM-15");

        [UnityTest, Category("OriginalZone4Input")]
        public IEnumerator ResetAndBoardPlatforms() => Gameplay("PM-16");

        [UnityTest, Category("OriginalZone4Input")]
        public IEnumerator LeaveAndReboardPad() => Gameplay("PM-17");

        [UnityTest, Category("OriginalRetry")]
        public IEnumerator RetryAfterBridgeFall()
        {
            Action<bool,string> check = (ok, reason) => Assert.IsTrue(ok, reason);
            yield return (IEnumerator)Kit("GameplayReplay").GetMethod("RetryCrossing")
                .Invoke(null, new object[] { check });
        }
    }
}
#endif
