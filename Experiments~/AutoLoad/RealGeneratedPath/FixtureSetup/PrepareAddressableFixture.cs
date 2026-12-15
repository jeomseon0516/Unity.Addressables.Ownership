using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build.DataBuilders;
static class PrepareAddressableFixture
{
    public static void Setup()
    {
        var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
        var guid = AssetDatabase.AssetPathToGUID("Assets/AddressableFixture/SampleMessage.txt");
        var entry = settings.CreateOrMoveEntry(guid, settings.DefaultGroup);
        entry.address = "jeomseon-addressables-sample-message";
        settings.ActivePlayModeDataBuilderIndex = settings.DataBuilders.FindIndex(x => x is BuildScriptFastMode);
        EditorUtility.SetDirty(settings);
        EditorUtility.SetDirty(settings.DefaultGroup);
        AssetDatabase.SaveAssets();
    }
}
