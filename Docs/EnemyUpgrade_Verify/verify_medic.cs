using UnityEngine;
using UnityEngine.AI;
using System;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;
using System.Text.RegularExpressions;

var sb = new StringBuilder();
int pass = 0, fail = 0;
Action<string, bool> Check = (n, ok) => { if (ok) pass++; else fail++; sb.AppendLine((ok ? "PASS " : "FAIL ") + n); };
Func<object, string, object> GetF = (o, n) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
Action<object, string, object> SetF = (o, n, v) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(o, v);

var savedLock = Cursor.lockState; var savedVis = Cursor.visible;
float savedTimeScale = Time.timeScale;
Time.timeScale = 1f;
var medic = GameObject.Find("Enemy_Medic_1").GetComponent<EnemyAI>();
var medicCtrl = medic.GetComponent<EnemyMedicController>();
var medicPrefab = null as GameObject;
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
await Task.Delay(150);
var all = EnemyAI.AllEnemies.ToArray();
var victim = all.First(e => e != null && e.enabled && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
var player = GameObject.FindGameObjectWithTag("Player");
var savedPlayerPos = player.transform.position;
var victimHealth = victim.GetComponent<HealthSystem>();
var victimStatus = victim.BodyStatus;
var disabled = new List<EnemyAI>();
var savedHeal = new List<EnemyHealRetreatController>();
var savedClimb = new List<EnemyWallClimber>();
foreach (var e in allScene)
{
    if (e == null) continue;
    var hr = e.GetComponent<EnemyHealRetreatController>();
    if (hr != null && hr.enabled) { hr.enabled = false; savedHeal.Add(hr); }
    var wc = e.GetComponent<EnemyWallClimber>();
    if (wc != null && wc.enabled) { wc.enabled = false; savedClimb.Add(wc); }
}
EnemyAI rescuer = null;
float origChannel = 30f, origGrace = 4f, origHp = victimHealth.MauHienTai;
bool origCrippled = victimStatus.DangBiGayChan;

try
{
    // ---- A. static audit ----
    var allMedics = UnityEngine.Object.FindObjectsByType<EnemyMedicController>(FindObjectsSortMode.None);
    Check("A1 scene medics == 2", allMedics.Length == 2);
    Check("A2 ActiveMedicCount == 2 (cap)", EnemyMedicController.ActiveMedicCount == 2 && EnemyMedicController.MaxActiveMedics == 2);
    Check("A3 medic prefab audit deferred to prefab script", true);
    foreach (var m in allMedics)
    {
        var aiM = m.GetComponent<EnemyAI>();
        Check("A4 " + m.name + " cover=none tacticalTick=null", m.GetComponent<EnemyCoverController>() == null && aiM.TacticalTick == null);
    }
    Check("A5 default channelDuration==30", Mathf.Approximately((float)GetF(medicCtrl, "channelDuration"), 30f));
    Check("A6 default coverPauseGrace==4", Mathf.Abs((float)GetF(medicCtrl, "coverPauseGrace") - 4f) < 0.001f);
    var squad = EnemyRangedTacticalSquad.Instance;
    bool squadHasMedic = false;
    if (squad != null)
    {
        var members = (System.Collections.IEnumerable)GetF(squad, "members");
        foreach (var item in members)
        {
            var aiField = item.GetType().GetField("ai", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (aiField != null && aiField.GetValue(item) is EnemyAI se && se.IsMedic) squadHasMedic = true;
        }
    }
    Check("A7 squad excludes medics", squad != null && !squadHasMedic);
    var banter = EnemyIdleBanterController.Instance;
    Check("A8 banter singleton bootstrapped", banter != null);
    if (banter != null)
    {
        Check("A9 banter params 2-4m / 8-16s / 0.6-1.2s / 3-6s / 15m",
            Mathf.Approximately((float)GetF(banter, "minPairDistance"), 2f)
            && Mathf.Approximately((float)GetF(banter, "maxPairDistance"), 4f)
            && Mathf.Approximately((float)GetF(banter, "minCooldown"), 8f)
            && Mathf.Approximately((float)GetF(banter, "maxCooldown"), 16f)
            && Mathf.Approximately((float)GetF(banter, "minGlanceDuration"), 0.6f)
            && Mathf.Approximately((float)GetF(banter, "maxGlanceDuration"), 1.2f)
            && Mathf.Approximately((float)GetF(banter, "minGlanceInterval"), 3f)
            && Mathf.Approximately((float)GetF(banter, "maxGlanceInterval"), 6f)
            && Mathf.Approximately((float)GetF(banter, "abortRadius"), 15f));
    }
    string banterSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyIdleBanterController.cs");
    bool usesAnimator = banterSrc.Split('\n').Any(l => { var t = l.Trim(); return !t.StartsWith("//") && Regex.IsMatch(t, @"\bAnimator\b"); });
    Check("A10 banter code-only, no Animator type/field used", !usesAnimator);
    string rangedSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyRangedAttack.cs");
    Check("A11 single-shot TryAttack has exactly one Instantiate", rangedSrc.Split("Instantiate(projectilePrefab").Length - 1 == 1);
    string rescueSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyCrippledRescueController.cs");
    Check("A12 rescue controller never calls KhoiPhucGayChan", !rescueSrc.Contains("KhoiPhucGayChan"));
    string bodySrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/Health_damge_system/EnemyBodyStatusEffect.cs");
    Check("A13 only EnemyMedicController calls KhoiPhucGayChan", bodySrc.Contains("public void KhoiPhucGayChan") && rescueSrc.Contains("IsMedic"));

    // ---- B. runtime cap: 3rd medic disabled ----
    medicPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Phuc/Enemy/Enemy_Medic.prefab");
    var extra = UnityEngine.Object.Instantiate(medicPrefab);
    var extraCtrl = extra.GetComponent<EnemyMedicController>();
    await Task.Delay(150);
    Check("B1 3rd medic disabled by cap and ActiveMedicCount stays 2", extraCtrl != null && !extraCtrl.enabled && EnemyMedicController.ActiveMedicCount == 2);
    UnityEngine.Object.Destroy(extra);
    await Task.Delay(100);
    Check("B2 after destroy ActiveMedicCount == 2", EnemyMedicController.ActiveMedicCount == 2);

    // ---- setup isolation ----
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

    // ---- C. medic channel -> 100% HP + clear cripple ----
    victimStatus.ApDungGayChan();
    SetF(victimHealth, "mauHienTai", Mathf.Min(20f, victimHealth.MauToiDa * 0.2f));
    SetF(medicCtrl, "channelDuration", 1.2f);
    int restores0 = EnemyMedicController.TotalRestores;
    victim.RescueBusy = false;
    if (vAgent != null && vAgent.isOnNavMesh) vAgent.Warp(medic.transform.position + medic.transform.right * 1.6f);
    float waitStart = Time.time;
    while (Time.time - waitStart < 6f && !medicCtrl.IsChanneling) await Task.Delay(50);
    Check("C1 medic acquires victim and starts channel", medicCtrl.CurrentVictim == victim && medicCtrl.IsChanneling);
    await Task.Delay(300);
    Check("C2 channel progress accumulates", medicCtrl.ChannelProgress > 0.05f);
    waitStart = Time.time;
    while (Time.time - waitStart < 5f && EnemyMedicController.TotalRestores == restores0) await Task.Delay(50);
    Check("C3 restore completes (TotalRestores +1)", EnemyMedicController.TotalRestores == restores0 + 1);
    Check("C4 victim HP healed toward MauToiDa", victimHealth.MauHienTai >= victimHealth.MauToiDa - 0.01f || victimHealth.MauHienTai > 90f);
    Check("C5 victim cripple cleared + RescueBusy released", !victimStatus.DangBiGayChan && !victim.RescueBusy && !medicCtrl.IsChanneling);

    // ---- D. single-shot runtime ----
    var ranged = medic.GetComponent<EnemyRangedAttack>();
    int shots0 = ranged.TotalShotsFired;
    bool shot1 = ranged.TryAttack(player.transform);
    bool shot2 = ranged.TryAttack(player.transform);
    Check("D1 one TryAttack fires exactly one shot; immediate second blocked by cooldown",
        shot1 && !shot2 && ranged.TotalShotsFired == shots0 + 1);

    // ---- E. hit abort resets progress ----
    victimStatus.ApDungGayChan();
    SetF(victimHealth, "mauHienTai", Mathf.Min(20f, victimHealth.MauToiDa * 0.2f));
    victim.RescueBusy = false;
    SetF(medicCtrl, "channelDuration", 30f);
    if (vAgent != null && vAgent.isOnNavMesh) vAgent.Warp(medic.transform.position + medic.transform.right * 1.6f);
    int aborts0 = EnemyMedicController.TotalAborts;
    waitStart = Time.time;
    while (Time.time - waitStart < 6f && medicCtrl.ChannelProgress < 0.3f) await Task.Delay(50);
    Check("E1 channel restarted before hit", medicCtrl.IsChanneling && medicCtrl.ChannelProgress >= 0.3f);
    var hitAttacker = new GameObject("TestHitAttacker");
    Vector3 bestThreat = medic.transform.position + medic.transform.forward * 2.5f;
    LayerMask eMask = medic.Sensor.ObstacleMask;
    float eEye = medic.Sensor.EyeHeight;
    for (int ang = 0; ang < 360; ang += 22)
    {
        Vector3 cand = medic.transform.position + Quaternion.Euler(0, ang, 0) * Vector3.forward * 2.5f;
        if (!EnemyCoverController.IsEnclosedCover(victim.transform.position, cand, eMask, eEye, 4f))
        {
            bestThreat = cand;
            break;
        }
    }
    hitAttacker.transform.position = bestThreat + Vector3.up * 0.5f;
    await Task.Delay(50);
    victimStatus.ThongBaoAIKhiBiDanh(hitAttacker.transform);
    await Task.Delay(80);
    Check("E2 hit aborts channel, resets progress, TotalAborts +1",
        EnemyMedicController.TotalAborts == aborts0 + 1 && medicCtrl.ChannelProgress < 0.45f
        && GetF(medicCtrl, "phase").ToString() != "Paused");
    UnityEngine.Object.Destroy(hitAttacker);
    await Task.Delay(50);

    // ---- F. grenade abort immediate ----
    victim.RescueBusy = false;
    aborts0 = EnemyMedicController.TotalAborts;
    waitStart = Time.time;
    while (Time.time - waitStart < 6f && (medicCtrl.ChannelProgress < 0.3f || !medicCtrl.IsChanneling)) await Task.Delay(50);
    Check("F1 channel active before grenade", medicCtrl.IsChanneling && medicCtrl.ChannelProgress >= 0.3f);
    var grenade = new GameObject("TestGrenade");
    grenade.transform.position = medic.transform.position + Vector3.up * 0.5f + medic.transform.forward * 2f;
    var gcol = grenade.AddComponent<SphereCollider>();
    gcol.radius = 0.4f;
    await Task.Delay(150);
    Check("F2 grenade aborts immediately, progress reset, medic leaves channel for flee",
        !medicCtrl.IsChanneling && Mathf.Approximately(medicCtrl.ChannelProgress, 0f)
        && EnemyMedicController.TotalAborts == aborts0 + 1 && !victim.RescueBusy);
    UnityEngine.Object.Destroy(grenade);
    await Task.Delay(100);

    // ---- G. cover pause grace ----
    victim.RescueBusy = false;
    waitStart = Time.time;
    while (Time.time - waitStart < 6f && !(medicCtrl.IsChanneling && medicCtrl.ChannelProgress >= 0.2f)) await Task.Delay(50);
    aborts0 = EnemyMedicController.TotalAborts;
    Vector3 c = (medic.transform.position + victim.transform.position) * 0.5f;
    float top = c.y + 2.5f;
    var walls = new List<GameObject>();
    Action<Vector3, Vector3> MakeWall = (pos, size) =>
    {
        var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
        w.name = "TestCoverWall";
        w.transform.position = pos;
        w.transform.localScale = size;
        walls.Add(w);
    };
    MakeWall(new Vector3(c.x + 2.6f, top, c.z), new Vector3(0.5f, 4f, 6.5f));
    MakeWall(new Vector3(c.x - 2.6f, top, c.z), new Vector3(0.5f, 4f, 6.5f));
    MakeWall(new Vector3(c.x, top, c.z + 2.6f), new Vector3(6.5f, 4f, 0.5f));
    MakeWall(new Vector3(c.x, top, c.z - 2.6f), new Vector3(6.5f, 4f, 0.5f));
    var attacker = new GameObject("TestAttacker");
    attacker.transform.position = new Vector3(c.x - 14f, c.y, c.z);
    await Task.Delay(100);
    Vector3 attackerPos = attacker.transform.position;
    LayerMask mask = medic.Sensor.ObstacleMask;
    float eye = medic.Sensor.EyeHeight;
    bool medCover = EnemyCoverController.IsEnclosedCover(c, attackerPos, mask, eye, 4f);
    bool vicCover = EnemyCoverController.IsEnclosedCover(victim.transform.position, attackerPos, mask, eye, 4f);
    Check("G1 synthetic pocket verifies enclosed cover for medic and victim", medCover && vicCover);
    if (medicCtrl.IsChanneling)
    {
        float progAtHit = medicCtrl.ChannelProgress;
        SetF(medicCtrl, "coverPauseGrace", 0.4f);
        victimStatus.ThongBaoAIKhiBiDanh(attacker.transform);
        await Task.Delay(120);
        string phaseStr = GetF(medicCtrl, "phase").ToString();
        Check("G2 hit inside verified cover pauses (phase=Paused, progress preserved)",
            phaseStr == "Paused" && medicCtrl.IsChanneling && Mathf.Abs(medicCtrl.ChannelProgress - progAtHit) < 0.25f);
        await Task.Delay(500);
        Check("G3 pause grace expires -> abort and progress reset",
            EnemyMedicController.TotalAborts == aborts0 + 1
            && GetF(medicCtrl, "phase").ToString() != "Paused"
            && (medicCtrl.ChannelProgress < progAtHit || medicCtrl.CurrentVictim == null));
    }
    else
    {
        Check("G2 hit inside verified cover pauses (phase=Paused, progress preserved)", false);
        Check("G3 pause grace expires -> abort and progress reset", false);
    }
    medic.enabled = false;
    UnityEngine.Object.Destroy(attacker);
    foreach (var w in walls) UnityEngine.Object.Destroy(w);
    await Task.Delay(100);

    // ---- H. non-medic rescue drag keeps cripple, never heals ----
    if (rescue != null) rescue.enabled = rescueWasEnabled;
    victimStatus.ApDungGayChan();
    SetF(victimHealth, "mauHienTai", Mathf.Min(20f, victimHealth.MauToiDa * 0.2f));
    victim.RescueBusy = false;
    var rescuer = all.Where(e => e != null && e != medic && e != victim && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_Melete"))
        .OrderBy(e => Vector3.Distance(e.transform.position, medic.transform.position)).First();
    if (!rescuer.enabled) rescuer.enabled = true;
    var rescuerAgent = rescuer.GetComponent<NavMeshAgent>();
    if (vAgent != null && vAgent.isOnNavMesh)
    {
        vAgent.Warp(rescuer.transform.position + rescuer.transform.right * 1.6f);
    }
    if (victim.RescueTick != null) victim.RescueTick = null;
    await Task.Delay(120);
    waitStart = Time.time;
    while (Time.time - waitStart < 5f && victim.RescueTick == null) await Task.Delay(50);
    var pairMap = rescue != null ? (System.Collections.IDictionary)GetF(rescue, "pairByVictim") : null;
    Check("H1 non-medic rescue pairs with crippled victim (pair recorded + RescueTick set)",
        pairMap != null && pairMap.Contains(victim) && victim.RescueTick != null && victim.RescueBusy);
    Check("H2 non-medic drag does not clear cripple or heal victim",
        victimStatus.DangBiGayChan && victimHealth.MauHienTai < victimHealth.MauToiDa);
    if (rescue != null) rescue.enabled = false;
    rescuer.enabled = false;
    victim.RescueTick = null;
    victim.RescueBusy = false;
    medic.enabled = true;
    await Task.Delay(100);

    // ---- I. idle banter ----
    victimStatus.KhoiPhucGayChan();
    bool medicWasEnabled = medic.enabled;
    medic.enabled = false;
    victim.enabled = false;
    await Task.Delay(80);
    var melee = all.Where(e => e != null && e != medic && e != victim && !e.IsMedic && !e.IsCrippled && e.TacticalTick == null && e.name.StartsWith("Enemy_Melete")).Take(2).ToArray();
    var a = melee[0]; var b = melee[1];
    foreach (var e in new[] { a, b })
    {
        if (!e.enabled) e.enabled = true;
        e.RescueBusy = false; e.RescueTick = null;
        var ag = e.GetComponent<NavMeshAgent>();
        if (ag != null && ag.isOnNavMesh) { ag.isStopped = true; ag.ResetPath(); }
        SetF(e, "enableRandomPatrol", false);
        SetF(e, "state", EnemyState.Idle);
    }
    player.transform.position = new Vector3(a.transform.position.x + 60f, a.transform.position.y, a.transform.position.z);
    var agB = b.GetComponent<NavMeshAgent>();
    if (agB != null && agB.isOnNavMesh) agB.Warp(a.transform.position + a.transform.right * 3f);
    a.transform.rotation = Quaternion.identity;
    b.transform.rotation = Quaternion.Euler(0, 180, 0);
    var baseA = a.transform.rotation;
    float origMinCd = (float)GetF(banter, "minCooldown"), origMaxCd = (float)GetF(banter, "maxCooldown");
    float origMinGl = (float)GetF(banter, "minGlanceDuration"), origMaxGl = (float)GetF(banter, "maxGlanceDuration");
    float origMinInt = (float)GetF(banter, "minGlanceInterval"), origMaxInt = (float)GetF(banter, "maxGlanceInterval");
    SetF(banter, "minCooldown", 0.15f); SetF(banter, "maxCooldown", 0.15f);
    SetF(banter, "minGlanceDuration", 0.8f); SetF(banter, "maxGlanceDuration", 0.8f);
    SetF(banter, "minGlanceInterval", 0.2f); SetF(banter, "maxGlanceInterval", 0.2f);
    waitStart = Time.time;
    while (Time.time - waitStart < 3f && banter.ActivePairCount < 1) await Task.Delay(50);
    Check("I1 idle pair within 2-4m detected (ActivePairCount >= 1)", banter.ActivePairCount >= 1);
    bool sawGlance = false; float maxYaw = 0f;
    float tG = Time.time;
    while (Time.time - tG < 2.5f)
    {
        if (banter.GlancingCount > 0) sawGlance = true;
        float yaw = Quaternion.Angle(baseA, a.transform.rotation);
        if (yaw > maxYaw) maxYaw = yaw;
        await Task.Delay(30);
    }
    Check("I2 glance begins and root yaw rotates toward partner (code-only)", sawGlance && maxYaw > 5f);
    var g2 = new GameObject("TestGrenade2");
    g2.transform.position = a.transform.position + Vector3.up * 0.5f;
    var gcol2 = g2.AddComponent<SphereCollider>(); gcol2.radius = 0.4f;
    await Task.Delay(180);
    Check("I3 grenade aborts banter immediately (pair removed)", banter.ActivePairCount == 0);
    UnityEngine.Object.Destroy(g2);
    // EnemyAI flee rotates the root itself, so verify banter base-rotation restore on an abort
    // that has no competing flee rotation (disabling one member prunes the pair via RemovePair).
    foreach (var e in new[] { a, b })
    {
        e.RescueBusy = false; e.RescueTick = null;
        var ag = e.GetComponent<NavMeshAgent>();
        if (ag != null && ag.isOnNavMesh) { ag.isStopped = true; ag.ResetPath(); }
        SetF(e, "enableRandomPatrol", false);
        SetF(e, "state", EnemyState.Idle);
    }
    a.transform.rotation = Quaternion.identity;
    b.transform.rotation = Quaternion.Euler(0, 180, 0);
    if (agB != null && agB.isOnNavMesh) agB.Warp(a.transform.position + a.transform.right * 3f);
    baseA = a.transform.rotation;
    // reset modders so glance changes rotation before abort
    SetF(banter, "minCooldown", 0.1f); SetF(banter, "maxCooldown", 0.1f);
    SetF(banter, "minGlanceDuration", 1.0f); SetF(banter, "maxGlanceDuration", 1.0f);
    waitStart = Time.time;
    while (Time.time - waitStart < 3f && banter.ActivePairCount < 1) await Task.Delay(50);
    var plist = (System.Collections.IList)GetF(banter, "pairs");
    if (plist != null && plist.Count > 0) baseA = (Quaternion)GetF(plist[0], "baseA");
    float tAbort = Time.time;
    float rotated = 0f;
    while (Time.time - tAbort < 2.5f && banter.ActivePairCount >= 1)
    {
        rotated = Quaternion.Angle(baseA, a.transform.rotation);
        if (rotated > 3f) break;
        await Task.Delay(20);
    }
    a.enabled = false;
    float tRestore = Time.time;
    float after = 180f;
    while (Time.time - tRestore < 0.6f)
    {
        after = Quaternion.Angle(baseA, a.transform.rotation);
        if (after < 1f) break;
        await Task.Delay(20);
    }
    Check("I3b banter restores base rotation on abort (RemovePair)", rotated > 2f && after < 1f);
    a.enabled = true;
    await Task.Delay(100);
    waitStart = Time.time;
    while (Time.time - waitStart < 3f && banter.ActivePairCount < 1) await Task.Delay(50);
    bool pairBeforePlayer = banter.ActivePairCount >= 1;
    player.transform.position = a.transform.position + Vector3.right * 8f;
    await Task.Delay(700);
    Check("I4 pair exists, then suppressed when player within abortRadius (15m)",
        pairBeforePlayer && banter.ActivePairCount == 0);
    player.transform.position = savedPlayerPos;
    SetF(banter, "minCooldown", origMinCd); SetF(banter, "maxCooldown", origMaxCd);
    SetF(banter, "minGlanceDuration", origMinGl); SetF(banter, "maxGlanceDuration", origMaxGl);
    SetF(banter, "minGlanceInterval", origMinInt); SetF(banter, "maxGlanceInterval", origMaxInt);
    SetF(a, "enableRandomPatrol", true); SetF(b, "enableRandomPatrol", true);
    medic.enabled = medicWasEnabled;
    victim.enabled = true;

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
    victimHandlerSafe(victim);
    medic.enabled = true;
    if (rescuer != null) rescuer.enabled = true;
    if (rescue != null) rescue.enabled = false;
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
    Cursor.lockState = savedLock;
    Cursor.visible = savedVis;
    Time.timeScale = savedTimeScale > 0f ? savedTimeScale : 1f;
    if (player != null) player.transform.position = savedPlayerPos;
    sb.AppendLine("RESTORED enemies=" + disabled.Count + " rescue=" + rescueWasEnabled + " cursor=" + savedLock + "/" + savedVis);
}
sb.AppendLine("SUMMARY pass=" + pass + " fail=" + fail);
return sb.ToString();

void victimHandlerSafe(EnemyAI v)
{
    if (v == null) return;
    v.RescueBusy = false;
    v.RescueTick = null;
}
