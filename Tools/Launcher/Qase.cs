using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace UnityQA
{
    // Only the DPAPI ciphertext is serialized. The uploader decrypts it as the same Windows user.
    public sealed class QaseAccount
    {
        public string project, token;
        internal static readonly string FileName = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"UnityGameQA\Qase\account.json");

        public static bool ValidProject(string code)
        {
            return code != null && Regex.IsMatch(code, @"\A[A-Z0-9]{2,10}\z");
        }
        internal static QaseAccount Read()
        {
            var account = Report.Read<QaseAccount>(FileName);
            return account != null && ValidProject(account.project) &&
                !String.IsNullOrWhiteSpace(account.token) ? account : null;
        }
        internal static string Protect(string secret)
        {
            var bytes = Encoding.UTF8.GetBytes(secret);
            try { return Convert.ToBase64String(ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser)); }
            finally { Array.Clear(bytes, 0, bytes.Length); }
        }
        internal void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FileName));
            var tmp = FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
                if (File.Exists(FileName)) File.Replace(tmp, FileName, null);
                else File.Move(tmp, FileName);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
    }

    public partial class Launcher
    {
        string qaseDirectory, qaseDashboard;
        bool needsOtherKeyPath;
        QaseAccount savedAccount;

        void BindQase()
        {
            Btn("QaseSettings").Click += delegate { ConfigureQase(true); };
            Btn("QaseCancel").Click += delegate { ConfigureQase(false); };
            Btn("QaseSave").Click += delegate { SaveQase(); };
            Btn("QaseForget").Click += delegate { ForgetQase(); };
            Btn("QaseTokenLink").Click += delegate { OpenQase("https://app.qase.io/user/api/token"); };
            Btn("QasePublish").Click += delegate { PublishQase(); };
        }
        void ConfigureQase(bool open)
        {
            UI<PasswordBox>("QaseToken").Clear();
            UI<Grid>("QaseConfig").Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            UI<Grid>("Main").IsEnabled = !open;
            if (!open) { savedAccount = null; UpdateQaseButton(); return; }
            savedAccount = QaseAccount.Read();
            Field("QaseProject").Text = savedAccount == null ? "" : savedAccount.project;
            Label("QaseTokenHint").Text = savedAccount == null ?
                "Qase의 API Tokens에서 발급한 토큰을 입력하세요." : "새 토큰을 입력하지 않으면 저장된 토큰을 유지합니다.";
            Btn("QaseForget").Visibility = File.Exists(QaseAccount.FileName) ? Visibility.Visible : Visibility.Collapsed;
            Label("QaseError").Text = "";
            Field("QaseProject").Focus();
        }
        void SaveQase()
        {
            string code = Field("QaseProject").Text.Trim().ToUpperInvariant();
            if (!QaseAccount.ValidProject(code))
            {
                Label("QaseError").Text = "프로젝트 코드는 영문 또는 숫자 2~10자로 입력하세요.";
                Field("QaseProject").Focus();
                return;
            }
            var input = UI<PasswordBox>("QaseToken");
            var secret = input.Password.Trim();
            if ((secret.Length == 0 && savedAccount == null) || Regex.IsMatch(secret, @"[^\x21-\x7e]"))
            {
                Label("QaseError").Text = "Qase에서 발급한 API 토큰을 입력하세요.";
                input.Focus();
                return;
            }
            try
            {
                new QaseAccount { project = code, token = secret.Length > 0 ?
                    QaseAccount.Protect(secret) : savedAccount.token }.Save();
                qaseDirectory = qaseDashboard = null;
                ConfigureQase(false);
            }
            catch (Exception)
            {
                Label("QaseError").Text = "Qase 설정을 저장하지 못했습니다. Windows 계정과 폴더 쓰기 권한을 확인하세요.";
            }
            finally { input.Clear(); }
        }
        void ForgetQase()
        {
            if (MessageBox.Show(Window, "이 PC에 저장한 Qase 설정을 삭제할까요?\n토큰 자체는 Qase에서 별도로 폐기할 수 있습니다.",
                "Qase 설정 삭제", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            try
            {
                File.Delete(QaseAccount.FileName);
                qaseDirectory = qaseDashboard = null;
                ConfigureQase(false);
            }
            catch (Exception) { Label("QaseError").Text = "이 PC에 저장한 Qase 설정을 삭제하지 못했습니다."; }
        }
        void OpenQase(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception) { MessageBox.Show(Window, "브라우저에서 다음 주소를 열어 주세요.\n" + url, "Qase"); }
        }
        void UpdateQaseButton()
        {
            var button = Btn("QasePublish");
            bool legacy = selected != null && selected.LegacyJourney;
            bool published = dir != null && dir == qaseDirectory && qaseDashboard != null;
            button.IsEnabled = !busy && export.IsEnabled && !legacy && !needsOtherKeyPath;
            button.Content = published ? "Qase 열기" : "Qase 등록";
            button.ToolTip = legacy ? "이전 모델 비교 결과는 엑셀로 저장할 수 있습니다." :
                needsOtherKeyPath ? "독립 기능 테스트 또는 전체 테스트에서 첫 방문과 재방문 두 경로를 함께 실행하세요." :
                published ? "등록한 Qase 테스트 실행 결과 열기" :
                "선택한 실행 결과와 실패 회차별 스크린샷 및 오류 로그를 Qase에 등록합니다.";
        }
        static string QaseErrorMessage(string code)
        {
            switch (code)
            {
                case "CONFIG": return "Qase 설정에서 프로젝트 코드와 API 토큰을 다시 저장하세요.";
                case "PROJECT_CHANGED": return "대상 프로젝트가 변경됐습니다. Qase 설정을 다시 확인하세요.";
                case "INVALID_BATCH": return "테스트 결과가 누락됐거나 등록할 수 없는 실행입니다. 결과 폴더를 확인하세요.";
                case "INCOMPLETE": return "등록 가능한 결과가 없습니다. PM-03 단독 실행은 첫 방문과 재방문 두 경로의 결과가 모두 필요합니다.";
                case "AUTH": return "인증에 실패했습니다. Qase 설정에서 API 토큰을 교체하세요.";
                case "FORBIDDEN": return "프로젝트 접근 및 테스트 케이스와 실행 결과 등록 권한을 확인하세요.";
                case "NOT_FOUND": return "Qase 프로젝트 또는 실행 기록을 찾을 수 없습니다. 프로젝트 코드를 확인하세요.";
                case "RATE_LIMIT": return "Qase 요청 또는 결과 등록 한도에 도달했습니다. 사용량을 확인한 뒤 다시 시도하세요.";
                case "NETWORK": return "Qase 연결에 실패했습니다. 네트워크 상태를 확인하세요.";
                case "CONFLICT": return "Qase의 기존 항목과 실행 기록이 일치하지 않습니다. 중복된 TC나 실행 기록을 확인하세요.";
                case "VERIFY": return "Qase에 등록된 결과를 확인하지 못했습니다. 해당 프로젝트의 실행 기록을 확인하세요.";
                case "ATTACHMENT": return "실패 기록을 첨부하지 못했습니다. 해당 회차의 파일과 Qase 업로드 권한을 확인하세요.";
                case "ATTACHMENT_VERIFY": return "Qase에 등록된 첨부 파일을 확인하지 못했습니다. 해당 Test Run에서 실패한 TC의 첨부 파일을 확인하세요.";
                case "BUSY": return "다른 등록 작업이 진행 중입니다. 완료 후 다시 시도하세요.";
                default: return "등록을 확인하지 못했습니다. Qase 설정과 실행 도구를 확인하세요.";
            }
        }
        // Older publishers return no attachment count. Do not claim they verified files.
        static Match QaseReceipt(string output)
        {
            return Regex.Match(output,
                @"(?m)^QASE_VERIFIED run_id=([1-9][0-9]*) total=([0-9]+) passed=([0-9]+) failed=([0-9]+) blocked=([0-9]+) project=([A-Z0-9]{2,10})(?: attachments=([0-9]+))?(?: skipped=([0-9]+))?\r?$");
        }
        async void PublishQase()
        {
            if (busy || dir == null || !Btn("QasePublish").IsEnabled) return;
            if (dir == qaseDirectory && qaseDashboard != null) { OpenQase(qaseDashboard); return; }
            var account = QaseAccount.Read();
            if (account == null) { ConfigureQase(true); return; }
            var batchDirectory = dir;
            var project = account.project;
            var report = Report.Read<Report>(Path.Combine(batchDirectory,"summary.json"));
            bool shared = report != null && report.SharedJourney != null;
            string prompt = "Qase의 " + project + " 프로젝트에 다음 결과를 등록할까요?\n\n" +
                selected.Title + "\n" + Path.GetFileName(batchDirectory) +
                "\n\n없는 TC는 이름, 사전 조건, 절차 및 기대 결과를 포함해 생성합니다." +
                "\n실행 결과, 소요 시간과 실패 내용을 전송합니다." +
                (shared ? "\n연동 검증의 플레이 시간은 메인 시나리오에만 반영합니다. 미완료 항목은 Skipped로 등록합니다." : "") +
                "\n실패한 회차마다 저장된 직전·실패 화면과 민감 정보를 가린 오류 로그를 첨부합니다.";
            if (MessageBox.Show(Window, prompt, "Qase 결과 등록", MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            Lock(true);
            Btn("QasePublish").Content = "등록 중";
            bar.IsIndeterminate = true;
            bar.Visibility = Visibility.Visible;
            try
            {
                var output = new StringBuilder();
                var errors = new StringBuilder();
                string args = "-SummaryPath " + Quote(Path.Combine(batchDirectory, "summary.json")) +
                    " -ExpectedProject " + project;
                int exitCode = await Invoke("Publish-Qase.ps1", args,
                    line => { if (line.StartsWith("QASE_", StringComparison.Ordinal)) output.AppendLine(line); }, errors);
                var verified = QaseReceipt(output.ToString());
                if (exitCode != 0 || !verified.Success || verified.Groups[6].Value != project)
                {
                    var error = Regex.Match(output.ToString() + "\n" + errors, @"\bQASE_ERROR ([A-Z_]+)\b");
                    MessageBox.Show(Window, QaseErrorMessage(error.Groups[1].Value), "Qase 등록 확인", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                var result = verified.Groups;
                qaseDirectory = batchDirectory;
                qaseDashboard = "https://app.qase.io/run/" + project + "/dashboard/" + result[1].Value;
                MessageBox.Show(Window, project + "  ·  Test Run #" + result[1].Value + "\n" +
                    "총 " + result[2].Value + "건   ·   Pass " + result[3].Value + "   ·   Fail " + result[4].Value +
                    "   ·   Blocked " + result[5].Value +
                    (result[8].Success ? "   ·   Skipped " + result[8].Value : "") +
                    (result[7].Success ? "\n첨부 파일 " + result[7].Value + "개" : "") +
                    "\n\n‘Qase 열기’에서 상세 결과를 확인할 수 있습니다.", "Qase 결과 확인 완료");
            }
            catch (Exception) { MessageBox.Show(Window, QaseErrorMessage("API"), "Qase 등록 확인"); }
            finally
            {
                bar.Visibility = Visibility.Collapsed;
                bar.IsIndeterminate = false;
                export.IsEnabled = true;
                Lock(false);
            }
        }
    }
}
