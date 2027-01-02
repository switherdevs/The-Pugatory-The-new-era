using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 7: force a LONG drag (coverPoint 10m away) on the real coordinator and sample every
// frame. Two questions:
//   Q1: does MoveVictimToward actually move the victim? (run4: 0.165m in 1.2s)
//   Q2: is the victim's agent.updatePosition really false while dragging, and does the agent
//       snap the transform back to its pre-drag internal position at release?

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
    var vRb = victim.GetComponent<Rigidbody>();
    var rRb = rescuer.GetComponent<Rigidbody>();

    if (rescue != null)
    {
        foreach (var fld in new[] { "pairs", "pairByVictim", "pairByRescuer", "pairBlockedUntil", "guardedVictims" })
        {
            var f = rescue.GetType().GetField(fld, BindingFlags.Instance | BindingFlags.NonPublic);
            object col = f != null ? f.GetValue(rescue) : null;
            if (col != null) { var clear = col.GetType().GetMethod("Clear", Type.EmptyTypes); if (clear != null) clear.Invoke(col, null); }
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

    // Force the pocket 10m behind the rescuer, on the NavMesh.
    Vector3 pocketCenter = new Vector3(rescuerPos0.x - 10f, rescuerPos0.y, rescuerPos0.z);
    NavMeshHit pocketHit;
    if (NavMesh.SamplePosition(pocketCenter, out pocketHit, 6f, NavMesh.AllAreas)) pocketCenter = pocketHit.position;

    // Walls so IsEnclosedCover would accept it (not strictly needed: we force the cover point).
    Action<Vector3, Vector3> MakeWall = (pos, size) =>
    {
        var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
        w.name = "Probe7PocketWall";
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

    Log("staging: victim=" + victim.name + " rescuer=" + rescuer.name
        + " los=" + foundLosDir
        + " rescuer0=" + rescuerPos0.ToString("F2")
        + " victim0=" + victim.transform.position.ToString("F2")
        + " pocket=" + pocketCenter.ToString("F2")
        + " rSpeed=" + (rAgent != null ? rAgent.speed.ToString("F2") : "?")
        + " vOnNav=" + vAgent.isOnNavMesh + " vUpdPos=" + vAgent.updatePosition);

    if (rescue != null) SetF(rescue, "logRescueEvents", true);
    if (rescue != null) rescue.enabled = rescueWasEnabled;

    float t0 = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - t0 < 8f && (rescue == null || rescue.ActiveDragCount == 0)) await Task.Delay(20);
    Log("drag active after " + (Time.realtimeSinceStartup - t0).ToString("F2") + "s"
        + " vPos=" + victim.transform.position.ToString("F2"));

    // Force the cover point 10m away so the drag is long enough to observe.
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

    Vector3 v0 = victim.transform.position;
    float ts = Time.realtimeSinceStartup;
    Vector3 prevV = v0;
    int frames = 0;
    float lastLog = -1f;
    // True per-frame max step (the "step=" in the log is displacement since the last LOGGED
    // sample, which is ~0.08s and therefore up to 8x larger than a single frame). This is the
    // number that actually answers "did the body teleport".
    float maxFrameStep = 0f;
    float maxFrameStepAt = -1f;
    while (Time.realtimeSinceStartup - ts < 2.5f)
    {
        frames++;
        Vector3 vp = victim.transform.position;
        Vector3 rp = rescuer.transform.position;
        float now = Time.realtimeSinceStartup - ts;
        float step = Vector3.Distance(vp, prevV);
        if (step > maxFrameStep) { maxFrameStep = step; maxFrameStepAt = now; }
        if (now - lastLog >= 0.08f || step > 0.5f)
        {
            lastLog = now;
            string phaseStr = "?";
            string trailStr = "?";
            if (pairObj != null)
            {
                phaseStr = GetF(pairObj, "phase").ToString();
                var tl = GetF(pairObj, "trail") as System.Collections.IList;
                trailStr = tl != null ? tl.Count.ToString() : "?";
            }
            Log("  t=" + now.ToString("F2")
                + " vPos=" + vp.ToString("F2")
                + " step=" + step.ToString("F3")
                + " moved=" + Vector3.Distance(v0, vp).ToString("F2")
                + " gap=" + Vector3.Distance(new Vector3(vp.x, 0, vp.z), new Vector3(rp.x, 0, rp.z)).ToString("F2")
                + " rPos=" + rp.ToString("F2")
                + " rSpd=" + (rAgent != null ? rAgent.velocity.magnitude.ToString("F1") : "?")
                + " vUpd=" + vAgent.updatePosition
                + " vEnabled=" + vAgent.enabled
                + " vStop=" + vAgent.isStopped
                + " vNext=" + vAgent.nextPosition.ToString("F2")
                + " vSpd=" + vAgent.speed.ToString("F2")
                + " | rStop=" + rAgent.isStopped + " rPath=" + rAgent.hasPath
                + " rVel=" + rAgent.velocity.magnitude.ToString("F1")
                + " vPath=" + vAgent.hasPath + " vVel=" + vAgent.velocity.magnitude.ToString("F2")
                + " vRbKin=" + (vRb != null ? vRb.isKinematic.ToString() : "none")
                + " rRbKin=" + (rRb != null ? rRb.isKinematic.ToString() : "none")
                + " phase=" + phaseStr + " trail=" + trailStr
                + " dt=" + Time.deltaTime.ToString("F3"));
        }
        prevV = vp;
        await Task.Delay(16);
    }
    Log("frames=" + frames + " moved=" + Vector3.Distance(v0, victim.transform.position).ToString("F2")
        + " completed=" + (rescue != null ? rescue.TotalDragsCompleted : -1)
        + " resyncs=" + (rescue != null ? rescue.TotalCarryResyncs : -1)
        + " maxFrameStep=" + maxFrameStep.ToString("F3") + "@" + maxFrameStepAt.ToString("F2") + "s"
        + " anchor=" + (rescue != null ? rescue.LastDragAnchor.ToString("F2") : "n/a")
        + " vEnd=" + victim.transform.position.ToString("F2"));

    // Post-release watch: catch the snap-back if it happens.
    Vector3 anchor = rescue != null ? rescue.LastDragAnchor : victim.transform.position;
    float tw = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - tw < 1.0f)
    {
        Log("  post +" + (Time.realtimeSinceStartup - tw).ToString("F2")
            + " vPos=" + victim.transform.position.ToString("F2")
            + " d=" + Vector3.Distance(new Vector3(victim.transform.position.x, 0, victim.transform.position.z), new Vector3(anchor.x, 0, anchor.z)).ToString("F2")
            + " vUpd=" + vAgent.updatePosition + " vStop=" + vAgent.isStopped
            + " vNext=" + vAgent.nextPosition.ToString("F2")
            + " vSpd=" + vAgent.speed.ToString("F2")
            + " pairs=" + (rescue != null ? rescue.PairCount : -1)
            + " busy=" + victim.RescueBusy + " tick=" + (victim.RescueTick != null));
        await Task.Delay(50);
    }
}
catch (Exception ex)
{
    Log("EXCEPTION " + ex);
}
finally
{
    foreach (var w in walls) if (w != null) UnityEngine.Object.Destroy(w);
    try { if (rescue != null) { rescue.enabled = rescueWasEnabled; SetF(rescue, "logRescueEvents", false); } } catch { }
    try { foreach (var e in allScene) { if (e == null) continue; e.RescueTick = null; e.RescueBusy = false; if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan(); if (!e.enabled && !e.IsDead) e.enabled = true; } } catch { }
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

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_drag7.log", sb.ToString());
return sb.ToString();
