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
}
await Task.Delay(200);

// ---- BANTER CUE PROBE ----
var banter = EnemyIdleBanterController.Instance;
var melee = EnemyAI.AllEnemies.Where(e => e != null && !e.IsMedic && e.TacticalTick == null && e.name.StartsWith("Enemy_Melete")).Take(2).ToArray();
var a = melee[0]; var b = melee[1];
foreach (var e in allScene)
{
    if (e == null || e == a || e == b) continue;
    if (e.enabled) e.enabled = false;
}
foreach (var e in new[] { a, b })
{
    e.RescueBusy = false; e.RescueTick = null;
    var ag = e.GetComponent<NavMeshAgent>();
    if (ag != null && ag.isOnNavMesh) { ag.isStopped = true; ag.ResetPath(); }
    SetF(e, "enableRandomPatrol", false);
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

float t0 = Time.time;
while (Time.time - t0 < 3f && banter.VisibleCueCount == 0) await Task.Delay(30);
sb.AppendLine("BANTER pair=" + banter.ActivePairCount + " glancing=" + banter.GlancingCount + " cues=" + banter.VisibleCueCount);

for (int sample = 0; sample < 8; sample++)
{
    var cues = a.GetComponentsInChildren<Transform>(true).Where(t => t.name == "BanterCue").ToArray();
    var tm = a.GetComponentsInChildren<TextMesh>(true).ToArray();
    sb.AppendLine("  sample" + sample
        + " cueObjs=" + cues.Length
        + " active=" + cues.Count(c => c.gameObject.activeInHierarchy)
        + " localPos=" + (cues.Length > 0 ? cues[0].localPosition.ToString() : "none")
        + " worldPos=" + (cues.Length > 0 ? cues[0].position.ToString() : "none")
        + " rot=" + (cues.Length > 0 ? cues[0].rotation.eulerAngles.ToString() : "none")
        + " textMesh=" + tm.Length
        + " text=" + (tm.Length > 0 ? "\"" + tm[0].text + "\" font=" + (tm[0].font != null ? tm[0].font.name : "NULL") : "-")
        + " children=" + (cues.Length > 0 ? cues[0].childCount : -1)
        + " bubble=" + (cues.Length > 0 && cues[0].childCount > 0 ? cues[0].GetChild(0).name + " mat=" + (cues[0].GetChild(0).GetComponent<Renderer>() != null && cues[0].GetChild(0).GetComponent<Renderer>().sharedMaterial != null ? cues[0].GetChild(0).GetComponent<Renderer>().sharedMaterial.shader.name : "null") : "-"));
    await Task.Delay(120);
}

// grenade abort
var g2 = new GameObject("TestGrenade3");
g2.transform.position = a.transform.position + Vector3.up * 0.5f;
var gcol2 = g2.AddComponent<SphereCollider>(); gcol2.radius = 0.4f;
await Task.Delay(250);
sb.AppendLine("AFTER GRENADE pairs=" + banter.ActivePairCount + " cues=" + banter.VisibleCueCount
    + " cueObjsUnderA=" + a.GetComponentsInChildren<Transform>(true).Count(t => t.name == "BanterCue")
    + " activeUnderA=" + a.GetComponentsInChildren<Transform>(true).Count(t => t.name == "BanterCue" && t.gameObject.activeInHierarchy)
    + " sensorGrenade=" + (a.Sensor != null && a.Sensor.HasGrenadeThreat));
UnityEngine.Object.Destroy(g2);
await Task.Delay(150);

// ---- DRAG PROBE ----
var rescue = UnityEngine.Object.FindFirstObjectByType<EnemyCrippledRescueController>();
sb.AppendLine("RESCUE comp=" + (rescue != null) + " enabled=" + (rescue != null && rescue.enabled) + " state=" + (rescue != null ? rescue.DescribeState() : "-"));
var victim = allScene.First(e => e != null && !e.IsMedic && e.name.StartsWith("Enemy_TamXa"));
victim.enabled = true;
victim.BodyStatus.KhoiPhucGayChan();
victim.BodyStatus.ApDungGayChan();
victim.RescueBusy = false;
victim.RescueTick = null;
var rescuer = allScene.Where(e => e != null && e != victim && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_Melete"))
    .OrderBy(e => Vector3.Distance(e.transform.position, victim.transform.position)).First();
rescuer.enabled = true;
var vAgent = victim.GetComponent<NavMeshAgent>();
sb.AppendLine("victim=" + victim.name + " pos=" + victim.transform.position + " onNavMesh=" + vAgent.isOnNavMesh);
sb.AppendLine("rescuer=" + rescuer.name + " pos=" + rescuer.transform.position);
if (vAgent.isOnNavMesh)
{
    bool ok = vAgent.Warp(rescuer.transform.position + rescuer.transform.right * 1.6f);
    sb.AppendLine("warp ok=" + ok + " newPos=" + victim.transform.position + " distToRescuer=" + Vector3.Distance(victim.transform.position, rescuer.transform.position));
}
if (rescue != null) rescue.enabled = true;
float tR = Time.time;
while (Time.time - tR < 8f && (rescue == null || rescue.ActiveDragCount == 0))
{
    await Task.Delay(100);
}
sb.AppendLine("AFTER WAIT t=" + (Time.time - tR).ToString("F2") + " state=" + rescue.DescribeState()
    + " victimPos=" + victim.transform.position + " rescueTick=" + (victim.RescueTick != null) + " rescueBusy=" + victim.RescueBusy
    + " vIsStopped=" + vAgent.isStopped + " vSpeed=" + vAgent.speed);

if (rescue != null) rescue.enabled = false;
victim.RescueTick = null; victim.RescueBusy = false;
victim.BodyStatus.KhoiPhucGayChan();
Time.timeScale = savedTS > 0 ? savedTS : 1f;
return sb.ToString();
