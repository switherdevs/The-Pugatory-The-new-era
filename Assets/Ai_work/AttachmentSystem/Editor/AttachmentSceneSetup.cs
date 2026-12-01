using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

/// <summary>
/// Editor utility: persists WeaponAttachmentData, AttachmentTestSpawner, và
/// WeaponSwitcher reference vào scene file thông qua SerializedObject.
/// Tools/AttachmentSystem/Persist Scene Setup
/// </summary>
public static class AttachmentSceneSetup
{
    [MenuItem("Tools/AttachmentSystem/Persist Scene Setup")]
    public static void PersistSetup()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("[AttachmentSceneSetup] Bắt đầu...");

        // --- 1. WeaponAttachmentData on weapon GOs ---
        var allGOs = Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None);
        SetupWeapon(allGOs, "Weapon_auto", 0, sb); // PrimaryWeapon
        SetupWeapon(allGOs, "AWP_CS2",    0, sb);
        SetupWeapon(allGOs, "Weapon_semi",1, sb); // SecondaryWeapon

        // --- 2. AttachmentTestSpawner on Player ---
        var player = GameObject.FindWithTag("Player");
        SetupTestSpawner(player, sb);

        // --- 3. Wire WeaponSwitcher into AttachmentUIManager ---
        WireUIManager(player, sb);

        // --- 4. Save scene ---
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        bool saved = EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        sb.AppendLine("Scene saved: " + saved);

        Debug.Log(sb.ToString());
        EditorUtility.DisplayDialog("AttachmentSceneSetup", "Hoàn tất! Xem Console để biết chi tiết.", "OK");
    }

    // ------------------------------------------------------------------ //

    static void SetupWeapon(GameObject[] allGOs, string weaponName, int categoryVal, System.Text.StringBuilder sb)
    {
        GameObject go = null;
        foreach (var g in allGOs) if (g.name == weaponName) { go = g; break; }
        if (go == null) { sb.AppendLine("WARN: " + weaponName + " not found"); return; }

        var comp = go.GetComponent<WeaponAttachmentData>();
        if (comp == null)
        {
            comp = Undo.AddComponent<WeaponAttachmentData>(go);
            sb.AppendLine("Added WeaponAttachmentData to " + weaponName);
        }

        var so = new SerializedObject(comp);
        var catProp = so.FindProperty("weaponCategory");
        if (catProp != null)
        {
            catProp.intValue = categoryVal;
            so.ApplyModifiedProperties();
            sb.AppendLine("  " + weaponName + " category=" + (WeaponCategory)categoryVal);
        }
        else
        {
            sb.AppendLine("  WARN: weaponCategory property not found on " + weaponName);
        }
        EditorUtility.SetDirty(go);
    }

    static void SetupTestSpawner(GameObject player, System.Text.StringBuilder sb)
    {
        if (player == null) { sb.AppendLine("WARN: Player not found"); return; }

        var spawner = player.GetComponent<AttachmentTestSpawner>();
        if (spawner == null)
        {
            spawner = Undo.AddComponent<AttachmentTestSpawner>(player);
            sb.AppendLine("Added AttachmentTestSpawner to Player");
        }

        // Load all AttachmentDefinition assets
        var defs = new List<AttachmentDefinition>();
        string[] guids = AssetDatabase.FindAssets("t:AttachmentDefinition", new[] { "Assets/Ai_work/Resources/Attachments" });
        foreach (var guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var asset = AssetDatabase.LoadAssetAtPath<AttachmentDefinition>(path);
            if (asset != null) defs.Add(asset);
        }
        sb.AppendLine("AttachmentDefinition assets: " + defs.Count);

        var so = new SerializedObject(spawner);
        var prop = so.FindProperty("testAttachments");
        if (prop != null)
        {
            prop.arraySize = defs.Count;
            for (int i = 0; i < defs.Count; i++)
                prop.GetArrayElementAtIndex(i).objectReferenceValue = defs[i];
            so.ApplyModifiedProperties();
            sb.AppendLine("testAttachments assigned: " + defs.Count);
        }
        else
        {
            sb.AppendLine("WARN: testAttachments property not found");
        }
        EditorUtility.SetDirty(player);
    }

    static void WireUIManager(GameObject player, System.Text.StringBuilder sb)
    {
        var canvas = GameObject.Find("Canvas_heal");
        AttachmentUIManager uiMgr = null;
        if (canvas != null)
        {
            for (int i = 0; i < canvas.transform.childCount; i++)
            {
                var ch = canvas.transform.GetChild(i);
                if (ch.name == "AttachmentSystemUI")
                {
                    uiMgr = ch.GetComponent<AttachmentUIManager>();
                    break;
                }
            }
        }
        if (uiMgr == null) { sb.AppendLine("WARN: AttachmentUIManager not found"); return; }

        var wsw = player != null ? player.GetComponent<WeaponSwitcher>() : null;
        if (wsw == null) { sb.AppendLine("WARN: WeaponSwitcher not found on Player"); return; }

        var so = new SerializedObject(uiMgr);
        var wswProp = so.FindProperty("weaponSwitcherRef");
        if (wswProp != null)
        {
            wswProp.objectReferenceValue = wsw;
            so.ApplyModifiedProperties();
            sb.AppendLine("weaponSwitcherRef wired");
        }
        EditorUtility.SetDirty(uiMgr);
    }
}
