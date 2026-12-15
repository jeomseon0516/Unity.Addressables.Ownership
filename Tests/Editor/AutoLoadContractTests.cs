using System;
using System.Threading;
using Jeomseon.Unity.Ownership;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Jeomseon.Unity.Addressables.Ownership.Tests
{
    // Executable ADR, not a generated API. Completion order is explicit: no clocks, catalog or network.
    public sealed class AutoLoadContractTests
    {
        private sealed class Lease : IOwnershipHandle<string>
        {
            public Lease(string value) => Value = value;
            public string Value { get; }
            public int Releases { get; private set; }
            public bool IsValid => Releases == 0;
            public void Dispose() => Releases++;
        }

        // A request's identity is the generation. A non-cooperative provider may still deliver a lease.
        private sealed class Request
        {
            public readonly CancellationTokenSource Source = new();
            public readonly CancellationToken Token;
            public Request() => Token = Source.Token;
        }

        private sealed class Field : IDisposable
        {
            private readonly OwnershipSlot<string> _slot = new();
            private Request _pending;
            private bool _started;
            private bool _closed;
            public string Current => _slot.TryGetValue(out var value) ? value : null;
            public Exception Error { get; private set; }
            public int Loaded { get; private set; }

            public Request OnFirstActivation() => _closed || _started ? null : Begin();

            public Request Begin()
            {
                if (_closed) throw new ObjectDisposedException(nameof(Field));
                _started = true;
                var previous = _pending;
                var next = _pending = new Request();
                previous?.Source.Cancel();
                return next;
            }

            public void Complete(Request request, Lease result, Action loaded = null)
            {
                request.Source.Dispose();
                if (_pending != request || _closed)
                {
                    result.Dispose();
                    return;
                }

                _pending = null;
                _slot.Set(result);
                Loaded++;
                try { loaded?.Invoke(); }
                catch (Exception error) { Error = error; }
            }

            public void Fail(Request request, Exception error)
            {
                request.Source.Dispose();
                if (_pending != request || _closed) return;
                _pending = null;
                if (!request.Token.IsCancellationRequested) Error = error;
            }

            public void Set(Lease value)
            {
                _slot.Set(value);
                Supersede();
            }

            public Lease Take()
            {
                var lease = (Lease)_slot.Take();
                Supersede();
                return lease;
            }

            private void Supersede()
            {
                _started = true;
                var previous = _pending;
                _pending = null;
                previous?.Source.Cancel();
            }

            public void Dispose()
            {
                if (_closed) return;
                _closed = true;
                Supersede();
                _slot.Dispose();
            }
        }

        private static AddressablesHost Resolve(Transform owner)
        {
            for (var node = owner; node != null; node = node.parent)
            {
                var candidates = node.GetComponents<AddressablesHost>();
                if (candidates.Length > 1) throw new InvalidOperationException("Ambiguous host");
                if (candidates.Length == 1) return candidates[0];
            }
            throw new InvalidOperationException("Missing host");
        }

        [Test]
        public void Resolve_OnlyLocalOrNearestAncestor_WithoutCreatingService()
        {
            var root = new GameObject("Root");
            try
            {
                var child = new GameObject("Child");
                child.transform.SetParent(root.transform);
                var leaf = new GameObject("Leaf");
                leaf.transform.SetParent(child.transform);
                var sibling = new GameObject("Sibling");
                sibling.transform.SetParent(root.transform);
                var unrelated = sibling.AddComponent<AddressablesHost>();
                Assert.Throws<InvalidOperationException>(() => Resolve(leaf.transform));
                root.AddComponent<AddressablesHost>();
                var host = child.AddComponent<AddressablesHost>();
                Assert.That(Resolve(leaf.transform), Is.SameAs(host));
                var local = leaf.AddComponent<AddressablesHost>();
                Assert.That(Resolve(leaf.transform), Is.SameAs(local));
                Assert.That(local.HasCreatedService || host.HasCreatedService || unrelated.HasCreatedService, Is.False);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TwoLoads_OnlyLatestCanPublish_EvenIfCancellationIsIgnored(bool oldFirst)
        {
            using var field = new Field();
            var old = field.OnFirstActivation();
            Assert.That(field.OnFirstActivation(), Is.Null);
            Assert.That(old.Token.IsCancellationRequested, Is.False);
            var current = field.Begin();
            var late = new Lease("old");
            var winner = new Lease("current");
            Assert.That(old.Token.IsCancellationRequested, Is.True);
            if (oldFirst) field.Complete(old, late);
            field.Complete(current, winner);
            if (!oldFirst) field.Complete(old, late);
            Assert.That(field.Current, Is.EqualTo("current"));
            Assert.That(field.Loaded, Is.EqualTo(1));
            Assert.That(field.OnFirstActivation(), Is.Null);
            Assert.That(late.Releases, Is.EqualTo(1));
            Assert.That(winner.Releases, Is.Zero);
            field.Dispose();
            Assert.That(winner.Releases, Is.EqualTo(1));
        }

        [TestCase("Set")]
        [TestCase("Clear")]
        [TestCase("Take")]
        [TestCase("TakeEmpty")]
        public void ManualWrite_InvalidatesInFlightLoad_EvenWhenSlotWasEmpty(string operation)
        {
            using var field = new Field();
            var initial = new Lease("initial");
            if (operation != "TakeEmpty") field.Set(initial);
            var pending = field.Begin();
            var stale = new Lease("late");
            var replacement = operation == "Set" ? new Lease("manual") : null;
            if (operation == "Take" || operation == "TakeEmpty")
            {
                var owned = field.Take();
                Assert.That(owned, Is.SameAs(operation == "Take" ? initial : null));
                Assert.That(initial.Releases, Is.Zero);
                owned?.Dispose();
            }
            else field.Set(replacement);
            field.Complete(pending, stale);
            Assert.That(pending.Token.IsCancellationRequested, Is.True);
            Assert.That(field.Loaded, Is.Zero);
            Assert.That(field.Current, Is.EqualTo(replacement?.Value));
            Assert.That(stale.Releases, Is.EqualTo(1));
            Assert.That(initial.Releases, Is.EqualTo(operation == "TakeEmpty" ? 0 : 1));
            field.Dispose();
            if (replacement != null) Assert.That(replacement.Releases, Is.EqualTo(1));
        }

        [Test]
        public void FailurePreservesOldLease_StaleErrorsIgnored_HookFailureKeepsNewLease()
        {
            using var field = new Field();
            var old = new Lease("old");
            field.Set(old);
            Assert.That(field.OnFirstActivation(), Is.Null);
            var stale = field.Begin();
            var active = field.Begin();
            field.Fail(stale, new OperationCanceledException(stale.Token));
            Assert.That(field.Error, Is.Null);
            var failure = new InvalidOperationException("load failed");
            field.Fail(active, failure);
            Assert.That(field.Error, Is.SameAs(failure));
            Assert.That(field.Current, Is.EqualTo("old"));
            Assert.That(old.Releases, Is.Zero);
            var hookError = new InvalidOperationException("callback failed");
            var next = new Lease("next");
            field.Complete(field.Begin(), next, () =>
            {
                Assert.That(old.Releases, Is.EqualTo(1));
                Assert.That(field.Current, Is.EqualTo("next"));
                throw hookError;
            });
            Assert.That(field.Error, Is.SameAs(hookError));
            Assert.That(field.Current, Is.EqualTo("next"));
            Assert.That(next.Releases, Is.Zero);
            field.Dispose();
            Assert.That(next.Releases, Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OwnerAndLifetimeHostShutdown_EitherOrder_ReleasesExactlyOnce(bool ownerFirst)
        {
            var go = new GameObject("Lifetime");
            using var field = new Field();
            try
            {
                var host = go.AddComponent<OwnershipLifetimeHost>();
                using var registration = host.Track(field);
                var old = new Lease("old");
                field.Set(old);
                var request = field.Begin();
                if (ownerFirst) field.Dispose();
                Object.DestroyImmediate(go);
                Assert.That(request.Token.IsCancellationRequested, Is.True);
                field.Dispose();
                var late = new Lease("late");
                field.Complete(request, late);
                Assert.That(field.Current, Is.Null);
                Assert.That(field.Error, Is.Null);
                Assert.That(old.Releases, Is.EqualTo(1));
                Assert.That(late.Releases, Is.EqualTo(1));
                Assert.Throws<ObjectDisposedException>(() => field.Begin());
            }
            finally { if (go != null) Object.DestroyImmediate(go); }
        }
    }
}
