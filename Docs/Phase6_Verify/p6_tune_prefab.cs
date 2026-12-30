// Phase 6 — tune the ally head prefab in place (keeps its GUID):
//   * Visor bar lands exactly on the measured eye line (model y ~ +0.02 -> local 0.004),
//     pushed slightly proud of the faceplate (face front z ~ 0.17 after the 0.20 bake),
//   * child names fixed to Head / Visor so the head-node contract stays intact,
//   * every collider stripped (a head must never block a LOS raycast).
var sb = new System.Text.StringBuilder();
string prefabPath = "Assets/Prefab/Phuc/Squad/AllyHead_SpaceMarine.prefab";
string outFile = @"D:\unity 3d\Pugatory the new era ultra\Docs\Phase6_Verify\verify_tune_prefab.txt";
sb.AppendLine("=== PHASE 6 TUNE: ALLY HEAD PREFAB ===");

UnityEngine.GameObject root = UnityEditor.PrefabUtility.LoadPrefabContents(prefabPath);
if (root == null) { sb.AppendLine("FAIL: cannot load prefab " + prefabPath); System.IO.File.WriteAllText(outFile, sb.ToString(), new System.Text.UTF8Encoding(false)); return sb.ToString(); }

int allyLayer = UnityEngine.LayerMask.NameToLayer("Ally");
try
{
    UnityEngine.Transform helmet = root.transform.Find("Head");
    if (helmet == null) helmet = root.transform.Find("Helmet");
    if (helmet != null) helmet.name = "Head";
    UnityEngine.Transform visor = root.transform.Find("Visor");
    if (visor == null) { sb.AppendLine("FAIL: no Visor child"); return sb.ToString(); }

    // Eye line: model y +0.02 at the 0.20 bake -> local 0.004. Face front z ~ 0.17 -> the bar
    // centre sits at 0.185 so it stands 0.04 proud of the faceplate and stays readable at range.
    visor.localPosition = new UnityEngine.Vector3(0f, 0.004f, 0.185f);
    visor.localRotation = UnityEngine.Quaternion.identity;
    visor.localScale = new UnityEngine.Vector3(0.17f, 0.030f, 0.05f);

    UnityEngine.Collider[] cols = root.GetComponentsInChildren<UnityEngine.Collider>(true);
    for (int i = 0; i < cols.Length; i++) UnityEngine.Object.DestroyImmediate(cols[i]);

    UnityEngine.Transform[] all = root.GetComponentsInChildren<UnityEngine.Transform>(true);
    for (int i = 0; i < all.Length; i++)
    {
        if (allyLayer >= 0) all[i].gameObject.layer = allyLayer;
    }

    UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, prefabPath);

    // Report the resulting geometry so the numbers are auditable, not assumed.
    UnityEngine.MeshRenderer[] mrs = root.GetComponentsInChildren<UnityEngine.MeshRenderer>(true);
    sb.AppendLine("meshRenderers=" + mrs.Length);
    for (int i = 0; i < mrs.Length; i++)
    {
        UnityEngine.MeshRenderer mr = mrs[i];
        UnityEngine.Vector3 lossy = mr.transform.lossyScale;
        sb.AppendLine("  " + mr.gameObject.name + " mat=" + (mr.sharedMaterial != null ? mr.sharedMaterial.name : "null") +
                      " lossyScale=" + lossy.ToString("0.000") +
                      " localPos=" + mr.transform.localPosition.ToString("0.000") +
                      " localScale=" + mr.transform.localScale.ToString("0.000"));
    }
    UnityEngine.Transform h = root.transform.Find("Head");
    UnityEngine.Renderer hr = h != null ? h.GetComponentInChildren<UnityEngine.Renderer>(true) : null;
    if (hr != null)
    {
        // Bounds are in prefab space here (root at origin, identity) -> read local height directly.
        sb.AppendLine("helmetBounds min=" + hr.bounds.min.ToString("0.000") + " max=" + hr.bounds.max.ToString("0.000") + " size=" + hr.bounds.size.ToString("0.000"));
        sb.AppendLine("helmetBottomLocalY=" + hr.bounds.min.y.ToString("0.000") + " (must stay above the body hull top 1.00 once mounted at +1.20)");
    }
    sb.AppendLine("children=" + root.transform.childCount);
    for (int i = 0; i < root.transform.childCount; i++) sb.AppendLine("  child[" + i + "]=" + root.transform.GetChild(i).name);
    sb.AppendLine("colliders=" + root.GetComponentsInChildren<UnityEngine.Collider>(true).Length);
    sb.AppendLine("layer=" + UnityEngine.LayerMask.LayerToName(root.layer));
}
finally
{
    UnityEditor.PrefabUtility.UnloadPrefabContents(root);
    UnityEditor.AssetDatabase.SaveAssets();
    UnityEditor.AssetDatabase.Refresh();
}
System.IO.File.WriteAllText(outFile, sb.ToString(), new System.Text.UTF8Encoding(false));
return sb.ToString();
