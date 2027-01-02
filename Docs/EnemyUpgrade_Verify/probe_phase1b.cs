using UnityEngine;
using UnityEngine.AI;
using System;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;

// Phase 1 follow-up probe:
//  B2) capture exact [Rescue] abort reasons during a real drag with a synthetic pocket.
//  C2) exercise an active Runner with HealRetreat + WallClimber + Squad enabled and log
//      every contest on its movement / ownership.

var sb = new StringBuilder();
Action<string> Log = s => { sb.AppendLine(s); };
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

var capturedLogs = new List<string>();
Application.LogCallback cb = (cond, stack, type) =>
{
    if (type == LogType.Log && cond != null && cond.StartsWith("[Rescue]")) capturedLogs.Add(cond);
};
Application.logMessageReceived += cb;

try
{
    var victim = all.First(e => e != null && e.enabled && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
    var victimHealth = victim.GetComponent<HealthSystem>();
    var vStatus = victim.BodyStatus;
    var vAgent = victim.GetComponent<NavMeshAgent>();
    var medic = GameObject.Find("Enemy_Medic_1").GetComponent<EnemyAI>();
    var medicCtrl = medic.GetComponent<EnemyMedicController>();
    medic.enabled = false;
    if (medicCtrl != null) medicCtrl.enabled = false;

    // =========================================================================
    // B2) Drag with exact abort-reason capture
    // =========================================================================
    Log("=== B2) Drag abort reason capture ===");
    SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
    vStatus.KhoiPhucGayChan();
    vStatus.ApDungGayChan();
    victim.RescueBusy = false;
    victim.RescueTick = null;

    var rescuer = all.Where(e => e != null && e != medic && e != victim && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_Melete"))
        .OrderBy(e => Vector3.Distance(e.transform.position, medic.transform.position)).First();
    if (!rescuer.enabled) rescuer.enabled = true;
    var rAgent = rescuer.GetComponent<NavMeshAgent>();
    var rescuerSensor = rescuer.Sensor;

    if (rescue != null)
    {
        foreach (var fld in new[] { "pairs", "pairByVictim", "pairByRescuer", "pairBlockedUntil", "guardedVictims" })
        {
            var f = rescue.GetType().GetField(fld, BindingFlags.Instance | BindingFlags.NonPublic);
            object col = f != null ? f.GetValue(rescue) : null;
            if (col != null) { var clear = col.GetType().GetMethod("Clear", Type.EmptyTypes); if (clear != null) clear.Invoke(col, null); }
        }
        SetF(rescue, "logRescueEvents", true);
    }
    EnemyCoverController.ReleaseReservation(victim);
    EnemyCoverController.ReleaseReservation(rescuer);
    foreach (var e in new[] { rescuer, victim }) { e.RescueTick = null; e.RescueBusy = false; }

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

    Vector3 pocketCenter = new Vector3(rescuerPos0.x - 10f, rescuerPos0.y, rescuerPos0.z);
    var dragWalls = new List<GameObject>();
    Action<Vector3, Vector3> MakeDragWall = (pos, size) =>
    {
        var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
        w.name = "Probe2PocketWall";
        w.transform.position = pos;
        w.transform.localScale = size;
        dragWalls.Add(w);
    };
    float dragTop = pocketCenter.y + 2.5f;
    MakeDragWall(new Vector3(pocketCenter.x + 2.6f, dragTop, pocketCenter.z), new Vector3(0.5f, 4f, 6.5f));
    MakeDragWall(new Vector3(pocketCenter.x - 2.6f, dragTop, pocketCenter.z), new Vector3(0.5f, 4f, 6.5f));
    MakeDragWall(new Vector3(pocketCenter.x, dragTop, pocketCenter.z + 2.6f), new Vector3(6.5f, 4f, 0.5f));
    MakeDragWall(new Vector3(pocketCenter.x, dragTop, pocketCenter.z - 2.6f), new Vector3(6.5f, 4f, 0.5f));
    await Task.Delay(100);

    capturedLogs.Clear();
    if (rescue != null) rescue.enabled = rescueWasEnabled;
    await Task.Delay(100);
    float t0 = Time.realtimeSinceStartup;
    int completed0 = rescue != null ? rescue.TotalDragsCompleted : 0;
    Vector3 lastR = rescuer.transform.position, lastV = victim.transform.position;
    float lastLog = 0f;
    while (Time.realtimeSinceStartup - t0 < 14f)
    {
        if (Time.realtimeSinceStartup - lastLog > 0.75f)
        {
            lastLog = Time.realtimeSinceStartup;
            float rvFlat = Mathf.Sqrt((rescuer.transform.position.x - victim.transform.position.x) * (rescuer.transform.position.x - victim.transform.position.x)
                + (rescuer.transform.position.z - victim.transform.position.z) * (rescuer.transform.position.z - victim.transform.position.z));
            float dy = Mathf.Abs(rescuer.transform.position.y - victim.transform.position.y);
            Log("    t=" + (Time.realtimeSinceStartup - t0).ToString("F1")
                + " pairs=" + (rescue != null ? rescue.PairCount : -1)
                + " drag=" + (rescue != null ? rescue.ActiveDragCount : -1)
                + " rvFlat=" + rvFlat.ToString("F2") + " dy=" + dy.ToString("F2")
                + " rPos=" + rescuer.transform.position.ToString("F1") + " vPos=" + victim.transform.position.ToString("F1"));
        }
        if (rescue != null && rescue.TotalDragsCompleted > completed0) break;
        await Task.Delay(60);
    }
    Log("  abort logs (" + capturedLogs.Count + "):");
    foreach (var l in capturedLogs) Log("    " + l);
    Log("  RESULT: completed=" + (rescue != null ? rescue.TotalDragsCompleted - completed0 : -1)
        + " snapAborts=" + (rescue != null ? rescue.TotalSnapAborts : -1)
        + " victimEnclosed=" + EnemyCoverController.IsEnclosedCover(victim.transform.position, player.transform.position,
            rescuerSensor != null ? rescuerSensor.ObstacleMask : ~0, rescuerSensor != null ? rescuerSensor.EyeHeight : 1.6f, 4f));

    foreach (var w in dragWalls) UnityEngine.Object.Destroy(w);
    if (rescue != null) { rescue.enabled = false; SetF(rescue, "logRescueEvents", false); }
    victim.RescueTick = null; victim.RescueBusy = false;
    rescuer.RescueTick = null; rescuer.RescueBusy = false;
    vStatus.KhoiPhucGayChan();

    // =========================================================================
    // C2) Runner contest measurement with all systems enabled
    // =========================================================================
    Log("=== C2) Runner contest with HealRetreat + WallClimber + Squad enabled ===");
    foreach (var e in allScene)
    {
        if (e == null) continue;
        var hr = e.GetComponent<EnemyHealRetreatController>(); if (hr != null) hr.enabled = true;
        var wc = e.GetComponent<EnemyWallClimber>(); if (wc != null) wc.enabled = true;
        if (!e.enabled && !e.IsDead) e.enabled = true;
    }
    var medic2 = GameObject.Find("Enemy_Medic_2").GetComponent<EnemyAI>();
    var medic2Ctrl = medic2.GetComponent<EnemyMedicController>();
    if (medic2Ctrl != null) medic2Ctrl.enabled = true;

    // Pick a melee runner and place victim ~12m away; player ~22m away so the runner is in
    // Chase state (no 15m abort) and a wall can plausibly block the route.
    var runner = all.Where(e => e != null && e != victim && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_Melete"))
        .OrderBy(e => Vector3.Distance(e.transform.position, victim.transform.position)).First();
    var runnerAgent = runner.GetComponent<NavMeshAgent>();
    var runnerHr = runner.GetComponent<EnemyHealRetreatController>();
    var runnerWc = runner.GetComponent<EnemyWallClimber>();

    vStatus.KhoiPhucGayChan();
    SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
    vStatus.ApDungGayChan();
    victim.RescueBusy = false; victim.RescueTick = null;
    if (vAgent != null && vAgent.isOnNavMesh)
    {
        NavMeshHit vnh;
        if (NavMesh.SamplePosition(runner.transform.position + runner.transform.right * 6f, out vnh, 5f, NavMesh.AllAreas)) vAgent.Warp(vnh.position);
    }
    // medics far
    Func<NavMeshAgent, Vector3, float, bool> WarpFarFrom = (ag, from, dist) =>
    {
        if (ag == null || !ag.isOnNavMesh) return false;
        for (int i = 0; i < 24; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
            NavMeshHit nh;
            if (NavMesh.SamplePosition(from + dir * dist, out nh, 10f, NavMesh.AllAreas)) return ag.Warp(nh.position);
        }
        return false;
    };
    WarpFarFrom(medic.GetComponent<NavMeshAgent>(), victim.transform.position, 28f);
    WarpFarFrom(medic2.GetComponent<NavMeshAgent>(), victim.transform.position, 30f);
    PlacePlayer(victim.transform.position + Vector3.right * 22f);
    if (runnerAgent != null && runnerAgent.isOnNavMesh) { runnerAgent.ResetPath(); runnerAgent.isStopped = true; }

    if (rescue != null)
    {
        foreach (var fld in new[] { "pairs", "pairByVictim", "pairByRescuer", "pairBlockedUntil", "guardedVictims",
            "runnerCalls", "runnerByVictim", "runnerByRunner", "runnerBlockedUntil" })
        {
            var f = rescue.GetType().GetField(fld, BindingFlags.Instance | BindingFlags.NonPublic);
            object col = f != null ? f.GetValue(rescue) : null;
            if (col != null) { var clear = col.GetType().GetMethod("Clear", Type.EmptyTypes); if (clear != null) clear.Invoke(col, null); }
        }
    }
    EnemyMedicController.ClearCallRejects();
    if (rescue != null) rescue.enabled = rescueWasEnabled;
    await Task.Delay(120);

    // Wait for the coordinator to create a runner call (ScanForRunners)
    float tR = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - tR < 6f && (rescue == null || rescue.ActiveRunnerCount == 0)) await Task.Delay(50);
    Log("  activeRunnerCount=" + (rescue != null ? rescue.ActiveRunnerCount : -1) + " waited=" + (Time.realtimeSinceStartup - tR).ToString("F2") + "s");

    if (rescue != null && rescue.ActiveRunnerCount > 0)
    {
        var byRunner = rescue.GetType().GetField("runnerByRunner", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rescue) as System.Collections.IDictionary;
        EnemyAI activeRunner = null;
        foreach (System.Collections.DictionaryEntry de in byRunner) { activeRunner = de.Key as EnemyAI; break; }
        Log("  active runner=" + (activeRunner != null ? activeRunner.name : "?"));
        if (activeRunner != null)
        {
            var ag = activeRunner.GetComponent<NavMeshAgent>();
            var hr = activeRunner.GetComponent<EnemyHealRetreatController>();
            var wc = activeRunner.GetComponent<EnemyWallClimber>();
            Vector3 medicPos = medic2.transform.position;
            Log("  runner->medic2 flat=" + Vector3.Distance(activeRunner.transform.position, medicPos).ToString("F1"));

            int frames = 0, rescueTickNull = 0, tacNull = 0, aiDisabled = 0, stopped = 0, destDev = 0, climbing = 0;
            var events = new List<string>();
            float tS = Time.realtimeSinceStartup;
            Vector3 prevPos = activeRunner.transform.position;
            while (Time.realtimeSinceStartup - tS < 5f && rescue.ActiveRunnerCount > 0)
            {
                frames++;
                if (activeRunner.RescueTick == null) rescueTickNull++;
                if (activeRunner.TacticalTick == null) tacNull++;
                if (!activeRunner.enabled) aiDisabled++;
                if (wc != null && GetF(wc, "phase").ToString() != "None") climbing++;
                if (ag != null && ag.isOnNavMesh)
                {
                    if (ag.isStopped) stopped++;
                    float dMed = Vector3.Distance(ag.destination, medicPos);
                    if (dMed > 6f && events.Count < 14)
                        events.Add("t=" + (Time.realtimeSinceStartup - tS).ToString("F2") + " dest=" + ag.destination.ToString("F1")
                            + " distDestMedic=" + dMed.ToString("F1") + " stopped=" + ag.isStopped
                            + " enabled=" + activeRunner.enabled + " climb=" + (wc != null ? GetF(wc, "phase").ToString() : "n/a")
                            + " state=" + activeRunner.CurrentState);
                }
                if (Time.realtimeSinceStartup - tS > 1.2f && events.Count < 4)
                {
                    events.Add("t=" + (Time.realtimeSinceStartup - tS).ToString("F2") + " pos=" + activeRunner.transform.position.ToString("F1")
                        + " moved=" + Vector3.Distance(prevPos, activeRunner.transform.position).ToString("F2")
                        + " enabled=" + activeRunner.enabled + " climb=" + (wc != null ? GetF(wc, "phase").ToString() : "n/a")
                        + " healPhase=" + (hr != null ? GetF(hr, "phase").ToString() : "n/a"));
                }
                await Task.Delay(20);
            }
            Log("  RUNNER TRACE frames=" + frames + " rescueTickNull=" + rescueTickNull + " tacticalTickNull=" + tacNull
                + " aiDisabled=" + aiDisabled + " stopped=" + stopped + " destDev=" + destDev + " climbingFrames=" + climbing);
            foreach (var ev in events) Log("    " + ev);
            Log("  runnerEnd pos=" + activeRunner.transform.position.ToString("F1")
                + " flatToMedic=" + Vector3.Distance(activeRunner.transform.position, medicPos).ToString("F1")
                + " rescueBusy=" + activeRunner.RescueBusy
                + " tactical=" + (activeRunner.TacticalTick != null)
                + " enabled=" + activeRunner.enabled
                + " healPhase=" + (hr != null ? GetF(hr, "phase").ToString() : "n/a")
                + " climbPhase=" + (wc != null ? GetF(wc, "phase").ToString() : "n/a")
                + " hp=" + (activeRunner.GetComponent<HealthSystem>() != null
                    ? ((float)GetF(activeRunner.GetComponent<HealthSystem>(), "mauHienTai") / Mathf.Max(1f, (float)GetF(activeRunner.GetComponent<HealthSystem>(), "mauToiDa"))).ToString("F2")
                    : "n/a"));
        }
    }
    Log("  STATE: " + (rescue != null ? rescue.DescribeState().Replace("\n", " | ") : "no rescue"));
}
catch (Exception ex)
{
    Log("EXCEPTION " + ex);
}
finally
{
    Application.logMessageReceived -= cb;
    try { foreach (var e in allScene) { if (e == null) continue; e.RescueTick = null; e.RescueBusy = false; if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan(); if (!e.enabled && !e.IsDead) e.enabled = true; } } catch { }
    try { if (rescue != null) rescue.enabled = rescueWasEnabled; } catch { }
    try { foreach (var m in savedMates) if (m != null) m.enabled = true; } catch { }
    Cursor.lockState = savedLock;
    Cursor.visible = savedVis;
    Time.timeScale = savedTimeScale > 0f ? savedTimeScale : 1f;
    if (player != null) player.transform.position = savedPlayerPos;
    sb.AppendLine("RESTORED");
}

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_phase1b.log", sb.ToString());
return sb.ToString();
