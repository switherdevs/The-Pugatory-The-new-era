// Diagnostic: why HUD plates = 0, and which ally has large pitch error.
var sb = new System.Text.StringBuilder();
var mgr = SquadManager.Instance;
mgr.ResolvePlayer();
sb.AppendLine("Camera.main=" + (Camera.main != null) + " | camPos=" + (Camera.main != null ? Camera.main.transform.position.ToString("0.00") : "n/a"));
sb.AppendLine("hudInstance=" + (SquadOverheadHud.Instance != null));
if (SquadOverheadHud.Instance != null)
{
    sb.AppendLine("hudEnabled=" + SquadOverheadHud.Instance.enabled + " goActive=" + SquadOverheadHud.Instance.gameObject.activeInHierarchy);
    sb.AppendLine("hudVisiblePlates=" + SquadOverheadHud.Instance.VisiblePlateCount);
}
var cfg = SquadConfig.Active;
sb.AppendLine("cfg hudEnabled=" + (cfg != null && cfg.squadOverheadHudEnabled) + " maxDist=" + (cfg != null ? cfg.squadOverheadHudMaxDistance : -1f));
sb.AppendLine("wheelOpen=" + SquadWheelChatUI.IsOpen);
sb.AppendLine("playerPos=" + (mgr.PlayerTransform != null ? mgr.PlayerTransform.position.ToString("0.00") : "n/a"));
var alive = SquadManager.AliveTeammates;
for (int i = 0; i < alive.Count; i++)
{
    var m = alive[i];
    sb.AppendLine("  #" + m.SquadIndex + " distToPlayer=" + Vector3.Distance(m.transform.position, mgr.PlayerTransform.position).ToString("0.00") +
                  " headPos=" + m.HeadWorldPosition.ToString("0.00") +
                  " screen=" + (Camera.main != null ? Camera.main.WorldToScreenPoint(m.HeadWorldPosition).ToString("0.0") : "n/a") +
                  " yaw=" + m.HeadYawDegrees.ToString("0.0") + " pitch=" + m.HeadPitchDegrees.ToString("0.0") +
                  " src=" + m.HeadGazeSource + " cmd=" + m.CurrentCommand);
}
return sb.ToString();
