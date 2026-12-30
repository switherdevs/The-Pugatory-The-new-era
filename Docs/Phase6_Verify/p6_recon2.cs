// Phase 6 recon 2: tight FRONT and 3/4 close-ups of the helmet so we can read the eye-line
// position (normalized model space) for the amber gaze markers.
var sb = new System.Text.StringBuilder();
string outDir = @"D:\unity 3d\Pugatory the new era ultra\Docs\Phase6_Verify\";
string objPath = "Assets/Model_test/Spacemarine_head/Meshy_AI_Patriotic_Skull_Guardian_20261230_texture.obj";
var mgr = SquadManager.Instance; mgr.ResolvePlayer();
var pl = mgr.PlayerTransform; var cam = UnityEngine.Camera.main;
var isc = UnityEngine.Object.FindFirstObjectByType<IronStormCamera>();
bool iscWas = isc != null && isc.enabled;
Vector3 camPosBefore = cam.transform.position; Quaternion camRotBefore = cam.transform.rotation;
var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(objPath);
UnityEngine.GameObject probe = null;
try
{
    if (isc != null) isc.enabled = false;
    Vector3 basePos = pl.position + pl.forward * 6f + Vector3.up * 1.6f;
    probe = UnityEngine.Object.Instantiate(prefab);
    probe.transform.position = basePos; probe.transform.rotation = Quaternion.identity; probe.transform.localScale = Vector3.one;
    var mr = probe.GetComponentInChildren<UnityEngine.MeshRenderer>();
    float sizeY = mr.bounds.size.y;
    string[] names = new string[] { "close_front", "close_34", "close_side" };
    Vector3[] dirs = new Vector3[] { new Vector3(0f, 0f, 1f), new Vector3(0.6f, 0.12f, 0.8f), new Vector3(1f, 0.05f, 0f) };
    for (int v = 0; v < 3; v++)
    {
        Vector3 d = dirs[v].normalized;
        cam.transform.position = basePos + d * (sizeY * 1.35f);
        cam.transform.rotation = Quaternion.LookRotation((basePos - cam.transform.position).normalized, Vector3.up);
        await System.Threading.Tasks.Task.Delay(120);
        string p = outDir + "recon_" + names[v] + ".png";
        if (System.IO.File.Exists(p)) System.IO.File.Delete(p);
        UnityEngine.ScreenCapture.CaptureScreenshot(p);
        await System.Threading.Tasks.Task.Delay(450);
        sb.AppendLine("  " + names[v] + " -> " + (System.IO.File.Exists(p) ? "OK " + new System.IO.FileInfo(p).Length : "MISSING"));
    }
    sb.AppendLine("modelSize=" + mr.bounds.size.ToString("0.000"));
}
finally
{
    if (probe != null) UnityEngine.Object.Destroy(probe);
    if (isc != null) isc.enabled = iscWas;
    cam.transform.position = camPosBefore; cam.transform.rotation = camRotBefore;
}
System.IO.File.WriteAllText(outDir + "verify_recon2.txt", sb.ToString(), new System.Text.UTF8Encoding(false));
return sb.ToString();
