using System;
using System.Collections;
using Jeomseon.Unity.Addressables;
using Jeomseon.Unity.Addressables.Ownership;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public class AutoLoadDomainCompatibility
{
    private static bool _beforeEnter;

    [UnityTest]
    public IEnumerator StandardDomainReload_EntersPlayAndLoadsOneLease()
    {
        Assert.That(!EditorSettings.enterPlayModeOptionsEnabled ||
            !EditorSettings.enterPlayModeOptions.HasFlag(EnterPlayModeOptions.DisableDomainReload));
            _beforeEnter = true;
            yield return new EnterPlayMode();
            Assert.That(_beforeEnter, Is.False, "Domain reload sentinel");
            var go = new GameObject("disposable repeat-entry owner");
            go.SetActive(false);
            var host = go.AddComponent<AddressablesHost>();
            var type = Type.GetType("RealGate, RealGate.PlayMode", true);
            var owner = go.AddComponent(type);
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            type.GetMethod("Configure", flags).Invoke(owner, new object[] {"93b08c0fa97b4f4c84522751feefafac"});
            var current = type.GetProperty("Message");
            go.SetActive(true);
            var until = Time.realtimeSinceStartupAsDouble + 30;
            while (current.GetValue(owner) == null && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Assert.That(current.GetValue(owner), Is.Not.Null);
            var service = host.Service;
            Assert.That(service.ActiveResourceCount, Is.EqualTo(1));
            Object.Destroy(owner);
            yield return null;
            Assert.That(service.ActiveResourceCount, Is.Zero);
            Object.Destroy(go);
            yield return null;
            yield return new ExitPlayMode();
    }
}
