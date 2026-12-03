#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;

/// <summary>
/// Hoan toan thiet lap scene attachment: them WeaponAttachmentData vao vu khi,
/// dien mang weapons cua WeaponSwitcher, wire AttachmentUIManager.
/// Menu: Tools/AttachmentSystem/Persist Scene Setup Complete
/// </summary>
public static class AttachmentSceneSetupComplete
{
    [MenuItem("Tools/AttachmentSystem/Persist Scene Setup Complete")]
    public static void PersistComplete()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("[AttachmentSceneSetupComplete] Bat dau...");

        // 1. Tim Player + WeaponSwitcher
        var weaponSwitchers = Object.FindObjectsByType<WeaponSwitcher>(FindObjectsSortMode.None);
        WeaponSwitcher weaponSwitcher = null;
        GameObject player = null;
        if (weaponSwitchers.Length > 0)
        {
            weaponSwitcher = weaponSwitchers[0];
            player = weaponSwitcher.gameObject;
        }
        if (weaponSwitcher == null)
        {
            // fallback: tim Player bang tag
            player = GameObject.FindWithTag("Player");
            if (player != null) weaponSwitcher = player.GetComponent<WeaponSwitcher>();
        }
        if (weaponSwitcher == null)
        {
            Debug.LogError("[AttachmentSceneSetupComplete] Khong tim thay WeaponSwitcher trong scene.");
            return;
        }
        sb.AppendLine("Tim thay WeaponSwitcher tren: " + weaponSwitcher.gameObject.name);

        // 2. Tim cac vu khi (Rifle)
        GameObject rifle = FindWeapon("Weapon_auto");
        if (rifle == null) rifle = FindWeapon("AWP_CS2");
        if (rifle == null)
        {
            sb.AppendLine("WARN: Khong tim thay vu khi Rifle (Weapon_auto / AWP_CS2).");
        }
        else
        {
            EnsureWeaponAttachmentData(rifle, WeaponCategory.PrimaryWeapon, sb);
            sb.AppendLine("Rifle: " + rifle.name);
        }

        // 3. Tim/tao Pistol
        GameObject pistol = FindWeapon("Weapon_semi");
        if (pistol == null) pistol = FindWeapon("Pistol");
        if (pistol == null)
        {
            // Tao pistol simple neu chua co
            pistol = new GameObject("Pistol");
            pistol.transform.position = player.transform.position + player.transform.forward * 2f;
            var sr = pistol.AddComponent<SpriteRenderer>(); // placeholder visual
            sr.enabled = false;
            sb.AppendLine("DA TAO Pistol moi (chua co Weapon_semi/Pistol).");
        }
        EnsureWeaponAttachmentData(pistol, WeaponCategory.SecondaryWeapon, sb);
        sb.AppendLine("Pistol: " + pistol.name);

        // 4. Dien mang weapons[] cua WeaponSwitcher
        var so = new SerializedObject(weaponSwitcher);
        var weaponsProp = so.FindProperty("weapons");
        if (weaponsProp != null)
        {
            weaponsProp.ClearArray();
            int idx = 0;
            if (rifle != null) { weaponsProp.InsertArrayElementAtIndex(idx++); weaponsProp.GetArrayElementAtIndex(idx - 1).objectReferenceValue = rifle; }
            if (pistol != null && pistol != rifle) { weaponsProp.InsertArrayElementAtIndex(idx++); weaponsProp.GetArrayElementAtIndex(idx - 1).objectReferenceValue = pistol; }
            // bo sung slot con lai trong null
            while (idx < weaponsProp.arraySize) { weaponsProp.GetArrayElementAtIndex(idx++).objectReferenceValue = null; }
            so.ApplyModifiedProperties();
            sb.AppendLine("Dien weapons[]: " + idx + " vu khi.");
        }
        else
        {
            sb.AppendLine("WARN: weapons property khong tim thay tren WeaponSwitcher.");
        }

        // 5. Wire AttachmentUIManager.weaponSwitcherRef
        var canvas = GameObject.Find("Canvas_heal");
        if (canvas == null) canvas = GameObject.Find("Canvas");
        AttachmentUIManager uiMgr = null;
        if (canvas != null)
        {
            for (int i = 0; i < canvas.transform.childCount; i++)
            {
                var ch = canvas.transform.GetChild(i);
                var mgr = ch.GetComponent<AttachmentUIManager>();
                if (mgr != null) { uiMgr = mgr; break; }
            }
        }
        if (uiMgr == null)
        {
            // Tao AttachmentSystemUI moi
            var go = new GameObject("AttachmentSystemUI");
            go.transform.SetParent(canvas != null ? canvas.transform : null, false);
            uiMgr = go.AddComponent<AttachmentUIManager>();
            sb.AppendLine("DA TAO AttachmentSystemUI moi.");
        }
        var soUi = new SerializedObject(uiMgr);
        var wswProp = soUi.FindProperty("weaponSwitcherRef");
        if (wswProp != null)
        {
            wswProp.objectReferenceValue = weaponSwitcher;
            soUi.ApplyModifiedProperties();
            sb.AppendLine("Wire weaponSwitcherRef = " + weaponSwitcher.gameObject.name);
        }

        EditorUtility.SetDirty(weaponSwitcher);
        EditorUtility.SetDirty(player);
        Debug.Log(sb.ToString());
    }

    static GameObject FindWeapon(string name)
    {
        foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
        {
            if (go.name == name) return go;
        }
        return null;
    }

    static void EnsureWeaponAttachmentData(GameObject go, WeaponCategory cat, System.Text.StringBuilder sb)
    {
        if (go == null) return;
        var data = go.GetComponent<WeaponAttachmentData>();
        if (data == null)
        {
            data = Undo.AddComponent(go, typeof(WeaponAttachmentData)) as WeaponAttachmentData;
            sb.AppendLine("  Them WeaponAttachmentData vao " + go.name);
        }
        var so = new SerializedObject(data);
        var catProp = so.FindProperty("weaponCategory");
        if (catProp != null)
        {
            catProp.intValue = (int)cat;
            so.ApplyModifiedProperties();
        }
        EditorUtility.SetDirty(go);
    }
}
#endif
