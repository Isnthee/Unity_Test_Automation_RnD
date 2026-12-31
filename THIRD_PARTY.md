# 출처와 포함 범위

| 항목 | 출처와 저장소 구성 |
|---|---|
| 2D Game Kit 5.0 | Unity에서 제공하는 샘플. [Unity Asset Store](https://assetstore.unity.com/)에서 **2D Game Kit** 별도 설치 필요. 원본 코드, 씬, 프리팹, 그래픽, 음악, 패키지와 실행 빌드는 저장소에서 제외 |
| Unity Editor 및 패키지 | Unity Test Framework, Input System, ML-Agents, Inference Engine, Cinemachine, URP 사용. 저장소에는 [검증 당시 버전](Config/Dependencies.json) 기록. 패키지는 Unity에서 별도 설치 |
| 자동화 코드 | 프로젝트의 구간별 학습 로직에서 정책 추론과 관측 부분을 분리해 수록. 가상 키보드, 원본 씬 관측기, 테스트와 실행 도구 포함. 원본 게임 클래스는 별도 프로젝트에서 참조 |
| 최종 메인 시나리오 모델 | EllenRoute에서 학습한 [best-9034.pt](ReinforcementLearning/Final/best-9034.pt) 사용. [모델 해시와 적용 범위](ReinforcementLearning/README.md), [로컬 추론 코드](Tools/FinalRoute), [Unity 연결 코드](Assets/FinalRoute) 포함. 전체 학습 프로젝트와 학습 실행 이력 제외 |
| Python 실행 환경 | CPU 추론에 Python 3.12, NumPy 2.4.4, PyTorch 2.11.0 사용. [준비 절차](Docs/SetupGuide.md#메인-시나리오-연동-테스트)에 따라 [설치 스크립트](Tools/Setup-Python.ps1)로 저장소별 가상환경 구성. 인터프리터와 패키지는 저장소에서 제외 |
| 구간별 ONNX 16개 | 외부 사전 학습 가중치 없이 이 프로젝트에서 PPO로 학습. 독립 기능 테스트, 구간별 단독 실행 및 이전 모델 비교에 사용. [모델별 SHA-256](Config/Models.sha256)과 Unity 임포트용 메타 파일 포함 |
| 테스트 자료 | [원본 대조 목록](Config/KitScriptsAndScenes.sha256)에 원본 경로와 SHA-256만 기록. [README 화면 자료](Docs/Media)는 실제 테스트 및 Qase 연동 화면. [씬 전환](Config/TransitionSamples.json)과 [결과 집계 검사](Tools/New-QASample.ps1)에는 별도 샘플 데이터 사용 |

게임 명칭과 클래스명은 테스트 대상 식별용으로 사용. 이 저장소의 별도 오픈 소스 라이선스는 미지정
