using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 11: probe 9 proved the NavMeshAgent is the writer that reverts the body one frame after
// the drag completes, and that keeping updatePosition=false (variant 1) or disabling the agent
// (variant 4) holds the transform at the anchor. This probe runs the REAL drag and applies a
// different anchor-commit strategy at the completion instant, then measures where the body ends
// up 40 frames later:
//   S0: current ReleaseVictim behaviour (warp while updatePosition=false, then enable) = baseline
//   S1: disable agent -> set transform -> enable agent -> Warp(anchor) -> ResetPath/isStopped
//   S2: enable updatePosition first -> Warp(anchor) -> nextPosition=anchor -> ResetPath/isStopped
//       -> re-assert Warp(anchor) for 5 frames if the transform drifts > 0.05m
//   S3: never re-enable updatePosition (hold the transform), nextPosition kept on the anchor

var sb = new StringBuilder();
Action<string> Log = s => sb.AppendLine(s);
Func<object, string, object> GetF = (o, n) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
Action<object, string, object> SetF = (o, n, v) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(o, v);

var savedLock = Cursor.lockState; var savedVis = Cursor.visible;
float savedTimeScale = Time.timeScale;
Time.timeScale = 1f;

var medic = GameObject.Find("Enemy_Medic_1").GetComponent<EnemyAI>();
var medicCtrl = medic.GetComponent<EnemyMedicController>();
var rescue = UnityEngine.Object.FindFirstObjectByType<EnemyCrippledRescueController>();
bool rescueWasEnabled = rescue != null && rescue.enabled;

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
    if (m != null && m.enabled) { m.enabled = false; savedMates.Add(m); }
var savedClimb = new List<EnemyWallClimber>();
var savedHeal = new List<EnemyHealRetreatController>();
foreach (var e in allScene)
{
    var wc = e.GetComponent<EnemyWallClimber>();
    if (wc != null && wc.enabled) { wc.enabled = false; savedClimb.Add(wc); }
    var hr = e.GetComponent<EnemyHealRetreatController>();
    if (hr != null && hr.enabled) { hr.enabled = false; savedHeal.Add(hr); }
}
await Task.Delay(200);

var all = EnemyAI.AllEnemies.ToArray();
var player = GameObject.FindGameObjectWithTag("Player");
var savedPlayerPos = player.transform.position;
var pcc = player.GetComponent<CharacterController>();
var playerHealth = player.GetComponent<HealthSystem>();
float origInvuln = (float)GetF(playerHealth, "thoiGianBatTuSauTrungDon");
var gameOverCtrl = UnityEngine.Object.FindFirstObjectByType<GameOverController>();
if (playerHealth.DaChet) { playerHealth.HoiSinh(); if (pcc != null) pcc.enabled = true; }
SetF(playerHealth, "mauHienTai", playerHealth.MauToiDa);
SetF(playerHealth, "thoiGianBatTuSauTrungDon", 99999f);
if (gameOverCtrl != null)
{
    SetF(gameOverCtrl, "isGameOverShown", false);
    var goPanel = GetF(gameOverCtrl, "gameOverPanel") as GameObject;
    if (goPanel != null) goPanel.SetActive(false);
}
Time.timeScale = 1f;
var walls = new List<GameObject>();

