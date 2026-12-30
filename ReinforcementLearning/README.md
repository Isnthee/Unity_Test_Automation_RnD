# 자동 플레이 모델과 테스트 조건

모델의 역할은 캐릭터 조작. 아이템 획득과 유지, 발판 이동, 씬 전환 등 실제 게임 동작은 [Unity Test Framework의 테스트 코드](../Assets/Tests/PlayMode)에서 확인

| 테스트 | 모델 | 시작 조건과 조작 방식 |
|---|---|---|
| 메인 시나리오 1건 | [best-9034.pt](Final/best-9034.pt) | Zone 1부터 보스방 입구까지 단일 모델로 16개 구간 연속 진행. 1배속, 배경음악 켬, 조작 보조 없음 |
| 주요 기능 자동 플레이 12건 | [구간별 ONNX 모델 16개](../Assets/MLAgents/Models) | 검증할 기능에 맞춰 시작 위치와 선행 아이템 준비. 한 TC에서 여러 구간의 모델 사용 가능 |

[테스트 범위와 통과 기준](../Docs/TestStrategy.md) · [실행 방법](../Docs/SetupGuide.md#메인-시나리오-테스트) · [메인 시나리오 반복 테스트](../README.md#메인-시나리오-테스트)

## 메인 시나리오 · E2E-01

1. Unity와 Python에서 EllenRoute 최종 모델의 SHA-256을 아래 기준값과 대조
2. [Python 추론 코드](../Tools/FinalRoute/policy/frozen.py)에서 게임 내부 상태, 지형, 다음 목표와의 거리, 적의 위치를 바탕으로 8개 키의 입력 조합 선택
3. [Unity 연결 코드](../Assets/FinalRoute/FinalBridge.cs)에서 선택한 키를 보정 없이 가상 키보드로 전달. [PlayMode 테스트](../Assets/Tests/PlayMode/FinalJourneyTests.cs)에서 실제 입력과 모델의 선택 대조
4. 체크포인트 복귀 또는 부활 후 같은 모델로 조작 재개. 이전 플레이 기록 재생 없이 진행

```text
1645b76e7992a7e87d2047780379e4abf47513a1db52ebd06be2638cad087516
```

## 주요 기능 자동 플레이 · 구간별 ONNX 모델

[구간별 모델과 실행 순서](../Config/RouteSpec.json) · [모델별 SHA-256](../Config/Models.sha256) · [주요 기능 12건의 검증 코드](../Docs/TestStrategy.md#주요-기능-자동-플레이-테스트)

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
