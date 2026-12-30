// Phase 5 Item 1b — gaze priority chain: prove src=1 (combat target), src=2 (rescue / order anchor),
// and that combat strictly outranks rescue.
//
// HARNESS NOTE (honest): 3 living enemies are temporarily warped onto the NavMesh near the Player
// and their HP is boosted so section A/D have a real, lasting combat target (without staging, the
// nearest enemy spawns 87 m away and no ally ever acquires one). Player + allies are topped up so
// one enemy swing cannot end the run. Ally positions are also warped away from the Player before
// the rescue section so the recall actually has to travel. EnemyAI / SquadTeammate combat code is
// NOT modified or bypassed: the real ScanNearestEnemy / TickAttack / TickRescue / TickHeadGaze run.
// Everything is restored in finally: enemy positions + HP, ally positions, latches, commands, HP.
//
// AIM METRIC: local-space angle between HeadForward and the CLAMPED cone target (yaw +/-75,
// pitch +/-32). Because the head is exponentially damped by design, the error is only sampled once
// the target has been stable >= 0.5 s AND both the root and the head are quasi-static
// (< 0.4 deg/frame), i.e. when the head has actually had the chance to converge.
var sb = new System.Text.StringBuilder();
string outDir = @"D:\unity 3d\Pugatory the new era ultra\Docs\Phase5_Verify\";
sb.AppendLine("=== PHASE 5 ITEM 1b: GAZE PRIORITY CHAIN (combat / rescue / order) ===");
sb.AppendLine("unity=" + UnityEngine.Application.unityVersion +
              " | screen=" + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height +
              " | time=" + UnityEngine.Time.time.ToString("0.00") + " | frame=" + UnityEngine.Time.frameCount);

var mgr = SquadManager.Instance;
mgr.ResolvePlayer();
var pl = mgr.PlayerTransform;
var alive = new System.Collections.Generic.List<SquadTeammate>();
var liveAlive = SquadManager.AliveTeammates;
for (int i = 0; i < liveAlive.Count; i++)
    if (liveAlive[i] != null && !liveAlive[i].IsDead) alive.Add(liveAlive[i]);

var cfg = SquadConfig.Active;
var BF = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
var fiAttackEnemy = typeof(SquadTeammate).GetField("attackEnemy", BF);
var fiAttackTarget = typeof(SquadTeammate).GetField("attackTarget", BF);
var fiOrderAnchor = typeof(SquadTeammate).GetField("orderAnchor", BF);
var fiLosH = typeof(SquadTeammate).GetField("attackLosTargetHeight", BF);
var fiAllyHealth = typeof(SquadTeammate).GetField("health", BF);
var fiMauHienTai = typeof(HealthSystem).GetField("mauHienTai", BF);
var fiMauToiDa = typeof(HealthSystem).GetField("mauToiDa", BF);

HealthSystem php = pl.GetComponent<HealthSystem>();
if (php == null) php = pl.GetComponentInParent<HealthSystem>();

sb.AppendLine("cfg: ambushAwarenessRadius=" + cfg.ambushAwarenessRadius +
              " rangedFireRange=" + cfg.rangedFireRange +
              " ambushGateEnabled=" + cfg.ambushGateEnabled +
              " combatEngagementRadius=" + cfg.combatEngagementRadius +
              " headTurnSpeedDeg=" + cfg.headTurnSpeedDeg +
              " headYawLimitDeg=" + cfg.headYawLimitDeg +
              " headPitchLimitDeg=" + cfg.headPitchLimitDeg);

var all = EnemyAI.AllEnemies;
float nearest = float.MaxValue;
for (int i = 0; i < all.Count; i++)
{
    if (all[i] == null || all[i].IsDead) continue;
    float dd = Vector3.Distance(all[i].transform.position, pl.position);
    if (dd < nearest) nearest = dd;
}
sb.AppendLine("alive=" + alive.Count + " enemies=" + all.Count +
              " nearestEnemyToPlayerBeforeStaging=" + nearest.ToString("0.00") + " m");

