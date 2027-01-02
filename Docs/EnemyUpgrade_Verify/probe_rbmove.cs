using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 16: isolate WHY the dragged body advances only ~53% of the commanded step
// (probe 14: sumBody/sumPred = 0.53, dSampled == dPred so NavMesh does not clamp).
// Hypothesis: the victim's kinematic Rigidbody has interpolation = Interpolate, so a
// per-render-frame transform.position write is quantised to the fixed physics tick.
// No coordinator / no AI involved: we move the body by hand exactly like MoveVictimToward.

var sb = new StringBuilder();
Action<string> Log = s => sb.AppendLine(s);
Func<object, string, object> GetF = (o, n) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
Action<object, string, object> SetF = (o, n, v) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(o, v);

var savedLock = Cursor.lockState; var savedVis = Cursor.visible;
float savedTimeScale = Time.timeScale;
Time.timeScale = 1f;

var rescue = UnityEngine.Object.FindFirstObjectByType<EnemyCrippledRescueController>();
bool rescueWasEnabled = rescue != null && rescue.enabled;

var allScene = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
    .Where(e => e != null && e.gameObject.scene.IsValid()).ToArray();
var savedClimb = new List<EnemyWallClimber>();
var savedHeal = new List<EnemyHealRetreatController>();
foreach (var e in allScene)
{
    if (e == null) continue;
    var wc = e.GetComponent<EnemyWallClimber>();
    if (wc != null && wc.enabled) { wc.enabled = false; savedClimb.Add(wc); }
    var hr = e.GetComponent<EnemyHealRetreatController>();
    if (hr != null && hr.enabled) { hr.enabled = false; savedHeal.Add(hr); }
}
var savedMates = new List<SquadTeammate>();
foreach (var m in UnityEngine.Object.FindObjectsByType<SquadTeammate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
    if (m != null && m.enabled) { m.enabled = false; savedMates.Add(m); }
await Task.Delay(200);

var player = GameObject.FindGameObjectWithTag("Player");
var savedPlayerPos = player.transform.position;
var playerHealth = player.GetComponent<HealthSystem>();
float origInvuln = (float)GetF(playerHealth, "thoiGianBatTuSauTrungDon");
SetF(playerHealth, "mauHienTai", playerHealth.MauToiDa);
SetF(playerHealth, "thoiGianBatTuSauTrungDon", 99999f);
Time.timeScale = 1f;

var all = EnemyAI.AllEnemies.ToArray();
var victim = all.First(e => e != null && e.enabled && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
var vAgent = victim.GetComponent<NavMeshAgent>();
var vRb = victim.GetComponent<Rigidbody>();
var vBody = victim.GetComponent<Rigidbody>();
Vector3 home = victim.transform.position;

try
{
    if (rescue != null) rescue.enabled = false;
    victim.enabled = false;                 // no AI interference
    vAgent.enabled = true;
    vAgent.updatePosition = false;           // exactly like LockVictim during a drag
    vAgent.updateRotation = false;
    if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
    victim.RescueBusy = true;

    Log("victim=" + victim.name + " rb=" + (vRb != null)
        + (vRb != null ? (" kinematic=" + vRb.isKinematic + " interp=" + vRb.interpolation) : "")
        + " fixedDt=" + Time.fixedDeltaTime.ToString("F4")
        + " agentUpdatePos=" + vAgent.updatePosition
        + " onNav=" + vAgent.isOnNavMesh);

    // Move 6 m along +X at 9 m/s, exactly the MoveVictimToward math (no NavMesh sample: we
    // verified dSampled == dPred, and the area around home is flat mesh).
    Func<string, Action<Vector3>, Task> Trial = async (name, write) =>
    {
        // Reset to home.
        victim.transform.position = home;
        if (vRb != null) vRb.position = home;
        if (vAgent.isOnNavMesh) vAgent.nextPosition = home;
        await Task.Delay(80);

        Vector3 target = home + new Vector3(6f, 0f, 0f);
        Vector3 prev = victim.transform.position;
        float sumBody = 0f, sumPred = 0f, sumDt = 0f;
        int frames = 0;
        float realT0 = Time.realtimeSinceStartup;
        while (frames < 120 && Vector3.Distance(victim.transform.position, target) > 0.05f)
        {
            await Task.Yield();
            frames++;
            Vector3 cur = victim.transform.position;
            float step = 9f * Time.deltaTime;
            Vector3 next = Vector3.MoveTowards(cur, target, step);
            write(next);
            sumDt += Time.deltaTime;
            sumPred += step;
            float d = Vector3.Distance(victim.transform.position, prev);
            sumBody += d;
            prev = victim.transform.position;
        }
        float real = Time.realtimeSinceStartup - realT0;
        Log("  [" + name + "] frames=" + frames + " real=" + real.ToString("F3")
            + " sumDt=" + sumDt.ToString("F3")
            + " sumBody=" + sumBody.ToString("F2") + " sumPred=" + sumPred.ToString("F2")
            + " ratio=" + (sumBody / Mathf.Max(0.0001f, sumPred)).ToString("F2")
            + " endDev=" + Vector3.Distance(victim.transform.position, target).ToString("F2"));
    };

    await Trial("interp=Interpolate, transform.position (as shipped)", p => { victim.transform.position = p; });
    if (vRb != null)
    {
        vRb.interpolation = RigidbodyInterpolation.None;
        await Trial("interp=None, transform.position", p => { victim.transform.position = p; });
        vRb.interpolation = RigidbodyInterpolation.Interpolate;
        await Trial("interp=Interpolate, transform+rb.position", p => { victim.transform.position = p; vRb.position = p; });
        vRb.interpolation = RigidbodyInterpolation.Interpolate;
        await Trial("interp=Interpolate, rb.position only", p => { vRb.position = p; });
        vRb.interpolation = RigidbodyInterpolation.Interpolate;
        await Trial("interp=Interpolate, rb.MovePosition", p => { vRb.MovePosition(p); });
    }
    // Does the NavMeshAgent itself matter?
    vAgent.updatePosition = true;
    vAgent.updateRotation = true;
    await Task.Delay(50);
    vAgent.updatePosition = false;
    vAgent.updateRotation = false;
    if (vRb != null) vRb.interpolation = RigidbodyInterpolation.Interpolate;
    await Trial("interp=Interpolate, transform (agent toggled)", p => { victim.transform.position = p; });
}
catch (Exception ex)
{
    Log("EXCEPTION " + ex);
}
finally
{
    try { victim.transform.position = home; if (vRb != null) vRb.position = home; } catch { }
    try { if (vRb != null) vRb.interpolation = RigidbodyInterpolation.Interpolate; } catch { }
    try { if (vAgent != null) { vAgent.enabled = true; vAgent.updatePosition = true; vAgent.updateRotation = true; if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.isStopped = true; } } } catch { }
    try { if (victim != null) { victim.RescueBusy = false; victim.enabled = true; } } catch { }
    try { if (rescue != null) rescue.enabled = rescueWasEnabled; } catch { }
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

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_rbmove.log", sb.ToString());
return sb.ToString();
