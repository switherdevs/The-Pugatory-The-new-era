using UnityEngine;
using System;
using System.Text;
using System.Linq;
using System.Reflection;

var sb = new StringBuilder();
Func<object, string, object> GetF = (o, n) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);

var player = GameObject.FindGameObjectWithTag("Player");
var hp = player != null ? player.GetComponent<HealthSystem>() : null;
var goc = UnityEngine.Object.FindFirstObjectByType<GameOverController>();

sb.AppendLine("timeScale=" + Time.timeScale + " time=" + Time.time.ToString("F2") + " realtime=" + Time.realtimeSinceStartup.ToString("F2"));
sb.AppendLine("cursor=" + Cursor.lockState + "/" + Cursor.visible);
sb.AppendLine("player=" + (player != null) + " hp=" + (hp != null)
    + " hpNow=" + (hp != null ? hp.MauHienTai.ToString("F1") : "n/a")
    + " hpMax=" + (hp != null ? hp.MauToiDa.ToString("F1") : "n/a")
    + " daChet=" + (hp != null && hp.DaChet));
sb.AppendLine("gameOver=" + (goc != null)
    + " shown=" + (goc != null ? GetF(goc, "isGameOverShown") : "n/a")
    + " pauseOnGameOver=" + (goc != null ? GetF(goc, "pauseGameOnGameOver") : "n/a")
    + " unlockCursor=" + (goc != null ? GetF(goc, "unlockCursorOnGameOver") : "n/a")
    + " enabled=" + (goc != null && goc.enabled));

// Any other component that may have zeroed timeScale.
foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
{
    if (mb == null) continue;
    string tn = mb.GetType().Name;
    if (tn.Contains("GameOver") || tn.Contains("Pause") || tn.Contains("Menu"))
    {
        sb.AppendLine("candidate " + tn + " on " + mb.gameObject.name + " enabled=" + mb.enabled + " active=" + mb.gameObject.activeInHierarchy);
    }
}
return sb.ToString();
