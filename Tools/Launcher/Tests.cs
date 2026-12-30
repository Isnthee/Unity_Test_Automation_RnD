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
        public bool Audio { get { return Suite == "Music" || Suite == "All"; } }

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
            return new Preset("AIStage", title, id, desc, true, " -Stage " + stage, id);
        }

        public static readonly Preset[][] Groups = {
            new[] {
                new Preset("Journey", "메인 시나리오  ·  best-9034.pt", "16구간", "Zone 1 → 2 → 3 → 2 → 4 → 2 보스방 입구   ·   1배속, 배경음악 켬, 조작 보조 없음"),
                new Preset("Journey", "이전 모델  ·  구간별 ONNX", "16구간", "이전 모델 비교용   ·   배속 및 조작 보조 선택 가능", true, " -LegacyJourney")
            },
            new[] {new Preset("All", "전체 테스트", "57건", "총 60회 실행. 메인 시나리오는 best-9034.pt로 1배속, 배경음악 켬, 조작 보조 없이 실행합니다.", true)},
            new[] {new Preset("Unit", "단위 테스트", "8건", "인벤토리와 피해·회복 로직을 EditMode에서 확인합니다. 게임 화면은 열리지 않습니다.")},
            new[] {
                new Preset("Gameplay", "피격 · 회복 · 무기 · 복귀 · 문과 스위치", "8건", "가상 키보드로 캐릭터를 조작해 게임 내 반응을 확인합니다."),
                new Preset("Zone4Input", "Zone 4  ·  추락 후 복귀와 이동 발판", "3건", "피격 직후 추락, 이동 발판 초기화, 압력판 재탑승을 확인합니다."),
                new Preset("Door", "보스방 입장 조건", "4건", "열쇠 3개를 모두 보유한 경우와 하나씩 없는 경우를 비교합니다."),
                new Preset("Respawn", "강제 복귀와 사망 후 부활", "2건", "체크포인트 복귀와 사망 후 부활 위치, 체력을 확인합니다."),
                new Preset("Box", "상자를 다시 밀 때 조작 불능 재현", "1건 · 3회", "공격과 웅크리기 입력 후 다시 상자를 밀 때 이동과 점프가 가능한지 확인합니다.")
            },
            new[] {
                new Preset("Smoke", "Zone 1 → Zone 2  ·  첫 지역 이동", "PM-01", "첫 지역 전환 후 캐릭터 조작 상태를 확인합니다.", true),
                new Preset("Music", "Zone 1 → Zone 2  ·  배경 음악", "PM-06", "지역 전환 시 배경 음악 재생 신호를 확인합니다.", true),
                new Preset("Key1", "Zone 2  ·  첫 방문에 획득한 열쇠 유지", "PM-03", "첫 방문과 재방문 두 경로 중 첫 방문 조건을 실행합니다.", true," -KeyPath First"),
                new Preset("Key1", "Zone 2  ·  재방문에 획득한 열쇠 유지", "PM-03", "첫 방문과 재방문 두 경로 중 재방문 조건을 실행합니다.", true," -KeyPath Return"),
                Stage("Zone2b","AI-04","Zone 2  ·  재방문 시 열쇠 획득","이미 보유한 열쇠를 유지한 채 놓친 열쇠를 습득하는지 확인합니다."),
                Stage("Zone3b","AI-01","Zone 3  ·  지팡이와 총 획득","발판 이동 후 무기 2종의 획득 여부를 확인합니다."),
                Stage("Zone3c","AI-02","Zone 3  ·  기둥 파괴 후 통과","기둥 파괴 후 통로를 실제로 지나가는지 확인합니다."),
                Stage("Zone3d","AI-03","Zone 3  ·  몬스터 처치 및 열쇠 획득","몬스터 처치와 열쇠 획득을 각각 확인합니다."),
                Stage("Zone4b","AI-05","Zone 4  ·  상자와 압력판, 이동 발판","압력판 작동과 발판 이동, 전투 및 문 통과를 확인합니다."),
                Stage("Zone4f","AI-06","Zone 4  ·  사격으로 문 열기","스위치 적중과 문 통과를 확인합니다."),
                Stage("Zone4g","AI-07","Zone 4  ·  마지막 열쇠 획득","다리 스위치 작동 후 열쇠 3개를 모두 보유하는지 확인합니다."),
                new Preset("Retry","Zone 4  ·  추락 후 상자를 이용해 재시도","AI-08","상자를 밀 때까지 모델이 조작하고 추락과 재시도는 지정한 입력으로 진행합니다.",true),
                Stage("Zone4h","PM-02","Zone 4 → Zone 2  ·  마지막 지역 이동","Zone 2 복귀 후 보유 아이템과 진행 상태를 확인합니다.")
            },
            new[] {new Preset("Zone4","Zone 4 추가 검증","4건","피격 직후 추락, 이동 발판 초기화와 재탑승, 상자 이동 후 재시도를 확인합니다. 조작 보조는 자동 플레이 1건에만 적용됩니다.",true)},
            new[] {new Preset("EditMode","테스트 환경 및 코드","26건","테스트 환경과 자동화 코드 검증 18건에 단위 테스트 8건을 포함합니다. 게임 화면은 열리지 않습니다.")}
        };
    }

    // The runner writes several Unity results for some TCs. Counts below are attempts.
    public class Report
    {
        public string suite, verdict, playbackSpeed, journeyModel;
        public bool routeAssist;
        public string[] plannedIds;
        public Part[] runs;
        public class Part { public string report, keyPath; public int? passed, failed, recoveries, resumed; }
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
            if (p.Suite == "All")
            {
                // Compare the full, unique TC set. Older batches can have the same name or size.
                return journeyModel == FinalModel && allCaseIds != null && plannedIds != null
                    && plannedIds.Length == allCaseIds.Length
                    && new HashSet<string>(allCaseIds, StringComparer.Ordinal).SetEquals(plannedIds);
            }
            // The legacy runner omits journeyModel. Unknown model names are not legacy results.
            if (p.Suite == "Journey") return p.LegacyJourney ? String.IsNullOrEmpty(journeyModel) : journeyModel == FinalModel;
            if (p.Suite == "AIStage") return plannedIds != null && plannedIds.Contains(p.CaseId);
            if (p.Suite == "Key1") return runs.Length == 1 && !String.IsNullOrEmpty(runs[0].keyPath)
                && p.Extra.EndsWith(" " + runs[0].keyPath, StringComparison.OrdinalIgnoreCase);
            return true;
        }
        public bool Finished { get { return verdict == "PASS" || verdict == "FAIL" || verdict == "ERROR"; } }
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
        public string Describe(string dir)
        {
            if (verdict == "ERROR") return "실행 환경 또는 결과 수집 오류입니다. 결과 폴더의 run.json과 Editor.log를 확인하세요.";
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
