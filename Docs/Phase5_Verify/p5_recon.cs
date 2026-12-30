// Phase 5 recon: scene state, squad, wheel, head nodes, cursor.
var sb = new System.Text.StringBuilder();
sb.AppendLine("unity=" + UnityEngine.Application.unityVersion +
              " | screen=" + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height +
              " | time=" + UnityEngine.Time.time.ToString("0.00") +
              " | frame=" + UnityEngine.Time.frameCount +
              " | timeScale=" + UnityEngine.Time.timeScale.ToString("0.00"));
sb.AppendLine("playMode=" + UnityEngine.Application.isPlaying);
sb.AppendLine("cursor lock=" + UnityEngine.Cursor.lockState + " visible=" + UnityEngine.Cursor.visible);

var mgr = SquadManager.Instance;
sb.AppendLine("SquadManager.Instance=" + (mgr != null));
if (mgr != null)
{
    mgr.ResolvePlayer();
    var pl = mgr.PlayerTransform;
    sb.AppendLine("player=" + (pl != null) + " pos=" + (pl != null ? pl.position.ToString("0.00") : "n/a"));
    sb.AppendLine("teammateCount=" + SquadManager.TeammateCount +
                  " alive=" + SquadManager.AliveTeammates.Count +
                  " allLatch=" + SquadManager.AllLatch +
                  " scatter=" + SquadManager.ScatterCombat);
    var alive = SquadManager.AliveTeammates;
    for (int i = 0; i < alive.Count; i++)
    {
        var m = alive[i];
        sb.AppendLine("  #" + m.SquadIndex + " " + m.DisplayName +
                      " pos=" + m.transform.position.ToString("0.00") +
                      " cmd=" + m.CurrentCommand +
                      " hasHead=" + m.HasHeadNode +
                      " headPos=" + m.HeadWorldPosition.ToString("0.00") +
                      " yaw=" + m.HeadYawDegrees.ToString("0.0") +
                      " pitch=" + m.HeadPitchDegrees.ToString("0.0") +
                      " gazeSrc=" + m.HeadGazeSource +
                      " weapon=" + m.HasWeapon +
                      " dead=" + m.IsDead +
                      " rescuing=" + m.IsRescuing);
    }
}

sb.AppendLine("wheelInstance=" + (SquadWheelChatUI.Instance != null) +
              " wheelOpen=" + SquadWheelChatUI.IsOpen +
              " attachmentOpen=" + AttachmentMenuGate.IsOpen);
sb.AppendLine("overheadHud=" + (UnityEngine.Object.FindFirstObjectByType<SquadOverheadHud>() != null));
sb.AppendLine("enemies=" + EnemyAI.AllEnemies.Count);

string path = @"D:\unity 3d\Pugatory the new era ultra\Docs\Phase5_Verify\verify_recon.txt";
System.IO.File.WriteAllText(path, sb.ToString(), new System.Text.UTF8Encoding(false));
return sb.ToString();
