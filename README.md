# Unity Test Automation R&D

**Unity 샘플 프로젝트 QA 테스트 자동화 시범 도입**

Unity Test Framework로 2D Game Kit의 테스트 실행부터 결과 집계, 실패 기록 첨부까지 자동화

- **테스트 범위** · Zone 1~4 (보스방 입장 및 전투 제외)
- **테스트 구성** · 게임 테스트 39건과 테스트 환경·자동화 코드 검증 18건, 총 57건
- **자동 플레이** · [메인 시나리오 연동 테스트](#메인-시나리오-연동-테스트) 9건과 [독립 기능 테스트](#독립-기능-테스트) 4건. 완주 여부와 각 기능의 결과를 별도로 집계
- **결과 보고** · Unity XML과 플레이 기록 대조 후 TC별 결과를 엑셀에 저장하거나 Qase에 등록

[TC 명세서](Docs/TestCases.xlsx) · [테스트 범위와 통과 기준](Docs/TestStrategy.md) · [Qase 첨부 화면](#실패-기록-수집과-qase-자동-첨부) · [설치 및 실행](Docs/SetupGuide.md)

## Unity 에디터에서 테스트 실행

**Tools → QA Automation**에서 전체 57건 또는 기능별 테스트 선택  
메인 시나리오(E2E-01)는 별도 빌드 없이 에디터의 Game 탭에서 플레이 확인 가능

<img src="Docs/Media/unity-editor-qa.png" width="36.1%" alt="QA Automation에서 메인 시나리오 연동 테스트 9건 실행 중. 아래에 전체 57건의 결과 표시"><img src="Docs/Media/unity-editor-game.png" width="63.4%" alt="같은 시점의 Game 탭에서 Zone 3 산성 지형 위를 점프로 통과하는 캐릭터">

**에디터 전체 테스트 중 메인 시나리오** · 사망 1회, 부활 후 자동 플레이 재개. 보스방 입장 안내 확인까지 5분 14초 소요. 모델이 선택한 키와 게임에 전달된 입력 3,907회 모두 일치

[에디터 실행 방법](Docs/SetupGuide.md#unity-에디터-실행기) · [실행 결과 화면](Docs/Media/unity-editor-results.png) · [메인 시나리오 테스트 코드](Assets/Tests/PlayMode/FinalJourneyTests.cs)

## 전체 테스트 실행과 결과 집계

[에디터 실행기](Assets/Tests/Editor) 또는 [Windows 실행기](Tools/Launcher) → [Unity Test Framework](Assets/Tests) → [XML과 이벤트 대조](Tools/Collect-QA.ps1) → [TC별 집계](Tools/Get-QACaseResults.ps1) → [엑셀 저장](Tools/Export-QAResult.ps1) · [Qase 등록](Tools/Publish-Qase.ps1)

**Unity 에디터 전체 실행 결과 · Qase Test Run #5**

| 테스트 구분 | TC | Pass | Fail | 확인 내용 |
|---|---:|---:|---:|---|
| 단위 테스트 | 8 | 8 | 0 | 인벤토리와 피해·회복 로직 |
| 기능 테스트 | 18 | 17 | 1 | 지정한 조건에서 입력 재생 및 게임 동작 확인. 상자를 다시 밀 때 조작 불가 현상 3회 재현 |
| 메인 시나리오 연동 테스트 | 9 | 9 | 0 | 최종 모델 한 판에서 완주 여부 1건과 주요 기능 8건을 각각 확인 |
| 독립 기능 테스트 | 4 | 4 | 0 | 구간별 모델과 지정 입력으로 열쇠 획득 경로, 이동 발판 탑승, 추락 후 재시도 검증 |
| 테스트 환경 및 자동화 코드 검증 | 18 | 18 | 0 | 원본 파일 및 설정 대조, 아이템 유실·경로 누락 검출 |
| **합계** | **57** | **56** | **1** | **Blocked 0건 · Incomplete 0건** |

Unity Test Framework에서 EditMode 26회와 PlayMode 26회 실행. 메인 시나리오에서 확인한 기능 8건은 별도 TC로 집계. 열쇠 획득 경로 2회와 상자 조작 3회는 각각 1건으로 집계

<details>
<summary>엑셀 Progress 시트 · 전체 57건 및 분류별 결과</summary>

![엑셀 자동 집계 결과. 단위 8/8, 기능 17/18, 메인 시나리오 연동 9/9, 독립 기능 4/4, 환경 및 자동화 코드 18/18 통과](Docs/Media/excel-progress.png)

</details>

### Windows 실행기 재검증

| [메인 시나리오 연동 테스트](#메인-시나리오-연동-테스트) · 9건 Pass | [독립 기능 테스트](#독립-기능-테스트) · 4건 Pass |
|---|---|
| ![Windows 실행기에서 메인 시나리오와 연동 기능 8건 통과](Docs/Media/windows-journey.png) | ![Windows 실행기에서 열쇠 경로 2회를 포함해 5회 실행 후 4건 통과](Docs/Media/windows-conditions.png) |

체크포인트 복귀 1회 후 조작을 재개해 3분 46초 만에 완주. 독립 기능 테스트는 메인 시나리오와 별도로 실행

## 기능 테스트 재검증 예시 · PM-14

![Zone 4에서 캐릭터가 점프 사격으로 스위치를 맞히고 열린 문을 통과하는 장면](Docs/Media/manual-switch.gif)

강화학습 모델 없이 동일한 점프·사격 입력을 재생한 장면

- **최초 실행** · 문이 열리는 도중에 통과 여부를 검사해 Fail
- [테스트 코드 수정](Assets/AIAutomation/GameplayReplay.cs#L390-L419) · 문이 통로를 막지 않을 때까지 최대 4초 대기
- **재검증** · 캐릭터가 열린 문을 통과하는 동작 확인 후 Pass

## 메인 시나리오 연동 테스트

- **캐릭터 조작** · [best-9034.pt](ReinforcementLearning/Final/best-9034.pt)에서 지형, 적, 다음 목표의 상대 위치를 바탕으로 키 입력 선택
- **[PlayMode 테스트](Assets/Tests/PlayMode/FinalJourneyTests.cs)** · 씬 전환, 보유 아이템, 조작 재개, 배경음악 출력 및 보스방 입장 안내 확인
- **[연동 기능 8건](Assets/Tests/PlayMode/FinalJourneyChecks.cs)** · 지역 이동, 배경음악, 무기 획득, 기둥 파괴, 적 처치와 Key2 획득, 사격 스위치, 다리 스위치와 Key3 획득을 [항목별로 확인](Docs/TestStrategy.md#메인-시나리오-연동-테스트)

[기존 Windows 플레이어 반복 테스트](Docs/SetupGuide.md#메인-시나리오-반복-측정) · 매회 Zone 1 출발, 1배속, 배경음악 켬, 조작 보조 없음

- **20회 중 18회 완주(90%)** · 완주 시간 중앙값 3분 43초, 나머지 2회는 Zone 4에서 제한 시간 10분 초과
- 체크포인트 강제 복귀 19회와 부활 10회 모두 조작 재개. 지역 방문 118회 모두 배경음악 출력 확인
- 반복 측정은 전체 TC 57건의 집계에서 제외

## 독립 기능 테스트

정상적으로 완주해도 지나칠 수 있는 조건은 [별도 실행](Docs/SetupGuide.md#독립-기능-테스트). 구간별 ONNX 모델과 테스트용 키 입력을 사용하며, 최종 모델의 완주율 집계에서 제외

| TC | 실행 조건 | 기대 결과 |
|---|---|---|
| PM-03 | Zone 2 첫 방문에 Key1을 획득하는 경로와 재방문에 획득하는 경로로 각각 진행 | 두 경로 모두 Zone 4 진입 후 무기 2종과 열쇠 2개 유지 |
| AI-04 | 지팡이, 총, Key2를 지급한 뒤 Zone 2 귀환 지점에서 시작 | Key1 획득 후 출구까지 열쇠 2개 유지 |
| AI-05 | 상자를 압력판에 올리고 발판 탑승 후 약 0.64초간 모든 키 해제 | 발판과 캐릭터가 같은 방향으로 각각 0.25 초과 이동. 이후 적 처치와 스위치 사격 후 문 통과 |
| AI-08 | Zone 4 입구에서 무기 2종과 열쇠 2개를 지급한 뒤 상자를 밀고 산성 웅덩이에 추락 | 체력 4로 체크포인트 복귀, 열린 문과 아이템 유지 및 추가 피해 없이 건너기 |

## Qase 등록과 결과 대조

실행기에서 **Qase 등록** 선택 시 TC별 결과 전송. 연동 테스트 9건의 소요 시간은 메인 시나리오에 한 번만 반영. 독립 기능 테스트는 각 실행 시간 별도 기록

- **최초 등록** · 엑셀 명세서의 사전 조건, 테스트 절차, 기대 결과를 바탕으로 Qase에 TC 생성
- **재실행** · 기존 TC에 새 실행 이력 추가

![Qase Test Run #5 전체 화면. 메인 시나리오 연동 9건과 독립 기능 4건의 결과, 오른쪽의 전체 진행률과 소요 시간](Docs/Media/qase-test-run.png)

**Test Run #5** · [Qase API](Tools/QaseApi.ps1)로 재조회한 57건 모두 엑셀의 TC별 결과와 일치. 실행 시간은 Unity XML과 대조

[실행기 연동 방법](Docs/Qase.md) · [중복 등록 및 오류 처리 테스트](Tools/Test-Qase.py)

### 이전 전체 테스트에서 실패한 3건의 재검증

| TC · Qase ID | 이전 실행 · Test Run #1 | 재검증 · Test Run #5 |
|---|---|---|
| TC-BOX-001 · UD-15 | 상자를 다시 밀고 나서 이동과 점프 불가 | **Fail** · 같은 현상 3회 재현. [버그 리포트](BugReports/BUG-001-BoxSoftlock/README.md) |
| AI-05 · UD-35 | 탑승 후 발판과 함께 이동하는지 미확인 | **Pass** · 독립 기능 테스트에서 키를 놓은 뒤 발판과 캐릭터가 함께 왼쪽으로 이동 |
| AI-07 · UD-37 | 세 번째 열쇠 획득 전 캐릭터 사망 | **Pass** · 메인 시나리오에서 다리 스위치 2개 작동 후 Key3 접촉과 획득 확인 |

## 실패 기록 수집과 Qase 자동 첨부

Windows 실행기와 Unity 에디터에서 실패 기록을 회차별로 저장

- **PlayMode** · 실패 직전과 실패 시점의 게임 화면 자동 캡처 및 오류 로그 수집
- **EditMode** · 오류 로그만 수집

실행기의 [실패 기록](Docs/SetupGuide.md#실패-기록)에서 파일 확인 가능. **Qase 등록** 선택 시 해당 TC의 실행 결과에 스크린샷과 [전송용 오류 로그](Docs/Qase.md#실패-기록-첨부) 자동 첨부

<table>
  <tr>
    <th>Unity 에디터 · TC-BOX-001 · 1회차</th>
    <th>Qase Test Run #5 · UD-15</th>
  </tr>
  <tr>
    <td width="49%" align="center">
      <img src="Docs/Media/TC-BOX-001_Box1_before.png" width="100%" alt="상자 오른쪽에 멈춘 캐릭터의 실패 직전 화면"><br>
      실패 약 0.45초 전<br><br>
      <img src="Docs/Media/TC-BOX-001_Box1_failure.png" width="100%" alt="이동과 점프 입력 후에도 상자 옆에 남아 있는 캐릭터"><br>
      실패 시점
    </td>
    <td width="51%" align="center">
      <img src="Docs/Media/qase-attachments.png" width="100%" alt="Qase 상자 조작 테스트의 3회분 결과와 첨부된 화면 6장 및 오류 로그 3개">
    </td>
  </tr>
</table>

상자 조작 실패 3회분을 UD-15 한 건에 첨부. 화면 6장과 오류 로그 3개의 파일명, 크기, 식별자를 Qase에서 다시 조회해 전송 기록과 대조

[화면 캡처 코드](Assets/Tests/PlayMode/FailureCapture.cs) · [오류 로그 수집](Tools/FailureEvidence.ps1) · [Qase 첨부 파일 처리](Tools/QaseAttachments.ps1)

## 결함 재현 예시

[상자 조작 불능 보고서](BugReports/BUG-001-BoxSoftlock/README.md) · 2026.12.21 원본 Zone 4에서 1배속으로 재현. 강화학습 모델과 조작 보조 미사용

1. 상자를 밀다가 잠시 멈춘 뒤 다시 밀면서 웅크리기와 사격을 동시에 입력
2. 모든 키를 놓은 뒤 반대 방향 이동과 점프 입력

| 관찰 항목 | 일반 밀기 | 밀기를 멈췄다가 복합 입력으로 다시 밀기 |
|---|---|---|
| 이동 입력 후 캐릭터 X 좌표 0.25 이상 증가 | 0.10초 후 | 2초 관찰 중 이동 없음 |
| 점프 입력 후 캐릭터 Y 좌표 0.25 이상 증가 | 0.04초 후 | 높이 변화 없음 |
| 새 프로세스 3회 | 3회 정상 | 3회 조작 불능 재현 |

[입력 코드](Assets/AIAutomation/BoxReplay.cs) · [검증 코드](Assets/Tests/PlayMode/Regression/BoxTests.cs) · [3회 반복 실행 방법](Docs/SetupGuide.md#상자-조작-불능-재현)

## 열쇠 누락 검출 실험 PM-03

Zone 4 진입 후 소지품과 조작권이 복원된 시점에 필수 아이템 4종 보유 여부 확인  
두 번째 실행에서만 테스트 코드로 Key1을 제거해 나머지 두 회차와 결과 비교

| 실행 | 검사 시 보유품 | Unity 결과 |
|---|---|---|
| A 정상 | Staff · Gun · Key1 · Key2 | Pass |
| B 의도적 제거 | Staff · Gun · Key2 | Fail · `INVENTORY_LOST Key1` |
| C 제거 옵션 해제 | Staff · Gun · Key1 · Key2 | Pass |

[검사 직전 Key1 제거](Assets/Tests/PlayMode/OriginalSceneTests.cs) 회차에서만 누락 검출. [세 회차의 결과를 비교](Docs/SetupGuide.md#key1-소실-검출)해 테스트 코드의 검출 여부 확인

## 저장소 안내

| 경로 | 확인할 내용 |
|---|---|
| [Docs](Docs) | [테스트 범위와 통과 기준](Docs/TestStrategy.md), [TC 명세서](Docs/TestCases.xlsx), [설치와 실행](Docs/SetupGuide.md), [Qase 연동](Docs/Qase.md) |
| [Assets/Tests](Assets/Tests) | 단위 테스트, 기능 테스트, 메인 시나리오 연동 테스트, 독립 기능 테스트, 테스트 환경 및 자동화 코드 검증 |
| [QaWindow.cs](Assets/Tests/Editor/QaWindow.cs) · [QaRunner.cs](Assets/Tests/Editor/QaRunner.cs) | 에디터에서 실행 범위 선택, TestRunnerApi로 EditMode와 PlayMode 순차 실행, TC별 결과 조회 |
| [Assets/FinalRoute](Assets/FinalRoute) · [Tools/FinalRoute](Tools/FinalRoute) | 메인 시나리오 게임 상태 관측, 모델 추론, 가상 키보드 입력과 결과 기록 |
| [Assets/AIAutomation](Assets/AIAutomation) | 정책 전환, 가상 키보드 입력, 관측 및 재생 |
| [Config](Config) | [일반 57건과 진단 6건](Config/CaseCatalog.json), [16개 구간](Config/RouteSpec.json), 시작 조건과 파일 해시 |
| [Assets/MLAgents/Models](Assets/MLAgents/Models) | 독립 기능 테스트, 구간별 단독 실행 및 이전 모델 비교용 ONNX 모델 16개 |
| [ReinforcementLearning](ReinforcementLearning/README.md) | 메인 시나리오 모델 `best-9034.pt`와 모델별 실행 조건 |
| [Tools](Tools) | [Windows 실행기 소스](Tools/Launcher), [테스트 실행](Tools/Run-QA.ps1), 설치와 결과 집계 스크립트 |
| [BugReports](BugReports/BUG-001-BoxSoftlock/README.md) | 상자 조작 불능 재현 절차와 입력 조건별 비교 결과 |
| [Docs/Media](Docs/Media) | README에 사용한 실제 화면과 플레이 GIF |

테스트 결과와 오류 로그는 실행한 PC의 게임 프로젝트에 저장. Unity 설치 없이 [샘플 데이터로 엑셀 집계](Docs/SetupGuide.md#샘플로-집계-확인)와 [Qase 모의 연동](Docs/Qase.md#계정-없이-검사) 확인 가능

## 실행 환경

저장소 복제 후 [별도로 준비한 2D Game Kit 프로젝트](Docs/SetupGuide.md#unity에서-실행)에 QA 파일 설치. 메인 시나리오와 전체 테스트는 저장소에서 [QA 전용 Python 환경](Docs/SetupGuide.md#메인-시나리오-연동-테스트) 준비<br>
[설치와 실행](Docs/SetupGuide.md) · [의존성과 출처](THIRD_PARTY.md)

**Unity 에디터** · [QA Automation](Docs/SetupGuide.md#unity-에디터-실행기)의 **이전 기록**에서 실행 폴더 선택 후 TC별 결과와 소요 시간 조회  
실행 기록 저장 위치는 프로젝트 내 `TestResults/<실행 ID>/`

**Windows 실행기** · QA 파일 설치 후 [Build-Launcher.cmd](Build-Launcher.cmd)를 한 번 실행해 `UnityQA.exe` 생성  
[실행기에서 테스트 선택](Docs/SetupGuide.md#windows-실행기) 후 **테스트 실행** 버튼으로 시작. 메인 시나리오는 별도 플레이어 빌드에서 검증

**자동 플레이 모델**

- `best-9034.pt` · 메인 시나리오와 전체 테스트에서 1배속, 배경음악 켬, 조작 보조 없이 실행
- 구간별 ONNX 모델 · 독립 기능 테스트는 1배속, 지정된 입력과 [조작 보조](ReinforcementLearning/README.md) 사용. 기존 구간별 모델 비교 실행 시 배속과 조작 보조 선택 가능

**[엑셀 집계](Docs/SetupGuide.md#엑셀-결과본-만들기)** · 메인 시나리오는 최종 모델 결과를 기본으로 집계. 이전 모델과 비교할 때는 `-JourneyModel Legacy`로 별도 결과본 생성

**[Qase 설정](Docs/Qase.md)** · 실행기에 프로젝트 코드와 API 토큰 저장. 등록할 실행 기록과 대상 프로젝트 확인 후 전송
