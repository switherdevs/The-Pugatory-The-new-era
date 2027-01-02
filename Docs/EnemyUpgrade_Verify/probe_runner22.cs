using UnityEngine;
using UnityEngine.AI;
using System;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;

// Probe 22: deterministic reproduction of the F3.14 stall.
// Hypothesis: the Runner stalls at flat=4.2 / hasPath=False because its path to the medic is
// PARTIAL (the medic sits on a NavMesh island the Runner cannot reach). The controller keeps
// calling mover.MoveTo(medicPos), which returns true, and the agent walks to the partial endpoint
// and stops 4.2m short of the 3.5m nominate gate, idling until TTL.
// Test: warp the medic onto a navmesh point whose path from the Runner is PathPartial, then run
// a real Runner call and watch flat / hasPath / pathStatus / rejects / ttl.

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
var playerHealth = player.GetComponent<HealthSystem>();
SetF(playerHealth, "thoiGianBatTuSauTrungDon", 99999f);
SetF(playerHealth, "mauHienTai", playerHealth.MauToiDa);
var gameOverCtrl = UnityEngine.Object.FindFirstObjectByType<GameOverController>();
if (gameOverCtrl != null)
{
    SetF(gameOverCtrl, "isGameOverShown", false);
    var goPanel = GetF(gameOverCtrl, "gameOverPanel") as GameObject;
    if (goPanel != null) goPanel.SetActive(false);
}
Time.timeScale = 1f;

Action<Vector3> PlacePlayer = spot =>
{
    RaycastHit fh;
    float floorY = spot.y;
    if (Physics.Raycast(spot + Vector3.up * 2f, Vector3.down, out fh, 6f, ~0, QueryTriggerInteraction.Ignore)) floorY = fh.point.y;
    player.transform.position = new Vector3(spot.x, floorY + pcc.height * 0.5f + 0.05f, spot.z);
};
Action ClearRescueState = () =>
{
    if (rescue == null) return;
    foreach (var fld in new[] { "pairs", "pairByVictim", "pairByRescuer", "pairBlockedUntil", "guardedVictims",
        "runnerCalls", "runnerByVictim", "runnerByRunner", "runnerBlockedUntil" })
    {
        var f = rescue.GetType().GetField(fld, BindingFlags.Instance | BindingFlags.NonPublic);
        object col = f != null ? f.GetValue(rescue) : null;
        if (col != null) { var clear = col.GetType().GetMethod("Clear", Type.EmptyTypes); if (clear != null) clear.Invoke(col, null); }
    }
    SetF(rescue, "nextPairScanTime", Time.time + 60f);
};

var medic = GameObject.Find("Enemy_Medic_1").GetComponent<EnemyAI>();
var medicCtrl = medic.GetComponent<EnemyMedicController>();
var medic2 = GameObject.Find("Enemy_Medic_2").GetComponent<EnemyAI>();
var mAgent = medic.GetComponent<NavMeshAgent>();

var capturedLogs = new List<string>();
Application.LogCallback cb = (cond, stack, type) =>
{
    if (type == LogType.Log && cond != null && (cond.StartsWith("[Rescue]") || cond.StartsWith("[Medic]"))) capturedLogs.Add(cond);
};
Application.logMessageReceived += cb;

