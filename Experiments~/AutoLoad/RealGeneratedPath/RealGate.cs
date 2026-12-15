using System.Collections;
using System.Reflection;
using Jeomseon.Unity.Addressables;
using Jeomseon.Unity.Addressables.Ownership;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.TestTools;
[RequireComponent(typeof(ManagedAssetAutoLoadHost))]
internal sealed partial class RealGate : MonoBehaviour
{
    [SerializeField, ManagedAsset(AutoLoad = true)] private AssetReferenceT<TextAsset> _message;
    internal void Configure(string guid) => _message = new AssetReferenceT<TextAsset>(guid);
}
public class RealGeneratedPath
{
    [UnityTest]
    public IEnumerator TwoOptInOwners_DoNotStartEither()
    {
        var go = new GameObject("two owners");
        go.SetActive(false);
        try
        {
            var service = go.AddComponent<AddressablesHost>().Service;
            var a = go.AddComponent<RealGate>();
            var b = go.AddComponent<RealGate>();
            a.Configure("93b08c0fa97b4f4c84522751feefafac");
            b.Configure("93b08c0fa97b4f4c84522751feefafac");
            LogAssert.Expect(LogType.Error, "Staging AutoLoad requires exactly one opt-in owner per GameObject.");
            go.SetActive(true);
            yield return null;
            Assert.That(a.Message, Is.Null);
            Assert.That(b.Message, Is.Null);
            Assert.That(service.ActiveResourceCount, Is.Zero);
        }
        finally { Object.Destroy(go); }
    }

    [UnityTest]
    public IEnumerator MissingProvider_HostTeardownDoesNotReleaseManualLease()
    {
        async Awaitable Run()
        {
            const string key = "93b08c0fa97b4f4c84522751feefafac";
            using var manualService = new AddressablesService();
            var go = new GameObject("Missing provider fixture");
            go.SetActive(false);
            try
            {
                var owner = go.AddComponent<RealGate>();
                var host = go.GetComponent<ManagedAssetAutoLoadHost>();
                var lease = await manualService.LoadAssetReferenceAsync(new AssetReferenceT<TextAsset>(key));
                owner.SetMessage(lease);
                LogAssert.Expect(LogType.Error, "AutoLoad requires a local or parent AddressablesHost.");
                go.SetActive(true);
                await Awaitable.NextFrameAsync();
                // Unity prevents removing the required host while its owner exists.
                // Drive the actual cleanup callback first to isolate the lifetime ordering.
                typeof(ManagedAssetAutoLoadHost).GetMethod("OnDestroy",
                    BindingFlags.Instance | BindingFlags.NonPublic).Invoke(host, null);
                Assert.That(owner != null, Is.True);
                Assert.That(lease.IsValid, Is.True);
                Assert.That(owner.Message, Is.Not.Null);
                Object.Destroy(owner);
                await Awaitable.NextFrameAsync();
                Assert.That(lease.IsValid, Is.False);
                Assert.That(manualService.ActiveResourceCount, Is.Zero);
            }
            finally { Object.Destroy(go); }
        }
        return Run();
    }

    [UnityTest]
    public IEnumerator FirstActivationAndOwnership()
    {
        async Awaitable Run()
        {
            const string key = "93b08c0fa97b4f4c84522751feefafac";
            var go = new GameObject("fixture");
            go.SetActive(false);
            try
            {
                var service = go.AddComponent<AddressablesHost>().Service;
                await service.InitializeAsync();
                var owner = go.AddComponent<RealGate>();
                owner.Configure(key);
                Assert.That(go.GetComponent<ManagedAssetAutoLoadHost>(), Is.Not.Null);
                go.SetActive(true);
                for (var i = 0; i < 100 && owner.Message == null; i++) await Awaitable.WaitForSecondsAsync(.01f);
                Assert.That(owner.Message, Is.Not.Null);
                using var taken = owner.TakeMessage();
                go.SetActive(false);
                go.SetActive(true);
                await Awaitable.NextFrameAsync();
                Assert.That(owner.Message, Is.Null);
                using var lease = await service.LoadAssetReferenceAsync(new AssetReferenceT<TextAsset>(key));
                owner.SetMessage(lease);
                owner.ClearMessage();
                Assert.That(lease.IsValid, Is.False);
                using var last = await service.LoadAssetReferenceAsync(new AssetReferenceT<TextAsset>(key));
                owner.SetMessage(last);
                Object.Destroy(owner);
                await Awaitable.NextFrameAsync();
                Assert.That(last.IsValid, Is.False);
                Assert.That(taken.IsValid, Is.True);
                taken.Dispose();
                Assert.That(service.ActiveResourceCount, Is.Zero);
            }
            finally { Object.Destroy(go); }
        }
        return Run();
    }
}
