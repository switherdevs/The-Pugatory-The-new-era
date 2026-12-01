using UnityEngine;
using UnityEditor;

/// <summary>
/// Tạo placeholder mesh prefabs cho các attachment definitions.
/// Tools/AttachmentSystem/Create Visual Prefabs
/// </summary>
public static class AttachmentVisualPrefabCreator
{
    private const string PrefabFolder = "Assets/Ai_work/Resources/AttachmentPrefabs";

    [MenuItem("Tools/AttachmentSystem/Create Visual Prefabs")]
    public static void CreateAllPrefabs()
    {
        // Ensure folder exists
        if (!AssetDatabase.IsValidFolder(PrefabFolder))
        {
            System.IO.Directory.CreateDirectory(
                Application.dataPath.Replace("/Assets", "/") + PrefabFolder);
            AssetDatabase.Refresh();
        }

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("[AttachmentVisualPrefabCreator] Creating prefabs...");

        // Define: (asset name, shape, color, scale)
        var defs = new (string assetName, PrimitiveType prim, Color col, Vector3 scale)[]
        {
            ("RedDot",       PrimitiveType.Cube,     new Color(0.8f,0.1f,0.1f), new Vector3(0.04f,0.05f,0.08f)),
            ("Scope_4x",     PrimitiveType.Cylinder,  new Color(0.1f,0.1f,0.1f), new Vector3(0.04f,0.10f,0.04f)),
            ("Suppressor",   PrimitiveType.Cylinder,  new Color(0.4f,0.4f,0.4f), new Vector3(0.03f,0.14f,0.03f)),
            ("FlashHider",   PrimitiveType.Cylinder,  new Color(0.3f,0.3f,0.3f), new Vector3(0.025f,0.06f,0.025f)),
            ("VerticalGrip", PrimitiveType.Cube,     new Color(0.15f,0.15f,0.15f), new Vector3(0.03f,0.08f,0.03f)),
            ("ExtendedMag",  PrimitiveType.Cube,     new Color(0.2f,0.2f,0.6f), new Vector3(0.03f,0.09f,0.025f)),
            ("Pistol_RD",    PrimitiveType.Cube,     new Color(0.9f,0.2f,0.1f), new Vector3(0.03f,0.04f,0.06f)),
        };

        foreach (var d in defs)
        {
            string prefabPath = PrefabFolder + "/" + d.assetName + "_Visual.prefab";

            // Create GO with primitive mesh
            var go = GameObject.CreatePrimitive(d.prim);
            go.name = d.assetName + "_Visual";
            go.transform.localScale = d.scale;

            // Rotate Cylinder-based ones so they point forward (Z)
            if (d.prim == PrimitiveType.Cylinder)
                go.transform.localEulerAngles = new Vector3(90f, 0f, 0f);

            // Assign colored material
            var mat = new Material(Shader.Find("Standard"));
            mat.color = d.col;
            go.GetComponent<Renderer>().sharedMaterial = mat;

            // Remove collider (visual only)
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);

            // Save as prefab
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            Object.DestroyImmediate(go);

            if (prefab != null)
            {
                sb.AppendLine("Created: " + prefabPath);

                // Assign to matching AttachmentDefinition
                AssignPrefabToDefinition(d.assetName, prefab, sb);
            }
            else
            {
                sb.AppendLine("FAIL: " + prefabPath);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log(sb.ToString());
        EditorUtility.DisplayDialog("AttachmentVisualPrefabCreator", "Hoàn tất! Xem Console.", "OK");
    }

    static void AssignPrefabToDefinition(string assetName, GameObject prefab, System.Text.StringBuilder sb)
    {
        string[] guids = AssetDatabase.FindAssets(assetName + " t:AttachmentDefinition",
            new[] { "Assets/Ai_work/Resources/Attachments" });
        if (guids.Length == 0)
        {
            sb.AppendLine("  WARN: No AttachmentDefinition found for " + assetName);
            return;
        }
        string path = AssetDatabase.GUIDToAssetPath(guids[0]);
        var def = AssetDatabase.LoadAssetAtPath<AttachmentDefinition>(path);
        if (def == null) { sb.AppendLine("  WARN: Could not load " + path); return; }

        var so = new SerializedObject(def);
        var prefabProp = so.FindProperty("visualPrefab");
        if (prefabProp != null)
        {
            prefabProp.objectReferenceValue = prefab;
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(def);
            sb.AppendLine("  Assigned visualPrefab to " + path);
        }
        else
        {
            sb.AppendLine("  WARN: visualPrefab field not found on " + path);
        }
    }
}
