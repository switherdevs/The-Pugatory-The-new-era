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

var allScene = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
    .Where(e => e != null && e.gameObject.scene.IsValid()).ToArray();
var victim = allScene.FirstOrDefault(e => e != null && !e.IsMedic && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
var vh = victim.GetComponent<HealthSystem>();
var vAgent = victim.GetComponent<NavMeshAgent>();
var vStatus = victim.BodyStatus;

sb.AppendLine("victim=" + victim.name + " hp=" + vh.MauHienTai + "/" + vh.MauToiDa + " dead=" + vh.DaChet);

// Put the victim 6m from the player and let it chase, exactly like the harness C4 block.
foreach (var e in allScene)
{
    if (e == null || e == victim) continue;
    if (e.enabled) e.enabled = false;
}
vStatus.ApDungGayChan();
if (vAgent.isOnNavMesh) vAgent.Warp(player.transform.position + new Vector3(0, 0, 6f));
SetField(victim, "enableRandomPatrol", false);
SetField(victim, "state", EnemyState.Chase);
sb.AppendLine("setup done. playerWeapons:");

foreach (var mb in player.GetComponentsInChildren<MonoBehaviour>(true))
{
    if (mb == null) continue;
    sb.AppendLine("  " + mb.GetType().Name + " enabled=" + mb.enabled);
}

for (int i = 0; i < 10; i++)
{
    await Task.Delay(200);
    sb.AppendLine("t+" + ((i + 1) * 0.2f).ToString("F1") + "s hp=" + vh.MauHienTai.ToString("F1")
        + " dead=" + vh.DaChet + " aiEnabled=" + victim.enabled
        + " agentEnabled=" + (vAgent != null && vAgent.enabled)
        + " onNav=" + (vAgent != null && vAgent.isOnNavMesh)
        + " stopped=" + (vAgent != null && vAgent.isStopped)
        + " speed=" + (vAgent != null ? vAgent.speed.ToString("F2") : "?"));
    if (vh.DaChet) break;
}
Time.timeScale = savedTS;
return sb.ToString();

void SetField(object o, string n, object v)
{
    var f = o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    if (f != null) f.SetValue(o, v);
}
