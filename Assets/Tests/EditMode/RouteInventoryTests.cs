using System;
using System.Linq;
using NUnit.Framework;

namespace EllenQA
{
    public class RouteInventoryTests
    {
        internal static string[] Journey(bool early)
        {
            // Independent traces. Item order deliberately differs from the spec.
            string[] labels = "Zone1 Zone2 Zone3a Zone3b Zone3c Zone3d Zone2b Zone4a Zone4b Zone4c Zone4d Zone4e Zone4f Zone4g Zone4h Zone2c".Split(' ');
            return labels.Select((s,i) => $"{s}|{s.Substring(0,5)}|5|" +
                string.Join(",", new[] {
                    i >= (early ? 1 : 6) ? "Key1" : null,
                    i >= 5 ? "Key2" : null, i >= 13 ? "Key3" : null,
                    i >= 3 ? "Gun" : null, i >= 3 ? "Staff" : null
                }.Where(k => k != null))).ToArray();
        }

        static RouteInventory Evaluate(string[] entries)
        {
            var ledger = new RouteInventory(RouteSpec.Load());
            foreach (var entry in entries) ledger.Reach(entry);
            return ledger;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Key1_FirstOrReturnVisit_IsValid(bool early)
        {
            var result = Evaluate(Journey(early));
            Assert.IsNull(result.Failure);
            Assert.AreEqual(16, result.Completed);
        }

        [Test]
        public void Key1_LostAndReacquired_FirstFailureSurvives()
        {
            var entries = Journey(true);
            entries[2] = "Zone3a|Zone3|5|";
            StringAssert.StartsWith("INVENTORY_LOST Key1 at=Zone3a", Evaluate(entries).Failure);
        }

        [Test]
        public void Key1_NeverAcquired_IsMissingAtSecondExit()
        {
            var entries = Journey(false).Select(s => s.Replace("Key1,", "")).ToArray();
            StringAssert.StartsWith("ITEM_MISSING Key1 at=Zone2b", Evaluate(entries).Failure);
        }

        [Test]
        public void Key1_LostBetweenCheckpoints_CannotBeHidden()
        {
            var result = new RouteInventory(RouteSpec.Load());
            result.Observe("Zone2.pickup", "Key1");
            result.Observe("Zone3.restored", "");
            result.Observe("Zone3.later", "Key1");
            StringAssert.StartsWith("INVENTORY_LOST Key1 at=Zone3.restored", result.Failure);
        }

        [TestCase("Staff")]
        [TestCase("Gun")]
        [TestCase("Key1")]
        [TestCase("Key2")]
        [TestCase("Key3")]
        public void FinalStage_EachTrackedItemIsRequired(string key)
        {
            var entries = Journey(false);
            entries[15] = entries[15].Replace(key, "");
            StringAssert.StartsWith("INVENTORY_LOST " + key + " at=Zone2c", Evaluate(entries).Failure);
        }

        [Test]
        public void Baseline_HasNoImplicitAssistance()
        {
            var options = Type.GetType("Gamekit2D.RunOptions, Assembly-CSharp", true);
            var value = Activator.CreateInstance(options, new object[] { Array.Empty<string>() });
            foreach (string name in new[] {"Assisted", "ShotAssist", "StochasticRecovery", "RepeatActions", "FixedTime", "FirstKey", "RouteAssist"})
                Assert.IsFalse((bool)options.GetField(name).GetValue(value), name);
            var args = new[] { "-ellenAssisted", "-ellenRepeatActions" };
            var assisted = Activator.CreateInstance(options, new object[] { args });
            Assert.IsFalse((bool)options.GetField("RouteAssist").GetValue(assisted));
            var guided = Activator.CreateInstance(options,
                new object[] { new[] { "-ellenAssisted", "-ellenRepeatActions", "-ellenRouteAssist" } });
            Assert.IsTrue((bool)options.GetField("RouteAssist").GetValue(guided));
        }
    }
}
