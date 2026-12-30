#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace EllenQA
{
    public partial class OriginalSceneTests
    {
        [UnityTest, Category("OriginalFrame")] public IEnumerator FixedSequence() => Replay("Frame");
        [UnityTest, Category("OriginalForce")] public IEnumerator NonlethalCheckpoint() => Replay("Force");
        [UnityTest, Category("OriginalDeath")] public IEnumerator LethalStart() => Replay("Death");
        [UnityTest, Category("OriginalGapEarly")] public IEnumerator GapEarly() => Replay("GapEarly");
        [UnityTest, Category("OriginalGapLate")] public IEnumerator GapLate() => Replay("GapLate");
        [UnityTest, Category("OriginalExitRun")] public IEnumerator ExitRun() => Replay("ExitRun");
        [UnityTest, Category("OriginalExitPulse")] public IEnumerator ExitPulse() => Replay("ExitPulse");

        static IEnumerator Replay(string mode)
        {
            var test = Kit(mode.StartsWith("Gap") || mode.StartsWith("Exit") ? "DiagnosticReplay" : "RecoveryReplay");
            yield return (IEnumerator)test.GetMethod("Exercise").Invoke(null, new object[] { mode });
            var failure = (string)test.GetProperty("Failure").GetValue(null);
            Assert.IsNull(failure, failure);
        }
    }
}
#endif
