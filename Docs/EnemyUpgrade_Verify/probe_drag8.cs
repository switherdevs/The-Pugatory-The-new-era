using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 8: per-FRAME trace around drag completion (probe 7 only sampled every ~16-80ms and
// showed the victim moving with the rescuer AFTER "Hoan tat keo" while agent.updatePosition
// was true and isStopped true - i.e. some other writer owns the body). Logs every frame:
//   victim pos / agent.nextPosition / updatePosition / isStopped / hasPath / pathPending
//   pairs (count + each pair's phase/rescuer/victim/coverPoint/hasCoverPoint)
//   victim.RescueTick delegate name + declaring type, victim.TacticalTick delegate name
//   guardedVictims.Contains(victim)
// so the writer can be identified by elimination instead of guessed.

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

Action<object> DumpPair = p =>
{
    if (p == null) { Log("      pair=null"); return; }
    object r = GetF(p, "rescuer");
    object v = GetF(p, "victim");
    Log("      pair phase=" + GetF(p, "phase")
        + " rescuer=" + (r != null ? ((EnemyAI)r).name : "?")
        + " victim=" + (v != null ? ((EnemyAI)v).name : "?")
        + " hasCover=" + GetF(p, "hasCoverPoint")
        + " cover=" + ((Vector3)GetF(p, "coverPoint")).ToString("F2")
        + " lastSafe=" + ((Vector3)GetF(p, "lastSafePosition")).ToString("F2"));
};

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

    Vector3 pocketCenter = new Vector3(rescuerPos0.x - 10f, rescuerPos0.y, rescuerPos0.z);
    NavMeshHit pocketHit;
    if (NavMesh.SamplePosition(pocketCenter, out pocketHit, 6f, NavMesh.AllAreas)) pocketCenter = pocketHit.position;
    Action<Vector3, Vector3> MakeWall = (pos, size) =>
    {
        var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
        w.name = "Probe8PocketWall";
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
        + " dragFollowSpeed=" + ((float)GetF(rescue, "dragFollowSpeed")).ToString("F1")
        + " tactical=" + (victim.TacticalTick != null ? victim.TacticalTick.Method.Name : "none"));

    if (rescue != null) SetF(rescue, "logRescueEvents", true);
    if (rescue != null) rescue.enabled = rescueWasEnabled;

    int completed0 = rescue != null ? rescue.TotalDragsCompleted : 0;
    float t0 = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - t0 < 8f && (rescue == null || rescue.ActiveDragCount == 0)) await Task.Delay(20);

    // Force the cover point 10m away so the drag runs long enough to observe.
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
    Vector3 v0 = victim.transform.position;
    Log("drag active; forced coverPoint=" + pocketCenter.ToString("F2") + " v0=" + v0.ToString("F2"));

    // Per-FRAME trace (Task.Yield) until the drag completes, then 90 more frames.
    int frame = 0;
    int framesAfterComplete = -1;
    bool completeSeen = false;
    while (frame < 900)
    {
        frame++;
        bool completed = rescue != null && rescue.TotalDragsCompleted > completed0;
        if (completed && !completeSeen) { completeSeen = true; framesAfterComplete = 0; Log("=== COMPLETE detected at frame=" + frame + " ==="); }
        else if (completeSeen) framesAfterComplete++;

        // Log: every 10th frame while dragging, EVERY frame once complete (first 60), then sparse.
        bool logNow = completeSeen ? (framesAfterComplete <= 60 || framesAfterComplete % 10 == 0) : (frame % 15 == 0);
        if (logNow)
        {
            string pairsStr = "0";
            if (rescue != null)
            {
                var pairsList = rescue.GetType().GetField("pairs", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rescue) as System.Collections.IList;
                pairsStr = pairsList != null ? pairsList.Count.ToString() : "?";
            }
            Log("f=" + frame + (completeSeen ? (" +" + framesAfterComplete) : "")
                + " vPos=" + victim.transform.position.ToString("F2")
                + " next=" + vAgent.nextPosition.ToString("F2")
                + " updPos=" + vAgent.updatePosition
                + " stop=" + vAgent.isStopped
                + " hasPath=" + vAgent.hasPath
                + " pending=" + vAgent.pathPending
                + " vel=" + vAgent.velocity.magnitude.ToString("F2")
                + " spd=" + vAgent.speed.ToString("F2")
                + " rPos=" + rescuer.transform.position.ToString("F2")
                + " pairs=" + pairsStr
                + " guard=" + (rescue != null ? rescue.GuardedCount : -1)
                + " tick=" + (victim.RescueTick != null ? victim.RescueTick.Method.Name : "none")
                + " busy=" + victim.RescueBusy
                + " state=" + victim.CurrentState
                + " crippled=" + vStatus.DangBiGayChan
                + " dt=" + Time.deltaTime.ToString("F3"));
            if (completeSeen && framesAfterComplete <= 4 && rescue != null)
            {
                var pairsList = rescue.GetType().GetField("pairs", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rescue) as System.Collections.IList;
                if (pairsList != null) foreach (var p in pairsList) DumpPair(p);
            }
        }
        if (completeSeen && framesAfterComplete >= 90) break;
        await Task.Yield();
    }
    Log("END frames=" + frame + " completed=" + (rescue != null ? rescue.TotalDragsCompleted - completed0 : -1)
        + " resyncs=" + (rescue != null ? rescue.TotalCarryResyncs : -1)
        + " anchor=" + (rescue != null ? rescue.LastDragAnchor.ToString("F2") : "n/a")
        + " vEnd=" + victim.transform.position.ToString("F2")
        + " movedFromV0=" + Vector3.Distance(v0, victim.transform.position).ToString("F2"));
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

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_drag8.log", sb.ToString());
return sb.ToString();
