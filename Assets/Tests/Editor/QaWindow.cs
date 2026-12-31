using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace EllenQA.EditorTools
{
    public sealed class QaWindow : EditorWindow
    {
        static readonly string[] Suites = {"All","Journey","Conditions","Unit","EditMode","Door","Gameplay","Respawn",
            "Box","Smoke","Key1","Music","AIStage","Zone4","Zone4Input","Retry"};
        static readonly string[] Labels = {"전체 테스트    57건","메인 시나리오 연동 테스트    9건","독립 기능 테스트    4건","단위 테스트    8건",
            "EditMode 전체    26건","보스방 입장 조건    PM-04","기능 테스트    PM-07 ~ 14",
            "강제 복귀 및 부활    PM-05","상자 조작    TC-BOX-001","Zone 1 이동    PM-01",
            "지역 이동과 열쇠 유지    PM-03","배경음악    PM-06","구간별 자동 플레이",
            "Zone 4 추가 검증    4건","Zone 4 기능    PM-15 ~ 17","추락 후 재시도    AI-08"};
        static readonly string[] Stages={"","Zone2b","Zone3b","Zone3c","Zone3d","Zone4b","Zone4f","Zone4g","Zone4h"};
        static readonly string[] Speeds={"0.5","1","2","4","Max"};
        [Serializable] sealed class Attempt
        {
            public string test,status,message,classification,source,slot;
            [NonSerialized] public string evidenceFile;
        }
        [Serializable] sealed class Entry { public string caseId,status,fixture; public double seconds; public Attempt[] attempts; }
        [Serializable] sealed class Results
        {
            public string suite,batchId,verdict;
            public int pass,fail,blocked,incomplete;
            public Entry[] cases;
        }

        [SerializeField] int suite,stage,speed=1;
        [SerializeField] bool assist=true, settings,problems;
        [SerializeField] string repo,python,qase="";
        Vector2 scroll;
        Results results;
        string folder;
        double updateAt;
        static string Pref => QaRunner.Pref;

        [MenuItem("Tools/QA Automation")]
        public static void Open()
        {
            var w=GetWindow<QaWindow>("QA Automation");
            w.minSize=new Vector2(450,420);
            w.Show();
        }

        void OnEnable()
        {
            repo=EditorPrefs.GetString(Pref+"Repo","");
            python=EditorPrefs.GetString(Pref+"PythonOverride","");
            qase=EditorPrefs.GetString(Pref+"Qase","");
            if (!File.Exists(Path.Combine(repo,"Tools","Editor-QA.ps1"))) settings=true;
            LoadResults(QaRunner.Latest);
        }
        internal void ExecutePreset(string root, string executable, string name, string selectedStage)
        {
            suite=Array.IndexOf(Suites,name);
            stage=Array.IndexOf(Stages,selectedStage);
            if (suite<0 || stage<0) throw new ArgumentException("지원하지 않는 테스트 선택");
            repo=root;python=executable;assist=true;speed=1;
            Debug.Log("EDITOR_QA MENU " + titleContent.text + " " + Suites[suite]);
            RunSelection(true);
        }
        void RunSelection(bool cli=false)
        {
            string selected=Suites[suite];
            QaRunner.Begin(repo,python,selected,selected=="AIStage"?Stages[stage]:"",assist,Speeds[speed],cli);
        }
        void Update()
        {
            if (EditorApplication.timeSinceStartup<updateAt) return;
            updateAt=EditorApplication.timeSinceStartup+.35;
            if (folder!=QaRunner.Latest) LoadResults(QaRunner.Latest);
            if (QaRunner.Working || hasFocus) Repaint();
        }
        void LoadResults(string path)
        {
            folder=path; results=null;
            string file=Path.Combine(path,"editor-results.json");
            if (!File.Exists(file)) return;
            try
            {
                results=JsonUtility.FromJson<Results>(File.ReadAllText(file));
                if (results?.cases==null) return;
                foreach (var tc in results.cases)
                {
                    if (tc.status=="Pass" || tc.attempts==null) continue;
                    foreach (var a in tc.attempts)
                        if (a.status!="Pass") a.evidenceFile=FindEvidence(path,tc.caseId,a.test);
                }
            }
            catch(Exception e) { QaRunner.Status=e.Message; }
        }

        // History can be loaded from a user-selected folder. Only accept single path segments.
        static string FindEvidence(string batch,string caseId,string job)
        {
            const string segment=@"\A[A-Za-z0-9_-][A-Za-z0-9_.-]*\z";
            if (!Regex.IsMatch(caseId??"",segment) || !Regex.IsMatch(job??"",segment)) return null;
            string dir=Path.Combine(batch,"Failures",caseId,job);
            return new[]{"failure.png","before.png","error.log"}.Select(f=>Path.Combine(dir,f)).FirstOrDefault(File.Exists);
        }

        void Choose(string label,string key,ref string path,bool file)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(label,GUILayout.Width(85));
                string value=EditorGUILayout.TextField(path);
                if (GUILayout.Button("찾기",GUILayout.Width(54)))
                {
                    var picked=file ? EditorUtility.OpenFilePanel(label,"","exe") :
                        EditorUtility.OpenFolderPanel(label,path,"");
                    if (!string.IsNullOrEmpty(picked)) value=picked;
                }
                if (value!=path)
                {
                    path=value.Trim().Trim('"');
                    EditorPrefs.SetString(Pref+key,path);
                }
            }
        }
        void OnGUI()
        {
            try { Draw(); }
            catch(ExitGUIException) { throw; }
            catch(Exception e) { QaRunner.Status=e.Message; }
        }
        void Draw()
        {
            scroll=EditorGUILayout.BeginScrollView(scroll);
            GUILayout.Space(8);
            using(new EditorGUILayout.VerticalScope(new GUIStyle {padding=new RectOffset(12,12,0,10)}))
            {
                GUILayout.Label("Unity Test Framework",EditorStyles.boldLabel);
                GUILayout.Space(5);
                using (new EditorGUI.DisabledScope(QaRunner.Working))
                {
                    settings=EditorGUILayout.Foldout(settings,"경로 및 연동 설정",true);
                    if(settings)
                    {
                        Choose("QA 저장소","Repo",ref repo,false);
                        Choose("Python (선택)","PythonOverride",ref python,true);
                        if (!string.IsNullOrEmpty(repo) && string.IsNullOrWhiteSpace(python))
                        {
                            var resolved=QaRunner.ResolvePython(repo,python);
                            var available=File.Exists(resolved);
                            string source=string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ELLEN_QA_PYTHON"))
                                ? "저장소 .venv" : "ELLEN_QA_PYTHON";
                            EditorGUILayout.LabelField(new GUIContent("Python 자동 선택 · "+source+
                                (available?"":@"  (준비 필요 · Tools\Setup-Python.ps1)"),resolved),EditorStyles.miniLabel);
                        }
                        var newCode=EditorGUILayout.TextField("Qase 프로젝트 코드",qase).Trim().ToUpperInvariant();
                        if(newCode!=qase) EditorPrefs.SetString(Pref+"Qase",qase=newCode);
                        GUILayout.Label("Qase 인증 정보는 Windows 실행기에 저장된 계정을 사용",EditorStyles.miniLabel);
                    }
                    GUILayout.Space(10);
                    suite=EditorGUILayout.Popup("테스트 범위",suite,Labels);
                    string selected=Suites[suite];
                    if (selected=="AIStage") stage=EditorGUILayout.Popup("검증 항목",stage,
                        new[]{"전체 8건","첫 번째 열쇠 획득","무기 획득","기둥 파괴","전투와 두 번째 열쇠","상자와 압력판","사격 스위치","세 번째 열쇠","Zone 2 복귀"});
                    if (new[]{"AIStage","Key1","Smoke","Music","Zone4","Retry"}.Contains(selected))
                    {
                        assist=EditorGUILayout.Toggle("구간별 조작 보조",assist);
                        speed=EditorGUILayout.Popup("구간별 재생 속도",speed,new[]{"0.5배","1배","2배","4배","최대"});
                    }
                    if (selected=="All" || selected=="Journey")
                        EditorGUILayout.HelpBox("메인 시나리오 1건과 연동 기능 8건을 한 판에서 확인\nbest-9034.pt   /   1배속   /   배경음악 켬   /   조작 보조 없음",MessageType.None);
                    if (selected=="All" || selected=="Conditions")
                        EditorGUILayout.HelpBox("독립 기능 4건   /   구간별 모델과 지정 입력으로 5회 실행\n열쇠 획득 경로 2종, 재방문 시 열쇠 획득, 이동 발판 탑승, 추락 후 재시도",MessageType.None);
                    if(selected=="Key1")
                        EditorGUILayout.HelpBox("첫 방문과 재방문에 열쇠를 얻는 두 조건을 각각 실행해요.",MessageType.None);
                    GUILayout.Space(5);
                    if (GUILayout.Button("테스트 실행",GUILayout.Height(32))) RunSelection();
                }
                var s=QaRunner.S;
                if (s!=null)
                {
                    if (s.plan!=null)
                    {
                        int completed=s.passed+s.failed;
                        int total=s.plan.jobs.Sum(j=>j.tests.Length);
                        EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(false,20),
                            completed/(float)Math.Max(1,total),"Unity 테스트 "+completed+" / "+total+"회");
                        if(s.Current?.ids!=null && s.Current.ids.Length<5)
                            GUILayout.Label(string.Join("    ",s.Current.ids),EditorStyles.miniLabel);
                    }
                    if(GUILayout.Button("실행 중지")) QaRunner.Stop();
                }
                if(!string.IsNullOrEmpty(QaRunner.Status))
                    EditorGUILayout.HelpBox(QaRunner.Status,MessageType.None);
                GUILayout.Space(12);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("실행 결과",EditorStyles.boldLabel);
                    if (GUILayout.Button("이전 기록",GUILayout.Width(82)))
                    {
                        var d=EditorUtility.OpenFolderPanel("실행 기록 선택",Path.Combine(QaRunner.Project,"TestResults"),"");
                        if(File.Exists(Path.Combine(d,"editor-results.json"))) QaRunner.Latest=d;
                    }
                }
                if (results?.cases!=null) ResultList();
                else GUILayout.Label("완료한 에디터 테스트 기록이 없어요.",EditorStyles.miniLabel);
            }
            EditorGUILayout.EndScrollView();
        }

        static string QaseStatus(int code,string message,string project)
        {
            var receipt=Regex.Match(message,
                @"(?m)^QASE_VERIFIED run_id=([1-9][0-9]*) total=([0-9]+) passed=([0-9]+) failed=([0-9]+) blocked=([0-9]+) project=([A-Z0-9]{2,10})(?: attachments=([0-9]+))?(?: skipped=([0-9]+))?\r?$");
            var r=receipt.Groups;
            if(code==0 && receipt.Success && r[6].Value==project)
                return "Qase 등록 확인   "+project+" · Test Run #"+r[1].Value+" · TC "+r[2].Value+"건"+
                    (r[7].Success?" · 첨부 파일 "+r[7].Value+"개":"")+(r[8].Success?" · 미완료 "+r[8].Value+"건":"");
            string error=Regex.Match(message,@"\bQASE_ERROR ([A-Z_]+)\b").Groups[1].Value;
            switch(error)
            {
                case "ATTACHMENT": return "실패 기록을 첨부하지 못했습니다. 해당 회차의 파일과 Qase 업로드 권한을 확인하세요.";
                case "ATTACHMENT_VERIFY": return "Qase에서 해당 Test Run의 실패한 TC에 파일이 첨부됐는지 확인하세요.";
                case "RATE_LIMIT": return "Qase 사용 한도를 확인한 뒤 다시 시도하세요.";
                case "AUTH": case "CONFIG": case "PROJECT_CHANGED":
                    return "Qase 프로젝트 코드와 Windows 실행기에 저장한 계정을 확인하세요.";
                default: return "Qase 등록 확인 실패"+(error.Length>0?" · "+error:"");
            }
        }
        void ResultList()
        {
            GUILayout.Label(results.batchId+"    "+results.suite,EditorStyles.miniLabel);
            GUILayout.Label("TC "+results.cases.Length+"건     Pass "+results.pass+"     Fail "+results.fail+
                "     Blocked "+results.blocked+"     Incomplete "+results.incomplete);
            var summary=Path.Combine(folder,"summary.json");
            using(new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("결과 폴더")) EditorUtility.RevealInFinder(summary);
                using(new EditorGUI.DisabledScope(QaRunner.Working || results.verdict=="ERROR"))
                {
                    if (GUILayout.Button("엑셀 저장"))
                    {
                        var dest=EditorUtility.SaveFilePanel("새 결과 파일 저장",folder,"QA-"+results.batchId,"xlsx");
                        if(!string.IsNullOrEmpty(dest))
                        {
                            if(File.Exists(dest)) QaRunner.Status="새 파일 이름을 지정해 주세요.";
                            else QaRunner.Export("Export-QAResult.ps1",new[]{"-SummaryPath",summary,"-OutputPath",dest},
                                (code,msg)=>QaRunner.Status=code==0?"엑셀 저장 완료  "+dest:msg);
                        }
                    }
                    if (GUILayout.Button("Qase 등록"))
                    {
                        if(string.IsNullOrEmpty(qase)) {settings=true;QaRunner.Status="경로 및 연동 설정에서 Qase 프로젝트 코드를 입력해 주세요.";}
                        else if(EditorUtility.DisplayDialog("Qase 등록",qase+" 프로젝트에 "+results.batchId+" 결과를 등록할까요?"+
                            "\n\n실패한 회차마다 저장된 직전·실패 화면과 민감 정보를 가린 오류 로그를 첨부합니다.","등록","취소"))
                        {
                            var project=qase;
                            QaRunner.Export("Publish-Qase.ps1",new[]{"-SummaryPath",summary,"-ExpectedProject",project},
                                (code,msg)=>QaRunner.Status=QaseStatus(code,msg,project));
                            QaRunner.Status="Qase 등록 중";
                        }
                    }
                }
            }
            problems=EditorGUILayout.ToggleLeft("통과 외 항목만 표시",problems);
            foreach(var tc in results.cases)
            {
                if (problems && tc.status=="Pass") continue;
                using(new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(tc.caseId,GUILayout.Width(118));
                    GUILayout.Label(tc.status,GUILayout.Width(80));
                    bool shared=tc.attempts!=null && tc.attempts.Any(a=>a.source=="FINAL_CHECK");
                    GUILayout.Label(shared?"연동 검증":tc.seconds.ToString("0.00")+"초",GUILayout.Width(60));
                    GUILayout.Label(new GUIContent(ResultTitle(tc),tc.fixture),EditorStyles.miniLabel);
                }
                if (tc.status=="Pass" || tc.attempts==null) continue;
                if (tc.caseId=="PM-03" && tc.status=="Incomplete" && tc.attempts.Any(a=>a.status=="Pass"))
                    GUILayout.Label("Key1 획득 경로 중 "+(tc.attempts[0].slot=="First"?"재방문":"첫 방문")+" 조건 미확인",EditorStyles.miniLabel);
                foreach (var a in tc.attempts.Where(t=>t.status!="Pass"))
                {
                    var line=(a.message??"").Trim().Split('\n')[0];
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (!string.IsNullOrEmpty(a.evidenceFile) &&
                            GUILayout.Button(new GUIContent("실패 기록",a.evidenceFile),GUILayout.Width(82)))
                        {
                            if (File.Exists(a.evidenceFile)) EditorUtility.RevealInFinder(a.evidenceFile);
                            else QaRunner.Status="실패 기록 파일을 찾을 수 없습니다.";
                        }
                        GUILayout.Label(a.test+"   "+(line.Length==0 ? a.classification : line),EditorStyles.wordWrappedMiniLabel);
                    }
                }
            }
        }

        static string ResultTitle(Entry tc)
        {
            switch(tc.caseId)
            {
                case "E2E-01": return "메인 시나리오";
                case "PM-01": return "Zone 2 첫 진입";
                case "PM-02": return "Zone 4에서 Zone 2로 복귀";
                case "PM-03": return "획득 경로별 열쇠 유지";
                case "PM-06": return "배경음악 재생";
                case "AI-01": return "지팡이와 총 획득";
                case "AI-02": return "기둥 파괴 후 통과";
                case "AI-03": return "몬스터 처치와 두 번째 열쇠 획득";
                case "AI-04": return "재방문 시 첫 번째 열쇠 획득";
                case "AI-05": return "상자와 압력판, 이동 발판 탑승";
                case "AI-06": return "사격으로 문 열기";
                case "AI-07": return "다리 스위치와 세 번째 열쇠 획득";
                case "AI-08": return "추락 후 상자를 이용해 재시도";
                default: return tc.fixture?.Split('.').Last();
            }
        }
    }
}