try
{
    var victim = all.First(e => e != null && e.enabled && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
    var victimHealth = victim.GetComponent<HealthSystem>();
    var vStatus = victim.BodyStatus;
    var vAgent = victim.GetComponent<NavMeshAgent>();
    var rescuer = all.Where(e => e != null && e != medic && e != victim && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_Melete"))
        .OrderBy(e => Vector3.Distance(e.transform.position, medic.transform.position)).First();

    ClearRescueState();
    foreach (var e in allScene) { if (e == null) continue; e.RescueBusy = false; e.RescueTick = null; }
    EnemyMedicController.ClearCallRejects();

    if (!medic.enabled && !medic.IsDead) medic.enabled = true;
    if (!medicCtrl.enabled) medicCtrl.enabled = true;
    vStatus.KhoiPhucGayChan();
    SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
    vStatus.ApDungGayChan();
    if (!victim.enabled && !victim.IsDead) victim.enabled = true;
    SetF(medicCtrl, "victim", null);
    SetF(medicCtrl, "phase", Enum.Parse(medicCtrl.GetType()
        .GetField("phase", BindingFlags.Instance | BindingFlags.NonPublic).FieldType, "Idle"));
    medic.enabled = false;
    if (medic.Mover != null) medic.Mover.Stop();
    PlacePlayer(victim.transform.position + Vector3.right * 90f);

    // Pick a runner candidate first (so we know the start point for reachability tests).
    EnemyAI runner = null;
    NavMeshAgent rAg = null;
    foreach (var cand in allScene.Where(e => e != null && e != victim && e != medic && e != medic2
                 && e != rescuer && !e.IsDead && !e.IsMedic && !e.IsCrippled
                 && e.GetComponent<EnemyWallClimber>() != null
                 && e.GetComponent<NavMeshAgent>() != null)
             .OrderBy(e => e.name.StartsWith("Enemy_Melete") ? 0 : 1))
    {
        if (!cand.enabled && !cand.IsDead) cand.enabled = true;
        var ag = cand.GetComponent<NavMeshAgent>();
        NavMeshHit rh;
        if (ag != null && ag.enabled && NavMesh.SamplePosition(cand.transform.position, out rh, 6f, NavMesh.AllAreas))
        {
            runner = cand; rAg = ag;
            break;
        }
    }
    if (runner == null) { Log("NO RUNNER"); }
    else
    {
        // Scan navmesh points around the victim at ~28m for one whose path from the Runner is PARTIAL.
        Vector3 anchor = victim.transform.position;
        Vector3 partialSpot = Vector3.zero;
        bool foundPartial = false;
        int partialCount = 0, completeCount = 0;
        var pathTmp = new NavMeshPath();
        for (int ring = 0; ring < 3 && !foundPartial; ring++)
        {
            float radius = 28f + ring * 6f;
            for (int i = 0; i < 72; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, i * 5f, 0f) * Vector3.forward;
                NavMeshHit nh;
                if (!NavMesh.SamplePosition(anchor + dir * radius, out nh, 4f, NavMesh.AllAreas)) continue;
                bool ok = NavMesh.CalculatePath(rAg.transform.position, nh.position, NavMesh.AllAreas, pathTmp);
                if (ok && pathTmp.status == NavMeshPathStatus.PathComplete) { completeCount++; continue; }
                partialCount++;
                if (!foundPartial)
                {
                    partialSpot = nh.position;
                    foundPartial = true;
                }
            }
        }
        Log("islandScan: partialCandidates=" + partialCount + " completeCandidates=" + completeCount
            + " foundPartial=" + foundPartial + (foundPartial ? " spot=" + partialSpot.ToString("F1") : ""));
        if (!foundPartial)
        {
            Log("no disconnected navmesh island found near the victim -> cannot reproduce this way");
        }
        else
        {
            mAgent.enabled = false;
            medic.transform.position = partialSpot;
            await Task.Yield();
            mAgent.enabled = true;
            if (mAgent.isOnNavMesh) { mAgent.Warp(partialSpot); mAgent.ResetPath(); mAgent.isStopped = true; }

            // Runner 9m from the medic, on its own (reachable) island.
            bool warped = false;
            for (int i = 0; i < 24 && !warped; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
                NavMeshHit nh;
                if (NavMesh.SamplePosition(partialSpot + dir * 9f, out nh, 4f, NavMesh.AllAreas))
                {
                    if (rAg.isOnNavMesh) rAg.Warp(nh.position);
                    warped = true;
                }
            }
            if (!warped && rAg.isOnNavMesh) rAg.Warp(anchor);

            var probePath = new NavMeshPath();
            NavMesh.CalculatePath(rAg.transform.position, medic.transform.position, NavMesh.AllAreas, probePath);
            Log("staged: medicPos=" + medic.transform.position.ToString("F1")
                + " medicOnNav=" + mAgent.isOnNavMesh
                + " runnerPos=" + rAg.transform.position.ToString("F1")
                + " runnerOnNav=" + rAg.isOnNavMesh
                + " d0=" + Vector3.Distance(rAg.transform.position, medic.transform.position).ToString("F2")
                + " rawPathStatus=" + probePath.status
                + " rawEndDist=" + (probePath.corners.Length > 0
                    ? Vector3.Distance(probePath.corners[probePath.corners.Length - 1], medic.transform.position).ToString("F2") : "n/a"));

            var rClimber = runner.GetComponent<EnemyWallClimber>();
            var rHeal = runner.GetComponent<EnemyHealRetreatController>();
            if (rClimber != null) rClimber.enabled = true;
            if (rHeal != null) rHeal.enabled = true;
            if (!runner.enabled && !runner.IsDead) runner.enabled = true;
            runner.RescueBusy = false; runner.RescueTick = null;
            await Task.Delay(220);

            var mCreateRunner = rescue.GetType().GetMethod("CreateRunnerCall", BindingFlags.Instance | BindingFlags.NonPublic);
            mCreateRunner.Invoke(rescue, new object[] { runner, victim });
            SetF(rescue, "nextPairScanTime", Time.time + 60f);
            rescue.enabled = true;
            SetF(rescue, "logRescueEvents", true);

            float nextSample = 0f;
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 10f && rescue.ActiveRunnerCount > 0)
            {
                if (Time.realtimeSinceStartup >= nextSample)
                {
                    nextSample = Time.realtimeSinceStartup + 0.5f;
                    Log("  t=" + (Time.realtimeSinceStartup - t0).ToString("F1")
                        + " flat=" + Vector3.Distance(rAg.transform.position, medic.transform.position).ToString("F2")
                        + " hasPath=" + rAg.hasPath
                        + " pathStatus=" + rAg.pathStatus
                        + " remDist=" + rAg.remainingDistance.ToString("F2")
                        + " stopDist=" + rAg.stoppingDistance.ToString("F2")
                        + " isStopped=" + rAg.isStopped
                        + " dest=" + (rAg.hasPath ? rAg.destination.ToString("F1") : "-")
                        + " medPhase=" + GetF(medicCtrl, "phase")
                        + " rejected=" + EnemyMedicController.IsCallRejected(victim, medicCtrl));
                }
                await Task.Delay(25);
            }
            Log("end: runners=" + rescue.ActiveRunnerCount + " runnerBusy=" + runner.RescueBusy
                + " rejects=" + rescue.TotalRunnerRejects + " ttl=" + rescue.TotalRunnerTtlReleases
                + " flat=" + Vector3.Distance(rAg.transform.position, medic.transform.position).ToString("F2")
                + " medPhase=" + GetF(medicCtrl, "phase")
                + " medVictim=" + (medicCtrl.CurrentVictim != null ? medicCtrl.CurrentVictim.name : "null"));
            Log("logs: " + (capturedLogs.Count == 0 ? "(none)" : string.Join(" || ", capturedLogs)));
        }
    }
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

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_runner22.log", sb.ToString());
return sb.ToString();
