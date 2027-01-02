using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 17: in the LIVE crippled state (BodyStatus lock + guard tick + coordinator running),
// why did `agent.nextPosition = point` not stick? After a real drag completes, the victim's
// agent is enabled, updatePosition=true, and the body sits at the wrong spot (probe 7).
// We now try 5 commit strategies to move the body to a target point 3m away and watch 25 frames.
//   S0: updatePosition=true; nextPosition=P; transform=P; ResetPath; isStopped
//   S1: updatePosition=false; nextPosition=P; transform=P; ResetPath; isStopped  (current release order)
//   S2: updatePosition=false; transform=P; nextPosition=P; ResetPath; isStopped
//   S3: updatePosition=false; transform=P; ResetPath; isStopped; (yield 3 frames); updatePosition=true
//   S4: updatePosition=false; nextPosition=P; transform=P; (yield 3); updatePosition=true; ResetPath; isStopped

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

try
{
    medicCtrl.enabled = false;
    medic.enabled = false;
    if (rescue != null) rescue.enabled = false;
    foreach (var fld in new[] { "pairs", "pairByVictim", "pairByRescuer", "pairBlockedUntil", "guardedVictims",
        "runnerCalls", "runnerByVictim", "runnerByRunner", "runnerBlockedUntil" })
    {
        var f = rescue.GetType().GetField(fld, BindingFlags.Instance | BindingFlags.NonPublic);
        object col = f != null ? f.GetValue(rescue) : null;
        if (col != null) { var clear = col.GetType().GetMethod("Clear", Type.EmptyTypes); if (clear != null) clear.Invoke(col, null); }
    }
    SetF(rescue, "nextPairScanTime", 0f);
    EnemyCoverController.ReleaseReservation(victim);
    EnemyCoverController.ReleaseReservation(rescuer);
    victim.enabled = true;
    vAgent.enabled = true;
    vAgent.updatePosition = true;
    vAgent.updateRotation = true;
    SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
    vStatus.KhoiPhucGayChan();
    vStatus.ApDungGayChan();
    if (rAgent != null && rAgent.isOnNavMesh) { rAgent.Warp(rescuerHome); rAgent.ResetPath(); rAgent.isStopped = true; }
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
        player.transform.position = new Vector3(nh.position.x, standY, nh.position.z);
        rescuer.transform.rotation = Quaternion.LookRotation(
            new Vector3(nh.position.x - rescuerHome.x, 0f, nh.position.z - rescuerHome.z).normalized);
        if (rAgent != null && rAgent.isOnNavMesh) { rAgent.ResetPath(); rAgent.isStopped = true; }
        float tAcq = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tAcq < 1.2f && (rescuerSensor == null || rescuerSensor.CurrentTarget == null))
            await Task.Delay(40);
        if (rescuerSensor != null && rescuerSensor.CurrentTarget != null) foundLosDir = true;
    }

    Vector3 pocketCenter = new Vector3(rescuerHome.x - 10f, rescuerHome.y, rescuerHome.z);
    NavMeshHit pocketHit;
    if (NavMesh.SamplePosition(pocketCenter, out pocketHit, 6f, NavMesh.AllAreas)) pocketCenter = pocketHit.position;
    Action<Vector3, Vector3> MakeWall = (pos, size) =>
    {
        var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
        w.name = "Probe17PocketWall";
        w.transform.position = pos;
        w.transform.localScale = size;
        walls.Add(w);
    };
    float dragTop = pocketCenter.y + 2.5f;
    MakeWall(new Vector3(pocketCenter.x + 2.6f, dragTop, pocketCenter.z), new Vector3(0.5f, 4f, 6.5f));
    MakeWall(new Vector3(pocketCenter.x - 2.6f, dragTop, pocketCenter.z), new Vector3(0.5f, 4f, 6.5f));
    MakeWall(new Vector3(pocketCenter.x, dragTop, pocketCenter.z + 2.6f), new Vector3(6.5f, 4f, 2.5f));
    MakeWall(new Vector3(pocketCenter.x, dragTop, pocketCenter.z - 2.6f), new Vector3(6.5f, 4f, 2.5f));
    await Task.Delay(100);

    // Run one real drag to completion so the victim ends up in the LIVE crippled/guarded state.
    if (rescue != null) { rescue.enabled = true; SetF(rescue, "logRescueEvents", false); }
    int completed0 = rescue != null ? rescue.TotalDragsCompleted : 0;
    float t0 = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - t0 < 8f && (rescue == null || rescue.ActiveDragCount == 0)) await Task.Yield();
    if (rescue == null || rescue.ActiveDragCount == 0) { Log("drag never started"); }
    else
    {
        var pairsList = rescue.GetType().GetField("pairs", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rescue) as System.Collections.IList;
        object pairObj = pairsList != null && pairsList.Count > 0 ? pairsList[0] : null;
        if (pairObj != null)
        {
            SetF(pairObj, "coverPoint", pocketCenter);
            SetF(pairObj, "hasCoverPoint", true);
            if (rescuer.Mover != null) rescuer.Mover.ClearDestination();
        }
        float tw = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tw < 12f && rescue.TotalDragsCompleted == completed0) await Task.Delay(25);
        await Task.Delay(150);
        Log("drag done: completed=" + rescue.TotalDragsCompleted + " anchor=" + rescue.LastDragAnchor.ToString("F2")
            + " pos=" + victim.transform.position.ToString("F2")
            + " updPos=" + vAgent.updatePosition + " onNav=" + vAgent.isOnNavMesh
            + " crippled=" + victim.IsCrippled + " guarded=" + rescue.GuardedCount
            + " guardTick=" + (victim.RescueTick != null));
    }

    // Now probe the commit strategies against the live state.
    Func<string, Func<Vector3, Task>, Vector3, Task> RunStrategy = async (name, commit, target) =>
    {
        await Task.Delay(60);
        Vector3 before = victim.transform.position;
        bool updBefore = vAgent.updatePosition;
        await commit(target);
        string immediate = "imm[next=" + vAgent.nextPosition.ToString("F2")
            + " pos=" + victim.transform.position.ToString("F2")
            + " upd=" + vAgent.updatePosition + "]";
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
        Log("  [" + name + "] before=" + before.ToString("F2") + " target=" + target.ToString("F2")
            + " updBefore=" + updBefore);
        Log("    " + immediate);
        Log("    " + f1);
        Log("    RESULT " + name + ": endDev=" + endDev.ToString("F2") + " maxDev=" + maxDev.ToString("F2")
            + " HOLDS=" + (endDev < 0.35f) + " updAfter=" + vAgent.updatePosition);
    };

    // Pick a target 3m from the current body, on the mesh.
    Vector3 basePos = victim.transform.position;
    Vector3 targetP = basePos + new Vector3(0f, 0f, 3f);
    NavMeshHit th;
    if (NavMesh.SamplePosition(targetP, out th, 5f, NavMesh.AllAreas)) targetP = th.position;
    Log("strategy target=" + targetP.ToString("F2") + " from=" + basePos.ToString("F2"));

    await RunStrategy("S0 upd=true first, next, transform", async p =>
    {
        vAgent.updatePosition = true; vAgent.updateRotation = true;
        vAgent.nextPosition = p; victim.transform.position = p;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        await Task.Yield();
    }, targetP);

    await RunStrategy("S1 upd=false, next, transform, stop", async p =>
    {
        vAgent.updatePosition = false; vAgent.updateRotation = false;
        vAgent.nextPosition = p; victim.transform.position = p;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        vAgent.updatePosition = true; vAgent.updateRotation = true;
        await Task.Yield();
    }, targetP);

    await RunStrategy("S2 upd=false, transform, next, stop", async p =>
    {
        vAgent.updatePosition = false; vAgent.updateRotation = false;
        victim.transform.position = p; vAgent.nextPosition = p;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        vAgent.updatePosition = true; vAgent.updateRotation = true;
        await Task.Yield();
    }, targetP);

    await RunStrategy("S3 upd=false, transform, stop, yield 3, upd=true", async p =>
    {
        vAgent.updatePosition = false; vAgent.updateRotation = false;
        victim.transform.position = p;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        for (int k = 0; k < 3; k++) await Task.Yield();
        vAgent.nextPosition = p;
        vAgent.updatePosition = true; vAgent.updateRotation = true;
        await Task.Yield();
    }, targetP);

    await RunStrategy("S4 upd=false, next, transform, yield 3, upd=true", async p =>
    {
        vAgent.updatePosition = false; vAgent.updateRotation = false;
        vAgent.nextPosition = p; victim.transform.position = p;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        for (int k = 0; k < 3; k++) await Task.Yield();
        vAgent.nextPosition = p;
        vAgent.updatePosition = true; vAgent.updateRotation = true;
        await Task.Yield();
    }, targetP);

    await RunStrategy("S5 keep upd=false (park)", async p =>
    {
        vAgent.updatePosition = false; vAgent.updateRotation = false;
        victim.transform.position = p;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        await Task.Yield();
    }, targetP);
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

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_anchor2.log", sb.ToString());
return sb.ToString();
