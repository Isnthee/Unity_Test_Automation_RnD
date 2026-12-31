# Qase에 Unity 테스트 결과 등록

Windows 실행기 또는 Unity 에디터의 **Tools → QA Automation**에서 완료한 테스트를 선택해 Qase Cloud에 등록. 테스트 실행과 엑셀 저장만으로는 Qase에 전송하지 않음

## 처음 한 번 설정

1. [Qase](https://app.qase.io/) 로그인 후 **Projects → Create New Project**에서 개인용 프로젝트 생성
   - [프로젝트 설정 안내](https://docs.qase.io/en/articles/5563706-projects) · 이름 `Unity Game QA`, 코드 `UGQA`, 접근 범위 **Private → Don't add members**
2. [API Tokens](https://app.qase.io/user/api/token)에서 **Create a new API token** 선택 후 용도를 알아볼 수 있는 이름으로 토큰 발급
   - 토큰은 발급 시 한 번만 표시. 발급 계정에 대상 프로젝트의 TC 및 테스트 실행 기록 생성·조회 권한 필요. [Qase 인증 안내](https://docs.qase.io/en/articles/6664958-qase-api)
3. [Windows 실행기](SetupGuide.md#windows-실행기) 오른쪽 위 **Qase 설정**에서 프로젝트 코드와 API 토큰 입력 후 **저장**
   - 설정은 PC에만 저장. 인증과 권한 확인은 실행 기록 등록 시 진행
4. Unity 에디터의 **경로 및 연동 설정 → Qase 프로젝트 코드**에 동일한 코드 입력
   - API 토큰은 Windows 실행기에 저장한 값 사용

- **토큰 보관** · 현재 Windows 사용자 기준으로 DPAPI 암호화 후 `%LOCALAPPDATA%\UnityGameQA\Qase\account.json`에 저장. 채팅, Git, 명령행에 토큰 입력 금지
- **PC 연결 설정 삭제** · 실행기에서 **저장된 설정 삭제** 선택
- **토큰 폐기** · Qase의 API Tokens에서 해당 토큰의 **Revoke** 선택

## 실행 기록 등록

1. Windows 실행기의 **최근 실행** 또는 Unity 에디터의 **실행 결과**나 **이전 기록**에서 등록할 기록 확인
2. **Qase 등록** 선택 후 프로젝트 코드와 실행 폴더명 확인 후 전송
3. Qase 일괄 처리 중에는 일시적으로 Untested로 표시될 수 있어 실행기에서 약 3분간 결과 조회. 등록 완료 후 Test Run 번호와 첨부 파일 개수 확인
4. Windows 실행기에서 **Qase 열기** 선택 또는 Qase의 **Test Runs**에서 실행 폴더명으로 검색

등록할 Test Run에는 선택한 실행에 포함된 TC만 반영. 전체 테스트는 [엑셀 명세서](TestCases.xlsx)와 같은 다섯 개 스위트로 구분

| 실행 범위 | 등록 건수 | 집계 기준 |
|---|---:|---|
| [메인 시나리오 연동 테스트](SetupGuide.md#메인-시나리오-연동-테스트) | 9 | 최종 모델의 완주 결과 1건과 같은 플레이에서 확인한 기능 8건 |
| [독립 기능 테스트](SetupGuide.md#독립-기능-테스트) | 4 | 모델 없이 가상 키보드로 PlayMode 5회 실행 |
| [전체 테스트](SetupGuide.md#일반-tc-전체-실행) | 57 | 단위 8건, 기능 18건, 메인 시나리오 연동 9건, 독립 기능 4건, 테스트 환경 및 자동화 코드 검증 18건 |

| 항목 | Qase에서 확인할 내용 |
|---|---|
| PM-03 | 독립 기능 테스트와 전체 테스트에서 첫 방문 획득(`KeyFirst`) 및 재방문 획득(`KeyReturn`) 결과를 코멘트에 함께 기록. 두 경로 모두 통과해야 Pass |
| AI-04·05·08 | 각각 재방문 시 열쇠 획득, 발판 탑승 후 대기, 추락 후 재시도 조건과 실행 결과 확인 |
| TC-BOX-001 | 상자 조작 재현 3회를 한 건으로 집계. 한 번이라도 실패하면 Fail |
| E2E-01 | 최종 모델 `best-9034.pt`로 실행한 메인 시나리오 결과 |
| 실행 시간 | Unity XML 기준. 연동 기능 8건의 플레이 시간은 E2E-01에만 반영. 독립 기능은 TC별 실행 시간 반영 |

- **미완료** · 연동 검증 중 필요한 조건이 발생하지 않은 항목은 엑셀 Incomplete, Qase Skipped로 구분
- **구간별 단독 실행** · TC별 입력 방식은 해당 Test Run의 코멘트에서 확인. Windows 실행기에서 PM-03의 한 경로만 통과한 기록은 등록 불가. 한 경로라도 실패하면 Fail로 등록 가능
- **등록 제외** · 실행 중단, 이전 모델 비교, 결함 주입 실험, 실행 오류가 있는 기록
- **Fail 처리** · 테스트 결과만 등록. 게임 결함 자동 등록은 제외

## 실패 기록 첨부

Qase의 해당 Test Run에서 **Fail로 기록된 TC의 실행 결과** 선택. 여러 회차를 한 건으로 집계한 경우 파일명으로 회차 구분

**첨부 예시** · 상자 조작 3회 중 2회차만 실패한 경우

| 파일명 | 내용 |
|---|---|
| `TC-BOX-001_Box2_failure.png` | 씬 정리 전 게임 화면 |
| `TC-BOX-001_Box2_before.png` | 실패 직전 게임 화면 |
| `TC-BOX-001_Box2_error.txt` | 실패 메시지, 기대값과 실제값, 스크립트명과 줄 번호, 발생한 Unity 오류 |

실패한 회차에 저장된 파일만 전송. EditMode는 로그만 첨부. 캡처 기능 도입 전 실행은 첨부 파일 없음. Pass, Blocked, 진단용 실행의 파일은 전송 대상에서 제외

- **오류 로그** · 로컬 `error.log`에서 전송용 텍스트 생성. 콘솔 전체 출력은 제외하고 스택 추적의 PC 경로에서 파일명과 줄 번호만 추출. 토큰·비밀번호 등 지정된 패턴이 포함된 문장은 마스킹 처리
- **스크린샷** · 게임 카메라가 저장한 원본 PNG를 사용하므로 외부 공유 전 **실패 기록**에서 화면 내용 확인

## 전송과 확인 절차

- **실행 결과 대조** · [엑셀 집계와 공통으로 쓰는 코드](../Tools/Get-QACaseResults.ps1)로 실행 요약, 개별 기록, Unity XML 대조. [TC 원본](TestCases.xlsx)에서 명세 불러오기
- **TC 등록** · Qase에 없는 테스트 스위트와 TC만 생성. Qase 번호와 구분할 수 있도록 TC 제목 앞에 `[PM-03]`과 같이 기존 ID 표시. 실행 결과를 등록해도 기존 TC의 사전 조건, 절차와 기대 결과는 유지
- **Test Run 등록** · 실행 폴더별로 Test Run 1개 생성. 실패 기록을 [Qase 첨부 API](https://developers.qase.io/reference/upload-attachment)에 업로드한 뒤 반환된 파일 식별자를 [해당 TC 결과](https://developers.qase.io/reference/create-result-bulk)에 연결
- **등록 결과 대조** · 실행 종료 후 TC별 결과와 첨부 파일 개수, 파일명, 크기, 식별자를 서버 기록과 비교
- **중복 등록 방지** · 같은 프로젝트에 같은 기록을 다시 등록할 때는 기존 실행 조회. 등록 이력은 `%LOCALAPPDATA%\UnityGameQA\Qase\receipts`에 저장

[Qase API 연동 코드](../Tools/QaseApi.ps1) · [등록 진입점](../Tools/Publish-Qase.ps1) · [전송 데이터 생성](../Tools/QasePlan.ps1)

### 이전 테스트 분류를 사용하는 프로젝트

기존 Qase 번호와 실행 이력을 유지하려면 TC를 새로 만들지 않고 아래 기준으로 이동. 대상 스위트 이름은 `Unity QA · ` 뒤에 엑셀 시트명 사용

| 대상 스위트 | 이동할 TC |
|---|---|
| Unity QA · 메인 시나리오 연동 테스트 | E2E-01, PM-01, PM-02, PM-06, AI-01, AI-02, AI-03, AI-06, AI-07 |
| Unity QA · 독립 기능 테스트 | PM-03, AI-04, AI-05, AI-08 |

이동 후 [TC 명세서](TestCases.xlsx)와 대조해 기존 TC의 사전 조건·절차·기대 결과 수정. 재등록 시 기존 명세는 자동 변경되지 않음

- **메인 시나리오 연동** · E2E-01은 실행기의 메인 시나리오 연동 테스트 선택. AI-06은 같은 플레이에서 사격 보조 없이 진행
- **독립 기능** · PM-03은 Zone 2 첫 방문과 재방문 경로를 별도로 실행. Zone 3에서 무기 2종과 Key2 지급. AI-05는 발판 탑승 후 약 0.64초간 모든 키 해제. AI-08은 Zone 4 입구에서 무기와 열쇠 지급
- **테스트 환경 및 자동화 코드 검증** · EM-05는 [씬 전환 샘플 3건](../Config/TransitionSamples.json)으로 정상·누락·순서 오류 확인

## 문제가 생기면

| 증상 | 확인할 내용 |
|---|---|
| 등록 버튼 비활성화 | 최근 실행 결과가 PASS, FAIL, INCOMPLETE 중 하나인지 확인. 실행 중이거나 이전 모델 비교를 선택한 경우 등록 불가. PM-03 한 경로만 통과한 경우 독립 기능 테스트 또는 전체 테스트 실행 |
| 인증 또는 접근 실패 | 프로젝트 코드, API 토큰의 유효성, 발급한 계정의 프로젝트 접근 및 작성 권한 확인 |
| 요청 한도 초과 | Qase 사용량 확인 후 같은 실행에서 다시 등록 |
| 기존 항목과 충돌 | TC ID 중복 여부와 제목 또는 스위트 변경 여부 확인 |
| 첨부 실패 | 해당 회차의 `Failures` 폴더에 파일이 있는지, Qase 업로드 권한과 남은 저장 공간이 충분한지 확인 |
| 첨부 확인 실패 | Test Run의 실패 TC에서 파일명과 개수 확인. 등록 도중 로컬 파일 변경 또는 첨부 파일 불일치 시 완료 처리 보류 |
| 등록 후 결과 확인 실패 | 해당 Test Run의 처리 상태 확인 후 처리 완료 시 같은 기록으로 다시 조회. 전송 중 연결이 끊겨 등록 여부가 불분명할 때는 중복 방지를 위해 확인 전 재전송 보류 |

## 계정 없이 검사

[PowerShell 준비](SetupGuide.md#powershell-준비) 후 저장소 최상위에서 실행. Unity 프로젝트와 Qase 계정은 불필요

### 로컬 연동 검사

Windows에서 Python 3으로 [연동 검사](../Tools/Test-Qase.py) 실행. 임시 폴더에 샘플을 자동 생성하고 테스트용 토큰과 로컬 모의 서버(`127.0.0.1`)로 등록 절차 검증

아래 명령은 저장소의 [QA 전용 Python](SetupGuide.md#메인-시나리오-연동-테스트) 기준. 별도 Python 3을 사용할 경우 `.\.venv\Scripts\python.exe` 대신 `python` 사용 가능. 연동 검사에는 NumPy와 PyTorch 불필요

```powershell
.\.venv\Scripts\python.exe -B .\Tools\Test-Qase.py
```

- **집계** · 이전 실행 방식의 샘플(Unity 테스트 60회)을 TC 57건으로 집계. 상자 조작 2회차만 실패로 설정해 Pass 56건, Fail 1건 확인
- **첨부** · 실패 회차에만 테스트용 PNG 2개와 오류 로그 1개 연결. 파일 내용과 식별자, 로그 마스킹, 첨부 누락 검출 확인
- **재등록** · 같은 기록을 다시 전송하거나 요청 한도 초과 후 재시도할 때 중복 등록 여부 확인

### 전송 항목 미리보기

[샘플 생성 도구](../Tools/New-QASample.ps1)로 새 임시 폴더에 검사 자료 생성. `-Preview`로 TC별 전송 항목을 로컬에서 확인. **샘플은 실제 Qase 프로젝트에 등록 불가**

```powershell
$sample = Join-Path $env:TEMP ("QA-Sample-" + [guid]::NewGuid().ToString('N'))
.\Tools\New-QASample.ps1 -OutputDirectory $sample
$report = Join-Path $sample 'All\summary.json'
$plan = .\Tools\Publish-Qase.ps1 -SummaryPath $report -Preview | ConvertFrom-Json
$plan | Select-Object synthetic, attempts, passed, failed
$plan.cases | Select-Object key, status, time_ms, attachments
```

### 직접 실행한 결과로 검사

전체 테스트(`All`), 메인 시나리오 연동 테스트(`Journey`), 독립 기능 테스트(`Conditions`), 상자 조작 3회(`Box`) 중 한 묶음의 `summary.json` 경로 지정. `--summary` 사용 시에도 로컬 모의 서버로만 전송

```powershell
$report = (Read-Host 'summary.json 전체 경로').Trim().Trim('"')
.\.venv\Scripts\python.exe -B .\Tools\Test-Qase.py --summary $report
```
