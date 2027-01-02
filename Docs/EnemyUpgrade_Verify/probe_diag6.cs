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
var allScene = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
    .Where(e => e != null && e.gameObject.scene.IsValid()).ToArray();
var victim = allScene.FirstOrDefault(e => e != null && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
var vHealth = victim.GetComponent<HealthSystem>();
var vStatus = victim.BodyStatus;
var vAgent = victim.GetComponent<NavMeshAgent>();
sb.AppendLine("medic=" + medic.name + " @" + medic.transform.position.ToString("F1") + " ctrlEnabled=" + medicCtrl.enabled);
sb.AppendLine("victim=" + victim.name + " @" + victim.transform.position.ToString("F1"));

// disable everything else
var savedMates = new List<SquadTeammate>();
foreach (var m in UnityEngine.Object.FindObjectsByType<SquadTeammate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
{ if (m != null && m.enabled) { m.enabled = false; savedMates.Add(m); } }
foreach (var e in allScene) { if (e == null || e == medic || e == victim) continue; if (e.enabled) e.enabled = false; }
if (!medic.enabled) medic.enabled = true;
if (!victim.enabled) victim.enabled = true;

sb.AppendLine("--- F1.12 repro ---");
if (medicCtrl.enabled) { medicCtrl.enabled = false; medicCtrl.enabled = true; }
vStatus.KhoiPhucGayChan();
vStatus.ApDungGayChan();
SetF(vHealth, "mauHienTai", Mathf.Min(20f, vHealth.MauToiDa * 0.2f));
victim.RescueBusy = false; victim.RescueTick = null;
SetF(medicCtrl, "channelDuration", 30f);
if (vAgent != null && vAgent.isOnNavMesh) vAgent.Warp(medic.transform.position + medic.transform.right * 1.6f);
for (int i = 0; i < 24; i++)
{
    await Task.Delay(50);
    sb.AppendLine("t=" + ((i + 1) * 0.05f).ToString("F2") + " channeling=" + medicCtrl.IsChanneling
        + " visible=" + medicCtrl.ChannelIndicatorVisible
        + " prog=" + medicCtrl.ChannelProgress.ToString("F2")
        + " phase=" + GetF(medicCtrl, "phase")
        + " victimBusy=" + victim.RescueBusy + " victimCrippled=" + victim.IsCrippled
        + " victimActive=" + victim.isActiveAndEnabled + " victimDead=" + vHealth.DaChet
        + " medicEnabled=" + medic.enabled + " ctrlEnabled=" + medicCtrl.enabled
        + " curVictim=" + (medicCtrl.CurrentVictim != null ? medicCtrl.CurrentVictim.name : "null")
        + " dist=" + Vector3.Distance(medic.transform.position, victim.transform.position).ToString("F2"));
}

sb.AppendLine("--- F2.14a repro ---");
medicCtrl.enabled = false; medic.enabled = false;
vStatus.KhoiPhucGayChan();
SetF(vHealth, "mauHienTai", vHealth.MauToiDa);
vStatus.ApDungGayChan();
victim.RescueBusy = false; victim.RescueTick = null;
var rescuer = allScene.Where(e => e != null && e != medic && e != victim && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_Melete"))
    .OrderBy(e => Vector3.Distance(e.transform.position, medic.transform.position)).First();
if (!rescuer.enabled) rescuer.enabled = true;
var player = GameObject.FindGameObjectWithTag("Player");
sb.AppendLine("rescuer=" + rescuer.name + " @" + rescuer.transform.position.ToString("F1")
    + " fwd=" + rescuer.transform.forward.ToString("F2"));
var rs = rescuer.Sensor;
sb.AppendLine("sensor: detectionRange=" + rs.DetectionRange + " eye=" + rs.EyeHeight
    + " distToPlayer=" + rs.DistanceToPlayer.ToString("F2")
    + " currentTarget=" + (rs.CurrentTarget != null ? rs.CurrentTarget.name : "null")
    + " los=" + rs.HasLineOfSight);
var rsSrc = rs.GetType();
sb.AppendLine("visionCone=" + GetF(rs, "useVisionCone") + " angle=" + GetF(rs, "visionAngle")
    + " vCone=" + GetF(rs, "useVerticalVisionCone") + " vAngle=" + GetF(rs, "verticalVisionAngle")
    + " senseInterval=" + GetF(rs, "senseInterval"));
if (vAgent != null && vAgent.isOnNavMesh) vAgent.Warp(rescuer.transform.position + rescuer.transform.right * 1.6f);
Vector3 rp0 = rescuer.transform.position;
player.transform.position = new Vector3(rp0.x + 14f, rp0.y, rp0.z);
rescuer.transform.rotation = Quaternion.LookRotation(new Vector3(player.transform.position.x - rp0.x, 0f, player.transform.position.z - rp0.z).normalized);
sb.AppendLine("player moved to " + player.transform.position.ToString("F2") + " (rescuer @" + rp0.ToString("F2") + ")");
for (int i = 0; i < 20; i++)
{
    await Task.Delay(100);
    Vector3 origin = rescuer.transform.position + Vector3.up * rs.EyeHeight;
    Vector3 target = player.transform.position + Vector3.up * (rs.EyeHeight * 0.5f);
    Vector3 to = target - origin;
    bool blocked = Physics.Raycast(origin, to.normalized, to.magnitude, rs.ObstacleMask, QueryTriggerInteraction.Ignore);
    RaycastHit hit;
    string hitName = "none";
    if (Physics.Raycast(origin, to.normalized, out hit, to.magnitude, rs.ObstacleMask, QueryTriggerInteraction.Ignore)) hitName = hit.collider.name;
    sb.AppendLine("t=" + ((i + 1) * 0.1f).ToString("F1") + " dist=" + rs.DistanceToPlayer.ToString("F2")
        + " target=" + (rs.CurrentTarget != null ? rs.CurrentTarget.name : "null")
        + " los=" + rs.HasLineOfSight + " rayBlocked=" + blocked + " hit=" + hitName
        + " playerActive=" + player.gameObject.activeInHierarchy
        + " rescuerEnabled=" + rescuer.enabled + " sensorEnabled=" + rs.enabled
        + " state=" + rescuer.CurrentState);
}

foreach (var m in savedMates) if (m != null) m.enabled = true;
Time.timeScale = savedTS;
return sb.ToString();
