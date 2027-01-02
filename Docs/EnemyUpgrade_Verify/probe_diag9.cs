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
var victim = allScene.First(e => e != null && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
var vHealth = victim.GetComponent<HealthSystem>();
var vStatus = victim.BodyStatus;
var vAgent = victim.GetComponent<NavMeshAgent>();
var player = GameObject.FindGameObjectWithTag("Player");
var savedPlayerPos = player.transform.position;
var rescue = UnityEngine.Object.FindFirstObjectByType<EnemyCrippledRescueController>();
var savedMates = new List<SquadTeammate>();
foreach (var m in UnityEngine.Object.FindObjectsByType<SquadTeammate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
{ if (m != null && m.enabled) { m.enabled = false; savedMates.Add(m); } }

var disabled = new List<EnemyAI>();
try
{
    // Reproduce the harness state: medic + victim alive, everything else disabled.
    medicCtrl.enabled = false;
    medic.enabled = false;
    foreach (var e in allScene)
    {
        if (e == null || e == medic || e == victim) continue;
        if (e.enabled) { e.enabled = false; disabled.Add(e); }
    }
    if (!victim.enabled) victim.enabled = true;
    SetF(vHealth, "mauHienTai", vHealth.MauToiDa);
    vStatus.KhoiPhucGayChan();
    vStatus.ApDungGayChan();
    victim.RescueBusy = false; victim.RescueTick = null;

    var rescuer = allScene.Where(e => e != null && e != medic && e != victim && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_Melete"))
        .OrderBy(e => Vector3.Distance(e.transform.position, medic.transform.position)).First();
    if (!rescuer.enabled) rescuer.enabled = true;
    var rAgent = rescuer.GetComponent<NavMeshAgent>();
    sb.AppendLine("rescuer=" + rescuer.name + " @" + rescuer.transform.position.ToString("F2")
        + " agentOnNav=" + rAgent.isOnNavMesh + " agentEnabled=" + rAgent.enabled
        + " inAll=" + EnemyAI.AllEnemies.Contains(rescuer));
    sb.AppendLine("victim @" + victim.transform.position.ToString("F2") + " vOnNav=" + vAgent.isOnNavMesh);
    sb.AppendLine("rescue=" + (rescue != null ? rescue.name + " enabled=" + rescue.enabled : "null"));

    // 1. warp victim next to rescuer
    bool victimWarped = false;
    if (vAgent != null && vAgent.isOnNavMesh)
    {
        Vector3 want = rescuer.transform.position + rescuer.transform.right * 1.6f;
        NavMeshHit nh;
        if (NavMesh.SamplePosition(want, out nh, 3f, NavMesh.AllAreas)) { victimWarped = vAgent.Warp(nh.position); }
    }
    sb.AppendLine("victimWarped=" + victimWarped + " victimNow @" + victim.transform.position.ToString("F2"));

    // 2. find an open direction for the player at 14m with clear LOS
    var rs = rescuer.Sensor;
    Vector3 rp0 = rescuer.transform.position;
    Vector3 bestDir = Vector3.zero; bool foundLos = false; float bestDist = 0f;
    for (int i = 0; i < 24; i++)
    {
        float ang = i * 15f;
        Vector3 dir = Quaternion.Euler(0f, ang, 0f) * Vector3.forward;
        Vector3 cand = rp0 + dir * 14f;
        NavMeshHit nh;
        if (!NavMesh.SamplePosition(cand, out nh, 4f, NavMesh.AllAreas)) continue;
        // Same walkable floor as the rescuer: otherwise the player CharacterController drops off
        // a ledge and the distance explodes within a second.
        RaycastHit gh;
        if (!Physics.Raycast(nh.position + Vector3.up * 0.5f, Vector3.down, out gh, 3f, ~0, QueryTriggerInteraction.Ignore)) continue;
        if (Mathf.Abs(gh.point.y - rp0.y) > 0.5f) continue;
        Vector3 origin = rp0 + Vector3.up * rs.EyeHeight;
        Vector3 target = nh.position + Vector3.up * (rs.EyeHeight * 0.5f);
        Vector3 to = target - origin;
        bool blocked = Physics.Raycast(origin, to.normalized, to.magnitude, rs.ObstacleMask, QueryTriggerInteraction.Ignore);
        if (!blocked)
        {
            float flat = Mathf.Sqrt((nh.position.x - rp0.x) * (nh.position.x - rp0.x) + (nh.position.z - rp0.z) * (nh.position.z - rp0.z));
            if (flat >= 12f && flat <= 16f) { bestDir = nh.position; foundLos = true; bestDist = flat; break; }
        }
    }
    sb.AppendLine("foundLosDir=" + foundLos + " pos=" + bestDir.ToString("F2") + " flat=" + bestDist.ToString("F2"));
    if (foundLos)
    {
        // The player capsule is 2m tall with its pivot at the centre: placing it at the floor
        // height sinks the capsule into the collider, which then drops the player through the map.
        var pcc = player.GetComponent<CharacterController>();
        RaycastHit fh;
        float standY = bestDir.y;
        if (Physics.Raycast(bestDir + Vector3.up * 1.5f, Vector3.down, out fh, 4f, ~0, QueryTriggerInteraction.Ignore))
        {
            standY = fh.point.y;
        }
        player.transform.position = new Vector3(bestDir.x, standY + pcc.height * 0.5f + 0.05f, bestDir.z);
        rescuer.transform.rotation = Quaternion.LookRotation(
            new Vector3(bestDir.x - rp0.x, 0f, bestDir.z - rp0.z).normalized);
        sb.AppendLine("player placed @" + player.transform.position.ToString("F2") + " floorY=" + standY.ToString("F2")
            + " ccH=" + pcc.height.ToString("F2"));
    }
    SetF(rescuer, "enableRandomPatrol", false);
    SetF(rescuer, "lockStateFromInspector", true);
    SetF(rescuer, "state", EnemyState.Idle);
    if (rAgent.isOnNavMesh) { rAgent.isStopped = true; rAgent.ResetPath(); }

    for (int i = 0; i < 12; i++)
    {
        await Task.Delay(100);
        sb.AppendLine("t=" + ((i + 1) * 0.1f).ToString("F1")
            + " dist=" + rs.DistanceToPlayer.ToString("F2")
            + " target=" + (rs.CurrentTarget != null ? rs.CurrentTarget.name : "null")
            + " los=" + rs.HasLineOfSight
            + " state=" + rescuer.CurrentState
            + " agentStopped=" + rAgent.isStopped);
    }

    // 3. pocket walls
    Vector3 pocketCenter = new Vector3(rp0.x - 10f, rp0.y, rp0.z);
    var walls = new List<GameObject>();
    Action<Vector3, Vector3> MakeWall = (pos, size) =>
    {
        var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
        w.name = "TestDragPocketWall";
        w.transform.position = pos; w.transform.localScale = size; walls.Add(w);
    };
    float top = pocketCenter.y + 2.5f;
    MakeWall(new Vector3(pocketCenter.x + 2.6f, top, pocketCenter.z), new Vector3(0.5f, 4f, 6.5f));
    MakeWall(new Vector3(pocketCenter.x - 2.6f, top, pocketCenter.z), new Vector3(0.5f, 4f, 6.5f));
    MakeWall(new Vector3(pocketCenter.x, top, pocketCenter.z + 2.6f), new Vector3(6.5f, 4f, 0.5f));
    MakeWall(new Vector3(pocketCenter.x, top, pocketCenter.z - 2.6f), new Vector3(6.5f, 4f, 0.5f));
    await Task.Delay(100);

    if (rescue != null) rescue.enabled = true;
    for (int i = 0; i < 40; i++)
    {
        await Task.Delay(200);
        sb.AppendLine("t=" + ((i + 1) * 0.2f).ToString("F1")
            + " " + (rescue != null ? rescue.DescribeState().Replace("\n", " | ").Trim() : "no-rescue")
            + " vDist=" + Vector3.Distance(victim.transform.position, rescuer.transform.position).ToString("F2")
            + " vStopped=" + vAgent.isStopped + " vSpeed=" + vAgent.speed.ToString("F2")
            + " rOnNav=" + rAgent.isOnNavMesh + " rStopped=" + rAgent.isStopped
            + " rSpeed=" + rAgent.speed.ToString("F2")
            + " rHasPath=" + rAgent.hasPath + " rRemain=" + (rAgent.hasPath ? rAgent.remainingDistance.ToString("F2") : "-")
            + " rPos=" + rescuer.transform.position.ToString("F1")
            + " vPos=" + victim.transform.position.ToString("F1"));
        if (rescue != null && rescue.ActiveDragCount > 0)
        {
            await Task.Delay(1000);
            sb.AppendLine("AFTER-DRAG " + rescue.DescribeState().Replace("\n", " | ").Trim()
                + " vPos=" + victim.transform.position.ToString("F1"));
            break;
        }
    }
    foreach (var w in walls) UnityEngine.Object.Destroy(w);
}
catch (Exception ex) { sb.AppendLine("EX " + ex); }
finally
{
    foreach (var e in allScene) { if (e != null) { e.RescueTick = null; e.RescueBusy = false; } }
    if (rescue != null) rescue.enabled = false;
    foreach (var e in disabled) if (e != null && !e.IsDead) e.enabled = true;
    foreach (var m in savedMates) if (m != null) m.enabled = true;
    Time.timeScale = savedTS;
    player.transform.position = savedPlayerPos;
}
return sb.ToString();
