using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Jeomseon.Unity.Addressables;
using Jeomseon.Unity.Addressables.Ownership;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public class AutoLoadCompatibility
{
    private const string ExpectedGuid = "93b08c0fa97b4f4c84522751feefafac";

    [TestCase(false)]
    [TestCase(true)]
    public void RoundTrip_RetainsSerializedReferenceWithoutRewritingLegacyAsset(bool scene)
    {
        var source = "Assets/AutoLoadCompat" + Guid.NewGuid().ToString("N") + (scene ? ".unity" : ".prefab");
        var legacy = source.Replace("AutoLoadCompat", "AutoLoadLegacy");
        var initial = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var tempInitial = "Assets/AutoLoadAmbient" + Guid.NewGuid().ToString("N") + ".unity";
        if (scene && string.IsNullOrEmpty(initial.path)) EditorSceneManager.SaveScene(initial, tempInitial);
        var mode = EditorSettings.serializationMode;
        var go = new GameObject("round trip");
        try
        {
            EditorSettings.serializationMode = SerializationMode.ForceText;
            go.SetActive(false);
            var type = Type.GetType("RealGate, RealGate.PlayMode", true);
            var owner = (MonoBehaviour)go.AddComponent(type);
            go.AddComponent<AddressablesHost>();
            var data = new SerializedObject(owner);
            data.FindProperty("_message.m_AssetGUID").stringValue = ExpectedGuid;
            data.ApplyModifiedPropertiesWithoutUndo();
            var host = go.GetComponent<ManagedAssetAutoLoadHost>();
            Assert.That(host, Is.Not.Null);
            string HostScriptGuid()
            {
                var script = MonoScript.FromMonoBehaviour(host);
                return AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(script));
            }
            var hostScript = HostScriptGuid();
            Assert.That(hostScript, Has.Length.EqualTo(32));
            if (scene)
            {
                var current = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, current);
                Assert.That(EditorSceneManager.SaveScene(current, source), Is.True);
                Assert.That(EditorSceneManager.CloseScene(current, true), Is.True);
            }
            else Assert.That(PrefabUtility.SaveAsPrefabAsset(go, source), Is.Not.Null);

            var text = File.ReadAllText(source);
            var sections = Regex.Split(text, "(?=^--- !u!)", RegexOptions.Multiline);
            var hostSection = sections.Single(section => section.StartsWith("--- !u!114 ", StringComparison.Ordinal) &&
                section.Contains("guid: " + hostScript));
            var id = Regex.Match(hostSection, "^--- !u!114 &(-?\\d+)").Groups[1].Value;
            Assert.That(id, Is.Not.Empty);
            var legacyText = text.Replace(hostSection, string.Empty);
            legacyText = Regex.Replace(legacyText, @"(?m)^  - component: \{fileID: " + id + @"\}\r?\n", string.Empty);
            Assert.That(legacyText, Does.Not.Contain(hostScript));
            File.WriteAllText(legacy, legacyText);
            AssetDatabase.ImportAsset(legacy, ImportAssetOptions.ForceSynchronousImport);

            void Verify(string path, bool expectedHost)
            {
                var before = File.ReadAllText(path);
                if (!expectedHost) Assert.That(before, Does.Not.Contain(hostScript));
                if (!scene)
                {
                    var persistedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    Debug.Log($"AUTOLOAD_COMPAT {path} importedHost={persistedPrefab.GetComponent<ManagedAssetAutoLoadHost>() != null}");
                }
                void Check(GameObject root)
                {
                    var hostPresent = root.GetComponent<ManagedAssetAutoLoadHost>() != null;
                    if (expectedHost) Assert.That(hostPresent, Is.True);
                    Debug.Log($"AUTOLOAD_COMPAT {path} openedHost={hostPresent}");
                    var field = new SerializedObject(root.GetComponent(type));
                    Assert.That(field.FindProperty("_message.m_AssetGUID").stringValue, Is.EqualTo(ExpectedGuid));
                }
                if (scene)
                {
                    var loaded = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                    try { Check(loaded.GetRootGameObjects().Single()); }
                    finally { EditorSceneManager.CloseScene(loaded, true); }
                }
                else
                {
                    var prefab = PrefabUtility.LoadPrefabContents(path);
                    try { Check(prefab); }
                    finally { PrefabUtility.UnloadPrefabContents(prefab); }
                }
                Assert.That(File.ReadAllText(path), Is.EqualTo(before));
            }
            Verify(source, true);
            Verify(legacy, false);
        }
        finally
        {
            if (go != null) Object.DestroyImmediate(go);
            AssetDatabase.DeleteAsset(source);
            AssetDatabase.DeleteAsset(legacy);
            if (initial.IsValid() && initial.isLoaded) UnityEngine.SceneManagement.SceneManager.SetActiveScene(initial);
            if (initial.path == tempInitial)
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(tempInitial);
            }
            EditorSettings.serializationMode = mode;
        }
    }
}
