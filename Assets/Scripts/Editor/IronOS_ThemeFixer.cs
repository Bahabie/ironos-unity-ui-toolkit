using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

public class IronOS_ThemeFixer : Editor
{
    [MenuItem("Iron Legacy/Apply Emergency Theme Fix")]
    public static void FixTheme()
    {
        var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/Settings/IronOS_PanelSettings.asset");
        if (panelSettings == null) return;

        string[] guids = AssetDatabase.FindAssets("t:ThemeStyleSheet");
        ThemeStyleSheet defaultTheme = null;

        // Look for Unity's default UI Toolkit theme
        foreach (var guid in guids)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.Contains("DefaultRuntimeTheme") || path.Contains("UnityDefaultRuntimeTheme"))
            {
                defaultTheme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(path);
                break;
            }
        }

        if (defaultTheme != null)
        {
            panelSettings.themeStyleSheet = defaultTheme;

            var so = new SerializedObject(panelSettings);
            var prop = so.FindProperty("themeUss");
            if (prop != null)
            {
                prop.objectReferenceValue = defaultTheme;
                so.ApplyModifiedProperties();
            }

            EditorUtility.SetDirty(panelSettings);
            AssetDatabase.SaveAssets();
            Debug.Log($"<color=green>SUCCESS: IronOS Theme fixed! Assigned: {defaultTheme.name}</color>");
        }
    }
}
