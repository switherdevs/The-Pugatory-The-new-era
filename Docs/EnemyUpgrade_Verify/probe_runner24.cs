using UnityEngine;
using UnityEngine.AI;
using System;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;

// Probe 24: deterministically prove the F3.14 stall fix.
// run8 signature: Runner closed 9.0 -> 4.2m then sat with hasPath=False / isStopped=False / spd=30
// for ~4.9s until "[Rescue] Runner ket thuc: ttl". That is an agent at the end of a PARTIAL path.
// Earlier probes tried to move the MEDIC onto a disconnected island and Warp landed 192m away.
// Here the RUNNER is the one placed on an island, using the proven deterministic resync
// (disable agent -> move transform -> re-enable -> updatePosition -> ResetPath/velocity/isStopped).
// Expected AFTER the fix: TotalRunnerUnreachable++ and the call ends with "no route" (not "ttl"),
// in well under the 7s TTL.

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
        "runnerCalls", "runnerByVictim", "runnerByRunner", "runnerBlockedUntil", "runnerUnreachableUntil" })
    {
        var f = rescue.GetType().GetField(fld, BindingFlags.Instance | BindingFlags.NonPublic);
        object col = f != null ? f.GetValue(rescue) : null;
        if (col != null) { var clear = col.GetType().GetMethod("Clear", Type.EmptyTypes); if (clear != null) clear.Invoke(col, null); }
    }
    SetF(rescue, "nextPairScanTime", Time.time + 60f);
};
// Deterministic agent resync (probe 19/20 winner): disable -> move transform -> enable ->
// updatePosition=true -> ResetPath/velocity=0/isStopped=true. Warp is NOT used because it has
// been observed to land hundreds of metres away while still returning true.
Action<NavMeshAgent, Vector3> HardPlace = (ag, target) =>
{
    ag.enabled = false;
    ag.transform.position = target;
    ag.enabled = true;
    ag.updatePosition = true;
    if (ag.isOnNavMesh)
    {
        ag.ResetPath();
        ag.velocity = Vector3.zero;
        ag.isStopped = true;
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
        if (ag != null && ag.enabled && ag.isOnNavMesh) { runner = cand; rAg = ag; break; }
    }
    if (runner == null) { Log("NO RUNNER"); }
    else
    {
        NavMeshHit vh;
        if (NavMesh.SamplePosition(victim.transform.position + Vector3.right * 2f, out vh, 6f, NavMesh.AllAreas))
        {
            HardPlace(rAg, vh.position);
        }
        await Task.Yield();
        Log("runnerStart pos=" + rAg.transform.position.ToString("F1") + " onNav=" + rAg.isOnNavMesh);

        // Find a navmesh point whose route to the medic is PARTIAL: the exact geometry of the run8
        // stall. Scan rings around the medic so the distance is realistic (not 200m away).
        Vector3 medicPos0 = medic.transform.position;
        Vector3 islandSpot = Vector3.zero;
        bool found = false;
        int partial = 0, complete = 0;
        var tmp = new NavMeshPath();
        for (int ring = 0; ring < 6 && !found; ring++)
        {
            float radius = 10f + ring * 8f;
            for (int i = 0; i < 120; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, i * 3f, 0f) * Vector3.forward;
                NavMeshHit nh;
                if (!NavMesh.SamplePosition(medicPos0 + dir * radius, out nh, 4f, NavMesh.AllAreas)) continue;
                bool ok = NavMesh.CalculatePath(nh.position, medicPos0, NavMesh.AllAreas, tmp);
                if (ok && tmp.status == NavMeshPathStatus.PathComplete) { complete++; continue; }
                partial++;
                if (!found) { islandSpot = nh.position; found = true; }
            }
        }
        Log("islandScan: partial=" + partial + " complete=" + complete + " found=" + found
            + (found ? " spot=" + islandSpot.ToString("F1") : ""));
        if (!found)
        {
            Log("no unreachable navmesh island near the medic -> cannot reproduce this way");
        }
        else
        {
            HardPlace(rAg, islandSpot);
            await Task.Yield();
            var probePath = new NavMeshPath();
            bool calcOk = NavMesh.CalculatePath(rAg.transform.position, medicPos0, NavMesh.AllAreas, probePath);
            Log("staged: medicPos=" + medic.transform.position.ToString("F1")
                + " medicOnNav=" + mAgent.isOnNavMesh
                + " runnerPos=" + rAg.transform.position.ToString("F1")
                + " runnerOnNav=" + rAg.isOnNavMesh
                + " d0=" + Vector3.Distance(rAg.transform.position, medic.transform.position).ToString("F2")
                + " rawCalc=" + calcOk + " rawStatus=" + probePath.status);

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
            while (Time.realtimeSinceStartup - t0 < 9f && rescue.ActiveRunnerCount > 0)
            {
                if (Time.realtimeSinceStartup >= nextSample)
                {
                    nextSample = Time.realtimeSinceStartup + 0.5f;
                    Log("  t=" + (Time.realtimeSinceStartup - t0).ToString("F1")
                        + " flat=" + Vector3.Distance(rAg.transform.position, medic.transform.position).ToString("F2")
                        + " hasPath=" + rAg.hasPath
                        + " pathStatus=" + rAg.pathStatus
                        + " isStopped=" + rAg.isStopped
                        + " vel=" + rAg.velocity.magnitude.ToString("F1")
                        + " unreachable=" + rescue.TotalRunnerUnreachable
                        + " ttl=" + rescue.TotalRunnerTtlReleases
                        + " runners=" + rescue.ActiveRunnerCount
                        + " medPhase=" + GetF(medicCtrl, "phase")
                        + " rejected=" + EnemyMedicController.IsCallRejected(victim, medicCtrl));
                }
                await Task.Delay(25);
            }
            Log("end: elapsed=" + (Time.realtimeSinceStartup - t0).ToString("F2") + "s"
                + " runners=" + rescue.ActiveRunnerCount
                + " runnerBusy=" + runner.RescueBusy
                + " unreachable=" + rescue.TotalRunnerUnreachable
                + " ttl=" + rescue.TotalRunnerTtlReleases
                + " rejects=" + rescue.TotalRunnerRejects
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

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_runner24.log", sb.ToString());
return sb.ToString();
