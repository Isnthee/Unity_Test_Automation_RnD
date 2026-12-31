# 설치와 실행

| 확인하려는 내용 | 필요한 환경 | 시작점 |
|---|---|---|
| 테스트 항목과 검증 방법 | 브라우저 | [테스트 구성](#테스트-구성) |
| 원본 게임에서 테스트 실행 | Windows, PowerShell, Unity, 2D Game Kit | [Unity에서 실행](#unity에서-실행) |
| 설치한 프로젝트에서 테스트 선택 | Unity 에디터 또는 Windows와 .NET Framework 4.8 | [Unity 에디터 실행기](#unity-에디터-실행기) · [Windows 실행기](#windows-실행기) |
| 메인 시나리오 또는 전체 테스트 실행 | 위 Unity 환경에 Python, NumPy, PyTorch 추가 | [최종 모델 환경 준비](#메인-시나리오-연동-테스트) |
| 직접 실행한 결과를 TC별로 집계 | Windows, PowerShell | [엑셀 결과본 만들기](#엑셀-결과본-만들기) |
| Unity 없이 자동화 도구 검사 | Windows, PowerShell | [샘플로 집계 확인](#샘플로-집계-확인) · [기록 검사](#기록-검사) |

## 테스트 구성

[TC 명세서 57건](TestCases.xlsx) · [테스트 범위와 통과 기준](TestStrategy.md) · [TC별 테스트 코드](../Config/CaseCatalog.json)

- **[기능 테스트 18건](TestStrategy.md#기능-테스트)** · 열쇠 보유 조건, 피격과 부활, [키 입력 재생](../Assets/AIAutomation/GameplayReplay.cs) 후 게임 반응 등 확인
- **[메인 시나리오 연동 테스트 9건](TestStrategy.md#메인-시나리오-연동-테스트)** · [최종 모델로 16구간을 연속 플레이](../Assets/Tests/PlayMode/FinalJourneyTests.cs)하며 메인 시나리오 1건과 진행 중 기능 8건 확인
- **[독립 기능 테스트 4건](#독립-기능-테스트)** · 구간별 모델과 지정 입력으로 열쇠 획득 시점, 발판 탑승, 추락 후 재시도 조건 재현
- **결함 재현 및 검출** · [상자 조작 불능 재현](#상자-조작-불능-재현) · [Key1 소실 검출](#key1-소실-검출)

## PowerShell 준비

기록 검사와 Unity 실행에 Windows PowerShell 5.1 또는 PowerShell 7 사용

1. Git으로 저장소 복제 또는 ZIP 다운로드 후 압축 해제
2. 탐색기에서 `Build-Launcher.cmd`와 `Tools`가 있는 저장소 최상위 폴더를 열고 주소창에 `powershell` 입력 후 Enter 키 누르기
3. 아래 명령의 결과가 `True`인지 확인. `False`인 경우 저장소 폴더로 이동 후 재확인
4. 이후 명령은 같은 창에서 한 블록씩 실행. `.\`는 이 저장소 폴더 기준

```powershell
Test-Path -LiteralPath .\Tools\Install.ps1
```

| 경로 | 위치 및 용도 |
|---|---|
| 저장소 폴더 | `Build-Launcher.cmd`, `Tools`, `Docs`, `ReinforcementLearning`이 있는 폴더. 실행기 빌드와 PowerShell 명령 실행 |
| 게임 프로젝트 폴더 | Unity에서 연 2D Game Kit의 `Assets`, `Packages`, `ProjectSettings`가 있는 폴더. [설치 미리보기](#2-설치-미리보기)에서 `$project`로 지정 |
| 실행 결과 폴더 | 게임 프로젝트의 `TestResults` 아래 실행별로 생성. 각 폴더의 `summary.json`에서 결과 확인 |

경로 입력 시 탐색기에서 파일이나 폴더 선택 후 **경로로 복사** 사용. 큰따옴표가 있어도 그대로 붙여넣기 가능

### 스크립트 실행이 차단될 때

- **`running scripts is disabled on this system`** · 출처와 스크립트 내용 확인 후 같은 창에서 `Set-ExecutionPolicy -Scope Process RemoteSigned` 실행. 실패한 명령 재시도. 창을 닫으면 설정 해제
- **`is not digitally signed`** · ZIP에서 푼 스크립트에 인터넷 출처 표시가 남아 있으면 `RemoteSigned`에서도 차단 가능
  - 출처와 내용을 신뢰할 수 있을 때만 오류에 표시된 파일의 **속성 → 차단 해제** 선택
  - 수집기 검사 파일만 해제하는 예시 · `Unblock-File -LiteralPath .\Tools\Test-Collector.ps1`
  - 파일 차단 해제는 창을 닫아도 유지
- **조직 정책 적용 PC** · `Get-ExecutionPolicy -List`로 정책 확인 후 해당 정책 준수. [실행 정책](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.core/about/about_execution_policies?view=powershell-5.1) · [파일 차단 해제](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.utility/unblock-file?view=powershell-5.1)

## 엑셀 결과본 만들기

### 직접 실행한 결과 집계

[Unity 에디터](#unity-에디터-실행기)의 **엑셀 저장** 또는 [Windows 실행기](#windows-실행기)의 **엑셀 결과 저장** 선택. 여러 실행을 한 파일로 합칠 때는 [PowerShell 준비](#powershell-준비) 후 아래 명령 사용

테스트를 실행한 게임 프로젝트의 `TestResults`에서 해당 실행 폴더를 열고 `summary.json` 경로 복사. 재검증 결과가 있으면 `$reports`에 경로 추가. [원본](TestCases.xlsx) 양식과 수식을 유지한 채 첫 실행 폴더에 새 결과본 저장

원본의 **설치 안내 열기**는 같은 폴더의 [SetupGuide.md](SetupGuide.md)로 연결. 다른 폴더에 저장할 수 있는 결과본에는 링크 대신 저장소 기준 경로 `Docs/SetupGuide.md` 표시

```powershell
$report = (Read-Host 'summary.json 전체 경로').Trim().Trim('"')
$reports = @($report)
# 재검증 결과가 있으면 다음 줄의 주석 해제
# $reports += (Read-Host '재검증 summary.json 전체 경로').Trim().Trim('"')
$output = Join-Path (Split-Path -Parent $report) "TestCases_$(Get-Date -Format yyyyMMdd-HHmmss).xlsx"
.\Tools\Export-QAResult.ps1 -SummaryPath $reports -JourneyModel Final -OutputPath $output
```

**메인 시나리오(E2E-01) 집계 모델 선택**

- `-JourneyModel Final`(기본값) · `best-9034.pt` 기록만 집계. 이전 ONNX 모델의 기록만 있으면 경고 표시 후 E2E-01은 Incomplete로 유지
- `-JourneyModel Legacy` · 위 `$reports`에 포함된 이전 ONNX 모델의 결과로 별도 집계. 결과본의 Plan과 Progress에서 ‘이전 모델 비교용’ 표시 확인

```powershell
$comparison = Join-Path (Split-Path -Parent $report) "TestCases_Legacy_$(Get-Date -Format yyyyMMdd-HHmmss).xlsx"
.\Tools\Export-QAResult.ps1 -SummaryPath $reports -JourneyModel Legacy -OutputPath $comparison
```

**TC별 집계 기준**

- 같은 TC와 같은 조건으로 재실행한 경우 최신 결과 사용. 연동 기능 8건은 해당 조건을 실제로 확인한 회차 우선
- `Journey`와 `Conditions`를 따로 실행한 경우 두 실행의 `summary.json`을 위 `$reports`에 지정하면 13건 집계 가능
- **실행 조건이 다른 기록을 함께 선택한 경우** · 현재 방식의 `Journey`, `Conditions`, `All` 중 하나라도 포함하면 연동 9건과 독립 기능 4건에 구간별 단독 실행이나 이전 방식의 기록을 반영하지 않음. 예를 들어 `Journey`와 `AIStage -Stage Zone4b`만 선택하면 연동 9건만 집계하고 독립 기능 4건은 Incomplete로 유지
- **구간별 단독 실행 결과 확인** · 단독 실행의 `summary.json`만 지정해 별도 결과본 생성. 발판 탑승 후 모델이 계속 조작한 기록과 모든 키를 놓은 상태에서 이동한 기록은 구분
- PM-03은 `Conditions` 또는 `All`에서 첫 방문과 재방문 경로를 각각 실행해 두 경로 모두 통과해야 Pass. 한쪽만 단독 실행해 통과한 경우 Incomplete
- 상자 밀기는 3회 모두 통과해야 Pass
- 누락된 조건은 Incomplete로 표시하되 이미 확인한 Fail과 Blocked 우선 표시
- 진단 항목은 집계에서 제외. Key1을 의도적으로 제거한 실험이 포함된 보고서는 집계 불가

### 샘플로 집계 확인

Unity와 Excel 설치 없이 [PowerShell](#powershell-준비)에서 실행 가능. [샘플 생성기](../Tools/New-QASample.ps1)로 임시 폴더에 테스트용 XML과 실행 요약 생성. 실제 게임 실행 기록과 샘플은 함께 집계 불가

```powershell
$sample = Join-Path ([IO.Path]::GetTempPath()) ('QA-Sample-' + [guid]::NewGuid().ToString('N'))
.\Tools\New-QASample.ps1 -OutputDirectory $sample
.\Tools\Export-QAResult.ps1 -SummaryPath "$sample\All\summary.json" -OutputPath "$sample\Sample.xlsx"
```

`Sample.xlsx`의 Plan, Progress 및 TC 시트 제목에 `[샘플]` 표시. 예상 결과는 **Pass 56건, Fail 1건**. 상자 조작 3회 중 두 번째만 실패하도록 설정해 `TC-BOX-001` 1건을 Fail로 집계

| 샘플 폴더 | 구성 |
|---|---|
| `All` | 이전 방식의 전체 57건 샘플. 열쇠 획득 경로 2회와 상자 조작 3회를 포함한 60회 분량 |
| `Final` | 최종 모델 E2E-01 통과 조건 |
| `Legacy` | 이전 ONNX 모델 E2E-01 실패 조건. `-JourneyModel Legacy`로 집계 |

## 기록 검사

[PowerShell 준비](#powershell-준비) 후 Unity 프로젝트 없이 실행 가능. 도구 자체 검사 항목은 게임과 테스트 환경의 TC 57건에서 제외

**수집기 자체 검사** · 테스트용 데이터로 정상 완료와 오류 감지 여부 확인

- 정상 완료 시 `PASS`, 시간 초과 시 `FAIL`
- 모델 해시 불일치, 입력 파일 누락·길이 오류, 음악 기록 누락·무음 시 각각 `ERROR`
- 연동 기능 8건의 조건 미발생, 동작 실패, 기록 누락 및 대상 외 TC 섞임 검사. 이전 방식의 연동 기록 12건도 호환 여부 확인. 예상과 일치한 항목마다 `OK` 출력

```powershell
.\Tools\Test-Collector.ps1
```

**메인 시나리오 집계 검사** · 별도 샘플을 자동 생성해 두 모델의 엑셀 결과, 플레이 시간과 테스트 시간, 입력 파일 변경 시 처리 확인. 위 샘플 생성 절차 없이 실행 가능

- 임시 폴더에 테스트용 결과본 생성. Unity 실행과 실행기 빌드 불필요
- 샘플 표시, 실측 결과와 혼합 방지, 설치 안내 경로 및 시트 간 링크 검사 포함. 모두 통과 시 `Journey reporting checks passed`와 검사 수 표시

```powershell
.\Tools\Test-JourneyReporting.ps1
```

**실행기 검사** · 실행 중인 `UnityQA.exe` 종료 후 아래 순서로 실행. `--build-only`는 창을 열지 않고 실행 파일만 생성

이전 모델과 최종 모델의 이력 구분, 대상 TC 목록, 복귀 횟수, 실패 기록, Qase 설정 및 테스트용 토큰 암호화 등 확인. 모두 통과 시 `Launcher checks passed`와 검사 수 표시

```powershell
.\Build-Launcher.cmd --build-only
.\Tools\Test-Launcher.ps1
```

**프레임 비교 도구 검사** · 샘플 입력 110개 일치, 게임이 읽은 입력과 위치의 차이 검출, 요청한 입력이 서로 다를 때 비교 중단 등 3건 확인

```powershell
.\Tools\Test-Frames.ps1
```

실제 기록 비교 시 [Compare-Frames.ps1](../Tools/Compare-Frames.ps1)의 `-RealTime`과 `-FixedTime`에 각각 기본 시간 설정과 프레임 간격 고정으로 직접 실행한 `Frame` 폴더 지정

## Unity에서 실행

### 1. 독립된 게임 프로젝트 준비

[PowerShell 준비](#powershell-준비)에서 연 **저장소 폴더**는 스크립트 실행용. Unity에서는 저장소 폴더 대신 별도로 준비한 **게임 프로젝트** 열기

1. [2D Game Kit 5.0](https://assetstore.unity.com/packages/templates/packs/2d-game-kit-2d-sample-project-107098)을 계정에 추가한 뒤 [출처와 저장소 포함 범위](../THIRD_PARTY.md) 확인
2. Unity **6000.7.0f1**에서 새 작업용 프로젝트를 열고 Package Manager의 **My Assets**에서 2D Game Kit 다운로드. [전체 프로젝트 가져오기](https://docs.unity3d.com/6000.0/Documentation/Manual/upm-ui-import.html) 절차에 따라 게임 에셋과 프로젝트 설정을 함께 가져오기. 기존 작업이나 학습용 수정이 없는 프로젝트 사용
3. 가져오기 완료 후 Package Manager의 **+ → Install package by name**에서 이름 `com.unity.ml-agents`와 버전 `4.2.0` 입력 후 설치. [이름과 버전으로 설치](https://docs.unity3d.com/6000.0/Documentation/Manual/upm-ui-quick.html)
4. 패키지 설치와 컴파일 완료 후 `Packages/packages-lock.json`의 버전을 아래 [필수 버전](../Config/Dependencies.json)과 대조. 검증 환경에서는 ML-Agents 설치 시 Inference Engine 2.6.1도 함께 설치. 누락되거나 버전이 다른 패키지는 3단계와 같은 방법으로 설치
5. 빌드 대상 씬 목록에서 원본 Zone1~5가 모두 활성화되어 있는지 확인 후 **Unity 에디터 종료**

| 패키지 | 버전 | 패키지 | 버전 |
|---|---|---|---|
| `com.unity.ml-agents` | 4.2.0 | `com.unity.ai.inference` | 2.6.1 |
| `com.unity.test-framework` | 1.9.0 | `com.unity.inputsystem` | 6.7.0 |
| `com.unity.cinemachine` | 6.7.0 | `com.unity.render-pipelines.universal` | 17.7.0 |

> **별도 프로젝트를 사용하는 이유** · 설치기는 패키지와 프로젝트 설정을 그대로 유지. 이후 Unity 실행 시 렌더링 설정이나 머티리얼 갱신, ML-Agents 타이머 기록 생성 가능

### 2. 설치 미리보기

저장소 폴더에서 아래 명령 실행. 경로 입력 요청이 나오면 게임 프로젝트에서 `Assets`, `Packages`, `ProjectSettings`가 함께 보이는 폴더의 경로 붙여넣기. 저장소 기준 상대 경로도 입력 가능

```powershell
$project = (Read-Host '2D Game Kit 프로젝트 폴더 경로').Trim().Trim('"')
$project = (Get-Item -LiteralPath $project -ErrorAction Stop).FullName
```

```powershell
.\Tools\Install.ps1 -ProjectPath $project -WhatIf
```

`-WhatIf`는 파일 복사 없이 설치 전 검사만 진행. 원본 스크립트 166개, 씬 9개, 구간별 ONNX 모델 16개의 해시와 에디터·패키지 버전, 경로 및 GUID 충돌 확인

- **신규 설치** · `Checked`는 검사한 QA 파일 수, `Missing`은 추가할 파일 수
- **설치 완료 상태** · `Missing 0. Conflicts 0.`이면 기존 파일 모두 일치
- **충돌 또는 오류** · `Package` 오류는 1단계의 필수 버전 확인. `Hash mismatch`, `Existing file differs`, `GUID collision`은 표시된 파일과 대상 폴더 확인. 원본이나 기존 자동화에 변경 사항이 있으면 수정 이력이 없는 별도 프로젝트 준비

### 3. 설치 후 Unit으로 확인

미리보기에 오류가 없고 `Conflicts 0`인지 확인 후 설치

```powershell
.\Tools\Install.ps1 -ProjectPath $project
```

신규 설치 시 `Verified` 뒤에 추가된 QA 파일 수 표시. 같은 파일은 건너뛰고 내용이 다른 파일이 있으면 복사 전 중단

- `Assets/AIAutomation`, `Assets/FinalRoute`, `Assets/Tests`, `Assets/MLAgents/Models`의 파일과 관련 메타 파일
- `Config/EllenQA`의 설정·검증 자료 7개. [씬 전환 검사 샘플](../Config/TransitionSamples.json)에 정상 순서, 출구 누락, 순서 오류 3가지 조건 포함

최종 모델 [best-9034.pt](../ReinforcementLearning/Final/best-9034.pt)와 [Python 추론 코드](../Tools/FinalRoute)는 저장소에서 직접 읽으므로 설치 후에도 저장소 폴더 유지

Unity 종료 후 모델 추론 없이 단위 테스트 실행. Unity Hub 기본 위치에 설치한 경우 아래 첫 번째 명령 사용

```powershell
.\Tools\Run-QA.ps1 -ProjectPath $project -Suite Unit
```

Unity를 다른 위치에 설치한 경우 Unity Hub의 **설치**에서 해당 버전의 폴더를 열고 `Editor\Unity.exe` 경로 복사. 위 명령 대신 아래 두 줄 실행. 이후 `Run-QA.ps1`, `Measure-Journey.ps1`, `Run-FinalJourney.ps1` 명령 끝에도 `-Unity $unity` 추가

```powershell
$unity = (Read-Host 'Unity.exe 전체 경로').Trim().Trim('"')
.\Tools\Run-QA.ps1 -ProjectPath $project -Suite Unit -Unity $unity
```

**`Unit PASS  8/8`이면 단위 테스트 실행 환경 준비 완료**

- 메인 시나리오와 전체 테스트는 [Python 환경](#메인-시나리오-연동-테스트)도 필요
- 첫 실행 시 에셋을 가져오는 데 시간이 걸릴 수 있으므로 콘솔의 `starting` 옆 `Editor.log`에서 진행 상황 확인
- 새 PowerShell 창에서는 저장소 폴더로 이동해 2단계의 `$project`부터 다시 지정

## Unity 에디터 실행기

1. [설치](#unity에서-실행)를 마친 QA용 게임 프로젝트를 Unity에서 열고 스크립트 컴파일 완료 후 **Tools → QA Automation** 선택
2. 첫 실행 시 **경로 및 연동 설정 → QA 저장소**에 `Build-Launcher.cmd`와 `Tools`가 있는 저장소 최상위 폴더 지정. [QA 전용 Python 환경](#메인-시나리오-연동-테스트) 사용 시 **Python (선택)**을 비워 두고 **Python 자동 선택 · 저장소 .venv** 표시 확인. `ELLEN_QA_PYTHON` 환경 변수가 있으면 해당 경로 우선 사용
3. 실행 전 씬의 미저장 변경 사항 정리. **테스트 범위**에서 **전체 테스트 57건**, **메인 시나리오 연동 테스트 9건**, **독립 기능 테스트 4건** 또는 원하는 항목을 고른 뒤 **테스트 실행** 선택. 실행 중에는 에디터의 Play 버튼 조작 및 같은 프로젝트에서 Windows 실행기 시작 금지
4. PlayMode에서는 **Game** 탭 유지. 테스트 묶음별로 실행기가 Play Mode에 자동 진입한 뒤 종료. **실행 중지**로 중단한 기록은 완료 결과에서 제외
5. **실행 결과**에서 TC별 결과와 소요 시간 확인. 실패한 TC는 [실패 기록](#실패-기록)에서 스크린샷과 오류 로그 확인. **결과 폴더**에서 전체 `Results.xml`과 `Editor.log` 확인 가능. **이전 기록**에서는 `editor-results.json`이 있는 실행 폴더 선택
6. **엑셀 저장**으로 새 결과 파일 생성. [Qase 계정 설정](Qase.md) 완료 후 **경로 및 연동 설정**에 프로젝트 코드 입력. **Qase 등록**은 대상 프로젝트와 실행 기록 확인 후 등록을 선택한 경우에만 전송

| 전체 테스트 구성 | TC | Unity 테스트 실행 횟수 |
|---|---:|---:|
| EditMode | 26 | 26 |
| PlayMode 기능 테스트 · 상자 조작 3회 포함 | 18 | 20 |
| PlayMode 독립 기능 테스트 · 열쇠 획득 경로 2회 포함 | 4 | 5 |
| PlayMode 메인 시나리오 1건과 연동 기능 8건 | 9 | 1 |
| 합계 | 57 | 52 |

- **독립 기능 테스트** · 구간별 ONNX 모델로 1배속 실행. 입력 보조 설정 고정. [구간별 단독 실행](#선택-실행)에서는 조작 보조와 재생 속도 선택 가능
- **메인 시나리오** · 매회 Zone 1에서 `best-9034.pt`로 시작. 1배속, 배경음악 켬, 조작 보조 없음. Python은 모델의 다음 키 조합만 계산
- **Unity 기본 Test Runner** · E2E-01만 직접 실행할 경우 모델 연결 정보가 없어 해당 테스트 건너뛰기

에디터에서 전체 테스트, 메인 시나리오 연동 테스트 또는 독립 기능 테스트 실행 후 **결과 폴더**에서 `summary.json` 경로 복사. `executionMode`가 `UnityEditor`인 실행 기록을 [저장소 폴더에서 연 PowerShell](#powershell-준비)로 재검사 가능

```powershell
$report = (Read-Host 'Unity 에디터에서 실행한 summary.json 전체 경로').Trim().Trim('"')
.\Tools\Test-EditorRun.ps1 -SummaryPath $report
```

## Windows 실행기

1. [Unity 프로젝트 준비 및 QA 파일 설치](#unity에서-실행) 후 Unity에서 해당 프로젝트 닫기
2. 저장소 최상위의 [Build-Launcher.cmd](../Build-Launcher.cmd) 더블클릭. Windows에 포함된 .NET Framework 컴파일러로 [실행기 소스](../Tools/Launcher) 빌드 후 실행. 다음부터는 같은 폴더의 **UnityQA.exe** 더블클릭
3. 첫 실행 시 **경로 설정**에서 QA 파일을 설치한 프로젝트 폴더(`Assets`, `Packages`, `ProjectSettings`가 보이는 위치)와 `Unity.exe` 선택 후 저장. 두 경로는 `%LOCALAPPDATA%\UnityGameQA\Launcher`에 저장소 위치별로 보관
4. 왼쪽에서 테스트 선택. **기능 테스트**와 **구간별 단독 실행**은 오른쪽 목록에서 항목 선택
5. **테스트 실행** 버튼을 한 번 눌러 시작

기본 항목은 **메인 시나리오 연동 테스트**의 **메인 시나리오 · best-9034.pt**(9건). 메인 시나리오와 전체 테스트는 실행기를 열기 전에 [Python 환경](#메인-시나리오-연동-테스트) 준비. **독립 기능 테스트**(4건)는 Python 없이 실행 가능. 이전 ONNX 모델 비교는 메인 시나리오 목록에서 별도 선택

| 설정 | 적용 범위 |
|---|---|
| 게임 화면 표시 | 최종 모델은 별도 Unity 플레이어 창, 다른 PlayMode 테스트는 에디터의 Game 탭에 표시 |
| 조작 보조 | 모델 입력 반복, 사격 보조, 진행 정체 시 확률 행동을 한 번에 켜거나 끄기. 선택한 속도는 유지 |
| 메인 시나리오 이동 보조 | 이전 모델 비교에서만 선택 가능 |
| 자동 플레이 속도 | 0.5배, 1배, 2배, 4배, 최대 중 선택. 최대는 속도 제한 없이 실행 |

- 전체 테스트와 독립 기능 테스트에서 **독립 기능 조작 보조 (고정)** 표시는 독립 기능 4건에만 적용. 최종 모델은 항상 1배속, 배경음악 켬, 조작 보조 없음
- 모델 없이 입력을 재생하는 기능 테스트는 전체 테스트나 Zone 4 추가 검증에서도 기존 실행 조건 유지
- 선택한 속도는 목표값으로, PC 성능과 씬 로딩 시간에 따라 실제 속도 저하 가능. 실행 중 설정 변경 불가

- **최근 실행** · 선택 항목과 일치하는 마지막 실행 기록 표시. 메인 시나리오는 모델별로 구분. 전체 테스트는 최종 모델과 현재 TC 목록이 모두 일치하는 기록만 표시
- **진행 상황** · 실행 중 경과 시간 확인. 최종 모델의 복귀·부활 횟수와 조작 재개 횟수는 실행 종료 후 표시. 메인 시나리오 중단 시 완료 구간 수와 중단 원인 확인
- **결과 폴더 열기** · 해당 실행의 요약, Unity XML, 로그 확인. 테스트 기준 미충족은 FAIL, 테스트 실행이나 결과 수집 오류는 ERROR로 표시
- **엑셀 결과 저장** · 선택한 실행 한 번만 반영. 이전 모델로 실행한 메인 시나리오는 이전 모델 기준으로 저장. 미실행 항목은 Incomplete로 유지. 여러 실행을 합칠 때는 [엑셀 결과본 만들기](#엑셀-결과본-만들기) 참고
- **Qase 등록** · **Qase 설정**에서 프로젝트 코드와 API 토큰을 한 번 저장한 뒤 최근 실행의 날짜 확인. 선택한 실행을 Qase의 Test Run 한 건으로 등록. 기존 기록은 재실행 불필요. [계정 설정과 결과 확인](Qase.md)
- **PM-03 단독 실행** · 첫 방문 또는 재방문 중 한 경로만 통과하면 실행은 PASS, TC는 Incomplete로 표시. 이 경우 Qase 등록 버튼 비활성화. 두 경로를 함께 검증하려면 **독립 기능 테스트** 또는 **전체 테스트** 선택

실행기는 Windows PowerShell에서 [테스트 실행](../Tools/Run-QA.ps1), [엑셀 저장](../Tools/Export-QAResult.ps1), [Qase 등록](../Tools/Publish-Qase.ps1)을 각각 호출. 각 작업의 PowerShell 프로세스에만 `RemoteSigned` 적용. 로컬 경로 설정 파일과 실행 파일은 저장소에서 제외. 소스 업데이트 후에는 실행기를 닫고 다시 빌드

## 실패 기록

- **Windows 실행기** · 결과 영역의 **실패 기록** 선택. 여러 건이면 TC와 회차 선택
- **Unity 에디터** · **실행 결과**에서 해당 회차의 **실패 기록** 선택
- **보관 위치** · 프로젝트의 `TestResults/<실행 ID>/Failures/<TC ID>/<실행 항목>/`. 상자 조작 테스트 3회는 `TC-BOX-001/Box1`, `Box2`, `Box3`에 각각 저장

| 파일 | 내용 |
|---|---|
| `failure.png` | 실패 후 씬을 정리하기 전까지 게임 카메라가 그린 마지막 화면 |
| `before.png` | 직전 장면과 비교할 수 있는 이전 화면. 충분한 프레임이 있을 때 저장 |
| `capture.txt` | 캡처 시각, 씬, 프레임 번호, 해상도 |
| `error.log` | TC와 실행 정보, 실패 메시지, 스택 추적, 해당 테스트의 마지막 출력, 스크린샷 저장 여부 |
| `runtime.log` | 테스트 중 Unity에서 발생한 오류, 예외, Assert가 있을 때 최근 16건 |

- **PlayMode** · **게임 화면 표시**를 꺼도 게임 카메라 화면 수집. 첫 화면이 그려지기 전에 실패한 경우 `error.log`에서 이미지 저장 여부 확인
- **EditMode** · 오류 로그만 저장
- **진단 기록** · 실행 환경 오류와 PM-03의 의도적 결함 주입 기록은 `Diagnostics`에 별도 보관

통과한 TC는 화면 저장 대상에서 제외. **Qase 등록** 선택 후 전송을 확인하면 실패한 회차의 화면과 전송용 오류 로그를 해당 TC 결과에 자동 첨부. 엑셀에는 첨부하지 않음. [전송 항목과 확인 방법](Qase.md#실패-기록-첨부)

## 선택 실행

[설치 및 Unit 실행](#3-설치-후-unit으로-확인) 후 같은 PowerShell 창에서 원하는 명령만 선택해 순서대로 실행

| 명령 | 테스트 범위 | 결과 확인 항목 |
|---|---|---|
| `EditMode` | 단위 8건과 환경·자동화 코드 검증 18건 | 원본 파일, 설정, 아이템 보유 상태와 진행 순서 |
| `Gameplay` | 캐릭터 조작과 상호작용 8건 | 모델 없이 피격, 회복, 무기 사용, 지형 피해, 부활, 문과 스위치 동작 |
| `Zone4` | PM-15~17, AI-08 | 피격 직후 추락, 발판 초기화와 재탑승, 상자 이동 후 추락과 재시도 |
| `AIStage` | `-Stage`로 지정한 구간 | 구간별 목표 도달과 아이템 획득 등 게임 동작 |
| `Respawn` | 강제 복귀와 사망 후 부활 | `Force`와 `Death`의 복귀 위치 및 체력 |
| `Box` | 일반 밀기와 복합 입력 비교 | 키를 놓은 후 이동·점프 가능 여부 |
| `Demo` | Key1 정상 보유, 의도적 제거, 제거 옵션 해제 | `PASS → INJECTION_DETECTED → PASS` 순서와 `DEMO_VERIFIED` 확인 |
| `Journey` | `best-9034.pt`로 16구간 연속 플레이 | [메인 시나리오](TestStrategy.md#메인-시나리오-통과-기준) 1건과 [연동 기능](TestStrategy.md#메인-시나리오-연동-테스트) 8건 |
| `Conditions` | [독립 기능 테스트](TestStrategy.md#독립-기능-테스트) 4건 | 발판 동반 이동, 첫 번째 열쇠 획득과 유지, 상자 위 재착지 후 통과 |

### 독립 기능 테스트

Unity 에디터와 Windows 실행기에서 **독립 기능 테스트** 선택 또는 아래 명령 사용. `-PlanOnly`로 `count=4`, `attempts=5` 확인 후 실행

```powershell
.\Tools\Run-QA.ps1 -ProjectPath $project -Suite Conditions -PlanOnly
.\Tools\Run-QA.ps1 -ProjectPath $project -Suite Conditions
```

| 실행 항목 | TC | 재현할 조건 |
|---|---|---|
| `Zone4b` | AI-05 | 상자로 압력판을 작동하고 이동 발판 탑승 후 약 0.64초간 모든 키 해제 |
| `Zone2b` | AI-04 | Key2 보유 상태에서 Zone 2 재방문 시 Key1 획득 |
| `Retry` | AI-08 | Zone 4 입구에서 지팡이, 총, Key1, Key2 지급. 상자를 민 뒤 추락해 체크포인트 복귀 후 재시도 |
| `KeyFirst`, `KeyReturn` | PM-03 | Zone 1에서 각각 출발해 Zone 2 첫 방문과 재방문에 Key1 획득 후 Zone 4 진입 |

- **공통 설정** · 1배속, 입력 반복, 사격 보조, 정체 시 확률 행동 적용. 이동 보조 없음. 전체 테스트에서도 동일한 [독립 기능 실행 조건](../ReinforcementLearning/README.md#독립-기능-테스트) 사용
- **발판 동작 재검증** · `Conditions`와 `All`에서는 발판 탑승 후 키를 놓고 이동 거리 확인. Windows의 **구간별 단독 실행**, Unity 에디터의 **구간별 자동 플레이**, `-Suite AIStage -Stage Zone4b`는 이 대기 절차 없이 모델로 진행

### 추가 검사

Zone 4의 PM-15~17과 구간별 모델을 사용하는 AI-08을 한 번에 실행하는 명령

```powershell
.\Tools\Run-QA.ps1 -ProjectPath $project -Suite Zone4 -Profile Assisted -RepeatActions -ShotAssist -StochasticRecovery -FixedTime
```

- **PM-15~17만 실행** · 모델 없이 실행하려면 위 명령에서 `-Suite Zone4`를 `-Suite Zone4Input`으로 교체하고 나머지 옵션 제거
- **AI-08만 실행** · `Zone4`를 `Retry`로 교체하고 옵션 유지. 상자를 민 뒤부터 지정된 키 입력 사용
- **아래 명령의 Gameplay** · 공통 입력 코드로 PM-07~14 실행

```powershell
.\Tools\Run-QA.ps1 -ProjectPath $project -Suite EditMode
.\Tools\Run-QA.ps1 -ProjectPath $project -Suite Gameplay
.\Tools\Run-QA.ps1 -ProjectPath $project -Suite AIStage -Stage Zone3c
.\Tools\Run-QA.ps1 -ProjectPath $project -Suite Respawn
```

### 상자 조작 불능 재현

```powershell
.\Tools\Run-QA.ps1 -ProjectPath $project -Suite Box -Rounds 3
```

`Box FAIL` 표시 시 `summary.json`의 `runs[].scenarios`에서 대조군과 재현군 비교. [기존 결함](../BugReports/BUG-001-BoxSoftlock/README.md)과 같은 증상인지 `BOX_RESPONSE`의 세부 값까지 대조

### Key1 소실 검출

```powershell
.\Tools\Run-QA.ps1 -ProjectPath $project -Suite Demo -KeyPath Return -Profile Assisted -RepeatActions -FixedTime
```

PM-03은 Zone 2에서 보유한 Key1이 Zone 4 진입 후에도 유지되는지 확인하는 테스트

- 위 명령은 총 3회 실행. 두 번째 회차에만 Zone 4에서 조작할 수 있게 된 직후 Key1 제거
- `Fault/Results.xml`의 `INVENTORY_LOST Key1`은 의도한 소실을 검출한 결과
- `summary.json`의 `verdict`에서 세 회차의 경로 일치 여부와 의도한 소실 검출 여부 확인

### 메인 시나리오 연동 테스트

로컬 Python에서 [best-9034.pt](../ReinforcementLearning/Final/best-9034.pt)를 읽고 127.0.0.1로 Unity와 연결

- **[에디터 실행기](#unity-에디터-실행기)** · 열린 프로젝트의 Game 탭 사용
- **Windows 실행기와 아래 PowerShell 명령** · 별도 Windows 플레이어 사용. 첫 실행 시 플레이어 빌드, 이후 게임 코드와 씬, QA 코드, 빌드 파일과 설정을 대조한 뒤 재사용

검증 환경은 Windows, Unity 6000.7.0f1, Python 3.12, NumPy 2.4.4, PyTorch 2.11.0. 모델 추론은 CPU 사용

**처음 한 번만 준비** · Windows용 64비트 Python 3.12 설치 후 [저장소 최상위에서 PowerShell 열기](#powershell-준비). [설치 스크립트](../Tools/Setup-Python.ps1)로 저장소 안에 `.venv` 생성, NumPy와 PyTorch 설치, [모델 추론 검사](../Tools/FinalRoute/policy/test_frozen.py) 실행

```powershell
.\Tools\Setup-Python.ps1
```

`QA Python ready` 표시 후 두 실행기에서 같은 환경 사용 가능. 매번 가상환경 활성화 불필요. 다른 위치에 새로 복제한 경우 해당 폴더에서 다시 실행

**Python 3.12를 찾지 못할 때** · 설치한 Python 3.12의 `python.exe` 경로를 탐색기에서 복사해 아래 입력란에 붙여넣기

```powershell
$python = (Read-Host 'Python 3.12 실행 파일 경로').Trim().Trim('"')
.\Tools\Setup-Python.ps1 -Python $python
```

**기존 환경 사용 시** · Unity 에디터의 **Python (선택)** 또는 `Run-FinalJourney.ps1`의 `-Python`으로 직접 지정한 경로를 우선 사용. 지정하지 않으면 `ELLEN_QA_PYTHON` 환경 변수, 저장소의 `.venv\Scripts\python.exe` 순서로 확인. 상대 경로는 저장소 최상위 기준

**실행 확인** · [설치 단계](#unity에서-실행)에서 지정한 `$project` 사용. 해당 프로젝트를 Unity에서 닫은 뒤 [Windows 실행기](#windows-실행기) 또는 아래 명령으로 메인 시나리오 1회 실행. 화면이 열린 동안 직접 조작 금지

```powershell
.\Tools\Run-QA.ps1 -ProjectPath $project -Suite Journey -ShowGame
```

`-ShowGame` 생략 시 별도 창 없이 D3D11과 오디오 사용. 원본 게임 카메라의 시야에 승강 발판이 들어오는 시점에 렌더링. 화면 표시 여부, PC 부하와 장면 로딩에 따라 실제 입력 시점과 결과에 차이가 있을 수 있음

- **진행 경로** · Zone 1에서 시작해 실제 씬 전환 5회, 16구간 통과, 무기와 열쇠 보유, 보스방 입장 안내 확인
- **복귀·부활** · 같은 모델로 플레이 재개
- **제한 시간** · 경과 시간 10분 초과 시 실패로 기록
- **음악** · 매 방문 시 원본 배경음악 재생 상태와 오디오 출력 신호 검사
- **결과 9건** · 메인 시나리오 1건은 Unity XML에 기록. 같은 판에서 확인한 연동 기능 8건은 `Journey/Editor.log`의 `FINAL_CHECK`와 `Journey/run.json`에서 확인. 플레이 시간은 메인 시나리오에만 반영
- **미검증 조건** · 해당 지점에 도달하지 못한 경우 등 필요한 조건이 발생하지 않은 항목은 엑셀 Incomplete, Qase Skipped로 표시. [독립 기능 4건](#독립-기능-테스트)은 이 실행의 집계 대상에서 제외

### 메인 시나리오 반복 측정

```powershell
.\Tools\Measure-Journey.ps1 -ProjectPath $project -Rounds 5
```

매회 새 Unity 플레이어에서 실행. `TestResults/Journey-*.json`에서 회차별 결과, 복귀와 재개 횟수, 완주율 확인. 각 회차의 XML 및 TC 결과는 실행기에서 시작한 한 판과 같은 형식으로 저장

| 항목 | 측정 기준 |
|---|---|
| `playSeconds` | 첫 씬을 불러온 뒤 측정한 플레이 시간 |
| `testSeconds` | 초기화와 검증을 포함한 Unity XML의 개별 `test-case` 실행 시간 |
| `seconds` | 기존과 동일하게 Unity 검사 시간 유지 |

이전 ONNX 모델과 플레이 시간이 남지 않은 실패 회차의 `playSeconds`는 `null`. 시간 초과 시 플레이어의 마지막 상태 기록이 없어도 `FINAL_ROUTE`에 유효한 경과 시간이 있으면 해당 값 사용

최종 모델의 완주 시간은 통과한 회차의 `playSeconds`로 비교

**동시 측정 예시** · 20판을 최대 10개 프로세스로 실행. 각 플레이어의 출력 음량은 1/10 수준으로 조정하고 시스템 음량은 유지. PC 부하가 높을 때는 `-Parallel` 값을 낮춰 실행

```powershell
.\Tools\Run-FinalJourney.ps1 -ProjectPath $project -Rounds 20 -Parallel 10
```

- **저장 위치** · `TestResults/Final9034-*/` 아래에 사전 시드 목록과 요약, 회차별 `Results.xml`, `player.log`, `run.json`, `keys.bin` 저장
- **입력 기록** · 결정당 한 바이트, 하위 비트부터 A, D, W, S, Space, K, O, E 순서
- **실패 시 처리** · 한 건이라도 실패하면 전체 집계 파일 작성 후 오류 반환

**E2E-01 수집기로 재검사** · 게임 프로젝트의 `TestResults`에서 위 동시 측정으로 생성된 `Final9034-`로 시작하는 폴더의 경로 복사

- 최상위 폴더에 `plan.json`과 `summary.json` 필요
- 각 시드 폴더에 `run.json`, `player.log`, `keys.bin`, `Results.xml` 필요
- 원시 기록은 보존하고 `Audit-*` 폴더에 재검사 결과 저장

```powershell
$series = (Read-Host 'Final9034-로 시작하는 반복 측정 폴더 경로').Trim().Trim('"')
.\Tools\Test-FinalSeries.ps1 -Series $series
```

재검사 후 [반복 실행 보고서 생성 도구](../Tools/FinalRoute/report.py)를 사용하면 회차별 표와 집계 파일에 플레이 시간과 Unity 검사 시간을 구분해 표시. 완주 시간 통계에는 통과한 회차의 플레이 시간만 포함

**이전 ONNX 모델의 배속 및 조작 보조 비교** · [구간별 모델과 실행 조건](../ReinforcementLearning/README.md) 참고

- 실행 시 `Run-QA.ps1`의 `Journey` 또는 `All`, `Measure-Journey.ps1`에 `-LegacyJourney` 지정
- 엑셀 집계 시 [이전 모델 비교용 옵션](#엑셀-결과본-만들기) `-JourneyModel Legacy` 사용

```powershell
.\Tools\Measure-Journey.ps1 -ProjectPath $project -LegacyJourney -Rounds 5 -Speed Max -RouteAssist
```

### 일반 TC 전체 실행

전체 테스트에는 `best-9034.pt`로 실행하는 메인 시나리오가 포함되므로 [Python·NumPy·PyTorch 준비 및 연결 확인](#메인-시나리오-연동-테스트)부터 진행. `-PlanOnly`는 플레이어 빌드나 모델 연결 없이 실행할 항목만 확인

```powershell
.\Tools\Run-QA.ps1 -ProjectPath $project -Suite All -PlanOnly
.\Tools\Run-QA.ps1 -ProjectPath $project -Suite All
```

- **첫 번째 명령** · `count=57`, `attempts=60` 확인. Unity 테스트 52회(EditMode 26회, PlayMode 26회)에 연동 기능 8건을 더한 수
- **두 번째 명령** · 15개 묶음으로 실행. 상자 조작 3회와 PM-03의 두 경로는 각각 한 건으로 반영해 총 57건 집계
- **재검증** · 필요한 묶음만 다시 실행한 후 [엑셀 결과본](#엑셀-결과본-만들기)에 반영 가능

## 결과 읽기

콘솔의 `RUNNING` 옆에 표시된 **게임 프로젝트의 `TestResults/<batchId>/summary.json`** 열기. `verdict`에서 최종 결과, `runs[].report`에서 하위 결과 경로 확인. `All`, `Journey`, `Conditions`는 `caseStatuses`에서 TC별 최종 결과 확인

| 실행 결과 | 다음에 확인할 항목 |
|---|---|
| `PASS` / `DEMO_VERIFIED` | 일반 검사 통과 / 세 회차를 대조해 의도한 소실 검출 확인 |
| `INCOMPLETE` | 실행은 끝났지만 확인하지 못한 조건이 남은 경우. `NOT_EXERCISED` 항목과 해당 구간 진행 기록 확인 |
| `FAIL` | 테스트 기준 미충족. 하위 `run.json`의 `cases[].classification`, `message`와 `Results.xml`에서 `ASSERTION_FAILED`, `RUN_FAIL` 등 [실패 분류](TestStrategy.md) 확인 |
| `ERROR` | 실행 준비 또는 결과 수집 중 오류 발생. `run.json`의 `issues`와 `Editor.log`에서 `SETUP`, XML 누락, 종료 코드 불일치 등 확인 |
| `RUNNING` | 실행 중이거나 결과 저장 전 중단된 상태. Unity 프로세스와 `Editor.log` 갱신 여부, PowerShell의 마지막 메시지 확인 |

`FAIL`과 `ERROR`는 모두 PowerShell 예외로 종료. 콘솔의 결과와 원인 확인 후 하위 실행의 `Results.xml`과 `events.jsonl`에서 Unity 결과와 게임 이벤트 대조. 입력 기록은 실행 방법에 따라 아래 위치에서 확인

| 실행 방법 | 확인할 폴더와 파일 |
|---|---|
| 실행기 또는 `Run-QA.ps1`의 최종 모델 | `TestResults/<batchId>/Journey/` 아래 `keys.bin`에 키 입력, `final.json`에 플레이 시간과 진행 상태, `Editor.log`에 플레이어 로그 저장. `run.json`은 수집 결과 |
| `Run-FinalJourney.ps1` 반복 측정 | `TestResults/Final9034-*/<시드>/` 아래 `keys.bin`, `run.json`, `player.log`, `Results.xml` 확인. 이 폴더의 `run.json`은 회차별 플레이 기록 |
| 구간별 ONNX 및 입력 재생 | 입력 추적이 활성화된 테스트에서 `trace.jsonl`로 가상 키보드 입력 확인 |

로그와 XML에 로컬 경로가 포함될 수 있으므로 원시 결과는 저장소에서 제외

## 기타 실행 옵션

| 선택 | 동작 |
|---|---|
| `Basic` · 기본값 | EditMode와 Zone1 → Zone2 스모크 검사 |
| `AIStage -Stage` | Zone2b, Zone3b, Zone3c, Zone3d, Zone4b, Zone4c, Zone4f, Zone4g, Zone4h 중 선택. Zone4c에는 `-FromZone4b` 추가 가능 |
| `Door`, `Music` | 보스 문 열쇠 조합, 음악 신호 검사. `-MonitorMusic` 선택 시 검사 중 에디터 음소거가 해제되어 소리가 날 수 있음 |
| `Gap`, `Exit`, `Frame` | 지정 입력으로 점프 시점, 출구 접근, 프레임 조건 비교 |
| `All` | 독립 기능 5회, EditMode, Door, Gameplay, Force, Death, Box 3회, Zone4Input, Journey 1회(연동 기능 8건 포함). 진단과 의도적 누락 검사 제외 |

- **구간별 ONNX 모델** · `Assisted` 사용 시 `-RepeatActions`, `-ShotAssist`, `-StochasticRecovery` 중 하나 이상 지정
- **이동 보조** · PowerShell에서는 `-RepeatActions`와 `-RouteAssist`를 함께 사용
- **배속** · `-Speed` 지정 시 프레임당 물리 업데이트 간격을 고정하고 실제 경과 시간에 맞춰 진행. 기존 `-FixedTime`만 사용하면 `-Speed Max`와 같이 속도 제한 없이 진행. 두 옵션을 모두 생략하면 Unity 기본 시간 설정 적용
- **열쇠 충돌** · 모든 프로필에서 유지
