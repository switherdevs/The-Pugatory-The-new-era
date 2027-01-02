using UnityEngine;
using UnityEngine.AI;
using System;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;

var sb = new StringBuilder();
Func<object, string, object> GetF = (o, n) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
Action<object, string, object> SetF = (o, n, v) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(o, v);

float savedTS = Time.timeScale; Time.timeScale = 1f;
var player = GameObject.FindGameObjectWithTag("Player");
var allScene = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
    .Where(e => e != null && e.gameObject.scene.IsValid()).ToArray();
foreach (var e in allScene)
{
    if (e == null) continue;
    if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan();
    e.RescueBusy = false; e.RescueTick = null;
    if (!e.enabled && !e.IsDead) e.enabled = true;
    var hr = e.GetComponent<EnemyHealRetreatController>(); if (hr != null) hr.enabled = false;
    var wc = e.GetComponent<EnemyWallClimber>(); if (wc != null) wc.enabled = false;
}
var rescue = UnityEngine.Object.FindFirstObjectByType<EnemyCrippledRescueController>();
if (rescue != null) rescue.enabled = false;
await Task.Delay(250);

// ---------------- BANTER ----------------
var banter = EnemyIdleBanterController.Instance;
var medics = allScene.Where(e => e.IsMedic).ToArray();
foreach (var m in medics) m.enabled = false;
var melee = allScene.Where(e => !e.IsMedic && e.TacticalTick == null && e.name.StartsWith("Enemy_Melete")).Take(2).ToArray();
var a = melee[0]; var b = melee[1];
foreach (var e in allScene)
{
    if (e == a || e == b) continue;
    if (e.enabled) e.enabled = false;
}
foreach (var e in new[] { a, b })
{
    if (!e.enabled) e.enabled = true;
    e.RescueBusy = false; e.RescueTick = null;
    var ag = e.GetComponent<NavMeshAgent>();
    if (ag != null && ag.isOnNavMesh) { ag.isStopped = true; ag.ResetPath(); }
    SetF(e, "enableRandomPatrol", false);
    SetF(e, "state", EnemyState.Idle);
}
player.transform.position = a.transform.position + new Vector3(200f, 0f, 0f);
var agB = b.GetComponent<NavMeshAgent>();
if (agB != null && agB.isOnNavMesh) agB.Warp(a.transform.position + a.transform.right * 3f);
a.transform.rotation = Quaternion.identity;
b.transform.rotation = Quaternion.Euler(0, 180, 0);
SetF(banter, "minCooldown", 0.15f); SetF(banter, "maxCooldown", 0.15f);
SetF(banter, "minGlanceDuration", 1.4f); SetF(banter, "maxGlanceDuration", 1.4f);
SetF(banter, "minGlanceInterval", 0.2f); SetF(banter, "maxGlanceInterval", 0.2f);

sb.AppendLine("=== BANTER ===");
sb.AppendLine("playerDistA=" + Vector3.Distance(player.transform.position, a.transform.position).ToString("F1")
    + " sensorTarget=" + (a.Sensor.CurrentTarget != null ? a.Sensor.CurrentTarget.name : "null")
    + " los=" + a.Sensor.HasLineOfSight + " grenade=" + a.Sensor.HasGrenadeThreat
    + " distToPlayer=" + a.Sensor.DistanceToPlayer.ToString("F1"));
for (int i = 0; i < 12; i++)
{
    var cues = a.GetComponentsInChildren<Transform>(true).Where(t => t.name == "BanterCue").ToArray();
    var tm = a.GetComponentsInChildren<TextMesh>(true).ToArray();
    sb.AppendLine("  t=" + (i * 0.25f).ToString("F2")
        + " pairs=" + banter.ActivePairCount + " glancing=" + banter.GlancingCount + " visibleCues=" + banter.VisibleCueCount
        + " cueObjs=" + cues.Length + " active=" + cues.Count(c => c.gameObject.activeInHierarchy)
        + " localPos=" + (cues.Length > 0 ? cues[0].localPosition.ToString() : "-")
        + " textMesh=" + tm.Length
        + " text=" + (tm.Length > 0 ? "\"" + tm[0].text + "\" font=" + (tm[0].font != null ? tm[0].font.name : "NULL") + " csize=" + tm[0].characterSize : "-")
        + " bubble=" + (cues.Length > 0 && cues[0].childCount > 0 ? cues[0].GetChild(0).name + "/" + (cues[0].GetChild(0).GetComponent<Renderer>() != null && cues[0].GetChild(0).GetComponent<Renderer>().sharedMaterial != null ? cues[0].GetChild(0).GetComponent<Renderer>().sharedMaterial.shader.name : "null") : "-"));
    await Task.Delay(250);
}

// ---------------- DRAG ----------------
sb.AppendLine("=== DRAG ===");
foreach (var e in allScene) { if (e != null && !e.IsDead) e.enabled = true; }
foreach (var m in medics) m.enabled = false;
await Task.Delay(200);
var victim = allScene.First(e => !e.IsMedic && e.name.StartsWith("Enemy_TamXa"));
var vAgent = victim.GetComponent<NavMeshAgent>();
var vStatus = victim.BodyStatus;
vStatus.KhoiPhucGayChan();
bool applied = vStatus.ApDungGayChan();
sb.AppendLine("victim=" + victim.name + " crippleApplied=" + applied + " DangBiGayChan=" + vStatus.DangBiGayChan
    + " bodyEnabled=" + vStatus.enabled + " aiEnabled=" + victim.enabled + " onNavMesh=" + vAgent.isOnNavMesh);
var rescuer = allScene.Where(e => e != null && e != victim && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_Melete"))
    .OrderBy(e => Vector3.Distance(e.transform.position, victim.transform.position)).First();
rescuer.enabled = true;
sb.AppendLine("rescuer=" + rescuer.name + " dist=" + Vector3.Distance(rescuer.transform.position, victim.transform.position).ToString("F1"));
if (vAgent.isOnNavMesh) vAgent.Warp(rescuer.transform.position + rescuer.transform.right * 1.6f);
victim.RescueBusy = false; victim.RescueTick = null;
if (rescue != null) rescue.enabled = true;
sb.AppendLine("rescue enabled=" + (rescue != null && rescue.enabled) + " maxPairDistance=" + (rescue != null ? GetF(rescue, "maxPairDistance").ToString() : "-"));
for (int i = 0; i < 14; i++)
{
    sb.AppendLine("  t=" + (i * 0.5f).ToString("F1")
        + " rescue=[" + rescue.DescribeState() + "]"
        + " victimPos=" + victim.transform.position.ToString("F2")
        + " speed=" + vAgent.speed.ToString("F2") + " stopped=" + vAgent.isStopped + " hasPath=" + vAgent.hasPath
        + " crippled=" + vStatus.DangBiGayChan + " aiEnabled=" + victim.enabled
        + " rescueTick=" + (victim.RescueTick != null) + " rescueBusy=" + victim.RescueBusy
        + " state=" + victim.CurrentState);
    await Task.Delay(500);
}
if (rescue != null) rescue.enabled = false;
vStatus.KhoiPhucGayChan();
Time.timeScale = savedTS > 0 ? savedTS : 1f;
return sb.ToString();
