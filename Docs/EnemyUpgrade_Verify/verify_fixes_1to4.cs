using UnityEngine;
using UnityEngine.AI;
using System;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;

var sb = new StringBuilder();
int pass = 0, fail = 0;
Action<string, bool> Check = (n, ok) => { if (ok) pass++; else fail++; sb.AppendLine((ok ? "PASS " : "FAIL ") + n); };
Action<string> Diag = s => sb.AppendLine("DIAG " + s);
Func<object, string, object> GetF = (o, n) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
Action<object, string, object> SetF = (o, n, v) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(o, v);

// Deterministic re-placement: NavMeshAgent.Warp has been observed returning true while leaving
// the agent tens of metres away (run13 F4.7: "warp victim2=True dist=47.7"), and a bare Warp on
// an off-mesh agent is a silent no-op (run16 F2.14: body stayed 11m from the rescuer ->
// "grab timeout"). Disable -> move transform -> enable -> ResetPath is the only sequence proven
// to land exactly (probe 19/20/24), and it verifies the result before reporting success.
//
// It is still not sufficient on its own: the enemies carry a kinematic Rigidbody with
// interpolation ON (prefab Enemy_TamXa, m_Interpolate: 1), which keeps its own physics pose and
// re-blends the transform back toward the pre-teleport pose. Probe 28 measured 24/60 snap-backs
// (up to 51m, run23 F4.7 saw 38.6m) with interpolation left ON, and 0/40 once interpolation is
// forced to None for the teleport and Physics.SyncTransforms() is called before restoring it
// (probe 29). The same mechanism is fixed in production ReleaseVictim.
Func<NavMeshAgent, Vector3, float, bool> HardPlaceNear = (ag, center, radius) =>
{
    if (ag == null || !ag.enabled) return false;
    var rb = ag.GetComponent<Rigidbody>();
    var savedInterp = rb != null ? rb.interpolation : RigidbodyInterpolation.None;
    for (int i = 0; i < 24; i++)
    {
        Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
        NavMeshHit nh;
        if (!NavMesh.SamplePosition(center + dir * radius, out nh, Mathf.Max(3f, radius * 0.5f), NavMesh.AllAreas))
        {
            continue;
        }
        if (rb != null) rb.interpolation = RigidbodyInterpolation.None;
        ag.enabled = false;
        ag.transform.position = nh.position;
        ag.enabled = true;
        ag.updatePosition = true;
        if (ag.isOnNavMesh)
        {
            ag.ResetPath();
            ag.velocity = Vector3.zero;
            ag.isStopped = true;
        }
        Physics.SyncTransforms();
        if (rb != null) rb.interpolation = savedInterp;
        if (ag.isOnNavMesh && Vector3.Distance(ag.transform.position, center) <= radius + 1.5f)
        {
            return true;
        }
    }
    return false;
};

var savedLock = Cursor.lockState; var savedVis = Cursor.visible;
float savedTimeScale = Time.timeScale;
Time.timeScale = 1f;

