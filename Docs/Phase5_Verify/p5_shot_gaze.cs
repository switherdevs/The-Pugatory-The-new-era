// Phase 5 artifact shot: 4 allies with dedicated head/visor nodes aiming at a live combat target.
// The squad is staged in the open, a HARNESS-ONLY camera is placed behind them (IronStormCamera is
// disabled for the shot and restored in finally), two enemies are staged ~13 m ahead with boosted
// HP, and the real Attack order + real head-gaze tick produce the yaw. No cursor state is written.
var sb = new System.Text.StringBuilder();
string outDir = @"D:\unity 3d\Pugatory the new era ultra\Docs\Phase5_Verify\";
string shotPath = outDir + "shot_squad_gaze.png";
sb.AppendLine("=== PHASE 5 ARTIFACT SHOT: HEAD GAZE IN COMBAT ===");
sb.AppendLine("screen=" + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height +
              " | time=" + UnityEngine.Time.time.ToString("0.00"));

var mgr = SquadManager.Instance;
mgr.ResolvePlayer();
var pl = mgr.PlayerTransform;
var cam = UnityEngine.Camera.main;
var isc = UnityEngine.Object.FindFirstObjectByType<IronStormCamera>();
var alive = new System.Collections.Generic.List<SquadTeammate>();
var liveAlive = SquadManager.AliveTeammates;
for (int i = 0; i < liveAlive.Count; i++)
    if (liveAlive[i] != null && !liveAlive[i].IsDead) alive.Add(liveAlive[i]);

var BF = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
var fiAttackEnemy = typeof(SquadTeammate).GetField("attackEnemy", BF);
var fiAllyHealth = typeof(SquadTeammate).GetField("health", BF);
var fiMauHienTai = typeof(HealthSystem).GetField("mauHienTai", BF);
var fiMauToiDa = typeof(HealthSystem).GetField("mauToiDa", BF);
HealthSystem php = pl.GetComponent<HealthSystem>();
if (php == null) php = pl.GetComponentInParent<HealthSystem>();

bool allLatchBefore = SquadManager.AllLatch;
bool scatterBefore = SquadManager.ScatterCombat;
bool iscWasEnabled = isc != null && isc.enabled;
Vector3 camPosBefore = cam.transform.position;
Quaternion camRotBefore = cam.transform.rotation;
SquadCommand[] cmdsBefore = new SquadCommand[alive.Count];
Vector3[] allyPosBefore = new Vector3[alive.Count];
for (int i = 0; i < alive.Count; i++)
{
    cmdsBefore[i] = alive[i].CurrentCommand;
    allyPosBefore[i] = alive[i].transform.position;
}
var all = EnemyAI.AllEnemies;
var enemyHome = new System.Collections.Generic.Dictionary<EnemyAI, Vector3>();
for (int i = 0; i < all.Count; i++)
    if (all[i] != null && !all[i].IsDead) enemyHome[all[i]] = all[i].transform.position;

var chosen = new System.Collections.Generic.List<EnemyAI>();
var origHp = new System.Collections.Generic.List<float>();
var origHpMax = new System.Collections.Generic.List<float>();
// HARNESS PIN (restored in finally): ally agents frozen during the combat window so the staged
// framing survives; the head gaze keeps ticking every frame regardless.
var allyAgents = new System.Collections.Generic.List<UnityEngine.AI.NavMeshAgent>();
var allyAgentWas = new System.Collections.Generic.List<bool>();