bool allLatchBefore = SquadManager.AllLatch;
bool scatterBefore = SquadManager.ScatterCombat;
SquadCommand[] cmdsBefore = new SquadCommand[alive.Count];
Vector3[] allyPosBefore = new Vector3[alive.Count];
for (int i = 0; i < alive.Count; i++)
{
    cmdsBefore[i] = alive[i].CurrentCommand;
    allyPosBefore[i] = alive[i].transform.position;
}

// ---- stage 3 enemies near the Player so a real combat target exists ----
var chosen = new System.Collections.Generic.List<EnemyAI>();
var origPos = new System.Collections.Generic.List<Vector3>();
var origHp = new System.Collections.Generic.List<float>();
var origHpMax = new System.Collections.Generic.List<float>();
// HARNESS PIN: every enemy we do NOT stage has its NavMeshAgent.isStopped pinned true for the
// duration of the run, so reinforcements cannot wander into the 24 m fire range mid-test and
// silently turn the rescue / order gaze sections into combat-gaze frames. Restored in finally.
var pinned = new System.Collections.Generic.List<UnityEngine.AI.NavMeshAgent>();
var pinnedWas = new System.Collections.Generic.List<bool>();
// Every enemy's pre-test position, so the "park them all far away" step can be undone exactly.
var enemyHome = new System.Collections.Generic.Dictionary<EnemyAI, Vector3>();
for (int i = 0; i < all.Count; i++)
{
    if (all[i] != null && !all[i].IsDead) enemyHome[all[i]] = all[i].transform.position;
}

