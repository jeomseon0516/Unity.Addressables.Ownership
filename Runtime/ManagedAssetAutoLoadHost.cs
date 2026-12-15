using System;
using System.Threading;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace Jeomseon.Unity.Addressables.Ownership
{
    // Staging contract consumed by generated code in another assembly.
    public interface IManagedAssetAutoLoadOwner
    {
        void BeginManagedAssetAutoLoad(IAddressablesService service);
        void EndManagedAssetAutoLoad();
    }

    [DisallowMultipleComponent]
    public sealed class ManagedAssetAutoLoadHost : MonoBehaviour
    {
        private IManagedAssetAutoLoadOwner _owner;

        private void Start()
        {
            IManagedAssetAutoLoadOwner owner = null;
            foreach (var component in GetComponents<MonoBehaviour>())
            {
                if (!(component is IManagedAssetAutoLoadOwner candidate)) continue;
                if (owner != null)
                {
                    Debug.LogError("Staging AutoLoad requires exactly one opt-in owner per GameObject.", this);
                    return;
                }
                owner = candidate;
            }
            if (owner == null)
            {
                Debug.LogError("AutoLoad host has no opt-in owner.", this);
                return;
            }

            var host = GetComponentInParent<AddressablesHost>(true);
            if (host == null)
            {
                Debug.LogError("AutoLoad requires a local or parent AddressablesHost.", this);
                return;
            }

            owner.BeginManagedAssetAutoLoad(host.Service);
            _owner = owner;
        }

        private void OnDestroy() => _owner?.EndManagedAssetAutoLoad();
    }

    // Staging-only, main-thread state slot. Requests keep their own generation.
    public sealed class ManagedAssetAutoLoadSlot<T> : IDisposable where T : UnityEngine.Object
    {
        private readonly CancellationToken _token;
        private CancellationTokenRegistration _registration;
        private AddressableAssetLease<T> _lease;
        private int _generation;
        private bool _closed;

        public ManagedAssetAutoLoadSlot(CancellationToken token)
        {
            _token = token;
            _registration = token.Register(Dispose);
        }

        public T Value => _lease is { IsValid: true } ? _lease.Asset : null;

        public async void Begin(AssetReferenceT<T> reference, IAddressablesService service, UnityEngine.Object owner)
        {
            if (_closed || _generation != 0) return;
            var request = ++_generation;
            try
            {
                var result = await service.LoadAssetReferenceAsync(reference, _token);
                if (_closed || request != _generation) result.Dispose();
                else Exchange(result);
            }
            catch (OperationCanceledException) when (_token.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (!_closed && request == _generation) Debug.LogException(error, owner);
            }
        }

        public void Set(AddressableAssetLease<T> lease)
        {
            ThrowIfClosed();
            if (lease != null && !lease.IsValid) throw new ArgumentException("Lease is invalid.", nameof(lease));
            _generation++;
            Exchange(lease);
        }

        public AddressableAssetLease<T> Take()
        {
            ThrowIfClosed();
            _generation++;
            var result = _lease;
            _lease = null;
            return result;
        }

        private void Exchange(AddressableAssetLease<T> next)
        {
            if (ReferenceEquals(_lease, next)) return;
            var previous = _lease;
            _lease = next;
            previous?.Dispose();
        }

        private void ThrowIfClosed()
        {
            if (_closed) throw new ObjectDisposedException(nameof(ManagedAssetAutoLoadSlot<T>));
        }

        public void Dispose()
        {
            if (_closed) return;
            _closed = true;
            _generation++;
            Exchange(null);
            _registration.Dispose();
        }
    }
}
