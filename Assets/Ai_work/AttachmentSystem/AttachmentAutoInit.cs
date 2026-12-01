using UnityEngine;
using UnityEditor;

/// <summary>
/// Tu dong chay khi Unity Editor load project.
/// Tao cac AttachmentDefinition test neu chua co.
/// </summary>
[InitializeOnLoad]
public static class AttachmentAutoInit
{
    private const string FolderPath = "Assets/Ai_work/Resources/Attachments";
    private const string InitDoneKey = "AttachmentSystem_TestAssets_Created_v1";

    static AttachmentAutoInit()
    {
        // Chi chay 1 lan
        if (SessionState.GetBool(InitDoneKey, false)) return;
        EditorApplication.delayCall += CreateTestAssetsIfNeeded;
    }

    private static void CreateTestAssetsIfNeeded()
    {
        // Kiem tra da co chua (chi tao neu folder trong hoac chua co)
        if (!AssetDatabase.IsValidFolder("Assets/Ai_work/Resources"))
            AssetDatabase.CreateFolder("Assets/Ai_work", "Resources");
        if (!AssetDatabase.IsValidFolder(FolderPath))
            AssetDatabase.CreateFolder("Assets/Ai_work/Resources", "Attachments");

        string[] existing = AssetDatabase.FindAssets("t:AttachmentDefinition", new[] { FolderPath });
        if (existing.Length >= 7)
        {
            SessionState.SetBool(InitDoneKey, true);
            return;
        }

        int created = 0;
        created += TryCreate("RedDot",       AttachmentSlotType.Scope,    AttachmentCompatibility.Both,   "Red Dot Sight",     "Kinh ngam diem do, tang do chinh xac tam gan.");
        created += TryCreate("Scope_4x",     AttachmentSlotType.Scope,    AttachmentCompatibility.Rifle,  "4x Scope",           "Kinh ngam x4, hieu qua tam xa. Chi cho Rifle.");
        created += TryCreate("Suppressor",   AttachmentSlotType.Muzzle,   AttachmentCompatibility.Both,   "Suppressor",         "Giam am thanh bao sung, giam giat doc.");
        created += TryCreate("FlashHider",   AttachmentSlotType.Muzzle,   AttachmentCompatibility.Both,   "Flash Hider",        "Giam lua boc dau sung.");
        created += TryCreate("VerticalGrip", AttachmentSlotType.Grip,     AttachmentCompatibility.Rifle,  "Vertical Grip",      "Tay cam doc, giam giat ngang. Chi Rifle.");
        created += TryCreate("ExtendedMag",  AttachmentSlotType.Magazine, AttachmentCompatibility.Both,   "Extended Magazine",  "Bau dan mo rong, tang so dan trong bang.");
        created += TryCreate("Pistol_RD",    AttachmentSlotType.Scope,    AttachmentCompatibility.Pistol, "Pistol Red Dot",     "Kinh ngam nho cho pistol.");

        if (created > 0)
        {
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[AttachmentSystem] Da tu dong tao " + created + " AttachmentDefinition tai " + FolderPath);
        }

        SessionState.SetBool(InitDoneKey, true);
    }

    private static int TryCreate(string assetName, AttachmentSlotType slot, AttachmentCompatibility compat, string dispName, string desc)
    {
        string path = FolderPath + "/" + assetName + ".asset";
        if (AssetDatabase.LoadAssetAtPath<AttachmentDefinition>(path) != null) return 0;

        AttachmentDefinition def = ScriptableObject.CreateInstance<AttachmentDefinition>();
        def.displayName = dispName;
        def.description = desc;
        def.slotType = slot;
        def.compatibility = compat;
        def.localScaleOverride = Vector3.one;
        AssetDatabase.CreateAsset(def, path);
        return 1;
    }
}
