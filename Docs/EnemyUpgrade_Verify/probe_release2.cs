using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe: classify the 0.509m single-frame step seen at drag release in probe_drag7.log.
//
// Observed: at release both agents sat at the SAME point (rPos == vPos == anchor, gap=0.00);
// 20ms later the victim had moved +0.51m and the rescuer -0.48m, i.e. symmetrically apart, and
// the gap was exactly 1.00m (2 x NavMeshAgent.radius). Velocities were zero.
//
// Hypothesis: NavMeshAgent obstacle avoidance depenetration. When CompleteDrag anchors the body
// onto the cover point the rescuer is standing on, ReleaseVictim re-enables the victim's agent at
// the rescuer's exact position; the next agent update pushes the two apart to sum-of-radii.
//
// This probe isolates the mechanism (no drag, no coordinator):
//   A: rescuer agent enabled at P; victim agent disabled -> transform=P -> enabled. Watch.
//   B: same, but victim obstacleAvoidanceType = NoObstacleAvoidance.
//   C: same as A but victim starts 1.2m away (sum of radii + margin).
// If A separates to ~1.0m, B does not, and C does not, the cause is proven.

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

// Victim (crippled ranged unit) + rescuer (healthy melee unit). Both EnemyAI disabled so nothing
// but NavMeshAgent avoidance moves them during the measurement.
var victim = all.First(e => e != null && !e.IsMedic && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
var rescuer = all.First(e => e != null && e != victim && !e.IsMedic && !e.IsDead && e.name.StartsWith("Enemy_Melete"));
var vAgent = victim.GetComponent<NavMeshAgent>();
var rAgent = rescuer.GetComponent<NavMeshAgent>();
bool vAiWas = victim.enabled, rAiWas = rescuer.enabled;
ObstacleAvoidanceType vAvoidWas = vAgent.obstacleAvoidanceType;

try
{
    Log("agents: victim=" + victim.name + " rescuer=" + rescuer.name
        + " vRadius=" + vAgent.radius.ToString("F2") + " rRadius=" + rAgent.radius.ToString("F2")
        + " vAvoid=" + vAgent.obstacleAvoidanceType + " rAvoid=" + rAgent.obstacleAvoidanceType
        + " vPri=" + vAgent.avoidancePriority + " rPri=" + rAgent.avoidancePriority
        + " sumRadii=" + (vAgent.radius + rAgent.radius).ToString("F2"));

    victim.enabled = false;
    rescuer.enabled = false;
    // Cripple the victim so its body-status authority keeps isStopped=true, exactly as in a drag.
    var vStatus = victim.BodyStatus;
    vStatus.KhoiPhucGayChan();
    vStatus.ApDungGayChan();
    victim.RescueBusy = false;
    victim.RescueTick = null;

    // A NavMesh point to test on: use the rescuer's current spot.
    NavMeshHit nh;
    Vector3 P = rescuer.transform.position;
    if (NavMesh.SamplePosition(P, out nh, 4f, NavMesh.AllAreas)) P = nh.position;
    Log("test point P=" + P.ToString("F2") + " onNav=" + NavMesh.SamplePosition(P, out nh, 0.5f, NavMesh.AllAreas));

    Func<NavMeshAgent, Vector3, bool> Place = (ag, pos) =>
    {
        ag.enabled = false;
        ag.transform.position = pos;
        ag.enabled = true;
        ag.updatePosition = true;
        if (ag.isOnNavMesh) { ag.ResetPath(); ag.velocity = Vector3.zero; ag.isStopped = true; }
        return ag.isOnNavMesh;
    };

    // Runs one scenario and returns the measured separation after ~0.4s.
    Func<string, bool, float, Task> Run = async (label, victimAvoidOff, victimOffset) =>
    {
        vAgent.obstacleAvoidanceType = victimAvoidOff ? ObstacleAvoidanceType.NoObstacleAvoidance : vAvoidWas;
        // Park both agents far apart first so the measurement starts clean.
        Place(rAgent, P + Vector3.forward * 6f);
        Place(vAgent, P + Vector3.back * 6f);
        await Task.Delay(120);
        // Rescuer standing at P (enabled, stopped) - exactly the CompleteDrag state.
        Place(rAgent, P);
        // Victim agent disabled, transform moved to its target, then re-enabled (ReleaseVictim).
        Vector3 vTarget = P + Vector3.back * victimOffset;
        vAgent.enabled = false;
        vAgent.transform.position = vTarget;
        vAgent.enabled = true;
        vAgent.updatePosition = true;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }

        Vector3 r0 = rescuer.transform.position, v0 = victim.transform.position;
        float g0 = Vector3.Distance(new Vector3(r0.x, 0, r0.z), new Vector3(v0.x, 0, v0.z));
        float maxVStep = 0f, maxRStep = 0f;
        Vector3 pv = v0, pr = r0;
        for (int i = 0; i < 24; i++)
        {
            await Task.Delay(16);
            Vector3 cv = victim.transform.position, cr = rescuer.transform.position;
            maxVStep = Mathf.Max(maxVStep, Vector3.Distance(pv, cv));
            maxRStep = Mathf.Max(maxRStep, Vector3.Distance(pr, cr));
            pv = cv; pr = cr;
        }
        Vector3 r1 = rescuer.transform.position, v1 = victim.transform.position;
        float g1 = Vector3.Distance(new Vector3(r1.x, 0, r1.z), new Vector3(v1.x, 0, v1.z));
        Log("  [" + label + "] gap0=" + g0.ToString("F2") + " -> gap1=" + g1.ToString("F2")
            + " victimMoved=" + Vector3.Distance(v0, v1).ToString("F2")
            + " rescuerMoved=" + Vector3.Distance(r0, r1).ToString("F2")
            + " maxVStep=" + maxVStep.ToString("F3") + " maxRStep=" + maxRStep.ToString("F3")
            + " vStop=" + vAgent.isStopped + " vSpd=" + vAgent.speed.ToString("F2")
            + " vAvoid=" + vAgent.obstacleAvoidanceType);
    };

    await Run("A same point, avoidance ON", false, 0f);
    await Run("B same point, victim avoidance OFF", true, 0f);
    await Run("C victim 1.2m away, avoidance ON", false, 1.2f);
    await Run("D same point, avoidance ON (repeat A)", false, 0f);

    // E: the real post-release situation. The rescuer is RELEASED (RescueBusy=false) and walks
    // past the body it just dropped at its own feet. NavMeshAgent avoidance should push the
    // overlapping pair apart to sum-of-radii (~1.00m), which is the 0.509m step seen in the
    // probe_drag7 release log. This isolates the cause from the coordinator.
    {
        vAgent.obstacleAvoidanceType = vAvoidWas;
        Place(rAgent, P);
        Place(vAgent, P + Vector3.back * 8f);
        await Task.Delay(120);
        // Body released at the rescuer's exact position (what CompleteDrag does).
        vAgent.enabled = false;
        vAgent.transform.position = P;
        vAgent.enabled = true;
        vAgent.updatePosition = true;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        Vector3 v0e = victim.transform.position;
        // Rescuer resumes: send it 12m forward, through the body.
        rAgent.isStopped = false;
        NavMeshHit dh;
        Vector3 dest = P + Vector3.forward * 12f;
        if (NavMesh.SamplePosition(dest, out dh, 6f, NavMesh.AllAreas)) dest = dh.position;
        rAgent.SetDestination(dest);
        float maxVStepE = 0f;
        Vector3 pve = v0e;
        for (int i = 0; i < 40; i++)
        {
            await Task.Delay(16);
            Vector3 cv = victim.transform.position;
            maxVStepE = Mathf.Max(maxVStepE, Vector3.Distance(pve, cv));
            pve = cv;
        }
        Vector3 v1e = victim.transform.position, r1e = rescuer.transform.position;
        float g1e = Vector3.Distance(new Vector3(r1e.x, 0, r1e.z), new Vector3(v1e.x, 0, v1e.z));
        Log("  [E rescuer walks past released body] victimMoved=" + Vector3.Distance(v0e, v1e).ToString("F2")
            + " maxVStep=" + maxVStepE.ToString("F3")
            + " finalGap=" + g1e.ToString("F2")
            + " sumRadii=" + (vAgent.radius + rAgent.radius).ToString("F2")
            + " vOnNav=" + vAgent.isOnNavMesh + " vStop=" + vAgent.isStopped
            + " vPath=" + vAgent.hasPath + " vSpd=" + vAgent.speed.ToString("F2"));
        rAgent.ResetPath();
        rAgent.isStopped = true;
    }

    vAgent.obstacleAvoidanceType = vAvoidWas;
}
catch (Exception ex)
{
    Log("EXCEPTION " + ex);
}
finally
{
    try { if (rescue != null) rescue.enabled = rescueWasEnabled; } catch { }
    try
    {
        foreach (var e in allScene)
        {
            if (e == null) continue;
            e.RescueTick = null; e.RescueBusy = false;
            if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan();
            if (!e.enabled && !e.IsDead) e.enabled = true;
        }
    } catch { }
    try { foreach (var m in savedMates) if (m != null) m.enabled = true; } catch { }
    try { foreach (var c in savedClimb) if (c != null) c.enabled = true; } catch { }
    try { foreach (var h in savedHeal) if (h != null) h.enabled = true; } catch { }
    try { if (victim != null) victim.enabled = vAiWas; } catch { }
    try { if (rescuer != null) rescuer.enabled = rAiWas; } catch { }
    try { if (vAgent != null) vAgent.obstacleAvoidanceType = vAvoidWas; } catch { }
    Cursor.lockState = savedLock;
    Cursor.visible = savedVis;
    Time.timeScale = savedTimeScale > 0f ? savedTimeScale : 1f;
    if (player != null) player.transform.position = savedPlayerPos;
    try { if (playerHealth != null) SetF(playerHealth, "thoiGianBatTuSauTrungDon", origInvuln); } catch { }
    sb.AppendLine("RESTORED");
}

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_release2.log", sb.ToString());
return sb.ToString();
