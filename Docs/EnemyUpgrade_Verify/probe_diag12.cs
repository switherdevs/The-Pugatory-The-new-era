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

var player = GameObject.FindGameObjectWithTag("Player");
var pcc = player.GetComponent<CharacterController>();
var savedPlayerPos = player.transform.position;
var allScene = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
    .Where(e => e != null && e.gameObject.scene.IsValid()).ToArray();
var medic = GameObject.Find("Enemy_Medic_1").GetComponent<EnemyAI>();
var medicCtrl = medic.GetComponent<EnemyMedicController>();
var victim = allScene.First(e => e != null && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
var vHealth = victim.GetComponent<HealthSystem>();
var vStatus = victim.BodyStatus;
var vAgent = victim.GetComponent<NavMeshAgent>();
var rescue = UnityEngine.Object.FindFirstObjectByType<EnemyCrippledRescueController>();
var savedMates = new List<SquadTeammate>();
foreach (var m in UnityEngine.Object.FindObjectsByType<SquadTeammate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
{ if (m != null && m.enabled) { m.enabled = false; savedMates.Add(m); } }
var disabled = new List<EnemyAI>();
try
{
    medicCtrl.enabled = false; medic.enabled = false;
    foreach (var e in allScene) { if (e == null || e == medic || e == victim) continue; if (e.enabled) { e.enabled = false; disabled.Add(e); } }
    if (!victim.enabled) victim.enabled = true;
    SetF(vHealth, "mauHienTai", vHealth.MauToiDa);
    vStatus.KhoiPhucGayChan(); vStatus.ApDungGayChan();
    victim.RescueBusy = false; victim.RescueTick = null;

    var rescuer = allScene.Where(e => e != null && e != medic && e != victim && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_Melete"))
        .OrderBy(e => Vector3.Distance(e.transform.position, medic.transform.position)).First();
    if (!rescuer.enabled) rescuer.enabled = true;
    var rAgent = rescuer.GetComponent<NavMeshAgent>();
    Vector3 rp0 = rescuer.transform.position;
    if (vAgent.isOnNavMesh)
    {
        NavMeshHit nh;
        if (NavMesh.SamplePosition(rp0 + rescuer.transform.right * 1.6f, out nh, 3f, NavMesh.AllAreas)) vAgent.Warp(nh.position);
    }
    var rs = rescuer.Sensor;
    bool found = false; Vector3 bp = Vector3.zero;
    for (int i = 0; i < 24 && !found; i++)
    {
        Vector3 dir = Quaternion.Euler(0, i * 15f, 0) * Vector3.forward;
        Vector3 cand = rp0 + dir * 14f;
        NavMeshHit nh;
        if (!NavMesh.SamplePosition(cand, out nh, 4f, NavMesh.AllAreas)) continue;
        RaycastHit gh;
        if (!Physics.Raycast(nh.position + Vector3.up * 0.5f, Vector3.down, out gh, 3f, ~0, QueryTriggerInteraction.Ignore)) continue;
        if (Mathf.Abs(gh.point.y - rp0.y) > 0.5f) continue;
        Vector3 origin = rp0 + Vector3.up * rs.EyeHeight;
        Vector3 to = (nh.position + Vector3.up * (rs.EyeHeight * 0.5f)) - origin;
        if (Physics.Raycast(origin, to.normalized, to.magnitude, rs.ObstacleMask, QueryTriggerInteraction.Ignore)) continue;
        float flat = Mathf.Sqrt((nh.position.x - rp0.x) * (nh.position.x - rp0.x) + (nh.position.z - rp0.z) * (nh.position.z - rp0.z));
        if (flat >= 12f && flat <= 16f) { bp = nh.position; found = true; }
    }
    if (found)
    {
        RaycastHit fh;
        float standY = bp.y;
        if (Physics.Raycast(bp + Vector3.up * 1.5f, Vector3.down, out fh, 4f, ~0, QueryTriggerInteraction.Ignore)) standY = fh.point.y;
        player.transform.position = new Vector3(bp.x, standY + pcc.height * 0.5f + 0.05f, bp.z);
        rescuer.transform.rotation = Quaternion.LookRotation(new Vector3(bp.x - rp0.x, 0f, bp.z - rp0.z).normalized);
    }
    SetF(rescuer, "enableRandomPatrol", false);
    SetF(rescuer, "lockStateFromInspector", true);
    SetF(rescuer, "state", EnemyState.Idle);
    if (rAgent.isOnNavMesh) { rAgent.isStopped = true; rAgent.ResetPath(); }
    await Task.Delay(300);
    sb.AppendLine("target=" + (rs.CurrentTarget != null ? rs.CurrentTarget.name : "null"));

    Vector3 pocketCenter = new Vector3(rp0.x - 10f, rp0.y, rp0.z);
    var walls = new List<GameObject>();
    Action<Vector3, Vector3> MakeWall = (pos, size) =>
    {
        var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
        w.name = "TestDragPocketWall"; w.transform.position = pos; w.transform.localScale = size; walls.Add(w);
    };
    float top = pocketCenter.y + 2.5f;
    MakeWall(new Vector3(pocketCenter.x + 2.6f, top, pocketCenter.z), new Vector3(0.5f, 4f, 6.5f));
    MakeWall(new Vector3(pocketCenter.x - 2.6f, top, pocketCenter.z), new Vector3(0.5f, 4f, 6.5f));
    MakeWall(new Vector3(pocketCenter.x, top, pocketCenter.z + 2.6f), new Vector3(6.5f, 2f, 0.5f));
    MakeWall(new Vector3(pocketCenter.x, top, pocketCenter.z - 2.6f), new Vector3(6.5f, 2f, 0.5f));
    await Task.Delay(100);
    if (rescue != null) rescue.enabled = true;
    for (int i = 0; i < 25; i++)
    {
        await Task.Delay(200);
        if (rescue != null && rescue.ActiveDragCount > 0)
        {
            sb.AppendLine("DRAG phase=" + GetF(rescue, "pairs") + " vAgent: enabled=" + vAgent.enabled
                + " onNav=" + vAgent.isOnNavMesh + " stopped=" + vAgent.isStopped
                + " speed=" + vAgent.speed.ToString("F2") + " hasPath=" + vAgent.hasPath
                + " vel=" + vAgent.velocity.ToString("F2")
                + " updatePos=" + vAgent.updatePosition + " updateRot=" + vAgent.updateRotation
                + " | crippled=" + vStatus.DangBiGayChan + " lock=" + vStatus.DangKhoaDiChuyen);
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
    player.transform.position = savedPlayerPos;
    Time.timeScale = savedTS;
}
return sb.ToString();
