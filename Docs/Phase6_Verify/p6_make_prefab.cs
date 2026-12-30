// Phase 6 — builds the ally HEAD prefab from the Space Marine helmet model.
// Produces:
//   Assets/Prefab/Phuc/Squad/Materials/AllyHead_SpaceMarine.mat   (helmet material, editable)
//   Assets/Prefab/Phuc/Squad/Materials/AllyHead_Visor.mat         (amber gaze marker, emissive)
//   Assets/Prefab/Phuc/Squad/AllyHead_SpaceMarine.prefab          (root = head pivot, children Helmet + Visor)
// Scale is baked into the prefab (0.20) so the pivot stays at local origin and the helmet's
// eye line lands on y ~ 0. All colliders are stripped: the head must never block a LOS raycast.
var sb = new System.Text.StringBuilder();
string objPath = "Assets/Model_test/Spacemarine_head/Meshy_AI_Patriotic_Skull_Guardian_20261230_texture.obj";
string squadDir = "Assets/Prefab/Phuc/Squad";
string matDir = squadDir + "/Materials";
string prefabPath = squadDir + "/AllyHead_SpaceMarine.prefab";
string matPath = matDir + "/AllyHead_SpaceMarine.mat";
string visorMatPath = matDir + "/AllyHead_Visor.mat";

sb.AppendLine("=== PHASE 6 BUILD: ALLY HEAD PREFAB ===");

UnityEngine.GameObject src = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(objPath);
if (src == null) { sb.AppendLine("FAIL: model not found " + objPath); System.IO.File.WriteAllText(@"D:\unity 3d\Pugatory the new era ultra\Docs\Phase6_Verify\verify_make_prefab.txt", sb.ToString(), new System.Text.UTF8Encoding(false)); return sb.ToString(); }

if (!UnityEditor.AssetDatabase.IsValidFolder(squadDir))
{
    UnityEditor.AssetDatabase.CreateFolder("Assets/Prefab/Phuc", "Squad");
}
if (!UnityEditor.AssetDatabase.IsValidFolder(matDir))
{
    UnityEditor.AssetDatabase.CreateFolder(squadDir, "Materials");
}

int allyLayer = UnityEngine.LayerMask.NameToLayer("Ally");

// ---- 1) Helmet material asset (copy of the model's embedded URP/Lit material) ----
UnityEngine.MeshRenderer srcMr = src.GetComponentInChildren<UnityEngine.MeshRenderer>(true);
if (srcMr == null) { sb.AppendLine("FAIL: no MeshRenderer on model"); return sb.ToString(); }
UnityEngine.Material embedded = srcMr.sharedMaterial;
UnityEngine.Material helmetMat = new UnityEngine.Material(embedded);
helmetMat.name = "AllyHead_SpaceMarine";
UnityEditor.AssetDatabase.DeleteAsset(matPath);
UnityEditor.AssetDatabase.CreateAsset(helmetMat, matPath);

// ---- 2) Visor (amber gaze marker) material asset ----
UnityEngine.Shader urpLit = UnityEngine.Shader.Find("Universal Render Pipeline/Lit");
if (urpLit == null) urpLit = UnityEngine.Shader.Find("Standard");
UnityEngine.Material visorMat = new UnityEngine.Material(urpLit);
visorMat.name = "AllyHead_Visor";
UnityEngine.Color amber = new UnityEngine.Color(0.792f, 0.639f, 0.278f, 1f);
if (visorMat.HasProperty("_BaseColor")) visorMat.SetColor("_BaseColor", amber);
if (visorMat.HasProperty("_Color")) visorMat.SetColor("_Color", amber);
if (visorMat.HasProperty("_EmissionColor"))
{
    visorMat.EnableKeyword("_EMISSION");
    visorMat.SetColor("_EmissionColor", amber * 1.6f);
    visorMat.globalIlluminationFlags = UnityEngine.MaterialGlobalIlluminationFlags.RealtimeEmissive;
}
UnityEditor.AssetDatabase.DeleteAsset(visorMatPath);
UnityEditor.AssetDatabase.CreateAsset(visorMat, visorMatPath);

// ---- 3) Root = head pivot (local origin) ----
UnityEngine.GameObject root = new UnityEngine.GameObject("AllyHead_SpaceMarine");
if (allyLayer >= 0) root.layer = allyLayer;

