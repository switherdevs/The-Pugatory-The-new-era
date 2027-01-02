using UnityEngine;
using UnityEngine.AI;
using System;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;

// Phase 1 root-cause probe (read-only w.r.t. gameplay code).
// A) How often can TryFindEnclosedCover actually succeed in the real SampleScene?
// B) With a synthetic pocket, does the drag really deliver the body into the enclosed pocket?
// C) With all systems enabled, who contests the Runner's destination/state/ownership?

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

try
{
    Log("=== SCENE INVENTORY ===");
    foreach (var e in all)
    {
        if (e == null) continue;
        var ag = e.GetComponent<NavMeshAgent>();
        Log("  " + e.name + " medic=" + e.IsMedic + " ranged=" + (e.RangedAttack != null)
            + " cover=" + (e.CoverController != null)
            + " heal=" + (e.GetComponent<EnemyHealRetreatController>() != null)
            + " climb=" + (e.GetComponent<EnemyWallClimber>() != null)
            + " tactical=" + (e.TacticalTick != null)
            + " pos=" + e.transform.position.ToString("F1")
            + " onNav=" + (ag != null && ag.isOnNavMesh));
    }

    // =========================================================================
    // A) TryFindEnclosedCover availability survey in the REAL scene
    // =========================================================================
    Log("=== A) TryFindEnclosedCover survey (origin = each scene enemy, threat = player 14m away) ===");
    var findCover = typeof(EnemyCoverController).GetMethod("TryFindEnclosedCover", BindingFlags.Static | BindingFlags.Public);
    int surveyTotal = 0, surveyOk = 0;
    foreach (var e in allScene)
    {
        if (e == null || e.Sensor == null) continue;
        Vector3 origin = e.transform.position;
        // place the player 14m away on the navmesh with a clear floor
        bool placed = false;
        for (int i = 0; i < 24 && !placed; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
            NavMeshHit nh;
            if (!NavMesh.SamplePosition(origin + dir * 14f, out nh, 5f, NavMesh.AllAreas)) continue;
            RaycastHit gh;
            if (!Physics.Raycast(nh.position + Vector3.up * 0.5f, Vector3.down, out gh, 4f, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (Mathf.Abs(gh.point.y - origin.y) > 1.5f) continue;
            PlacePlayer(nh.position);
            placed = true;
        }
        if (!placed) { Log("  " + e.name + ": no spot to place player"); continue; }

        surveyTotal++;
        object[] args = new object[] { origin, player.transform, null, e.Sensor.ObstacleMask, e.Sensor.EyeHeight, 22f, 4f, 0.6f, Vector3.zero };
        bool ok = false;
        try { ok = (bool)findCover.Invoke(null, args); } catch (Exception ex) { Log("  " + e.name + " invoke ex: " + ex.Message); }
        if (ok) surveyOk++;
        Log("  " + e.name + " at " + origin.ToString("F1") + " -> " + (ok ? "COVER FOUND at " + ((Vector3)args[8]).ToString("F1") : "no cover"));
    }
    Log("  SURVEY: " + surveyOk + "/" + surveyTotal + " scene enemy positions have an enclosed cover point within 22m");

    // =========================================================================
    // B) Full drag with synthetic pocket -> does the body actually end up inside?
    // =========================================================================
    Log("=== B) Drag end-to-end with synthetic pocket ===");
    var victim = all.First(e => e != null && e.enabled && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
    var victimHealth = victim.GetComponent<HealthSystem>();
    var vStatus = victim.BodyStatus;
    var vAgent = victim.GetComponent<NavMeshAgent>();
    var medic = GameObject.Find("Enemy_Medic_1").GetComponent<EnemyAI>();
    var medicCtrl = medic.GetComponent<EnemyMedicController>();
    medic.enabled = false;
    if (medicCtrl != null) medicCtrl.enabled = false;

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
            if (col != null)
            {
                var clear = col.GetType().GetMethod("Clear", Type.EmptyTypes);
                if (clear != null) clear.Invoke(col, null);
            }
        }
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
    Log("  rescuer=" + rescuer.name + " hasTarget=" + (rescuerSensor != null && rescuerSensor.CurrentTarget != null));

    Vector3 pocketCenter = new Vector3(rescuerPos0.x - 10f, rescuerPos0.y, rescuerPos0.z);
    var dragWalls = new List<GameObject>();
    Action<Vector3, Vector3> MakeDragWall = (pos, size) =>
    {
        var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
        w.name = "ProbePocketWall";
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

    bool pocketOk = EnemyCoverController.IsEnclosedCover(pocketCenter, player.transform.position,
        rescuerSensor != null ? rescuerSensor.ObstacleMask : ~0,
        rescuerSensor != null ? rescuerSensor.EyeHeight : 1.6f, 4f);
    Log("  synthetic pocketCenter enclosed=" + pocketOk + " center=" + pocketCenter.ToString("F1"));

    if (rescue != null) rescue.enabled = rescueWasEnabled;
    await Task.Delay(100);

    Vector3 victimStart = victim.transform.position;
    int maxDrag = 0;
    float t0 = Time.realtimeSinceStartup;
    int snapAborts0 = rescue != null ? rescue.TotalSnapAborts : 0;
    int offMesh0 = rescue != null ? rescue.TotalOffMeshReleases : 0;
    int completed0 = rescue != null ? rescue.TotalDragsCompleted : 0;
    float lastLog = 0f;
    while (Time.realtimeSinceStartup - t0 < 16f)
    {
        if (rescue != null && rescue.ActiveDragCount > maxDrag) maxDrag = rescue.ActiveDragCount;
        if (Time.realtimeSinceStartup - lastLog > 1f)
        {
            lastLog = Time.realtimeSinceStartup;
            float vDist = Vector3.Distance(victim.transform.position, pocketCenter);
            Log("    t=" + (Time.realtimeSinceStartup - t0).ToString("F1") + " pairs=" + (rescue != null ? rescue.PairCount : -1)
                + " drag=" + (rescue != null ? rescue.ActiveDragCount : -1)
                + " completed=" + (rescue != null ? rescue.TotalDragsCompleted : -1)
                + " vPos=" + victim.transform.position.ToString("F1")
                + " vDistPocket=" + vDist.ToString("F1")
                + " rPos=" + rescuer.transform.position.ToString("F1"));
        }
        if (rescue != null && rescue.TotalDragsCompleted > completed0) break;
        await Task.Delay(100);
    }

    bool victimEnclosed = EnemyCoverController.IsEnclosedCover(victim.transform.position, player.transform.position,
        rescuerSensor != null ? rescuerSensor.ObstacleMask : ~0,
        rescuerSensor != null ? rescuerSensor.EyeHeight : 1.6f, 4f);
    Log("  RESULT drag: maxActiveDrag=" + maxDrag
        + " completedDelta=" + ((rescue != null ? rescue.TotalDragsCompleted : 0) - completed0)
        + " snapAbortsDelta=" + ((rescue != null ? rescue.TotalSnapAborts : 0) - snapAborts0)
        + " offMeshDelta=" + ((rescue != null ? rescue.TotalOffMeshReleases : 0) - offMesh0)
        + " victimMoved=" + Vector3.Distance(victimStart, victim.transform.position).ToString("F2")
        + " victimToPocket=" + Vector3.Distance(victim.transform.position, pocketCenter).ToString("F2")
        + " victimEnclosed=" + victimEnclosed
        + " crippled=" + vStatus.DangBiGayChan
        + " agentStopped=" + (vAgent != null && vAgent.isStopped)
        + " updatePos=" + (vAgent != null && vAgent.updatePosition));
    Log("  STATE: " + (rescue != null ? rescue.DescribeState().Replace("\n", " | ") : "no rescue"));

    foreach (var w in dragWalls) UnityEngine.Object.Destroy(w);
    if (rescue != null) rescue.enabled = false;
    victim.RescueTick = null; victim.RescueBusy = false;
    rescuer.RescueTick = null; rescuer.RescueBusy = false;
    vStatus.KhoiPhucGayChan();

    // =========================================================================
    // C) Runner intent-conflict measurement with ALL systems enabled
    // =========================================================================
    Log("=== C) Runner conflict measurement (HealRetreat + WallClimber + Squad enabled) ===");
    var healList = new List<EnemyHealRetreatController>();
    var climbList = new List<EnemyWallClimber>();
    foreach (var e in allScene)
    {
        if (e == null) continue;
        var hr = e.GetComponent<EnemyHealRetreatController>();
        if (hr != null) { hr.enabled = true; healList.Add(hr); }
        var wc = e.GetComponent<EnemyWallClimber>();
        if (wc != null) { wc.enabled = true; climbList.Add(wc); }
    }
    Log("  enabled heal=" + healList.Count + " climb=" + climbList.Count);

    // pick a healthy melee runner candidate and a far medic
    var runner = all.FirstOrDefault(e => e != null && e != victim && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_Melete"));
    var farMedic = GameObject.Find("Enemy_Medic_2") != null ? GameObject.Find("Enemy_Medic_2").GetComponent<EnemyAI>() : medic;
    var farMedicCtrl = farMedic.GetComponent<EnemyMedicController>();
    if (farMedicCtrl != null) farMedicCtrl.enabled = false;
    if (!farMedic.enabled) farMedic.enabled = true;

    // re-cripple victim, place it near the runner, place player at a distance that gives the runner a target
    vStatus.KhoiPhucGayChan();
    SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
    vStatus.ApDungGayChan();
    victim.RescueBusy = false; victim.RescueTick = null;
    if (vAgent != null && vAgent.isOnNavMesh)
    {
        NavMeshHit vnh;
        if (NavMesh.SamplePosition(runner.transform.position + runner.transform.right * 2f, out vnh, 3f, NavMesh.AllAreas)) vAgent.Warp(vnh.position);
    }
    if (rAgent != null && rAgent.isOnNavMesh) { rAgent.ResetPath(); rAgent.isStopped = true; }
    PlacePlayer(runner.transform.position + new Vector3(0f, 0f, 18f));

    if (rescue != null)
    {
        foreach (var fld in new[] { "pairs", "pairByVictim", "pairByRescuer", "pairBlockedUntil", "guardedVictims",
            "runnerCalls", "runnerByVictim", "runnerByRunner", "runnerBlockedUntil" })
        {
            var f = rescue.GetType().GetField(fld, BindingFlags.Instance | BindingFlags.NonPublic);
            object col = f != null ? f.GetValue(rescue) : null;
            if (col != null)
            {
                var clear = col.GetType().GetMethod("Clear", Type.EmptyTypes);
                if (clear != null) clear.Invoke(col, null);
            }
        }
    }
    EnemyMedicController.ClearCallRejects();
    if (rescue != null) rescue.enabled = rescueWasEnabled;
    await Task.Delay(150);

    // wait for a runner call to appear
    float tR = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - tR < 6f && (rescue == null || rescue.ActiveRunnerCount == 0)) await Task.Delay(50);
    Log("  activeRunnerCount=" + (rescue != null ? rescue.ActiveRunnerCount : -1) + " after " + (Time.realtimeSinceStartup - tR).ToString("F2") + "s");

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
            var rMedic = GameObject.Find("Enemy_Medic_2") != null ? GameObject.Find("Enemy_Medic_2").GetComponent<EnemyAI>() : medic;
            Vector3 medicPos = rMedic.transform.position;
            float flatToMedic0 = Vector3.Distance(activeRunner.transform.position, medicPos);
            Log("  runner->medic flat=" + flatToMedic0.ToString("F1") + " medic=" + rMedic.name);

            int frames = 0, tickNull = 0, disabledFrames = 0, stoppedFrames = 0, destDeviated = 0, stateChase = 0;
            int tacNull = 0;
            string lastEvent = "";
            var events = new List<string>();
            float tS = Time.realtimeSinceStartup;
            Vector3 lastDest = ag != null && ag.isOnNavMesh ? ag.destination : Vector3.zero;
            while (Time.realtimeSinceStartup - tS < 5f && rescue.ActiveRunnerCount > 0)
            {
                frames++;
                if (activeRunner.RescueTick == null) tickNull++;
                if (activeRunner.TacticalTick == null) tacNull++;
                if (!activeRunner.enabled) disabledFrames++;
                if (ag != null && ag.isOnNavMesh)
                {
                    if (ag.isStopped) stoppedFrames++;
                    float dMed = Vector3.Distance(ag.destination, medicPos);
                    float flatNow = Vector3.Distance(activeRunner.transform.position, medicPos);
                    if (flatNow > 4f && dMed > 6f)
                    {
                        destDeviated++;
                        if (events.Count < 12) events.Add("dest=" + ag.destination.ToString("F1") + " medic=" + medicPos.ToString("F1") + " distDestMedic=" + dMed.ToString("F1"));
                    }
                }
                if (activeRunner.CurrentState == EnemyState.Chase) stateChase++;
                await Task.Delay(20);
            }
            Log("  RUNNER TRACE frames=" + frames + " rescueTickNull=" + tickNull + " tacticalTickNull=" + tacNull
                + " aiDisabledFrames=" + disabledFrames + " stoppedFrames=" + stoppedFrames
                + " destDeviatedFrames=" + destDeviated + " chaseFrames=" + stateChase);
            foreach (var ev in events) Log("    dev: " + ev);
            Log("  runnerEnd pos=" + activeRunner.transform.position.ToString("F1") + " flatToMedic="
                + Vector3.Distance(activeRunner.transform.position, medicPos).ToString("F1")
                + " rescueBusy=" + activeRunner.RescueBusy
                + " healPhase=" + (hr != null ? GetF(hr, "phase").ToString() : "n/a")
                + " climbPhase=" + (wc != null ? GetF(wc, "phase").ToString() : "n/a"));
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
    try { foreach (var e in allScene) { if (e == null) continue; e.RescueTick = null; e.RescueBusy = false; if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan(); if (!e.enabled && !e.IsDead) e.enabled = true; } } catch { }
    try { if (rescue != null) rescue.enabled = rescueWasEnabled; } catch { }
    try { foreach (var m in savedMates) if (m != null) m.enabled = true; } catch { }
    Cursor.lockState = savedLock;
    Cursor.visible = savedVis;
    Time.timeScale = savedTimeScale > 0f ? savedTimeScale : 1f;
    if (player != null) player.transform.position = savedPlayerPos;
    sb.AppendLine("RESTORED");
}

string outPath = "Docs/EnemyUpgrade_Verify/probe_phase1.log";
System.IO.File.WriteAllText(outPath, sb.ToString());
return sb.ToString();
