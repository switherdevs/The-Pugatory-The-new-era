// Diagnostic: normalize camera pitch (cursor-free, reflection only) then check HUD plate visibility.
var sb = new System.Text.StringBuilder();
var cam = Camera.main;
var camType = System.Type.GetType("IronStormCamera, Assembly-CSharp");
var comp = camType != null ? UnityEngine.Object.FindFirstObjectByType(camType) : null;
var fiX = camType != null ? camType.GetField("xRotation", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) : null;
sb.AppendLine("before: camEuler=" + cam.transform.eulerAngles.ToString("0.0") + " xRotation=" + (fiX != null ? fiX.GetValue(comp).ToString() : "n/a"));

if (fiX != null && comp != null)
{
    fiX.SetValue(comp, 14f);
}
var mgr = SquadManager.Instance;
mgr.ResolvePlayer();
if (mgr.PlayerTransform != null)
{
    mgr.PlayerTransform.rotation = Quaternion.Euler(0f, 20f, 0f);
}
await System.Threading.Tasks.Task.Delay(700);
sb.AppendLine("after: camEuler=" + cam.transform.eulerAngles.ToString("0.0") + " fwd=" + cam.transform.forward.ToString("0.00") +
              " xRotation=" + (fiX != null ? fiX.GetValue(comp).ToString() : "n/a"));
sb.AppendLine("hudVisiblePlates=" + (SquadOverheadHud.Instance != null ? SquadOverheadHud.Instance.VisiblePlateCount : -1));
for (int i = 0; i < 4; i++)
{
    sb.AppendLine("  plate" + i + " = " + (SquadOverheadHud.Instance != null ? SquadOverheadHud.Instance.DescribePlate(i) : "n/a"));
}
var alive = SquadManager.AliveTeammates;
for (int i = 0; i < alive.Count; i++)
{
    var m = alive[i];
    sb.AppendLine("  #" + m.SquadIndex + " screen=" + cam.WorldToScreenPoint(m.transform.position + Vector3.up * 2.15f).ToString("0.0") +
                  " dist=" + Vector3.Distance(m.transform.position, mgr.PlayerTransform.position).ToString("0.00"));
}
return sb.ToString();
