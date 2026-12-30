// Phase 6 recon 6: clean telephoto FRONT render of the helmet with the overhead HUD canvas hidden
// (harness-only, restored in finally) plus a fine y-ruler so the eye line can be read exactly.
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

var BF = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
UnityEngine.Canvas hudCanvas = null;
bool hudCanvasWas = true;
var hud = SquadOverheadHud.Instance;
if (hud != null)
{
    UnityEngine.Canvas c = (UnityEngine.Canvas)typeof(SquadOverheadHud).GetField("canvas", BF).GetValue(hud);
    if (c != null) { hudCanvas = c; hudCanvasWas = c.enabled; }
}

UnityEngine.GameObject probe = null;
var marks = new System.Collections.Generic.List<UnityEngine.GameObject>();
try
{
    if (isc != null) isc.enabled = false;
    if (hudCanvas != null) hudCanvas.enabled = false;

    Vector3 basePos = pl.position + pl.forward * 6f + Vector3.up * 1.6f;
    probe = UnityEngine.Object.Instantiate(prefab);
    probe.transform.position = basePos; probe.transform.rotation = Quaternion.identity; probe.transform.localScale = Vector3.one;

    // Ruler bars every 0.10 in y from -0.70 to +0.70, alternating RED/GREEN, at z just in front.
    for (int i = 0; i < 15; i++)
    {
        float y = -0.70f + i * 0.10f;
        UnityEngine.GameObject b = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
        UnityEngine.Object.DestroyImmediate(b.GetComponent<UnityEngine.Collider>());
        b.transform.SetParent(probe.transform, false);
        b.transform.localPosition = new Vector3(0f, y, 1.05f);
        b.transform.localScale = new Vector3(0.90f, 0.010f, 0.01f);
        b.GetComponent<UnityEngine.Renderer>().material.color = (i % 2 == 0) ? new Color(1f, 0.1f, 0.1f, 1f) : new Color(0.1f, 1f, 0.1f, 1f);
        marks.Add(b);
        sb.AppendLine("  bar y=" + y.ToString("0.00") + " " + ((i % 2 == 0) ? "RED" : "GREEN"));
    }

    float d = 14f;
    float fov = 9f;
    cam.fieldOfView = fov;
    cam.transform.position = basePos + new Vector3(0f, 0f, d);
    cam.transform.rotation = Quaternion.LookRotation((basePos - cam.transform.position).normalized, Vector3.up);
    await System.Threading.Tasks.Task.Delay(200);
    string p = outDir + "recon_clean_front.png";
    if (System.IO.File.Exists(p)) System.IO.File.Delete(p);
    UnityEngine.ScreenCapture.CaptureScreenshot(p);
    await System.Threading.Tasks.Task.Delay(500);
    sb.AppendLine("cleanFront=" + (System.IO.File.Exists(p) ? "OK " + new System.IO.FileInfo(p).Length : "MISSING") +
                  " d=" + d.ToString("0.0") + " fov=" + fov.ToString("0.0") +
                  " pxPerUnit=" + (UnityEngine.Screen.height / (2f * d * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad))).ToString("0.0"));
}
finally
{
    for (int i = 0; i < marks.Count; i++) if (marks[i] != null) UnityEngine.Object.Destroy(marks[i]);
    if (probe != null) UnityEngine.Object.Destroy(probe);
    if (hudCanvas != null) hudCanvas.enabled = hudCanvasWas;
    cam.fieldOfView = fovBefore;
    if (isc != null) isc.enabled = iscWas;
    cam.transform.position = camPosBefore; cam.transform.rotation = camRotBefore;
}
System.IO.File.WriteAllText(outDir + "verify_recon6.txt", sb.ToString(), new System.Text.UTF8Encoding(false));
return sb.ToString();
