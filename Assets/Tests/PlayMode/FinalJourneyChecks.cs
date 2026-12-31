using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace EllenQA
{
    // One NUnit run, eight linked observations. No keyboard, reset,
    // inventory or scene calls. The E2E assertions keep their own outcome.
    internal sealed class FinalJourneyChecks : IDisposable
    {
        [Serializable]
        sealed class Observation
        {
            public string caseId, keyPath = "", error = "";
            public string[] required, facts, optional;
        }

        // The number of completed stages at which a provisional failure
        // screenshot is useful. Results are always read again at the end.
        static readonly Dictionary<string,int> Ends = new Dictionary<string,int> {
            {"PM-01",1},{"PM-02",16},{"PM-06",17},
            {"AI-01",4},{"AI-02",5},{"AI-03",6},
            {"AI-06",13},{"AI-07",14}
        };
        static bool Early(string id) => id.StartsWith("PM-",StringComparison.Ordinal) || id=="AI-01";
        static bool Late(string id) => !Early(id) || id=="PM-02";

        readonly FinalEarlyObserver early;
        readonly IDisposable late;
        readonly Action pollLate;
        readonly Func<string,string[]> facts, required, optional;
        readonly Func<string,string> error;
        readonly HashSet<string> saved = new HashSet<string>();
        string earlyProblem, lateProblem;
        int completed;

        public FinalJourneyChecks(InventoryProbe probe, FinalMusicProbe music)
        {
            try { early = new FinalEarlyObserver(probe,music); }
            catch (Exception e) { earlyProblem = Problem(e); }
            try
            {
                // Game components live in Assembly-CSharp, outside this test asmdef.
                var t = Type.GetType("Gamekit2D.FinalStageObserver, Assembly-CSharp",true);
                late = (IDisposable)Activator.CreateInstance(t);
                T Bind<T>(string name) where T:Delegate =>
                    (T)t.GetMethod(name).CreateDelegate(typeof(T),late);
                pollLate = Bind<Action>("Poll");
                facts = Bind<Func<string,string[]>>("Facts");
                required = Bind<Func<string,string[]>>("Required");
                optional = Bind<Func<string,string[]>>("Optional");
                error = Bind<Func<string,string>>("Error");
            }
            catch (Exception e) { lateProblem = Problem(e); }
        }

        static string Problem(Exception e)
        {
            Debug.LogWarning("FINAL_OBSERVER " + e);
            return "SETUP " + e.GetBaseException().GetType().Name;
        }

        public void Poll(int stages)
        {
            FailureCapture.SampleHiddenPlayer();
            if (earlyProblem==null) try { early.Poll(); } catch (Exception e) { earlyProblem=Problem(e); }
            if (lateProblem==null) try { pollLate(); } catch (Exception e) { lateProblem=Problem(e); }
            if (stages<=completed) return;
            foreach (var pair in Ends)
                if (pair.Value>completed && pair.Value<=stages) Capture(Read(pair.Key));
            completed=stages;
        }

        public IEnumerator ObserveStopped()
        {
            if (earlyProblem==null) yield return early.ObserveStopped();
        }

        Observation Read(string id)
        {
            var row = new Observation { caseId=id };
            var got = new List<string>();
            var need = new List<string>();
            var conditions = new List<string>();
            try
            {
                if (Early(id))
                {
                    row.error = earlyProblem ?? early.Error(id) ?? "";
                    if (earlyProblem==null)
                    {
                        got.AddRange(early.Facts(id));
                        need.AddRange(early.Required(id));
                        conditions.AddRange(early.Optional(id));
                    }
                }
                if (Late(id))
                {
                    row.error += lateProblem ?? error(id) ?? "";
                    if (lateProblem==null)
                    {
                        got.AddRange(facts(id));
                        need.AddRange(required(id));
                        conditions.AddRange(optional(id));
                    }
                }
            }
            catch (Exception e) { row.error=Problem(e); }
            if (need.Count==0) { need.Add("observerReady"); row.error="SETUP no observer"; }
            row.facts=got.Distinct().ToArray();
            row.required=need.Distinct().ToArray();
            row.optional=conditions.Distinct().ToArray();
            return row;
        }

        void Capture(Observation row)
        {
            bool MissingAfter(string first, string next) =>
                row.facts.Contains(first) && row.required.Contains(next) && !row.facts.Contains(next);
            bool failed = row.error.StartsWith("INVENTORY_LOST ",StringComparison.Ordinal) ||
                (row.error.Length==0 &&
                (MissingAfter("switchEvent","opened") ||
                 (!row.optional.Except(row.facts).Any() && row.required.Except(row.facts).Any())));
            if (failed && saved.Add(row.caseId))
                FailureCapture.Checkpoint(row.caseId);
        }

        public void Report()
        {
            foreach (var id in Ends.Keys)
            {
                var row=Read(id);
                Capture(row);
                Debug.Log("FINAL_CHECK "+JsonUtility.ToJson(row));
            }
        }

        public void Dispose()
        {
            try { early?.Dispose(); } finally { late?.Dispose(); }
        }
    }
}
