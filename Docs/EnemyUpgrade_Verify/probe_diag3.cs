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
var savedPlayerPos = player.transform.position;
var allScene = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
    .Where(e => e != null && e.gameObject.scene.IsValid()).ToArray();
var medic = allScene.First(e => e.name == "Enemy_Medic_1");
var medicCtrl = medic.GetComponent<EnemyMedicController>();
var rescue = UnityEngine.Object.FindFirstObjectByType<EnemyCrippledRescueController>();
if (rescue != null) rescue.enabled = false;

foreach (var e in allScene)
{
    if (e == null) continue;
    if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan();
    e.RescueBusy = false; e.RescueTick = null;
    if (!e.enabled && !e.IsDead) e.enabled = true;
    var hr = e.GetComponent<EnemyHealRetreatController>(); if (hr != null) hr.enabled = false;
    var wc = e.GetComponent<EnemyWallClimber>(); if (wc != null) wc.enabled = false;
}
await Task.Delay(200);
var all = EnemyAI.AllEnemies.ToArray();
var victim = all.First(e => e != null && e.enabled && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
var victimHealth = victim.GetComponent<HealthSystem>();
var victimStatus = victim.BodyStatus;
var vAgent = victim.GetComponent<NavMeshAgent>();
var beacon = medic.gameObject.GetComponentsInChildren<Transform>(true).First(t => t.name == "MedicChannelBeacon");

// ============ 1) F1.15: hit abort + re-acquire ============
sb.AppendLine("=== F1.15 HIT ABORT ===");
foreach (var e in all) { if (e != medic && e != victim && e.enabled) e.enabled = false; }
medic.enabled = true; medicCtrl.enabled = true;
victimStatus.KhoiPhucGayChan(); victimStatus.ApDungGayChan();
SetF(victimHealth, "mauHienTai", Mathf.Min(20f, victimHealth.MauToiDa * 0.2f));
SetF(medicCtrl, "channelDuration", 30f);
if (vAgent.isOnNavMesh) vAgent.Warp(medic.transform.position + medic.transform.right * 1.6f);
float t0 = Time.time;
while (Time.time - t0 < 6f && !medicCtrl.IsChanneling) await Task.Delay(50);
await Task.Delay(200);
sb.AppendLine("before abort: channeling=" + medicCtrl.IsChanneling + " visible=" + medicCtrl.ChannelIndicatorVisible
    + " beaconActive=" + beacon.gameObject.activeInHierarchy + " phase=" + GetF(medicCtrl, "phase")
    + " playerDist=" + Vector3.Distance(player.transform.position, victim.transform.position).ToString("F1")
    + " medicTarget=" + (medic.Sensor.CurrentTarget != null ? medic.Sensor.CurrentTarget.name : "null")
    + " victimTarget=" + (victim.Sensor.CurrentTarget != null ? victim.Sensor.CurrentTarget.name : "null"));
int aborts0 = EnemyMedicController.TotalAborts;
victimStatus.ThongBaoAIKhiBiDanh(null);
for (int i = 0; i < 10; i++)
{
    await Task.Delay(60);
    sb.AppendLine("  +" + ((i + 1) * 60) + "ms phase=" + GetF(medicCtrl, "phase")
        + " channeling=" + medicCtrl.IsChanneling + " visible=" + medicCtrl.ChannelIndicatorVisible
        + " beaconActive=" + beacon.gameObject.activeInHierarchy
        + " progress=" + medicCtrl.ChannelProgress.ToString("F2")
        + " aborts=" + EnemyMedicController.TotalAborts + " restores=" + EnemyMedicController.TotalRestores
        + " victimCrippled=" + victimStatus.DangBiGayChan + " rescueBusy=" + victim.RescueBusy);
}
// keep watching to see whether it re-channels
await Task.Delay(500);
sb.AppendLine("  +1100ms phase=" + GetF(medicCtrl, "phase") + " visible=" + medicCtrl.ChannelIndicatorVisible
    + " progress=" + medicCtrl.ChannelProgress.ToString("F2") + " aborts=" + EnemyMedicController.TotalAborts);

// ============ 2) F2.13: restore path ============
sb.AppendLine("=== F2.13 RESTORE ===");
int restores0 = EnemyMedicController.TotalRestores;
victimStatus.KhoiPhucGayChan();
await Task.Delay(120);
sb.AppendLine("after KhoiPhucGayChan: crippled=" + victimStatus.DangBiGayChan + " stopped=" + vAgent.isStopped
    + " speed=" + vAgent.speed.ToString("F2") + " onMesh=" + vAgent.isOnNavMesh + " state=" + victim.CurrentState);
medic.enabled = true; medicCtrl.enabled = true;
await Task.Delay(150);
victimStatus.KhoiPhucGayChan(); victimStatus.ApDungGayChan();
SetF(victimHealth, "mauHienTai", Mathf.Min(20f, victimHealth.MauToiDa * 0.2f));
victim.RescueBusy = false; victim.RescueTick = null;
SetF(medicCtrl, "channelDuration", 0.8f);
if (vAgent.isOnNavMesh) vAgent.Warp(medic.transform.position + medic.transform.right * 1.6f);
float t1 = Time.time;
while (Time.time - t1 < 6f && !medicCtrl.IsChanneling) await Task.Delay(50);
sb.AppendLine("channeling=" + medicCtrl.IsChanneling + " after=" + (Time.time - t1).ToString("F2")
    + " phase=" + GetF(medicCtrl, "phase")
    + " dist=" + Vector3.Distance(medic.transform.position, victim.transform.position).ToString("F2")
    + " medicOnMesh=" + medic.GetComponent<NavMeshAgent>().isOnNavMesh
    + " victimOnMesh=" + vAgent.isOnNavMesh);
float t2 = Time.time;
while (Time.time - t2 < 6f && EnemyMedicController.TotalRestores == restores0) await Task.Delay(50);
sb.AppendLine("restores=" + EnemyMedicController.TotalRestores + " delta=" + (EnemyMedicController.TotalRestores - restores0)
    + " crippled=" + victimStatus.DangBiGayChan + " stopped=" + vAgent.isStopped
    + " speed=" + vAgent.speed.ToString("F2") + " onMesh=" + vAgent.isOnNavMesh
    + " phase=" + GetF(medicCtrl, "phase") + " victimRescueBusy=" + victim.RescueBusy
    + " medicEnabled=" + medic.enabled + " ctrlEnabled=" + medicCtrl.enabled
    + " medicActiveCount=" + EnemyMedicController.ActiveMedicCount);

// ============ 3) F3: banter cue ============
sb.AppendLine("=== F3 BANTER CUE ===");
victimStatus.KhoiPhucGayChan();
medic.enabled = false; medicCtrl.enabled = false; victim.enabled = false;
await Task.Delay(120);
var banter = EnemyIdleBanterController.Instance;
var melee = all.Where(e => e != null && e != medic && e != victim && !e.IsMedic && !e.IsCrippled && e.TacticalTick == null && e.name.StartsWith("Enemy_Melete")).Take(2).ToArray();
var a = melee[0]; var b = melee[1];
foreach (var e in new[] { a, b })
{
    if (!e.enabled) e.enabled = true;
    e.RescueBusy = false; e.RescueTick = null;
    var ag = e.GetComponent<NavMeshAgent>();
    if (ag != null && ag.isOnNavMesh) { ag.isStopped = true; ag.ResetPath(); }
    SetF(e, "enableRandomPatrol", false);
    SetF(e, "state", EnemyState.Idle);
}
player.transform.position = new Vector3(a.transform.position.x + 60f, a.transform.position.y, a.transform.position.z);
var agB = b.GetComponent<NavMeshAgent>();
bool warpOk = agB != null && agB.isOnNavMesh && agB.Warp(a.transform.position + a.transform.right * 3f);
a.transform.rotation = Quaternion.identity;
b.transform.rotation = Quaternion.Euler(0, 180, 0);
SetF(banter, "minCooldown", 0.15f); SetF(banter, "maxCooldown", 0.15f);
SetF(banter, "minGlanceDuration", 1.2f); SetF(banter, "maxGlanceDuration", 1.2f);
SetF(banter, "minGlanceInterval", 0.2f); SetF(banter, "maxGlanceInterval", 0.2f);
sb.AppendLine("a=" + a.name + " b=" + b.name + " warpOk=" + warpOk + " dist=" + Vector3.Distance(a.transform.position, b.transform.position).ToString("F2")
    + " aState=" + a.CurrentState + " bState=" + b.CurrentState
    + " aTactical=" + (a.TacticalTick != null) + " bTactical=" + (b.TacticalTick != null)
    + " aGrenade=" + a.Sensor.HasGrenadeThreat + " aLos=" + a.Sensor.HasLineOfSight
    + " aDist=" + a.Sensor.DistanceToPlayer.ToString("F1"));
float tG = Time.time;
while (Time.time - tG < 3f && banter.ActivePairCount < 1) await Task.Delay(50);
sb.AppendLine("pairs=" + banter.ActivePairCount + " after=" + (Time.time - tG).ToString("F2"));
if (banter.ActivePairCount > 0)
{
    float tC = Time.time;
    while (Time.time - tC < 2.5f && banter.VisibleCueCount == 0) await Task.Delay(30);
    for (int i = 0; i < 10; i++)
    {
        var cueA = a.GetComponentsInChildren<Transform>(true).Where(t => t.name == "BanterCue").ToArray();
        var tm = cueA.Length > 0 ? cueA[0].GetComponentsInChildren<TextMesh>(true) : new TextMesh[0];
        sb.AppendLine("  i=" + i + " cues=" + banter.VisibleCueCount + " glancing=" + banter.GlancingCount
            + " cueCount=" + cueA.Length
            + " active=" + (cueA.Length > 0 && cueA[0].gameObject.activeInHierarchy)
            + " localPos=" + (cueA.Length > 0 ? cueA[0].localPosition.ToString("F3") : "-")
            + " rot=" + (cueA.Length > 0 ? cueA[0].rotation.eulerAngles.ToString("F0") : "-")
            + " childCount=" + (cueA.Length > 0 ? cueA[0].childCount : -1)
            + " textMesh=" + tm.Length
            + " text=" + (tm.Length > 0 ? "\"" + tm[0].text + "\"" : "-")
            + " font=" + (tm.Length > 0 && tm[0].font != null ? tm[0].font.name : "NULL")
            + " renderer=" + (tm.Length > 0 && tm[0].GetComponent<Renderer>() != null ? tm[0].GetComponent<Renderer>().isVisible.ToString() : "-"));
        await Task.Delay(100);
    }
}
player.transform.position = savedPlayerPos;
Time.timeScale = savedTS > 0 ? savedTS : 1f;
return sb.ToString();
