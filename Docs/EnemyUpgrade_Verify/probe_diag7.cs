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
var rescue = UnityEngine.Object.FindFirstObjectByType<EnemyCrippledRescueController>();
bool rescueWasEnabled = rescue != null && rescue.enabled;
if (rescue != null) rescue.enabled = false;
foreach (var e in allScene) { if (e == null) continue; e.RescueTick = null; e.RescueBusy = false; }
await Task.Delay(200);

var all = EnemyAI.AllEnemies.ToArray();
var victim = all.First(e => e != null && e.enabled && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
var player = GameObject.FindGameObjectWithTag("Player");
var vHealth = victim.GetComponent<HealthSystem>();
var vStatus = victim.BodyStatus;
var vAgent = victim.GetComponent<NavMeshAgent>();

var savedMates = new List<SquadTeammate>();
foreach (var m in UnityEngine.Object.FindObjectsByType<SquadTeammate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
{ if (m != null && m.enabled) { m.enabled = false; savedMates.Add(m); } }
foreach (var e in all) { if (e == null || e == medic || e == victim) continue; if (e.enabled) e.enabled = false; }

medicCtrl.enabled = false;
medic.enabled = false;
SetF(vHealth, "mauHienTai", vHealth.MauToiDa);
vStatus.KhoiPhucGayChan();
vStatus.ApDungGayChan();
victim.RescueBusy = false; victim.RescueTick = null;

var rescuer = all.Where(e => e != null && e != medic && e != victim && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_Melete"))
    .OrderBy(e => Vector3.Distance(e.transform.position, medic.transform.position)).First();
sb.AppendLine("rescuer=" + rescuer.name + " @" + rescuer.transform.position.ToString("F1")
    + " enabled=" + rescuer.enabled + " state=" + rescuer.CurrentState
    + " agentOnNav=" + (rescuer.GetComponent<NavMeshAgent>() != null && rescuer.GetComponent<NavMeshAgent>().isOnNavMesh));
if (!rescuer.enabled) rescuer.enabled = true;
var rAgent = rescuer.GetComponent<NavMeshAgent>();
if (vAgent != null && vAgent.isOnNavMesh) vAgent.Warp(rescuer.transform.position + rescuer.transform.right * 1.6f);
sb.AppendLine("victim warped to " + victim.transform.position.ToString("F1") + " dist=" + Vector3.Distance(rescuer.transform.position, victim.transform.position).ToString("F2"));

// Freeze the rescuer state machine so it does not wander off in Patrol while we set the scene up.
SetF(rescuer, "lockStateFromInspector", true);
SetF(rescuer, "state", EnemyState.Idle);
if (rAgent != null && rAgent.isOnNavMesh) { rAgent.isStopped = true; rAgent.ResetPath(); }

Vector3 rp0 = rescuer.transform.position;
var rs = rescuer.Sensor;
// Find an open direction with clear LOS at 14m for the threat.
Vector3 bestPlayerPos = Vector3.zero; bool foundLos = false;
for (int i = 0; i < 24 && !foundLos; i++)
{
    float ang = i * 15f * Mathf.Deg2Rad;
    Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
    Vector3 cand = rp0 + dir * 14f;
    NavMeshHit nh;
    if (!NavMesh.SamplePosition(cand, out nh, 3f, NavMesh.AllAreas)) continue;
    cand = nh.position;
    Vector3 origin = rp0 + Vector3.up * rs.EyeHeight;
    Vector3 tgt = cand + Vector3.up * (rs.EyeHeight * 0.5f);
    Vector3 to = tgt - origin;
    if (Physics.Raycast(origin, to.normalized, to.magnitude, rs.ObstacleMask, QueryTriggerInteraction.Ignore)) continue;
    bestPlayerPos = cand; foundLos = true;
    sb.AppendLine("found open dir i=" + i + " ang=" + (i * 15) + " pos=" + cand.ToString("F1")
        + " flatDist=" + Vector3.Distance(new Vector3(rp0.x, 0, rp0.z), new Vector3(cand.x, 0, cand.z)).ToString("F2"));
}
if (!foundLos) sb.AppendLine("NO open direction found around rescuer @" + rp0.ToString("F1"));
player.transform.position = foundLos ? bestPlayerPos : new Vector3(rp0.x + 14f, rp0.y, rp0.z);
rescuer.transform.rotation = Quaternion.LookRotation(
    new Vector3(player.transform.position.x - rp0.x, 0f, player.transform.position.z - rp0.z).normalized);
await Task.Delay(250);
sb.AppendLine("after place: target=" + (rs.CurrentTarget != null ? rs.CurrentTarget.name : "null")
    + " los=" + rs.HasLineOfSight + " dist=" + rs.DistanceToPlayer.ToString("F2")
    + " state=" + rescuer.CurrentState);

if (rescue != null) rescue.enabled = rescueWasEnabled;
float t0 = Time.time;
int step = 0;
while (Time.time - t0 < 8f && (rescue == null || rescue.ActiveDragCount == 0))
{
    await Task.Delay(200);
    step++;
    sb.AppendLine("t=" + (Time.time - t0).ToString("F2") + " drag=" + rescue.ActiveDragCount
        + " pairs=" + (rescue != null ? rescue.DescribeState().Replace("\n", " | ").Trim() : "?")
        + " rescuerPos=" + rescuer.transform.position.ToString("F1")
        + " rStopped=" + (rAgent != null && rAgent.isStopped)
        + " rSpeed=" + (rAgent != null ? rAgent.speed.ToString("F2") : "?")
        + " rEnabled=" + rescuer.enabled + " rTick=" + (rescuer.RescueTick != null)
        + " target=" + (rs.CurrentTarget != null ? rs.CurrentTarget.name : "null")
        + " vDist=" + Vector3.Distance(rescuer.transform.position, victim.transform.position).ToString("F2")
        + " vCrippled=" + victim.IsCrippled);
    if (step > 12) break;
}
if (rescue != null) rescue.enabled = false;
foreach (var m in savedMates) if (m != null) m.enabled = true;
Time.timeScale = savedTS;
return sb.ToString();
