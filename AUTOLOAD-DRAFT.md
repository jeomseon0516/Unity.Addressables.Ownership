# Addressables AutoLoad — paired draft

**Do not merge or release this draft independently.** It requires the paired
Unity.Ownership generator draft. The published generator and current manifest
pin do not implement this contract. The manifest versions are intentionally
unchanged: review the paired generator first, then select and publish an
approved core version and update the adapter dependency before adapter merge.
For review, point a disposable Unity project at both exact local checkouts;
do not install this branch alone or change a production project's dependency.

## Staging contract

- Omitted or false AutoLoad keeps existing manually managed fields unchanged.
- Opt-in accepts exactly one managed field on a sealed, non-generic top-level
  partial MonoBehaviour, and one opt-in owner per GameObject.
- Set an AssetReferenceT<T> (or typed subclass) in a mutable instance
  SerializeField. The owner must declare RequireComponent(typeof(ManagedAssetAutoLoadHost)).
  Wire that host explicitly on existing assets rather than relying on migration.
  The host starts at its first Start, resolves the local or nearest parent
  AddressablesHost, and does not search globally or start again on re-enable.
- Unsupported field/owner/missing requirement/naming collisions fail compilation
  with JMO1015; ambiguous runtime owners and missing service log and do not start.
  A failed host setup cannot dispose a manually supplied lease.
- Borrowed getter, Set, Clear and Take share one generation. Later manual
  operations invalidate a pending result; stale returned leases are disposed.
  Owner cancellation, host closure, and transferred lease lifetimes differ:
  Take leaves disposal with the caller. Cancellation of an in-flight remote
  download is not promised; this is a result/ownership fence. Public generated
  callback/Retain policy and multiple-field/owner support remain out of scope.

## Evidence and review steps

Use Unity 6000.6.0f1, Unity Addressables 2.11.2, both paired draft checkouts
and the public Addressables Basic Usage SampleMessage.txt + original meta,
enabled using the default group and Use Asset Database. See test sources and
Experiments~/AutoLoad/RealGeneratedPath; copy the latter to a disposable Assets
folder, with FixtureSetup/PrepareAddressableFixture.cs and RepeatEnterPlay/NoDomainCycle.cs under Assets/Editor for the
no-domain-reload probe. Put the original sample text and meta under
Assets/AddressableFixture and run PrepareAddressableFixture.Setup once before
tests to select the Asset Database catalog even on fresh Library folders.

Synthetic prefab and scene fixtures preserve input GUID and original disk bytes.
Unity may reconstruct the required host in memory on import/open; this is not
a bulk migration guarantee for real assets or compiled player builds.
Default domain reload was tested for one entry; DisableDomainReload was tested
for three same-editor Play/Stop cycles with normal scene reload enabled. Local
catalog/asset database only; no remote catalog, external network timing,
disabled scene reload, or production deployment verification.

Add runtime/CI coverage for remaining release platforms and validate upgraded
consumer projects and transitive package versions before merging. Do not list
the feature as released under the existing 0.x version.
