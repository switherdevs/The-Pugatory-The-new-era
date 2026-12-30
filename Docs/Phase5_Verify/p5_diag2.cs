// Diagnostic: camera orientation + IronStormCamera state + why HUD plates hidden.
var sb = new System.Text.StringBuilder();
var cam = Camera.main;
sb.AppendLine("cam=" + cam.name + " fov=" + cam.fieldOfView + " near=" + cam.nearClipPlane +
              " pos=" + cam.transform.position.ToString("0.00") +
              " euler=" + cam.transform.eulerAngles.ToString("0.0") +
              " fwd=" + cam.transform.forward.ToString("0.00"));
sb.AppendLine("screen=" + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height);
var mgr = SquadManager.Instance;
mgr.ResolvePlayer();
var pl = mgr.PlayerTransform;
sb.AppendLine("player euler=" + pl.eulerAngles.ToString("0.0") + " pos=" + pl.position.ToString("0.00"));
var camType = System.Type.GetType("IronStormCamera, Assembly-CSharp");
sb.AppendLine("IronStormCamera type=" + (camType != null));
if (camType != null)
{
    var comp = UnityEngine.Object.FindFirstObjectByType(camType);
    sb.AppendLine("  component=" + (comp != null));
    if (comp != null)
    {
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        foreach (var f in camType.GetFields(flags))
        {
            if (f.Name.ToLower().Contains("rot") || f.Name.ToLower().Contains("yaw") || f.Name.ToLower().Contains("pitch") ||
                f.Name.ToLower().Contains("dist") || f.Name.ToLower().Contains("off") || f.Name.ToLower().Contains("zoom") ||
                f.Name.ToLower().Contains("arm") || f.Name.ToLower().Contains("look"))
            {
                sb.AppendLine("  field " + f.Name + " = " + f.GetValue(comp));
            }
        }
        sb.AppendLine("  enabled=" + ((Behaviour)comp).enabled + " goActive=" + ((Behaviour)comp).gameObject.activeInHierarchy);
    }
}
sb.AppendLine("Time.timeScale=" + Time.timeScale + " | Time.time=" + Time.time.ToString("0.00"));
sb.AppendLine("hudVisiblePlates=" + (SquadOverheadHud.Instance != null ? SquadOverheadHud.Instance.VisiblePlateCount : -1));
sb.AppendLine("hudCanvas=" + (SquadOverheadHud.Instance != null ? "exists" : "null"));
return sb.ToString();
