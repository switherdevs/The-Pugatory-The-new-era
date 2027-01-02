using UnityEngine;
using UnityEngine.AI;
using System;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;

// Phase 1 confirmation probe (read-only w.r.t. gameplay code).
//  B3) Drag with a clean coordinator state: capture the exact abort reason and the
//      victim/rescuer trace, and whether the victim ends up at the chosen pocket.
//  C3) Runner with HealRetreat + WallClimber + Squad enabled: force the climber into
//      Approach and log every contest on the Runner's destination / ownership.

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
    // The CharacterController resolves collisions on the next move and can refuse/revert a bare
    // transform write, leaving the player where it was (measured: the C3 Runner call aborted with
    // "player close" because the player was still 13m from the victim instead of 21m). Disable it
    // for the teleport, then re-enable.
    bool ccWasEnabled = pcc != null && pcc.enabled;
    if (ccWasEnabled) pcc.enabled = false;
    player.transform.position = new Vector3(spot.x, floorY + pcc.height * 0.5f + 0.05f, spot.z);
    if (ccWasEnabled) pcc.enabled = true;
    Physics.SyncTransforms();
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
    var medic2 = GameObject.Find("Enemy_Medic_2").GetComponent<EnemyAI>();
    var medicCtrl = medic.GetComponent<EnemyMedicController>();
    var medic2Ctrl = medic2.GetComponent<EnemyMedicController>();
    medic.enabled = false;
    if (medicCtrl != null) medicCtrl.enabled = false;

    // =========================================================================
    // B3) Drag: clean state, capture abort reason + where the body ends up
    // =========================================================================
    Log("=== B3) Drag transport with clean coordinator state ===");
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

    // Put the player ~14m away with LOS so the rescuer has a threat to hide from.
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
    Log("  rescuer=" + rescuer.name + " threatAcquired=" + foundLos + " r0=" + rescuerPos0.ToString("F1") + " v0=" + victim.transform.position.ToString("F1"));

    capturedLogs.Clear();
    if (rescue != null) rescue.enabled = rescueWasEnabled;
    await Task.Delay(100);
    float t0 = Time.realtimeSinceStartup;
    int completed0 = rescue != null ? rescue.TotalDragsCompleted : 0;
    int resync0 = rescue != null ? rescue.TotalCarryResyncs : 0;
    float lastLog = 0f;
    Vector3 pocketSeen = Vector3.zero;
    float pocketDistAtEnd = -1f;
    while (Time.realtimeSinceStartup - t0 < 18f)
    {
        if (rescue != null && pocketSeen == Vector3.zero)
        {
            var pairsField = rescue.GetType().GetField("pairs", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rescue) as System.Collections.IList;
            if (pairsField != null && pairsField.Count > 0)
            {
                var p = pairsField[0];
                bool has = (bool)GetF(p, "hasCoverPoint");
                if (has) pocketSeen = (Vector3)GetF(p, "coverPoint");
            }
        }
        if (Time.realtimeSinceStartup - lastLog > 1f)
        {
            lastLog = Time.realtimeSinceStartup;
            float rvFlat = Mathf.Sqrt((rescuer.transform.position.x - victim.transform.position.x) * (rescuer.transform.position.x - victim.transform.position.x)
                + (rescuer.transform.position.z - victim.transform.position.z) * (rescuer.transform.position.z - victim.transform.position.z));
            float dy = Mathf.Abs(rescuer.transform.position.y - victim.transform.position.y);
            string phaseStr = "?";
            if (rescue != null)
            {
                var pairsField = rescue.GetType().GetField("pairs", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rescue) as System.Collections.IList;
                if (pairsField != null && pairsField.Count > 0) phaseStr = GetF(pairsField[0], "phase").ToString();
            }
            Log("    t=" + (Time.realtimeSinceStartup - t0).ToString("F1")
                + " pairs=" + (rescue != null ? rescue.PairCount : -1)
                + " phase=" + phaseStr
                + " rvFlat=" + rvFlat.ToString("F2") + " dy=" + dy.ToString("F2")
                + " rPos=" + rescuer.transform.position.ToString("F1") + " vPos=" + victim.transform.position.ToString("F1")
                + " vDistPocket=" + (pocketSeen != Vector3.zero ? Vector3.Distance(victim.transform.position, pocketSeen).ToString("F1") : "n/a"));
        }
        if (rescue != null && rescue.TotalDragsCompleted > completed0) break;
        await Task.Delay(60);
    }
    if (pocketSeen != Vector3.zero) pocketDistAtEnd = Vector3.Distance(victim.transform.position, pocketSeen);
    Log("  abort logs (" + capturedLogs.Count + "):");
    foreach (var l in capturedLogs) Log("    " + l);
    // Is the enclosure check failing because of the drop-point nudge (the body is anchored
    // ~1.15m off the pocket so the rescuer's agent is not overlapped), or because the pocket
    // itself does not pass the check at the end of the drag? Evaluate both points with the same
    // threat/mask the controller used, so the answer is unambiguous.
    LayerMask enclMask = rescuerSensor != null ? rescuerSensor.ObstacleMask : ~0;
    float enclEye = rescuerSensor != null ? rescuerSensor.EyeHeight : 1.6f;
    bool pocketEnclosed = pocketSeen != Vector3.zero
        && EnemyCoverController.IsEnclosedCover(pocketSeen, player.transform.position, enclMask, enclEye, 4f);
    Log("  RESULT: completed=" + (rescue != null ? rescue.TotalDragsCompleted - completed0 : -1)
        + " resyncs=" + (rescue != null ? rescue.TotalCarryResyncs - resync0 : -1)
        + " pocket=" + pocketSeen.ToString("F1")
        + " victimToPocket=" + pocketDistAtEnd.ToString("F2")
        + " pocketEnclosed=" + pocketEnclosed
        + " victimEnclosed=" + EnemyCoverController.IsEnclosedCover(victim.transform.position, player.transform.position,
            enclMask, enclEye, 4f)
        + " playerPos=" + player.transform.position.ToString("F1")
        + " victimOnMesh=" + (vAgent != null && vAgent.isOnNavMesh)
        + " vY=" + victim.transform.position.y.ToString("F2") + " rY=" + rescuer.transform.position.y.ToString("F2"));

    if (rescue != null) { rescue.enabled = false; SetF(rescue, "logRescueEvents", false); }
    victim.RescueTick = null; victim.RescueBusy = false;
    rescuer.RescueTick = null; rescuer.RescueBusy = false;
    vStatus.KhoiPhucGayChan();
    SetF(rescuer, "lockStateFromInspector", false);

    // =========================================================================
    // C3) Runner contest: all systems enabled, forced climber approach
    // =========================================================================
    Log("=== C3) Runner contest (HealRetreat + WallClimber + Squad enabled) ===");
    foreach (var e in allScene)
    {
        if (e == null) continue;
        var hr = e.GetComponent<EnemyHealRetreatController>(); if (hr != null) hr.enabled = true;
        var wc = e.GetComponent<EnemyWallClimber>(); if (wc != null) wc.enabled = true;
        if (!e.enabled && !e.IsDead) e.enabled = true;
    }
    if (medic2Ctrl != null) medic2Ctrl.enabled = true;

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
    // Medics beyond the 35m auto-acquire radius so only the Runner can call them.
    WarpFarFrom(medic.GetComponent<NavMeshAgent>(), victim.transform.position, 38f);
    WarpFarFrom(medic2.GetComponent<NavMeshAgent>(), victim.transform.position, 40f);
    // Player far enough that no Runner abort triggers (15m) but inside Chase range (25m).
    PlacePlayer(victim.transform.position + Vector3.right * 21f);
    if (runnerAgent != null && runnerAgent.isOnNavMesh) { runnerAgent.ResetPath(); runnerAgent.isStopped = true; }

    ClearCoordinator();
    EnemyMedicController.ClearCallRejects();
    var c3Events = new List<string>();
    Application.LogCallback c3Cb = (cond, stack, type) =>
    {
        if (type == LogType.Log && cond != null && cond.StartsWith("[Rescue]")) c3Events.Add(cond);
    };
    Application.logMessageReceived += c3Cb;
    if (rescue != null) SetF(rescue, "logRescueEvents", true);
    if (rescue != null) rescue.enabled = rescueWasEnabled;
    await Task.Delay(150);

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
            var wc = activeRunner.GetComponent<EnemyWallClimber>();
            var hr = activeRunner.GetComponent<EnemyHealRetreatController>();
            Vector3 medicPos = medic2.transform.position;
            Log("  runnerPos=" + activeRunner.transform.position.ToString("F1")
                + " medic2Pos=" + medicPos.ToString("F1")
                + " flatToMedic=" + Vector3.Distance(activeRunner.transform.position, medicPos).ToString("F1")
                + " state=" + activeRunner.CurrentState + " enabled=" + activeRunner.enabled
                + " climb=" + (wc != null ? GetF(wc, "phase").ToString() : "n/a")
                + " healPhase=" + (hr != null ? GetF(hr, "phase").ToString() : "n/a"));

            int frames = 0, tickNull = 0, aiDisabled = 0, stopped = 0, destOffMedic = 0, climbingFrames = 0;
            float maxDestDev = 0f;
            var events = new List<string>();
            float tS = Time.realtimeSinceStartup;
            bool forced = false;
            while (Time.realtimeSinceStartup - tS < 6f && rescue.ActiveRunnerCount > 0)
            {
                frames++;
                if (activeRunner.RescueTick == null) tickNull++;
                if (!activeRunner.enabled) aiDisabled++;
                if (wc != null && GetF(wc, "phase").ToString() != "None") climbingFrames++;
                if (ag != null && ag.isOnNavMesh)
                {
                    if (ag.isStopped) stopped++;
                    // Compare against the medic's LIVE position: medic2 is an active medic AI and
                    // walks while the runner is calling it, so a snapshot taken before the loop
                    // makes a correct "run to the medic" destination look like a deviation
                    // (measured: dest stayed 6.5m from the stale snapshot while tracking the
                    // medic's new position).
                    float dMed = Vector3.Distance(ag.destination, medic2.transform.position);
                    if (dMed > maxDestDev) maxDestDev = dMed;
                    if (dMed > 6f)
                    {
                        destOffMedic++;
                        if (events.Count < 16)
                            events.Add("t=" + (Time.realtimeSinceStartup - tS).ToString("F2") + " dest=" + ag.destination.ToString("F1")
                                + " distDestMedic=" + dMed.ToString("F1") + " stopped=" + ag.isStopped
                                + " enabled=" + activeRunner.enabled + " tick=" + (activeRunner.RescueTick != null)
                                + " climb=" + (wc != null ? GetF(wc, "phase").ToString() : "n/a")
                                + " state=" + activeRunner.CurrentState);
                    }
                }
                // Half-way in, force the climber into Approach to exercise the contest surface.
                if (!forced && Time.realtimeSinceStartup - tS > 1.0f && wc != null)
                {
                    forced = true;
                    var approachEnum = Enum.Parse(GetF(wc, "phase").GetType(), "Approach");
                    SetF(wc, "phase", approachEnum);
                    SetF(wc, "phaseStartTime", Time.time);
                    SetF(wc, "basePos", activeRunner.transform.position + activeRunner.transform.forward * 2.5f);
                    Log("    [force] climber phase=Approach basePos=" + ((Vector3)GetF(wc, "basePos")).ToString("F1"));
                }
                await Task.Delay(20);
            }
            Log("  RUNNER TRACE frames=" + frames + " rescueTickNull=" + tickNull + " aiDisabled=" + aiDisabled
                + " stopped=" + stopped + " destOffMedicFrames=" + destOffMedic + " maxDestDevFromMedic=" + maxDestDev.ToString("F1")
                + " climbFrames=" + climbingFrames);
            foreach (var ev in events) Log("    " + ev);
            Log("  runnerEnd pos=" + activeRunner.transform.position.ToString("F1")
                + " flatToMedic=" + Vector3.Distance(activeRunner.transform.position, medicPos).ToString("F1")
                + " rescueBusy=" + activeRunner.RescueBusy
                + " enabled=" + activeRunner.enabled
                + " climb=" + (wc != null ? GetF(wc, "phase").ToString() : "n/a")
                + " healPhase=" + (hr != null ? GetF(hr, "phase").ToString() : "n/a"));
        }
    }
    Log("  C3 events (" + c3Events.Count + "):");
    foreach (var ev in c3Events) Log("    " + ev);
    Application.logMessageReceived -= c3Cb;
    if (rescue != null) SetF(rescue, "logRescueEvents", false);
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

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_phase2.log", sb.ToString());
return sb.ToString();
