using System;
using System.Collections;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.TestTools;

namespace Jeomseon.Unity.Addressables.Ownership.Tests
{
    public sealed class AutoLoadAddressablesLeaseTests
    {
        // GUID of the existing Addressables Basic Usage SampleMessage asset. Run in a project
        // with that sample asset marked Addressable and the editor's Use Asset Database play mode.
        private const string MessageGuid = "93b08c0fa97b4f4c84522751feefafac";

        [UnityTest]
        public IEnumerator SerializedReference_TransferStaleArrivalAndCancellation()
        {
            async Awaitable Run()
            {
                using var service = new AddressablesService();
                var ownerObject = new GameObject("Addressables AutoLoad contract test");
                try
                {
                    var owner = ownerObject.AddComponent<ManagedAddressablesOwner>();
                    var reference = new AssetReferenceT<TextAsset>(MessageGuid);
                    using var initial = await service.LoadAssetReferenceAsync(reference);
                    owner.SetAsset(initial);
                    var staleOperation = service.LoadAssetReferenceAsync(reference);
                    var winnerOperation = service.LoadAssetReferenceAsync(reference);
                    using var winner = await winnerOperation;
                    owner.SetAsset(winner);
                    using var stale = await staleOperation;
                    // The generation fence is exercised separately in AutoLoadContractTests.
                    // This deliberately delivers the real losing lease after publication.
                    stale.Dispose();
                    Assert.That(initial.IsValid || stale.IsValid, Is.False);
                    Assert.That(service.ActiveResourceCount, Is.EqualTo(1));
                    Assert.That(owner.Asset, Is.SameAs(winner.Asset));

                    using var cancel = new CancellationTokenSource();
                    var canceledOperation = service.LoadAssetReferenceAsync(reference, cancel.Token);
                    cancel.Cancel();
                    try
                    {
                        using var unexpected = await canceledOperation;
                        // A cached operation can finish synchronously before Cancel. In this case
                        // the receiver must still release its result, as for a stale completion.
                        unexpected.Dispose();
                    }
                    catch (OperationCanceledException) { }
                    Assert.That(service.ActiveResourceCount, Is.EqualTo(1));

                    using var transferred = owner.TakeAsset();
                    UnityEngine.Object.Destroy(ownerObject);
                    await Awaitable.NextFrameAsync();
                    Assert.That(transferred.IsValid, Is.True);
                    Assert.That(service.ActiveResourceCount, Is.EqualTo(1));
                    transferred.Dispose();
                    Assert.That(service.ActiveResourceCount, Is.Zero);

                    using var preCanceled = new CancellationTokenSource();
                    preCanceled.Cancel();
                    var sawCancellation = false;
                    try
                    {
                        using var unexpected = await service.LoadAssetReferenceAsync(reference, preCanceled.Token);
                    }
                    catch (OperationCanceledException) { sawCancellation = true; }
                    Assert.That(sawCancellation, Is.True);
                    Assert.That(service.ActiveResourceCount, Is.Zero);
                }
                finally
                {
                    if (ownerObject != null) UnityEngine.Object.Destroy(ownerObject);
                }
            }

            return Run();
        }
    }
}
