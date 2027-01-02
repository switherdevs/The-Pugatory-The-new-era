using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 18: why did `agent.nextPosition = anchor` not stick during the REAL drag release?
// probe_drag7 (after the fixes) showed: gap holds 1.50m, resyncs=0, but at completion the
// [Rescue] anchor commit log read nextPos back as the STALE (5.31,-145.40) immediately after
// assigning (2.48,-144.77), and the body snapped to (5.31,-145.40) when updatePosition
// returned to true. probe 12's C2 (same assignment) held in a controlled setup, so the live
// state must differ. This probe runs the proven probe-7 staging (real drag), then tests
// commit strategies against the live released victim and prints the immediate readback.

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

try
{
    medicCtrl.enabled = false;
    medic.enabled = false;

    var victim = all.First(e => e != null && e.enabled && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
    var victimHealth = victim.GetComponent<HealthSystem>();
    var vStatus = victim.BodyStatus;
    var vAgent = victim.GetComponent<NavMeshAgent>();

    SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
    vStatus.KhoiPhucGayChan();
    vStatus.ApDungGayChan();
    victim.RescueBusy = false;
    victim.RescueTick = null;

    var rescuer = all.Where(e => e != null && e != medic && e != victim && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_Melete"))
        .OrderBy(e => Vector3.Distance(e.transform.position, medic.transform.position)).First();
    if (!rescuer.enabled) rescuer.enabled = true;
    var rAgent = rescuer.GetComponent<NavMeshAgent>();

    if (rescue != null)
    {
        foreach (var fld in new[] { "pairs", "pairByVictim", "pairByRescuer", "pairBlockedUntil", "guardedVictims",
            "runnerCalls", "runnerByVictim", "runnerByRunner", "runnerBlockedUntil" })
        {
            var f = rescue.GetType().GetField(fld, BindingFlags.Instance | BindingFlags.NonPublic);
            object col = f != null ? f.GetValue(rescue) : null;
            if (col != null) { var clear = col.GetType().GetMethod("Clear", Type.EmptyTypes); if (clear != null) clear.Invoke(col, null); }
        }
        SetF(rescue, "nextPairScanTime", 0f);
    }
    EnemyCoverController.ReleaseReservation(victim);
    EnemyCoverController.ReleaseReservation(rescuer);
    foreach (var e in new[] { rescuer, victim }) { e.RescueTick = null; e.RescueBusy = false; }

    if (vAgent != null && vAgent.isOnNavMesh)
    {
        NavMeshHit vnh;
        Vector3 want = rescuer.transform.position + rescuer.transform.right * 1.6f;
        bool sampledWant = NavMesh.SamplePosition(want, out vnh, 3f, NavMesh.AllAreas);
        bool warpOk = sampledWant && vAgent.Warp(vnh.position);
        Log("stage warp: onNav=" + vAgent.isOnNavMesh + " sampled=" + sampledWant
            + (sampledWant ? (" want=" + vnh.position.ToString("F2")) : string.Empty)
            + " warpOk=" + warpOk + " vPosNow=" + victim.transform.position.ToString("F2"));
    }
    else
    {
        Log("stage warp SKIPPED: agent=" + (vAgent != null) + " onNav=" + (vAgent != null && vAgent.isOnNavMesh));
    }
    // Robustness: if the warp did not take, force the body next to the rescuer.
    if (Vector3.Distance(victim.transform.position, rescuer.transform.position) > 4f)
    {
        NavMeshHit rh;
        if (NavMesh.SamplePosition(rescuer.transform.position, out rh, 4f, NavMesh.AllAreas))
        {
            if (vAgent != null)
            {
                bool wasEnabled = vAgent.enabled;
                vAgent.enabled = false;
                victim.transform.position = rh.position;
                await Task.Yield();
                vAgent.enabled = true;
                bool w2 = vAgent.Warp(rh.position);
                if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.isStopped = true; }
                Log("stage warp2: wasEnabled=" + wasEnabled + " warp2=" + w2
                    + " vPos=" + victim.transform.position.ToString("F2")
                    + " onNav=" + vAgent.isOnNavMesh);
            }
        }
    }

    var rescuerSensor = rescuer.Sensor;
    Vector3 rescuerPos0 = rescuer.transform.position;
    SetF(rescuer, "enableRandomPatrol", false);
    SetF(rescuer, "lockStateFromInspector", true);
    SetF(rescuer, "state", EnemyState.Idle);
    if (rAgent != null && rAgent.isOnNavMesh) { rAgent.ResetPath(); rAgent.isStopped = true; }

    bool foundLosDir = false;
    for (int i = 0; i < 24 && !foundLosDir; i++)
    {
        Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
        Vector3 cand = rescuerPos0 + dir * 14f;
        NavMeshHit nh;
        if (!NavMesh.SamplePosition(cand, out nh, 4f, NavMesh.AllAreas)) continue;
        RaycastHit gh;
        if (!Physics.Raycast(nh.position + Vector3.up * 0.5f, Vector3.down, out gh, 3f, ~0, QueryTriggerInteraction.Ignore)) continue;
        if (Mathf.Abs(gh.point.y - rescuerPos0.y) > 0.5f) continue;
        float flat = Mathf.Sqrt((nh.position.x - rescuerPos0.x) * (nh.position.x - rescuerPos0.x)
            + (nh.position.z - rescuerPos0.z) * (nh.position.z - rescuerPos0.z));
        if (flat < 12f || flat > 16f) continue;
        float standY = gh.point.y + pcc.height * 0.5f + 0.05f;
        player.transform.position = new Vector3(nh.position.x, standY, nh.position.z);
        rescuer.transform.rotation = Quaternion.LookRotation(
            new Vector3(nh.position.x - rescuerPos0.x, 0f, nh.position.z - rescuerPos0.z).normalized);
        if (rAgent != null && rAgent.isOnNavMesh) { rAgent.ResetPath(); rAgent.isStopped = true; }
        float tAcq = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tAcq < 1.2f && (rescuerSensor == null || rescuerSensor.CurrentTarget == null))
            await Task.Delay(50);
        if (rescuerSensor != null && rescuerSensor.CurrentTarget != null) foundLosDir = true;
    }

    Vector3 pocketCenter = new Vector3(rescuerPos0.x - 10f, rescuerPos0.y, rescuerPos0.z);
    NavMeshHit pocketHit;
    if (NavMesh.SamplePosition(pocketCenter, out pocketHit, 6f, NavMesh.AllAreas)) pocketCenter = pocketHit.position;

    Action<Vector3, Vector3> MakeWall = (pos, size) =>
    {
        var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
        w.name = "Probe18PocketWall";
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

    Log("staging: victim=" + victim.name + " rescuer=" + rescuer.name + " los=" + foundLosDir
        + " rescuer0=" + rescuerPos0.ToString("F2") + " victim0=" + victim.transform.position.ToString("F2")
        + " pocket=" + pocketCenter.ToString("F2") + " vAgents=" + victim.GetComponents<NavMeshAgent>().Length
        + " sameAgent=" + object.ReferenceEquals(vAgent, victim.Mover != null ? victim.Mover.Agent : null));

    if (rescue != null) SetF(rescue, "logRescueEvents", true);
    if (rescue != null) rescue.enabled = rescueWasEnabled;

    float t0 = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - t0 < 8f && (rescue == null || rescue.ActiveDragCount == 0)) await Task.Delay(20);
    Log("drag active after " + (Time.realtimeSinceStartup - t0).ToString("F2") + "s");

    object pairObj = null;
    if (rescue != null)
    {
        var pairsList = rescue.GetType().GetField("pairs", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rescue) as System.Collections.IList;
        if (pairsList != null && pairsList.Count > 0)
        {
            pairObj = pairsList[0];
            SetF(pairObj, "coverPoint", pocketCenter);
            SetF(pairObj, "hasCoverPoint", true);
            var rm = rescuer.Mover;
            if (rm != null) rm.ClearDestination();
        }
    }
    Log("forced coverPoint=" + pocketCenter.ToString("F2") + " pair=" + (pairObj != null));

    float ts = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - ts < 8f && (rescue == null || rescue.TotalDragsCompleted == 0)) await Task.Delay(25);
    await Task.Delay(120);

    Vector3 anchor = rescue != null ? rescue.LastDragAnchor : victim.transform.position;
    Log("drag done: completed=" + (rescue != null ? rescue.TotalDragsCompleted : -1)
        + " anchor=" + anchor.ToString("F2") + " vPos=" + victim.transform.position.ToString("F2")
        + " vNext=" + vAgent.nextPosition.ToString("F2")
        + " upd=" + vAgent.updatePosition + " onNav=" + vAgent.isOnNavMesh
        + " enabled=" + vAgent.enabled + " stopped=" + vAgent.isStopped
        + " crippled=" + victim.IsCrippled + " guardTick=" + (victim.RescueTick != null));

    // ---- Strategy tests against the LIVE released victim ----
    Func<string, Func<Vector3, Task>, Vector3, Task> RunS = async (name, commit, target) =>
    {
        await Task.Delay(60);
        Vector3 before = victim.transform.position;
        await commit(target);
        string imm = "imm[next=" + vAgent.nextPosition.ToString("F2")
            + " pos=" + victim.transform.position.ToString("F2")
            + " upd=" + vAgent.updatePosition + " onNav=" + vAgent.isOnNavMesh
            + " enabled=" + vAgent.enabled + "]";
        float maxDev = 0f, endDev = 0f;
        string f1 = "";
        for (int f = 1; f <= 25; f++)
        {
            await Task.Yield();
            float dev = Vector3.Distance(victim.transform.position, target);
            if (dev > maxDev) maxDev = dev;
            endDev = dev;
            if (f == 1) f1 = "f1[pos=" + victim.transform.position.ToString("F2")
                + " next=" + vAgent.nextPosition.ToString("F2") + " dev=" + dev.ToString("F2") + "]";
        }
        Log("  [" + name + "] before=" + before.ToString("F2") + " target=" + target.ToString("F2"));
        Log("    " + imm);
        Log("    " + f1);
        Log("    RESULT " + name + ": endDev=" + endDev.ToString("F2") + " maxDev=" + maxDev.ToString("F2")
            + " HOLDS=" + (endDev < 0.35f) + " updAfter=" + vAgent.updatePosition);
    };

    Vector3 targetP = anchor;
    Log("strategy target=" + targetP.ToString("F2") + " base=" + victim.transform.position.ToString("F2"));

    await RunS("A nextPosition only (upd=true)", async p =>
    {
        vAgent.nextPosition = p;
        await Task.Yield();
    }, targetP);

    await RunS("B isStopped=false, nextPosition, ResetPath, isStopped", async p =>
    {
        vAgent.isStopped = false;
        vAgent.nextPosition = p;
        vAgent.ResetPath();
        vAgent.isStopped = true;
        await Task.Yield();
    }, targetP);

    await RunS("C Warp (upd=true)", async p =>
    {
        bool w = vAgent.Warp(p);
        Log("    Warp returned " + w);
        await Task.Yield();
    }, targetP);

    await RunS("D disable agent, transform, enable", async p =>
    {
        vAgent.enabled = false;
        victim.transform.position = p;
        for (int k = 0; k < 4; k++) await Task.Yield();
        vAgent.enabled = true;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        await Task.Yield();
    }, targetP);

    await RunS("E disable agent, transform+next, enable", async p =>
    {
        vAgent.enabled = false;
        victim.transform.position = p;
        for (int k = 0; k < 4; k++) await Task.Yield();
        vAgent.enabled = true;
        vAgent.nextPosition = p;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        await Task.Yield();
    }, targetP);

    await RunS("F upd=false, next, transform, upd=true (current release order)", async p =>
    {
        vAgent.updatePosition = false;
        vAgent.updateRotation = false;
        vAgent.nextPosition = p;
        victim.transform.position = p;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        await Task.Yield();
    }, targetP);

    await RunS("G upd=false, next, transform, yield3, upd=true", async p =>
    {
        vAgent.updatePosition = false;
        vAgent.updateRotation = false;
        vAgent.nextPosition = p;
        victim.transform.position = p;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        for (int k = 0; k < 3; k++) await Task.Yield();
        vAgent.nextPosition = p;
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        await Task.Yield();
    }, targetP);

    // Park with updatePosition=false: does the body stay and does the agent still work after?
    await RunS("H park upd=false (no re-enable)", async p =>
    {
        vAgent.updatePosition = false;
        vAgent.updateRotation = false;
        vAgent.nextPosition = p;
        victim.transform.position = p;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        await Task.Yield();
    }, targetP);

    // Leave the agent parked: does the crippled body keep its anchor for a second?
    Log("final: vPos=" + victim.transform.position.ToString("F2") + " next=" + vAgent.nextPosition.ToString("F2")
        + " upd=" + vAgent.updatePosition + " anchor=" + anchor.ToString("F2"));
    await Task.Delay(300);
    Log("after 0.3s: vPos=" + victim.transform.position.ToString("F2") + " next=" + vAgent.nextPosition.ToString("F2")
        + " upd=" + vAgent.updatePosition + " dAnchor=" + Vector3.Distance(victim.transform.position, anchor).ToString("F2"));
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

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_agent2.log", sb.ToString());
return sb.ToString();
