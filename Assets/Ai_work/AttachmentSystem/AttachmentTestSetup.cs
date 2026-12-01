using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using System.IO;
#endif

/// <summary>
/// Tao cac AttachmentDefinition ScriptableObject cho test.
/// Menu: Tools > AttachmentSystem > Create Test Attachments
/// </summary>
#if UNITY_EDITOR
public class AttachmentTestSetup : EditorWindow
{
    private const string OutputFolder = "Assets/Ai_work/Resources/Attachments";

    [MenuItem("Tools/AttachmentSystem/Create Test Attachments")]
    public static void CreateTestAttachments()
    {
        Directory.CreateDirectory(Path.Combine(Application.dataPath, "../", OutputFolder.Replace("Assets/", "")));
        AssetDatabase.Refresh();

        // Tao folder neu chua co
        if (!AssetDatabase.IsValidFolder(OutputFolder))
        {
            string parent = "Assets/Ai_work/Resources";
            if (!AssetDatabase.IsValidFolder(parent))
                AssetDatabase.CreateFolder("Assets/Ai_work", "Resources");
            AssetDatabase.CreateFolder(parent, "Attachments");
        }

        // Danh sach cac phu kien test
        CreateAttachment("RedDot",         AttachmentSlotType.Scope,    AttachmentCompatibility.Both,   "Red Dot Sight",       "Kinh ngam diem do, tang do chinh xac tam gan.");
        CreateAttachment("Scope_4x",       AttachmentSlotType.Scope,    AttachmentCompatibility.Rifle,  "4x Scope",            "Kinh ngam x4, hieu qua tam xa.");
        CreateAttachment("Suppressor",     AttachmentSlotType.Muzzle,   AttachmentCompatibility.Both,   "Suppressor",          "Giam am thanh bao sung, giam giat doc.");
        CreateAttachment("FlashHider",     AttachmentSlotType.Muzzle,   AttachmentCompatibility.Both,   "Flash Hider",         "Giam lua boc dau sung.");
        CreateAttachment("VerticalGrip",   AttachmentSlotType.Grip,     AttachmentCompatibility.Rifle,  "Vertical Grip",       "Tay cam doc, giam giat ngang.");
        CreateAttachment("ExtendedMag",    AttachmentSlotType.Magazine,  AttachmentCompatibility.Both,   "Extended Magazine",   "Bau dan mo rong, tang so dan trong bang.");
        CreateAttachment("Pistol_RedDot",  AttachmentSlotType.Scope,    AttachmentCompatibility.Pistol, "Pistol Red Dot",      "Kinh ngam nho cho sung ngan.");

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[AttachmentTestSetup] Da tao {7} AttachmentDefinition tai {OutputFolder}");
        EditorUtility.DisplayDialog("Thanh cong", $"Da tao 7 attachment definitions tai:\n{OutputFolder}\n\nCo the keo vao AttachmentInventory trong Inspector de test.", "OK");
    }

    [MenuItem("Tools/AttachmentSystem/Add Test Attachments to Player Inventory")]
    public static void AddToInventory()
    {
        AttachmentInventory inv = FindFirstObjectByType<AttachmentInventory>();
        if (inv == null)
        {
            EditorUtility.DisplayDialog("Loi", "Khong tim thay AttachmentInventory trong scene.\nHay dat AttachmentInventory len Player truoc.", "OK");
            return;
        }

        string[] guids = AssetDatabase.FindAssets("t:AttachmentDefinition", new[] { OutputFolder });
        int count = 0;
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            AttachmentDefinition def = AssetDatabase.LoadAssetAtPath<AttachmentDefinition>(path);
            if (def != null)
            {
                inv.AddAttachment(def);
                count++;
            }
        }

        Debug.Log($"[AttachmentTestSetup] Da them {count} phu kien vao AttachmentInventory.");
        EditorUtility.DisplayDialog("Thanh cong", $"Da them {count} phu kien vao inventory!", "OK");
    }

    private static AttachmentDefinition CreateAttachment(
        string assetName,
        AttachmentSlotType slot,
        AttachmentCompatibility compat,
        string displayName,
        string desc)
    {
        string path = $"{OutputFolder}/{assetName}.asset";

        AttachmentDefinition existing = AssetDatabase.LoadAssetAtPath<AttachmentDefinition>(path);
        if (existing != null)
        {
            Debug.Log($"[AttachmentTestSetup] Da ton tai: {path}, bo qua.");
            return existing;
        }

        AttachmentDefinition def = ScriptableObject.CreateInstance<AttachmentDefinition>();
        def.displayName = displayName;
        def.description = desc;
        def.slotType = slot;
        def.compatibility = compat;
        def.visualPrefab = null; // Khong co prefab san, dung generic pickup
        def.localScaleOverride = Vector3.one;

        AssetDatabase.CreateAsset(def, path);
        return def;
    }
}
#endif
