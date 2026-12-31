using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace UnityQA
{
    public class Preset
    {
        public string Suite, Title, Description, Count, Extra, CaseId;
        public bool Model, Play;
        public bool Audio { get { return Suite == "Music"; } }

        Preset(string suite, string title, string count, string description, bool model=false, string extra="", string id="")
        {
            Suite = suite; Title = title; Count = count; Description = description;
            Play = suite != "Unit" && suite != "EditMode"; Model = model;
            Extra = extra; CaseId = id;
        }

        public override string ToString() { return Title; }

        public static readonly string[] Speeds = { "0.5", "1", "2", "4", "Max" };
        public static string SpeedLabel(string value) { return value == "Max" ? "최대" : value + "배"; }

        public bool LegacyJourney { get { return Extra == " -LegacyJourney"; } }
        public string JourneyExportOption
        {
            get
            {
                if (LegacyJourney) return " -JourneyModel Legacy";
                return Suite=="Journey" || Suite=="All" ? " -JourneyModel Final" : "";
            }
        }
        public string JourneyProgress(string zone, int reached, bool waiting, int resumed)
        {
            string progress = zone + (LegacyJourney && waiting ? " 복귀 대기 중" : " 진행 중");
            return progress + "  ·  " + reached + "/16구간 완료"
                + (LegacyJourney ? Report.ResumeNote(resumed) : "  ·  복귀 및 조작 재개 횟수는 종료 후 표시");
        }
        public string Options(bool show, bool assist, bool monitor, int speedIndex = 1, bool route = true)
        {
            return "-Suite " + Suite + Extra
                + (Model && assist ? " -Profile Assisted -RepeatActions -ShotAssist -StochasticRecovery" : "")
                + (LegacyJourney && assist && route ? " -RouteAssist" : "")
                + (Model ? " -Speed " + Speeds[speedIndex] : "")
                + (Audio && monitor ? " -MonitorMusic" : "")
                + (Play && show ? " -ShowGame" : "");
        }

        static Preset Stage(string stage, string id, string title, string desc)
        {
            return new Preset("AIStage", title, id, desc, id!="AI-04" && id!="AI-05", " -Stage " + stage, id);
        }

        public static readonly Preset[][] Groups = {
            new[] {
                new Preset("Journey", "메인 시나리오  ·  best-9034.pt", "9건", "메인 시나리오 1건과 연동 기능 8건을 한 판에서 확인. 1배속, 배경음악 켬, 조작 보조 없음"),
                new Preset("Journey", "이전 모델  ·  구간별 ONNX", "16구간", "이전 모델 비교용   ·   배속 및 조작 보조 선택 가능", true, " -LegacyJourney")
            },
            new[] {new Preset("All", "전체 테스트", "57건", "단위·기능·환경 검증 44건, 독립 기능 4건, 메인 시나리오 연동 9건. 메인 시나리오는 best-9034.pt로 1배속, 배경음악 켬, 조작 보조 없이 1회 실행")},
            new[] {new Preset("Conditions", "독립 기능 테스트", "4건", "Unity PlayMode에서 가상 키보드로 열쇠 유지 경로 2종, 재방문 시 열쇠 획득, 이동 발판 탑승, 추락 후 재시도를 각각 확인. 1배속, 총 5회 실행")},
            new[] {new Preset("Unit", "단위 테스트", "8건", "인벤토리와 피해·회복 로직을 EditMode에서 확인합니다. 게임 화면은 열리지 않습니다.")},
            new[] {
                new Preset("Gameplay", "피격 · 회복 · 무기 · 복귀 · 문과 스위치", "8건", "가상 키보드로 캐릭터를 조작해 게임 내 반응을 확인합니다."),
                new Preset("Zone4Input", "Zone 4  ·  추락 후 복귀와 이동 발판", "3건", "피격 직후 추락, 이동 발판 초기화, 압력판 재탑승을 확인합니다."),
                new Preset("Door", "보스방 입장 조건", "4건", "열쇠 3개를 모두 보유한 경우와 하나씩 없는 경우를 비교합니다."),
                new Preset("Respawn", "강제 복귀와 사망 후 부활", "2건", "체크포인트 복귀와 사망 후 부활 위치, 체력을 확인합니다."),
                new Preset("Box", "상자를 다시 밀 때 조작 불능 재현", "1건 · 3회", "공격과 웅크리기 입력 후 다시 상자를 밀 때 이동과 점프가 가능한지 확인합니다.")
            },
            new[] {
                new Preset("Smoke", "Zone 1 → Zone 2  ·  첫 지역 이동", "PM-01", "Zone 1에서 우측 입력과 이동, HP 5로 Zone 1 완료 후 Zone 2 진입 여부 확인", true),
                new Preset("Music", "Zone 1 → Zone 2  ·  배경 음악", "PM-06", "지역 전환 시 배경 음악 재생 신호를 확인합니다.", true),
                new Preset("Key1", "Zone 2  ·  첫 방문에 획득한 열쇠 유지", "PM-03", "첫 방문 획득 경로만 확인. 두 경로를 함께 검증하려면 독립 기능 테스트 선택", false," -KeyPath First"),
                new Preset("Key1", "Zone 2  ·  재방문에 획득한 열쇠 유지", "PM-03", "재방문 획득 경로만 확인. 두 경로를 함께 검증하려면 독립 기능 테스트 선택", false," -KeyPath Return"),
                Stage("Zone2b","AI-04","Zone 2  ·  재방문 시 열쇠 획득","이미 보유한 열쇠를 유지한 채 놓친 열쇠를 습득하는지 확인합니다."),
                Stage("Zone3b","AI-01","Zone 3  ·  지팡이와 총 획득","발판 이동 후 무기 2종의 획득 여부를 확인합니다."),
                Stage("Zone3c","AI-02","Zone 3  ·  기둥 파괴 후 통과","기둥 파괴 후 통로를 실제로 지나가는지 확인합니다."),
                Stage("Zone3d","AI-03","Zone 3  ·  몬스터 처치 및 열쇠 획득","몬스터 처치와 열쇠 획득을 각각 확인합니다."),
                Stage("Zone4b","AI-05","Zone 4  ·  상자와 압력판, 이동 발판","상자로 압력판을 누르고 발판 탑승 후 모든 키를 놓아도 캐릭터가 발판과 함께 이동하는지 확인"),
                Stage("Zone4f","AI-06","Zone 4  ·  사격으로 문 열기","스위치 적중과 문 통과를 확인합니다."),
                Stage("Zone4g","AI-07","Zone 4  ·  마지막 열쇠 획득","다리 스위치 작동 후 열쇠 3개를 모두 보유하는지 확인합니다."),
                new Preset("Retry","Zone 4  ·  추락 후 상자를 이용해 재시도","AI-08","가상 키보드로 상자를 밀고 추락 후 복귀해 같은 상자로 건널 수 있는지 확인"),
                Stage("Zone4h","PM-02","Zone 4 → Zone 2  ·  마지막 지역 이동","Zone 2 복귀 후 보유 아이템과 진행 상태를 확인합니다.")
            },
            new[] {new Preset("Zone4","Zone 4 추가 검증","4건","가상 키보드로 피격 직후 추락, 이동 발판 초기화와 재탑승, 상자 이동 후 재시도 확인")},
            new[] {new Preset("EditMode","테스트 환경 및 코드","26건","테스트 환경과 자동화 코드 검증 18건에 단위 테스트 8건을 포함합니다. 게임 화면은 열리지 않습니다.")}
        };
    }

    // A single Unity result can cover several TCs. The legacy reports count Unity attempts only.
    public class Report
    {
        public string suite, verdict, playbackSpeed, journeyModel, conditionInput;
        public bool routeAssist;
        public string[] plannedIds;
        public Part[] runs;
        // Split suites store the final per-TC outcome at batch level. PM-03 and
        // TC-BOX-001 each have multiple attempts but only one status.
        public Dictionary<string,string> caseStatuses;
        static readonly string[] ConditionIds = {"PM-03","AI-04","AI-05","AI-08"};
        static readonly string[] JourneyIds = {"E2E-01","PM-01","PM-02","PM-06","AI-01","AI-02","AI-03","AI-06","AI-07"};
        public class Part
        {
            public string report, keyPath;
            public int? passed, failed, recoveries, resumed;
            public Dictionary<string,string> caseStatuses;
        }
        public class Detail { public Item[] cases; public string routeResult; public int stages; }
        public class Item { public string caseId, message, result; }
        const string FinalModel = "best-9034.pt";
        // Inspect this batch only. A repeated TC (e.g. Box1..3) has one directory per attempt.
        public static string[] FailureFolders(string batch)
        {
            if (String.IsNullOrEmpty(batch)) return new string[0];
            try
            {
                var root = new DirectoryInfo(Path.Combine(batch, "Failures"));
                if (!root.Exists || (root.Attributes & FileAttributes.ReparsePoint) != 0) return new string[0];
                return root.EnumerateDirectories()
                    .Where(tc => (tc.Attributes & FileAttributes.ReparsePoint) == 0)
                    .SelectMany(tc => tc.EnumerateDirectories())
                    .Where(job => (job.Attributes & FileAttributes.ReparsePoint) == 0)
                    .Select(job => job.FullName)
                    .Where(path => File.Exists(Path.Combine(path,"error.log"))
                        || File.Exists(Path.Combine(path,"failure.png")) || File.Exists(Path.Combine(path,"before.png")))
                    .OrderBy(path => path,StringComparer.OrdinalIgnoreCase).ToArray();
            }
            catch (IOException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
        }
        public static string[] AllCaseIds(string catalogPath)
        {
            var catalog = Read<Dictionary<string,string>>(catalogPath);
            if (catalog == null || !catalog.ContainsKey("E2E-01")) return null;
            return catalog.Keys.Where(id => !id.StartsWith("DG-", StringComparison.OrdinalIgnoreCase)).ToArray();
        }
        public bool Matches(Preset p, string[] allCaseIds)
        {
            if (suite != p.Suite || !Finished || runs == null) return false;
            if (suite=="Conditions" && !SameIds(plannedIds,ConditionIds)) return false;
            if (caseStatuses!=null && CanExport && (suite=="Conditions" || suite=="Journey" || suite=="All"))
            {
                if (!SameIds(plannedIds,caseStatuses.Keys.ToArray())) return false;
                if (suite!="Conditions")
                {
                    var shared=SharedJourney;
                    if (shared==null || !SameIds(shared.caseStatuses.Keys.ToArray(),JourneyIds)
                        || JourneyIds.Any(id=>!caseStatuses.ContainsKey(id) || shared.caseStatuses[id]!=caseStatuses[id]))
                        return false;
                    if (suite=="Journey" && !SameIds(plannedIds,JourneyIds)) return false;
                }
            }
            if (p.Suite == "All")
            {
                // Compare the full, unique TC set. Older batches can have the same name or size.
                return journeyModel == FinalModel && SameIds(plannedIds,allCaseIds);
            }
            // The legacy runner omits journeyModel. Unknown model names are not legacy results.
            if (p.Suite == "Journey") return p.LegacyJourney ? String.IsNullOrEmpty(journeyModel) : journeyModel == FinalModel;
            if (p.Suite == "AIStage") return plannedIds != null && plannedIds.Contains(p.CaseId);
            if (p.Suite == "Key1") return runs.Length == 1 && !String.IsNullOrEmpty(runs[0].keyPath)
                && p.Extra.EndsWith(" " + runs[0].keyPath, StringComparison.OrdinalIgnoreCase);
            return true;
        }
        static bool SameIds(string[] actual,string[] expected)
        {
            return actual!=null && expected!=null && actual.Length==expected.Length
                && new HashSet<string>(expected,StringComparer.Ordinal).SetEquals(actual);
        }
        public bool CanExport { get { return verdict == "PASS" || verdict == "FAIL" || verdict == "INCOMPLETE"; } }
        // A successful single route leaves PM-03 incomplete. A failed route is reportable.
        public bool NeedsOtherKeyPath
        {
            get { return suite == "Key1" && verdict == "PASS" && runs != null && runs.Length == 1; }
        }
        public bool Finished { get { return CanExport || verdict == "ERROR"; } }
        public Part SharedJourney
        {
            get
            {
                return runs == null || journeyModel != FinalModel ? null :
                    runs.FirstOrDefault(x => x.report == "Journey/run.json" && x.caseStatuses != null);
            }
        }
        public static T Read<T>(string path) where T:class
        {
            try { return new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(path)); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }
        public static string ResumeNote(int count)
        {
            return count>0 ? "  ·  복귀 후 플레이 재개 "+count+"회" : "";
        }
        string RecoveryNote()
        {
            if (journeyModel != FinalModel)
                return suite=="Journey" ? ResumeNote(runs.Sum(x=>x.resumed.GetValueOrDefault())) : "";
            var journey = runs.FirstOrDefault(x=>x.report=="Journey/run.json");
            if (journey==null || !journey.recoveries.HasValue || !journey.resumed.HasValue) return "";
            return "  ·  복귀·부활 "+journey.recoveries+"회  ·  조작 재개 "+journey.resumed+"회";
        }
        public string JourneyDetails()
        {
            var part = SharedJourney;
            if (caseStatuses!=null && (suite=="Conditions" || part!=null))
            {
                var groups=new List<string>();
                if (part!=null) groups.Add("메인 시나리오 연동 테스트\n"+DetailLines(JourneyIds));
                if (suite!="Journey") groups.Add("독립 기능 테스트\n"+DetailLines(ConditionIds));
                return String.Join("\n\n",groups);
            }
            if (part == null) return "";
            var lines = part.caseStatuses.OrderBy(p=>p.Key).Select(p=>p.Key+"   "+p.Value+"   "+CheckTitle(p.Key));
            string key = part.keyPath == "First" ? "첫 방문" : part.keyPath == "Return" ? "재방문" : "";
            string note = key != "" && part.caseStatuses.ContainsKey("PM-03") && part.caseStatuses["PM-03"]=="Incomplete"
                ? "\nPM-03  ·  이번 플레이는 "+key+" 경로만 확인" : "";
            return String.Join("\n", lines) + note;
        }
        string DetailLines(string[] ids)
        {
            return String.Join("\n",ids.Where(caseStatuses.ContainsKey)
                .Select(id=>id+"   "+caseStatuses[id]+"   "+CheckTitle(id)));
        }
        static string CheckTitle(string id)
        {
            switch (id)
            {
                case "E2E-01": return "메인 시나리오";
                case "PM-01": return "첫 지역 이동";
                case "PM-03": return "Zone 4 진입 후 열쇠 유지";
                case "PM-06": return "지역 이동 전후 배경음악";
                case "AI-08": return "추락 후 상자로 재시도";
                default:
                    var preset = Preset.Groups.SelectMany(g=>g).FirstOrDefault(p=>p.CaseId==id);
                    return preset == null ? "" : preset.Title;
            }
        }
        // Older batches had all twelve checks attached to the same play.
        string DescribeShared(Part journey, string dir)
        {
            var states = journey.caseStatuses;
            string e2e;
            if (!states.TryGetValue("E2E-01", out e2e) || states.Count != 13)
                return "메인 시나리오 및 주요 기능 13건의 결과를 확인하세요.";
            int passed = states.Values.Count(s=>s=="Pass"), failed = states.Values.Count(s=>s=="Fail");
            int blocked = states.Values.Count(s=>s=="Blocked"), incomplete = states.Values.Count(s=>s=="Incomplete");
            var pending = new List<string>();
            // All has three attempts for TC-BOX-001. Count a single TC and retain any failure.
            int boxes = 0, failedBoxes = 0;
            foreach (Part part in runs)
            {
                if (part == journey) continue; // E2E-01 is already in caseStatuses.
                if (Regex.IsMatch(part.report ?? "", @"^Box\d+/run\.json$"))
                {
                    boxes += part.passed.GetValueOrDefault() + part.failed.GetValueOrDefault();
                    failedBoxes += part.failed.GetValueOrDefault();
                }
                else
                {
                    passed += part.passed.GetValueOrDefault();
                    failed += part.failed.GetValueOrDefault();
                    if (part.failed > 0 && Regex.IsMatch(part.report ?? "", @"^[\w-]+/run\.json$"))
                    {
                        var detail = Read<Detail>(Path.Combine(dir,part.report));
                        if (detail != null && detail.cases != null)
                            pending.AddRange(detail.cases.Where(c=>c.result=="Failed").Select(c=>c.caseId+" Fail"));
                    }
                }
            }
            if (failedBoxes > 0) { failed++; pending.Add("TC-BOX-001 Fail"); }
            else if (boxes >= 3) passed++;
            else if (suite=="All") incomplete++;
            int total = passed + failed + blocked + incomplete;
            if (total != (suite=="All" ? 57 : 13))
                return "TC별 집계와 실행 항목 수가 다릅니다. 결과 폴더에서 실행 기록을 확인하세요.";
            pending.AddRange(states.Where(p=>p.Value!="Pass" && p.Key!="E2E-01").OrderBy(p=>p.Key)
                .Select(p=>p.Key+" "+p.Value));
            return StatusText(dir,passed,failed,blocked,incomplete,e2e,pending);
        }
        string DescribeSplit(string dir)
        {
            int passed = caseStatuses.Values.Count(s=>s=="Pass"), failed = caseStatuses.Values.Count(s=>s=="Fail");
            int blocked = caseStatuses.Values.Count(s=>s=="Blocked"), incomplete = caseStatuses.Values.Count(s=>s=="Incomplete");
            if (passed+failed+blocked+incomplete != (suite=="All" ? 57 : suite=="Conditions" ? 4 : 9))
                return "TC별 집계와 실행 항목 수가 다릅니다. 결과 폴더에서 실행 기록을 확인하세요.";
            string e2e;
            caseStatuses.TryGetValue("E2E-01",out e2e);
            var pending = caseStatuses.Where(p=>p.Value!="Pass" && p.Key!="E2E-01").OrderBy(p=>p.Key)
                .Select(p=>p.Key+" "+p.Value);
            return StatusText(dir,passed,failed,blocked,incomplete,e2e,pending);
        }
        string StatusText(string dir,int passed,int failed,int blocked,int incomplete,string e2e,IEnumerable<string> pending)
        {
            int total=passed+failed+blocked+incomplete;
            string counts = "TC "+total+"건  ·  Pass "+passed+"  ·  Fail "+failed
                + (blocked>0 ? "  ·  Blocked "+blocked : "") + (incomplete>0 ? "  ·  Incomplete "+incomplete : "");
            string route = suite=="Conditions" ? "열쇠 획득 두 경로 포함  ·  "+runs.Length+"회 실행" : "메인 시나리오 "+e2e;
            if (e2e=="Fail")
            {
                var detail = Read<Detail>(Path.Combine(dir, "Journey", "run.json"));
                if (detail!=null) route += "  ·  "+detail.stages+"/16구간"+(detail.routeResult=="timeout" ? " 시간 초과" : "");
            }
            return counts+"\n"+route+RecoveryNote()+(pending.Any() ? "\n"+String.Join("  ·  ",pending) : "");
        }
        public string Describe(string dir)
        {
            if (verdict == "ERROR") return "실행 환경 또는 결과 수집 오류입니다. 결과 폴더의 run.json과 Editor.log를 확인하세요.";
            if (NeedsOtherKeyPath) return "한 경로 통과  ·  PM-03 Incomplete  ·  두 경로 확인 후 Qase 등록 가능";
            var journey = SharedJourney;
            if (caseStatuses!=null && (suite=="Conditions" || journey!=null)) return DescribeSplit(dir);
            if (journey != null) return DescribeShared(journey,dir);
            string resume = RecoveryNote();
            if (suite == "Journey" && verdict == "PASS") return "16개 구간 완료  ·  보스방 입구 도착"+resume;
            string note = "";
            foreach (Part part in runs)
            {
                if (part.failed.GetValueOrDefault() == 0 || !Regex.IsMatch(part.report ?? "", @"^[\w-]+/run\.json$")) continue;
                var detail = Read<Detail>(Path.Combine(dir, part.report));
                if (detail == null || detail.cases == null) continue;
                var fail = detail.cases.FirstOrDefault(c => c.result != "Passed");
                if (fail == null) continue;
                if (suite == "Journey" && journeyModel == FinalModel && !String.IsNullOrEmpty(detail.routeResult))
                {
                    string reason = detail.routeResult == "timeout" ? "제한 시간 10분 초과" :
                        detail.routeResult == "success" ? "도착 후 검증 실패" : detail.routeResult;
                    return "16개 구간 중 " + detail.stages + "개 완료  ·  " + reason + resume;
                }
                var m = Regex.Match(fail.message ?? "", @"completed=(\d+) reason=(\w+)");
                if (suite == "Journey" && m.Success)
                {
                    string reason = m.Groups[2].Value;
                    switch (reason)
                    {
                        case "forced_respawn": reason="체크포인트 강제 복귀"; break;
                        case "dead": reason="캐릭터 사망"; break;
                        case "stalled": reason="이동 정체"; break;
                        case "timeout": reason="제한 시간 초과"; break;
                        case "fell": reason="추락"; break;
                    }
                    return "16개 구간 중 " + m.Groups[1].Value + "개 완료  ·  " + reason + resume;
                }
                note = "   ·   실패 항목  " + fail.caseId;
                break;
            }
            return "실행 " + runs.Sum(x=>x.passed.GetValueOrDefault()+x.failed.GetValueOrDefault())
                + "회   ·   Pass " + runs.Sum(x=>x.passed.GetValueOrDefault()) + "회   ·   Fail "
                + runs.Sum(x=>x.failed.GetValueOrDefault()) + "회" + note + resume;
        }
    }
}