var victim = all.First(e => e != null && e.enabled && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
var victimHealth = victim.GetComponent<HealthSystem>();
var vStatus = victim.BodyStatus;
var vAgent = victim.GetComponent<NavMeshAgent>();
var rescuer = all.Where(e => e != null && e != medic && e != victim && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_Melete"))
    .OrderBy(e => Vector3.Distance(e.transform.position, medic.transform.position)).First();
var rAgent = rescuer.GetComponent<NavMeshAgent>();
var rescuerSensor = rescuer.Sensor;
Vector3 rescuerHome = rescuer.transform.position;
Vector3 playerSpot = rescuerHome;
bool playerPlaced = false;
Vector3 pocketCenter = rescuerHome;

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

Func<int, string, Task> RunTrial = async (strategy, name) =>
{
    Log("=== TRIAL " + name + " (S" + strategy + ") ===");
    medicCtrl.enabled = false;
    medic.enabled = false;
    if (rescue != null) rescue.enabled = false;

    ClearCoordinator();
    EnemyCoverController.ReleaseReservation(victim);
    EnemyCoverController.ReleaseReservation(rescuer);
    foreach (var e in allScene) { if (e == null) continue; e.RescueTick = null; e.RescueBusy = false; }
    victim.enabled = true;
    vAgent.enabled = true;
    vAgent.updatePosition = true;
    vAgent.updateRotation = true;
    SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
    vStatus.KhoiPhucGayChan();
    vStatus.ApDungGayChan();

    if (rAgent != null) { rAgent.enabled = true; if (rAgent.isOnNavMesh) { rAgent.Warp(rescuerHome); rAgent.ResetPath(); rAgent.isStopped = true; } }
    {
        NavMeshHit vnh;
        Vector3 want = rescuerHome + rescuer.transform.right * 1.6f;
        if (NavMesh.SamplePosition(want, out vnh, 4f, NavMesh.AllAreas)) vAgent.Warp(vnh.position);
    }
    SetF(rescuer, "enableRandomPatrol", false);
    SetF(rescuer, "lockStateFromInspector", true);
    SetF(rescuer, "state", EnemyState.Idle);
    if (playerPlaced) player.transform.position = playerSpot;
    rescuer.transform.rotation = Quaternion.LookRotation(
        new Vector3(player.transform.position.x - rescuer.transform.position.x, 0f,
                    player.transform.position.z - rescuer.transform.position.z).normalized);
    if (rAgent != null && rAgent.isOnNavMesh) { rAgent.ResetPath(); rAgent.isStopped = true; }
    float tAcq = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - tAcq < 1.5f && (rescuerSensor == null || rescuerSensor.CurrentTarget == null)) await Task.Delay(40);
    bool hasTarget = rescuerSensor != null && rescuerSensor.CurrentTarget != null;

    int completed0 = rescue != null ? rescue.TotalDragsCompleted : 0;
    if (rescue != null) { rescue.enabled = true; SetF(rescue, "logRescueEvents", false); }
    float t0 = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - t0 < 8f && (rescue == null || rescue.ActiveDragCount == 0)) await Task.Yield();
    if (rescue == null || rescue.ActiveDragCount == 0)
    {
        Log("  trial aborted: drag never started (hasTarget=" + hasTarget + ")");
        return;
    }

    var pairsList = rescue.GetType().GetField("pairs", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rescue) as System.Collections.IList;
    if (pairsList != null && pairsList.Count > 0)
    {
        object pairObj = pairsList[0];
        SetF(pairObj, "coverPoint", pocketCenter);
        SetF(pairObj, "hasCoverPoint", true);
        if (rescuer.Mover != null) rescuer.Mover.ClearDestination();
    }

    int frame = 0;
    bool completeSeen = false;
    Vector3 anchorPos = Vector3.zero;
    int after = -1;
    float maxDev = 0f;
    int corrections = 0;
    while (frame < 900)
    {
        frame++;
        bool completed = rescue.TotalDragsCompleted > completed0;
        if (completed && !completeSeen)
        {
            completeSeen = true;
            after = 0;
            anchorPos = victim.transform.position;
            Log("  COMPLETE f=" + frame + " anchorPos=" + anchorPos.ToString("F2")
                + " next=" + vAgent.nextPosition.ToString("F2")
                + " updPos=" + vAgent.updatePosition + " stop=" + vAgent.isStopped
                + " offMeshLink=" + vAgent.isOnOffMeshLink
                + " pathStatus=" + vAgent.pathStatus
                + " spd=" + vAgent.speed.ToString("F2")
                + " baseOffset=" + vAgent.baseOffset.ToString("F2"));

            if (strategy == 1)
            {
                // Re-seat the agent from the transform.
                vAgent.enabled = false;
                victim.transform.position = anchorPos;
                vAgent.enabled = true;
                vAgent.Warp(anchorPos);
                vAgent.ResetPath();
                vAgent.isStopped = true;
                vAgent.updatePosition = true;
                vAgent.updateRotation = true;
            }
            else if (strategy == 2)
            {
                // Hand control back first, then force the agent onto the anchor.
                vAgent.updatePosition = true;
                vAgent.updateRotation = true;
                vAgent.Warp(anchorPos);
                vAgent.nextPosition = anchorPos;
                vAgent.ResetPath();
                vAgent.isStopped = true;
            }
            else if (strategy == 3)
            {
                vAgent.updatePosition = false;
                vAgent.updateRotation = false;
                vAgent.Warp(anchorPos);
                vAgent.nextPosition = anchorPos;
                vAgent.ResetPath();
                vAgent.isStopped = true;
            }
        }
        else if (completeSeen)
        {
            after++;
            float dev = Vector3.Distance(victim.transform.position, anchorPos);
            if (dev > maxDev) maxDev = dev;
            if (strategy == 2 && after <= 5 && dev > 0.05f)
            {
                // Settle guard: re-assert the anchor while the agent re-seeds.
                victim.transform.position = anchorPos;
                vAgent.Warp(anchorPos);
                vAgent.nextPosition = anchorPos;
                vAgent.ResetPath();
                vAgent.isStopped = true;
                corrections++;
                Log("    [settle] +" + after + " dev=" + dev.ToString("F2") + " -> warped back");
            }
            if (after <= 4 || after % 10 == 0)
            {
                Log("  +" + after + " f=" + frame
                    + " pos=" + victim.transform.position.ToString("F2")
                    + " dev=" + Vector3.Distance(victim.transform.position, anchorPos).ToString("F2")
                    + " next=" + vAgent.nextPosition.ToString("F2")
                    + " updPos=" + vAgent.updatePosition
                    + " stop=" + vAgent.isStopped
                    + " hasPath=" + vAgent.hasPath
                    + " vel=" + vAgent.velocity.magnitude.ToString("F2")
                    + " desVel=" + vAgent.desiredVelocity.magnitude.ToString("F2")
                    + " offMesh=" + vAgent.isOnOffMeshLink
                    + " pairs=" + rescue.PairCount + " guard=" + rescue.GuardedCount
                    + " aiEnabled=" + victim.enabled + " agEnabled=" + vAgent.enabled);
            }
            if (after >= 40) break;
        }
        await Task.Yield();
    }
    float endDev = Vector3.Distance(victim.transform.position, anchorPos);
    Log("  RESULT " + name + ": completed=" + completeSeen
        + " anchor=" + anchorPos.ToString("F2")
        + " endPos=" + victim.transform.position.ToString("F2")
        + " endDev=" + endDev.ToString("F2")
        + " maxDev=" + maxDev.ToString("F2")
        + " corrections=" + corrections
        + " STUCK=" + (endDev < 0.25f));
    // Restore actor state for the next trial.
    victim.enabled = true;
    vAgent.enabled = true;
    vAgent.updatePosition = true;
    vAgent.updateRotation = true;
};

