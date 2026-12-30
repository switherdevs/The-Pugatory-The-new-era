// Phase 6 recon 5: TELEPHOTO (near-orthographic) front view of the helmet so the eye line can be
// read off pixels and converted to model units analytically. Also a telephoto 3/4 view.
var sb = new System.Text.StringBuilder();
string outDir = @"D:\unity 3d\Pugatory the new era ultra\Docs\Phase6_Verify\";
string objPath = "Assets/Model_test/Spacemarine_head/Meshy_AI_Patriotic_Skull_Guardian_20261230_texture.obj";
var mgr = SquadManager.Instance; mgr.ResolvePlayer();
var pl = mgr.PlayerTransform; var cam = UnityEngine.Camera.main;
var isc = UnityEngine.Object.FindFirstObjectByType<IronStormCamera>();
bool iscWas = isc != null && isc.enabled;
Vector3 camPosBefore = cam.transform.position; Quaternion camRotBefore = cam.transform.rotation;
float fovBefore = cam.fieldOfView;
var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(objPath);
UnityEngine.GameObject probe = null;
try
{
    if (isc != null) isc.enabled = false;
    Vector3 basePos = pl.position + pl.forward * 6f + Vector3.up * 1.6f;
    probe = UnityEngine.Object.Instantiate(prefab);
    probe.transform.position = basePos; probe.transform.rotation = Quaternion.identity; probe.transform.localScale = Vector3.one;
    var mr = probe.GetComponentInChildren<UnityEngine.MeshRenderer>();
    float d = 20f;
    float fov = 8f;
    cam.fieldOfView = fov;
    float pxPerUnit = UnityEngine.Screen.height / (2f * d * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad));
    sb.AppendLine("telephoto d=" + d.ToString("0.0") + " fov=" + fov.ToString("0.0") + " pxPerUnit=" + pxPerUnit.ToString("0.00") + " screen=" + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height);
    sb.AppendLine("modelY range=" + mr.bounds.min.y.ToString("0.000") + ".." + mr.bounds.max.y.ToString("0.000") + " (world)  baseY=" + basePos.y.ToString("0.000"));
    sb.AppendLine("screenCenterY=" + (UnityEngine.Screen.height * 0.5f).ToString("0.0") + " -> modelY=0");
    Vector3[] dirs = new Vector3[] { new Vector3(0f, 0f, 1f), new Vector3(0.55f, 0.10f, 0.83f) };
    string[] names = new string[] { "tele_front", "tele_34" };
    for (int v = 0; v < 2; v++)
    {
        Vector3 dd = dirs[v].normalized;
        cam.transform.position = basePos + dd * d;
        cam.transform.rotation = Quaternion.LookRotation((basePos - cam.transform.position).normalized, Vector3.up);
        await System.Threading.Tasks.Task.Delay(150);
        string p = outDir + "recon_" + names[v] + ".png";
        if (System.IO.File.Exists(p)) System.IO.File.Delete(p);
        UnityEngine.ScreenCapture.CaptureScreenshot(p);
        await System.Threading.Tasks.Task.Delay(500);
        sb.AppendLine("  " + names[v] + " -> " + (System.IO.File.Exists(p) ? "OK " + new System.IO.FileInfo(p).Length : "MISSING"));
    }
}
finally
{
    if (probe != null) UnityEngine.Object.Destroy(probe);
    cam.fieldOfView = fovBefore;
    if (isc != null) isc.enabled = iscWas;
    cam.transform.position = camPosBefore; cam.transform.rotation = camRotBefore;
}
System.IO.File.WriteAllText(outDir + "verify_recon5.txt", sb.ToString(), new System.Text.UTF8Encoding(false));
return sb.ToString();