try
{
    // Stage the squad in the open, ~16 m ahead of the Player, fanned out to the side so no two
    // capsules overlap on screen.
    Vector3 anchor = pl.position + pl.forward * 16f;
    UnityEngine.AI.NavMeshHit hAnchor;
    if (UnityEngine.AI.NavMesh.SamplePosition(anchor, out hAnchor, 14f, UnityEngine.AI.NavMesh.AllAreas))
        anchor = hAnchor.position;
    Vector3 side = new Vector3(pl.forward.z, 0f, -pl.forward.x);

    for (int i = 0; i < alive.Count; i++)
    {
        SquadTeammate m = alive[i];
        UnityEngine.AI.NavMeshAgent ma = m.GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (ma == null || !ma.isOnNavMesh) continue;
        // Straight lateral line at a single depth. The camera sits BEHIND the squad (perpendicular
        // to this line), so all 4 allies are at the same depth and the 4 overhead HUD plates fan out
        // side by side instead of stacking.
        Vector3 want = anchor + side * ((i - (alive.Count - 1) * 0.5f) * 4.7f);
        UnityEngine.AI.NavMeshHit h;
        if (!UnityEngine.AI.NavMesh.SamplePosition(want, out h, 6f, UnityEngine.AI.NavMesh.AllAreas)) continue;
        ma.Warp(h.position);
    }

    // Two enemies staged to the FRONT-RIGHT of the squad: every head has to yaw to the side, so
    // the amber visor (the head's forward axis) reads in profile from a camera behind the line.
    int placedEnemies = 0;
    for (int i = 0; i < all.Count && placedEnemies < 2; i++)
    {
        EnemyAI e = all[i];
        if (e == null || e.IsDead) continue;
        HealthSystem hp = e.GetComponent<HealthSystem>();
        if (hp == null || hp.DaChet) continue;
        UnityEngine.AI.NavMeshAgent ea = e.GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (ea == null || !ea.isOnNavMesh) continue;
        Vector3 want = anchor + pl.forward * (6.5f + placedEnemies * 2.5f) + side * (10.5f + placedEnemies * 2.0f);
        UnityEngine.AI.NavMeshHit he;
        if (!UnityEngine.AI.NavMesh.SamplePosition(want, out he, 10f, UnityEngine.AI.NavMesh.AllAreas)) continue;
        if (!ea.Warp(he.position)) continue;
        origHp.Add((float)fiMauHienTai.GetValue(hp));
        origHpMax.Add((float)fiMauToiDa.GetValue(hp));
        fiMauToiDa.SetValue(hp, 20000f);
        fiMauHienTai.SetValue(hp, 20000f);
        chosen.Add(e);
        placedEnemies++;
    }

    SquadManager.SetAllLatch(true);
    SquadManager.SetScatterCombat(false);
    mgr.DispatchCommand(SquadCommand.Attack);

    for (int i = 0; i < alive.Count; i++)
    {
        UnityEngine.AI.NavMeshAgent ma = alive[i].GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (ma == null || !ma.isOnNavMesh) continue;
        allyAgents.Add(ma);
        allyAgentWas.Add(ma.isStopped);
    }

    // HARNESS-ONLY camera: behind and slightly above the squad, looking along their facing so the
    // four allies line up side by side and each head's yaw toward the enemies on the right reads
    // clearly (visor = amber marker on the head's forward axis).
    if (isc != null) isc.enabled = false;
    Vector3 camPos = anchor - pl.forward * 9.4f + side * 1.2f + Vector3.up * 2.5f;
    cam.transform.position = camPos;
    cam.transform.rotation = Quaternion.LookRotation((anchor + side * 1.4f + Vector3.up * 1.35f) - camPos);

    int steps = 170;
    for (int s = 0; s < steps; s++)
    {
        await System.Threading.Tasks.Task.Delay(16);
        if (php != null && !php.DaChet) php.HoiMau(php.MauToiDa);
        for (int hi = 0; hi < alive.Count; hi++)
            if (alive[hi] != null && !alive[hi].IsDead) fiAllyHealth.SetValue(alive[hi], alive[hi].MaxHealth);
        for (int ai = 0; ai < allyAgents.Count; ai++)
            if (allyAgents[ai] != null && allyAgents[ai].isOnNavMesh) allyAgents[ai].isStopped = true;
    }

    sb.AppendLine("enemiesStaged=" + chosen.Count + " | alive=" + alive.Count +
                  " | harnessCameraDisabledIronStorm=" + (isc != null));
    int gaze1 = 0;
    for (int i = 0; i < alive.Count; i++)
    {
        SquadTeammate m = alive[i];
        EnemyAI ae = (EnemyAI)fiAttackEnemy.GetValue(m);
        Vector3 sp = cam.WorldToScreenPoint(m.HeadWorldPosition);
        if (m.HeadGazeSource == 1) gaze1++;
        sb.AppendLine("  #" + m.SquadIndex + " " + m.DisplayName +
                      " gazeSrc=" + m.HeadGazeSource +
                      " yaw=" + m.HeadYawDegrees.ToString("0.0") + " pitch=" + m.HeadPitchDegrees.ToString("0.0") +
                      " target=" + (ae != null ? ae.name : "none") +
                      " headScreen=" + sp.ToString("0") +
                      " hasHead=" + m.HasHeadNode);
    }
    sb.AppendLine("alliesWithCombatGaze=" + gaze1 + "/" + alive.Count);

    if (System.IO.File.Exists(shotPath)) System.IO.File.Delete(shotPath);
    UnityEngine.ScreenCapture.CaptureScreenshot(shotPath);
    await System.Threading.Tasks.Task.Delay(600);
    bool wrote = System.IO.File.Exists(shotPath);
    long len = wrote ? new System.IO.FileInfo(shotPath).Length : 0L;
    sb.AppendLine("screenshot=" + (wrote ? "OK " + len + " bytes" : "MISSING") + " path=" + shotPath);
    sb.AppendLine("cursor lock=" + UnityEngine.Cursor.lockState + " visible=" + UnityEngine.Cursor.visible + " (never touched)");
}
finally
{
    if (isc != null) isc.enabled = iscWasEnabled;
    cam.transform.position = camPosBefore;
    cam.transform.rotation = camRotBefore;
    SquadManager.SetScatterCombat(scatterBefore);
    SquadManager.SetAllLatch(allLatchBefore);
    for (int i = 0; i < allyAgents.Count; i++)
    {
        if (allyAgents[i] != null && allyAgents[i].isOnNavMesh) allyAgents[i].isStopped = allyAgentWas[i];
    }
    for (int i = 0; i < chosen.Count; i++)
    {
        if (chosen[i] == null) continue;
        HealthSystem hp = chosen[i].GetComponent<HealthSystem>();
        if (hp != null)
        {
            fiMauToiDa.SetValue(hp, origHpMax[i]);
            fiMauHienTai.SetValue(hp, origHp[i]);
        }
    }
    for (int e = 0; e < all.Count; e++)
    {
        EnemyAI en = all[e];
        if (en == null || en.IsDead) continue;
        if (!enemyHome.ContainsKey(en)) continue;
        UnityEngine.AI.NavMeshAgent ea = en.GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (ea == null || !ea.isOnNavMesh) continue;
        ea.Warp(enemyHome[en]);
    }
    for (int i = 0; i < alive.Count; i++)
    {
        if (alive[i] == null || alive[i].IsDead) continue;
        UnityEngine.AI.NavMeshAgent ma = alive[i].GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (ma != null && ma.isOnNavMesh) ma.Warp(allyPosBefore[i]);
        alive[i].ExecuteCommand(cmdsBefore[i]);
    }
    if (php != null && !php.DaChet) php.HoiMau(php.MauToiDa);
}
System.IO.File.WriteAllText(outDir + "verify_shot_gaze.txt", sb.ToString(), new System.Text.UTF8Encoding(false));
return sb.ToString();