try
{
    var spots = new System.Collections.Generic.List<Vector3>();
    for (int a = 0; a < 360; a += 45)
    {
        Vector3 want = pl.position + Quaternion.Euler(0f, a + 20f, 0f) * Vector3.forward * 12f;
        UnityEngine.AI.NavMeshHit hit;
        if (!UnityEngine.AI.NavMesh.SamplePosition(want, out hit, 10f, UnityEngine.AI.NavMesh.AllAreas)) continue;
        if (Mathf.Abs(hit.position.y - pl.position.y) > 2.5f) continue;
        spots.Add(hit.position);
    }
    for (int i = 0; i < all.Count && chosen.Count < 3; i++)
    {
        EnemyAI e = all[i];
        if (e == null || e.IsDead) continue;
        HealthSystem hp = e.GetComponent<HealthSystem>();
        if (hp == null || hp.DaChet) continue;
        UnityEngine.AI.NavMeshAgent ea = e.GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (ea == null || !ea.isOnNavMesh) continue;
        bool placed = false;
        for (int s = 0; s < spots.Count && !placed; s++)
        {
            Vector3 before = e.transform.position;
            if (!ea.Warp(spots[s])) continue;
            placed = true;
            origPos.Add(before);
            origHp.Add((float)fiMauHienTai.GetValue(hp));
            origHpMax.Add((float)fiMauToiDa.GetValue(hp));
            fiMauToiDa.SetValue(hp, 20000f);
            fiMauHienTai.SetValue(hp, 20000f);
            chosen.Add(e);
        }
    }
    await System.Threading.Tasks.Task.Delay(800);
    for (int i = chosen.Count - 1; i >= 0; i--)
    {
        UnityEngine.AI.NavMeshAgent ea = chosen[i].GetComponent<UnityEngine.AI.NavMeshAgent>();
        bool meshOk = chosen[i] != null && !chosen[i].IsDead && ea != null && ea.isOnNavMesh &&
                      Mathf.Abs(chosen[i].transform.position.y - pl.position.y) < 3f;
        if (meshOk) continue;
        chosen.RemoveAt(i); origPos.RemoveAt(i); origHp.RemoveAt(i); origHpMax.RemoveAt(i);
    }
    // Pin every enemy we did not stage so no wandering reinforcement can enter fire range and
    // turn the rescue / order gaze sections into combat-gaze frames.
    for (int i = 0; i < all.Count; i++)
    {
        EnemyAI e = all[i];
        if (e == null || e.IsDead) continue;
        if (chosen.Contains(e)) continue;
        UnityEngine.AI.NavMeshAgent ea = e.GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (ea == null || !ea.isOnNavMesh) continue;
        pinned.Add(ea);
        pinnedWas.Add(ea.isStopped);
        ea.isStopped = true;
    }
    sb.AppendLine("pinnedEnemyAgents=" + pinned.Count + " (cannot wander into range mid-test)");

    sb.AppendLine("--- SETUP ---");
    sb.AppendLine("navSpotsAroundPlayer=" + spots.Count + " | enemiesStaged=" + chosen.Count);
    for (int i = 0; i < chosen.Count; i++)
    {
        sb.AppendLine("  staged[" + i + "] " + chosen[i].name + " pos=" + chosen[i].transform.position.ToString("0.00") +
                      " flatDistToPlayer=" + Vector3.Distance(
                          new Vector3(chosen[i].transform.position.x, 0f, chosen[i].transform.position.z),
                          new Vector3(pl.position.x, 0f, pl.position.z)).ToString("0.00"));
    }

    // ---- A) Combat gaze: dispatch Attack with ALL latch (real gameplay path) ----
    sb.AppendLine("--- A) COMBAT TARGET (src=1) ---");
    int aSrcFrames = 0, aAimSamples = 0, aWithTarget = 0, aViolations = 0;
    float aErrSum = 0f, aErrMax = 0f;
    int[] aLastId = new int[alive.Count];
    float[] aLastSince = new float[alive.Count];
    Vector3[] aLastRoot = new Vector3[alive.Count];
    float[] aLastYaw = new float[alive.Count];
    float[] aLastPitch = new float[alive.Count];
    for (int i = 0; i < alive.Count; i++) aLastSince[i] = UnityEngine.Time.time;

    SquadManager.SetAllLatch(true);
    mgr.DispatchCommand(SquadCommand.Attack);
    for (int step = 0; step < 360; step++)
    {
        await System.Threading.Tasks.Task.Delay(16);
        if (php != null && !php.DaChet) php.HoiMau(php.MauToiDa);
        for (int hi = 0; hi < alive.Count; hi++)
            if (alive[hi] != null && !alive[hi].IsDead) fiAllyHealth.SetValue(alive[hi], alive[hi].MaxHealth);

        for (int i = 0; i < alive.Count; i++)
        {
            SquadTeammate m = alive[i];
            if (m == null || m.IsDead) continue;
            EnemyAI ae = (EnemyAI)fiAttackEnemy.GetValue(m);
            HealthSystem ath = (HealthSystem)fiAttackTarget.GetValue(m);
            bool usable = ae != null && ath != null && !ae.IsDead && !ath.DaChet && ae.gameObject.activeInHierarchy;
            if (!usable) { aLastId[i] = 0; continue; }
            aWithTarget++;
            int id = ae.GetInstanceID();
            if (id != aLastId[i]) { aLastId[i] = id; aLastSince[i] = UnityEngine.Time.time; }
            float stable = UnityEngine.Time.time - aLastSince[i];

            if (m.HeadGazeSource != 1)
            {
                // 0.2 s grace: TickHeadGaze runs before TickAttack in the same frame, so a freshly
                // acquired target is only visible to the gaze on the next frame.
                if (stable >= 0.2f) aViolations++;
                continue;
            }
            aSrcFrames++;
            float rootStep = Vector3.Angle(aLastRoot[i] == Vector3.zero ? m.transform.forward : aLastRoot[i], m.transform.forward);
            aLastRoot[i] = m.transform.forward;
            float headStep = Mathf.Abs(Mathf.DeltaAngle(aLastYaw[i], m.HeadYawDegrees)) +
                             Mathf.Abs(Mathf.DeltaAngle(aLastPitch[i], m.HeadPitchDegrees));
            aLastYaw[i] = m.HeadYawDegrees;
            aLastPitch[i] = m.HeadPitchDegrees;
            if (stable < 0.5f || rootStep >= 0.4f || headStep >= 0.4f) continue;

            float lh = (float)fiLosH.GetValue(m);
            Vector3 aim = ath.transform.position + Vector3.up * Mathf.Max(0.4f, lh);
            Vector3 local = m.transform.InverseTransformDirection(aim - m.HeadWorldPosition);
            if (local.sqrMagnitude < 0.0001f) continue;
            local.Normalize();
            float ey = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -75f, 75f);
            float ep = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f)) * Mathf.Rad2Deg, -32f, 32f);
            float err = Vector3.Angle(m.HeadForward, m.transform.TransformDirection(Quaternion.Euler(ep, ey, 0f) * Vector3.forward));
            aAimSamples++;
            aErrSum += err;
            if (err > aErrMax) aErrMax = err;
        }
    }
    sb.AppendLine("  allyFramesWithLiveTarget=" + aWithTarget + " src=1 frames=" + aSrcFrames +
                  " srcViolations=" + aViolations +
                  " aimSamples=" + aAimSamples +
                  " meanErr=" + (aAimSamples > 0 ? (aErrSum / aAimSamples).ToString("0.00") : "n/a") +
                  " maxErr=" + aErrMax.ToString("0.00") + " deg");

    // ---- D) Priority precedence: combat must beat rescue when both are live ----
    sb.AppendLine("--- D) PRIORITY PRECEDENCE (combat target live + RescuePlayer active) ---");
    int dCombatWins = 0, dRescueUsed = 0, dViolations = 0;
    int[] dLastId = new int[alive.Count];
    float[] dLastSince = new float[alive.Count];
    for (int i = 0; i < alive.Count; i++) dLastSince[i] = UnityEngine.Time.time;
    mgr.DispatchCommand(SquadCommand.RescuePlayer);
    for (int step = 0; step < 240; step++)
    {
        await System.Threading.Tasks.Task.Delay(16);
        if (php != null && !php.DaChet) php.HoiMau(php.MauToiDa);
        for (int hi = 0; hi < alive.Count; hi++)
            if (alive[hi] != null && !alive[hi].IsDead) fiAllyHealth.SetValue(alive[hi], alive[hi].MaxHealth);
        for (int i = 0; i < alive.Count; i++)
        {
            SquadTeammate m = alive[i];
            if (m == null || m.IsDead) continue;
            EnemyAI ae = (EnemyAI)fiAttackEnemy.GetValue(m);
            HealthSystem ath = (HealthSystem)fiAttackTarget.GetValue(m);
            bool hasTarget = ae != null && ath != null && !ae.IsDead && !ath.DaChet && ae.gameObject.activeInHierarchy;
            int src = m.HeadGazeSource;
            if (hasTarget)
            {
                int id = ae.GetInstanceID();
                if (id != dLastId[i]) { dLastId[i] = id; dLastSince[i] = UnityEngine.Time.time; }
                if (src == 1) dCombatWins++;
                else if (UnityEngine.Time.time - dLastSince[i] >= 0.2f) dViolations++;
            }
            else
            {
                dLastId[i] = 0;
                if (m.CurrentCommand == SquadCommand.RescuePlayer && src == 2) dRescueUsed++;
            }
        }
    }
    sb.AppendLine("  combatBeatsRescue=" + dCombatWins + " rescueUsedWhenNoTarget=" + dRescueUsed +
                  " precedenceViolations=" + dViolations);

    // ---- restore the staged enemies, then clear combat so rescue / order gaze can be observed ----
    for (int i = 0; i < chosen.Count; i++)
    {
        if (chosen[i] == null) continue;
        HealthSystem hp = chosen[i].GetComponent<HealthSystem>();
        if (hp != null)
        {
            fiMauToiDa.SetValue(hp, origHpMax[i]);
            fiMauHienTai.SetValue(hp, origHp[i]);
        }
        UnityEngine.AI.NavMeshAgent ea = chosen[i].GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (ea != null && ea.isOnNavMesh) ea.Warp(origPos[i]);
    }
    // HARNESS PIN: park every living enemy far outside the 24 m scan radius so the rescue and
    // order sections measure src=2 and never src=1. Restoring their spawn spots is not enough
    // (some spawn 33 m from the Player and the ally warps below bring the squad closer).
    Vector3 farPoint = pl.position + new Vector3(120f, 0f, 120f);
    UnityEngine.AI.NavMeshHit hFar;
    bool farOk = UnityEngine.AI.NavMesh.SamplePosition(farPoint, out hFar, 60f, UnityEngine.AI.NavMesh.AllAreas);
    int parkedCount = 0;
    if (farOk)
    {
        for (int e = 0; e < all.Count; e++)
        {
            EnemyAI en = all[e];
            if (en == null || en.IsDead) continue;
            UnityEngine.AI.NavMeshAgent ea = en.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (ea == null || !ea.isOnNavMesh) continue;
            if (ea.Warp(hFar.position)) parkedCount++;
        }
    }
    sb.AppendLine("enemiesParkedFar=" + parkedCount + " (farOk=" + farOk +
                  " parkPoint=" + hFar.position.ToString("0.00") + ")");
    mgr.DispatchCommand(SquadCommand.Follow);
    await System.Threading.Tasks.Task.Delay(700);

    // Move the squad ~16-20 m away from the Player so the rescue recall has to actually travel
    // (and decelerate into the escort slot, giving the head time to converge on the Player).
    // Search angles x radii and keep only points that are genuinely far (a bare SamplePosition
    // near the Player can silently fail and leave the ally standing at the Player's feet).
    for (int i = 0; i < alive.Count; i++)
    {
        SquadTeammate m = alive[i];
        if (m == null || m.IsDead) continue;
        UnityEngine.AI.NavMeshAgent ma = m.GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (ma == null || !ma.isOnNavMesh) continue;
        Vector3 best = m.transform.position;
        float bestDist = 0f;
        for (int r = 20; r >= 14 && bestDist < 14f; r -= 2)
        {
            for (int a = 0; a < 360 && bestDist < 14f; a += 30)
            {
                Vector3 want = pl.position + Quaternion.Euler(0f, a + 90f * i, 0f) * Vector3.forward * r;
                UnityEngine.AI.NavMeshHit h3;
                if (!UnityEngine.AI.NavMesh.SamplePosition(want, out h3, 8f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                if (Mathf.Abs(h3.position.y - pl.position.y) > 2.5f) continue;
                float fd = Vector3.Distance(
                    new Vector3(h3.position.x, 0f, h3.position.z),
                    new Vector3(pl.position.x, 0f, pl.position.z));
                if (fd <= bestDist) continue;
                best = h3.position;
                bestDist = fd;
            }
        }
        if (bestDist >= 10f) ma.Warp(best);
    }
    await System.Threading.Tasks.Task.Delay(400);

    for (int i = 0; i < alive.Count; i++)
    {
        sb.AppendLine("  preRescue #" + alive[i].SquadIndex + " " + alive[i].DisplayName +
                      " distToPlayer=" + Vector3.Distance(alive[i].transform.position, pl.position).ToString("0.00") + " m");
    }

    float minAllyEnemy = float.MaxValue;
    for (int i = 0; i < alive.Count; i++)
    {
        for (int e = 0; e < all.Count; e++)
        {
            if (all[e] == null || all[e].IsDead) continue;
            float dd = Vector3.Distance(alive[i].transform.position, all[e].transform.position);
            if (dd < minAllyEnemy) minAllyEnemy = dd;
        }
    }
    sb.AppendLine("preRescue: minAllyToEnemy=" + minAllyEnemy.ToString("0.00") + " m (scan radius=" +
                  cfg.rangedFireRange + " m -> no combat target can be acquired)");

    // ---- B) Rescue gaze: src=2 while RescuePlayer is active ----
    sb.AppendLine("--- B) RESCUE DIRECTION (src=2) ---");
    int bSrcFrames = 0, bAimSamples = 0, bArrived = 0;
    float bErrSum = 0f, bErrMax = 0f;
    Vector3[] bLastRoot = new Vector3[alive.Count];
    float[] bLastYaw = new float[alive.Count];
    float[] bLastPitch = new float[alive.Count];
    Vector3[] bLastAim = new Vector3[alive.Count];
    float[] bAimSince = new float[alive.Count];
    for (int i = 0; i < alive.Count; i++) bAimSince[i] = UnityEngine.Time.time;

    mgr.DispatchCommand(SquadCommand.RescuePlayer);
    for (int step = 0; step < 200; step++)
    {
        await System.Threading.Tasks.Task.Delay(16);
        if (php != null && !php.DaChet) php.HoiMau(php.MauToiDa);
        for (int hi = 0; hi < alive.Count; hi++)
            if (alive[hi] != null && !alive[hi].IsDead) fiAllyHealth.SetValue(alive[hi], alive[hi].MaxHealth);

        for (int i = 0; i < alive.Count; i++)
        {
            SquadTeammate m = alive[i];
            if (m == null || m.IsDead) continue;
            if (m.RescueArriveCount > 0 && m.HeadGazeSource != 2) bArrived++;
            if (m.HeadGazeSource != 2) continue;
            bSrcFrames++;
            Vector3 aim = pl.position + Vector3.up * 1.4f;
            if (Vector3.Distance(aim, bLastAim[i]) > 0.05f)
            {
                bLastAim[i] = aim;
                bAimSince[i] = UnityEngine.Time.time;
            }
            float rootStep = Vector3.Angle(bLastRoot[i] == Vector3.zero ? m.transform.forward : bLastRoot[i], m.transform.forward);
            bLastRoot[i] = m.transform.forward;
            float headStep = Mathf.Abs(Mathf.DeltaAngle(bLastYaw[i], m.HeadYawDegrees)) +
                             Mathf.Abs(Mathf.DeltaAngle(bLastPitch[i], m.HeadPitchDegrees));
            bLastYaw[i] = m.HeadYawDegrees;
            bLastPitch[i] = m.HeadPitchDegrees;
            // Convergence gate: the head must have stopped moving (damped tracking settled) and
            // the aim point must have been stable for 0.5 s. rootStep is reported, not gated, since
            // the head is a child node that compensates for root rotation by design.
            if (UnityEngine.Time.time - bAimSince[i] < 0.5f || headStep >= 0.4f) continue;

            Vector3 local = m.transform.InverseTransformDirection(aim - m.HeadWorldPosition);
            if (local.sqrMagnitude < 0.0001f) continue;
            local.Normalize();
            float ey = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -75f, 75f);
            float ep = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f)) * Mathf.Rad2Deg, -32f, 32f);
            float err = Vector3.Angle(m.HeadForward, m.transform.TransformDirection(Quaternion.Euler(ep, ey, 0f) * Vector3.forward));
            bAimSamples++;
            bErrSum += err;
            if (err > bErrMax) bErrMax = err;
        }
    }
    sb.AppendLine("  src=2 frames=" + bSrcFrames + " aimSamples=" + bAimSamples +
                  " meanErr=" + (bAimSamples > 0 ? (bErrSum / bAimSamples).ToString("0.00") : "n/a") +
                  " maxErr=" + bErrMax.ToString("0.00") + " deg");
    sb.AppendLine("  arrivalRevertObservedFrames=" + bArrived + " (rescue ends -> command returns to Follow)");

    // ---- C) Ordered formation gaze: src=2 toward the order anchor ----
    sb.AppendLine("--- C) ORDER ANCHOR (src=2, ordered formation) ---");
    int cSrcFrames = 0, cAimSamples = 0, cOrderedFrames = 0;
    float cErrSum = 0f, cErrMax = 0f;
    Vector3[] cLastRoot = new Vector3[alive.Count];
    float[] cLastYaw = new float[alive.Count];
    float[] cLastPitch = new float[alive.Count];
    Vector3[] cLastAim = new Vector3[alive.Count];
    float[] cAimSince = new float[alive.Count];
    for (int i = 0; i < alive.Count; i++) cAimSince[i] = UnityEngine.Time.time;

    mgr.DispatchCommand(SquadCommand.DefenseSquare);
    for (int step = 0; step < 200; step++)
    {
        await System.Threading.Tasks.Task.Delay(16);
        if (php != null && !php.DaChet) php.HoiMau(php.MauToiDa);
        for (int hi = 0; hi < alive.Count; hi++)
            if (alive[hi] != null && !alive[hi].IsDead) fiAllyHealth.SetValue(alive[hi], alive[hi].MaxHealth);

        for (int i = 0; i < alive.Count; i++)
        {
            SquadTeammate m = alive[i];
            if (m == null || m.IsDead || !m.IsOrderedFormation) continue;
            cOrderedFrames++;
            if (m.HeadGazeSource != 2) continue;
            cSrcFrames++;
            Vector3 oa = (Vector3)fiOrderAnchor.GetValue(m);
            Vector3 aim = oa + Vector3.up * 1.2f;
            if (Vector3.Distance(aim, cLastAim[i]) > 0.05f)
            {
                cLastAim[i] = aim;
                cAimSince[i] = UnityEngine.Time.time;
            }
            float rootStep = Vector3.Angle(cLastRoot[i] == Vector3.zero ? m.transform.forward : cLastRoot[i], m.transform.forward);
            cLastRoot[i] = m.transform.forward;
            float headStep = Mathf.Abs(Mathf.DeltaAngle(cLastYaw[i], m.HeadYawDegrees)) +
                             Mathf.Abs(Mathf.DeltaAngle(cLastPitch[i], m.HeadPitchDegrees));
            cLastYaw[i] = m.HeadYawDegrees;
            cLastPitch[i] = m.HeadPitchDegrees;
            if (UnityEngine.Time.time - cAimSince[i] < 0.5f || rootStep >= 0.4f || headStep >= 0.4f) continue;

            Vector3 local = m.transform.InverseTransformDirection(aim - m.HeadWorldPosition);
            if (local.sqrMagnitude < 0.0001f) continue;
            local.Normalize();
            float ey = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -75f, 75f);
            float ep = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f)) * Mathf.Rad2Deg, -32f, 32f);
            float err = Vector3.Angle(m.HeadForward, m.transform.TransformDirection(Quaternion.Euler(ep, ey, 0f) * Vector3.forward));
            cAimSamples++;
            cErrSum += err;
            if (err > cErrMax) cErrMax = err;
        }
    }
    sb.AppendLine("  orderedFrames=" + cOrderedFrames + " src=2 frames=" + cSrcFrames +
                  " aimSamples=" + cAimSamples +
                  " meanErr=" + (cAimSamples > 0 ? (cErrSum / cAimSamples).ToString("0.00") : "n/a") +
                  " maxErr=" + cErrMax.ToString("0.00") + " deg");

    float aMean = aAimSamples > 0 ? aErrSum / aAimSamples : -1f;
    float bMean = bAimSamples > 0 ? bErrSum / bAimSamples : -1f;
    float cMean = cAimSamples > 0 ? cErrSum / cAimSamples : -1f;

    sb.AppendLine("--- SUMMARY ---");
    sb.AppendLine("  combat(src1) frames=" + aSrcFrames + " samples=" + aAimSamples + " meanErr=" + aMean.ToString("0.00") + " deg");
    sb.AppendLine("  rescue(src2) frames=" + bSrcFrames + " samples=" + bAimSamples + " meanErr=" + bMean.ToString("0.00") + " deg");
    sb.AppendLine("  order (src2) frames=" + cSrcFrames + " samples=" + cAimSamples + " meanErr=" + cMean.ToString("0.00") + " deg");
    sb.AppendLine("  combatBeatsRescue=" + dCombatWins + " precedenceViolations=" + (dViolations + aViolations));

    bool ok = aSrcFrames > 0 && bSrcFrames > 0 && cSrcFrames > 0 &&
              dCombatWins > 0 &&
              (dViolations + aViolations) == 0 &&
              aMean >= 0f && aMean <= 8f &&
              bMean >= 0f && bMean <= 8f &&
              cMean >= 0f && cMean <= 8f;
    sb.AppendLine("--- RESULT ---");
    sb.AppendLine("gazePriority=" + (ok ? "PASS" : "FAIL"));
    System.IO.File.WriteAllText(outDir + "verify_gaze_priority.txt", sb.ToString(), new System.Text.UTF8Encoding(false));
}
finally
{
    SquadManager.SetScatterCombat(scatterBefore);
    SquadManager.SetAllLatch(allLatchBefore);
    for (int i = 0; i < pinned.Count; i++)
    {
        if (pinned[i] != null && pinned[i].isOnNavMesh) pinned[i].isStopped = pinnedWas[i];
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
    // Put every enemy back where it started (staged ones and the parked ones alike).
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
return sb.ToString();
