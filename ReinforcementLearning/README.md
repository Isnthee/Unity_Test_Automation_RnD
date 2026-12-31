# 자동 플레이 모델과 테스트 조건

모델의 역할은 캐릭터 조작. 아이템 획득과 유지, 발판 이동, 씬 전환 등 실제 게임 동작은 [Unity Test Framework의 테스트 코드](../Assets/Tests/PlayMode)에서 확인

| 테스트 | 모델 | 시작 조건과 조작 방식 |
|---|---|---|
| 메인 시나리오 연동 테스트 9건 | [best-9034.pt](Final/best-9034.pt) | Zone 1부터 보스방 입구까지 단일 모델로 16개 구간 연속 진행. 1배속, 배경음악 켬, 조작 보조 없음 |
| [독립 기능 테스트 4건](#독립-기능-테스트) | [구간별 ONNX 모델](../Assets/MLAgents/Models) | 열쇠 획득 경로 2종을 포함해 5회 실행. 첫 방문 열쇠 획득, 발판 탑승 후 대기, 추락 후 재시도에 지정 입력 사용 |
| 구간별 단독 실행 및 이전 모델 비교 | [구간별 ONNX 모델 16개](../Assets/MLAgents/Models) | 구간별 테스트에서 필요에 따라 시작 위치와 선행 아이템 준비. 한 TC에서 여러 구간의 모델 사용 가능 |

[테스트 범위와 통과 기준](../Docs/TestStrategy.md) · [실행 방법](../Docs/SetupGuide.md#메인-시나리오-연동-테스트) · [메인 시나리오 반복 테스트](../README.md#메인-시나리오-연동-테스트)

## 메인 시나리오 연동 테스트

1. Unity와 Python에서 EllenRoute 최종 모델의 SHA-256을 아래 기준값과 대조
2. [Python 추론 코드](../Tools/FinalRoute/policy/frozen.py)에서 게임 내부 상태, 지형, 다음 목표와의 거리, 적의 위치를 바탕으로 8개 키의 입력 조합 선택
3. [Unity 연결 코드](../Assets/FinalRoute/FinalBridge.cs)에서 선택한 키를 보정 없이 가상 키보드로 전달. [PlayMode 테스트](../Assets/Tests/PlayMode/FinalJourneyTests.cs)에서 실제 입력과 모델의 선택 대조
4. 체크포인트 복귀 또는 부활 후 같은 모델로 조작 재개. 이전 플레이 기록 재생 없이 진행
5. [같은 플레이에서 확인한 기능 8건](../Assets/Tests/PlayMode/FinalJourneyChecks.cs)은 완주 결과와 별도 집계. [해당 동작](../Docs/TestStrategy.md#메인-시나리오-연동-테스트)을 확인할 조건이 발생하지 않으면 Incomplete로 표시

```text
1645b76e7992a7e87d2047780379e4abf47513a1db52ebd06be2638cad087516
```

## 독립 기능 테스트

[`Conditions`와 `All`](../Docs/SetupGuide.md#독립-기능-테스트)의 독립 기능 4건은 1배속으로 실행. [실행기](../Tools/Run-QA.ps1)에서 입력 반복, 사격 보조, 정체 시 확률 행동과 고정 시간 간격 적용. 이동 보조 없음

| TC | 구간별 모델과 지정 입력의 역할 |
|---|---|
| AI-05 | Zone 4에서 상자로 압력판 작동 후 발판 탑승. [키를 모두 놓은 상태](../Assets/AIAutomation/EllenRun.cs)로 물리 32스텝(기본 설정 0.64초) 동안 [동반 이동 확인](../Assets/AIAutomation/StageSignal.cs) 후 모델 조작 재개 |
| AI-04 | [Zone 2 귀환 지점](../Assets/Tests/PlayMode/AIStage/KeyPickupTests.cs)에서 지팡이, 총, Key2 보유 상태로 시작. 모델이 Key1을 획득하고 출구까지 이동 |
| AI-08 | Zone 4 입구에서 지팡이, 총, Key1, Key2 지급. 모델이 문을 열고 상자를 민 뒤 [지정 입력](../Assets/AIAutomation/Zone4Replay.cs)으로 산성 지형에 추락해 체크포인트에서 재시도 |
| PM-03 | Zone 1에서 각각 출발. 첫 방문 획득은 [Key1 부근 이동·점프 입력 지정](../Assets/AIAutomation/EllenAgent.cs), 재방문 획득은 모델 조작. [실제 획득 시점과 Zone 4 진입 후 보유 상태](../Assets/Tests/PlayMode/OriginalSceneTests.cs) 확인 |

AI-05의 발판 대기 조건(`-ellenPlatformCheck`)은 `Conditions`와 `All`의 독립 기능 테스트에서 적용. `-Suite AIStage -Stage Zone4b`로 단독 실행 시 모델이 탑승 후 행동까지 선택

## 구간별 단독 실행 · ONNX 모델

[구간별 모델과 실행 순서](../Config/RouteSpec.json) · [모델별 SHA-256](../Config/Models.sha256) · [개별 테스트 실행 방법](../Docs/SetupGuide.md#선택-실행)

| 구간 | 주요 목표 |
|---|---|
| Zone1, Zone2 | 이동과 첫 씬 전환, Zone 3 진입 |
| Zone3a~d | 수직 발판 탑승, 무기 획득, 기둥 파괴, 전투와 Key2 획득 |
| Zone2b | 첫 방문에서 놓친 경우 Key1 획득, Zone 4 진입 |
| Zone4a~h | 상자·압력판·스위치 조작, 위험 지형 이동, Key3 획득과 승강기 이용 |
| Zone2c | 무기 2종과 열쇠 3종을 보유한 채 보스방 직전 도달 |

Zone3a의 파일명은 `Ellen.onnx`. 나머지 모델은 `EllenZone1.onnx`처럼 구간명 포함

- **입력** · [구간별 실행 코드](../Assets/AIAutomation/EllenRun.cs)에서 물리 4스텝마다 [에이전트](../Assets/AIAutomation/EllenAgent.cs)에 다음 행동을 요청하고 그 사이에는 직전 행동 반복. 가상 키보드 입력을 원본 PlayerInput에서 수신
- **조작 보조** · 입력 반복, 사격 보조, 정체 시 확률적 행동 선택 가능. 사격 보조에는 자동 발사 포함. 모든 조건에서 Key1 충돌 유지
- **이전 메인 시나리오** · [비교 실행](../Docs/SetupGuide.md#메인-시나리오-반복-측정) 시에만 `-LegacyJourney`로 구간별 모델 연결. 이동 보조를 켜면 상자 옆 복합 입력도 조정하므로 최종 모델의 완주율과 별도 집계

## 구간별 모델의 학습 조건

Unity ML-Agents의 PPO로 각 구간을 무작위 초기 가중치에서 학습. 이동 중심 구간과 전투·상자·스위치 구간에 서로 다른 관측값과 행동 분기 적용. 일부 게임 기능을 끈 학습 환경의 결과는 원본 게임의 QA 결과 집계에서 제외

저장소에는 테스트에 필요한 [ONNX 모델 16개](../Assets/MLAgents/Models)와 [실행 코드](../Assets/AIAutomation) 포함. 학습용 프로젝트와 중간 체크포인트는 제외
