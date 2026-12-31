using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace UnityQA
{
    public class Paths
    {
        public string Project = "";
        public string Unity = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            @"Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe");
    }

    public partial class Launcher
    {
        static readonly Assembly Host = typeof(Launcher).Assembly;
        static readonly string Root = Path.GetDirectoryName(Host.Location);
        static readonly string Settings = GetSettingsPath();
        // Keep machine-specific paths outside the checkout and isolate different copies.
        static string GetSettingsPath()
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (String.IsNullOrEmpty(local)) throw new InvalidOperationException("로컬 앱 설정 폴더 확인 필요");
            using (var hash = System.Security.Cryptography.SHA256.Create())
            {
                var key = hash.ComputeHash(Encoding.UTF8.GetBytes(Root.ToUpperInvariant()));
                return Path.Combine(local, "UnityGameQA", "Launcher", BitConverter.ToString(key).Replace("-", "") + ".json");
            }
        }
        const string TimePattern = @"^\d{8}-\d{6}-\d{3}-[a-f0-9]{6}$";
        public readonly Window Window;
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(550) };
        readonly Stopwatch watch = new Stopwatch();
        readonly CheckBox show, assist, routeAssist, music;
        readonly ListBox suites, speed;
        readonly ComboBox subset;
        readonly ProgressBar bar;
        readonly Button run, folder, export;
        Paths paths = Report.Read<Paths>(Settings) ?? new Paths();
        Preset selected;
        string dir, editorLog, current, stage;
        bool busy, switching, wantShow = true, wantAssist = true, wantRoute = true;
        long readAt;
        int reached, resumed;
        bool waitingForRespawn;
        string logRemainder = "";

        [STAThread]
        public static void Main()
        {
            try
            {
                var app = new Application();
                var ui = new Launcher();
                app.Run(ui.Window);
            }
            catch (Exception ex) { MessageBox.Show(ex.GetBaseException().Message,"Unity QA 실행기"); }
        }

        T UI<T>(string id) where T:class { return (T)Window.FindName(id); }
        TextBlock Label(string id) { return UI<TextBlock>(id); }
        Button Btn(string id) { return UI<Button>(id); }
        TextBox Field(string id) { return UI<TextBox>(id); }
        public Launcher()
        {
            using (var stream = Host.GetManifestResourceStream("Launcher.xaml"))
                Window = (Window)XamlReader.Load(stream);
            Window.Height = Math.Min(Window.Height,SystemParameters.WorkArea.Height);
            Window.Width = Math.Min(Window.Width,SystemParameters.WorkArea.Width);
            show = UI<CheckBox>("ShowGame"); assist = UI<CheckBox>("Assist"); music = UI<CheckBox>("Music");
            routeAssist = UI<CheckBox>("RouteAssist");
            suites = UI<ListBox>("Suites"); subset = UI<ComboBox>("Subset"); bar = UI<ProgressBar>("Progress");
            speed = UI<ListBox>("Speed");
            speed.ItemsSource = Preset.Speeds.Select(Preset.SpeedLabel).ToArray();
            speed.SelectedIndex = 1;
            speed.SelectionChanged += delegate { if (speed.SelectedIndex < 0) speed.SelectedIndex = 1; };
            run = Btn("Run"); folder = Btn("Folder"); export = Btn("Export");
            suites.SelectionChanged += delegate { SelectGroup(); };
            subset.SelectionChanged += delegate { if (!switching && subset.SelectedItem != null) SelectTest(); };
            show.Click += delegate { wantShow = show.IsChecked == true; };
            assist.Click += delegate { wantAssist = assist.IsChecked == true; UpdateRouteOption(); };
            routeAssist.Click += delegate { wantRoute = routeAssist.IsChecked == true; };
            Btn("Settings").Click += delegate { Configure(true); };
            Btn("Cancel").Click += delegate { Configure(false); };
            Btn("Save").Click += delegate { SaveSettings(); };
            Btn("BrowseProject").Click += delegate {
                using (var dialog = new Forms.FolderBrowserDialog { Description = "Assets 폴더가 있는 Unity 프로젝트 선택", ShowNewFolderButton = false,
                        SelectedPath = Field("ProjectPath").Text })
                    if (dialog.ShowDialog() == Forms.DialogResult.OK) Field("ProjectPath").Text = dialog.SelectedPath;
            };
            Btn("BrowseEditor").Click += delegate {
                var dialog = new OpenFileDialog { Filter="Unity 에디터|Unity.exe", FileName = "Unity.exe" };
                if (dialog.ShowDialog(Window) == true) Field("UnityPath").Text = dialog.FileName;
            };
            folder.Click += delegate {
                try { if (Directory.Exists(dir)) Process.Start(new ProcessStartInfo(dir) {UseShellExecute=true}); else History(); }
                catch (Exception e) { MessageBox.Show(Window,e.Message,"결과 폴더"); }
            };
            Btn("Failures").Click += delegate { ShowFailures(); };
            run.Click += delegate { Launch(); };
            export.Click += delegate { SaveExcel(); };
            BindQase();
            tick.Tick += delegate { MonitorRun(); };
            Window.Closing += (s,e) => {
                if (busy) e.Cancel = MessageBox.Show(Window,"창을 닫아도 실행 중인 작업은 계속됩니다. 실행기를 닫을까요?",
                    "Unity QA",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No) != MessageBoxResult.Yes;
            };
            paths.Project = paths.Project ?? ""; paths.Unity = paths.Unity ?? "";
            UpdateProject();
            suites.SelectedIndex = 0;
            if (Problem(paths) != null) Configure(true);
        }

        void SelectGroup()
        {
            if (suites.SelectedIndex < 0) return;
            var items = Preset.Groups[suites.SelectedIndex];
            switching = true;
            subset.Visibility = items.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            subset.ItemsSource = items;
            subset.SelectedIndex = 0;
            switching = false;
            Label("Heading").Text = ((ListBoxItem)suites.SelectedItem).Content.ToString();
            SelectTest();
        }

        void UpdateRouteOption()
        {
            routeAssist.Visibility = selected.LegacyJourney ? Visibility.Visible : Visibility.Collapsed;
            routeAssist.IsEnabled = selected.LegacyJourney && assist.IsChecked == true;
            routeAssist.IsChecked = routeAssist.IsEnabled && wantRoute;
        }

        void SelectTest()
        {
            selected = (Preset)subset.SelectedItem;
            Label("Count").Text = selected.Count;
            Label("Description").Text = (selected.Model && !selected.LegacyJourney ? "구간별 ONNX  ·  " : "") + selected.Description;
            show.IsEnabled = selected.Play; show.IsChecked = selected.Play && wantShow;
            bool fixedConditions = selected.Suite=="Conditions" || selected.Suite=="All";
            assist.Content = fixedConditions ? "독립 기능 조작 보조 (고정)" : "조작 보조";
            assist.IsEnabled = selected.Model;
            assist.IsChecked = fixedConditions || (selected.Model && wantAssist);
            UpdateRouteOption();
            UI<Grid>("SpeedRow").Visibility = selected.Model ? Visibility.Visible : Visibility.Collapsed;
            music.Visibility = selected.Audio ? Visibility.Visible : Visibility.Collapsed;
            History();
        }

        static string Problem(Paths p)
        {
            if (String.IsNullOrWhiteSpace(p.Project) || !File.Exists(Path.Combine(p.Project, "ProjectSettings","ProjectVersion.txt")))
                return "Assets와 ProjectSettings가 들어 있는 프로젝트 폴더를 선택하세요.";
            if (!File.Exists(Path.Combine(p.Project, "Config","EllenQA","CaseCatalog.json")) ||
                !File.Exists(Path.Combine(p.Project,"Assets","Tests","PlayMode","GameViewSetup.cs")))
                return "QA 파일이 설치된 프로젝트를 선택하세요. 설치 방법은 Docs 폴더의 SetupGuide.md에서 확인할 수 있습니다.";
            if (!File.Exists(p.Unity) || !String.Equals(Path.GetFileName(p.Unity),"Unity.exe",StringComparison.OrdinalIgnoreCase))
                return "Unity 에디터가 설치된 폴더에서 Unity.exe를 선택하세요.";
            return null;
        }
        void Configure(bool open)
        {
            UI<Grid>("Config").Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            UI<Grid>("Main").IsEnabled = !open;
            if (!open) return;
            Field("ProjectPath").Text = paths.Project; Field("UnityPath").Text = paths.Unity;
            Label("ConfigError").Text = Problem(paths) ?? "";
            Field("ProjectPath").Focus();
        }
        void SaveSettings()
        {
            try
            {
                var p = new Paths {
                    Project=Path.GetFullPath(Field("ProjectPath").Text.Trim().Trim('"')).TrimEnd('\\'),
                    Unity=Path.GetFullPath(Field("UnityPath").Text.Trim().Trim('"'))
                };
                var problem = Problem(p);
                if (problem != null) { Label("ConfigError").Text = problem; return; }
                Directory.CreateDirectory(Path.GetDirectoryName(Settings));
                File.WriteAllText(Settings,new JavaScriptSerializer().Serialize(p),new UTF8Encoding(false));
                paths=p;
                Configure(false); UpdateProject(); History();
            }
            catch (Exception ex) { Label("ConfigError").Text = ex.Message; }
        }
        void UpdateProject()
        {
            string caption="프로젝트 미설정", version="";
            try
            {
                if (Problem(paths) == null)
                {
                    caption = Path.GetFileName(paths.Project);
                    var line = File.ReadLines(Path.Combine(paths.Project,@"ProjectSettings\ProjectVersion.txt")).FirstOrDefault();
                    if (line != null) version = "Unity " + line.Split(':').Last().Trim();
                }
            }
            catch (IOException) { }
            Label("Project").Text = caption;
            Label("Project").ToolTip = paths.Project;
            Label("Version").Text = version;
        }

        void SetStatus(string state, string detail)
        {
            var status=Label("Status");
            status.Text = state;
            status.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                state=="FAIL" || state=="ERROR" ? "#AF3C2C" : state=="INCOMPLETE" ? "#885910" : "#08735F"));
            Label("Detail").MaxHeight=45;
            Label("Detail").Text = detail; Label("Detail").ToolTip = detail;
        }
        string[] CurrentAllIds()
        {
            if (selected.Suite != "All") return null;
            var ids = Report.AllCaseIds(Path.Combine(Root,"Config","CaseCatalog.json"));
            if (ids==null) throw new InvalidDataException("Config 폴더의 CaseCatalog.json을 확인하세요.");
            return ids;
        }
        void History()
        {
            dir = null;
            needsOtherKeyPath = false;
            Btn("Failures").Visibility = Visibility.Collapsed;
            folder.IsEnabled = export.IsEnabled = false;
            UpdateQaseButton();
            Label("Stamp").Text = "실행 기록";
            SetStatus("대기 중","이 테스트의 실행 기록이 없습니다.");
            try
            {
                string root=Path.Combine(paths.Project,"TestResults");
                if (!Directory.Exists(root) || Problem(paths) != null) return;
                var allCaseIds=CurrentAllIds();
                foreach (string path in Directory.EnumerateDirectories(root).OrderByDescending(x=>x))
                {
                    if (!Regex.IsMatch(Path.GetFileName(path),TimePattern)) continue;
                    var report=Report.Read<Report>(Path.Combine(path,"summary.json"));
                    if (report == null || !report.Matches(selected,allCaseIds)) continue;
                    dir = path;
                    Present(report, history:true); break;
                }
            }
            catch (Exception ex) { SetStatus("확인 필요",ex.Message); }
        }
        void Present(Report report, bool history)
        {
            var time=File.GetLastWriteTime(Path.Combine(dir,"summary.json"));
            string label = history ? "최근 실행" : "실행 완료";
            bool shared = report.SharedJourney != null;
            Label("Stamp").Text=label+"   ·   "+time.ToString("yyyy.MM.dd  HH:mm")
                + (shared ? (report.caseStatuses==null ? "   ·   이전 연동 13건" : "   ·   best-9034.pt  1배속") :
                    report.suite=="Conditions" ? "   ·   구간별 모델과 지정 입력" :
                    report.suite=="Journey" && !selected.LegacyJourney ? "   ·   기존 메인 단독 실행" :
                    String.IsNullOrEmpty(report.playbackSpeed) ? "" :
                    report.suite=="All" ? "   ·   구간별 " + Preset.SpeedLabel(report.playbackSpeed) + " / 메인 1배" :
                    "   ·   자동 플레이 " + Preset.SpeedLabel(report.playbackSpeed));
            // History already lists the failure count or the reason for a failed journey.
            string status = history && (report.verdict=="FAIL" || report.verdict=="INCOMPLETE") ? "" : report.verdict;
            SetStatus(status, report.Describe(dir) + (report.routeAssist ? "  ·  이동 보조 켬" : ""));
            if ((shared || report.suite=="Conditions") && report.CanExport)
            {
                var detail = Label("Detail");
                detail.MaxHeight = 66;
                detail.ToolTip = detail.Text + "\n\n" + report.JourneyDetails();
                ToolTipService.SetShowDuration(detail,30000);
            }
            folder.IsEnabled = true;
            Btn("Failures").Visibility = Report.FailureFolders(dir).Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            export.IsEnabled = report.CanExport;
            needsOtherKeyPath = report.NeedsOtherKeyPath;
            UpdateQaseButton();
        }
        void OpenFailure(string path)
        {
            try
            {
                if (!Directory.Exists(path)) throw new DirectoryNotFoundException("실패 기록 폴더를 찾을 수 없습니다.");
                Process.Start(new ProcessStartInfo(path) { UseShellExecute=true });
            }
            catch (Exception ex) { MessageBox.Show(Window,ex.Message,"실패 기록"); }
        }
        void ShowFailures()
        {
            var button = Btn("Failures");
            var folders = Report.FailureFolders(dir);
            if (folders.Length == 0) { button.Visibility = Visibility.Collapsed; return; }
            if (folders.Length == 1) { OpenFailure(folders[0]); return; }
            var menu = new ContextMenu { PlacementTarget = button, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            foreach (var path in folders)
            {
                var item = new MenuItem { Header = Path.GetFileName(Path.GetDirectoryName(path)) + "   ·   " + Path.GetFileName(path) };
                item.Click += delegate { OpenFailure(path); };
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }
        void Lock(bool value)
        {
            busy = value;
            UI<Grid>("Options").IsEnabled = Btn("Settings").IsEnabled = suites.IsEnabled = !value;
            if (value) export.IsEnabled = false;
            Btn("QaseSettings").IsEnabled = !value;
            UpdateQaseButton();
        }

        static string Quote(string s)
        {
            if (String.IsNullOrEmpty(s) || s.IndexOfAny(new[]{'"','\n','\r'})>=0) throw new ArgumentException("파일 경로를 확인하세요.");
            return "\"" + s + "\"";
        }
        // Only fixed scripts and preset flags are executable. User paths stay individual -File arguments.
        static Task<int> Invoke(string script, string args, Action<string> output, StringBuilder errors)
        {
            var exe=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
            var file=Path.Combine(Root,"Tools",script);
            var start=new ProcessStartInfo(exe,"-NoLogo -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "+Quote(file)+" "+args)
            {
                WorkingDirectory=Root, UseShellExecute=false, CreateNoWindow=true,
                RedirectStandardOutput=true, RedirectStandardError=true,
                StandardOutputEncoding=Encoding.Default, StandardErrorEncoding=Encoding.Default
            };
            // Windows PowerShell 5.1 cannot load its built-in cmdlets from a PowerShell 7 module path.
            start.EnvironmentVariables["PSModulePath"]=Path.Combine(Path.GetDirectoryName(exe),"Modules");
            return Task.Run(delegate {
                using (var process=new Process { StartInfo=start })
                {
                    process.OutputDataReceived += (s,e) => { if (e.Data != null && output != null) output(e.Data); };
                    process.ErrorDataReceived += (s,e) => { if (e.Data != null && errors.Length<5000) errors.AppendLine(e.Data); };
                    process.Start(); process.BeginOutputReadLine(); process.BeginErrorReadLine();
                    process.WaitForExit();
                    return process.ExitCode;
                }
            });
        }
        string Results { get { return Path.Combine(paths.Project,"TestResults"); } }
        void Notice(string line)
        {
            var player = Regex.Match(line,@"^Journey player (\d+)$");
            if (player.Success && dir != null)
            {
                editorLog = Path.Combine(dir, "Journey", "Frozen", player.Groups[1].Value, "player.log");
                SetStatus("실행 중", "메인 시나리오 연동 테스트 9건   ·   1배속   ·   배경음악 켬");
                return;
            }
            var m=Regex.Match(line,@" RUNNING\s+.*[\\/](\d{8}-\d{6}-\d{3}-[a-f0-9]{6})[\\/]summary\.json\s*$");
            if (m.Success)
            {
                dir=Path.Combine(Results,m.Groups[1].Value);
                folder.IsEnabled = Directory.Exists(dir);
            }
            m=Regex.Match(line,@"^([a-zA-Z0-9_-]+) starting\s+");
            if (m.Success && dir!=null)
            {
                current=m.Groups[1].Value;
                editorLog=Path.Combine(dir,current,"Editor.log"); readAt=0; stage=null; reached=0;
                resumed=0; waitingForRespawn=false; logRemainder="";
                SetStatus("실행 중","Unity 준비 중   ·   "+current);
            }
        }
        void MonitorRun()
        {
            Label("Stamp").Text="실행 시간   ·   "+watch.Elapsed.ToString(@"hh\:mm\:ss")
                + (current == "Journey" && !selected.LegacyJourney ? "   ·   best-9034.pt  1배속" :
                   selected.Model ? "   ·   자동 플레이 " + speed.SelectedItem : "");
            if (editorLog==null || !File.Exists(editorLog)) return;
            try
            {
                using (var file=new FileStream(editorLog,FileMode.Open,FileAccess.Read,FileShare.ReadWrite | FileShare.Delete))
                {
                    if (file.Length==readAt) return;
                    if (file.Length<readAt) { readAt=0; resumed=0; waitingForRespawn=false; logRemainder=""; }
                    file.Position=current=="Journey" ? readAt : Math.Max(readAt, file.Length-262144);
                    using (var reader=new StreamReader(file))
                    {
                        string text=logRemainder+reader.ReadToEnd(); readAt=file.Position;
                        int lastLine=text.LastIndexOf('\n')+1;
                        logRemainder=text.Substring(lastLine);
                        text=text.Substring(0,lastLine);
                        foreach (Match m in Regex.Matches(text,@"ELLEN_QA (?:ORIGINAL \S*/|SELECT |INPUT stage=)(Zone\d)"))
                            stage=m.Groups[1].Value;
                        foreach (Match m in Regex.Matches(text,@"ELLEN_QA REACHED (\d+) "))
                            reached=Int32.Parse(m.Groups[1].Value)+1;
                        foreach (Match m in Regex.Matches(text,@"(?m)^ZERO scene=(\d+) "))
                            stage="Zone"+m.Groups[1].Value;
                        foreach (Match m in Regex.Matches(text,@"(?m)^ZERO gate=(\d+) "))
                            reached=Int32.Parse(m.Groups[1].Value)+1;
                        // Only legacy runs log these events live. Final counts come from the completed summary.
                        if (selected.LegacyJourney || current!="Journey")
                        {
                            foreach (Match m in Regex.Matches(text,@"ELLEN_QA (RESPAWNING|RESUMED_INPUT) "))
                            {
                                waitingForRespawn=m.Groups[1].Value=="RESPAWNING";
                                if (!waitingForRespawn) resumed++;
                            }
                        }
                    }
                }
                if (stage!=null)
                {
                    string where=stage.Insert(4," ");
                    SetStatus("실행 중",current=="Journey"
                        ? selected.JourneyProgress(where,reached,waitingForRespawn,resumed)
                        : where+(waitingForRespawn ? " 복귀 대기 중" : " 진행 중")+"   ·   "+current);
                }
            }
            catch (IOException) { } // Unity may be opening or flushing the file.
            catch (UnauthorizedAccessException) { }
        }
        async void Launch()
        {
            if (busy) return;
            if (Problem(paths)!=null) { Configure(true); return; }
            if (File.Exists(Path.Combine(paths.Project,@"Temp\UnityLockfile")))
            {
                MessageBox.Show(Window,"Unity에서 이 프로젝트를 닫은 후 다시 실행하세요.","프로젝트 사용 중");
                return;
            }
            if (selected.Suite=="All" && MessageBox.Show(Window,"전체 57건을 실행할까요? Unity 에디터가 여러 번 열리고 닫히며 시간이 걸립니다.",
                    "전체 테스트",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes) return;
            string args="-ProjectPath "+Quote(paths.Project)+" -Unity "+Quote(paths.Unity)+" "
                +selected.Options(show.IsChecked==true,assist.IsChecked==true,music.IsChecked==true,speed.SelectedIndex,routeAssist.IsChecked==true);
            Lock(true);
            dir = editorLog = current = null; folder.IsEnabled = false;
            Btn("Failures").Visibility = Visibility.Collapsed;
            Label("RunLabel").Text="테스트 실행 중";
            SetStatus("실행 중","테스트 준비 중");
            watch.Restart(); MonitorRun(); tick.Start();
            bar.Visibility=Visibility.Visible; bar.IsIndeterminate=true;
            try
            {
                var errors=new StringBuilder();
                int code=await Invoke("Run-QA.ps1",args, line=>Window.Dispatcher.Invoke(()=>Notice(line)),errors);
                // FAIL also returns a nonzero exit code. The summary distinguishes it from a launch error.
                var report=dir==null ? null : Report.Read<Report>(Path.Combine(dir,"summary.json"));
                if (report!=null && report.Finished && report.suite==selected.Suite)
                {
                    if ((selected.Suite=="All" || selected.Suite=="Journey" || selected.Suite=="Conditions") && !report.Matches(selected,CurrentAllIds()))
                        throw new InvalidDataException("선택한 테스트와 실행 기록의 모델 또는 TC 목록이 다릅니다.");
                    Present(report, history:false);
                }
                else
                {
                    Label("Stamp").Text="실행 중단";
                    SetStatus("ERROR",errors.Length>0 ? errors.ToString().Trim() : "실행 결과가 없습니다. 종료 코드 "+code);
                }
            }
            catch(Exception ex) { SetStatus("ERROR",ex.GetBaseException().Message); }
            finally
            {
                tick.Stop(); watch.Stop();
                bar.Visibility=Visibility.Collapsed; bar.IsIndeterminate=false;
                Lock(false);
                Label("RunLabel").Text="테스트 실행";
            }
        }
        async void SaveExcel()
        {
            if (busy || dir==null) return;
            var dialog=new SaveFileDialog { Filter="Excel 통합 문서|*.xlsx", DefaultExt=".xlsx",
                FileName="TestCases_"+selected.Suite+(selected.LegacyJourney ? "_Legacy" : "")+"_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+".xlsx",
                InitialDirectory=dir, Title="이번 실행 결과 저장 · 미실행 TC는 Incomplete" };
            if (dialog.ShowDialog(Window)!=true) return;
            if (File.Exists(dialog.FileName)) { MessageBox.Show(Window,"기존 파일을 유지하려면 새 파일 이름을 입력하세요.","엑셀 결과 저장"); return; }
            Lock(true);
            export.Content="저장 중";
            try
            {
                var errors=new StringBuilder();
                string args="-SummaryPath "+Quote(Path.Combine(dir,"summary.json"))+" -OutputPath "+Quote(dialog.FileName)
                    +selected.JourneyExportOption;
                var code=await Invoke("Export-QAResult.ps1",args,null,errors);
                if (code!=0 || !File.Exists(dialog.FileName)) throw new IOException("결과 파일을 저장하지 못했습니다.\n"+errors);
                MessageBox.Show(Window,"테스트 결과를 저장했습니다.\n"+dialog.FileName,"엑셀 결과 저장");
            }
            catch (Exception ex) { MessageBox.Show(Window,ex.GetBaseException().Message,"엑셀 저장 오류"); }
            finally { export.IsEnabled=true; Lock(false); export.Content="엑셀 결과 저장"; }
        }
    }
}