try
{
    SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
    vStatus.KhoiPhucGayChan();
    vStatus.ApDungGayChan();
    victim.RescueBusy = false;
    victim.RescueTick = null;
    {
        NavMeshHit vnh;
        Vector3 want = rescuerHome + rescuer.transform.right * 1.6f;
        if (NavMesh.SamplePosition(want, out vnh, 4f, NavMesh.AllAreas)) vAgent.Warp(vnh.position);
    }
    SetF(rescuer, "enableRandomPatrol", false);
    SetF(rescuer, "lockStateFromInspector", true);
    SetF(rescuer, "state", EnemyState.Idle);
    if (rAgent != null && rAgent.isOnNavMesh) { rAgent.ResetPath(); rAgent.isStopped = true; }

    bool foundLosDir = false;
    for (int i = 0; i < 24 && !foundLosDir; i++)
    {
        Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
        Vector3 cand = rescuerHome + dir * 14f;
        NavMeshHit nh;
        if (!NavMesh.SamplePosition(cand, out nh, 4f, NavMesh.AllAreas)) continue;
        RaycastHit gh;
        if (!Physics.Raycast(nh.position + Vector3.up * 0.5f, Vector3.down, out gh, 3f, ~0, QueryTriggerInteraction.Ignore)) continue;
        if (Mathf.Abs(gh.point.y - rescuerHome.y) > 0.5f) continue;
        float flat = Mathf.Sqrt((nh.position.x - rescuerHome.x) * (nh.position.x - rescuerHome.x)
            + (nh.position.z - rescuerHome.z) * (nh.position.z - rescuerHome.z));
        if (flat < 12f || flat > 16f) continue;
        float standY = gh.point.y + pcc.height * 0.5f + 0.05f;
        playerSpot = new Vector3(nh.position.x, standY, nh.position.z);
        player.transform.position = playerSpot;
        rescuer.transform.rotation = Quaternion.LookRotation(
            new Vector3(nh.position.x - rescuerHome.x, 0f, nh.position.z - rescuerHome.z).normalized);
        if (rAgent != null && rAgent.isOnNavMesh) { rAgent.ResetPath(); rAgent.isStopped = true; }
        float tAcq = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tAcq < 1.2f && (rescuerSensor == null || rescuerSensor.CurrentTarget == null))
            await Task.Delay(40);
        if (rescuerSensor != null && rescuerSensor.CurrentTarget != null) { foundLosDir = true; playerPlaced = true; }
    }

    pocketCenter = new Vector3(rescuerHome.x - 10f, rescuerHome.y, rescuerHome.z);
    NavMeshHit pocketHit;
    if (NavMesh.SamplePosition(pocketCenter, out pocketHit, 6f, NavMesh.AllAreas)) pocketCenter = pocketHit.position;
    Action<Vector3, Vector3> MakeWall = (pos, size) =>
    {
        var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
        w.name = "Probe11PocketWall";
        w.transform.position = pos;
        w.transform.localScale = size;
        walls.Add(w);
    };
    float dragTop = pocketCenter.y + 2.5f;
    MakeWall(new Vector3(pocketCenter.x + 2.6f, dragTop, pocketCenter.z), new Vector3(0.5f, 4f, 6.5f));
    MakeWall(new Vector3(pocketCenter.x - 2.6f, dragTop, pocketCenter.z), new Vector3(0.5f, 4f, 6.5f));
    MakeWall(new Vector3(pocketCenter.x, dragTop, pocketCenter.z + 2.6f), new Vector3(6.5f, 4f, 0.5f));
    MakeWall(new Vector3(pocketCenter.x, dragTop, pocketCenter.z - 2.6f), new Vector3(6.5f, 4f, 0.5f));
    await Task.Delay(100);

    Log("staging: los=" + foundLosDir + " rescuerHome=" + rescuerHome.ToString("F2")
        + " pocket=" + pocketCenter.ToString("F2") + " player=" + player.transform.position.ToString("F2"));

    await RunTrial(0, "baseline current code");
    await RunTrial(1, "disable agent -> transform -> enable -> Warp");
    await RunTrial(2, "updatePosition first -> Warp -> settle guard");
    await RunTrial(3, "hold updatePosition=false");
}
catch (Exception ex)
{
    Log("EXCEPTION " + ex);
}
finally
{
    foreach (var w in walls) if (w != null) UnityEngine.Object.Destroy(w);
    try { if (rescue != null) { rescue.enabled = rescueWasEnabled; SetF(rescue, "logRescueEvents", false); } } catch { }
    try { foreach (var e in allScene) { if (e == null) continue; e.RescueTick = null; e.RescueBusy = false; if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan(); if (!e.enabled && !e.IsDead) e.enabled = true; var a = e.GetComponent<NavMeshAgent>(); if (a != null) { a.enabled = true; a.updatePosition = true; a.updateRotation = true; } } } catch { }
    try { foreach (var m in savedMates) if (m != null) m.enabled = true; } catch { }
    try { foreach (var c in savedClimb) if (c != null) c.enabled = true; } catch { }
    try { foreach (var h in savedHeal) if (h != null) h.enabled = true; } catch { }
    Cursor.lockState = savedLock;
    Cursor.visible = savedVis;
    Time.timeScale = savedTimeScale > 0f ? savedTimeScale : 1f;
    if (player != null) player.transform.position = savedPlayerPos;
    try { if (playerHealth != null) SetF(playerHealth, "thoiGianBatTuSauTrungDon", origInvuln); } catch { }
    sb.AppendLine("RESTORED");
}

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_anchor.log", sb.ToString());
return sb.ToString();