var medic = GameObject.Find("Enemy_Medic_1").GetComponent<EnemyAI>();
var medicCtrl = medic.GetComponent<EnemyMedicController>();
var medic2 = GameObject.Find("Enemy_Medic_2").GetComponent<EnemyAI>();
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
await Task.Delay(200);
var all = EnemyAI.AllEnemies.ToArray();
var victim = all.First(e => e != null && e.enabled && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
var player = GameObject.FindGameObjectWithTag("Player");
var savedPlayerPos = player.transform.position;
var victimHealth = victim.GetComponent<HealthSystem>();
var victimStatus = victim.BodyStatus;
var disabled = new List<EnemyAI>();
var savedHeal = new List<EnemyHealRetreatController>();
var savedClimb = new List<EnemyWallClimber>();
// Squad allies auto-shoot any enemy in range. During the FIX 2 lock assertions a dead victim
// has its NavMeshAgent disabled by HealthSystem, which reads as "isStopped=false, speed=0" and
// looks exactly like a lock regression. Pause them so the run is deterministic, then restore.
var savedMates = new List<SquadTeammate>();
foreach (var m in UnityEngine.Object.FindObjectsByType<SquadTeammate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
{
    if (m == null) continue;
    if (m.enabled) { m.enabled = false; savedMates.Add(m); }
}
foreach (var e in allScene)
{
    if (e == null) continue;
    var hr = e.GetComponent<EnemyHealRetreatController>();
    if (hr != null && hr.enabled) { hr.enabled = false; savedHeal.Add(hr); }
    var wc = e.GetComponent<EnemyWallClimber>();
    if (wc != null && wc.enabled) { wc.enabled = false; savedClimb.Add(wc); }
}

float origChannel = 30f, origGrace = 4f, origHp = victimHealth.MauHienTai;
bool origCrippled = victimStatus.DangBiGayChan;
// Determinism guard: the harness teleports the player next to live enemies for threat/LOS
// assertions, so enemy fire can kill it mid-run. A dead player fires GameOverController, which
// sets Time.timeScale = 0 and unlocks the cursor - freezing every Time.time-based timer in the
// run (Runner TTL, runnerBlockedUntil, banter rolls, drag progress) and producing false failures.
// Revive if needed, then make the player invulnerable for the duration (restored in finally).
var playerHealth = player != null ? player.GetComponent<HealthSystem>() : null;
var playerCc = player != null ? player.GetComponent<CharacterController>() : null;
float origPlayerInvuln = playerHealth != null ? (float)GetF(playerHealth, "thoiGianBatTuSauTrungDon") : 0f;
var gameOverCtrl = UnityEngine.Object.FindFirstObjectByType<GameOverController>();
if (playerHealth != null)
{
    if (playerHealth.DaChet)
    {
        playerHealth.HoiSinh();
        if (playerCc != null) playerCc.enabled = true;
    }
    SetF(playerHealth, "mauHienTai", playerHealth.MauToiDa);
    SetF(playerHealth, "thoiGianBatTuSauTrungDon", 99999f);
}
if (gameOverCtrl != null)
{
    SetF(gameOverCtrl, "isGameOverShown", false);
    var goPanel = GetF(gameOverCtrl, "gameOverPanel") as GameObject;
    if (goPanel != null) goPanel.SetActive(false);
}
Time.timeScale = 1f;

try
{
    // =====================================================================================
    // FIX 1 - Medic visual identity (prefab-backed) + channel indicator
    // =====================================================================================
    var medicPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Phuc/Enemy/Enemy_Medic.prefab");
    var tamPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Phuc/Enemy/Enemy_TamXa.prefab");
    Check("F1.1 medic prefab loads", medicPrefab != null && tamPrefab != null);

    var medicWhite = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Material/Enemy/MedicWhite.mat");
    var medicChannel = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Material/Enemy/MedicChannel.mat");
    Check("F1.2 MedicWhite material: URP Lit, bright neutral, not cyan",
        medicWhite != null && medicWhite.shader != null && medicWhite.shader.name == "Universal Render Pipeline/Lit"
        && medicWhite.color.r > 0.85f && medicWhite.color.g > 0.85f && medicWhite.color.b > 0.85f
        && Mathf.Abs(medicWhite.color.r - medicWhite.color.b) < 0.1f);
    Check("F1.3 MedicChannel material: URP Lit, emissive green-cyan",
        medicChannel != null && medicChannel.shader != null && medicChannel.shader.name == "Universal Render Pipeline/Lit"
        && medicChannel.HasProperty("_EmissionColor") && medicChannel.GetColor("_EmissionColor").maxColorComponent > 1f
        && medicChannel.color.g > 0.8f);

    Func<GameObject, Renderer[]> medics = go => go.GetComponentsInChildren<Renderer>(true)
        .Where(r => r != null && (r.name == "MedicBand" || r.name == "MedicCrossV" || r.name == "MedicCrossH" || r.name == "MedicChannelBeacon"))
        .ToArray();
    var prefabMedicRenderers = medics(medicPrefab);
    var prefabTamRenderers = medics(tamPrefab);
    Check("F1.4 medic prefab has white band + 2 cross bars + channel beacon (4 children under Chan)",
        prefabMedicRenderers.Length == 4
        && prefabMedicRenderers.Count(r => r.name == "MedicBand") == 1
        && prefabMedicRenderers.Count(r => r.name == "MedicCrossV") == 1
        && prefabMedicRenderers.Count(r => r.name == "MedicCrossH") == 1
        && prefabMedicRenderers.Count(r => r.name == "MedicChannelBeacon") == 1);
    Check("F1.5 medic prefab distinct from Enemy_TamXa (TamXa has none of these meshes)",
        prefabTamRenderers.Length == 0);

    bool whiteOnBand = prefabMedicRenderers.Where(r => r.name == "MedicBand" || r.name == "MedicCrossV" || r.name == "MedicCrossH")
        .All(r => r.sharedMaterial != null && r.sharedMaterial.name == "MedicWhite");
    bool channelOnBeacon = prefabMedicRenderers.Where(r => r.name == "MedicChannelBeacon")
        .All(r => r.sharedMaterial != null && r.sharedMaterial.name == "MedicChannel");
    Check("F1.6 band+cross use MedicWhite, beacon uses MedicChannel", whiteOnBand && channelOnBeacon);

    bool noColliders = prefabMedicRenderers.All(r => r.GetComponent<Collider>() == null);
    Check("F1.7 medic visual meshes have no collider (no hitbox drift)", noColliders);

    var beaconPrefabT = prefabMedicRenderers.FirstOrDefault(r => r.name == "MedicChannelBeacon");
    Check("F1.8 beacon starts inactive in prefab (hidden until channel)",
        beaconPrefabT != null && !beaconPrefabT.gameObject.activeSelf);

    var chanPrefab = medicPrefab.transform.Find("Chan");
    Check("F1.9 all 4 medic visual meshes parented under Chan (do not tilt with posture)",
        chanPrefab != null && prefabMedicRenderers.All(r => r.transform.parent == chanPrefab));

    // Runtime: scene instances inherit the prefab visual
    var medicSceneRenderers = medics(medic.gameObject);
    var medic2SceneRenderers = medics(medic2.gameObject);
    Check("F1.10 both scene medic instances have 4 medic meshes",
        medicSceneRenderers.Length == 4 && medic2SceneRenderers.Length == 4);

    // Runtime: beacon toggles with channel state (no Animator)
    var beaconRt = medic.gameObject.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "MedicChannelBeacon");
    Check("F1.11 scene medic beacon resolved", beaconRt != null && medicCtrl.ChannelIndicatorVisible == false);

    // Channel indicator ON during channel, OFF after complete
    if (rescue != null) rescue.enabled = false;
    foreach (var e in all)
    {
        if (e == null || e == medic || e == victim) continue;
        if (e.enabled) { e.enabled = false; disabled.Add(e); }
    }
    if (!victim.enabled && !victim.IsDead) victim.enabled = true;
    origChannel = (float)GetF(medicCtrl, "channelDuration");
    origGrace = (float)GetF(medicCtrl, "coverPauseGrace");
    origHp = victimHealth.MauHienTai;
    origCrippled = victimStatus.DangBiGayChan;
    var vAgent = victim.GetComponent<NavMeshAgent>();
    var vStatus = victimStatus;
    var mAgent = medic.GetComponent<NavMeshAgent>();

    // Helper: hard-reset the medic, put victim next to medic, crippled, low HP, and wait for channel
    Func<float, Task> StartChannel = async (duration) =>
    {
        if (medicCtrl.enabled) { medicCtrl.enabled = false; medicCtrl.enabled = true; }
        if (!medic.enabled && !medic.IsDead) medic.enabled = true;
        vStatus.KhoiPhucGayChan();
        vStatus.ApDungGayChan();
        SetF(victimHealth, "mauHienTai", Mathf.Min(20f, victimHealth.MauToiDa * 0.2f));
        victim.RescueBusy = false;
        victim.RescueTick = null;
        SetF(medicCtrl, "channelDuration", duration);

        // Place the victim within channelDistance of the medic. A bare Warp can silently no-op
        // (documented staging hazard), which left the medic stuck in Approaching for the whole
        // timeout and produced a progress=0.00 abort (run4 F1.15). Verify the placement and fall
        // back to the disable -> transform -> enable re-placement when it did not take.
        Vector3 want = medic.transform.position + medic.transform.right * 1.6f;
        NavMeshHit vh;
        if (vAgent != null && NavMesh.SamplePosition(want, out vh, 3f, NavMesh.AllAreas))
        {
            if (vAgent.isOnNavMesh) vAgent.Warp(vh.position);
            if (Vector3.Distance(victim.transform.position, medic.transform.position) > 2.2f)
            {
                vAgent.enabled = false;
                victim.transform.position = vh.position;
                await Task.Yield();
                vAgent.enabled = true;
                if (vAgent.isOnNavMesh) { vAgent.Warp(vh.position); vAgent.ResetPath(); vAgent.isStopped = true; }
            }
        }

        float t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 6f && !medicCtrl.IsChanneling) await Task.Delay(50);
        // IsChanneling flips the instant Approaching hands over; progress only accrues on the next
        // TickChannel frames. Wait for real progress so the abort assertion is deterministic.
        float t1 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t1 < 3f && medicCtrl.ChannelProgress <= 0.05f) await Task.Delay(25);
        Diag("StartChannel staged: channeling=" + medicCtrl.IsChanneling
            + " progress=" + medicCtrl.ChannelProgress.ToString("F2")
            + " phase=" + GetF(medicCtrl, "phase")
            + " flat=" + Vector3.Distance(medic.transform.position, victim.transform.position).ToString("F2"));
    };

    await StartChannel(30f);
    await Task.Delay(150);
    Diag("F1.12 phase=" + GetF(medicCtrl, "phase") + " channeling=" + medicCtrl.IsChanneling
        + " indActive=" + GetF(medicCtrl, "indicatorActive")
        + " ctrlEnabled=" + medicCtrl.enabled + " medicEnabled=" + medic.enabled
        + " beaconObj=" + (beaconRt != null ? beaconRt.name + "/parentActive=" + beaconRt.parent.gameObject.activeInHierarchy + "/selfActive=" + beaconRt.gameObject.activeSelf : "null")
        + " curVictim=" + (medicCtrl.CurrentVictim != null ? medicCtrl.CurrentVictim.name : "null")
        + " progress=" + medicCtrl.ChannelProgress.ToString("F2"));
    Check("F1.12 channel active -> beacon ON (ChannelIndicatorVisible)", medicCtrl.IsChanneling && medicCtrl.ChannelIndicatorVisible && beaconRt.gameObject.activeInHierarchy);

    float s0 = beaconRt.localScale.x;
    await Task.Delay(250);
    float s1 = beaconRt.localScale.x;
    Check("F1.13 beacon pulses subtly while channeling (scale changes, no Animator)", Mathf.Abs(s1 - s0) > 0.001f || Mathf.Abs(beaconRt.localScale.x - 0.2f) > 0.001f);

    // Complete a short channel -> beacon OFF
    SetF(medicCtrl, "channelDuration", 0.8f);
    int restores0 = EnemyMedicController.TotalRestores;
    float tWait = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - tWait < 6f && EnemyMedicController.TotalRestores == restores0) await Task.Delay(50);
    Check("F1.14 restore completes -> beacon OFF", EnemyMedicController.TotalRestores == restores0 + 1 && !medicCtrl.ChannelIndicatorVisible && !beaconRt.gameObject.activeInHierarchy);

    // Abort (hit) -> beacon OFF. Abort() has no re-acquire cooldown, so leaving the victim crippled
    // and in range lets the medic re-acquire it on the very next frame, which would mask the
    // post-abort state. Drive the medic tick synchronously right after flagging the hit: TickMedic
    // consumes hitPending, calls Abort() and returns false, so the state can be asserted before any
    // further frame runs.
    await StartChannel(30f);
    await Task.Delay(150);
    bool beaconOnBeforeAbort = medicCtrl.ChannelIndicatorVisible;
    float progressBeforeAbort = medicCtrl.ChannelProgress;
    int abortsBeforeHit = EnemyMedicController.TotalAborts;
    victimStatus.ThongBaoAIKhiBiDanh(null);
    bool medicStillOwns = medicCtrl.TickMedic(medic);
    Diag("F1.15 beaconOn=" + beaconOnBeforeAbort + " progressBefore=" + progressBeforeAbort.ToString("F2")
        + " stillOwns=" + medicStillOwns + " aborts=" + abortsBeforeHit + "->" + EnemyMedicController.TotalAborts
        + " phase=" + GetF(medicCtrl, "phase") + " channeling=" + medicCtrl.IsChanneling
        + " progressAfter=" + medicCtrl.ChannelProgress.ToString("F2")
        + " indActive=" + GetF(medicCtrl, "indicatorActive")
        + " curVictim=" + (medicCtrl.CurrentVictim != null ? medicCtrl.CurrentVictim.name : "null")
        + " medicEnabled=" + medic.enabled + " ctrlEnabled=" + medicCtrl.enabled
        + " flat=" + Vector3.Distance(medic.transform.position, victim.transform.position).ToString("F2")
        + " victimCrippled=" + victim.IsCrippled + " victimRescueBusy=" + victim.RescueBusy);
    Check("F1.15 hit abort -> channel aborted, progress reset, beacon OFF (progress "
            + progressBeforeAbort.ToString("F2") + " -> " + medicCtrl.ChannelProgress.ToString("F2")
            + ", aborts " + abortsBeforeHit + " -> " + EnemyMedicController.TotalAborts + ")",
        beaconOnBeforeAbort && progressBeforeAbort > 0.02f
        && !medicStillOwns
        && EnemyMedicController.TotalAborts == abortsBeforeHit + 1
        && medicCtrl.ChannelProgress < 0.05f && !medicCtrl.IsChanneling
        && !medicCtrl.ChannelIndicatorVisible && !beaconRt.gameObject.activeInHierarchy);
    victim.RescueBusy = true;

    // =====================================================================================
    // FIX 2 - true mobility lock on leg cripple
    // =====================================================================================
    // --- C1: body status authority ---
    // Keep the test victim out of the "about to die" band: an earlier StartChannel() left it at 20%
    // HP and stray combat damage during the cripple checks can kill it, which destroys the
    // GameObject mid-assertion (MissingReferenceException). HP is not what FIX 2 verifies.
    SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
    vStatus.KhoiPhucGayChan();
    Check("F2.1 healthy: DangKhoaDiChuyen false, HeSoTocDoHienTai > 0",
        !vStatus.DangKhoaDiChuyen && vStatus.HeSoTocDoHienTai > 0.9f);

    // make sure victim is not owned by medic / rescue
    medic.enabled = false;
    medicCtrl.enabled = false;
    victim.RescueBusy = false;
    victim.RescueTick = null;
    if (vAgent != null && vAgent.isOnNavMesh) vAgent.Warp(savedPlayerPos + new Vector3(0, 0, 25f));

    vStatus.ApDungGayChan();
    await Task.Delay(200);
    Check("F2.2 crippled: DangKhoaDiChuyen true, HeSoTocDoHienTai == 0",
        vStatus.DangKhoaDiChuyen && vStatus.DangBiGayChan && Mathf.Approximately(vStatus.HeSoTocDoHienTai, 0f));
    Check("F2.3 crippled: agent.speed == 0, isStopped == true, no path",
        vAgent != null && vAgent.isOnNavMesh && Mathf.Approximately(vAgent.speed, 0f) && vAgent.isStopped && !vAgent.hasPath);

    // --- C2: mover.MoveTo refuses to grant a destination while locked ---
    var mover = victim.Mover;
    bool moved = mover.MoveTo(victim.transform.position + victim.transform.forward * 6f);
    await Task.Delay(100);
    Check("F2.4 EnemyNavMover.MoveTo returns false and grants no path while crippled",
        !moved && !vAgent.hasPath && vAgent.isStopped && vAgent.velocity.sqrMagnitude < 0.0001f);

    // --- C3: forced agent re-enable from an external system is re-locked by authority ---
    if (vAgent.isOnNavMesh)
    {
        vAgent.isStopped = false;
        vAgent.speed = 6.5f;
        vAgent.SetDestination(victim.transform.position + victim.transform.forward * 8f);
    }
    await Task.Delay(250);
    Check("F2.5 authority re-locks agent every frame (isStopped true, speed 0, path cleared)",
        vAgent.isStopped && Mathf.Approximately(vAgent.speed, 0f) && !vAgent.hasPath);

    // --- C4: AI driven chase toward a visible target must not translate ---
    // Put the player 6m in front of the victim so the AI enters real combat states (Chase/Attack),
    // and put the victim back on the navmesh before measuring.
    if (vAgent.isOnNavMesh) vAgent.Warp(victim.transform.position);
    player.transform.position = victim.transform.position + victim.transform.forward * 6f;
    SetF(victim, "enableRandomPatrol", false);
    SetF(victim, "state", EnemyState.Chase);
    await Task.Delay(150);
    Vector3 posBefore = victim.transform.position;
    float maxDrift = 0f;
    float tDrift = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - tDrift < 1.5f)
    {
        float d = Vector3.Distance(posBefore, victim.transform.position);
        if (d > maxDrift) maxDrift = d;
        await Task.Delay(50);
    }
    Check("F2.6 crippled AI in Chase state does not self-translate (drift < 0.05m, onNavMesh=" + vAgent.isOnNavMesh + ")",
        maxDrift < 0.05f);
    Check("F2.7 crippled AI keeps speed 0 / stopped after 1.5s of Chase ticks",
        Mathf.Approximately(vAgent.speed, 0f) && vAgent.isStopped);

    // --- C5: cover controller guard ---
    var cover = victim.GetComponent<EnemyCoverController>();
    if (cover != null)
    {
        bool coverTick = cover.TickCover(player.transform);
        Check("F2.8 EnemyCoverController.TickCover returns false while crippled", !coverTick);
    }
    else
    {
        Check("F2.8 EnemyCoverController.TickCover returns false while crippled (no cover comp -> skip)", true);
    }

    // --- C6: ranged tactical squad guard ---
    Diag("pre-F2.9 victim=" + victim.name + " hp=" + victimHealth.MauHienTai.ToString("F1") + "/" + victimHealth.MauToiDa.ToString("F0")
        + " dead=" + victimHealth.DaChet + " aiEnabled=" + victim.enabled
        + " agentEnabled=" + vAgent.enabled + " onNav=" + vAgent.isOnNavMesh
        + " stopped=" + vAgent.isStopped + " speed=" + vAgent.speed.ToString("F2")
        + " crippled=" + vStatus.DangBiGayChan + " busy=" + victim.RescueBusy + " tick=" + (victim.RescueTick != null)
        + " pos=" + victim.transform.position.ToString("F1"));
    var squad = EnemyRangedTacticalSquad.Instance;
    if (squad != null)
    {
        // victim is a TamXa (ranged) -> may be a squad member; force a tick and confirm no move
        bool squadMoved = false;
        string squadDetail = "not-in-squad";
        var members = (System.Collections.IEnumerable)GetF(squad, "members");
        bool inSquad = false;
        foreach (var item in members)
        {
            var aiField = item.GetType().GetField("ai", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (aiField != null && aiField.GetValue(item) == victim) inSquad = true;
        }
        if (inSquad)
        {
            var tick = squad.GetType().GetMethod("TickMember", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (tick != null)
            {
                tick.Invoke(squad, new object[] { victim, player.transform });
                await Task.Delay(150);
                float squadMovedDist = Vector3.Distance(posBefore, victim.transform.position);
                squadMoved = squadMovedDist > 0.05f || !vAgent.isStopped || vAgent.speed > 0.01f;
                squadDetail = "moved=" + squadMovedDist.ToString("F4") + " stopped=" + vAgent.isStopped + " speed=" + vAgent.speed;
            }
        }
        Check("F2.9 ranged squad TickMember leaves crippled member locked (" + squadDetail + ")", !squadMoved);
    }
    else
    {
        Check("F2.9 ranged squad TickMember leaves crippled member locked (no squad -> skip)", true);
    }

    // --- C7: wall climber guard ---
    var climber = victim.GetComponent<EnemyWallClimber>();
    if (climber != null)
    {
        // The harness disables every climber for the run, but the cripple abort lives in
        // EnemyWallClimber.Update(). Re-enable the victim's climber for this section only, so
        // Update() actually ticks and the mid-climb abort can be observed.
        bool climberWasEnabled = climber.enabled;
        climber.enabled = true;
        var mTry = climber.GetType().GetMethod("TryStartClimb", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (mTry != null)
        {
            mTry.Invoke(climber, null);
        }
        await Task.Delay(120);
        string phaseAfter = GetF(climber, "phase").ToString();
        Check("F2.10 wall climber refuses to start while crippled (phase stays None) and agent stays locked (phase="
                + phaseAfter + " stopped=" + vAgent.isStopped + " speed=" + vAgent.speed.ToString("F2") + ")",
            phaseAfter == "None" && vAgent.isStopped && Mathf.Approximately(vAgent.speed, 0f));

        // Force a mid-climb state and confirm the guard aborts it and re-enables the AI.
        // Note: EnemyAI stays enabled during a climb (the climber only disables it in TickClimb),
        // so we must NOT disable it here: AbortClimb re-enables it, and the assertion checks it
        // ends up enabled + the agent re-locked.
        var phaseField = climber.GetType().GetField("phase", BindingFlags.Instance | BindingFlags.NonPublic);
        if (phaseField != null)
        {
            object climbEnum = Enum.Parse(phaseField.FieldType, "Climb");
            phaseField.SetValue(climber, climbEnum);
            await Task.Delay(200);
            string phaseMid = GetF(climber, "phase").ToString();
            Check("F2.11 crippled mid-climb is aborted: phase None, EnemyAI re-enabled, agent locked (phase="
                    + phaseMid + " aiEnabled=" + victim.enabled + " stopped=" + vAgent.isStopped
                    + " speed=" + vAgent.speed.ToString("F2") + ")",
                phaseMid == "None" && victim.enabled && vAgent.isStopped
                && Mathf.Approximately(vAgent.speed, 0f));
        }
        climber.enabled = climberWasEnabled;
    }
    else
    {
        Check("F2.10 wall climber refuses to start while crippled (no climber -> skip)", true);
    }

    // --- C8: heal-retreat controller fallback writes 0 ---
    var healRetreat = victim.GetComponent<EnemyHealRetreatController>();
    if (healRetreat != null)
    {
        bool healWasEnabled = healRetreat.enabled;
        healRetreat.enabled = true;
        var mSet = healRetreat.GetType().GetMethod("DatTocDoAgent", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (mSet != null)
        {
            mSet.Invoke(healRetreat, new object[] { 9f });
            await Task.Delay(120);
        }
        Check("F2.11b heal-retreat DatTocDoAgent(9) cannot raise crippled speed (speed="
                + vAgent.speed.ToString("F2") + " stopped=" + vAgent.isStopped + ")",
            Mathf.Approximately(vAgent.speed, 0f) && vAgent.isStopped);
        healRetreat.enabled = healWasEnabled;
    }
    else
    {
        Check("F2.11b heal-retreat DatTocDoAgent(9) cannot raise crippled speed (no comp -> skip)", true);
    }

    // --- C9: only medic clears the cripple ---
    // Guard the precondition explicitly: a dead victim has its agent disabled by HealthSystem,
    // which makes every downstream speed/stop assertion meaningless.
    Check("F2.11c victim still alive before the restore checks (hp=" + victimHealth.MauHienTai.ToString("F1")
            + " dead=" + victimHealth.DaChet + " agentEnabled=" + vAgent.enabled + ")",
        victim != null && !victimHealth.DaChet && vAgent.enabled && vAgent.isOnNavMesh);
    vStatus.KhoiPhucGayChan();
    await Task.Delay(120);
    // "Unlocked" must be proven by behaviour, not by isStopped: any state handler (Idle/Attack)
    // legitimately calls mover.Stop() on the same frame, so isStopped alone says nothing about
    // whether the mobility lock was released. A fresh MoveTo() that is accepted and grants a path
    // is the real proof, and the speed multiplier must be back above zero.
    var vMover = victim.Mover;
    // The forward probe can land off the NavMesh depending on where the victim happens to be
    // standing, so probe a full circle and accept the first destination the mover accepts.
    // Used for both F2.12 (after KhoiPhucGayChan) and F2.13 (after the 30s channel restore):
    // run13 failed F2.13 only because that one still used a single forward probe while the
    // victim happened to be standing where forward had no navmesh within sampleRadius.
    Func<bool> MoveProbeOk = () =>
    {
        if (vMover == null) return false;
        for (int i = 0; i < 12; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward;
            vMover.ClearDestination();
            if (vMover.MoveTo(victim.transform.position + dir * 3f)) return true;
        }
        return false;
    };
    bool moveAccepted = MoveProbeOk();
    await Task.Delay(200);
    Check("F2.12 KhoiPhucGayChan unlocks: DangKhoaDiChuyen false, speed restored > 0, mover accepts a new path (speed="
            + vAgent.speed.ToString("F2") + " stopped=" + vAgent.isStopped + " moveOk=" + moveAccepted
            + " hasPath=" + vAgent.hasPath + ")",
        !vStatus.DangKhoaDiChuyen && vAgent.speed > 0.1f && moveAccepted);

    // =====================================================================================
    // FIX 2 (cont.) - medic 30s channel restores lock
    // =====================================================================================
    medicCtrl.enabled = true;
    medic.enabled = true;
    await Task.Delay(200);
    // Capture the counter BEFORE starting the channel: with a short channelDuration the restore can
    // land inside StartChannel's own wait loop, which would make the delta assertion wait forever.
    int restores1 = EnemyMedicController.TotalRestores;
    await StartChannel(0.8f);
    tWait = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - tWait < 8f && EnemyMedicController.TotalRestores == restores1) await Task.Delay(50);
    Check("F2.13 medic 30s channel clears cripple and restores mobility (restores " + restores1 + " -> "
            + EnemyMedicController.TotalRestores + ", crippled=" + vStatus.DangBiGayChan
            + ", stopped=" + vAgent.isStopped + ", speed=" + vAgent.speed.ToString("F2") + ")",
        !vStatus.DangBiGayChan && vAgent.speed > 0.1f && EnemyMedicController.TotalRestores == restores1 + 1
        && vMover != null && MoveProbeOk());

    // =====================================================================================
    // FIX 2 - drag path still works while crippled
    // =====================================================================================
    // The rescue drag only commits when TryFindCover() can prove an enclosed pocket relative to a
    // live threat (EnemyCrippledRescueController.TryFindCover reads rescuerSensor.CurrentTarget).
    // A harness that disables every enemy and leaves the player far away has NO threat, so the
    // drag correctly falls back to Engaging and releases the body. This block therefore builds a
    // real 4-wall pocket around the pair plus a threat 14m away (same recipe as verify_medic G).
    medicCtrl.enabled = false;
    medic.enabled = false;
    SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
    vStatus.KhoiPhucGayChan();
    vStatus.ApDungGayChan();
    victim.RescueBusy = false;
    victim.RescueTick = null;
    var rescuer = all.Where(e => e != null && e != medic && e != victim && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_Melete"))
        .OrderBy(e => Vector3.Distance(e.transform.position, medic.transform.position)).First();
    if (!rescuer.enabled) rescuer.enabled = true;
    var rAgent = rescuer.GetComponent<NavMeshAgent>();

    // Clear stale rescue state: the earlier F2 blocks left pairs / guardedVictims behind, and
    // ScanForPairs skips any victim still listed in guardedVictims (no drag would ever start).
    if (rescue != null)
    {
        foreach (var fld in new[] { "pairs", "pairByVictim", "pairByRescuer", "pairBlockedUntil", "guardedVictims" })
        {
            var f = rescue.GetType().GetField(fld, BindingFlags.Instance | BindingFlags.NonPublic);
            object col = f != null ? f.GetValue(rescue) : null;
            if (col != null)
            {
                var clear = col.GetType().GetMethod("Clear", Type.EmptyTypes);
                if (clear != null) clear.Invoke(col, null);
            }
        }
    }
    EnemyCoverController.ReleaseReservation(victim);
    EnemyCoverController.ReleaseReservation(rescuer);
    foreach (var e in new[] { rescuer, victim }) { e.RescueTick = null; e.RescueBusy = false; }

    // Put the body next to the rescuer on the navmesh. A bare Warp is a silent no-op when the
    // agent is off-mesh (run16: body stayed 11m away and the rescuer died on "grab timeout"), so
    // place deterministically and verify the result is INSIDE grabDistance (1.8m). Sampling a
    // circle around the rescuer directly (rather than around an offset point) keeps the check
    // meaningful: HardPlaceNear's own tolerance (radius+1.5) is wider than the grab range.
    bool victimPlaced = false;
    for (int i = 0; i < 24 && !victimPlaced; i++)
    {
        Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
        NavMeshHit vnh;
        if (!NavMesh.SamplePosition(rescuer.transform.position + dir * 1.4f, out vnh, 2f, NavMesh.AllAreas))
        {
            continue;
        }
        vAgent.enabled = false;
        vAgent.transform.position = vnh.position;
        vAgent.enabled = true;
        vAgent.updatePosition = true;
        if (vAgent.isOnNavMesh)
        {
            vAgent.ResetPath();
            vAgent.velocity = Vector3.zero;
            vAgent.isStopped = true;
        }
        float gapToRescuer = Vector3.Distance(victim.transform.position, rescuer.transform.position);
        victimPlaced = vAgent.isOnNavMesh && gapToRescuer <= 1.7f;
    }
    Diag("F2.14 victim placed=" + victimPlaced + " distToRescuer="
        + Vector3.Distance(victim.transform.position, rescuer.transform.position).ToString("F2")
        + " onNav=" + (vAgent != null && vAgent.isOnNavMesh));

    // Threat + pocket geometry:
    //   * TryFindCover() needs pair.rescuerSensor.CurrentTarget != null, so the rescuer must have
    //     real line of sight to the threat (player ~14m away, nothing in between).
    //   * The pocket it searches for must be hidden from that threat and enclosed by 2+ walls.
    // So the 4-wall pocket is built BEHIND the rescuer (opposite the threat) while the rescuer
    // itself stays in the open facing the player.
    //
    // The player is a 2m capsule whose pivot is at the centre: teleporting it to the floor height
    // buries the capsule in the collider and the CharacterController drops it through the map.
    // Candidate points are therefore validated for (a) same walkable floor, (b) unobstructed LOS.
    var rescuerSensor = rescuer.Sensor;
    Vector3 rescuerPos0 = rescuer.transform.position;
    var pcc = player.GetComponent<CharacterController>();
    bool foundLosDir = false;
    Vector3 playerSpot = rescuerPos0;
    float playerFloorY = rescuerPos0.y;
    float playerEyeY = rescuerPos0.y;

    SetF(rescuer, "enableRandomPatrol", false);
    SetF(rescuer, "lockStateFromInspector", true);
    SetF(rescuer, "state", EnemyState.Idle);
    if (rAgent != null && rAgent.isOnNavMesh) { rAgent.ResetPath(); rAgent.isStopped = true; }

    // Try candidate directions until the sensor really reports CurrentTarget: the acceptance test
    // is the sensor's own raycast (which the player's own colliders can occlude), so a single
    // pre-validated direction is fragile. Each attempt teleports the player, faces the rescuer
    // along that exact direction and polls the sensor.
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

        // The player capsule is 2m tall with its pivot at the centre: placing it at the floor
        // height buries the capsule and the CharacterController drops it through the map.
        float standY = gh.point.y + pcc.height * 0.5f + 0.05f;
        player.transform.position = new Vector3(nh.position.x, standY, nh.position.z);
        // Face the rescuer along the exact horizontal direction used to place the player, so the
        // 110-degree vision cone (55 degrees half-angle) is guaranteed to contain the threat.
        rescuer.transform.rotation = Quaternion.LookRotation(
            new Vector3(nh.position.x - rescuerPos0.x, 0f, nh.position.z - rescuerPos0.z).normalized);
        if (rAgent != null && rAgent.isOnNavMesh) { rAgent.ResetPath(); rAgent.isStopped = true; }

        float tAcq = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tAcq < 1.2f && (rescuerSensor == null || rescuerSensor.CurrentTarget == null))
            await Task.Delay(50);

        if (rescuerSensor != null && rescuerSensor.CurrentTarget != null)
        {
            foundLosDir = true;
            playerSpot = nh.position;
            playerFloorY = gh.point.y;
            playerEyeY = standY;
        }
    }
    bool rescuerHasTarget = rescuerSensor != null && rescuerSensor.CurrentTarget != null;
    // Mirror the sensor's own LOS query so a failure says exactly what blocked the ray.
    string losDetail = "n/a";
    if (rescuerSensor != null)
    {
        Vector3 so = rescuerPos0 + Vector3.up * rescuerSensor.EyeHeight;
        Vector3 st = player.transform.position + Vector3.up * (rescuerSensor.EyeHeight * 0.5f);
        Vector3 sd = st - so;
        RaycastHit sh;
        if (Physics.Raycast(so, sd.normalized, out sh, sd.magnitude, rescuerSensor.ObstacleMask, QueryTriggerInteraction.Ignore))
            losDetail = "blockedBy=" + sh.collider.name + "/layer=" + sh.collider.gameObject.layer + "/atY=" + sh.point.y.ToString("F2");
        else losDetail = "clear";
    }
    Check("F2.14a rescuer acquires the threat at 14m (CurrentTarget != null) [openDir=" + foundLosDir
            + " spot=" + playerSpot.ToString("F1") + " floorY=" + playerFloorY.ToString("F2")
            + " playerY=" + player.transform.position.y.ToString("F2")
            + " dist=" + (rescuerSensor != null ? rescuerSensor.DistanceToPlayer.ToString("F2") : "n/a")
            + " los=" + (rescuerSensor != null && rescuerSensor.HasLineOfSight)
            + " ray=" + losDetail
            + " coneAngle=" + (rescuerSensor != null
                ? Vector3.Angle(rescuer.transform.forward, player.transform.position - rescuer.transform.position).ToString("F1")
                : "n/a")
            + "]",
        rescuerHasTarget);

    Vector3 pocketCenter = new Vector3(rescuerPos0.x - 10f, rescuerPos0.y, rescuerPos0.z);
    var dragWalls = new List<GameObject>();
    Action<Vector3, Vector3> MakeDragWall = (pos, size) =>
    {
        var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
        w.name = "TestDragPocketWall";
        w.transform.position = pos;
        w.transform.localScale = size;
        dragWalls.Add(w);
    };
    float dragTop = pocketCenter.y + 2.5f;
    MakeDragWall(new Vector3(pocketCenter.x + 2.6f, dragTop, pocketCenter.z), new Vector3(0.5f, 4f, 6.5f));
    MakeDragWall(new Vector3(pocketCenter.x - 2.6f, dragTop, pocketCenter.z), new Vector3(0.5f, 4f, 6.5f));
    MakeDragWall(new Vector3(pocketCenter.x, dragTop, pocketCenter.z + 2.6f), new Vector3(6.5f, 4f, 0.5f));
    MakeDragWall(new Vector3(pocketCenter.x, dragTop, pocketCenter.z - 2.6f), new Vector3(6.5f, 4f, 0.5f));
    await Task.Delay(100);

    bool pocketOk = EnemyCoverController.IsEnclosedCover(pocketCenter, player.transform.position,
        rescuerSensor != null ? rescuerSensor.ObstacleMask : ~0,
        rescuerSensor != null ? rescuerSensor.EyeHeight : 1.6f, 4f);
    Check("F2.14b synthetic drag pocket behind rescuer verifies enclosed cover against the threat", pocketOk);

    // Capture the pre-drag position BEFORE the coordinator is re-enabled and before the settle
    // delay: the drag can start AND complete inside that 150ms window (run14: wait=0.00s
    // active=False completedFast=True, moved=0.000m because dragPos0 was sampled after the body had
    // already been carried), which made F2.15 read 0.000m on a drag that really happened.
    Vector3 dragPos0 = victim.transform.position;
    if (rescue != null) rescue.enabled = rescueWasEnabled;
    // Read the completion counter BEFORE the drag can possibly finish: the rescuer reaches the
    // pocket inside the 1.2s capture loop below, so sampling this afterwards would read a value
    // that already includes the very completion we are waiting for (observed: log shows
    // "[Rescue] Hoan tat keo" yet completed=False).
    int completedBefore = rescue != null ? rescue.TotalDragsCompleted : 0;
    // Evidence capture: the coordinator's own event log says WHY the drag ended (complete vs abort).
    var dragLogs = new List<string>();
    Application.LogCallback dragLogCb = (msg, stack, type) =>
    {
        if (msg != null && msg.StartsWith("[Rescue]")) dragLogs.Add(msg);
    };
    Application.logMessageReceived += dragLogCb;
    if (rescue != null) SetF(rescue, "logRescueEvents", true);
    await Task.Delay(150);
    float dragStart = Time.realtimeSinceStartup;
    // dragPos0 was captured above, before the coordinator was re-enabled: the coordinator can pick
    // a pocket right next to the rescuer, in which case the drag starts and completes inside one
    // 50ms poll interval (run6) or even inside the 150ms settle delay (run14). Waiting for
    // "active OR completed" catches both cases and keeps the displacement measurement valid.
    while (Time.realtimeSinceStartup - dragStart < 8f
        && (rescue == null || (rescue.ActiveDragCount == 0 && rescue.TotalDragsCompleted <= completedBefore)))
        await Task.Delay(50);
    float dragEnd = Time.realtimeSinceStartup;
    bool dragWasActive = rescue != null && rescue.ActiveDragCount > 0;
    bool dragCompletedFast = rescue != null && rescue.TotalDragsCompleted > completedBefore;
    bool dragging = dragWasActive || dragCompletedFast;
    float hpBeforeDrag = victimHealth.MauHienTai;
    // Capture the pocket the coordinator actually chose for this pair, so the post-drag assertion
    // can prove the body was carried to THAT pocket (not just moved somewhere).
    Vector3 chosenPocket = pocketCenter;
    bool hasChosenPocket = false;
    object chosenPair = null;
    if (dragWasActive)
    {
        // Let the rescuer drag the body for 1.2s; the victim transform must be moved by the
        // rescue controller even though its own agent is locked.
        float tCap = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tCap < 1.2f)
        {
            if (!hasChosenPocket && rescue != null)
            {
                var pairsFld = rescue.GetType().GetField("pairs", BindingFlags.Instance | BindingFlags.NonPublic);
                object pairsList = pairsFld != null ? pairsFld.GetValue(rescue) : null;
                var cntProp = pairsList != null ? pairsList.GetType().GetProperty("Count") : null;
                int pairCount = cntProp != null ? (int)cntProp.GetValue(pairsList) : 0;
                object curPair = pairCount > 0
                    ? pairsList.GetType().GetProperty("Item").GetValue(pairsList, new object[] { 0 })
                    : null;
                if (curPair != null && (bool)GetF(curPair, "hasCoverPoint"))
                {
                    chosenPocket = (Vector3)GetF(curPair, "coverPoint");
                    chosenPair = curPair;
                    hasChosenPocket = true;
                }
            }
            await Task.Delay(40);
        }
    }
    float draggedDist = Vector3.Distance(dragPos0, victim.transform.position);
    Check("F2.14 crippled victim can still be dragged (ActiveDragCount > 0) [state="
            + (rescue != null ? rescue.DescribeState().Replace("\n", " | ").Trim() : "no-rescue")
            + " wait=" + (dragEnd - dragStart).ToString("F2") + "s active=" + dragWasActive
            + " completedFast=" + dragCompletedFast + "]",
        dragging);
    Check("F2.15 drag physically moves the crippled body while its own agent stays locked (moved="
            + draggedDist.ToString("F3") + "m stopped=" + vAgent.isStopped + " speed=" + vAgent.speed.ToString("F2") + ")",
        draggedDist > 0.05f && vAgent.isStopped && Mathf.Approximately(vAgent.speed, 0f));
    // The drag must be pure transport: no heal (HP may not rise above the pre-drag value) and the
    // cripple must survive the whole carry (only the medic clears it).
    Check("F2.16 drag does not heal or clear cripple (hp " + hpBeforeDrag.ToString("F1") + " -> "
            + victimHealth.MauHienTai.ToString("F1") + ", crippled=" + vStatus.DangBiGayChan + ")",
        vStatus.DangBiGayChan && victimHealth.MauHienTai <= hpBeforeDrag + 0.01f);

    // --- F2.23: the drag actually finishes with the body inside the enclosed pocket.
    // This is the real gameplay contract Bug 1 broke: before the trail-carry fix the drag aborted
    // ("snap exceeded at release") and left the body ~2.3m outside cover.
    float waitDone = Time.realtimeSinceStartup;
    bool gotComplete = false;
    float completeAt = 0f;
    Vector3 posAtComplete = victim.transform.position;
    Vector3 playerAtComplete = player.transform.position;
    Vector3 anchorAtComplete = Vector3.zero;
    bool anchorSetAtComplete = false;
    bool onNavAtComplete = false;
    bool stoppedAtComplete = false;
    string agentAtComplete = "n/a";
    var postSamples = new List<string>();
    float lastPostD = -1f;
    while (rescue != null && Time.realtimeSinceStartup - waitDone < 14f)
    {
        if (rescue.TotalDragsCompleted > completedBefore)
        {
            if (!gotComplete)
            {
                gotComplete = true;
                completeAt = Time.realtimeSinceStartup;
                // Snapshot everything in the SAME frame the drag completes. The coordinator
                // immediately re-scans (pairScanInterval) and, while the victim is still crippled
                // and in threat range, can start a second drag within ~0.3s. Reading the live
                // transform/anchor after the loop therefore measures a LATER drag and produced
                // bogus 9m gaps even though the drag under test landed 0.4m from its anchor.
                posAtComplete = victim.transform.position;
                playerAtComplete = player.transform.position;
                anchorAtComplete = rescue.LastDragAnchor;
                anchorSetAtComplete = rescue.HasDragAnchor;
                onNavAtComplete = vAgent != null && vAgent.isOnNavMesh;
                stoppedAtComplete = vAgent != null && vAgent.isStopped;
                if (vAgent != null)
                {
                    agentAtComplete = "updPos=" + vAgent.updatePosition
                        + " hasPath=" + vAgent.hasPath
                        + " pathEnd=" + vAgent.pathEndPosition.ToString("F2")
                        + " nextPos=" + vAgent.nextPosition.ToString("F2")
                        + " vel=" + vAgent.velocity.magnitude.ToString("F2")
                        + " rem=" + vAgent.remainingDistance.ToString("F2")
                        + " dest=" + vAgent.destination.ToString("F2")
                        + " agentT=" + vAgent.transform.position.ToString("F2")
                        + " pocket=" + chosenPocket.ToString("F2");
                }
            }
            else
            {
                float dNow = Vector3.Distance(new Vector3(victim.transform.position.x, 0f, victim.transform.position.z),
                    new Vector3(anchorAtComplete.x, 0f, anchorAtComplete.z));
                // Record sparsely: only while the distance is still changing (plus the first few
                // samples), so the log stays readable while still showing what moved the body.
                bool changed = postSamples.Count < 4 || Mathf.Abs(dNow - lastPostD) > 0.05f;
                lastPostD = dNow;
                if (changed)
                {
                    postSamples.Add("+" + (Time.realtimeSinceStartup - completeAt).ToString("F2") + "s d="
                        + dNow.ToString("F2")
                        + " pairs=" + rescue.PairCount + " onNav=" + (vAgent != null && vAgent.isOnNavMesh)
                        + " updPos=" + (vAgent != null && vAgent.updatePosition)
                        + " stop=" + (vAgent != null && vAgent.isStopped)
                        + " hasPath=" + (vAgent != null && vAgent.hasPath)
                        + " vel=" + (vAgent != null ? vAgent.velocity.magnitude.ToString("F2") : "n/a")
                        + " spd=" + (vAgent != null ? vAgent.speed.ToString("F2") : "n/a")
                        + " next=" + (vAgent != null ? vAgent.nextPosition.ToString("F2") : "n/a")
                        + " crippled=" + victim.IsCrippled + " busy=" + victim.RescueBusy
                        + " tick=" + (victim.RescueTick != null)
                        + " tactical=" + (victim.TacticalTick != null)
                        + " aiEnabled=" + victim.enabled
                        + " state=" + victim.CurrentState
                        + " bodyLock=" + (victim.BodyStatus != null && victim.BodyStatus.DangKhoaDiChuyen)
                        + " pos=" + victim.transform.position.ToString("F2"));
                }
                if (Time.realtimeSinceStartup - completeAt >= 1.0f) break;
            }
        }
        await Task.Delay(20);
    }
    bool dragCompleted = gotComplete;
    // Assert against the completion-instant snapshot: that is the state the drag under test
    // produced. Everything below is derived from the snapshot, never from live post-loop values.
    // Note: the anchor IS the sampled cover point (CompleteDrag anchors on coverHit.position),
    // so the separate chosenPocket capture is diagnostic only - it can race when the drag
    // finishes before the capture loop samples the pair.
    float victimToPocket = Vector3.Distance(
        new Vector3(posAtComplete.x, 0f, posAtComplete.z),
        new Vector3(chosenPocket.x, 0f, chosenPocket.z));
    float victimToAnchor = anchorSetAtComplete ? Vector3.Distance(
        new Vector3(posAtComplete.x, 0f, posAtComplete.z),
        new Vector3(anchorAtComplete.x, 0f, anchorAtComplete.z)) : -1f;
    // Evaluate enclosure against the threat position that existed when the body was dropped, not
    // against the live player position 1s later. The controller picks and verifies the pocket with
    // the drop-time threat (ResolveBodyDropPoint / TryFindCover read rescuerSensor.CurrentTarget),
    // and the player is a live object that can walk during the post-completion wait: run28 measured
    // drop-time enclosed=True (threatPos=(24.39, 7.70, -142.82)) while the late re-check read
    // False. Both oracles are logged so the difference is visible.
    bool victimEnclosedAtDrop = gotComplete && rescuerSensor != null
        && EnemyCoverController.IsEnclosedCover(
            posAtComplete, playerAtComplete, rescuerSensor.ObstacleMask,
            rescuerSensor.EyeHeight, 4f);
    bool anchorEnclosedAtDrop = gotComplete && anchorSetAtComplete && rescuerSensor != null
        && EnemyCoverController.IsEnclosedCover(
            anchorAtComplete, playerAtComplete, rescuerSensor.ObstacleMask,
            rescuerSensor.EyeHeight, 4f);
    bool victimEnclosed = gotComplete && rescuerSensor != null && EnemyCoverController.IsEnclosedCover(
        posAtComplete, player.transform.position, rescuerSensor.ObstacleMask,
        rescuerSensor.EyeHeight, 4f);
    bool anchorEnclosed = gotComplete && anchorSetAtComplete && rescuerSensor != null
        && EnemyCoverController.IsEnclosedCover(
            anchorAtComplete, player.transform.position, rescuerSensor.ObstacleMask,
            rescuerSensor.EyeHeight, 4f);
    Application.logMessageReceived -= dragLogCb;
    if (rescue != null) SetF(rescue, "logRescueEvents", false);
    // Dump which colliders the enclosure ring actually sees at assertion time. CountEnclosingObstacles
    // accepts ANY collider on the obstacle mask, and the enemy prefabs carry non-trigger BoxColliders
    // on layer 0 ("pack") that are NOT excluded by EnemyTargetSensor.BuildObstacleMask (it only
    // excludes the enemy's own layer and Ally). If a transient collider (the rescuer standing next
    // to the body) is what makes the check pass, the result flips as soon as it walks away.
    Func<Vector3, string> RingDump = pt =>
    {
        if (rescuerSensor == null) return "n/a";
        Vector3 o = pt + Vector3.up * rescuerSensor.EyeHeight;
        LayerMask m = rescuerSensor.ObstacleMask;
        var sb = new System.Text.StringBuilder();
        for (int d = 0; d < 8; d++)
        {
            Vector3 dir = Quaternion.Euler(0f, d * 45f, 0f) * Vector3.forward;
            RaycastHit rh;
            if (Physics.Raycast(o, dir, out rh, 4f, m, QueryTriggerInteraction.Ignore))
            {
                sb.Append("[" + d + ":" + rh.collider.name + " L" + rh.collider.gameObject.layer
                    + " d=" + rh.distance.ToString("F2") + "]");
            }
        }
        return sb.Length == 0 ? "(no hits)" : sb.ToString();
    };
    Diag("F2.23 drag log: " + (dragLogs.Count == 0 ? "(none)" : string.Join(" || ", dragLogs)));
    Diag("F2.23 enclosure: playerAtComplete=" + playerAtComplete.ToString("F2")
        + " playerNow=" + player.transform.position.ToString("F2")
        + " victimAtDropEnclosed=" + victimEnclosedAtDrop
        + " anchorAtDropEnclosed=" + anchorEnclosedAtDrop
        + " victimLiveEnclosed=" + victimEnclosed
        + " anchorLiveEnclosed=" + anchorEnclosed
        + " rescuerNow=" + (rescuer != null ? rescuer.transform.position.ToString("F2") : "n/a")
        + " ringVictimNow=" + RingDump(posAtComplete)
        + " ringAnchorNow=" + RingDump(anchorAtComplete));
    Diag("F2.23 complete snapshot: got=" + gotComplete
        + " posAtComplete=" + posAtComplete.ToString("F2")
        + " playerAtComplete=" + playerAtComplete.ToString("F2")
        + " anchorAtComplete=" + anchorAtComplete.ToString("F2")
        + " anchorSet=" + anchorSetAtComplete
        + " dAtComplete=" + (gotComplete && anchorSetAtComplete ? Vector3.Distance(
            new Vector3(posAtComplete.x, 0f, posAtComplete.z),
            new Vector3(anchorAtComplete.x, 0f, anchorAtComplete.z)).ToString("F2") : "n/a")
        + " onNavAtComplete=" + onNavAtComplete + " stoppedAtComplete=" + stoppedAtComplete
        + " agentAtComplete=[" + agentAtComplete + "]"
        + " post=[" + string.Join(" ; ", postSamples) + "]");
    Diag("F2.23 state: " + (rescue != null ? rescue.DescribeState().Replace("\n", " | ").Trim() : "no-rescue"));
    Check("F2.23 drag carries the body INTO the enclosed pocket (completed=" + dragCompleted
            + " pocketFound=" + hasChosenPocket + " anchor=" + anchorSetAtComplete
            + " victimToAnchor=" + victimToAnchor.ToString("F2")
            + "m victimToPocket=" + victimToPocket.ToString("F2")
            + "m victimEnclosed=" + victimEnclosed + " anchorEnclosed=" + anchorEnclosed
            + " resyncs=" + (rescue != null ? rescue.TotalCarryResyncs : -1)
            + " offMeshReleases=" + (rescue != null ? rescue.TotalOffMeshReleases : -1)
            + " stillCrippled=" + vStatus.DangBiGayChan
            + " agentStopped=" + stoppedAtComplete + ")",
        dragCompleted && anchorSetAtComplete && victimToAnchor <= 1.5f && victimEnclosed
        && anchorEnclosed && vStatus.DangBiGayChan && onNavAtComplete);

    foreach (var w in dragWalls) UnityEngine.Object.Destroy(w);
    if (rescue != null) rescue.enabled = false;
    victim.RescueTick = null;
    victim.RescueBusy = false;
    rescuer.RescueTick = null;
    rescuer.RescueBusy = false;
    if (!rescuer.enabled && !rescuer.IsDead) rescuer.enabled = true;
    await Task.Delay(100);

    // =====================================================================================
    // FIX 3 - visible banter speech cue (code-only)
    // =====================================================================================
    vStatus.KhoiPhucGayChan();
    bool medicWasEnabled = medic.enabled;
    medic.enabled = false;
    medicCtrl.enabled = false;
    victim.enabled = false;
    await Task.Delay(120);
    var banter = EnemyIdleBanterController.Instance;
    Check("F3.0 banter controller exists", banter != null);
    if (banter != null)
    {
        var melee = all.Where(e => e != null && e != medic && e != victim && !e.IsMedic && !e.IsCrippled && e.TacticalTick == null && e.name.StartsWith("Enemy_Melete")).Take(2).ToArray();
        var a = melee[0]; var b = melee[1];
        bool origLockA = (bool)GetF(a, "lockStateFromInspector");
        bool origLockB = (bool)GetF(b, "lockStateFromInspector");
        foreach (var e in new[] { a, b })
        {
            if (!e.enabled) e.enabled = true;
            e.RescueBusy = false; e.RescueTick = null;
            var ag = e.GetComponent<NavMeshAgent>();
            if (ag != null && ag.isOnNavMesh) { ag.isStopped = true; ag.ResetPath(); }
            SetF(e, "enableRandomPatrol", false);
            // Freeze the AI state machine: without this EvaluateState turns Idle into Return and the
            // unit walks home, which makes IsIdleSafe() false and prunes the banter pair.
            SetF(e, "lockStateFromInspector", true);
            SetF(e, "state", EnemyState.Idle);
        }
        // The player capsule pivot is at its centre, so teleporting it to a foot-height Y buries it
        // in the floor and the CharacterController drops it through the map (no threat ever registers).
        Action<Vector3> PlacePlayerNear = spot =>
        {
            RaycastHit fh;
            float floorY = spot.y;
            if (Physics.Raycast(spot + Vector3.up * 2f, Vector3.down, out fh, 6f, ~0, QueryTriggerInteraction.Ignore))
            {
                floorY = fh.point.y;
            }
            player.transform.position = new Vector3(spot.x, floorY + pcc.height * 0.5f + 0.05f, spot.z);
        };
        PlacePlayerNear(new Vector3(a.transform.position.x + 60f, a.transform.position.y, a.transform.position.z));
        var agA = a.GetComponent<NavMeshAgent>();
        var agB = b.GetComponent<NavMeshAgent>();
        // Put both speakers on the NavMesh 3m apart. A bare agB.Warp(a.pos + right*3) silently fails
        // when that offset lands off-mesh (previous run: abDist=20.64 -> no idle pair was ever
        // formed, so F3.1/F3.2/F3.3/F3.5 all failed on a setup precondition). Sample first, then
        // verify the resulting gap is inside the 2-4m banter range.
        if (agA != null && agA.enabled)
        {
            NavMeshHit nhA;
            if (NavMesh.SamplePosition(a.transform.position, out nhA, 6f, NavMesh.AllAreas))
                agA.Warp(nhA.position);
        }
        float abDist = Vector3.Distance(a.transform.position, b.transform.position);
        for (int i = 0; i < 24 && agB != null && agB.enabled; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
            NavMeshHit nhB;
            if (!NavMesh.SamplePosition(a.transform.position + dir * 3f, out nhB, 2f, NavMesh.AllAreas)) continue;
            if (!agB.Warp(nhB.position)) continue;
            abDist = Vector3.Distance(a.transform.position, b.transform.position);
            if (abDist >= 2f && abDist <= 4f) break;
        }
        Diag("F3.1 placement: abDist=" + abDist.ToString("F2")
            + " aOnNav=" + (agA != null && agA.isOnNavMesh)
            + " bOnNav=" + (agB != null && agB.isOnNavMesh)
            + " aPos=" + a.transform.position.ToString("F1")
            + " bPos=" + b.transform.position.ToString("F1"));
        a.transform.rotation = Quaternion.identity;
        b.transform.rotation = Quaternion.Euler(0, 180, 0);
        float origMinCd = (float)GetF(banter, "minCooldown"), origMaxCd = (float)GetF(banter, "maxCooldown");
        float origMinGl = (float)GetF(banter, "minGlanceDuration"), origMaxGl = (float)GetF(banter, "maxGlanceDuration");
        float origMinInt = (float)GetF(banter, "minGlanceInterval"), origMaxInt = (float)GetF(banter, "maxGlanceInterval");
        // Drop any pair that was created earlier with the production 8-16s cooldown: its
        // nextGlanceTime is already baked in, so shortening the fields afterwards would still
        // leave the pair silent for up to 16s and the cue scan would see nothing.
        // Go through the controller's own RemovePair instead of clearing the lists by reflection:
        // a raw list clear leaves the cue GameObjects parented to the speakers and still active,
        // and those orphans then poison the F3.3 scan (a stale cue is never re-swayed, so drift
        // reads 0.0000) and the F3.5/F3.6 "no active BanterCue" assertions (pairs=0 cues=0 yet an
        // orphan transform is still found). RemovePair destroys the cue, frees the bubble material
        // and restores the base rotation exactly as production does.
        Action clearBanterPairs = () =>
        {
            var mRemovePair = banter.GetType().GetMethod("RemovePair", BindingFlags.Instance | BindingFlags.NonPublic);
            if (mRemovePair != null)
            {
                int guard = 0;
                while (banter.ActivePairCount > 0 && guard++ < 64)
                {
                    mRemovePair.Invoke(banter, new object[] { 0 });
                }
            }
            // Belt and braces: reap any cue orphaned by an earlier reflection-based list clear.
            foreach (var e in EnemyAI.AllEnemies)
            {
                if (e == null) continue;
                foreach (var tr in e.GetComponentsInChildren<Transform>(true))
                {
                    if (tr != null && tr.name == "BanterCue") UnityEngine.Object.Destroy(tr.gameObject);
                }
            }
        };
        clearBanterPairs();
        SetF(banter, "nextPairScanTime", 0f);
        SetF(banter, "minCooldown", 0.15f); SetF(banter, "maxCooldown", 0.15f);
        SetF(banter, "minGlanceDuration", 1.2f); SetF(banter, "maxGlanceDuration", 1.2f);
        SetF(banter, "minGlanceInterval", 0.2f); SetF(banter, "maxGlanceInterval", 0.2f);

        // The controller only shows the cue during a glance window (glanceDuration then a gap), so
        // a passive poll can land in the gap. Force the next glance by zeroing the pair's timer so
        // the assertions below are deterministic.
        Action forceGlance = () =>
        {
            var pf = banter.GetType().GetField("pairs", BindingFlags.Instance | BindingFlags.NonPublic);
            object list = pf != null ? pf.GetValue(banter) : null;
            if (list == null) return;
            var itemProp = list.GetType().GetProperty("Item");
            var countProp = list.GetType().GetProperty("Count");
            int n = countProp != null ? (int)countProp.GetValue(list) : 0;
            for (int i = 0; i < n; i++)
            {
                object boxed = itemProp.GetValue(list, new object[] { i });
                var ng = boxed.GetType().GetField("nextGlanceTime", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var gl = boxed.GetType().GetField("glancing", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (ng != null) ng.SetValue(boxed, 0f);
                if (gl != null) gl.SetValue(boxed, false);
                itemProp.SetValue(list, boxed, new object[] { i });
            }
        };

        float tG = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tG < 3f && banter.ActivePairCount < 1) await Task.Delay(50);
        Check("F3.1 idle pair within 2-4m detected", banter.ActivePairCount >= 1);

        forceGlance();
        float tCueUp = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tCueUp < 2f && banter.VisibleCueCount == 0) await Task.Delay(20);

        // Snapshot the cue's properties into plain values while it is alive: the controller
        // destroys the cue when the glance window closes, and a captured Unity reference then
        // compares equal to null (fake null), which would silently fail every assertion.
        bool sawGlance = false, sawCue = false;
        int maxCues = 0;
        float maxCueDrift = 0f;
        bool cuePosCaptured = false;
        Vector3 cuePos0 = Vector3.zero;
        string cueTextStr = null, cueFontName = null, cueBubbleMat = null;
        bool cueHasBubble = false, cueParentOk = false, cueHasTextMesh = false;
        // The scan pairs enemies in AllEnemies order, so the pair that actually speaks is not
        // guaranteed to be (a, b). Resolve the real speakers from the controller's own pair list
        // instead of assuming, otherwise the cue lookup silently finds nothing (maxCues=2 but
        // cuePosCaptured=False in an earlier run).
        Func<EnemyAI[]> pairSpeakers = () =>
        {
            var pf = banter.GetType().GetField("pairs", BindingFlags.Instance | BindingFlags.NonPublic);
            object list = pf != null ? pf.GetValue(banter) : null;
            if (list == null) return new EnemyAI[0];
            var cntProp = list.GetType().GetProperty("Count");
            int n = cntProp != null ? (int)cntProp.GetValue(list) : 0;
            if (n == 0) return new EnemyAI[0];
            object boxed = list.GetType().GetProperty("Item").GetValue(list, new object[] { 0 });
            var fa = boxed.GetType().GetField("a", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var fb = boxed.GetType().GetField("b", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return new[] { fa != null ? fa.GetValue(boxed) as EnemyAI : null,
                           fb != null ? fb.GetValue(boxed) as EnemyAI : null };
        };
        string speakerNames = "(none)";
        float tScan = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tScan < 1.2f)
        {
            if (banter.GlancingCount > 0) sawGlance = true;
            int cues = banter.VisibleCueCount;
            if (cues > maxCues) maxCues = cues;
            if (cues > 0) sawCue = true;

            EnemyAI[] spk = pairSpeakers();
            if (spk.Length == 2 && spk[0] != null && spk[1] != null)
                speakerNames = spk[0].name + "+" + spk[1].name;
            Transform cueTr = null;
            Transform cueOwner = null;
            foreach (var sp in spk)
            {
                if (sp == null) continue;
                var tr = sp.GetComponentsInChildren<Transform>(true)
                    .FirstOrDefault(t => t.name == "BanterCue" && t.gameObject.activeInHierarchy);
                if (tr != null) { cueTr = tr; cueOwner = sp.transform; break; }
            }
            if (cueTr != null)
            {
                if (!cuePosCaptured)
                {
                    cuePos0 = cueTr.localPosition;
                    cuePosCaptured = true;
                }
                float drift = Vector3.Distance(cuePos0, cueTr.localPosition);
                if (drift > maxCueDrift) maxCueDrift = drift;

                if (cueTextStr == null)
                {
                    cueParentOk = cueTr.parent == cueOwner;
                    TextMesh tm = cueTr.GetComponent<TextMesh>();
                    cueHasTextMesh = tm != null;
                    if (tm != null)
                    {
                        cueTextStr = tm.text;
                        cueFontName = tm.font != null ? tm.font.name : null;
                    }
                    Transform bubbleTr = cueTr.Find("BanterBubble");
                    if (bubbleTr != null)
                    {
                        Renderer br = bubbleTr.GetComponent<Renderer>();
                        cueHasBubble = br != null;
                        cueBubbleMat = br != null && br.sharedMaterial != null ? br.sharedMaterial.name : null;
                    }
                }
            }
            await Task.Delay(20);
        }
        Check("F3.2 visible speech cue appears on both speakers during glance (VisibleCueCount == 2)", sawGlance && sawCue && maxCues >= 2);
        Diag("F3.3 cuePosCaptured=" + cuePosCaptured + " drift=" + maxCueDrift.ToString("F4")
            + " text=\"" + cueTextStr + "\" font=" + cueFontName
            + " hasTextMesh=" + cueHasTextMesh + " bubble=" + cueHasBubble + " bubbleMat=" + cueBubbleMat
            + " parentOk=" + cueParentOk + " maxCues=" + maxCues + " speakers=" + speakerNames);
        Check("F3.3 cue is world-space TextMesh + bubble quad parented to speaker, sways subtly (code-only) "
                + "[text=\"" + cueTextStr + "\" font=" + cueFontName + " bubble=" + (cueHasBubble ? cueBubbleMat : "no")
                + " drift=" + maxCueDrift.ToString("F4") + "]",
            cuePosCaptured && maxCueDrift > 0.005f
            && cueHasTextMesh && !string.IsNullOrEmpty(cueTextStr) && cueFontName != null
            && cueHasBubble && cueBubbleMat != null
            && cueParentOk);

        string banterSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyIdleBanterController.cs");
        bool usesAnimator = banterSrc.Split('\n').Any(l => { var t = l.Trim(); return !t.StartsWith("//") && System.Text.RegularExpressions.Regex.IsMatch(t, @"\bAnimator\b"); });
        Check("F3.4 banter + cue are code-only (no Animator usage)", !usesAnimator);

        // cue clears immediately on grenade abort. Force a glance first: the scan above can end in
        // the cooldown gap between two glances, and an already-hidden cue proves nothing.
        forceGlance();
        float tWaitCue = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tWaitCue < 2f && banter.VisibleCueCount == 0) await Task.Delay(20);
        bool cueBeforeGrenade = banter.VisibleCueCount > 0;
        var mSafe = banter.GetType().GetMethod("IsIdleSafe", BindingFlags.Instance | BindingFlags.NonPublic);
        Diag("F3.5 preGrenade cueBefore=" + cueBeforeGrenade + " pairs=" + banter.ActivePairCount
            + " glancing=" + banter.GlancingCount + " aActive=" + a.isActiveAndEnabled
            + " bActive=" + b.isActiveAndEnabled + " aDist=" + a.Sensor.DistanceToPlayer.ToString("F2")
            + " aTarget=" + (a.Sensor.CurrentTarget != null ? a.Sensor.CurrentTarget.name : "null")
            + " bTarget=" + (b.Sensor.CurrentTarget != null ? b.Sensor.CurrentTarget.name : "null")
            + " aGren=" + a.Sensor.HasGrenadeThreat + " bGren=" + b.Sensor.HasGrenadeThreat
            + " safeA=" + (mSafe != null ? mSafe.Invoke(banter, new object[] { a }).ToString() : "n/a")
            + " safeB=" + (mSafe != null ? mSafe.Invoke(banter, new object[] { b }).ToString() : "n/a")
            + " abDist=" + Vector3.Distance(a.transform.position, b.transform.position).ToString("F2")
            + " aBusy=" + a.RescueBusy + " bBusy=" + b.RescueBusy
            + " aTick=" + (a.RescueTick != null) + " bTick=" + (b.RescueTick != null)
            + " aState=" + a.CurrentState + " bState=" + b.CurrentState);
        var g2 = new GameObject("TestGrenade3");
        g2.transform.position = a.transform.position + Vector3.up * 0.5f;
        var gcol2 = g2.AddComponent<SphereCollider>(); gcol2.radius = 0.4f;
        await Task.Delay(200);
        Diag("F3.5 postGrenade pairs=" + banter.ActivePairCount + " cues=" + banter.VisibleCueCount
            + " aGren=" + a.Sensor.HasGrenadeThreat + " bGren=" + b.Sensor.HasGrenadeThreat
            + " aActive=" + a.isActiveAndEnabled + " bActive=" + b.isActiveAndEnabled);
        Check("F3.5 grenade aborts banter and clears cue immediately (cueBefore=" + cueBeforeGrenade
                + " pairs=" + banter.ActivePairCount + " cues=" + banter.VisibleCueCount + ")",
            cueBeforeGrenade && banter.ActivePairCount == 0 && banter.VisibleCueCount == 0
            && !a.GetComponentsInChildren<Transform>(true).Any(t => t.name == "BanterCue" && t.gameObject.activeInHierarchy));
        UnityEngine.Object.Destroy(g2);
        await Task.Delay(250); // let the sensor drop the stale grenade threat before re-pairing

        // cue clears when player enters abortRadius (15m)
        foreach (var e in new[] { a, b })
        {
            e.RescueBusy = false; e.RescueTick = null;
            var ag = e.GetComponent<NavMeshAgent>();
            if (ag != null && ag.isOnNavMesh) { ag.isStopped = true; ag.ResetPath(); }
            SetF(e, "enableRandomPatrol", false);
            SetF(e, "lockStateFromInspector", true);
            SetF(e, "state", EnemyState.Idle);
        }
        a.transform.rotation = Quaternion.identity;
        b.transform.rotation = Quaternion.Euler(0, 180, 0);
        // Same sampled placement as F3.1: a bare agB.Warp(a.pos + right*3) silently fails when the
        // offset lands off-mesh, so no idle pair ever formed and cueUp read false (setup
        // precondition, not a banter regression). The player also has to stay far away until the
        // cue is up - PlacePlayerNear below is what aborts it.
        PlacePlayerNear(new Vector3(a.transform.position.x + 60f, a.transform.position.y, a.transform.position.z));
        float abDist36 = Vector3.Distance(a.transform.position, b.transform.position);
        for (int i = 0; i < 24 && agB != null && agB.enabled; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
            NavMeshHit nhB36;
            if (!NavMesh.SamplePosition(a.transform.position + dir * 3f, out nhB36, 2f, NavMesh.AllAreas)) continue;
            if (!agB.Warp(nhB36.position)) continue;
            abDist36 = Vector3.Distance(a.transform.position, b.transform.position);
            if (abDist36 >= 2f && abDist36 <= 4f) break;
        }
        Diag("F3.6 placement: abDist=" + abDist36.ToString("F2")
            + " aOnNav=" + (a.GetComponent<NavMeshAgent>() != null && a.GetComponent<NavMeshAgent>().isOnNavMesh)
            + " bOnNav=" + (agB != null && agB.isOnNavMesh));
        SetF(banter, "minCooldown", 0.1f); SetF(banter, "maxCooldown", 0.1f);
        SetF(banter, "minGlanceDuration", 1.5f); SetF(banter, "maxGlanceDuration", 1.5f);
        SetF(banter, "nextPairScanTime", 0f);
        var mSafe36 = banter.GetType().GetMethod("IsIdleSafe", BindingFlags.Instance | BindingFlags.NonPublic);
        var agA36 = a.GetComponent<NavMeshAgent>();
        Diag("F3.6 preWait: pairs=" + banter.ActivePairCount + " cues=" + banter.VisibleCueCount
            + " safeA=" + (mSafe36 != null ? mSafe36.Invoke(banter, new object[] { a }).ToString() : "n/a")
            + " safeB=" + (mSafe36 != null ? mSafe36.Invoke(banter, new object[] { b }).ToString() : "n/a")
            + " aGren=" + a.Sensor.HasGrenadeThreat + " bGren=" + b.Sensor.HasGrenadeThreat
            + " aLos=" + a.Sensor.HasLineOfSight + " bLos=" + b.Sensor.HasLineOfSight
            + " aTarget=" + (a.Sensor.CurrentTarget != null ? a.Sensor.CurrentTarget.name : "null")
            + " bTarget=" + (b.Sensor.CurrentTarget != null ? b.Sensor.CurrentTarget.name : "null")
            + " aDist=" + a.Sensor.DistanceToPlayer.ToString("F2") + " bDist=" + b.Sensor.DistanceToPlayer.ToString("F2")
            + " aState=" + a.CurrentState + " bState=" + b.CurrentState
            + " aBusy=" + a.RescueBusy + " bBusy=" + b.RescueBusy
            + " aActive=" + a.isActiveAndEnabled + " bActive=" + b.isActiveAndEnabled
            + " aVel=" + (agA36 != null ? agA36.velocity.magnitude.ToString("F2") : "n/a")
            + " bVel=" + (agB != null ? agB.velocity.magnitude.ToString("F2") : "n/a")
            + " aStop=" + (agA36 != null && agA36.isStopped)
            + " bStop=" + (agB != null && agB.isStopped)
            + " scanAt=" + ((float)GetF(banter, "nextPairScanTime") - Time.time).ToString("F2")
            + " banterEnabled=" + banter.enabled + " banterActive=" + banter.gameObject.activeInHierarchy);
        float tPair = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tPair < 3f && banter.ActivePairCount < 1) await Task.Delay(50);
        Diag("F3.6 postWait: pairs=" + banter.ActivePairCount + " cues=" + banter.VisibleCueCount
            + " safeA=" + (mSafe36 != null ? mSafe36.Invoke(banter, new object[] { a }).ToString() : "n/a")
            + " safeB=" + (mSafe36 != null ? mSafe36.Invoke(banter, new object[] { b }).ToString() : "n/a")
            + " aGren=" + a.Sensor.HasGrenadeThreat + " bGren=" + b.Sensor.HasGrenadeThreat
            + " aDist=" + a.Sensor.DistanceToPlayer.ToString("F2") + " bDist=" + b.Sensor.DistanceToPlayer.ToString("F2")
            + " aState=" + a.CurrentState + " bState=" + b.CurrentState
            + " abDist=" + Vector3.Distance(a.transform.position, b.transform.position).ToString("F2"));
        forceGlance();
        float tCue = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tCue < 2f && banter.VisibleCueCount == 0) await Task.Delay(20);
        bool cueUp = banter.VisibleCueCount > 0;
        PlacePlayerNear(a.transform.position + Vector3.right * 8f);
        await Task.Delay(400);
        Check("F3.6 player within 15m aborts banter and clears cue immediately (cueUp=" + cueUp
                + " pairs=" + banter.ActivePairCount + " cues=" + banter.VisibleCueCount + ")",
            cueUp && banter.ActivePairCount == 0 && banter.VisibleCueCount == 0
            && !a.GetComponentsInChildren<Transform>(true).Any(t => t.name == "BanterCue" && t.gameObject.activeInHierarchy));

        // -----------------------------------------------------------------------------------
        // FIX 1.16-1.18: 50/50 roll per cycle (no failStreak / no escalating odds).
        // The production odds are 0.5; the harness pins banterRollChance to 0 and 1 to prove the
        // roll really gates the cue and that a skip simply waits for the next cycle.
        // -----------------------------------------------------------------------------------
        PlacePlayerNear(new Vector3(a.transform.position.x + 60f, a.transform.position.y, a.transform.position.z));
        await Task.Delay(300);
        clearBanterPairs();
        float origChance = (float)GetF(banter, "banterRollChance");
        SetF(banter, "minCooldown", 0.05f); SetF(banter, "maxCooldown", 0.05f);
        SetF(banter, "minGlanceInterval", 0.05f); SetF(banter, "maxGlanceInterval", 0.05f);
        SetF(banter, "minGlanceDuration", 0.4f); SetF(banter, "maxGlanceDuration", 0.4f);
        SetF(banter, "nextPairScanTime", 0f);

        SetF(banter, "banterRollChance", 0f);
        float tRoll = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tRoll < 3f && banter.ActivePairCount < 1) await Task.Delay(30);
        int rolls0 = EnemyIdleBanterController.TotalBanterRolls;
        int skips0 = EnemyIdleBanterController.TotalBanterSkips;
        int trig0 = EnemyIdleBanterController.TotalBanterTriggers;
        await Task.Delay(700);
        int dRolls = EnemyIdleBanterController.TotalBanterRolls - rolls0;
        int dSkips = EnemyIdleBanterController.TotalBanterSkips - skips0;
        int dTrig = EnemyIdleBanterController.TotalBanterTriggers - trig0;
        Check("F1.16 roll chance 0 -> every cycle rolls and skips, no cue and no trigger "
                + "[rolls+" + dRolls + " skips+" + dSkips + " triggers+" + dTrig
                + " cues=" + banter.VisibleCueCount + " glancing=" + banter.GlancingCount + "]",
            dRolls >= 2 && dSkips == dRolls && dTrig == 0
            && banter.VisibleCueCount == 0 && banter.GlancingCount == 0);

        SetF(banter, "banterRollChance", 1f);
        rolls0 = EnemyIdleBanterController.TotalBanterRolls;
        skips0 = EnemyIdleBanterController.TotalBanterSkips;
        trig0 = EnemyIdleBanterController.TotalBanterTriggers;
        await Task.Delay(700);
        dRolls = EnemyIdleBanterController.TotalBanterRolls - rolls0;
        dSkips = EnemyIdleBanterController.TotalBanterSkips - skips0;
        dTrig = EnemyIdleBanterController.TotalBanterTriggers - trig0;
        Check("F1.17 roll chance 1 -> every cycle triggers, zero skips [rolls+" + dRolls
                + " triggers+" + dTrig + " skips+" + dSkips + "]",
            dRolls >= 1 && dSkips == 0 && dTrig == dRolls);

        SetF(banter, "banterRollChance", origChance);
        // Comments in the source mention the rejected design ("no failStreak"), so strip them
        // before auditing the code for escalation logic.
        string banterCode = string.Join("\n", banterSrc.Split('\n').Select(l =>
        {
            int cut = l.IndexOf("//", StringComparison.Ordinal);
            return cut >= 0 ? l.Substring(0, cut) : l;
        }));
        bool noFailStreak = !banterCode.Contains("failStreak") && !banterCode.Contains("failCount")
            && !banterCode.Contains("pityTimer");
        Check("F1.18 production roll chance is 0.5 and there is no failStreak/escalation "
                + "[const=" + EnemyIdleBanterController.DefaultBanterRollChance.ToString("F2")
                + " live=" + origChance.ToString("F2") + " noFailStreak=" + noFailStreak + "]",
            Mathf.Approximately(EnemyIdleBanterController.DefaultBanterRollChance, 0.5f)
            && Mathf.Approximately(origChance, 0.5f) && noFailStreak
            && banterSrc.Contains("Random.value >= Mathf.Clamp01(banterRollChance)"));

        SetF(a, "lockStateFromInspector", origLockA);
        SetF(b, "lockStateFromInspector", origLockB);

        player.transform.position = savedPlayerPos;
        SetF(banter, "minCooldown", origMinCd); SetF(banter, "maxCooldown", origMaxCd);
        SetF(banter, "minGlanceDuration", origMinGl); SetF(banter, "maxGlanceDuration", origMaxGl);
        SetF(banter, "minGlanceInterval", origMinInt); SetF(banter, "maxGlanceInterval", origMaxInt);
        SetF(a, "enableRandomPatrol", true); SetF(b, "enableRandomPatrol", true);
        medic.enabled = medicWasEnabled;
        victim.enabled = true;
    }

    // =====================================================================================
    // UPGRADE 2.17-2.22: Safe Drag & Anchor (snap guard / off-mesh release / cooldown prune)
    // The coordinator is kept disabled and driven through its own private entry points so
    // every assertion is deterministic (no background Update interleaving).
    // =====================================================================================
    if (rescue != null) rescue.enabled = false;
    medic.enabled = false;
    if (medicCtrl.enabled) medicCtrl.enabled = false;
    var medic2Ctrl = medic2.GetComponent<EnemyMedicController>();
    if (medic2Ctrl != null && medic2Ctrl.enabled) medic2Ctrl.enabled = false;

    Action<object, string[]> ClearFields = (obj, names) =>
    {
        foreach (var fld in names)
        {
            var f = obj.GetType().GetField(fld, BindingFlags.Instance | BindingFlags.NonPublic);
            object col = f != null ? f.GetValue(obj) : null;
            if (col == null) continue;
            var clr = col.GetType().GetMethod("Clear", Type.EmptyTypes);
            if (clr != null) clr.Invoke(col, null);
        }
    };
    Action ClearRescueState = () => ClearFields(rescue, new[] { "pairs", "pairByVictim", "pairByRescuer", "pairBlockedUntil",
        "guardedVictims", "runnerCalls", "runnerByVictim", "runnerByRunner", "runnerBlockedUntil",
        "runnerUnreachableUntil" });
    Func<string, object> FirstItem = fldName =>
    {
        var f = rescue.GetType().GetField(fldName, BindingFlags.Instance | BindingFlags.NonPublic);
        object list = f != null ? f.GetValue(rescue) : null;
        if (list == null) return null;
        var cntProp = list.GetType().GetProperty("Count");
        int n = cntProp != null ? (int)cntProp.GetValue(list) : 0;
        if (n == 0) return null;
        return list.GetType().GetProperty("Item").GetValue(list, new object[] { 0 });
    };
    Func<string, System.Collections.IDictionary> GetDict = fld =>
        rescue.GetType().GetField(fld, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rescue) as System.Collections.IDictionary;
    Func<object, string, object> PhaseOf = (pairObj, name) =>
    {
        var f = pairObj.GetType().GetField("phase", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return Enum.Parse(f.FieldType, name);
    };
    Action ResetMedicCooldowns = () =>
    {
        if (medicCtrl == null) return;
        var f = medicCtrl.GetType().GetField("reacquireBlockedUntil", BindingFlags.Instance | BindingFlags.NonPublic);
        object d = f != null ? f.GetValue(medicCtrl) : null;
        if (d != null)
        {
            var clr = d.GetType().GetMethod("Clear", Type.EmptyTypes);
            if (clr != null) clr.Invoke(d, null);
        }
        SetF(medicCtrl, "switchBlockedUntil", 0f);
        SetF(medicCtrl, "lastVictim", null);
        EnemyMedicController.ClearCallRejects();
    };

    var mCreatePair = rescue.GetType().GetMethod("CreatePair", BindingFlags.Instance | BindingFlags.NonPublic);
    var mMaintainPairs = rescue.GetType().GetMethod("MaintainPairs", BindingFlags.Instance | BindingFlags.NonPublic);
    var mPrune = rescue.GetType().GetMethod("PruneCooldownTables", BindingFlags.Instance | BindingFlags.NonPublic);
    var mRelease = rescue.GetType().GetMethod("ReleaseVictim", BindingFlags.Instance | BindingFlags.NonPublic);
    var mComplete = rescue.GetType().GetMethod("CompleteDrag", BindingFlags.Instance | BindingFlags.NonPublic);
    var mCreateRunner = rescue.GetType().GetMethod("CreateRunnerCall", BindingFlags.Instance | BindingFlags.NonPublic);
    var mScanRunners = rescue.GetType().GetMethod("ScanForRunners", BindingFlags.Instance | BindingFlags.NonPublic);
    var mPickMedic = rescue.GetType().GetMethod("PickMedicFor", BindingFlags.Instance | BindingFlags.NonPublic);

    vStatus.KhoiPhucGayChan();
    SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
    vStatus.ApDungGayChan();
    if (!victim.enabled && !victim.IsDead) victim.enabled = true;
    if (!rescuer.enabled && !rescuer.IsDead) rescuer.enabled = true;
    foreach (var e in allScene) { if (e == null) continue; e.RescueBusy = false; e.RescueTick = null; }
    EnemyCoverController.ReleaseReservation(victim);
    NavMeshHit nhV0;
    if (vAgent != null && vAgent.isOnNavMesh
        && NavMesh.SamplePosition(rescuer.transform.position + rescuer.transform.right * 1.5f, out nhV0, 3f, NavMesh.AllAreas))
        vAgent.Warp(nhV0.position);
    await Task.Delay(200);

    // --- F2.17: a body that has genuinely been lost (teleported far away) aborts the drag,
    // releases the body and arms the pair cooldown. The threshold is the lost-body distance, not
    // the old snap threshold: small gaps are self-healed by the trail carry.
    ClearRescueState();
    mCreatePair.Invoke(rescue, new object[] { rescuer, victim });
    object p17 = FirstItem("pairs");
    bool made17 = p17 != null && rescue.PairCount == 1;
    if (p17 != null)
    {
        SetF(p17, "phase", PhaseOf(p17, "Dragging"));
        SetF(p17, "dragStartTime", Time.time);
        victim.transform.position = rescuer.transform.position + new Vector3(40f, 0f, 0f);
    }
    mMaintainPairs.Invoke(rescue, new object[] { Time.time });
    var pb17 = GetDict("pairBlockedUntil");
    bool blocked17 = pb17 != null && pb17.Contains(victim);
    float blockedUntil17 = blocked17 ? (float)pb17[victim] : 0f;
    Check("F2.17 lost body (gap > dragLostBodyDistance) aborts the drag, releases the body and arms the pair cooldown [gap=40 pairs="
            + rescue.PairCount + " busy=" + victim.RescueBusy
            + " tick=" + (victim.RescueTick != null) + " blocked=" + blocked17
            + " blockedFor=" + (blockedUntil17 - Time.time).ToString("F1") + "s]",
        made17 && rescue.PairCount == 0
        && !victim.RescueBusy && victim.RescueTick == null && blocked17 && blockedUntil17 > Time.time);

    // --- F2.18: expired pairBlockedUntil entries are pruned (no unbounded dictionary growth).
    // Read the table BEFORE ClearRescueState() wipes it: the entry was armed by F2.17's abort.
    int pbCountBefore = pb17 != null ? pb17.Count : 0;
    mPrune.Invoke(rescue, new object[] { Time.time + 100f });
    var pb18 = GetDict("pairBlockedUntil");
    int pbCountAfter = pb18 != null ? pb18.Count : 0;
    Check("F2.18 pairBlockedUntil entries are pruned once expired [before=" + pbCountBefore + " after=" + pbCountAfter + "]",
        blocked17 && pbCountBefore >= 1 && pbCountAfter == 0);

    // --- F2.17b: a body trailing a few metres behind (normal carry lag) must NOT abort the drag.
    ClearRescueState();
    mCreatePair.Invoke(rescue, new object[] { rescuer, victim });
    object p17b = FirstItem("pairs");
    bool made17b = p17b != null && rescue.PairCount == 1;
    if (p17b != null)
    {
        SetF(p17b, "phase", PhaseOf(p17b, "Dragging"));
        SetF(p17b, "dragStartTime", Time.time);
        victim.transform.position = rescuer.transform.position + new Vector3(8f, 0f, 0f);
    }
    int resync17b = rescue.TotalCarryResyncs;
    mMaintainPairs.Invoke(rescue, new object[] { Time.time });
    Check("F2.17b trailing body within lost-body distance keeps the drag alive (no abort) [pairs="
            + rescue.PairCount + " resyncs+" + (rescue.TotalCarryResyncs - resync17b) + "]",
        made17b && rescue.PairCount == 1 && rescue.TotalCarryResyncs == resync17b);
    ClearRescueState();

    // --- F2.19: releasing a body that ended up far off the NavMesh warps it back to the rescuer
    ClearRescueState();
    mCreatePair.Invoke(rescue, new object[] { rescuer, victim });
    object p19 = FirstItem("pairs");
    int off0 = rescue.TotalOffMeshReleases;
    if (p19 != null) victim.transform.position = rescuer.transform.position + new Vector3(5000f, 500f, 5000f);
    mRelease.Invoke(rescue, new object[] { p19 });
    bool onMesh19 = vAgent != null && vAgent.isOnNavMesh;
    float dist19 = Vector3.Distance(victim.transform.position, rescuer.transform.position);
    Check("F2.19 ReleaseVictim warps an off-mesh body back onto the rescuer's mesh [onNavMesh=" + onMesh19
            + " distToRescuer=" + dist19.ToString("F2") + " offMeshReleases+" + (rescue.TotalOffMeshReleases - off0) + "]",
        p19 != null && onMesh19 && dist19 < 4f && rescue.TotalOffMeshReleases == off0);

    // --- F2.20: when no fallback exists the off-mesh release is counted (last-resort branch)
    ClearRescueState();
    mCreatePair.Invoke(rescue, new object[] { rescuer, victim });
    object p20 = FirstItem("pairs");
    int off1 = rescue.TotalOffMeshReleases;
    if (p20 != null)
    {
        SetF(p20, "rescuer", null);
        SetF(p20, "rescuerMover", null);
        victim.transform.position = rescuer.transform.position + new Vector3(5000f, 500f, 5000f);
    }
    mRelease.Invoke(rescue, new object[] { p20 });
    bool counted20 = rescue.TotalOffMeshReleases == off1 + 1;
    NavMeshHit nhFix20;
    if (vAgent != null && NavMesh.SamplePosition(rescuer.transform.position, out nhFix20, 4f, NavMesh.AllAreas))
        vAgent.Warp(nhFix20.position);
    Check("F2.20 ReleaseVictim counts the off-mesh release when no fallback position exists [offMeshReleases+"
            + (rescue.TotalOffMeshReleases - off1) + " onNavMesh=" + vAgent.isOnNavMesh + "]",
        p20 != null && counted20);

    // --- F2.21: at release the body is anchored on the pocket (it is actually dropped in cover),
    // even when it was trailing behind the rescuer while the rescuer walked there.
    ClearRescueState();
    mCreatePair.Invoke(rescue, new object[] { rescuer, victim });
    object p21 = FirstItem("pairs");
    Vector3 pocket21 = rescuer.transform.position + new Vector3(6f, 0f, 0f);
    NavMeshHit nhPocket21;
    bool pocketOnMesh21 = NavMesh.SamplePosition(pocket21, out nhPocket21, 6f, NavMesh.AllAreas);
    if (pocketOnMesh21) pocket21 = nhPocket21.position;
    if (p21 != null)
    {
        SetF(p21, "phase", PhaseOf(p21, "Dragging"));
        SetF(p21, "hasCoverPoint", true);
        SetF(p21, "coverPoint", pocket21);
        victim.transform.position = rescuer.transform.position;
    }
    mComplete.Invoke(rescue, new object[] { p21, false });
    float pocketGap21 = Vector3.Distance(victim.transform.position, pocket21);
    Check("F2.21 CompleteDrag anchors the trailing body on the pocket point [pocketOnMesh=" + pocketOnMesh21
            + " gap=" + pocketGap21.ToString("F2") + " pairs=" + rescue.PairCount + " busy=" + victim.RescueBusy + "]",
        p21 != null && pocketOnMesh21 && rescue.PairCount == 0 && !victim.RescueBusy && pocketGap21 < 0.6f);

    // --- F2.22: a cover point that left the NavMesh falls back to the body's own (carried, on-mesh)
    // position instead of stranding the victim off-mesh, and the pair still completes.
    ClearRescueState();
    mCreatePair.Invoke(rescue, new object[] { rescuer, victim });
    object p22 = FirstItem("pairs");
    Vector3 offCover = rescuer.transform.position + new Vector3(5000f, 500f, 5000f);
    if (p22 != null)
    {
        SetF(p22, "phase", PhaseOf(p22, "Dragging"));
        SetF(p22, "hasCoverPoint", true);
        SetF(p22, "coverPoint", offCover);
        SetF(p22, "hasLastSafePosition", true);
        SetF(p22, "lastSafePosition", rescuer.transform.position);
        victim.transform.position = rescuer.transform.position;
    }
    mComplete.Invoke(rescue, new object[] { p22, false });
    Check("F2.22 CompleteDrag falls back to the on-mesh body position when the cover point left the NavMesh [pairs="
            + rescue.PairCount + " onNavMesh=" + (vAgent != null && vAgent.isOnNavMesh)
            + " busy=" + victim.RescueBusy + "]",
        p22 != null && rescue.PairCount == 0 && !victim.RescueBusy
        && vAgent != null && vAgent.isOnNavMesh);

    // =====================================================================================
    // UPGRADE 3.7-3.12: Split Roles (1 Dragger + 1 Runner per call, Runner TTL, abort rules)
    // =====================================================================================
    ClearRescueState();
    foreach (var e in allScene) { if (e == null) continue; e.RescueBusy = false; e.RescueTick = null; }
    vStatus.KhoiPhucGayChan();
    SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
    vStatus.ApDungGayChan();
    if (!victim.enabled && !victim.IsDead) victim.enabled = true;
    if (!rescuer.enabled && !rescuer.IsDead) rescuer.enabled = true;
    // Medics stay Idle but never auto-acquire: the controller is active, the medic EnemyAI is frozen.
    if (!medicCtrl.enabled) medicCtrl.enabled = true;
    if (medic2Ctrl != null && !medic2Ctrl.enabled) medic2Ctrl.enabled = true;
    ResetMedicCooldowns();

    Action<Vector3> PlacePlayerAt = spot =>
    {
        RaycastHit fh;
        float floorY = spot.y;
        if (Physics.Raycast(spot + Vector3.up * 2f, Vector3.down, out fh, 6f, ~0, QueryTriggerInteraction.Ignore)) floorY = fh.point.y;
        player.transform.position = new Vector3(spot.x, floorY + pcc.height * 0.5f + 0.05f, spot.z);
    };
    Func<Vector3, float, Vector3> FindOpenSpot = (origin, dist) =>
    {
        Vector3 best = origin;
        float bestMin = -1f;
        for (int i = 0; i < 36; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, i * 10f, 0f) * Vector3.forward;
            NavMeshHit nh;
            if (!NavMesh.SamplePosition(origin + dir * dist, out nh, 8f, NavMesh.AllAreas)) continue;
            float minD = float.MaxValue;
            foreach (var e in allScene)
            {
                if (e == null || e == victim || !e.enabled || e.IsDead) continue;
                float d = Vector3.Distance(e.transform.position, nh.position);
                if (d < minD) minD = d;
            }
            if (minD > bestMin) { bestMin = minD; best = nh.position; }
        }
        return best;
    };
    Func<NavMeshAgent, Vector3, float, bool> WarpFarFrom = (ag, from, dist) =>
    {
        if (ag == null || !ag.isOnNavMesh) return false;
        for (int i = 0; i < 24; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
            NavMeshHit nh;
            if (NavMesh.SamplePosition(from + dir * dist, out nh, 10f, NavMesh.AllAreas))
            {
                return ag.Warp(nh.position);
            }
        }
        return false;
    };
    // Same idea but usable when the agent is currently OFF the NavMesh (a previous AbortClimb /
    // drag warp can leave it there). NavMeshAgent.Warp re-places an off-mesh agent, so the only
    // requirement is a navmesh hit near the requested radius.
    Func<NavMeshAgent, Vector3, float, bool> WarpToRadius = (ag, center, radius) =>
    {
        if (ag == null || !ag.enabled) return false;
        for (int i = 0; i < 24; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
            NavMeshHit nh;
            if (NavMesh.SamplePosition(center + dir * radius, out nh, Mathf.Max(3f, radius * 0.5f), NavMesh.AllAreas))
            {
                return ag.Warp(nh.position);
            }
        }
        return false;
    };
    // Player far away so the Runner is not aborted by the 15m player rule.
    PlacePlayerAt(victim.transform.position + Vector3.right * 80f);
    // Victim in the open, ~15m from every enabled unit, so the Dragger has to walk (pair survives).
    Vector3 openSpot = FindOpenSpot(victim.transform.position, 15f);
    NavMeshHit nhOpen;
    if (vAgent != null && vAgent.isOnNavMesh && NavMesh.SamplePosition(openSpot, out nhOpen, 6f, NavMesh.AllAreas))
        vAgent.Warp(nhOpen.position);
    // Medics far away so the Runner cannot finish the call inside the observation window.
    bool warpedM1 = WarpFarFrom(mAgent, victim.transform.position, 28f);
    bool warpedM2 = medic2Ctrl != null && WarpFarFrom(medic2.GetComponent<NavMeshAgent>(), victim.transform.position, 30f);
    await Task.Delay(250);
    Diag("F3.7 setup: victimPos=" + victim.transform.position.ToString("F1") + " medicWarp=" + warpedM1 + "/" + warpedM2
        + " medicDist=" + Vector3.Distance(medic.transform.position, victim.transform.position).ToString("F1")
        + " playerDist=" + Vector3.Distance(player.transform.position, victim.transform.position).ToString("F1"));

    // --- F3.7: the real scan produces exactly one Dragger and one Runner for the call
    SetF(rescue, "nextPairScanTime", 0f);
    rescue.enabled = true;
    float t37 = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - t37 < 4f && !(rescue.PairCount >= 1 && rescue.ActiveRunnerCount >= 1)) await Task.Delay(25);
    object rp37 = FirstItem("pairs");
    object rc37 = FirstItem("runnerCalls");
    EnemyAI dragger37 = rp37 != null ? (EnemyAI)GetF(rp37, "rescuer") : null;
    EnemyAI runner37 = rc37 != null ? (EnemyAI)GetF(rc37, "runner") : null;
    EnemyAI runnerVictim37 = rc37 != null ? (EnemyAI)GetF(rc37, "victim") : null;
    Check("F3.7 split roles: one call gets exactly 1 Dragger + 1 Runner [dragger="
            + (dragger37 != null ? dragger37.name : "null") + " runner=" + (runner37 != null ? runner37.name : "null")
            + " runnerVictim=" + (runnerVictim37 != null ? runnerVictim37.name : "null")
            + " pairs=" + rescue.PairCount + " runners=" + rescue.ActiveRunnerCount + "]",
        rescue.PairCount >= 1 && rescue.ActiveRunnerCount == 1
        && runnerVictim37 == victim && dragger37 != null && runner37 != null && dragger37 != runner37);

    // --- F3.8/F3.9: deterministic Runner TTL release (pair + call created through the coordinator)
    ClearRescueState();
    foreach (var e in allScene) { if (e == null) continue; e.RescueBusy = false; e.RescueTick = null; }
    vStatus.KhoiPhucGayChan(); vStatus.ApDungGayChan();
    EnemyAI runnerAI = allScene.Where(e => e != null && e != victim && e != rescuer && e.enabled && !e.IsDead
            && !e.IsMedic && !e.IsCrippled && e.TacticalTick == null)
        .OrderBy(e => Vector3.Distance(e.transform.position, victim.transform.position)).FirstOrDefault();
    if (runnerAI == null) runnerAI = rescuer;
    WarpFarFrom(rAgent, victim.transform.position, 30f);
    mCreatePair.Invoke(rescue, new object[] { rescuer, victim });
    mCreateRunner.Invoke(rescue, new object[] { runnerAI, victim });
    object rc38 = FirstItem("runnerCalls");
    object rp38 = FirstItem("pairs");
    bool both38 = rc38 != null && rp38 != null;
    int ttl0 = rescue.TotalRunnerTtlReleases;
    int pab0 = rescue.TotalRunnerPlayerAborts;
    int gren0 = rescue.TotalGrenadeAborts;
    if (rc38 != null) SetF(rc38, "expireTime", Time.time + 0.35f);
    float t38 = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - t38 < 3f && rescue.TotalRunnerTtlReleases == ttl0) await Task.Delay(40);
    var rbDict = GetDict("runnerBlockedUntil");
    var pbDict = GetDict("pairBlockedUntil");
    bool rbHas = rbDict != null && rbDict.Contains(victim);
    bool pbHas = pbDict != null && pbDict.Contains(victim);
    bool pairAlive38 = rescue.PairCount >= 1;
    Check("F3.8 Runner TTL release ends the Runner role only (Dragger pair survives, call not aborted) [ttl+"
            + (rescue.TotalRunnerTtlReleases - ttl0) + " runners=" + rescue.ActiveRunnerCount
            + " pairs=" + rescue.PairCount + " runnerBlocked=" + rbHas + " pairBlocked=" + pbHas
            + " runnerTick=" + (runnerAI.RescueTick != null) + " runnerBusy=" + runnerAI.RescueBusy + "]",
        both38 && rescue.TotalRunnerTtlReleases == ttl0 + 1 && rescue.ActiveRunnerCount == 0
        && rescue.TotalRunnerPlayerAborts == pab0 && rescue.TotalGrenadeAborts == gren0
        && rbHas && !pbHas && pairAlive38 && runnerAI.RescueTick == null && !runnerAI.RescueBusy);

    float retryWindow = rbHas ? (float)rbDict[victim] - Time.time : -1f;
    int calls0 = rescue.TotalRunnerCalls;
    mScanRunners.Invoke(rescue, null);
    bool skippedWhileBlocked = rescue.TotalRunnerCalls == calls0;
    float retryCfg = (float)GetF(rescue, "runnerRetryCooldown");
    Check("F3.9 Runner retry cooldown 4s arms the victim and blocks an immediate re-call [window="
            + retryWindow.ToString("F2") + "s cfg=" + retryCfg.ToString("F1")
            + " newCalls+" + (rescue.TotalRunnerCalls - calls0) + "]",
        Mathf.Approximately(retryCfg, 4f) && rbHas && retryWindow > 3.0f && retryWindow <= 4.2f && skippedWhileBlocked);

    // --- F3.10: a grenade releases the Runner role immediately
    ClearFields(rescue, new[] { "runnerBlockedUntil" });
    foreach (var e in allScene) { if (e == null) continue; e.RescueBusy = false; e.RescueTick = null; }
    vStatus.KhoiPhucGayChan(); vStatus.ApDungGayChan();
    mCreateRunner.Invoke(rescue, new object[] { runnerAI, victim });
    bool made310 = rescue.ActiveRunnerCount == 1;
    int pab310 = rescue.TotalRunnerPlayerAborts;
    var g310 = new GameObject("TestGrenadeRunner");
    g310.transform.position = runnerAI.transform.position + Vector3.up * 0.5f;
    var g310c = g310.AddComponent<SphereCollider>(); g310c.radius = 0.4f;
    await Task.Delay(400);
    bool released310 = rescue.ActiveRunnerCount == 0;
    UnityEngine.Object.Destroy(g310);
    await Task.Delay(200);
    Check("F3.10 grenade releases the Runner role immediately (player-abort counter untouched) [made=" + made310
            + " runners=" + rescue.ActiveRunnerCount + " playerAborts+" + (rescue.TotalRunnerPlayerAborts - pab310) + "]",
        made310 && released310 && rescue.TotalRunnerPlayerAborts == pab310);

    // --- F3.11: Player within 15m releases the Runner role
    ClearFields(rescue, new[] { "runnerBlockedUntil" });
    foreach (var e in allScene) { if (e == null) continue; e.RescueBusy = false; e.RescueTick = null; }
    vStatus.KhoiPhucGayChan(); vStatus.ApDungGayChan();
    var logs311 = new List<string>();
    Application.LogCallback cb311 = (msg, stack, type) =>
    {
        if (msg != null && msg.StartsWith("[Rescue]")) logs311.Add(msg);
    };
    Application.logMessageReceived += cb311;
    SetF(rescue, "logRescueEvents", true);
    int ttl311 = rescue.TotalRunnerTtlReleases;
    mCreateRunner.Invoke(rescue, new object[] { runnerAI, victim });
    bool made311 = rescue.ActiveRunnerCount == 1;
    int pab311 = rescue.TotalRunnerPlayerAborts;
    PlacePlayerAt(victim.transform.position + Vector3.right * 6f);
    float t311 = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - t311 < 2f && rescue.TotalRunnerPlayerAborts == pab311) await Task.Delay(40);
    Application.logMessageReceived -= cb311;
    SetF(rescue, "logRescueEvents", false);
    Diag("F3.11 diag: made=" + made311 + " runners=" + rescue.ActiveRunnerCount
        + " playerAborts+" + (rescue.TotalRunnerPlayerAborts - pab311)
        + " ttl+" + (rescue.TotalRunnerTtlReleases - ttl311)
        + " rescueEnabled=" + rescue.enabled
        + " runnerBusy=" + runnerAI.RescueBusy + " runnerTick=" + (runnerAI.RescueTick != null)
        + " runnerActive=" + runnerAI.isActiveAndEnabled + " victimActive=" + victim.isActiveAndEnabled
        + " victimCrippled=" + victim.IsCrippled
        + " runnerGren=" + (runnerAI.Sensor != null && runnerAI.Sensor.HasGrenadeThreat)
        + " victimGren=" + (victim.Sensor != null && victim.Sensor.HasGrenadeThreat)
        + " runnerDist=" + (runnerAI.Sensor != null ? runnerAI.Sensor.DistanceToPlayer.ToString("F2") : "n/a")
        + " victimDist=" + (victim.Sensor != null ? victim.Sensor.DistanceToPlayer.ToString("F2") : "n/a")
        + " log=[" + (logs311.Count == 0 ? "(none)" : string.Join(" || ", logs311)) + "]");
    Check("F3.11 Player within 15m releases the Runner role [runners=" + rescue.ActiveRunnerCount
            + " playerAborts+" + (rescue.TotalRunnerPlayerAborts - pab311)
            + " runnerDist=" + (runnerAI.Sensor != null ? runnerAI.Sensor.DistanceToPlayer.ToString("F1") : "n/a")
            + " victimDist=" + (victim.Sensor != null ? victim.Sensor.DistanceToPlayer.ToString("F1") : "n/a") + "]",
        made311 && rescue.TotalRunnerPlayerAborts == pab311 + 1 && rescue.ActiveRunnerCount == 0);

    // --- F3.12: split-role + carry thresholds match the approved spec
    Check("F3.12 split-role + carry thresholds match spec [ttl=" + ((float)GetF(rescue, "runnerTtl")).ToString("F1")
            + " retry=" + ((float)GetF(rescue, "runnerRetryCooldown")).ToString("F1")
            + " nominate=" + ((float)GetF(rescue, "runnerNominateDistance")).ToString("F1")
            + " playerAbort=" + ((float)GetF(rescue, "runnerPlayerAbortRadius")).ToString("F1")
            + " follow=" + ((float)GetF(rescue, "dragFollowSpeed")).ToString("F1")
            + " lost=" + ((float)GetF(rescue, "dragLostBodyDistance")).ToString("F1") + "]",
        Mathf.Approximately((float)GetF(rescue, "runnerTtl"), 7f)
        && Mathf.Approximately((float)GetF(rescue, "runnerRetryCooldown"), 4f)
        && Mathf.Approximately((float)GetF(rescue, "runnerNominateDistance"), 3.5f)
        && Mathf.Approximately((float)GetF(rescue, "runnerPlayerAbortRadius"), 15f)
        && (float)GetF(rescue, "dragFollowSpeed") > 0f
        && (float)GetF(rescue, "dragLostBodyDistance") >= 6f);

    // --- F3.13: the wall climber yields to the rescue role (Bug 2 root cause: it had no
    // RescueBusy/RescueTick guard, so it drove mover.MoveTo + transform.position and set
    // enemyAI.enabled = false, which stopped EnemyAI.Update from ever reaching RescueTick).
    // allScene is collected with FindObjectsInactive.Include, so it also contains deactivated
    // enemies. An inactive climber never runs Update, so forcing its phase to Climb leaves it
    // stuck there (run7: isActiveAndEnabled=False, phaseAfter=Climb). Pick a live one.
    EnemyAI climberProbe = allScene.FirstOrDefault(e => e != null && e != victim && !e.IsMedic
        && !e.IsDead && e.gameObject.activeInHierarchy && e.GetComponent<EnemyWallClimber>() != null);
    if (climberProbe != null)
    {
        var probeClimber = climberProbe.GetComponent<EnemyWallClimber>();
        var probeAgent = climberProbe.GetComponent<NavMeshAgent>();
        bool climberWasEnabled2 = probeClimber.enabled;
        probeClimber.enabled = true;
        if (!climberProbe.enabled && !climberProbe.IsDead) climberProbe.enabled = true;
        climberProbe.RescueBusy = true;
        var mTryClimb = probeClimber.GetType().GetMethod("TryStartClimb", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (mTryClimb != null) mTryClimb.Invoke(probeClimber, null);
        await Task.Delay(140);
        string phaseBusy = GetF(probeClimber, "phase").ToString();

        // Mid-climb: forcing the Climb phase while a rescue role is active must abort it and hand
        // the AI back, exactly like the crippled guard does.
        var phaseFld = probeClimber.GetType().GetField("phase", BindingFlags.Instance | BindingFlags.NonPublic);
        var cooldownFld = probeClimber.GetType().GetField("cooldownUntil", BindingFlags.Instance | BindingFlags.NonPublic);
        var climbedWallFld = probeClimber.GetType().GetField("climbedWall", BindingFlags.Instance | BindingFlags.NonPublic);
        // Clear the cooldown first so a post-abort cooldown stamp is proof that AbortClimb ran
        // during THIS window rather than being left over from an earlier climb attempt.
        if (cooldownFld != null) cooldownFld.SetValue(probeClimber, 0f);
        if (climbedWallFld != null) climbedWallFld.SetValue(probeClimber, null);
        if (phaseFld != null)
        {
            phaseFld.SetValue(probeClimber, Enum.Parse(phaseFld.FieldType, "Climb"));
            await Task.Delay(220);
        }
        string phaseAfterBusy = GetF(probeClimber, "phase").ToString();
        float cooldownAfter = cooldownFld != null ? (float)cooldownFld.GetValue(probeClimber) : 0f;
        bool abortStamped = cooldownAfter > Time.time;
        Diag("F3.13 phaseBusy=" + phaseBusy + " phaseAfter=" + phaseAfterBusy
            + " abortStamped=" + abortStamped + " cooldownUntil=" + cooldownAfter.ToString("F2")
            + " now=" + Time.time.ToString("F2")
            + " aiEnabled=" + climberProbe.enabled + " isDead=" + climberProbe.IsDead
            + " crippled=" + climberProbe.IsCrippled + " rescueBusy=" + climberProbe.RescueBusy
            + " rescueTick=" + (climberProbe.RescueTick != null)
            + " climberEnabled=" + probeClimber.enabled + " isActiveAndEnabled=" + probeClimber.isActiveAndEnabled
            + " innerAI=" + (GetF(probeClimber, "enemyAI") != null)
            + " innerMover=" + (GetF(probeClimber, "mover") != null)
            + " agentStopped=" + (probeAgent != null && probeAgent.isStopped)
            + " agentEnabled=" + (probeAgent != null && probeAgent.enabled));
        Check("F3.13 wall climber yields to the rescue role: no climb starts and a mid-climb is aborted "
                + "(phaseBusy=" + phaseBusy + " phaseAfter=" + phaseAfterBusy + " abortStamped=" + abortStamped
                + " aiEnabled=" + climberProbe.enabled + ")",
            probeClimber.isActiveAndEnabled
            && phaseBusy == "None" && phaseAfterBusy == "None" && abortStamped && climberProbe.enabled);

        climberProbe.RescueBusy = false;
        probeClimber.enabled = climberWasEnabled2;
    }
    else
    {
        Check("F3.13 wall climber yields to the rescue role (no climber in scene -> skip)", false);
    }

    // --- F3.14: end-to-end Runner arrival with EVERY contender enabled (HealRetreat + WallClimber
    // + rescue coordinator). This is the Bug 2 contract: the Runner must reach the medic and call it
    // in even while those systems are live. Before the fix the climber disabled the Runner's AI and
    // the Runner never changed position (probe_phase2: destOffMedicFrames=215/233, flatToMedic 41.8->41.5).
    ClearRescueState();
    // Freeze the coordinator while the scenario is staged: it was enabled by F3.7 and its
    // ScanForRunners would auto-create a Runner call for this same victim during the 220ms
    // settle delay, so the explicit CreateRunnerCall below produced count == 2 and made314
    // (count == 1) read false even though the behaviour was correct.
    if (rescue != null) rescue.enabled = false;
    foreach (var e in allScene) { if (e == null) continue; e.RescueBusy = false; e.RescueTick = null; }
    EnemyAI runner14 = null;
    NavMeshAgent runner14Agent = null;
    bool runnerWarp14 = false;
    bool medicWarp14 = false;
    float d0 = -1f;
    bool medicAiWas14 = medic != null && medic.enabled;
    if (medic != null && medicCtrl != null)
    {
        if (!medic.enabled && !medic.IsDead) medic.enabled = true;
        if (!medicCtrl.enabled) medicCtrl.enabled = true;
        vStatus.KhoiPhucGayChan();
        SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
        vStatus.ApDungGayChan();
        if (!victim.enabled && !victim.IsDead) victim.enabled = true;
        SetF(medicCtrl, "victim", null);
        SetF(medicCtrl, "phase", Enum.Parse(medicCtrl.GetType()
            .GetField("phase", BindingFlags.Instance | BindingFlags.NonPublic).FieldType, "Idle"));
        ResetMedicCooldowns();
        EnemyMedicController.ClearCallRejects();

        // Freeze the medic's own AI: otherwise TickMedic -> TryAcquireVictim self-acquires the
        // victim on its own and the Runner's call is never what actually starts the rescue.
        // The controller component stays enabled so TryAcceptCall still works. Its NavMeshAgent is
        // stopped explicitly, because a stale path from an earlier section keeps walking the medic
        // away even with EnemyAI disabled (that is what pushed the F4 victim out of 35m range).
        medicAiWas14 = medic.enabled;
        if (medic.enabled) medic.enabled = false;
        if (medic.Mover != null) medic.Mover.Stop();

        // Keep the medic inside maxApproachDistance (35m) so the accepted call is not immediately
        // aborted with "victim too far" the moment the Runner hands it over.
        // WarpFarFrom samples ANY navmesh point at that radius, which can land on a disconnected
        // island: run8 proved it (Runner walked 9.0 -> 4.2m then stalled with hasPath=False and
        // the call expired on TTL). Pick a medic spot AND a runner spot that are actually
        // connected by a PathComplete route.
        Func<NavMeshAgent, Vector3, Vector3, bool> WarpConnectedPair = (ag, medicCenter, victimPos) =>
        {
            var pathCheck = new NavMeshPath();
            foreach (float medicRadius in new[] { 28f, 22f, 16f })
            {
                for (int i = 0; i < 24; i++)
                {
                    Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
                    NavMeshHit mh;
                    if (!NavMesh.SamplePosition(medicCenter + dir * medicRadius, out mh, 8f, NavMesh.AllAreas))
                    {
                        continue;
                    }
                    // Runner candidate ~9m from that medic point, on a complete route to it.
                    for (int j = 0; j < 16; j++)
                    {
                        Vector3 rdir = Quaternion.Euler(0f, j * 22.5f, 0f) * Vector3.forward;
                        NavMeshHit rh;
                        if (!NavMesh.SamplePosition(mh.position + rdir * 9f, out rh, 5f, NavMesh.AllAreas))
                        {
                            continue;
                        }
                        if (!NavMesh.CalculatePath(rh.position, mh.position, NavMesh.AllAreas, pathCheck)
                            || pathCheck.status != NavMeshPathStatus.PathComplete)
                        {
                            continue;
                        }
                        if (!ag.isOnNavMesh || !ag.Warp(mh.position)) continue;
                        if (!runner14Agent.isOnNavMesh || !runner14Agent.Warp(rh.position)) continue;
                        return true;
                    }
                }
            }
            return false;
        };
        medicWarp14 = WarpFarFrom(mAgent, victim.transform.position, 28f);
        // Player far from BOTH victim and medic: the Runner aborts its call inside 15m of either.
        PlacePlayerAt(victim.transform.position + Vector3.right * 90f);

        // Runner ~9m from the medic: close enough to arrive, far enough to prove it walked. The
        // agent may be OFF the NavMesh (an earlier AbortClimb/drag warp leaves it there), so take
        // the first candidate WarpToRadius can place - WarpFarFrom bails out on !isOnNavMesh, which
        // is why the previous run ended with runnerOnNav=False flat=127.6.
        foreach (var cand in allScene.Where(e => e != null && e != victim && e != medic && e != medic2
                     && e != rescuer && !e.IsDead && !e.IsMedic && !e.IsCrippled
                     && e.GetComponent<EnemyWallClimber>() != null
                     && e.GetComponent<NavMeshAgent>() != null)
                 .OrderBy(e => e.name.StartsWith("Enemy_Melete") ? 0 : 1))
        {
            if (!cand.enabled && !cand.IsDead) cand.enabled = true;
            var ag = cand.GetComponent<NavMeshAgent>();
            if (WarpToRadius(ag, medic.transform.position, 9f))
            {
                runner14 = cand;
                runner14Agent = ag;
                runnerWarp14 = true;
                // Measure the starting gap HERE, before any settle delay: the Runner's own AI is
                // enabled and walks it to the medic in well under 220 ms (observed flat=1.4 at the
                // first trace sample), so a post-delay d0 would fail the "had to walk" precondition
                // even though the behaviour under test is correct.
                d0 = Vector3.Distance(ag.transform.position, medic.transform.position);
                break;
            }
        }

        // Both agents placed but the route between them may be partial (disconnected navmesh
        // island). Re-place the pair on a provably complete route before running the assertion.
        if (runner14Agent != null && mAgent != null && mAgent.isOnNavMesh && runner14Agent.isOnNavMesh)
        {
            var routeCheck = new NavMeshPath();
            bool connected = NavMesh.CalculatePath(runner14Agent.transform.position, mAgent.transform.position,
                NavMesh.AllAreas, routeCheck) && routeCheck.status == NavMeshPathStatus.PathComplete;
            if (!connected)
            {
                bool rewarped = WarpConnectedPair(mAgent, victim.transform.position, victim.transform.position);
                if (rewarped)
                {
                    medicWarp14 = true;
                    runnerWarp14 = true;
                    d0 = Vector3.Distance(runner14Agent.transform.position, medic.transform.position);
                }
                Diag("F3.14 staging: route was partial -> rewarped=" + rewarped
                    + " d0=" + d0.ToString("F1"));
            }
        }
    }
    if (runner14 != null && runner14Agent != null && medicCtrl != null)
    {
        var runner14Climber = runner14.GetComponent<EnemyWallClimber>();
        var runner14Heal = runner14.GetComponent<EnemyHealRetreatController>();
        bool climber14Was = runner14Climber != null && runner14Climber.enabled;
        bool heal14Was = runner14Heal != null && runner14Heal.enabled;
        if (runner14Climber != null) runner14Climber.enabled = true;
        if (runner14Heal != null) runner14Heal.enabled = true;
        if (!runner14.enabled && !runner14.IsDead) runner14.enabled = true;
        runner14.RescueBusy = false;
        runner14.RescueTick = null;
        await Task.Delay(220);
        Diag("F3.14 setup: medicWarp=" + medicWarp14 + " runnerWarp=" + runnerWarp14
            + " medicToVictim=" + Vector3.Distance(medic.transform.position, victim.transform.position).ToString("F1")
            + " runnerOnNav=" + (runner14Agent != null && runner14Agent.isOnNavMesh)
            + " runnerAgentEnabled=" + (runner14Agent != null && runner14Agent.enabled)
            + " runnerAi=" + runner14.enabled + " medicCtrlEnabled=" + medicCtrl.enabled
            + " medicAi=" + medic.enabled
            + " runnerBodyLock=" + (runner14.BodyStatus != null && runner14.BodyStatus.DangKhoaDiChuyen)
            + " runnerToPlayer=" + Vector3.Distance(runner14.transform.position, player.transform.position).ToString("F1"));

        // The Runner nominates the NEAREST eligible medic (PickMedicFor), which is medic2 whenever
        // it is closer to the victim than medic1. Assert on the medic the Runner actually calls,
        // not on a hard-coded one: run10 showed the call succeeding on medic2 ("called in") while
        // the assertion watched medic1's Idle controller and read medicVictim=null.
        var mPickMedic14 = rescue.GetType().GetMethod("PickMedicFor", BindingFlags.Instance | BindingFlags.NonPublic);
        EnemyMedicController nominatedMedic = mPickMedic14 != null
            ? mPickMedic14.Invoke(rescue, new object[] { victim }) as EnemyMedicController : medicCtrl;
        if (nominatedMedic == null) nominatedMedic = medicCtrl;
        if (nominatedMedic != medicCtrl)
        {
            // Freeze the other medic's AI too so it cannot steal the victim mid-assertion.
            if (medic.enabled) medic.enabled = false;
            if (nominatedMedic.GetComponent<EnemyAI>() != null
                && nominatedMedic.GetComponent<EnemyAI>().enabled)
                nominatedMedic.GetComponent<EnemyAI>().enabled = false;
            if (nominatedMedic.GetComponent<EnemyNavMover>() != null)
                nominatedMedic.GetComponent<EnemyNavMover>().Stop();
            Diag("F3.14 nominated medic=" + nominatedMedic.name
                + " (medic1 was " + medicCtrl.name + ")");
        }
        var medicCtrl14 = nominatedMedic;
        var nominatedAgent14 = nominatedMedic.GetComponent<NavMeshAgent>();
        // Re-place the Runner 9m from the medic it will actually walk to (the Runner was staged
        // next to medic1). Without this d0/d1 measure a medic the Runner never visits.
        if (nominatedMedic != medicCtrl && WarpToRadius(runner14Agent, nominatedMedic.transform.position, 9f))
        {
            runner14Agent.ResetPath();
            runner14Agent.isStopped = false;
        }
        d0 = Vector3.Distance(runner14Agent.transform.position, nominatedMedic.transform.position);
        Diag("F3.14 runner placed " + d0.ToString("F1") + "m from nominated " + nominatedMedic.name);

        mCreateRunner.Invoke(rescue, new object[] { runner14, victim });
        bool made314 = rescue.ActiveRunnerCount == 1;
        // Keep the auto scan from adding a competing pair/runner while the assertion runs: the
        // contract under test is the Runner's own tick, not the scan that nominated it.
        SetF(rescue, "nextPairScanTime", Time.time + 60f);
        rescue.enabled = true;
        // Capture the coordinator's own event log so the release reason is observed, not guessed.
        var rescueLogs = new List<string>();
        Application.LogCallback logCb = (msg, stack, type) =>
        {
            if (msg != null && (msg.StartsWith("[Rescue]") || msg.StartsWith("[Medic]")))
            {
                rescueLogs.Add(msg);
            }
        };
        Application.logMessageReceived += logCb;
        SetF(rescue, "logRescueEvents", true);
        var trace314 = new List<string>();
        float nextSample314 = 0f;
        float t314 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t314 < 12f && rescue.ActiveRunnerCount > 0)
        {
            if (Time.realtimeSinceStartup >= nextSample314 && trace314.Count < 10)
            {
                nextSample314 = Time.realtimeSinceStartup + 0.5f;
                trace314.Add((Time.realtimeSinceStartup - t314).ToString("F1") + "s"
                    + " ai=" + runner14.enabled + " tick=" + (runner14.RescueTick != null)
                    + " busy=" + runner14.RescueBusy
                    + " onNav=" + (runner14Agent != null && runner14Agent.isOnNavMesh)
                    + " stop=" + (runner14Agent != null && runner14Agent.isStopped)
                    + " spd=" + (runner14Agent != null ? runner14Agent.speed.ToString("F1") : "n/a")
                    + " hasPath=" + (runner14Agent != null && runner14Agent.hasPath)
                    + " flat=" + (runner14Agent != null
                        ? Vector3.Distance(runner14Agent.transform.position, nominatedMedic.transform.position).ToString("F1") : "n/a")
                    + " bodyLock=" + (runner14.BodyStatus != null && runner14.BodyStatus.DangKhoaDiChuyen)
                    + " bodySpd=" + (runner14.BodyStatus != null ? runner14.BodyStatus.HeSoTocDoHienTai.ToString("F2") : "n/a")
                    + " medPhase=" + GetF(medicCtrl14, "phase")
                    + " medVictim=" + (medicCtrl14.CurrentVictim != null ? medicCtrl14.CurrentVictim.name : "null"));
            }
            await Task.Delay(50);
        }
        Diag("F3.14 trace: " + string.Join(" | ", trace314));
        Application.logMessageReceived -= logCb;
        SetF(rescue, "logRescueEvents", false);
        Diag("F3.14 rescue log: " + (rescueLogs.Count == 0 ? "(none)" : string.Join(" || ", rescueLogs)));
        float d1 = runner14Agent != null && runner14Agent.isOnNavMesh
            ? Vector3.Distance(runner14Agent.transform.position, nominatedMedic.transform.position) : -1f;
        string climbPhase14 = runner14Climber != null ? GetF(runner14Climber, "phase").ToString() : "n/a";
        bool calledIn = medicCtrl14.CurrentVictim == victim || medicCtrl14.IsChanneling;
        // d0 is the gap at warp time (~9m). The contract is: the Runner closed it and handed the
        // victim to the medic, without the wall climber taking the AI away from the rescue role.
        Check("F3.14 Runner reaches the medic and calls it in with HealRetreat + WallClimber + rescue all enabled "
                + "[made=" + made314 + " runnerDist " + d0.ToString("F1") + "->" + d1.ToString("F1")
                + " medic=" + nominatedMedic.name
                + " medicVictim=" + (medicCtrl14.CurrentVictim != null ? medicCtrl14.CurrentVictim.name : "null")
                + " channeling=" + medicCtrl14.IsChanneling + " climb=" + climbPhase14
                + " runnerBusy=" + runner14.RescueBusy + " runners=" + rescue.ActiveRunnerCount + "]",
            made314 && calledIn && d0 > 4f && d1 >= 0f && d1 < d0 - 2f && climbPhase14 == "None"
            && !runner14.RescueBusy && rescue.ActiveRunnerCount == 0);

        // Release the medic acquisition so the later sections start clean.
        SetF(medicCtrl14, "victim", null);
        SetF(medicCtrl14, "phase", Enum.Parse(medicCtrl14.GetType()
            .GetField("phase", BindingFlags.Instance | BindingFlags.NonPublic).FieldType, "Idle"));
        victim.RescueBusy = false;
        victim.RescueTick = null;
        if (medicAiWas14 && !medic.IsDead) medic.enabled = true;
        var nominatedAi14 = nominatedMedic.GetComponent<EnemyAI>();
        if (nominatedAi14 != null && nominatedMedic != medicCtrl && !nominatedAi14.IsDead
            && !nominatedAi14.enabled)
        {
            nominatedAi14.enabled = true;
        }
        if (runner14Climber != null) runner14Climber.enabled = climber14Was;
        if (runner14Heal != null) runner14Heal.enabled = heal14Was;
    }
    else
    {
        Check("F3.14 Runner reaches the medic and calls it in (no runner/medic available -> skip)", false);
    }
    ClearRescueState();
    ResetMedicCooldowns();

    // =====================================================================================
    // UPGRADE 4.4-4.11: Medic anti ping-pong (reacquire 4s / switch 4s / reject 5s)
    // The controller is driven through its own private entry points (Abort / TryAcquireVictim)
    // with both medic EnemyAI frozen, so every assertion is deterministic.
    // =====================================================================================
    if (rescue != null) rescue.enabled = false;
    // Deterministic F4: the medics' own EnemyAI must not tick. Otherwise TickMedic ->
    // TryAcquireVictim self-acquires the crippled test victim between harness steps and leaves
    // RescueBusy=true / CurrentVictim!=null, so TryAcquireVictim skips it at the RescueBusy gate
    // and the switch/reject paths are never reached. The controller components stay enabled so
    // TryAcceptCall / PickMedicFor / ActiveMedics keep working.
    if (medic != null && medic.enabled) medic.enabled = false;
    if (medic2 != null && medic2.enabled) medic2.enabled = false;
    ResetMedicCooldowns();
    if (medicCtrl != null && !medicCtrl.enabled) medicCtrl.enabled = true;
    if (medic2Ctrl != null && !medic2Ctrl.enabled) medic2Ctrl.enabled = true;
    if (medic2Ctrl != null)
    {
        SetF(medic2Ctrl, "switchBlockedUntil", 0f);
        SetF(medic2Ctrl, "lastVictim", null);
        // medic2's EnemyAI is frozen in this harness, so a victim it accepted from an earlier
        // Runner call never clears itself. Reset it or PickMedicFor skips medic2 as "busy".
        SetF(medic2Ctrl, "victim", null);
        var medic2PhaseFld = medic2Ctrl.GetType().GetField("phase", BindingFlags.Instance | BindingFlags.NonPublic);
        if (medic2PhaseFld != null)
        {
            SetF(medic2Ctrl, "phase", Enum.Parse(medic2PhaseFld.FieldType, "Idle"));
        }
        var f2 = medic2Ctrl.GetType().GetField("reacquireBlockedUntil", BindingFlags.Instance | BindingFlags.NonPublic);
        var d2 = f2 != null ? f2.GetValue(medic2Ctrl) : null;
        if (d2 != null) { var c2 = d2.GetType().GetMethod("Clear", Type.EmptyTypes); if (c2 != null) c2.Invoke(d2, null); }
    }
    if (medicCtrl != null)
    {
        // Same for medic1: drop any victim left over from the F3 Runner sections before F4 runs.
        SetF(medicCtrl, "victim", null);
        var medic1PhaseFld = medicCtrl.GetType().GetField("phase", BindingFlags.Instance | BindingFlags.NonPublic);
        if (medic1PhaseFld != null)
        {
            SetF(medicCtrl, "phase", Enum.Parse(medic1PhaseFld.FieldType, "Idle"));
        }
    }
    PlacePlayerAt(victim.transform.position + Vector3.right * 80f);
    // Only the test victim may be crippled: TryAcquireVictim scans every enabled crippled enemy.
    foreach (var e in allScene)
    {
        if (e == null) continue;
        if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan();
        e.RescueBusy = false;
        e.RescueTick = null;
    }
    vStatus.KhoiPhucGayChan();
    SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
    vStatus.ApDungGayChan();
    if (!victim.enabled && !victim.IsDead) victim.enabled = true;
    victim.RescueBusy = false;
    victim.RescueTick = null;
    NavMeshHit nhM0;
    if (vAgent != null && vAgent.isOnNavMesh
        && NavMesh.SamplePosition(medic.transform.position + medic.transform.right * 1.8f, out nhM0, 3f, NavMesh.AllAreas))
        vAgent.Warp(nhM0.position);
    await Task.Delay(150);

    var medicPhaseField = medicCtrl.GetType().GetField("phase", BindingFlags.Instance | BindingFlags.NonPublic);
    Func<string, object> MedicPhaseOf = n => Enum.Parse(medicPhaseField.FieldType, n);
    var mMedicAbort = medicCtrl.GetType().GetMethod("Abort", BindingFlags.Instance | BindingFlags.NonPublic);
    var mTryAcquire = medicCtrl.GetType().GetMethod("TryAcquireVictim", BindingFlags.Instance | BindingFlags.NonPublic);
    var fReacqDict = medicCtrl.GetType().GetField("reacquireBlockedUntil", BindingFlags.Instance | BindingFlags.NonPublic);
    Func<System.Collections.IDictionary> ReacqDict = () => fReacqDict.GetValue(medicCtrl) as System.Collections.IDictionary;

    // --- F4.4: approved thresholds
    float reacqCfg = (float)GetF(medicCtrl, "reacquireCooldown");
    float switchCfg = (float)GetF(medicCtrl, "switchCooldown");
    float rejectCfg = (float)GetF(medicCtrl, "callRejectCooldown");
    Check("F4.4 anti ping-pong thresholds match spec [reacquire=" + reacqCfg.ToString("F1")
            + " switch=" + switchCfg.ToString("F1") + " reject=" + rejectCfg.ToString("F1") + "]",
        Mathf.Approximately(reacqCfg, 4f) && Mathf.Approximately(switchCfg, 4f) && Mathf.Approximately(rejectCfg, 5f));

    // --- F4.5: an aborted channel blocks re-acquiring the SAME victim for reacquireCooldown
    ResetMedicCooldowns();
    SetF(medicCtrl, "victim", victim);
    SetF(medicCtrl, "phase", MedicPhaseOf("Channeling"));
    mMedicAbort.Invoke(medicCtrl, new object[] { null, "harness-abort" });
    var rd45 = ReacqDict();
    bool reacqHas = rd45 != null && rd45.Contains(victim);
    float reacqWindow = reacqHas ? (float)rd45[victim] - Time.time : -1f;
    float switchWindow = (float)GetF(medicCtrl, "switchBlockedUntil") - Time.time;
    EnemyAI lastVictim45 = (EnemyAI)GetF(medicCtrl, "lastVictim");
    int reacqBlocks0 = medicCtrl.TotalReacquireBlocks;
    bool acquired45 = (bool)mTryAcquire.Invoke(medicCtrl, new object[0]);
    Check("F4.5 aborted channel blocks re-acquiring the same victim for 4s [window="
            + reacqWindow.ToString("F2") + "s switchWindow=" + switchWindow.ToString("F2")
            + "s lastVictim=" + (lastVictim45 != null ? lastVictim45.name : "null")
            + " busyAfterAbort=" + victim.RescueBusy + " reacquireBlocked+"
            + (medicCtrl.TotalReacquireBlocks - reacqBlocks0) + " acquired=" + acquired45 + "]",
        reacqHas && reacqWindow > 3.0f && reacqWindow <= 4.2f && switchWindow > 3.0f && switchWindow <= 4.2f
        && lastVictim45 == victim && !victim.RescueBusy && medicCtrl.CurrentVictim == null
        && !acquired45 && medicCtrl.TotalReacquireBlocks > reacqBlocks0);

    // --- F4.6: once the reacquire window expires the medic may take the same victim again
    if (reacqHas) rd45[victim] = Time.time - 0.5f;
    bool acquired46 = (bool)mTryAcquire.Invoke(medicCtrl, new object[0]);
    Check("F4.6 after the reacquire window expires the medic can re-acquire the same victim [acquired="
            + acquired46 + " curVictim=" + (medicCtrl.CurrentVictim != null ? medicCtrl.CurrentVictim.name : "null") + "]",
        acquired46 && medicCtrl.CurrentVictim == victim);
    // Release the acquisition without re-arming the cooldowns.
    SetF(medicCtrl, "victim", null);
    SetF(medicCtrl, "phase", MedicPhaseOf("Idle"));
    victim.RescueBusy = false;
    ResetMedicCooldowns();

    // --- F4.7/F4.8: switchCooldown blocks a DIFFERENT victim, unless the old victim died
    var victim2 = allScene.FirstOrDefault(e => e != null && e != victim && e != medic && e != medic2
        && e != rescuer && !e.IsDead && e.name.StartsWith("Enemy_TamXa") && e.BodyStatus != null);
    var v2Status = victim2 != null ? victim2.BodyStatus : null;
    var v2Health = victim2 != null ? victim2.GetComponent<HealthSystem>() : null;
    var v2Agent = victim2 != null ? victim2.GetComponent<NavMeshAgent>() : null;
    Diag("F4.7 setup victim2=" + (victim2 != null ? victim2.name : "null")
        + " status=" + (v2Status != null) + " health=" + (v2Health != null) + " agent=" + (v2Agent != null)
        + " activeMedics=" + EnemyMedicController.ActiveMedicCount
        + " m1InList=" + EnemyMedicController.ActiveMedics.Contains(medicCtrl)
        + " m2InList=" + (medic2Ctrl != null && EnemyMedicController.ActiveMedics.Contains(medic2Ctrl)));
    bool switchBlocked47 = false, switchBypass48 = false;
    if (victim2 != null && v2Status != null)
    {
        if (!victim2.enabled && !victim2.IsDead) victim2.enabled = true;
        v2Status.KhoiPhucGayChan();
        v2Status.ApDungGayChan();
        victim2.RescueBusy = false;
        victim2.RescueTick = null;
        // Must sit inside the medic's maxApproachDistance (35m), otherwise TryAcquireVictim
        // rejects it for distance and the switch block is never exercised. NavMeshAgent.Warp is
        // NOT used here: run13 logged "warp victim2=True dist=47.7", i.e. Warp returned true while
        // leaving the agent 47.7m away, so both F4.7 and F4.8 failed on a precondition rather than
        // on the behaviour under test. HardPlaceNear (disable -> transform -> enable -> ResetPath)
        // is the sequence proven to land exactly (probe 19/20/24) and it verifies the result.
        bool v2Warped = HardPlaceNear(v2Agent, medic.transform.position, 3f);
        if (!v2Warped) v2Warped = HardPlaceNear(v2Agent, medic.transform.position, 6f);
        // Keep the medic itself put: a stale path from an earlier section walks it away.
        if (medic.Mover != null) medic.Mover.Stop();
        // Only victim2 stays crippled, so the switch block is the sole reason for a refusal.
        vStatus.KhoiPhucGayChan();
        Vector3 medicPosAtPlace = medic.transform.position;
        Vector3 v2PosAtPlace = victim2.transform.position;
        var mAgentDiag = medic.GetComponent<NavMeshAgent>();
        string v2NextAtPlace = v2Agent != null ? v2Agent.nextPosition.ToString("F2") : "n/a";
        await Task.Delay(120);
        // Re-verify AFTER the delay: a placement that reported success can still be undone on a
        // later frame (run22/run23: dist=38.4/36.0 after HardPlaceNear returned true), so the
        // staging must be confirmed at the moment the assertion actually runs. Retry once.
        float distAfterPlace = Vector3.Distance(medic.transform.position, victim2.transform.position);
        int placeRetries = 0;
        while (distAfterPlace > 8f && placeRetries < 2)
        {
            placeRetries++;
            v2Warped = HardPlaceNear(v2Agent, medic.transform.position, 3f)
                || HardPlaceNear(v2Agent, medic.transform.position, 6f);
            if (medic.Mover != null) medic.Mover.Stop();
            await Task.Delay(120);
            distAfterPlace = Vector3.Distance(medic.transform.position, victim2.transform.position);
        }
        Diag("F4.7 placed victim2=" + v2Warped + " dist="
            + distAfterPlace.ToString("F1") + " retries=" + placeRetries
            + " victim2OnNav=" + (v2Agent != null && v2Agent.isOnNavMesh)
            + " victim2Busy=" + victim2.RescueBusy
            + " victim2Crippled=" + v2Status.DangBiGayChan
            + " | medicAtPlace=" + medicPosAtPlace.ToString("F2")
            + " medicNow=" + medic.transform.position.ToString("F2")
            + " medicMoved=" + Vector3.Distance(medicPosAtPlace, medic.transform.position).ToString("F1")
            + " mAgEnabled=" + (mAgentDiag != null && mAgentDiag.enabled)
            + " mAgOnNav=" + (mAgentDiag != null && mAgentDiag.isOnNavMesh)
            + " mAgStop=" + (mAgentDiag != null && mAgentDiag.isStopped)
            + " mAgPath=" + (mAgentDiag != null && mAgentDiag.hasPath)
            + " mAgVel=" + (mAgentDiag != null ? mAgentDiag.velocity.magnitude.ToString("F1") : "n/a")
            + " | v2AtPlace=" + v2PosAtPlace.ToString("F2")
            + " v2Now=" + victim2.transform.position.ToString("F2")
            + " v2Moved=" + Vector3.Distance(v2PosAtPlace, victim2.transform.position).ToString("F1")
            + " v2AgStop=" + (v2Agent != null && v2Agent.isStopped)
            + " v2AgVel=" + (v2Agent != null ? v2Agent.velocity.magnitude.ToString("F2") : "n/a")
            + " v2AgNext=" + (v2Agent != null ? v2Agent.nextPosition.ToString("F2") : "n/a")
            + " v2NextAtPlace=" + v2NextAtPlace
            + " rescueEn=" + (rescue != null && rescue.enabled));

        ResetMedicCooldowns();
        SetF(medicCtrl, "lastVictim", victim);           // alive previous victim
        SetF(medicCtrl, "switchBlockedUntil", Time.time + switchCfg);
        int sw0 = medicCtrl.TotalSwitchBlocks;
        bool acquired47 = (bool)mTryAcquire.Invoke(medicCtrl, new object[0]);
        float dist47 = Vector3.Distance(medic.transform.position, victim2.transform.position);
        // The distance precondition is part of the assertion: out of maxApproachDistance (35m)
        // TryAcquireVictim would refuse for distance, making the switch-block check vacuous.
        switchBlocked47 = !acquired47 && medicCtrl.TotalSwitchBlocks > sw0
            && medicCtrl.CurrentVictim == null && dist47 <= 8f;
        Check("F4.7 switchCooldown blocks switching to a different victim [acquired=" + acquired47
                + " switchBlocked+" + (medicCtrl.TotalSwitchBlocks - sw0) + " victim2Crippled=" + v2Status.DangBiGayChan
                + " dist=" + dist47.ToString("F1") + "]",
            switchBlocked47);

        // F4.8: previous victim dead -> the switch window is waived
        var deadProbe = allScene.FirstOrDefault(e => e != null && e != medic && e != medic2 && e != victim
                && e != victim2 && e != rescuer && !e.enabled && e.GetComponent<HealthSystem>() != null)
            ?? allScene.FirstOrDefault(e => e != null && e != medic && e != medic2 && e != victim
                && e != victim2 && e != rescuer && e.GetComponent<HealthSystem>() != null);
        if (deadProbe != null)
        {
            var deadHp = deadProbe.GetComponent<HealthSystem>();
            bool probeWasEnabled = deadProbe.enabled;
            if (probeWasEnabled) deadProbe.enabled = false;
            SetF(deadHp, "daChet", true);
            ResetMedicCooldowns();
            SetF(medicCtrl, "lastVictim", deadProbe);
            SetF(medicCtrl, "switchBlockedUntil", Time.time + switchCfg);
            bool acquired48 = (bool)mTryAcquire.Invoke(medicCtrl, new object[0]);
            float switchAfter48 = (float)GetF(medicCtrl, "switchBlockedUntil");
            switchBypass48 = acquired48 && medicCtrl.CurrentVictim == victim2 && Mathf.Approximately(switchAfter48, 0f);
            SetF(deadHp, "daChet", false);
            if (probeWasEnabled && !deadProbe.IsDead) deadProbe.enabled = true;
            SetF(medicCtrl, "victim", null);
            SetF(medicCtrl, "phase", MedicPhaseOf("Idle"));
            victim2.RescueBusy = false;
        }
        Check("F4.8 dead previous victim waives the switch cooldown [probe="
                + (deadProbe != null ? deadProbe.name : "null") + " bypassed=" + switchBypass48
                + " curVictim=" + (medicCtrl.CurrentVictim != null ? medicCtrl.CurrentVictim.name : "null")
                + " dist=" + Vector3.Distance(medic.transform.position, victim2.transform.position).ToString("F1") + "]",
            switchBypass48);
    }
    else
    {
        Check("F4.7 switchCooldown blocks switching to a different victim (no 2nd crippled-capable victim)", false);
        Check("F4.8 dead previous victim waives the switch cooldown (no probe enemy)", false);
    }

    // --- F4.9/F4.10: (call, medic) reject window 5s, Runner skips to the alternate medic
    bool rejectOk = false, alternateOk = false, rejectExpiredOk = false, clearOk = false;
    if (victim2 != null)
    {
        ResetMedicCooldowns();
        // A busy medic (already channeling) refuses the call -> the (call, medic) reject is armed.
        SetF(medicCtrl, "victim", victim2);
        SetF(medicCtrl, "phase", MedicPhaseOf("Channeling"));
        bool accepted49 = EnemyMedicController.TryAcceptCall(medicCtrl, victim2);
        bool rejected49 = EnemyMedicController.IsCallRejected(victim2, medicCtrl);
        var fRejects = typeof(EnemyMedicController).GetField("s_callRejects", BindingFlags.Static | BindingFlags.NonPublic);
        var rejectsDict = fRejects != null ? fRejects.GetValue(null) as System.Collections.IDictionary : null;
        float rejectWindow = -1f;
        if (rejectsDict != null && rejectsDict.Contains(victim2))
        {
            var inner = rejectsDict[victim2] as System.Collections.IDictionary;
            if (inner != null && inner.Contains(medicCtrl)) rejectWindow = (float)inner[medicCtrl] - Time.time;
        }
        rejectOk = !accepted49 && rejected49 && rejectWindow > 4.0f && rejectWindow <= 5.2f;
        Check("F4.9 a refused call arms a 5s (call, medic) reject window [accepted=" + accepted49
                + " rejected=" + rejected49 + " window=" + rejectWindow.ToString("F2") + "s]", rejectOk);

        // The medic is idle again, yet the Runner must still skip it and pick the alternate medic.
        SetF(medicCtrl, "victim", null);
        SetF(medicCtrl, "phase", MedicPhaseOf("Idle"));
        var picked49 = mPickMedic.Invoke(rescue, new object[] { victim2 }) as EnemyMedicController;
        alternateOk = picked49 != null && picked49 != medicCtrl && picked49 == medic2Ctrl;
        Check("F4.10 with a live reject the Runner nominates the alternate medic instead of looping [picked="
                + (picked49 != null ? picked49.name : "null") + " rejectedMedic=" + medicCtrl.name + "]",
            alternateOk);

        // Expiry: past the window the reject is dropped and the same medic becomes eligible again.
        if (rejectsDict != null && rejectsDict.Contains(victim2))
        {
            var inner = rejectsDict[victim2] as System.Collections.IDictionary;
            if (inner != null) inner[medicCtrl] = Time.time - 0.5f;
        }
        rejectExpiredOk = !EnemyMedicController.IsCallRejected(victim2, medicCtrl);
        var pickedAfter = mPickMedic.Invoke(rescue, new object[] { victim2 }) as EnemyMedicController;
        // Both medics are eligible again once the reject expires; PickMedicFor returns the nearest.
        float dM1After = Vector3.Distance(medic.transform.position, victim2.transform.position);
        float dM2After = medic2 != null ? Vector3.Distance(medic2.transform.position, victim2.transform.position) : float.MaxValue;
        EnemyMedicController expectedAfter = dM1After <= dM2After ? medicCtrl : medic2Ctrl;
        Check("F4.11 reject window expires and the medic becomes eligible again [isRejected="
                + EnemyMedicController.IsCallRejected(victim2, medicCtrl) + " picked="
                + (pickedAfter != null ? pickedAfter.name : "null") + " expected="
                + (expectedAfter != null ? expectedAfter.name : "null")
                + " d1=" + dM1After.ToString("F1") + " d2=" + dM2After.ToString("F1") + "]",
            rejectExpiredOk && pickedAfter != null && pickedAfter == expectedAfter);

        EnemyMedicController.ClearCallRejects();
        clearOk = !EnemyMedicController.IsCallRejected(victim2, medicCtrl);
        Check("F4.12 ClearCallRejects wipes the static table and the medic cap stays at 2 [cleared=" + clearOk
                + " activeMedics=" + EnemyMedicController.ActiveMedicCount
                + " max=" + EnemyMedicController.MaxActiveMedics + "]",
            clearOk && EnemyMedicController.MaxActiveMedics == 2 && EnemyMedicController.ActiveMedicCount == 2);

        v2Status.KhoiPhucGayChan();
        victim2.RescueBusy = false;
        victim2.RescueTick = null;
        if (v2Agent != null && v2Agent.isOnNavMesh)
        {
            NavMeshHit nhV2b;
            if (NavMesh.SamplePosition(rescuer.transform.position, out nhV2b, 6f, NavMesh.AllAreas)) v2Agent.Warp(nhV2b.position);
        }
    }
    else
    {
        Check("F4.9 a refused call arms a 5s (call, medic) reject window (no 2nd victim)", false);
        Check("F4.10 with a live reject the Runner nominates the alternate medic (no 2nd victim)", false);
        Check("F4.11 reject window expires and the medic becomes eligible again (no 2nd victim)", false);
        Check("F4.12 ClearCallRejects wipes the static table and the medic cap stays at 2 (no 2nd victim)", false);
    }
    SetF(medicCtrl, "victim", null);
    SetF(medicCtrl, "phase", MedicPhaseOf("Idle"));
    ResetMedicCooldowns();
    // victim2 was taken out of the disabled list for these cases: put it back to sleep.
    if (victim2 != null && !victim2.IsDead && victim2.enabled) victim2.enabled = false;

    // =====================================================================================
    // UPGRADE 5.1-5.2: anti cursor hijack (no Enemy*.cs cursor writes; camera writes once in Start)
    // =====================================================================================
    string[] csFiles = System.IO.Directory.GetFiles("Assets/Script_Pugatory", "*.cs", System.IO.SearchOption.AllDirectories);
    var cursorWriteHits = new List<string>();
    foreach (var f in csFiles)
    {
        string[] lines = System.IO.File.ReadAllLines(f);
        for (int i = 0; i < lines.Length; i++)
        {
            string t = lines[i].Trim();
            if (t.StartsWith("//")) continue;
            if (System.Text.RegularExpressions.Regex.IsMatch(t, @"Cursor\.(lockState|visible)\s*="))
            {
                cursorWriteHits.Add(System.IO.Path.GetFileName(f) + ":" + (i + 1) + " " + t);
            }
        }
    }
    Diag("F5.1 cursor write sites (" + cursorWriteHits.Count + "): " + string.Join(" ; ", cursorWriteHits));
    bool enemyWritesCursor = cursorWriteHits.Any(h => h.StartsWith("Enemy"));
    string camSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/Movement/IronStormCamera.cs");
    int camStartIdx = camSrc.IndexOf("private void Start()");
    int camUpdateIdx = camSrc.IndexOf("private void Update()");
    string camStartBody = (camStartIdx >= 0 && camUpdateIdx > camStartIdx) ? camSrc.Substring(camStartIdx, camUpdateIdx - camStartIdx) : "";
    string camPerFrameRaw = camUpdateIdx >= 0 ? camSrc.Substring(camUpdateIdx) : "";
    // Strip // comments so the guardrail comment ("Khong dong toi Cursor.*") is not read as a write.
    string camPerFrameBody = string.Join("\n", camPerFrameRaw.Split('\n').Select(l =>
    {
        int cut = l.IndexOf("//", StringComparison.Ordinal);
        return cut >= 0 ? l.Substring(0, cut) : l;
    }));
    int camWrites = System.Text.RegularExpressions.Regex.Matches(camSrc, @"Cursor\.(lockState|visible)\s*=").Count;
    int camStartWrites = System.Text.RegularExpressions.Regex.Matches(camStartBody, @"Cursor\.(lockState|visible)\s*=").Count;
    bool camPerFrameWrites = System.Text.RegularExpressions.Regex.IsMatch(camPerFrameBody, @"Cursor\.");
    var camComp = UnityEngine.Object.FindFirstObjectByType<IronStormCamera>();
    var cursorNowLock = Cursor.lockState; var cursorNowVis = Cursor.visible;
    await Task.Delay(350);
    bool cursorStable = Cursor.lockState == cursorNowLock && Cursor.visible == cursorNowVis;
    bool cursorUnchanged = Cursor.lockState == savedLock && Cursor.visible == savedVis;
    Check("F5.1 no Enemy*.cs touches Cursor and cursor state stays stable during the run [enemyWrites="
            + enemyWritesCursor + " cursor=" + Cursor.lockState + "/" + Cursor.visible
            + " saved=" + savedLock + "/" + savedVis + " stable=" + cursorStable + "]",
        !enemyWritesCursor && cursorStable && cursorUnchanged);
    Diag("F5.2 camera=" + (camComp != null ? camComp.name + " enabled=" + camComp.enabled : "not-in-scene")
        + " writes=" + camWrites + " inStart=" + camStartWrites + " perFrame=" + camPerFrameWrites);
    Check("F5.2 camera writes Cursor only once in Start and never per frame [writes=" + camWrites
            + " inStart=" + camStartWrites + " perFrame=" + camPerFrameWrites
            + " cameraInScene=" + (camComp != null) + "]",
        camWrites == 2 && camStartWrites == 2 && !camPerFrameWrites);

    // =====================================================================================
    // UPGRADE 6.1-6.3: regression guards for Fix 1-3 after the upgrade
    // =====================================================================================
    // Reset the medic channel state before asserting the idle beacon contract: a mid-channel
    // snapshot left behind by an earlier section must not be read as an idle regression.
    if (medicCtrl != null)
    {
        SetF(medicCtrl, "victim", null);
        SetF(medicCtrl, "phase", MedicPhaseOf("Idle"));
        if (medicCtrl.enabled) { medicCtrl.enabled = false; medicCtrl.enabled = true; }
        victim.RescueBusy = false;
        victim.RescueTick = null;
        await Task.Delay(60);
    }
    var medicSceneRenderers6 = medics(medic.gameObject);
    Check("F6.1 Fix 1 still intact: 4 medic meshes on both scene medics, beacon hidden while idle [renderers="
            + medicSceneRenderers6.Length + "/" + medics(medic2.gameObject).Length
            + " beaconVisible=" + medicCtrl.ChannelIndicatorVisible + "]",
        medicSceneRenderers6.Length == 4 && medics(medic2.gameObject).Length == 4
        && !medicCtrl.ChannelIndicatorVisible && !medicCtrl.IsChanneling);

    vStatus.KhoiPhucGayChan();
    SetF(victimHealth, "mauHienTai", victimHealth.MauToiDa);
    if (!victim.enabled && !victim.IsDead) victim.enabled = true;
    await Task.Delay(120);
    bool lockOffBefore = !vStatus.DangKhoaDiChuyen && vStatus.HeSoTocDoHienTai > 0.9f;
    vStatus.ApDungGayChan();
    await Task.Delay(120);
    bool lockOn = vStatus.DangKhoaDiChuyen && vStatus.DangBiGayChan
        && Mathf.Approximately(vStatus.HeSoTocDoHienTai, 0f)
        && (vAgent == null || !vAgent.enabled || (vAgent.isStopped && Mathf.Approximately(vAgent.speed, 0f)));
    vStatus.KhoiPhucGayChan();
    await Task.Delay(120);
    bool lockReleased = !vStatus.DangKhoaDiChuyen && vStatus.HeSoTocDoHienTai > 0.9f;
    Check("F6.2 Fix 2 still intact: single authority locks then releases stun/cripple [before=" + lockOffBefore
            + " locked=" + lockOn + " released=" + lockReleased
            + " factor=" + vStatus.HeSoTocDoHienTai.ToString("F2") + " crippled=" + vStatus.DangBiGayChan + "]",
        lockOffBefore && lockOn && lockReleased);

    string banterSrc6 = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyIdleBanterController.cs");
    bool banterNoAnimator = banterSrc6.Split('\n').Any(l =>
    {
        var t = l.Trim();
        return !t.StartsWith("//") && System.Text.RegularExpressions.Regex.IsMatch(t, @"\bAnimator\b");
    }) == false;
    Check("F6.3 Fix 3 still intact: banter controller alive, 50/50 roll, code-only cue [instance="
            + (banter != null) + " roll=" + EnemyIdleBanterController.DefaultBanterRollChance.ToString("F2")
            + " noAnimator=" + banterNoAnimator + "]",
        banter != null && Mathf.Approximately(EnemyIdleBanterController.DefaultBanterRollChance, 0.5f) && banterNoAnimator);

    // =====================================================================================
    // FIX 4 - report/static audits
    // =====================================================================================
    string bodySrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/Health_damge_system/EnemyBodyStatusEffect.cs");
    Check("F4.1 single authority: HeSoTocDoHienTai returns 0 for stun OR cripple; DangKhoaDiChuyen combines both",
        bodySrc.Contains("DangKhoaDiChuyen => dangBiChoang || dangBiGayChan")
        && bodySrc.Contains("if (dangBiChoang || dangBiGayChan)"));
    string rescueSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyCrippledRescueController.cs");
    Check("F4.2 only EnemyMedicController calls KhoiPhucGayChan (rescue never does)",
        !rescueSrc.Contains("KhoiPhucGayChan") && bodySrc.Contains("public void KhoiPhucGayChan"));
    string medicSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyMedicController.cs");
    Check("F4.3 medic controller owns the only restore call", medicSrc.Contains("status.KhoiPhucGayChan()"));
}
catch (Exception ex)
{
    sb.AppendLine("EXCEPTION " + ex);
    Check("unexpected exception", false);
}
finally
{
    try
    {
        SetF(medicCtrl, "channelDuration", origChannel);
        SetF(medicCtrl, "coverPauseGrace", origGrace);
        if (medicCtrl.enabled) { medicCtrl.enabled = false; medicCtrl.enabled = true; }
    }
    catch { }
    try
    {
        victimStatus.KhoiPhucGayChan();
        SetF(victimHealth, "mauHienTai", origHp);
        if (origCrippled) victimStatus.ApDungGayChan();
    }
    catch { }
    victim.RescueBusy = false;
    victim.RescueTick = null;
    medic.enabled = true;
    medicCtrl.enabled = true;
    foreach (var e in allScene)
    {
        if (e == null) continue;
        e.RescueTick = null;
        e.RescueBusy = false;
        if (!e.enabled && !e.IsDead) e.enabled = true;
    }
    if (rescue != null) rescue.enabled = rescueWasEnabled;
    foreach (var hr in savedHeal) if (hr != null) hr.enabled = true;
    foreach (var wc in savedClimb) if (wc != null) wc.enabled = true;
    foreach (var m in savedMates) if (m != null) m.enabled = true;
    Cursor.lockState = savedLock;
    Cursor.visible = savedVis;
    Time.timeScale = savedTimeScale > 0f ? savedTimeScale : 1f;
    if (playerHealth != null) SetF(playerHealth, "thoiGianBatTuSauTrungDon", origPlayerInvuln);
    if (player != null) player.transform.position = savedPlayerPos;
    sb.AppendLine("RESTORED enemies=" + disabled.Count + " rescue=" + rescueWasEnabled + " cursor=" + savedLock + "/" + savedVis);
}
sb.AppendLine("SUMMARY pass=" + pass + " fail=" + fail);
return sb.ToString();
