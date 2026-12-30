// Phase 6 recon 4: FINE ruler over the helmet face to nail the eye-slit line + eye width.
// Horizontal bars every 0.05 model-units in y (0.00..0.30), vertical ticks at x = +-0.15 / +-0.30.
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
var marks = new System.Collections.Generic.List<UnityEngine.GameObject>();
try
{
    if (isc != null) isc.enabled = false;
    Vector3 basePos = pl.position + pl.forward * 6f + Vector3.up * 1.6f;
    probe = UnityEngine.Object.Instantiate(prefab);
    probe.transform.position = basePos; probe.transform.rotation = Quaternion.identity; probe.transform.localScale = Vector3.one;

    float[] ys = new float[] { 0.00f, 0.05f, 0.10f, 0.15f, 0.20f, 0.25f, 0.30f };
    for (int i = 0; i < ys.Length; i++)
    {
        UnityEngine.GameObject b = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
        UnityEngine.Object.DestroyImmediate(b.GetComponent<UnityEngine.Collider>());
        b.transform.SetParent(probe.transform, false);
        b.transform.localPosition = new Vector3(0f, ys[i], 1.00f);
        b.transform.localScale = new Vector3(0.70f, 0.012f, 0.01f);
        b.GetComponent<UnityEngine.Renderer>().material.color = (i % 2 == 0) ? new Color(1f, 0.1f, 0.1f, 1f) : new Color(0.1f, 1f, 0.1f, 1f);
        marks.Add(b);
        sb.AppendLine("  hbar y=" + ys[i].ToString("0.00") + " " + ((i % 2 == 0) ? "RED" : "GREEN"));
    }
    float[] xs = new float[] { -0.30f, -0.15f, 0.15f, 0.30f };
    for (int i = 0; i < xs.Length; i++)
    {
        UnityEngine.GameObject b = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
        UnityEngine.Object.DestroyImmediate(b.GetComponent<UnityEngine.Collider>());
        b.transform.SetParent(probe.transform, false);
        b.transform.localPosition = new Vector3(xs[i], 0.15f, 1.00f);
        b.transform.localScale = new Vector3(0.012f, 0.30f, 0.01f);
        b.GetComponent<UnityEngine.Renderer>().material.color = new Color(0.2f, 0.6f, 1f, 1f);
        marks.Add(b);
        sb.AppendLine("  vbar x=" + xs[i].ToString("0.00") + " BLUE");
    }
    cam.transform.position = basePos + new Vector3(0f, 0.1f, 2.2f);
    cam.transform.rotation = Quaternion.LookRotation((basePos + new Vector3(0f, 0.1f, 0f) - cam.transform.position).normalized, Vector3.up);
    await System.Threading.Tasks.Task.Delay(150);
    string p = outDir + "recon_eyeline_fine.png";
    if (System.IO.File.Exists(p)) System.IO.File.Delete(p);
    UnityEngine.ScreenCapture.CaptureScreenshot(p);
    await System.Threading.Tasks.Task.Delay(500);
    sb.AppendLine("fineShot=" + (System.IO.File.Exists(p) ? "OK " + new System.IO.FileInfo(p).Length : "MISSING"));
}
finally
{
    for (int i = 0; i < marks.Count; i++) if (marks[i] != null) UnityEngine.Object.Destroy(marks[i]);
    if (probe != null) UnityEngine.Object.Destroy(probe);
    if (isc != null) isc.enabled = iscWas;
    cam.transform.position = camPosBefore; cam.transform.rotation = camRotBefore;
}
System.IO.File.WriteAllText(outDir + "verify_recon4.txt", sb.ToString(), new System.Text.UTF8Encoding(false));
return sb.ToString();
