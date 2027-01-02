using UnityEngine;
using UnityEngine.AI;
using System;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;

// Probe 21: F3.14 Runner stall diagnosis.
// run8 trace: Runner walked 9.0 -> 4.2m from the medic, then hasPath=False / stop=False / spd=30
// for ~4s until TTL. Nominate gate is runnerNominateDistance=3.5m, stoppingDistance=1.75m.
// Question: did the agent ARRIVE (short of the gate) or is the medic on an unreachable island
// (partial path)? Log destination, remainingDistance, pathStatus, stoppingDistance, and a raw
// CalculatePath from runner to medic.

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
Func<NavMeshAgent, Vector3, float, bool> WarpToRadius = (ag, center, radius) =>
{
    if (ag == null || !ag.enabled) return false;
    for (int i = 0; i < 24; i++)
    {
        Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
        NavMeshHit nh;
        if (NavMesh.SamplePosition(center + dir * radius, out nh, Mathf.Max(3f, radius * 0.5f), NavMesh.AllAreas)) return ag.Warp(nh.position);
    }
    return false;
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
Action ResetMedicCooldowns = () =>
{
    if (rescue == null) return;
    foreach (var name in new[] { "reacquireBlockedUntil", "callRejects" })
    {
        var f = rescue.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        object col = f != null ? f.GetValue(rescue) : null;
        if (col != null) { var clear = col.GetType().GetMethod("Clear", Type.EmptyTypes); if (clear != null) clear.Invoke(col, null); }
    }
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
    ResetMedicCooldowns();

    medic.enabled = false;
    if (medic.Mover != null) medic.Mover.Stop();
    bool medicWarp = WarpFarFrom(mAgent, victim.transform.position, 28f);
    PlacePlayer(victim.transform.position + Vector3.right * 90f);

    EnemyAI runner = null;
    NavMeshAgent rAg = null;
    float d0 = -1f;
    foreach (var cand in allScene.Where(e => e != null && e != victim && e != medic && e != medic2
                 && e != rescuer && !e.IsDead && !e.IsMedic && !e.IsCrippled
                 && e.GetComponent<EnemyWallClimber>() != null
                 && e.GetComponent<NavMeshAgent>() != null)
             .OrderBy(e => e.name.StartsWith("Enemy_Melete") ? 0 : 1))
    {
        if (!cand.enabled && !cand.IsDead) cand.enabled = true;
        var ag = cand.GetComponent<NavMeshAgent>();
        if (WarpToRadius(ag, medic.transform.position, 9f))
        {
            runner = cand; rAg = ag;
            d0 = Vector3.Distance(ag.transform.position, medic.transform.position);
            break;
        }
    }

    Log("staging: medicWarp=" + medicWarp + " runner=" + (runner != null ? runner.name : "null")
        + " d0=" + d0.ToString("F2")
        + " medicPos=" + medic.transform.position.ToString("F1")
        + " medicOnNav=" + (mAgent != null && mAgent.isOnNavMesh)
        + " medicAgentEnabled=" + (mAgent != null && mAgent.enabled));
    if (runner == null) { Log("NO RUNNER"); }
    else
    {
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

        // Raw reachability check, independent of the controller.
        var probePath = new NavMeshPath();
        bool calcOk = NavMesh.CalculatePath(rAg.transform.position, medic.transform.position, NavMesh.AllAreas, probePath);
        Log("rawPath: calc=" + calcOk + " status=" + probePath.status + " corners=" + probePath.corners.Length
            + " endCorner=" + (probePath.corners.Length > 0 ? probePath.corners[probePath.corners.Length - 1].ToString("F1") : "none")
            + " cornerDistToMedic=" + (probePath.corners.Length > 0
                ? Vector3.Distance(probePath.corners[probePath.corners.Length - 1], medic.transform.position).ToString("F2") : "n/a"));

        NavMeshHit medSample;
        bool medOnMesh = NavMesh.SamplePosition(medic.transform.position, out medSample, 3f, NavMesh.AllAreas);
        Log("medicSample: found=" + medOnMesh + " at=" + (medOnMesh ? medSample.position.ToString("F1") : "none")
            + " offBy=" + (medOnMesh ? medSample.distance.ToString("F2") : "n/a"));

        var mover = runner.Mover;
        float nextSample = 0f;
        float t0 = Time.realtimeSinceStartup;
        int sampleCount = 0;
        while (Time.realtimeSinceStartup - t0 < 10f && rescue.ActiveRunnerCount > 0)
        {
            if (Time.realtimeSinceStartup >= nextSample)
            {
                nextSample = Time.realtimeSinceStartup + 0.5f;
                sampleCount++;
                float flat = Vector3.Distance(rAg.transform.position, medic.transform.position);
                Log("  t=" + (Time.realtimeSinceStartup - t0).ToString("F1")
                    + " rPos=" + rAg.transform.position.ToString("F1")
                    + " mPos=" + medic.transform.position.ToString("F1")
                    + " flat=" + flat.ToString("F2")
                    + " dest=" + (rAg.hasPath ? rAg.destination.ToString("F1") : "-")
                    + " destToMedic=" + (rAg.hasPath ? Vector3.Distance(rAg.destination, medic.transform.position).ToString("F2") : "-")
                    + " hasPath=" + rAg.hasPath
                    + " pathPending=" + rAg.pathPending
                    + " pathStatus=" + rAg.pathStatus
                    + " remDist=" + rAg.remainingDistance.ToString("F2")
                    + " stopDist=" + rAg.stoppingDistance.ToString("F2")
                    + " isStopped=" + rAg.isStopped
                    + " vel=" + rAg.velocity.magnitude.ToString("F1")
                    + " moverHasDest=" + GetF(mover, "hasDestination")
                    + " medPhase=" + GetF(medicCtrl, "phase")
                    + " medVictim=" + (medicCtrl.CurrentVictim != null ? medicCtrl.CurrentVictim.name : "null")
                    + " rejected=" + EnemyMedicController.IsCallRejected(victim, medicCtrl));
            }
            await Task.Delay(25);
        }
        Log("end: runners=" + rescue.ActiveRunnerCount + " runnerBusy=" + runner.RescueBusy
            + " runnerRejects=" + rescue.TotalRunnerRejects + " ttl=" + rescue.TotalRunnerTtlReleases
            + " flat=" + Vector3.Distance(rAg.transform.position, medic.transform.position).ToString("F2"));
        Log("logs: " + (capturedLogs.Count == 0 ? "(none)" : string.Join(" || ", capturedLogs)));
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

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_runner14.log", sb.ToString());
return sb.ToString();
