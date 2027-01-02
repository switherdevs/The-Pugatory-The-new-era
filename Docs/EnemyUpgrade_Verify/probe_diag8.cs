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
Action<object, string, object> SetF = (o, n, v) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(o, v);
Func<object, string, object> GetF = (o, n) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);

var medic = GameObject.Find("Enemy_Medic_1").GetComponent<EnemyAI>();
var medicCtrl = medic.GetComponent<EnemyMedicController>();
var rescue = UnityEngine.Object.FindFirstObjectByType<EnemyCrippledRescueController>();
if (rescue != null) rescue.enabled = false;
var allScene = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
    .Where(e => e != null && e.gameObject.scene.IsValid()).ToArray();
foreach (var e in allScene) { if (e == null) continue; e.RescueTick = null; e.RescueBusy = false; }
var all = EnemyAI.AllEnemies.ToArray();
var victim = all.First(e => e != null && e.enabled && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
var player = GameObject.FindGameObjectWithTag("Player");

var savedMates = new List<SquadTeammate>();
foreach (var m in UnityEngine.Object.FindObjectsByType<SquadTeammate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
{ if (m != null && m.enabled) { m.enabled = false; savedMates.Add(m); } }
foreach (var e in all) { if (e == null || e == medic || e == victim) continue; if (e.enabled) e.enabled = false; }
medic.enabled = false; medicCtrl.enabled = false; victim.enabled = false;
await Task.Delay(200);

var banter = EnemyIdleBanterController.Instance;
sb.AppendLine("banter=" + (banter != null) + " allEnemies=" + EnemyAI.AllEnemies.Count);
foreach (var e in EnemyAI.AllEnemies) sb.AppendLine("  activeEnemy " + e.name + " state=" + e.CurrentState + " enabled=" + e.enabled);

var melee = allScene.Where(e => e != null && e != medic && e != victim && !e.IsMedic && !e.IsCrippled && e.TacticalTick == null && e.name.StartsWith("Enemy_Melete")).Take(2).ToArray();
var a = melee[0]; var b = melee[1];
sb.AppendLine("a=" + a.name + " b=" + b.name);
foreach (var e in new[] { a, b })
{
    if (!e.enabled) e.enabled = true;
    e.RescueBusy = false; e.RescueTick = null;
    var ag = e.GetComponent<NavMeshAgent>();
    if (ag != null && ag.isOnNavMesh) { ag.isStopped = true; ag.ResetPath(); }
    SetF(e, "enableRandomPatrol", false);
    SetF(e, "lockStateFromInspector", true);
    SetF(e, "state", EnemyState.Idle);
}
player.transform.position = new Vector3(a.transform.position.x + 60f, a.transform.position.y, a.transform.position.z);
var agB = b.GetComponent<NavMeshAgent>();
if (agB != null && agB.isOnNavMesh) agB.Warp(a.transform.position + a.transform.right * 3f);
a.transform.rotation = Quaternion.identity;
b.transform.rotation = Quaternion.Euler(0, 180, 0);
SetF(banter, "minCooldown", 0.15f); SetF(banter, "maxCooldown", 0.15f);
SetF(banter, "minGlanceDuration", 1.2f); SetF(banter, "maxGlanceDuration", 1.2f);
SetF(banter, "minGlanceInterval", 0.2f); SetF(banter, "maxGlanceInterval", 0.2f);
await Task.Delay(300);
sb.AppendLine("pre: pairCount=" + banter.ActivePairCount + " playerDistA=" + Vector3.Distance(player.transform.position, a.transform.position).ToString("F1"));
for (int i = 0; i < 60; i++)
{
    await Task.Delay(100);
    var sa = a.Sensor; var sb2 = b.Sensor;
    sb.AppendLine("t=" + ((i + 1) * 0.1f).ToString("F1")
        + " pairs=" + banter.ActivePairCount + " glance=" + banter.GlancingCount + " cues=" + banter.VisibleCueCount
        + " triggers=" + EnemyIdleBanterController.TotalBanterTriggers
        + " aState=" + a.CurrentState + " aStopped=" + a.GetComponent<NavMeshAgent>().isStopped
        + " aVel=" + a.GetComponent<NavMeshAgent>().velocity.magnitude.ToString("F2")
        + " aDist=" + Vector3.Distance(a.transform.position, b.transform.position).ToString("F2")
        + " aTgt=" + (sa.CurrentTarget != null ? sa.CurrentTarget.name : "null")
        + " aLos=" + sa.HasLineOfSight + " aDtp=" + (sa.DistanceToPlayer > 1e30f ? "inf" : sa.DistanceToPlayer.ToString("F1"))
        + " aGren=" + sa.HasGrenadeThreat
        + " aCrippled=" + a.IsCrippled + " aBusy=" + a.RescueBusy + " aTick=" + (a.RescueTick != null)
        + " aTac=" + (a.TacticalTick != null));
}
foreach (var m in savedMates) if (m != null) m.enabled = true;
Time.timeScale = savedTS;
return sb.ToString();
