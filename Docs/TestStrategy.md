# 테스트 범위와 통과 기준

[TC 명세서 57건](TestCases.xlsx) · [TC별 테스트 코드 목록](../Config/CaseCatalog.json) · [실행 및 결과 확인](SetupGuide.md)

## 테스트 범위

2D Game Kit의 Zone 1~4에서 Unity Test Framework로 검증. 보스방 입구까지 진행하며 Zone 5 진입과 보스전은 제외

| 구분 | TC | 실행 방식과 확인 항목 |
|---|---:|---|
| [단위 테스트](../Assets/Tests/EditMode/Unit) | 8 | EditMode에서 인벤토리와 체력 컴포넌트를 직접 호출해 중복 획득, 피해, 무적, 회복 확인 |
| [기능 테스트](#기능-테스트) | 18 | 원본 씬에서 모델 없이 열쇠 보유 조건, 피격과 부활, 무기 사용, 문과 발판 동작, 상자 조작 검증 |
| [주요 기능 자동 플레이 테스트](#주요-기능-자동-플레이-테스트) | 12 | 구간별 모델로 아이템 획득과 유지, 씬 전환, 배경음악, 기둥 파괴, 압력판과 스위치 작동 등 확인 |
| [메인 시나리오 테스트](../Assets/Tests/PlayMode/FinalJourneyTests.cs) | 1 | 단일 모델로 Zone 1부터 마지막 Zone 2까지 연속 플레이. 복귀 후 조작 재개와 보스방 입장 조건 확인 |
| [테스트 환경 및 자동화 코드 검증](../Assets/Tests/EditMode) | 18 | 원본 파일과 설정 대조, 모델 누락·진행 순서 오류·아이템 유실 검출, 도착 범위와 제한 시간 경계값 검사 |

### 기능 테스트

| TC | 건수 | 확인 항목 | 테스트 코드 |
|---|---:|---|---|
| PM-04 | 4 | 열쇠 3개 보유 및 열쇠별 1개 누락 시 보스방 문 동작 | [DoorTests.cs](../Assets/Tests/PlayMode/DoorTests.cs) |
| PM-05 | 2 | 체크포인트 강제 복귀와 사망 후 부활 | [RecoveryTests.cs](../Assets/Tests/PlayMode/RecoveryTests.cs) |
| PM-07~17 | 11 | 피격과 회복, 무기 사용, 문·스위치·발판 동작 | [GameplayTests.cs](../Assets/Tests/PlayMode/GameplayTests.cs) |
| TC-BOX-001 | 1 | 상자를 다시 민 뒤 이동과 점프 가능 여부 | [BoxTests.cs](../Assets/Tests/PlayMode/Regression/BoxTests.cs) |

### 주요 기능 자동 플레이 테스트

| TC | 건수 | 확인 항목 | 테스트 코드 |
|---|---:|---|---|
| PM-01, PM-03 | 2 | 첫 지역 이동, Zone 4 진입 후 Key1 유지 | [OriginalSceneTests.cs](../Assets/Tests/PlayMode/OriginalSceneTests.cs) |
| PM-02, AI-02·03·05·06·07 | 6 | Zone 2 복귀, 기둥·전투·발판·스위치·열쇠 | [StageTests.cs](../Assets/Tests/PlayMode/AIStage/StageTests.cs) |
| PM-06 | 1 | 씬 전환 전후 배경음악 재생 | [MusicTests.cs](../Assets/Tests/PlayMode/MusicTests.cs) |
| AI-01 | 1 | 지팡이와 총 획득 | [WeaponPickupTests.cs](../Assets/Tests/PlayMode/AIStage/WeaponPickupTests.cs) |
| AI-04 | 1 | Zone 2 재방문 시 Key1 획득과 Key2 유지 | [KeyPickupTests.cs](../Assets/Tests/PlayMode/AIStage/KeyPickupTests.cs) |
| AI-08 | 1 | 다리에서 추락 후 재시도 | [GameplayTests.cs](../Assets/Tests/PlayMode/GameplayTests.cs) |

## 시작 조건과 실제 게임 동작

- **단위 테스트** · UT-07은 무적 상태를 직접 설정해 피해 차단 확인. 실제 피격 후 무적 시작과 종료 시점은 PM-07에서 검증
- **기능 테스트** · PM-04는 열쇠 직접 지급, PM-05는 피해 직접 적용. PM-07~17은 원본 씬에서 시작 위치를 지정한 후 가상 키보드로 입력 재생. PM-08은 HP 4, PM-14와 PM-16은 총을 보유한 상태로 시작
- **구간별 자동 플레이** · 시작 위치와 보유 아이템 설정 후 조작 가능 여부 확인. AI-08은 무기와 열쇠 2개를 보유한 상태에서 모델로 문을 열고 상자 밀기. 추락과 재시도는 지정한 키 입력으로 재현
- **전환 순서 검증** · EM-05는 [샘플 3건](../Config/TransitionSamples.json)을 [경로 검증 코드](../Assets/Tests/Shared/RouteInventory.cs)에 입력. Zone 4 출구 통과 후 Zone 2에 진입하는 경우만 정상 처리. 출구 통과 기록이 없거나 Zone 2 진입 후에 도착하면 순서 오류 검출
- **게임 반응** · 아이템 접촉, 공격 적중, 상자와 압력판의 접촉 시점 기록. 이후 소지품 변경, 문 열림, 발판 이동, 씬 전환과 상태 복원 확인
- **테스트 종료** · 가상 입력 장치 제거, 이벤트 구독 해제, 포커스와 시간 설정 복원 확인

### 열쇠 획득과 유실 구분

[Key1](../Assets/Tests/Shared/RouteInventory.cs)은 Zone 2 첫 방문 또는 재방문 중 획득 가능. Zone 4 진입 전까지 미획득하거나 획득 후 유실 시 실패

- **PM-03** · 두 경로 모두 Zone 4에서 인벤토리 복원과 조작권 회복 후 Key1 보유 여부 확인
- **별도 검출 실험** · 같은 경로에서 정상 통과 → 검사 직전 Key1 제거 후 누락 검출 → 제거 옵션 해제 후 통과. 세 회차가 모두 기대 결과와 일치할 때만 `DEMO_VERIFIED` 기록

## 메인 시나리오 통과 기준

[최종 모델](../ReinforcementLearning/README.md)로 HP 5, 빈 인벤토리에서 시작. 1배속, 배경음악 켬, 조작 보조 없이 실행. 아래 조건을 모두 충족할 때만 통과

- **모델과 입력** · `best-9034.pt`의 해시값과 기준값 일치. 모델이 선택한 키와 가상 키보드 입력 일치
- **이동과 보유 상태** · Zone 1 → 2 → 3 → 2 → 4 → 2 순서로 씬 전환 5회, [16개 구간](../Config/RouteSpec.json) 순차 완료. 구간별 필수 아이템 보유 및 이전에 획득한 아이템 유지
- **복귀** · 체크포인트 복귀와 부활 허용. 전체 복귀 횟수와 조작 재개 횟수 일치
- **배경음악** · 씬 방문 6회 모두 음악 재생, 재생 위치 변화, Unity 오디오 소스와 리스너의 출력 신호 확인
- **도착** · 플레이 시간 600초 미만에 보스방 입구 도착. 목표 영역의 x·y 경계선은 제외. HP 1 이상, 무기 2종·열쇠 3종 보유, 캐릭터 조작 가능, 보스방 문 이미지와 입장 안내 표시

## 실패 분류

[수집기](../Tools/Collect-QA.ps1)에서 실행 대상과 Unity XML의 테스트명·개수, 종료 코드 대조. 준비 오류로 테스트를 진행하지 못한 TC는 Blocked, 목표 미도달 또는 기대 동작 미확인은 Fail로 기록

| 실행 기록 | QA 확인 항목 |
|---|---|
| `SETUP` 또는 결과 누락 | 실행 환경, 원본 파일과 시작 조건, XML 생성 여부 확인 |
| `RUN_FAIL` | 마지막 통과 구간과 중단 사유 확인. 메인 시나리오의 600초 제한 시간 초과 포함 |
| `ROUTE_SIGNAL` | 목표 지점 진입 여부, 구간 완료 횟수와 다음 모델 선택 기록 대조 |
| `ASSERTION_FAILED` | 기대 결과와 실제 동작이 달라진 시점의 입력 및 게임 상태 확인 |
| `INJECTION_DETECTED` | PM-03에서 의도적으로 제거한 Key1의 누락 검출. 해당 회차의 Unity 결과는 Fail 유지 |

최종 모델 해시 불일치, 키 입력 기록 누락 또는 통과 회차의 방문별 음악 출력 기록 누락 시 `ERROR` 처리. 게임 결함 등록 전 실행 환경과 기록의 유효성부터 확인

## 결과 해석과 추가 검증

- **집계 기준** · [전체 테스트](../README.md#전체-테스트-실행과-결과-집계)는 TC별로 집계. [메인 시나리오 반복 테스트](../README.md#메인-시나리오-테스트)는 시드별 완주 여부를 별도 집계
- **도구 자체 검사** · [샘플 데이터](../Tools/New-QASample.ps1)로 확인한 엑셀 집계 및 Qase 연동 결과는 게임 테스트 결과에서 제외
- **이동 발판** · PM-16·17과 AI-05는 서로 다른 위치에서 실행. AI-05는 탑승 후 캐릭터가 발판을 따라 이동하는지 재검증 필요
- **[상자 조작 불능](../BugReports/BUG-001-BoxSoftlock/README.md)** · 모든 키를 놓은 뒤 2초간 이동과 점프 불가. 이후 자연 회복 여부와 원인은 미확인
- **검증 한계** · 동일한 이동·점프 입력 110스텝으로 프레임 고정 전후 비교. 배경음악은 Unity 내부 출력 신호까지 확인. 에디터와 별도 빌드의 동작 차이 및 도입 전후 QA 공수는 추가 측정 필요
