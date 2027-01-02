using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 9: probe 8 proved the body lands on the anchor at the completion frame and then
// reverts ONE FRAME LATER to the position it held just before the anchor (not to the drag
// start, and not to the stale internal nextPosition). This probe runs the same forced drag
// four times and applies a different "who owns the body" variant at the completion instant:
//   A: keep agent.updatePosition = false, isStopped = true (agent cannot write the transform)
//   B: victim.enabled = false (no EnemyAI / hooks / ticks at all)
//   C: clear TacticalTick + RescueTick (no tactical controller, no guard)
//   D: agent.enabled = false (no NavMeshAgent at all)
// If the transform stays at the anchor in a variant, that variant's subsystem is the writer.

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
{
    if (m != null && m.enabled) { m.enabled = false; savedMates.Add(m); }
}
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
float origInvuln = (float)GetF(playerHealth, "thoiGianBatTuSerTrungDon".Replace("Ser", "Sau"));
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

Vector3 pocketCenter = rescuerHome - rescuer.transform.forward * 0f;
float origTacticalTicks = 0f;

Func<int, string, Task> RunTrial = async (variant, name) =>
{
    Log("=== TRIAL " + name + " (variant " + variant + ") ===");
    medicCtrl.enabled = false;
    medic.enabled = false;
    if (rescue != null) rescue.enabled = false;

    // Reset both actors to a known open spot with the rescuer facing the player.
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
    vAgent.speed = 0f;

    if (rAgent != null) { rAgent.enabled = true; if (rAgent.isOnNavMesh) { rAgent.Warp(rescuerHome); rAgent.ResetPath(); rAgent.isStopped = true; } }
    if (vAgent.isOnNavMesh)
    {
        NavMeshHit vnh;
        Vector3 want = rescuerHome + rescuer.transform.right * 1.6f;
        if (NavMesh.SamplePosition(want, out vnh, 3f, NavMesh.AllAreas)) vAgent.Warp(vnh.position);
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
    if (rescue != null) { rescue.enabled = rescueWasEnabled; SetF(rescue, "logRescueEvents", true); }
    float t0 = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - t0 < 8f && (rescue == null || rescue.ActiveDragCount == 0)) await Task.Yield();
    if (rescue == null || rescue.ActiveDragCount == 0)
    {
        Log("  trial aborted: drag never started (hasTarget=" + hasTarget + ")");
        if (rescue != null) SetF(rescue, "logRescueEvents", false);
        return;
    }

    object pairObj = null;
    var pairsList = rescue.GetType().GetField("pairs", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rescue) as System.Collections.IList;
    if (pairsList != null && pairsList.Count > 0)
    {
        pairObj = pairsList[0];
        SetF(pairObj, "coverPoint", pocketCenter);
        SetF(pairObj, "hasCoverPoint", true);
        if (rescuer.Mover != null) rescuer.Mover.ClearDestination();
    }
    Log("  drag active hasTarget=" + hasTarget + " v0=" + victim.transform.position.ToString("F2")
        + " pocket=" + pocketCenter.ToString("F2"));

    int frame = 0;
    bool completeSeen = false;
    Vector3 anchorPos = Vector3.zero;
    int after = -1;
    float maxDev = 0f;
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
                + " updPos=" + vAgent.updatePosition
                + " lastAnchor=" + rescue.LastDragAnchor.ToString("F2")
                + " tick=" + (victim.RescueTick != null ? victim.RescueTick.Method.Name : "none")
                + " tactical=" + (victim.TacticalTick != null ? victim.TacticalTick.Method.Name : "none"));
            // Apply the variant BEFORE the next frame's Update runs.
            if (variant == 1) { vAgent.updatePosition = false; vAgent.isStopped = true; }
            else if (variant == 2) { victim.enabled = false; }
            else if (variant == 3) { victim.TacticalTick = null; victim.RescueTick = null; }
            else if (variant == 4) { vAgent.enabled = false; }
        }
        else if (completeSeen)
        {
            after++;
            float dev = Vector3.Distance(victim.transform.position, anchorPos);
            if (dev > maxDev) maxDev = dev;
            if (after <= 6 || after % 10 == 0)
            {
                Log("  +" + after + " f=" + frame
                    + " pos=" + victim.transform.position.ToString("F2")
                    + " dev=" + dev.ToString("F2")
                    + " next=" + vAgent.nextPosition.ToString("F2")
                    + " updPos=" + vAgent.updatePosition
                    + " stop=" + vAgent.isStopped
                    + " hasPath=" + vAgent.hasPath
                    + " pairs=" + rescue.PairCount
                    + " guard=" + rescue.GuardedCount
                    + " tick=" + (victim.RescueTick != null ? victim.RescueTick.Method.Name : "none")
                    + " aiEnabled=" + victim.enabled
                    + " agEnabled=" + vAgent.enabled
                    + " state=" + victim.CurrentState);
            }
            if (after >= 40) break;
        }
        await Task.Yield();
    }
    Log("  RESULT " + name + ": completed=" + completeSeen
        + " anchor=" + anchorPos.ToString("F2")
        + " endPos=" + victim.transform.position.ToString("F2")
        + " maxDev=" + maxDev.ToString("F2")
        + " stayed=" + (maxDev < 0.25f));
    if (rescue != null) SetF(rescue, "logRescueEvents", false);
    // Restore actor state for the next trial.
    victim.enabled = true;
    vAgent.enabled = true;
    vAgent.updatePosition = true;
    vAgent.updateRotation = true;
};

try
{
    // Stage: pocket 10m behind the rescuer's home, walls around it, threat 14m away.
    SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
    vStatus.KhoiPhucGayChan();
    vStatus.ApDungGayChan();
    victim.RescueBusy = false;
    victim.RescueTick = null;
    if (vAgent != null && vAgent.isOnNavMesh)
    {
        NavMeshHit vnh;
        Vector3 want = rescuerHome + rescuer.transform.right * 1.6f;
        if (NavMesh.SamplePosition(want, out vnh, 3f, NavMesh.AllAreas)) vAgent.Warp(vnh.position);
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
        w.name = "Probe9PocketWall";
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
        + " pocket=" + pocketCenter.ToString("F2") + " player=" + player.transform.position.ToString("F2")
        + " tactical=" + (victim.TacticalTick != null ? victim.TacticalTick.Method.Name : "none")
        + " dragFollowSpeed=" + ((float)GetF(rescue, "dragFollowSpeed")).ToString("F1"));

    await RunTrial(0, "baseline (no intervention)");
    await RunTrial(1, "keep updatePosition=false");
    await RunTrial(2, "victim EnemyAI disabled");
    await RunTrial(3, "TacticalTick + RescueTick cleared");
    await RunTrial(4, "NavMeshAgent disabled");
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

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_drag9.log", sb.ToString());
return sb.ToString();
