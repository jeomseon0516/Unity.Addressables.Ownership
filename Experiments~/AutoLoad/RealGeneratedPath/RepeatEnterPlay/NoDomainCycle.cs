using System;
using System.Reflection;
using Jeomseon.Unity.Addressables;
using Jeomseon.Unity.Addressables.Ownership;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class NoDomainCycle
{
    private static readonly string Sentinel = Guid.NewGuid().ToString("N");
    private static string _initialSentinel;
    private static bool _enabled;
    private static EnterPlayModeOptions _options;
    private static int _cycle;
    private static int _stops;
    private static AddressablesHost _host;
    private static Component _owner;
    private static PropertyInfo _value;
    private static GameObject _root;
    private static IAddressablesService _service;
    private static double _deadline;
    private static bool _loaded;
    private static bool _destroyedOwner;
    private static bool _stopping;

    public static void Run()
    {
        _enabled = EditorSettings.enterPlayModeOptionsEnabled;
        _options = EditorSettings.enterPlayModeOptions;
        _initialSentinel = Sentinel;
        EditorSettings.enterPlayModeOptionsEnabled = true;
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
        EditorApplication.playModeStateChanged += Changed;
        EditorApplication.update += Tick;
        _deadline = EditorApplication.timeSinceStartup + 75;
        Debug.Log($"AUTOLOAD_CYCLE START pid={System.Diagnostics.Process.GetCurrentProcess().Id} sentinel={Sentinel} options={EditorSettings.enterPlayModeOptions}");
        EditorApplication.delayCall += () => EditorApplication.isPlaying = true;
    }

    private static void Changed(PlayModeStateChange change)
    {
        try
        {
            if (Sentinel != _initialSentinel) throw new Exception("Domain sentinel reset");
            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                _cycle++;
                _loaded = _destroyedOwner = _stopping = false;
                if (Object.FindObjectsByType<ManagedAssetAutoLoadHost>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length != 0)
                    throw new Exception("Prior host retained");
                _root = new GameObject("AUTOLOAD_DISPOSABLE_CYCLE");
                _root.SetActive(false);
                _host = _root.AddComponent<AddressablesHost>();
                var type = Type.GetType("RealGate, RealGate.PlayMode", true);
                _owner = _root.AddComponent(type);
                type.GetMethod("Configure", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_owner,
                    new object[] {"93b08c0fa97b4f4c84522751feefafac"});
                _value = type.GetProperty("Message");
                if (_root.GetComponents<ManagedAssetAutoLoadHost>().Length != 1) throw new Exception("Duplicate/missing host");
                _root.SetActive(true);
            }
            else if (change == PlayModeStateChange.EnteredEditMode && _cycle > 0)
            {
                if (!_stopping || _root != null || _service.ActiveResourceCount != 0) throw new Exception("Did not settle");
                _stops++;
                Debug.Log($"AUTOLOAD_CYCLE STOP cycle={_cycle} resources=0 sentinel={Sentinel}");
                _service = null;
                if (_stops == 3) Finish(null);
                else EditorApplication.delayCall += () => EditorApplication.isPlaying = true;
            }
        }
        catch (Exception error) { Finish(error); }
    }

    private static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > _deadline) throw new TimeoutException("Cycle deadline");
            if (!EditorApplication.isPlaying || _root == null || _stopping) return;
            if (!_loaded && _value.GetValue(_owner) != null)
            {
                _service = _host.Service;
                if (_service.ActiveResourceCount != 1) throw new Exception("Expected one lease");
                _loaded = true;
                _root.SetActive(false);
                _root.SetActive(true);
                Debug.Log($"AUTOLOAD_CYCLE PLAY cycle={_cycle} hosts=1 resources=1 sentinel={Sentinel}");
            }
            else if (_loaded && !_destroyedOwner)
            {
                if (_service.ActiveResourceCount != 1) throw new Exception("Reloaded on re-enable");
                Object.Destroy(_owner);
                _destroyedOwner = true;
            }
            else if (_destroyedOwner && _owner == null)
            {
                if (_service.ActiveResourceCount != 0) throw new Exception("Owner destruction leaked");
                _stopping = true;
                EditorApplication.isPlaying = false;
            }
        }
        catch (Exception error) { Finish(error); }
    }

    private static void Finish(Exception error)
    {
        EditorApplication.playModeStateChanged -= Changed;
        EditorApplication.update -= Tick;
        EditorSettings.enterPlayModeOptions = _options;
        EditorSettings.enterPlayModeOptionsEnabled = _enabled;
        if (error == null) Debug.Log("AUTOLOAD_CYCLE PASS 3 rounds; settings restored");
        else Debug.LogException(error);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}
