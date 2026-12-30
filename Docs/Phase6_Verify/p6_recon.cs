// Phase 6 recon: instantiate the Spacemarine head OBJ in front of a harness camera and capture
// 4 orthographic-ish views so we can read its real facing axis, pivot and proportions.
// Cursor-safe: only camera transform + ScreenCapture. IronStormCamera disabled for the shot only.
var sb = new System.Text.StringBuilder();
string outDir = @"D:\unity 3d\Pugatory the new era ultra\Docs\Phase6_Verify\";
string objPath = "Assets/Model_test/Spacemarine_head/Meshy_AI_Patriotic_Skull_Guardian_20261230_texture.obj";
sb.AppendLine("=== PHASE 6 RECON: SPACEMARINE HEAD MODEL ===");
sb.AppendLine("screen=" + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height + " | time=" + UnityEngine.Time.time.ToString("0.00"));

var mgr = SquadManager.Instance;
mgr.ResolvePlayer();
var pl = mgr.PlayerTransform;
var cam = UnityEngine.Camera.main;
var isc = UnityEngine.Object.FindFirstObjectByType<IronStormCamera>();
bool iscWasEnabled = isc != null && isc.enabled;
Vector3 camPosBefore = cam.transform.position;
Quaternion camRotBefore = cam.transform.rotation;

var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(objPath);
if (prefab == null) { sb.AppendLine("LOAD_FAIL " + objPath); System.IO.File.WriteAllText(outDir + "verify_recon.txt", sb.ToString(), new System.Text.UTF8Encoding(false)); return sb.ToString(); }

UnityEngine.GameObject probe = null;
try
{
    if (isc != null) isc.enabled = false;
    // Stage the model 6 m in front of the Player, floating at eye height.
    Vector3 basePos = pl.position + pl.forward * 6f + Vector3.up * 1.6f;
    probe = UnityEngine.Object.Instantiate(prefab);
    probe.transform.position = basePos;
    probe.transform.rotation = Quaternion.identity;
    probe.transform.localScale = Vector3.one;

    var mr = probe.GetComponentInChildren<UnityEngine.MeshRenderer>();
    sb.AppendLine("instantiated=" + probe.name + " boundsSize=" + (mr != null ? mr.bounds.size.ToString("0.000") : "n/a") +
                  " boundsCenter=" + (mr != null ? mr.bounds.center.ToString("0.000") : "n/a") +
                  " pivotToBoundsCenter=" + (mr != null ? (mr.bounds.center - probe.transform.position).ToString("0.000") : "n/a"));

    string[] names = new string[] { "viewA_idRot_camAtNegZ", "viewB_camAtPosZ", "viewC_camAtPosX", "viewD_camAtPosY" };
    Vector3[] dirs = new Vector3[]
    {
        new Vector3(0f, 0f, -1f),
        new Vector3(0f, 0f, 1f),
        new Vector3(1f, 0f, 0f),
        new Vector3(0f, 1f, -0.001f)
    };
    for (int v = 0; v < 4; v++)
    {
        Vector3 d = dirs[v].normalized;
        cam.transform.position = basePos + d * 3.4f;
        cam.transform.rotation = Quaternion.LookRotation((basePos - cam.transform.position).normalized, Vector3.up);
        await System.Threading.Tasks.Task.Delay(120);
        string p = outDir + "recon_" + names[v] + ".png";
        if (System.IO.File.Exists(p)) System.IO.File.Delete(p);
        UnityEngine.ScreenCapture.CaptureScreenshot(p);
        await System.Threading.Tasks.Task.Delay(450);
        sb.AppendLine("  " + names[v] + " -> " + (System.IO.File.Exists(p) ? "OK " + new System.IO.FileInfo(p).Length + " B" : "MISSING"));
    }
}
finally
{
    if (probe != null) UnityEngine.Object.Destroy(probe);
    if (isc != null) isc.enabled = iscWasEnabled;
    cam.transform.position = camPosBefore;
    cam.transform.rotation = camRotBefore;
}
System.IO.File.WriteAllText(outDir + "verify_recon.txt", sb.ToString(), new System.Text.UTF8Encoding(false));
return sb.ToString();