// ---- 4) Helmet child (the OBJ model, scaled 0.20, pivot centred on its own bounds) ----
UnityEngine.GameObject helmet = UnityEngine.Object.Instantiate(src, root.transform, false);
helmet.name = "Helmet";
helmet.transform.localPosition = UnityEngine.Vector3.zero;
helmet.transform.localRotation = UnityEngine.Quaternion.identity;
helmet.transform.localScale = new UnityEngine.Vector3(0.20f, 0.20f, 0.20f);
UnityEngine.MeshRenderer helmetMr = helmet.GetComponentInChildren<UnityEngine.MeshRenderer>(true);
if (helmetMr != null) helmetMr.sharedMaterial = helmetMat;
UnityEngine.Collider[] helmetCols = helmet.GetComponentsInChildren<UnityEngine.Collider>(true);
for (int i = 0; i < helmetCols.Length; i++) UnityEngine.Object.DestroyImmediate(helmetCols[i]);

// ---- 5) Visor child: amber bar on the helmet's eye line (model y ~ 0.02 -> local 0.004) ----
UnityEngine.GameObject visor = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
visor.name = "Visor";
UnityEngine.Collider vcol = visor.GetComponent<UnityEngine.Collider>();
if (vcol != null) UnityEngine.Object.DestroyImmediate(vcol);
visor.transform.SetParent(root.transform, false);
visor.transform.localPosition = new UnityEngine.Vector3(0f, 0.004f, 0.165f);
visor.transform.localRotation = UnityEngine.Quaternion.identity;
visor.transform.localScale = new UnityEngine.Vector3(0.15f, 0.035f, 0.06f);
UnityEngine.MeshRenderer visorMr = visor.GetComponent<UnityEngine.MeshRenderer>();
if (visorMr != null) visorMr.sharedMaterial = visorMat;

// ---- 6) Ally layer on the whole subtree ----
UnityEngine.Transform[] all = root.GetComponentsInChildren<UnityEngine.Transform>(true);
for (int i = 0; i < all.Length; i++)
{
    if (allyLayer >= 0) all[i].gameObject.layer = allyLayer;
}

UnityEditor.AssetDatabase.SaveAssets();
UnityEditor.AssetDatabase.Refresh();

// ---- 7) Save the prefab ----
UnityEngine.GameObject saved = UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
UnityEngine.Object.DestroyImmediate(root);
UnityEditor.AssetDatabase.SaveAssets();
UnityEditor.AssetDatabase.Refresh();

string guid = UnityEditor.AssetDatabase.AssetPathToGUID(prefabPath);
sb.AppendLine("prefabPath=" + prefabPath);
sb.AppendLine("prefabGuid=" + guid);
sb.AppendLine("saved=" + (saved != null));
sb.AppendLine("helmetScale=0.20 -> size=" + (helmetMr != null ? (new UnityEngine.Vector3(1.607f, 1.596f, 1.898f) * 0.20f).ToString("0.000") : "n/a"));
sb.AppendLine("helmetMat=" + matPath + " guid=" + UnityEditor.AssetDatabase.AssetPathToGUID(matPath));
sb.AppendLine("visorMat=" + visorMatPath + " guid=" + UnityEditor.AssetDatabase.AssetPathToGUID(visorMatPath));
sb.AppendLine("helmetColliders=" + (saved != null ? saved.GetComponentsInChildren<UnityEngine.Collider>(true).Length : -1));

// Root GameObject fileID inside the prefab YAML (needed for the SquadConfig.asset reference).
string yaml = System.IO.File.ReadAllText(@"D:\unity 3d\Pugatory the new era ultra\" + prefabPath.Replace('/', '\\'));
string[] blocks = yaml.Split(new string[] { "--- !u!1 &" }, System.StringSplitOptions.None);
for (int i = 1; i < blocks.Length; i++)
{
    int nl = blocks[i].IndexOf('\n');
    string id = nl > 0 ? blocks[i].Substring(0, nl).Trim() : blocks[i].Trim();
    if (blocks[i].Contains("m_Name: AllyHead_SpaceMarine"))
    {
        sb.AppendLine("rootGameObjectFileID=" + id);
    }
}

System.IO.File.WriteAllText(@"D:\unity 3d\Pugatory the new era ultra\Docs\Phase6_Verify\verify_make_prefab.txt", sb.ToString(), new System.Text.UTF8Encoding(false));
return sb.ToString();
