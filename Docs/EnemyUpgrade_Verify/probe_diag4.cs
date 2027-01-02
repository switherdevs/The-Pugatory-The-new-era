using UnityEngine;
using UnityEngine.AI;
using System;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;

var sb = new StringBuilder();
float savedTS = Time.timeScale; Time.timeScale = 1f;

var player = GameObject.FindGameObjectWithTag("Player");
sb.AppendLine("player=" + (player != null ? player.name + " @" + player.transform.position.ToString("F1") : "null"));

var mates = UnityEngine.Object.FindObjectsByType<SquadTeammate>(FindObjectsInactive.Include, FindObjectsSortMode.None);
sb.AppendLine("squadTeammates=" + mates.Length);
foreach (var m in mates)
{
    if (m == null) continue;
    sb.AppendLine("  mate " + m.name + " dead=" + m.IsDead + " active=" + m.gameObject.activeInHierarchy
        + " pos=" + m.transform.position.ToString("F1"));
}

var allScene = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
    .Where(e => e != null && e.gameObject.scene.IsValid()).ToArray();
sb.AppendLine("enemies=" + allScene.Length);
foreach (var e in allScene.Where(x => x.name.StartsWith("Enemy_TamXa")).Take(3))
{
    var h = e.GetComponent<HealthSystem>();
    sb.AppendLine("  " + e.name + " hp=" + h.MauHienTai + "/" + h.MauToiDa + " dead=" + h.DaChet
        + " enabled=" + e.enabled + " pos=" + e.transform.position.ToString("F1"));
}

// What components on the player can deal damage?
if (player != null)
{
    foreach (var c in player.GetComponentsInChildren<MonoBehaviour>(true))
    {
        if (c == null) continue;
        string n = c.GetType().Name;
        if (n.Contains("Weapon") || n.Contains("Gun") || n.Contains("Shoot") || n.Contains("Fire") || n.Contains("Attack"))
            sb.AppendLine("  playerComp " + n + " enabled=" + c.enabled);
    }
}

sb.AppendLine("squadManager=" + (SquadManager.Instance != null ? "yes" : "no"));
Time.timeScale = savedTS;
return sb.ToString();
