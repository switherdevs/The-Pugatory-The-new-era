using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 5: run the REAL coordinator (probe 4 had it disabled, which is why nothing reverted)
// and sample the victim transform + agent state every ~16ms to catch (a) how fast the body
// actually follows the rescuer and (b) who reverts the body after release.

var sb = new StringBuilder();
Action<string> Log = s => sb.AppendLine(s);
Func<object, string, object> GetF = (o, n) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
Action<object, string, object> SetF = (o, n, v) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(o, v);

var savedLock = Cursor.lockState; var savedVis = Cursor.visible;
float savedTimeScale = Time.timeScale;
Time.timeScale = 1f;

var rescue = UnityEngine.Object.FindFirstObjectByType<EnemyCrippledRescueController>();
bool rescueWasEnabled = rescue != null && rescue.enabled;
if (rescue != null) rescue.enabled = false;

var allScene = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
    .Where(e => e != null && e.gameObject.scene.IsValid()).ToArray();
foreach (var e in allScene)
{
    if (e == null) continue;
    e.RescueTick = null;
    e.RescueBusy = false;
    if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan();
    if (!e.enabled && !e.IsDead) e.enabled = true;
}
var savedMates = new List<SquadTeammate>();
foreach (var m in UnityEngine.Object.FindObjectsByType<SquadTeammate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
{
    if (m != null && m.enabled) { m.enabled = false; savedMates.Add(m); }
}
await Task.Delay(200);

var all = EnemyAI.AllEnemies.ToArray();
var player = GameObject.FindGameObjectWithTag("Player");
var savedPlayerPos = player.transform.position;
var pcc = player.GetComponent<CharacterController>();

Action<Vector3> PlacePlayer = spot =>
{
    RaycastHit fh;
    float floorY = spot.y;
    if (Physics.Raycast(spot + Vector3.up * 2f, Vector3.down, out fh, 6f, ~0, QueryTriggerInteraction.Ignore)) floorY = fh.point.y;
    player.transform.position = new Vector3(spot.x, floorY + pcc.height * 0.5f + 0.05f, spot.z);
};

Action ClearCoordinator = () =>
{
    if (rescue == null) return;
    foreach (var fld in new[] { "pairs", "pairByVictim", "pairByRescuer", "pairBlockedUntil", "guardedVictims",
        "runnerCalls", "runnerByVictim", "runnerByRunner", "runnerBlockedUntil" })
    {
        var f = rescue.GetType().GetField(fld, BindingFlags.Instance | BindingFlags.NonPublic);
        object col = f != null ? f.GetValue(rescue) : null;
        if (col != null) { var clear = col.GetType().GetMethod("Clear", Type.EmptyTypes); if (clear != null) clear.Invoke(col, null); }
    }
    SetF(rescue, "nextPairScanTime", 0f);
};

var victim = all.First(e => e != null && e.enabled && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
var victimHealth = victim.GetComponent<HealthSystem>();
var vStatus = victim.BodyStatus;
var vAgent = victim.GetComponent<NavMeshAgent>();

try
{
    var medic = GameObject.Find("Enemy_Medic_1").GetComponent<EnemyAI>();
    var medicCtrl = medic.GetComponent<EnemyMedicController>();
    medic.enabled = false;
    if (medicCtrl != null) medicCtrl.enabled = false;

    SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
    vStatus.KhoiPhucGayChan();
    vStatus.ApDungGayChan();
    victim.RescueBusy = false;
    victim.RescueTick = null;
    if (rescue != null) SetF(rescue, "logRescueEvents", true);

    var rescuer = all.Where(e => e != null && e != medic && e != victim && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_Melete"))
        .OrderBy(e => Vector3.Distance(e.transform.position, medic.transform.position)).First();
    if (!rescuer.enabled) rescuer.enabled = true;
    var rAgent = rescuer.GetComponent<NavMeshAgent>();
    var rescuerSensor = rescuer.Sensor;

    ClearCoordinator();
    EnemyCoverController.ReleaseReservation(victim);
    EnemyCoverController.ReleaseReservation(rescuer);
    EnemyMedicController.ClearCallRejects();
    foreach (var e in all) { e.RescueTick = null; e.RescueBusy = false; }

    if (vAgent != null && vAgent.isOnNavMesh)
    {
        NavMeshHit vnh;
        Vector3 want = rescuer.transform.position + rescuer.transform.right * 1.6f;
        if (NavMesh.SamplePosition(want, out vnh, 3f, NavMesh.AllAreas)) vAgent.Warp(vnh.position);
    }

    Vector3 rescuerPos0 = rescuer.transform.position;
    SetF(rescuer, "enableRandomPatrol", false);
    SetF(rescuer, "lockStateFromInspector", true);
    SetF(rescuer, "state", EnemyState.Idle);
    if (rAgent != null && rAgent.isOnNavMesh) { rAgent.ResetPath(); rAgent.isStopped = true; }

    bool foundLos = false;
    for (int i = 0; i < 24 && !foundLos; i++)
    {
        Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
        NavMeshHit nh;
        if (!NavMesh.SamplePosition(rescuerPos0 + dir * 14f, out nh, 4f, NavMesh.AllAreas)) continue;
        RaycastHit gh;
        if (!Physics.Raycast(nh.position + Vector3.up * 0.5f, Vector3.down, out gh, 3f, ~0, QueryTriggerInteraction.Ignore)) continue;
        if (Mathf.Abs(gh.point.y - rescuerPos0.y) > 0.5f) continue;
        float flat = Mathf.Sqrt((nh.position.x - rescuerPos0.x) * (nh.position.x - rescuerPos0.x) + (nh.position.z - rescuerPos0.z) * (nh.position.z - rescuerPos0.z));
        if (flat < 12f || flat > 16f) continue;
        PlacePlayer(nh.position);
        rescuer.transform.rotation = Quaternion.LookRotation(new Vector3(nh.position.x - rescuerPos0.x, 0f, nh.position.z - rescuerPos0.z).normalized);
        if (rAgent != null && rAgent.isOnNavMesh) { rAgent.ResetPath(); rAgent.isStopped = true; }
        float tAcq = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tAcq < 1.2f && (rescuerSensor == null || rescuerSensor.CurrentTarget == null)) await Task.Delay(50);
        if (rescuerSensor != null && rescuerSensor.CurrentTarget != null) foundLos = true;
    }
    Log("rescuer=" + rescuer.name + " threat=" + foundLos + " r0=" + rescuerPos0.ToString("F1")
        + " v0=" + victim.transform.position.ToString("F1")
        + " chaseSpeed=" + rescuer.ChaseSpeed.ToString("F1")
        + " rSpeed=" + (rAgent != null ? rAgent.speed.ToString("F1") : "?")
        + " dragFollowSpeed=" + ((float)GetF(rescue, "dragFollowSpeed")).ToString("F1"));

    if (rescue != null) rescue.enabled = rescueWasEnabled;

    float t0 = Time.realtimeSinceStartup;
    int completed0 = rescue != null ? rescue.TotalDragsCompleted : 0;
    int resync0 = rescue != null ? rescue.TotalCarryResyncs : 0;
    float lastSample = 0f;
    float lastPosChange = 0f;
    Vector3 prevV = victim.transform.position;
    var samples = new List<string>();
    int frames = 0;
    bool completedSeen = false;
    float completedAt = 0f;
    while (Time.realtimeSinceStartup - t0 < 18f)
    {
        frames++;
        float now = Time.realtimeSinceStartup - t0;
        Vector3 vp = victim.transform.position;
        Vector3 rp = rescuer.transform.position;
        float gap = Mathf.Sqrt((rp.x - vp.x) * (rp.x - vp.x) + (rp.z - vp.z) * (rp.z - vp.z));
        bool moved = (vp - prevV).sqrMagnitude > 0.0001f;
        if (moved) lastPosChange = now;

        if (samples.Count < 90 && now - lastSample >= 0.10f)
        {
            lastSample = now;
            string phaseStr = "?";
            if (rescue != null)
            {
                var pf = rescue.GetType().GetField("pairs", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rescue) as System.Collections.IList;
                if (pf != null && pf.Count > 0) phaseStr = GetF(pf[0], "phase").ToString();
            }
            samples.Add("t=" + now.ToString("F2")
                + " gap=" + gap.ToString("F2")
                + " phase=" + phaseStr
                + " pairs=" + (rescue != null ? rescue.PairCount : -1)
                + " rSpd=" + (rAgent != null ? rAgent.velocity.magnitude.ToString("F1") : "?")
                + " vUpd=" + vAgent.updatePosition
                + " vStop=" + vAgent.isStopped
                + " vSpd=" + vAgent.speed.ToString("F2")
                + " vPos=" + vp.ToString("F2")
                + " rPos=" + rp.ToString("F2")
                + " tick=" + (victim.RescueTick != null)
                + " state=" + victim.CurrentState);
        }

        if (!completedSeen && rescue != null && rescue.TotalDragsCompleted > completed0)
        {
            completedSeen = true;
            completedAt = now;
            Log("COMPLETE at t=" + now.ToString("F2") + " vPos=" + vp.ToString("F2")
                + " gap=" + gap.ToString("F2")
                + " resyncs=" + (rescue.TotalCarryResyncs - resync0));
        }
        if (completedSeen && now - completedAt > 0.8f) break;
        prevV = vp;
        await Task.Delay(16);
    }

    Log("frames=" + frames + " completed=" + (rescue != null ? rescue.TotalDragsCompleted - completed0 : -1)
        + " resyncs=" + (rescue != null ? rescue.TotalCarryResyncs - resync0 : -1)
        + " lastPosChangeT=" + lastPosChange.ToString("F2"));
    Log("--- samples ---");
    foreach (var s in samples) Log("  " + s);
    Log("STATE: " + (rescue != null ? rescue.DescribeState().Replace("\n", " | ") : "no rescue"));
}
catch (Exception ex)
{
    Log("EXCEPTION " + ex);
}
finally
{
    try { foreach (var e in allScene) { if (e == null) continue; e.RescueTick = null; e.RescueBusy = false; if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan(); if (!e.enabled && !e.IsDead) e.enabled = true; } } catch { }
    try { if (rescue != null) { rescue.enabled = rescueWasEnabled; SetF(rescue, "logRescueEvents", false); } } catch { }
    try { foreach (var m in savedMates) if (m != null) m.enabled = true; } catch { }
    Cursor.lockState = savedLock;
    Cursor.visible = savedVis;
    Time.timeScale = savedTimeScale > 0f ? savedTimeScale : 1f;
    if (player != null) player.transform.position = savedPlayerPos;
    sb.AppendLine("RESTORED");
}

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_drag_trace.log", sb.ToString());
return sb.ToString();
