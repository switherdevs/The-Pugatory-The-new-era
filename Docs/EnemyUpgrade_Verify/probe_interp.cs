using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 15: probe 14 showed the drag body advances only ~57% of the commanded step per frame
// (dSampled == dPred, so the NavMesh sample is NOT clamping it). Something overwrites the
// transform between our write and the next frame read. The victim carries a Rigidbody with
// interpolation = Interpolate (kinematic). This probe runs the same forced drag three times,
// toggling Rigidbody.interpolation, and reports bodyOverPred for each.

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
var vRb = victim.GetComponent<Rigidbody>();
var rescuer = all.Where(e => e != null && e != medic && e != victim && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_Melete"))
    .OrderBy(e => Vector3.Distance(e.transform.position, medic.transform.position)).First();
var rAgent = rescuer.GetComponent<NavMeshAgent>();
var rescuerSensor = rescuer.Sensor;
Vector3 rescuerHome = rescuer.transform.position;
Vector3 pocketCenter = rescuerHome + new Vector3(-10f, 0f, 0f);

try
{
    Action<Vector3, Vector3> MakeWall = (pos, size) =>
    {
        var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
        w.name = "Probe15PocketWall";
        w.transform.position = pos;
        w.transform.localScale = size;
        walls.Add(w);
    };
    {
        NavMeshHit ph;
        if (NavMesh.SamplePosition(pocketCenter, out ph, 6f, NavMesh.AllAreas)) pocketCenter = ph.position;
        float dragTop = pocketCenter.y + 2.5f;
        MakeWall(new Vector3(pocketCenter.x + 2.6f, dragTop, pocketCenter.z), new Vector3(0.5f, 4f, 6.5f));
        MakeWall(new Vector3(pocketCenter.x - 2.6f, dragTop, pocketCenter.z), new Vector3(0.5f, 4f, 6.5f));
        MakeWall(new Vector3(pocketCenter.x, dragTop, pocketCenter.z + 2.6f), new Vector3(6.5f, 4f, 2.5f));
        MakeWall(new Vector3(pocketCenter.x, dragTop, pocketCenter.z - 2.6f), new Vector3(6.5f, 4f, 2.5f));
    }

    Action ClearAll = () =>
    {
        foreach (var fld in new[] { "pairs", "pairByVictim", "pairByRescuer", "pairBlockedUntil", "guardedVictims",
            "runnerCalls", "runnerByVictim", "runnerByRunner", "runnerBlockedUntil" })
        {
            var f = rescue.GetType().GetField(fld, BindingFlags.Instance | BindingFlags.NonPublic);
            object col = f != null ? f.GetValue(rescue) : null;
            if (col != null) { var clear = col.GetType().GetMethod("Clear", Type.EmptyTypes); if (clear != null) clear.Invoke(col, null); }
        }
        SetF(rescue, "nextPairScanTime", 0f);
    };

    // Stage LOS once.
    medicCtrl.enabled = false;
    medic.enabled = false;
    if (rescue != null) rescue.enabled = false;
    ClearAll();
    EnemyCoverController.ReleaseReservation(victim);
    EnemyCoverController.ReleaseReservation(rescuer);
    victim.enabled = true;
    vAgent.enabled = true;
    vAgent.updatePosition = true;
    vAgent.updateRotation = true;
    vStatus.KhoiPhucGayChan();
    vStatus.ApDungGayChan();
    if (rAgent != null && rAgent.isOnNavMesh) { rAgent.Warp(rescuerHome); rAgent.ResetPath(); rAgent.isStopped = true; }
    SetF(rescuer, "enableRandomPatrol", false);
    SetF(rescuer, "lockStateFromInspector", true);
    SetF(rescuer, "state", EnemyState.Idle);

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
    Log("staging: los=" + foundLosDir + " rescuerHome=" + rescuerHome.ToString("F2")
        + " pocket=" + pocketCenter.ToString("F2")
        + " rb=" + (vRb != null) + (vRb != null ? (" kinematic=" + vRb.isKinematic + " interp=" + vRb.interpolation) : ""));

    Func<RigidbodyInterpolation, string, Task> RunTrial = async (interp, name) =>
    {
        if (vRb != null) vRb.interpolation = interp;
        await Task.Delay(60);
        medicCtrl.enabled = false;
        medic.enabled = false;
        if (rescue != null) rescue.enabled = false;
        ClearAll();
        EnemyCoverController.ReleaseReservation(victim);
        EnemyCoverController.ReleaseReservation(rescuer);
        victim.enabled = true;
        vAgent.enabled = true;
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        vStatus.KhoiPhucGayChan();
        vStatus.ApDungGayChan();
        SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
        if (rAgent != null && rAgent.isOnNavMesh) { rAgent.Warp(rescuerHome); rAgent.ResetPath(); rAgent.isStopped = true; }
        {
            NavMeshHit vnh;
            Vector3 want = rescuerHome + rescuer.transform.right * 1.6f;
            if (NavMesh.SamplePosition(want, out vnh, 4f, NavMesh.AllAreas)) vAgent.Warp(vnh.position);
        }
        SetF(rescuer, "state", EnemyState.Idle);
        if (rAgent != null && rAgent.isOnNavMesh) { rAgent.ResetPath(); rAgent.isStopped = true; }
        await Task.Delay(120);

        if (rescue != null) { rescue.enabled = true; SetF(rescue, "logRescueEvents", false); }
        int completed0 = rescue != null ? rescue.TotalDragsCompleted : 0;
        float t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 8f && (rescue == null || rescue.ActiveDragCount == 0)) await Task.Yield();
        if (rescue == null || rescue.ActiveDragCount == 0)
        {
            Log("=== " + name + ": drag never started ===");
            return;
        }
        var pairsList = rescue.GetType().GetField("pairs", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rescue) as System.Collections.IList;
        object pairObj = pairsList != null && pairsList.Count > 0 ? pairsList[0] : null;
        if (pairObj != null)
        {
            SetF(pairObj, "coverPoint", pocketCenter);
            SetF(pairObj, "hasCoverPoint", true);
            if (rescuer.Mover != null) rescuer.Mover.ClearDestination();
        }
        float followSpeed = (float)GetF(rescue, "dragFollowSpeed");
        float dragOffset = (float)GetF(rescue, "dragOffset");
        var mTrail = rescue.GetType().GetMethod("TryGetTrailPointBehind", BindingFlags.Instance | BindingFlags.NonPublic);

        int frames = 0;
        float sumBody = 0f, sumPred = 0f, sumDt = 0f;
        int fullFrames = 0, shortFrames = 0;
        Vector3 prevV = victim.transform.position;
        while (frames < 45 && rescue.TotalDragsCompleted == completed0)
        {
            await Task.Yield();
            frames++;
            Vector3 vp = victim.transform.position;
            float dBody = Vector3.Distance(vp, prevV);

            Vector3 target = vp;
            if (mTrail != null && pairObj != null)
            {
                object[] args = new object[] { pairObj, Mathf.Max(0.4f, dragOffset), Vector3.zero };
                bool ok = (bool)mTrail.Invoke(rescue, args);
                target = ok ? (Vector3)args[2] : rescuer.transform.position;
            }
            float step = Mathf.Max(0.5f, followSpeed) * Time.deltaTime;
            Vector3 predicted = Vector3.MoveTowards(vp, target, step);
            float dPred = Vector3.Distance(vp, predicted);
            sumBody += dBody; sumPred += dPred; sumDt += Time.deltaTime;
            if (dPred > 0.01f)
            {
                if (dBody >= dPred * 0.9f) fullFrames++; else shortFrames++;
            }
            prevV = vp;
        }
        Log("=== " + name + " (interp=" + interp + ") ===");
        Log("  frames=" + frames + " sumDt=" + sumDt.ToString("F3")
            + " sumBody=" + sumBody.ToString("F2") + " sumPred=" + sumPred.ToString("F2")
            + " bodyOverPred=" + (sumBody / Mathf.Max(0.0001f, sumPred)).ToString("F2")
            + " fullFrames=" + fullFrames + " shortFrames=" + shortFrames
            + " completed=" + rescue.TotalDragsCompleted + " resyncs=" + rescue.TotalCarryResyncs);
    };

    await RunTrial(RigidbodyInterpolation.Interpolate, "as shipped");
    await RunTrial(RigidbodyInterpolation.None, "interpolation None");
    await RunTrial(RigidbodyInterpolation.Interpolate, "back to Interpolate");
}
catch (Exception ex)
{
    Log("EXCEPTION " + ex);
}
finally
{
    foreach (var w in walls) if (w != null) UnityEngine.Object.Destroy(w);
    try { if (vRb != null) vRb.interpolation = RigidbodyInterpolation.Interpolate; } catch { }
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

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_interp.log", sb.ToString());
return sb.ToString();
