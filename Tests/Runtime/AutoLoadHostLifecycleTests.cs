using System;
using System.Collections;
using System.Threading;
using Jeomseon.Unity.Ownership;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Jeomseon.Unity.Addressables.Ownership.Tests
{
    public sealed class AutoLoadHostLifecycleTests
    {
        // Explicit fixture host; per-field request counter is the generation and belongs to this
        // host instance, not to a scene, object name, or lookup table.
        private sealed class Host : MonoBehaviour
        {
            private int _generation;
            private bool _started;
            private readonly OwnershipSlot<string> _lease = new();
            public event Action<int, CancellationToken> Requested;
            public string Value => _lease.TryGetValue(out var value) ? value : null;

            private void OnEnable()
            {
                if (_started) return;
                _started = true;
                RequestReplacement();
            }

            public void RequestReplacement() => Requested?.Invoke(++_generation, destroyCancellationToken);

            public void Complete(int generation, CancellationToken ownerToken, Lease lease)
            {
                if (ownerToken.IsCancellationRequested || generation != _generation)
                {
                    lease.Dispose();
                    return;
                }

                _lease.Set(lease);
            }

            private void OnDestroy()
            {
                _generation++;
                _lease.Dispose();
            }
        }

        private sealed class Lease : IOwnershipHandle<string>
        {
            public Lease(string value) => Value = value;
            public string Value { get; }
            public int ReleaseCount { get; private set; }
            public bool IsValid => ReleaseCount == 0;
            public void Dispose() => ReleaseCount++;
        }

        [UnityTest]
        public IEnumerator ExplicitHost_FirstEnableOnly_StaleAndPostDestroyDeliveryReleaseOnce()
        {
            var root = new GameObject("Disposable AutoLoad owner");
            try
            {
                root.SetActive(false);
                var host = root.AddComponent<Host>();
                var requests = 0;
                var generation = 0;
                var token = default(CancellationToken);
                host.Requested += (id, cancel) =>
                {
                    requests++;
                    generation = id;
                    token = cancel;
                };
                Assert.That(requests, Is.Zero);
                root.SetActive(true);
                Assert.That(requests, Is.EqualTo(1));
                var first = generation;
                root.SetActive(false);
                Assert.That(token.IsCancellationRequested, Is.False);
                root.SetActive(true);
                Assert.That(requests, Is.EqualTo(1));
                host.RequestReplacement();
                Assert.That(requests, Is.EqualTo(2));
                var winner = new Lease("winner");
                host.Complete(generation, token, winner);
                var late = new Lease("late obsolete");
                host.Complete(first, token, late);
                Assert.That(host.Value, Is.EqualTo("winner"));
                Assert.That(late.ReleaseCount, Is.EqualTo(1));

                host.RequestReplacement();
                Object.Destroy(root);
                yield return null;
                Assert.That(token.IsCancellationRequested, Is.True);
                Assert.That(winner.ReleaseCount, Is.EqualTo(1));
                var postDestroy = new Lease("late after owner destroy");
                host.Complete(generation, token, postDestroy);
                Assert.That(postDestroy.ReleaseCount, Is.EqualTo(1));
            }
            finally
            {
                if (root != null) Object.Destroy(root);
            }
        }
    }
}
