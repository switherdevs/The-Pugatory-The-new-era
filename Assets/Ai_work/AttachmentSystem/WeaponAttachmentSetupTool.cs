using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Utility: them WeaponAttachmentData va tao cac mount point GameObject cho vu khi.
/// Chon weapon GameObject trong Hierarchy, sau do chay:
/// Tools > AttachmentSystem > Add Attachment Data to Selected Weapon
/// </summary>
#if UNITY_EDITOR
public class WeaponAttachmentSetupTool
{
    [MenuItem("Tools/AttachmentSystem/Add Attachment Data to Selected Weapon")]
    public static void AddAttachmentDataToWeapon()
    {
        GameObject selected = Selection.activeGameObject;
        if (selected == null)
        {
            EditorUtility.DisplayDialog("Loi", "Chua chon vu khi. Hay chon weapon GameObject trong Hierarchy.", "OK");
            return;
        }

        WeaponAttachmentData existing = selected.GetComponentInChildren<WeaponAttachmentData>(true);
        if (existing != null)
        {
            EditorUtility.DisplayDialog("Da co", $"Vu khi da co WeaponAttachmentData.\nGameObject: {existing.gameObject.name}", "OK");
            Selection.activeGameObject = existing.gameObject;
            return;
        }

        // Tao child GameObject chua data + mount points
        GameObject dataRoot = new GameObject("[AttachmentData]");
        dataRoot.transform.SetParent(selected.transform, false);
        dataRoot.transform.localPosition = Vector3.zero;

        WeaponAttachmentData data = dataRoot.AddComponent<WeaponAttachmentData>();

        // Phat hien loai vu khi tu WeaponClassifier
        WeaponClassifier classifier = selected.GetComponentInChildren<WeaponClassifier>(true);
        bool isRifle = true;
        if (classifier != null)
        {
            isRifle = classifier.Category == WeaponCategory.PrimaryWeapon;
        }

        // Tao mount point
        Transform mountScope    = CreateMountPoint(dataRoot.transform, "MountPoint_Scope",    new Vector3(0, 0.05f, 0.05f));
        Transform mountMuzzle   = CreateMountPoint(dataRoot.transform, "MountPoint_Muzzle",   new Vector3(0, 0, 0.3f));
        Transform mountMagazine = CreateMountPoint(dataRoot.transform, "MountPoint_Magazine",  new Vector3(0, -0.05f, 0));
        Transform mountGrip     = isRifle
            ? CreateMountPoint(dataRoot.transform, "MountPoint_Grip", new Vector3(0, -0.08f, -0.05f))
            : null;

        // Gan vao WeaponAttachmentData qua SerializedObject
        SerializedObject so = new SerializedObject(data);

        WeaponCategory cat = isRifle ? WeaponCategory.PrimaryWeapon : WeaponCategory.SecondaryWeapon;
        so.FindProperty("weaponCategory").enumValueIndex = (int)cat;
        so.FindProperty("mountScope").objectReferenceValue = mountScope;
        so.FindProperty("mountMuzzle").objectReferenceValue = mountMuzzle;
        so.FindProperty("mountMagazine").objectReferenceValue = mountMagazine;
        if (mountGrip != null)
            so.FindProperty("mountGrip").objectReferenceValue = mountGrip;
        so.ApplyModifiedProperties();

        Undo.RegisterCreatedObjectUndo(dataRoot, "Add WeaponAttachmentData");
        Selection.activeGameObject = dataRoot;

        Debug.Log($"[WeaponAttachmentSetupTool] Da them WeaponAttachmentData vao {selected.name}. Category: {cat}");
        EditorUtility.DisplayDialog("Thanh cong",
            $"Da them [AttachmentData] vao {selected.name}\nCategory: {cat}\n\nHay chinh chinh xac vi tri mount points trong Scene view.", "OK");
    }

    private static Transform CreateMountPoint(Transform parent, string name, Vector3 localPos)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        return go.transform;
    }

    [MenuItem("Tools/AttachmentSystem/Add Attachment Data to Selected Weapon", true)]
    public static bool AddAttachmentDataValidate()
    {
        return Selection.activeGameObject != null;
    }
}
#endif
