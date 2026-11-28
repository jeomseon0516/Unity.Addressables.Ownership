# Review guide

- Addressables의 기존 lease/instance handle 수명과 공용 ownership handle이 1:1로 대응하는지 확인합니다.
- 교체·취소·owner 파괴에서 operation이 중복 release되지 않는지 확인합니다.
- 전역 asset registry나 별도 reference count를 추가하지 않습니다.
- `[ManagedAssetCollection]`은 `IReadOnlyList<T>` 필드에만 허용하며 기존
  `AddressableAssetCollectionLease<T>`를 직접 보관하는지 확인합니다.
- collection의 retain과 take가 서로 독립적인 lease를 유지하고 owner 파괴 시 이중 release되지 않는지
  확인합니다.

## AutoLoad ADR 검토

- 생성 코드가 owner의 기존 Unity message와 충돌하지 않고 별도 host를 통해 시작되는지 확인합니다.
- service 해석이 문서화된 local/parent `AddressablesHost` 범위에 한정되고 전역 검색이나 암묵적
  singleton을 만들지 않는지 확인합니다.
- disable/re-enable은 자동 load를 반복하거나 lease를 해제하지 않고, owner 파괴만 취소·해제하는지
  확인합니다.
- 재호출·`Set`·`Clear`·`Take`와 경쟁한 늦은 결과가 필드를 덮어쓰지 않으며 stale lease가 정확히
  한 번 release되는지 확인합니다.
- 실패는 기존 값과 lease를 보존하고, 취소는 실패로 보고하지 않으며, 성공 hook 예외가 ownership을
  되돌리거나 누수시키지 않는지 확인합니다.
- 기존 prefab/scene에서 auto-load host 연결이 실제로 보장되는지 Unity 검증 근거를 요구합니다.
- Ownership의 접근 제한자·이름 충돌 설계가 확정되기 전에 생성 member 이름이나 공개 API를
  확정하지 않습니다.
