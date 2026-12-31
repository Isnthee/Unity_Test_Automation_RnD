using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace EllenQA.EditorTools
{
    // Unity reloads this assembly when crossing Play Mode boundaries. The job owner
    // and its per-run inputs survive only in the current Editor session.
    [InitializeOnLoad]
    public static class QaRunner
    {
        [Serializable] internal class Job
        {
            public string name;
            public bool edit, journey;
            public int seed;
            public string[] args, tests, ids;
        }

        [Serializable] internal class Plan { public Job[] jobs; public int count, attempts; }
        [Serializable] sealed class Totals { public int pass,fail,blocked,incomplete; }
        [Serializable] internal class State
        {
            public string repo, python, batch, suite, guid, message;
            public bool cli, stop, oldMute;
            public int index, passed, failed, pid;
            public long start, changed;
            public string phase;
            public Plan plan;
            public string Folder => Path.Combine(Project, "TestResults", batch);
            public Job Current => plan?.jobs != null && index < plan.jobs.Length ? plan.jobs[index] : null;
            public string Dir => Path.Combine(Folder, Current.name);
        }

        const string Key = "EllenQA.Editor.State";
        const string Args = "EllenQA.Editor.Args";
        const string CapturePath = "EllenQA.Editor.CapturePath";
        internal static readonly string Project = Path.GetDirectoryName(Application.dataPath);
        internal static readonly string Pref = "EllenQA.Window." + Project + ".";
        internal static State S;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        static double next;
        static readonly System.Reflection.PropertyInfo Audio = typeof(EditorUtility)
            .GetProperty("audioMasterMute",System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        static bool EditorMute
        {
            get => Audio!=null && (bool)Audio.GetValue(null);
            set { if (Audio!=null && Audio.CanWrite && EditorMute!=value) Audio.SetValue(null,value); }
        }
        static bool finishing;
        static TestRunnerApi api;
        internal static bool Active => S != null;
        internal static bool Working => Active || tool != null;
        internal static string Status
        {
            get => SessionState.GetString(Pref+"Message", "");
            set => SessionState.SetString(Pref+"Message", value);
        }
        internal static string Latest
        {
            get => EditorPrefs.GetString(Pref+"Latest", "");
            set => EditorPrefs.SetString(Pref+"Latest", value);
        }
        static long Now => DateTime.UtcNow.Ticks;
        static double Age => (Now - S.changed) / (double)TimeSpan.TicksPerSecond;
        static void Save() => SessionState.SetString(Key, JsonUtility.ToJson(S));
        static void Set(string phase)
        {
            S.phase = phase;
            S.changed = Now;
            Save();
        }
        static QaRunner()
        {
            string json = SessionState.GetString(Key, "");
            if (!string.IsNullOrEmpty(json)) S = JsonUtility.FromJson<State>(json);
            if (!Active) { SessionState.EraseString(Args); SessionState.EraseString(CapturePath); }
            TestRunnerApi.RegisterTestCallback(new Report());
            EditorApplication.update += Tick;
            EditorApplication.quitting += Quit;
            Application.logMessageReceived += Record;
            if (!Active && Option("-executeMethod")=="EllenQA.EditorTools.QaRunner.CommandLine")
                CommandLine();
        }

        static void Record(string text, string stack, LogType type)
        {
            if (!Active || S.phase != "running" || S.Current == null) return;
            if (type == LogType.Log && !text.StartsWith("ELLEN_QA ") &&
                !text.StartsWith("ZERO ") && !text.StartsWith("FINAL_")) return;
            try { File.AppendAllText(Path.Combine(S.Dir,"Editor.log"),text+"\n",Utf8); }
            catch (IOException) { /* Collector checks both XML and logs. */ }
        }

        static string Option(string name, string fallback = "")
        {
            var cli = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(cli,name);
            return i < 0 || i+1 >= cli.Length ? fallback : cli[i+1];
        }

        // Dedicated, foreground-capable editor for integration checks. No -quit,
        // -batchmode, -runTests or build target. Uses the same queue as the window.
        public static void CommandLine()
        {
            if (SessionState.GetBool(Key+".CLI",false)) return;
            // A second compilation at startup clears callbacks but preserves SessionState.
            // Re-register until the editor is ready, then consume this request just once.
            EditorApplication.update-=StartWhenReady;
            Debug.Log("EDITOR_QA waiting for editor initialization");
            EditorApplication.update+=StartWhenReady;
        }
        static void StartWhenReady()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorApplication.update-=StartWhenReady;
            if (SessionState.GetBool(Key+".CLI",false)) return;
            SessionState.SetBool(Key+".CLI",true);
            try
            {
                Debug.Log("EDITOR_QA editor initialized");
                if (Option("-qaUseMenu")=="1")
                {
                    if (!EditorApplication.ExecuteMenuItem("Tools/QA Automation"))
                        throw new InvalidOperationException("QA Automation menu unavailable");
                    var window=Resources.FindObjectsOfTypeAll<QaWindow>().Single();
                    window.ExecutePreset(Option("-qaRepo"), Option("-qaPython"), Option("-qaSuite","All"), Option("-qaStage"));
                }
                else Begin(Option("-qaRepo"), Option("-qaPython"), Option("-qaSuite","All"),
                           Option("-qaStage"), true, "1", true);
            }
            catch (Exception e)
            {
                Debug.LogError("EDITOR_QA START " + e);
                EditorApplication.Exit(3);
            }
        }

        // Keep an empty override portable. Resolve it again after changing checkouts.
        internal static string ResolvePython(string repo, string selection)
        {
            var file = string.IsNullOrWhiteSpace(selection)
                ? Environment.GetEnvironmentVariable("ELLEN_QA_PYTHON") : selection;
            if (string.IsNullOrWhiteSpace(file)) file = Path.Combine(".venv","Scripts","python.exe");
            file = file.Trim().Trim('"');
            return Path.GetFullPath(Path.Combine(repo,file));
        }

        internal static bool UsesStageModel(string suite, string stage) =>
            suite=="Smoke" || suite=="Music" || suite=="Basic" ||
            (suite=="AIStage" && stage!="Zone2b" && stage!="Zone4b");

        internal static void Begin(string repo, string python, string suite, string stage,
                                   bool assists, string speed, bool cli=false)
        {
            if (Working || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                EditorApplication.isUpdating || Application.isBatchMode)
                throw new InvalidOperationException("컴파일 및 Play Mode 종료 후 일반 에디터에서 실행해 주세요.");
            if (string.IsNullOrWhiteSpace(repo) || !File.Exists(Path.Combine(repo,"Tools","Editor-QA.ps1")))
                throw new FileNotFoundException("QA 저장소의 루트 폴더를 선택해 주세요.");
            repo=Path.GetFullPath(repo);
            if (suite=="Journey" || suite=="All")
            {
                python=ResolvePython(repo,python);
                if (!File.Exists(python))
                    throw new FileNotFoundException(@"저장소에서 .\Tools\Setup-Python.ps1 실행 후 Python 칸을 비우거나 사용할 python.exe를 선택해 주세요.");
                Debug.Log("EDITOR_QA Python " + python);
            }
            if (Enumerable.Range(0,EditorSceneManager.sceneCount).Any(i=>EditorSceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("저장하지 않은 씬 변경 사항이 있어요. 변경 사항을 먼저 정리해 주세요.");
            var id=DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6);
            EditorPrefs.SetString(Pref+"Repo",repo);
            S=new State {repo=repo,python=python,suite=suite,batch=id,cli=cli,start=Now,
                oldMute=EditorMute};
            try
            {
                Status="실행 목록 확인 중";
                Set("plan");
                var p=PlanArgs("Plan");
                if (!string.IsNullOrEmpty(stage)) p.AddRange(new[]{"-Stage",stage});
                if (UsesStageModel(suite,stage))
                {
                    if (!assists) p.Add("-NoAssist");
                    p.AddRange(new[]{"-Speed",speed});
                }
                if (suite=="All" || suite=="Music") p.Add("-MonitorMusic");
                Tool(repo,"Editor-QA.ps1",p.ToArray());
                Debug.Log("EDITOR_QA PLAN " + S.Folder);
            }
            catch (Exception e) { Finish(3,e.Message); }
        }
        static List<string> PlanArgs(string action) => new List<string>{
            "-ProjectPath",Project,"-BatchId",S.batch,"-Action",action,"-Suite",S.suite};
        static string Quote(string x)
        {
            if (x.IndexOfAny(new[]{'"','\r','\n','\0'})>=0) throw new ArgumentException("잘못된 경로");
            return "\"" + x.TrimEnd('\\') + "\"";
        }

        // Child processes run only the local planner/collector, exports and CPU
        // inference. A Unity editor or standalone game is never launched here.
        static Process tool;
        static readonly StringBuilder output=new StringBuilder();
        static Action<int,string> onDone;
        static void Capture(object sender,DataReceivedEventArgs e)
        {
            if (e.Data!=null) lock(output) { if (output.Length<16000) output.AppendLine(e.Data); }
        }
        static Process Start(string exe, string options, string cwd, bool pipe)
        {
            var p=new Process {StartInfo=new ProcessStartInfo(exe,options) {
                WorkingDirectory=cwd,CreateNoWindow=true,UseShellExecute=false,
                RedirectStandardOutput=pipe,RedirectStandardError=pipe
            }};
            if (pipe) {
                // Do not inherit a PowerShell 7 module search path in Windows PowerShell 5.1.
                p.StartInfo.EnvironmentVariables["PSModulePath"]=Path.Combine(Path.GetDirectoryName(exe),"Modules");
                var encoding=Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
                p.StartInfo.StandardOutputEncoding=encoding;
                p.StartInfo.StandardErrorEncoding=encoding;
                p.OutputDataReceived+=Capture;
                p.ErrorDataReceived+=Capture;
            }
            p.Start();
            if (pipe) {p.BeginOutputReadLine();p.BeginErrorReadLine();}
            return p;
        }
        static void Tool(string repo,string script,params string[] args)
        {
            lock(output) output.Clear();
            var path=Path.Combine(repo,"Tools",script);
            var ps=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
            tool=Start(ps,"-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "+Quote(path)+" "+
                          string.Join(" ",args.Select(Quote)),repo,true);
        }
        internal static void Export(string script, string[] args, Action<int,string> done)
        {
            if (Working) return;
            Tool(EditorPrefs.GetString(Pref+"Repo"),script,args);
            onDone=done;
        }
        static void ToolFinished()
        {
            tool.WaitForExit();
            int rc=tool.ExitCode;
            tool.Dispose();tool=null;
            string msg; lock(output) msg=output.ToString().Trim();
            if (!Active) { var cb=onDone;onDone=null;cb?.Invoke(rc,msg);return; }
            if (rc!=0) { Finish(3,"결과 처리 오류  "+msg);return; }
            if (S.phase=="plan")
            {
                S.plan=JsonUtility.FromJson<Plan>(File.ReadAllText(Path.Combine(S.Folder,"editor-plan.json")));
                if (S.plan.jobs==null || S.plan.jobs.Length==0 ||
                    S.plan.jobs.Any(j=>string.IsNullOrWhiteSpace(j.name) || j.tests==null || j.tests.Length==0))
                    throw new InvalidDataException("실행 목록 확인 실패");
                Set("next");
            }
            else if (S.phase=="collect")
            {
                Latest=S.Folder;
                var totals=JsonUtility.FromJson<Totals>(File.ReadAllText(Path.Combine(S.Folder,"editor-results.json")));
                Finish(totals.fail+totals.blocked>0?2:0,
                    $"TC 결과    Pass {totals.pass}    Fail {totals.fail}    Blocked {totals.blocked}    Incomplete {totals.incomplete}");
            }
        }

        static void Tick()
        {
            if (!Working || finishing) return;
            if (EditorApplication.timeSinceStartup < next) return;
            next=EditorApplication.timeSinceStartup+0.15;
            try
            {
                if (tool!=null) { if (tool.HasExited) ToolFinished();return; }
                if (!Active || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                if (S.phase=="running")
                {
                    if (Age>1050) { Stop();throw new TimeoutException("Unity Test Runner 응답 시간 초과"); }
                    return;
                }
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isPlaying) return;
                if (S.stop) { Finish(4,"테스트 중지 · 완료 전 기록은 집계에서 제외");return; }
                if (S.phase=="next" && Age>.65) NextJob();
                else if (S.phase=="python")
                {
                    var input=Path.Combine(S.Dir,"editor-args.txt");
                    if (File.Exists(input)) Execute(File.ReadAllLines(input));
                    else if (Age>90 || !Alive()) throw new InvalidOperationException("Python 모델 시작 실패 · PyTorch 및 모델 경로 확인");
                }
                else if (S.phase=="returned" && Age>.7)
                {
                    if (S.Current.journey && Alive())
                    {
                        if (Age>60) throw new TimeoutException("모델 결과 저장 시간 초과");
                        return;
                    }
                    S.pid=0; S.index++; Set("next");
                }
                else if (S.phase=="plan" || S.phase=="collect")
                    throw new InvalidOperationException("결과 처리 도중 스크립트가 다시 로드됐어요.");
            }
            catch(Exception e) { Finish(3,e.ToString()); }
        }

        static void NextJob()
        {
            if (S.Current==null)
            {
                Status="Unity 결과 및 실행 기록 대조 중";
                Set("collect");Tool(S.repo,"Editor-QA.ps1",PlanArgs("Collect").ToArray());
                return;
            }
            Status=S.Current.name+" 실행 준비";
            File.WriteAllText(Path.Combine(S.Dir,"editor-started.flag"),DateTime.UtcNow.ToString("o"),Utf8);
            File.WriteAllText(Path.Combine(S.Dir,"Editor.log"),"EDITOR_QA "+S.Current.name+"\n",Utf8);
            if (!S.Current.journey) { Execute(Array.Empty<string>()); return; }
            var script=Path.Combine(S.repo,"Tools","FinalRoute","editor_server.py");
            var opts="-B -u "+Quote(script)+" --output "+Quote(S.Dir)+" --seed "+
                    S.Current.seed+" --parent "+Process.GetCurrentProcess().Id;
            using (var proc=Start(S.python,opts,S.repo,false)) S.pid=proc.Id;
            Set("python");
        }

        static void Execute(string[] extra)
        {
            var job=S.Current;
            var args=(job.args??Array.Empty<string>()).ToList();
            for (int i=0;i<extra.Length;i+=2)
            {
                if (i+1>=extra.Length) throw new InvalidDataException("모델 연결 옵션 누락");
                int pos=args.IndexOf(extra[i]);
                if (pos<0) { args.Add(extra[i]); args.Add(extra[i+1]); }
                else if (pos+1>=args.Count || args[pos+1]!=extra[i+1]) throw new InvalidDataException("모델 실행 조건 불일치");
            }
            if (!job.edit && !args.Contains("-ellenShowGame")) args.Add("-ellenShowGame");
            if (!job.edit && (job.journey || job.name=="Music")) EditorMute=false;
            SessionState.SetString(Args,string.Join("\n",args));
            SessionState.SetString(CapturePath,job.edit ? "" : S.Dir);
            var filter=new Filter {testMode=job.edit ? TestMode.EditMode : TestMode.PlayMode,testNames=job.tests};
            Status=job.name+"   ·   "+filter.testMode;
            Debug.Log("EDITOR_QA BEGIN "+S.index+" "+job.name+" "+filter.testMode+" tests="+job.tests.Length);
            Set("running");
            api=ScriptableObject.CreateInstance<TestRunnerApi>();
            S.guid=api.Execute(new ExecutionSettings(filter));
            Save();
        }

        sealed class Report : IErrorCallbacks
        {
            public void RunStarted(ITestAdaptor node) {}
            public void TestStarted(ITestAdaptor node) {}
            public void TestFinished(ITestResultAdaptor result) {}
            public void OnError(string message)
            {
                if (Active && S.phase=="running") Finish(3,message);
            }
            public void RunFinished(ITestResultAdaptor r)
            {
                if (!Active || S.phase!="running") return;
                try
                {
                    var current=S.Current;
                    string dir=S.Dir;
                    TestRunnerApi.SaveResultToFile(r,Path.Combine(dir,"Results.xml"));
                    if (new FileInfo(Path.Combine(dir,"Results.xml")).Length==0)
                        throw new IOException("Unity 결과 저장 실패");
                    File.WriteAllText(Path.Combine(dir,"editor-finished.flag"),DateTime.UtcNow.ToString("o"),Utf8);
                    if (r.PassCount+r.FailCount!=current.tests.Length || r.SkipCount>0)
                        File.WriteAllText(Path.Combine(dir,"editor-error.txt"),"NUnit skipped or missing tests.",Utf8);
                    S.passed+=r.PassCount;S.failed+=r.FailCount;
                    SessionState.EraseString(Args);
                    SessionState.EraseString(CapturePath);
                    EditorMute=S.oldMute;
                    Set("returned");
                    Debug.Log("EDITOR_QA END "+current.name+" PASS="+r.PassCount+" FAIL="+r.FailCount+" SKIP="+r.SkipCount);
                }
                catch(Exception e) { Finish(3,e.ToString()); }
            }
        }

        static bool Alive()
        {
            if (S.pid<=0) return false;
            try { using(var p=Process.GetProcessById(S.pid)) return !p.HasExited; }
            catch (ArgumentException) { return false; }
        }
        static void Cleanup()
        {
            SessionState.EraseString(CapturePath);
            SessionState.EraseString(Args);
            SessionState.EraseString(Key);
            EditorMute=S.oldMute;
            if (S.pid>0 && Alive())
            {
                try
                {
                    using(var proc=Process.GetProcessById(S.pid))
                        if (proc.StartTime.ToUniversalTime().Ticks>=S.start &&
                            string.Equals(proc.MainModule.FileName, S.python, StringComparison.OrdinalIgnoreCase))
                            proc.Kill();
                }
                catch (Exception) { /* Server independently monitors the parent. */ }
            }
        }
        static void Quit() { if (Active) Cleanup(); }
        internal static void Stop()
        {
            if (!Active) return;
            S.stop=true; Save();
            if (S.phase=="running" && !string.IsNullOrEmpty(S.guid)) TestRunnerApi.CancelTestRun(S.guid);
        }
        static void Finish(int rc,string msg)
        {
            if (!Active || finishing) return;
            finishing=true;
            var state=S;
            Cleanup();S=null;
            if (rc==3 || rc==4)
            {
                if (File.Exists(Path.Combine(state.Folder,"editor-results.json"))) Latest=state.Folder;
                if (Directory.Exists(state.Folder)) File.WriteAllText(Path.Combine(state.Folder,"editor-stop.txt"),msg,Utf8);
            }
            Status=msg;
            Debug.Log("EDITOR_QA FINISH rc="+rc+" "+state.batch+" "+msg);
            if (state.cli) EditorApplication.Exit(rc);
            else finishing=false;
        }
    }
}
