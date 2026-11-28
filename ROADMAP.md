# Addressables Ownership 로드맵

## 0.1

- 기존 Asset lease 및 prefab instance handle을 생성 코드가 직접 보관
- `[ManagedAsset]` 생성 setter를 통한 교체 및 owner 파괴 자동 해제
- 독립 asset retain 및 lease/instance handle ownership transfer 경로
- `IReadOnlyList<T>` 기반 Addressables collection 자동 수명 관리
- 실행 가능한 TextAsset Addressables Scene Sample

## 이후

- 조건 분기와 반복문을 포함하는 Control Flow Graph 기반 borrowed asset escape 진단
- Collection 부분 실패·취소 및 prefab 외부 Destroy 정책과의 통합 검증

## ADDR-OWN-AUTOLOAD (제안, ID 확정 대기)

> 상태: ADR 제안. 구현 승인 전이며 공개 API와 아래 결정 대기 항목은 확정되지 않았다.
> 조사 기준은 이 저장소 `dba303120c82ca1ea4f9f1c2a685fb4fee9678d5`,
> Addressables `913f2f06a0dd42d0e625b440d1eb7135a86622bd`, Ownership
> `8537a22509b8e24ec0a42679c21527fe965e000b`이다.

### 목표

다음 선언만으로 직렬화된 `AssetReferenceT<T>`를 로드하고, 결과 lease를 component owner의
수명에 연결하며, 성공 시 partial hook을 호출할 수 있게 한다.

```csharp
[ManagedAsset(AutoLoad = true), SerializeField]
private AssetReferenceSprite _portrait;

partial void OnPortraitLoaded(Sprite sprite);
```

기존 `UnityEngine.Object` 필드의 수동 `Set`/`Clear`/`Retain`/`Take` 계약은 호환성을
유지한다. `AssetReferenceT<T>` 필드는 직렬화된 입력이며, 생성 코드는 별도의 비직렬화
결과와 `AddressableAssetLease<T>`를 보관해야 한다.

### 제안 계약

1. 생성 코드는 owner에 Unity message(`Awake`, `Start`, `OnEnable`, `OnDisable`,
   `OnDestroy`)를 선언하지 않는다. 사용자가 같은 message를 이미 선언한 경우와 충돌하기
   때문이다. 대신 패키지의 `ManagedAssetAutoLoadHost`가 같은 GameObject의 생성된 내부
   loader 계약을 호출한다. owner에는 `RequireComponent`를 생성하거나 동등한 명시적 연결을
   사용하되, 기존 prefab/scene에 host가 자동 보강되는지는 구현 전에 Unity 검증으로 확정한다.
2. 자동 로드는 component 생애에 한 번 시작한다. disable은 진행 중 load를 취소하거나 보유
   lease를 해제하지 않고, re-enable도 다시 로드하지 않는다. owner 파괴만 취소와 해제를
   수행한다. 활성화마다 새로고침이 필요한 소비자는 명시적 `LoadPortraitAsync`를 호출한다.
3. 서비스는 같은 GameObject 또는 가장 가까운 부모의 `AddressablesHost.Service`에서만 얻는다.
   씬 전체 검색, 정적 singleton, 새 기본 service의 암묵적 생성은 하지 않는다. host가 없거나
   둘 이상의 동등한 후보가 있으면 로드를 시작하지 않고 문맥이 포함된 오류를 기록한다.
4. `LoadPortraitAsync`는 호출 시 `AssetReference`를 snapshot으로 잡고
   `LoadAssetReferenceAsync<T>`를 호출한다. 새 load, `SetPortrait`, `ClearPortrait`, `TakePortrait`
   중 하나가 먼저 발생하면 이전 요청은 obsolete가 된다. 마지막 요청만 결과를 교체하고,
   늦게 완료된 요청의 lease는 즉시 dispose한다. 취소가 실제 Addressables operation을 중단하지
   못하더라도 완료 후 handle이 release되는 현재 Addressables 계약을 유지한다.
5. 성공한 결과는 기존 교체 경로와 동일하게 lifetime host에 등록한다. 새 lease 등록과 필드
   교체가 성공한 뒤 이전 등록과 lease를 한 번만 dispose하고, 그 다음
   `OnPortraitLoaded(Sprite)`를 호출한다. hook 예외는 ownership을 되돌리지 않고 Unity 예외로
   보고한다.
6. owner 파괴 취소와 obsolete 요청 취소는 정상 종료로 취급하고 실패 hook을 부르지 않는다.
   그 밖의 실패는 기존 값과 lease를 유지하고 오류를 기록한 뒤, 채택할 경우
   `OnPortraitLoadFailed(Exception)`을 호출한다. 실패 hook의 공개 계약 채택 여부는 아래
   결정 항목이다.

현재 근거는 `AddressablesService.LoadAssetAsync`가 성공 후 lease를 추적하고 실패·취소 시
operation handle을 release한다는 점, `LoadAssetReferenceAsync`가 `RuntimeKey`를 같은 경로로
전달한다는 점, 생성된 교체 코드가 다음 lease를 먼저 host에 등록한 뒤 이전 lease를 dispose한다는
점이다. `OwnershipLifetimeHost`는 owner 파괴만 관찰하며 enable/disable이나 load 시작 기능은 없다.

### 결정 대기 및 의존성

- `ManagedAssetAutoLoadHost`가 `AddressablesHost`를 찾는 정확한 범위(같은 GameObject만 또는
  가장 가까운 부모 포함)와 누락 시 진단 형식을 승인해야 한다.
- `RequireComponent`가 기존 prefab/scene에 적용되는지 검증하고, 적용되지 않으면 editor migration
  또는 명시적 host 추가 절차 중 하나를 선택해야 한다.
- `OnXLoadFailed(Exception)`을 공개 생성 계약으로 채택할지, 로그만 제공할지 결정해야 한다.
- `LoadXAsync`의 반환형과 접근 제한자는 Ownership의 생성 멤버 접근 제한자 설계와 함께 확정해야
  한다. 이름 충돌 진단이 마련되기 전에는 `X`, `LoadXAsync`, `OnXLoaded`, 실패 hook 이름을
  확정할 수 없다.
- `Set`/`Clear`/`Take`가 진행 중 load를 obsolete로 만드는 공통 exchange 경로가 필요하므로
  Ownership 생성기 변경과 조정해야 한다. 이 조정 없이 Addressables Ownership만 구현하지 않는다.
- `ManagedAssetCollection`과 `AssetLabelReference` 자동 로드는 별도 ADR로 미룬다.

### 계획된 검증

- 생성기 probe: `AssetReferenceSprite`의 결과 타입 추론, 생성 member/hook, 기존 Unity message와
  무충돌, 이름 충돌 진단, 접근 제한자 조합.
- EditMode: host/service 누락·중복, 수동 `Set`/`Clear`/`Take`와 진행 중 load의 세대 교체,
  hook 예외에서도 lease 보존.
- PlayMode: 성공, Addressables 실패, 파괴 취소, disable/re-enable 중 단일 load, 빠른 재호출에서
  마지막 요청 승리, stale lease release, owner 파괴 및 service 파괴 순서에서 이중 release 없음.
- prefab/scene: 기존 직렬화 객체에 required host가 보강되는지와 domain reload 후 중복 시작 여부.

이번 단계는 정적 소스 조사와 ADR 문서화만 수행했으며 Unity 실행과 생성기 구현 검증은 하지 않았다.
