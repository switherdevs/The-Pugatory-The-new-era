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
var medic = allScene.First(e => e.name == "Enemy_Medic_1");
var medicCtrl = medic.GetComponent<EnemyMedicController>();
var victim = allScene.First(e => e != null && !e.IsMedic && e.name.StartsWith("Enemy_TamXa"));
var vAgent = victim.GetComponent<NavMeshAgent>();
var victimHealth = victim.GetComponent<HealthSystem>();
var rescue = UnityEngine.Object.FindFirstObjectByType<EnemyCrippledRescueController>();

foreach (var e in allScene)
{
    if (e == null) continue;
    if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan();
    e.RescueBusy = false; e.RescueTick = null;
    if (!e.enabled && !e.IsDead) e.enabled = true;
    var hr = e.GetComponent<EnemyHealRetreatController>(); if (hr != null) hr.enabled = false;
    var wc = e.GetComponent<EnemyWallClimber>(); if (wc != null) wc.enabled = false;
}
if (rescue != null) rescue.enabled = false;
await Task.Delay(200);

// ============================ MEDIC RE-ACQUIRE ============================
sb.AppendLine("=== MEDIC REACQUIRE ===");
foreach (var e in allScene)
{
    if (e == medic || e == victim) continue;
    if (e.enabled) e.enabled = false;
}
medic.enabled = true; medicCtrl.enabled = true; victim.enabled = true;
player.transform.position = victim.transform.position + new Vector3(200f, 0f, 0f);
SetF(medic, "enableRandomPatrol", false); SetF(medic, "lockStateFromInspector", true); SetF(medic, "state", EnemyState.Idle);
SetF(victim, "enableRandomPatrol", false); SetF(victim, "lockStateFromInspector", true); SetF(victim, "state", EnemyState.Idle);
SetF(medicCtrl, "channelDuration", 0.8f);

Func<Task> MakeVictimCrippled = async () =>
{
    victim.BodyStatus.KhoiPhucGayChan();
    victim.BodyStatus.ApDungGayChan();
    SetF(victimHealth, "mauHienTai", Mathf.Min(20f, victimHealth.MauToiDa * 0.2f));
    victim.RescueBusy = false;
    victim.RescueTick = null;
    if (vAgent != null && vAgent.isOnNavMesh) vAgent.Warp(medic.transform.position + medic.transform.right * 1.6f);
    await Task.Delay(60);
};

for (int round = 0; round < 2; round++)
{
    await MakeVictimCrippled();
    int r0 = EnemyMedicController.TotalRestores;
    float t0 = Time.time;
    while (Time.time - t0 < 6f && EnemyMedicController.TotalRestores == r0) await Task.Delay(50);
    sb.AppendLine("round=" + round
        + " restores=" + EnemyMedicController.TotalRestores
        + " elapsed=" + (Time.time - t0).ToString("F2")
        + " medicPhase=" + GetF(medicCtrl, "phase")
        + " victimCrippled=" + victim.BodyStatus.DangBiGayChan
        + " victimRescueBusy=" + victim.RescueBusy
        + " vStopped=" + vAgent.isStopped + " vSpeed=" + vAgent.speed.ToString("F2")
        + " vOnMesh=" + vAgent.isOnNavMesh
        + " victimEnabled=" + victim.enabled
        + " dist=" + Vector3.Distance(medic.transform.position, victim.transform.position).ToString("F1")
        + " victimInAll=" + EnemyAI.AllEnemies.Contains(victim)
        + " medicEnabled=" + medic.enabled + " ctrlEnabled=" + medicCtrl.enabled
        + " medicInAll=" + EnemyAI.AllEnemies.Contains(medic));
}

// ============================ DRAG ============================
sb.AppendLine("=== DRAG INSTRUMENTED ===");
medic.enabled = false; medicCtrl.enabled = false;
foreach (var e in allScene) { if (e != null && !e.IsDead) e.enabled = true; }
await Task.Delay(150);
foreach (var e in allScene)
{
    if (e == null || e.IsMedic) continue;
    var hr = e.GetComponent<EnemyHealRetreatController>(); if (hr != null) hr.enabled = false;
    var wc = e.GetComponent<EnemyWallClimber>(); if (wc != null) wc.enabled = false;
}
await MakeVictimCrippled();
var rescuer = allScene.Where(e => e != null && e != victim && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_Melete"))
    .OrderBy(e => Vector3.Distance(e.transform.position, victim.transform.position)).First();
if (vAgent.isOnNavMesh) vAgent.Warp(rescuer.transform.position + rescuer.transform.right * 1.6f);
var rAgent = rescuer.GetComponent<NavMeshAgent>();
sb.AppendLine("victim=" + victim.name + " pos=" + victim.transform.position.ToString("F2")
    + " rescuer=" + rescuer.name + " pos=" + rescuer.transform.position.ToString("F2")
    + " rOnMesh=" + rAgent.isOnNavMesh + " rStopped=" + rAgent.isStopped + " rSpeed=" + rAgent.speed.ToString("F2")
    + " rTactical=" + (rescuer.TacticalTick != null) + " rCover=" + (rescuer.CoverController != null));
if (rescue != null) { rescue.enabled = true; SetF(rescue, "logRescueEvents", true); }

for (int i = 0; i < 40; i++)
{
    string state = rescue.DescribeState().Replace("\n", " ").Replace("  ", " ");
    var mover = rescuer.Mover;
    sb.AppendLine("t=" + (i * 0.1f).ToString("F1")
        + " pair=[" + state.Trim() + "]"
        + " rPos=" + rescuer.transform.position.ToString("F1")
        + " rStopped=" + rAgent.isStopped + " rHasPath=" + rAgent.hasPath + " rRemain=" + rAgent.remainingDistance.ToString("F1")
        + " rTactical=" + (rescuer.TacticalTick != null)
        + " vPos=" + victim.transform.position.ToString("F1")
        + " vTick=" + (victim.RescueTick != null) + " vBusy=" + victim.RescueBusy
        + " vStopped=" + vAgent.isStopped + " vUpdatePos=" + vAgent.updatePosition);
    await Task.Delay(100);
}
if (rescue != null) { rescue.enabled = false; SetF(rescue, "logRescueEvents", false); }
Time.timeScale = savedTS > 0 ? savedTS : 1f;
return sb.ToString();
