// Phase 6 recon 3: front view with horizontal ruler bars at known model-space heights so we can
// read the helmet's eye line (the amber "Visor" gaze marker must sit exactly there).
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
var bars = new System.Collections.Generic.List<UnityEngine.GameObject>();
try
{
    if (isc != null) isc.enabled = false;
    Vector3 basePos = pl.position + pl.forward * 6f + Vector3.up * 1.6f;
    probe = UnityEngine.Object.Instantiate(prefab);
    probe.transform.position = basePos; probe.transform.rotation = Quaternion.identity; probe.transform.localScale = Vector3.one;
    var mr = probe.GetComponentInChildren<UnityEngine.MeshRenderer>();
    float[] ys = new float[] { -0.55f, -0.35f, -0.15f, 0.05f, 0.25f, 0.45f, 0.65f };
    for (int i = 0; i < ys.Length; i++)
    {
        UnityEngine.GameObject b = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
        UnityEngine.Object.DestroyImmediate(b.GetComponent<UnityEngine.Collider>());
        b.transform.SetParent(probe.transform, false);
        b.transform.localPosition = new Vector3(0f, ys[i], 0.98f);
        b.transform.localScale = new Vector3(0.55f, 0.035f, 0.02f);
        var br = b.GetComponent<UnityEngine.Renderer>();
        // Alternate red / green so odd/even rows are unambiguous.
        br.material.color = (i % 2 == 0) ? new Color(1f, 0.1f, 0.1f, 1f) : new Color(0.1f, 1f, 0.1f, 1f);
        bars.Add(b);
        sb.AppendLine("  bar[" + i + "] y=" + ys[i].ToString("0.00") + " color=" + ((i % 2 == 0) ? "RED" : "GREEN"));
    }
    cam.transform.position = basePos + new Vector3(0f, 0f, 2.6f);
    cam.transform.rotation = Quaternion.LookRotation((basePos - cam.transform.position).normalized, Vector3.up);
    await System.Threading.Tasks.Task.Delay(150);
    string p = outDir + "recon_eyeline_ruler.png";
    if (System.IO.File.Exists(p)) System.IO.File.Delete(p);
    UnityEngine.ScreenCapture.CaptureScreenshot(p);
    await System.Threading.Tasks.Task.Delay(500);
    sb.AppendLine("rulerShot=" + (System.IO.File.Exists(p) ? "OK " + new System.IO.FileInfo(p).Length : "MISSING") + " fov=" + cam.fieldOfView.ToString("0.0"));
    sb.AppendLine("modelBoundsY=" + mr.bounds.min.y.ToString("0.000") + ".." + mr.bounds.max.y.ToString("0.000"));
}
finally
{
    for (int i = 0; i < bars.Count; i++) if (bars[i] != null) UnityEngine.Object.Destroy(bars[i]);
    if (probe != null) UnityEngine.Object.Destroy(probe);
    if (isc != null) isc.enabled = iscWas;
    cam.transform.position = camPosBefore; cam.transform.rotation = camRotBefore;
}
System.IO.File.WriteAllText(outDir + "verify_recon3.txt", sb.ToString(), new System.Text.UTF8Encoding(false));
return sb.ToString();
