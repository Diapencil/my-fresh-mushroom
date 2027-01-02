# My Fresh Mushroom 릴리즈 전 테스트 체크리스트

릴리즈마다 이 문서를 복사해 결과를 기록합니다. 자동 테스트는 **EditMode와 PlayMode에서 각각 한 번씩 Run All**을 실행합니다. 세이브 호환성 테스트는 PlayMode에 포함됩니다.

| 기록 항목 | 내용 |
|---|---|
| 릴리즈 버전 / 세이브 버전 | |
| 테스트 날짜 / 대상 OS | |
| 빌드 또는 커밋 | |
| 미해결 문제 / 관련 이슈 | |

## 1. Unity 자동 테스트

- [ ] 작업 중인 씬을 저장하고 플레이 모드를 종료합니다.
- [ ] **Window → General → Test Runner**를 열고 검색어와 필터를 지웁니다.
- [ ] **EditMode → Run All**을 클릭하고 완료될 때까지 기다립니다.
- [ ] **PlayMode → Run All**을 클릭합니다. 씬이 자동으로 전환되는 동안 게임을 조작하지 않습니다.

| 모드 | 테스트 클래스 | 검사 범위 |
|---|---|---|
| EditMode | `CultivationServiceTests`, `InventoryServiceTests` | 재배, 수확, 재화 증감과 예외 처리 |
| EditMode | `ForestGridTests`, `SpawnRecipeDatabaseTests`, `UiPrefabTests` | 시설 배치, 종균 레시피, UI 프리팹 참조 |
| PlayMode | `InitialSessionTests`, `ForestInteractionTests` | 초기 상태, 시설 조작, 숲 복원, 탐험, 카메라와 UI |
| PlayMode | `SessionSaveTests` | 저장, 복원, 마이그레이션과 배포 버전 호환성 |

## 2. 세이브 호환성과 복구 결과 확인

PlayMode 실행 결과에서 `SessionSaveTests`를 펼칩니다. 테스트는 임시 저장 폴더를 사용하므로 개인 세이브를 교체할 필요가 없습니다.

- [ ] [SaveFixtures](../Assets/Tests/SaveFixtures/) 아래의 모든 릴리즈별 JSON 파일이 `ReleaseSaveCompatibility`에 각각 표시되고 통과했습니다. 최초 배포본의 `v0.1.0/Normal.json`과 `v0.1.0/Exploration.json`도 확인합니다.
- [ ] 구버전 복원과 최신 버전 재저장 후의 재복원에서 재고, 시설, 재배, 숲 복원, 튜토리얼, 탐험 및 채집 기록이 유지됩니다.
- [ ] 아래 안전성 테스트가 모두 통과했습니다.

| 테스트 | 기대 결과 |
|---|---|
| `MigrationArchivesDistinctOriginalsWithoutReplacingEarlierCopies` | 업데이트 전 원본을 보관하고 기존 보관본을 덮어쓰지 않습니다. |
| `FailedLoadBlocksWritesAndPreservesBothFiles` | 복원할 수 없을 때 원본과 일반 백업을 모두 보호합니다. |
| `InvalidPrimaryRecoversThePreviousSnapshotAndRepairsThePrimary` | 원본이 손상되면 정상 백업으로 복구합니다. |
| `FailedContinueReturnsToTitleWithoutSavingInitialState` | 이어하기 실패 시 초기 상태를 저장하지 않고 타이틀로 돌아갑니다. |
| `ExplorationCyclesSurviveReloadAndOnlyConsumeSuccessfulEntries` | 탐험 주기가 유지되고 진입에 성공한 맵만 소진됩니다. |

## 3. 자동 테스트 통과 기준

- [ ] 두 모드 모두 실패 0건이며 의도하지 않은 미실행 항목이 없습니다.
- [ ] Console의 오류와 경고를 확인했습니다. 손상된 세이브나 저장 실패를 재현하는 테스트에서 나온 경고는 해당 테스트의 예상 동작과 대조합니다.
- [ ] 실패가 있었다면 원인을 수정하고 해당 항목을 선택해 **Run Selected**로 재검사했습니다. 검색과 필터를 지우고 두 모드에서 **Run All**로 최종 확인합니다.

## 4. 배포용 빌드에서 직접 확인

실제 배포할 빌드로 확인합니다. **새 게임이나 초기화 전에 개인 세이브 폴더 전체를 별도 위치에 백업하거나 테스트 전용 환경을 사용합니다.**

### 기본 플레이

- [ ] 게임을 실행하면 타이틀이 표시되고 새 게임을 시작할 수 있습니다.
- [ ] 튜토리얼이 활성화된 빌드에서는 마지막 단계까지 진행할 수 있습니다.
- [ ] 종균 제작 → 재배 → 물주기 → 수확 후 재고가 예상대로 변합니다.
- [ ] 시설 설치, 이동, 철거와 숲 복원이 정상적으로 반영됩니다.
- [ ] 탐험에 진입해 버섯을 채집하고 숲으로 돌아올 수 있습니다.

### 저장과 이어하기

- [ ] 타이틀로 돌아가 이어하기를 실행하면 재화와 시설 배치가 유지됩니다.
- [ ] 재배 중 게임을 정상 종료한 뒤 다시 실행하면 작물과 성장 상태가 유지됩니다.
- [ ] 탐험에서 일부만 채집하고 종료한 뒤 이어가면 같은 맵이 열리고 이미 채집한 위치에서 보상을 중복 획득할 수 없습니다.

### 화면과 사운드

- [ ] 대상 해상도에서 UI가 잘리거나 겹치지 않고 버튼이 입력에 반응합니다.
- [ ] 카메라 이동, 확대·축소, 화면 전환과 애니메이션이 정상적으로 동작합니다.
- [ ] 지역별 BGM 전환과 효과음 재생을 확인하고 재실행 후 음량 설정이 유지되는지 확인합니다.

## 5. 릴리즈 후 다음 테스트 준비

- [ ] 세이브 구조가 바뀌었다면 배포 빌드에서 대표 세이브를 생성해 `Assets/Tests/SaveFixtures/<릴리즈 버전>/`에 추가합니다. 기존 버전의 원본은 유지합니다.
- [ ] 일반 진행과 탐험 도중 등 구분하기 쉬운 이름으로 저장하고, 새 파일이 Test Runner의 `ReleaseSaveCompatibility` 목록에 표시되는지 확인합니다.
