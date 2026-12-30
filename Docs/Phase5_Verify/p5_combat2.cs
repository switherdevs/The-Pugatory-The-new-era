// Phase 5 Item 3 — smarter squad combat (live A/B).
//
//  A) target de-stacking: 4 allies vs 2 enemies. Shipped claim penalty (9) vs harness-only 0 on
//     the SAME fight -> how many allies pile onto one enemy.
//  B) scatter latch ON vs OFF: wedge radius measured AT RESOLVE TIME (the frame the sticky cache
//     is written, where |anchor - target| is exactly the resolved wedge radius).
//  C) sticky scatter anchor: inside an open sticky window the cached point must not move.
//  D) gaze src=1 aim error while a combat target is live.
//
// HARNESS NOTE (honest): 2 living enemies are temporarily warped onto the NavMesh near the Player
// and their HP is boosted so the fight lasts the window; the Player + allies are topped up so one
// enemy swing cannot end the run. EnemyAI / ally combat code is NOT modified and NOT bypassed
// (real TickAttack / ScanNearestEnemy / ResolveScatterPoint run). Everything is restored in
// finally: positions, HP, penalty, latches, previous commands, player HP.
var sb = new System.Text.StringBuilder();
string outDir = @"D:\unity 3d\Pugatory the new era ultra\Docs\Phase5_Verify\";
sb.AppendLine("=== PHASE 5 ITEM 3: SMART COMBAT TARGETING + SCATTER LATCH (LIVE A/B) ===");
sb.AppendLine("unity=" + UnityEngine.Application.unityVersion +
              " | screen=" + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height +
              " | time=" + UnityEngine.Time.time.ToString("0.00") + " | frame=" + UnityEngine.Time.frameCount);

var mgr = SquadManager.Instance;
mgr.ResolvePlayer();
var pl = mgr.PlayerTransform;
// Snapshot (not the live static list): every array below is sized from this count.
var alive = new System.Collections.Generic.List<SquadTeammate>();
var liveAlive = SquadManager.AliveTeammates;
for (int i = 0; i < liveAlive.Count; i++)
{
    if (liveAlive[i] != null && !liveAlive[i].IsDead) alive.Add(liveAlive[i]);
}
var BF = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
var cfg = SquadConfig.Active;

var fiAttackEnemy = typeof(SquadTeammate).GetField("attackEnemy", BF);
var fiAttackTarget = typeof(SquadTeammate).GetField("attackTarget", BF);
var fiLosH = typeof(SquadTeammate).GetField("attackLosTargetHeight", BF);
var fiCache = typeof(SquadTeammate).GetField("scatterPointCache", BF);
var fiCacheId = typeof(SquadTeammate).GetField("scatterCacheTargetId", BF);
var fiCacheLatch = typeof(SquadTeammate).GetField("scatterCacheLatch", BF);
var fiCacheUntil = typeof(SquadTeammate).GetField("scatterCacheUntil", BF);
var fiCombatEngaged = typeof(SquadTeammate).GetField("combatEngaged", BF);
var fiClaimPenalty = typeof(SquadTeammate).GetField("targetClaimPenalty", BF);
var fiAllyHealth = typeof(SquadTeammate).GetField("health", BF);

HealthSystem php = pl.GetComponent<HealthSystem>();
if (php == null) php = pl.GetComponentInParent<HealthSystem>();
var fiMauHienTai = typeof(HealthSystem).GetField("mauHienTai", BF);
var fiMauToiDa = typeof(HealthSystem).GetField("mauToiDa", BF);

bool savedAll = SquadManager.AllLatch;
bool savedScatter = SquadManager.ScatterCombat;
SquadCommand[] savedCmds = new SquadCommand[alive.Count];
for (int i = 0; i < alive.Count; i++) savedCmds[i] = alive[i].CurrentCommand;

// ---- pick exactly 2 enemies: fewer targets than allies is what makes overkill visible ----
var all = EnemyAI.AllEnemies;
var pool = new System.Collections.Generic.List<EnemyAI>();
var origPos = new System.Collections.Generic.List<Vector3>();
var origHp = new System.Collections.Generic.List<float>();
var origHpMax = new System.Collections.Generic.List<float>();
for (int i = 0; i < all.Count && pool.Count < 2; i++)
{
    EnemyAI e = all[i];
    if (e == null || e.IsDead) continue;
    HealthSystem hp = e.GetComponent<HealthSystem>();
    if (hp == null || hp.DaChet) continue;
    pool.Add(e);
    origPos.Add(e.transform.position);
    origHp.Add((float)fiMauHienTai.GetValue(hp));
    origHpMax.Add((float)fiMauToiDa.GetValue(hp));
}

var chosen = new System.Collections.Generic.List<EnemyAI>();
try
{
    Vector3 ppos = pl.position;
    for (int i = 0; i < pool.Count; i++)
    {
        float ang = 180f * i + 40f;
        Vector3 want = ppos + Quaternion.Euler(0f, ang, 0f) * Vector3.forward * 12f;
        UnityEngine.AI.NavMeshHit hit;
        if (!UnityEngine.AI.NavMesh.SamplePosition(want, out hit, 12f, UnityEngine.AI.NavMesh.AllAreas)) continue;
        UnityEngine.AI.NavMeshAgent ea = pool[i].GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (ea == null || !ea.isOnNavMesh) continue;
        if (!ea.Warp(hit.position)) continue;
        HealthSystem hp = pool[i].GetComponent<HealthSystem>();
        fiMauToiDa.SetValue(hp, 8000f);
        fiMauHienTai.SetValue(hp, 8000f);
        chosen.Add(pool[i]);
    }

    await System.Threading.Tasks.Task.Delay(700);
    var onMesh = new System.Collections.Generic.List<EnemyAI>();
    for (int i = 0; i < chosen.Count; i++)
    {
        EnemyAI e = chosen[i];
        if (e == null || e.IsDead) continue;
        UnityEngine.AI.NavMeshAgent ea = e.GetComponent<UnityEngine.AI.NavMeshAgent>();
        bool meshOk = ea != null && ea.isOnNavMesh && Mathf.Abs(e.transform.position.y - pl.position.y) < 3f;
        if (meshOk) onMesh.Add(e);
    }
    chosen = onMesh;

    sb.AppendLine("--- SETUP ---");
    sb.AppendLine("alive=" + alive.Count + " | enemiesTotal=" + all.Count + " | pool=" + pool.Count +
                  " | enemiesOnMesh=" + chosen.Count +
                  " | playerHP=" + (php != null ? php.MauHienTai.ToString("0") + "/" + php.MauToiDa.ToString("0") : "n/a"));
    sb.AppendLine("cfg: targetClaimPenalty=" + cfg.targetClaimPenalty + " targetLosBonus=" + cfg.targetLosBonus +
                  " targetThreatBonus=" + cfg.targetThreatBonus +
                  " | scatterCombatRadius=" + cfg.scatterCombatRadius +
                  " cohesive=" + cfg.scatterCombatCohesiveRadius +
                  " sticky=" + cfg.scatterCombatStickyDuration +
                  " bandMin=" + cfg.rangedBandMin + " flank=" + cfg.scatterFlankRadius);
    sb.AppendLine("scatterLatchBefore=" + savedScatter + " allLatchBefore=" + savedAll);
    for (int i = 0; i < chosen.Count; i++)
    {
        sb.AppendLine("  ring[" + i + "] " + chosen[i].name + " pos=" + chosen[i].transform.position.ToString("0.00") +
                      " flatDistToPlayer=" + Vector3.Distance(
                          new Vector3(chosen[i].transform.position.x, 0f, chosen[i].transform.position.z),
                          new Vector3(pl.position.x, 0f, pl.position.z)).ToString("0.00"));
    }

    // ---------------- shared probe state ----------------
    float[] prevUntil = new float[alive.Count];
    bool[] stickyOpen = new bool[alive.Count];
    Vector3[] stickyValue = new Vector3[alive.Count];
    float[] stickyUntil = new float[alive.Count];
    int[] stickyId = new int[alive.Count];
    bool[] stickyLatch = new bool[alive.Count];
    int[] lastTargetId = new int[alive.Count];
    float[] lastTargetSince = new float[alive.Count];
    Vector3[] lastRootFwd = new Vector3[alive.Count];
    for (int i = 0; i < alive.Count; i++) lastTargetSince[i] = UnityEngine.Time.time;

    // ================= A) shipped claim penalty (9) =================
    sb.AppendLine("--- A) SHIPPED claimPenalty=" + cfg.targetClaimPenalty + " (4 allies vs 2 enemies) ---");
    int[] claimHist = new int[alive.Count + 1];
    int framesAllTargeted = 0, framesAllOnOne = 0, framesStack3Plus = 0, maxClaim = 0;
    int distinctSum = 0, distinctFrames = 0;
    int src1Frames = 0, aimSamples = 0;
    float aimErrSum = 0f, aimErrMax = 0f;
    int prematureChanges = 0, reResolves = 0;
    int win = 0;
    int[] resolveCount = new int[alive.Count];
    float[] resolveRadiusSum = new float[alive.Count];
    float[] allyEnemySum = new float[alive.Count];

    for (int step = 0; step < 360; step++)
    {
        await System.Threading.Tasks.Task.Delay(16);
        if (php != null && !php.DaChet) php.HoiMau(php.MauToiDa);
        for (int hi = 0; hi < alive.Count; hi++)
            if (alive[hi] != null && !alive[hi].IsDead) fiAllyHealth.SetValue(alive[hi], alive[hi].MaxHealth);
        win++;
        var ids = new System.Collections.Generic.List<int>();
        int[] claims = new int[chosen.Count];
        int targeted = 0;

        for (int i = 0; i < alive.Count; i++)
        {
            SquadTeammate m = alive[i];
            if (m == null || m.IsDead) continue;
            EnemyAI ae = (EnemyAI)fiAttackEnemy.GetValue(m);
            HealthSystem ath = (HealthSystem)fiAttackTarget.GetValue(m);
            if (ae == null || ath == null || ae.IsDead || ath.DaChet) { lastTargetId[i] = 0; continue; }
            targeted++;
            int id = ae.GetInstanceID();
            if (!ids.Contains(id)) ids.Add(id);
            for (int c = 0; c < chosen.Count; c++) if (chosen[c] == ae) claims[c]++;
            if (id != lastTargetId[i]) { lastTargetId[i] = id; lastTargetSince[i] = UnityEngine.Time.time; }

            if (m.HeadGazeSource == 1 && UnityEngine.Time.time - lastTargetSince[i] >= 0.5f)
            {
                // Damped head lags a spinning root by design: only judge aim error while the root
                // is quasi-static (rootStep < 0.4 deg/frame).
                src1Frames++;
                float rootStep = Vector3.Angle(lastRootFwd[i] == Vector3.zero ? m.transform.forward : lastRootFwd[i], m.transform.forward);
                lastRootFwd[i] = m.transform.forward;
                if (rootStep < 0.4f)
                {
                    float lh = (float)fiLosH.GetValue(m);
                    Vector3 aim = ath.transform.position + Vector3.up * Mathf.Max(0.4f, lh);
                    Vector3 local = m.transform.InverseTransformDirection(aim - m.HeadWorldPosition);
                    if (local.sqrMagnitude > 0.0001f)
                    {
                        local.Normalize();
                        float ey = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -75f, 75f);
                        float ep = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f)) * Mathf.Rad2Deg, -32f, 32f);
                        float err = Vector3.Angle(m.HeadForward, m.transform.TransformDirection(Quaternion.Euler(ep, ey, 0f) * Vector3.forward));
                        aimSamples++;
                        aimErrSum += err;
                        if (err > aimErrMax) aimErrMax = err;
                    }
                }
            }

            Vector3 cache = (Vector3)fiCache.GetValue(m);
            int cacheId = (int)fiCacheId.GetValue(m);
            bool cacheLatch = (bool)fiCacheLatch.GetValue(m);
            float cacheUntil = (float)fiCacheUntil.GetValue(m);

            if (cacheUntil > prevUntil[i] + 0.0001f)
            {
                prevUntil[i] = cacheUntil;
                resolveCount[i]++;
                Vector3 d = cache - ath.transform.position;
                d.y = 0f;
                resolveRadiusSum[i] += d.magnitude;
            }
            else if (!stickyOpen[i])
            {
                stickyOpen[i] = true; stickyValue[i] = cache; stickyUntil[i] = cacheUntil;
                stickyId[i] = cacheId; stickyLatch[i] = cacheLatch;
            }
            else if (UnityEngine.Time.time < stickyUntil[i])
            {
                if (cacheId == stickyId[i] && cacheLatch == stickyLatch[i] &&
                    Vector3.Distance(cache, stickyValue[i]) > 0.01f)
                {
                    prematureChanges++;
                    stickyValue[i] = cache;
                }
            }
            else { reResolves++; stickyOpen[i] = false; }

            allyEnemySum[i] += Vector3.Distance(
                new Vector3(m.transform.position.x, 0f, m.transform.position.z),
                new Vector3(ath.transform.position.x, 0f, ath.transform.position.z));
        }

        int topClaim = 0;
        for (int c = 0; c < chosen.Count; c++)
        {
            int k = Mathf.Min(claims[c], claimHist.Length - 1);
            if (claims[c] > 0) claimHist[k]++;
            if (claims[c] > topClaim) topClaim = claims[c];
        }
        if (topClaim > maxClaim) maxClaim = topClaim;
        if (topClaim >= 3) framesStack3Plus++;
        if (targeted == alive.Count)
        {
            framesAllTargeted++;
            if (topClaim == alive.Count) framesAllOnOne++;
            distinctSum += ids.Count;
            distinctFrames++;
        }
    }

    float meanDistinctA = distinctFrames > 0 ? (float)distinctSum / distinctFrames : 0f;
    sb.AppendLine("  targets: framesAllTargeted=" + framesAllTargeted + "/" + win +
                  " meanDistinctTargets=" + meanDistinctA.ToString("0.00") + "/" + alive.Count +
                  " maxAlliesOnOneEnemy=" + maxClaim +
                  " framesAllOnOneEnemy=" + framesAllOnOne + " frames3plusOnOne=" + framesStack3Plus);
    sb.AppendLine("  claimantHistogram (frames x allies per enemy): 1=" + claimHist[Mathf.Min(1, claimHist.Length - 1)] +
                  " 2=" + claimHist[Mathf.Min(2, claimHist.Length - 1)] +
                  " 3=" + claimHist[Mathf.Min(3, claimHist.Length - 1)] +
                  " 4=" + claimHist[Mathf.Min(4, claimHist.Length - 1)]);
    sb.AppendLine("  gazeSrc1Frames=" + src1Frames + " aimSamples=" + aimSamples +
                  " meanErr=" + (aimSamples > 0 ? (aimErrSum / aimSamples).ToString("0.00") : "n/a") +
                  " maxErr=" + aimErrMax.ToString("0.00") + " deg");
    sb.AppendLine("  sticky: prematureCacheChanges=" + prematureChanges + " (must be 0) reResolvesAfterWindow=" + reResolves);
    for (int i = 0; i < alive.Count; i++)
    {
        sb.AppendLine("  #" + alive[i].SquadIndex + " " + alive[i].DisplayName +
                      " resolves=" + resolveCount[i] +
                      " meanWedgeRadius=" + (resolveCount[i] > 0 ? (resolveRadiusSum[i] / resolveCount[i]).ToString("0.00") : "n/a") +
                      " m | meanAllyToEnemy=" + (allyEnemySum[i] / win).ToString("0.00") + " m");
    }

    // ================= B) A/B baseline: claim penalty 0 =================
    sb.AppendLine("--- B) A/B BASELINE claimPenalty=0 (same fight, harness-only) ---");
    for (int i = 0; i < alive.Count; i++) fiClaimPenalty.SetValue(alive[i], 0f);
    int[] claimHistB = new int[alive.Count + 1];
    int framesAllTargetedB = 0, framesAllOnOneB = 0, framesStack3PlusB = 0, maxClaimB = 0, winB = 0;
    int distinctSumB = 0, distinctFramesB = 0;
    for (int step = 0; step < 240; step++)
    {
        await System.Threading.Tasks.Task.Delay(16);
        if (php != null && !php.DaChet) php.HoiMau(php.MauToiDa);
        for (int hi = 0; hi < alive.Count; hi++)
            if (alive[hi] != null && !alive[hi].IsDead) fiAllyHealth.SetValue(alive[hi], alive[hi].MaxHealth);
        winB++;
        var idsB = new System.Collections.Generic.List<int>();
        int[] claimsB = new int[chosen.Count];
        int targetedB = 0;
        for (int i = 0; i < alive.Count; i++)
        {
            SquadTeammate m = alive[i];
            if (m == null || m.IsDead) continue;
            EnemyAI ae = (EnemyAI)fiAttackEnemy.GetValue(m);
            HealthSystem ath = (HealthSystem)fiAttackTarget.GetValue(m);
            if (ae == null || ath == null || ae.IsDead || ath.DaChet) continue;
            targetedB++;
            int id = ae.GetInstanceID();
            if (!idsB.Contains(id)) idsB.Add(id);
            for (int c = 0; c < chosen.Count; c++) if (chosen[c] == ae) claimsB[c]++;
        }
        int topClaimB = 0;
        for (int c = 0; c < chosen.Count; c++)
        {
            int k = Mathf.Min(claimsB[c], claimHistB.Length - 1);
            if (claimsB[c] > 0) claimHistB[k]++;
            if (claimsB[c] > topClaimB) topClaimB = claimsB[c];
        }
        if (topClaimB > maxClaimB) maxClaimB = topClaimB;
        if (topClaimB >= 3) framesStack3PlusB++;
        if (targetedB == alive.Count)
        {
            framesAllTargetedB++;
            if (topClaimB == alive.Count) framesAllOnOneB++;
            distinctSumB += idsB.Count;
            distinctFramesB++;
        }
    }
    for (int i = 0; i < alive.Count; i++) fiClaimPenalty.SetValue(alive[i], cfg.targetClaimPenalty);
    float meanDistinctB = distinctFramesB > 0 ? (float)distinctSumB / distinctFramesB : 0f;
    sb.AppendLine("  targets: framesAllTargeted=" + framesAllTargetedB + "/" + winB +
                  " meanDistinctTargets=" + meanDistinctB.ToString("0.00") + "/" + alive.Count +
                  " maxAlliesOnOneEnemy=" + maxClaimB +
                  " framesAllOnOneEnemy=" + framesAllOnOneB + " frames3plusOnOne=" + framesStack3PlusB);
    sb.AppendLine("  claimantHistogram: 1=" + claimHistB[Mathf.Min(1, claimHistB.Length - 1)] +
                  " 2=" + claimHistB[Mathf.Min(2, claimHistB.Length - 1)] +
                  " 3=" + claimHistB[Mathf.Min(3, claimHistB.Length - 1)] +
                  " 4=" + claimHistB[Mathf.Min(4, claimHistB.Length - 1)]);
    sb.AppendLine("  deStack delta: meanDistinctTargets shipped=" + meanDistinctA.ToString("0.00") +
                  " vs baseline=" + meanDistinctB.ToString("0.00") +
                  " | framesAllOnOneEnemy shipped=" + framesAllOnOne + " vs baseline=" + framesAllOnOneB +
                  " | maxAlliesOnOneEnemy shipped=" + maxClaim + " vs baseline=" + maxClaimB);

    // ================= C) scatter latch ON vs OFF =================
    sb.AppendLine("--- C) SCATTER LATCH ON vs OFF (wedge radius at resolve time) ---");
    float onRadius = 0f, offRadius = 0f;
    int onAllies = 0, offAllies = 0;
    int prematureOn = 0, prematureOff = 0;
    for (int pass = 0; pass < 2; pass++)
    {
        bool latchOn = pass == 0;
        SquadManager.SetScatterCombat(latchOn);
        for (int i = 0; i < alive.Count; i++)
        {
            stickyOpen[i] = false;
            // Start from the CURRENT cache expiry so a leftover cache written during the previous
            // latch pass is not miscounted as a fresh resolve of this pass.
            prevUntil[i] = (float)fiCacheUntil.GetValue(alive[i]);
            resolveCount[i] = 0;
            resolveRadiusSum[i] = 0f;
            allyEnemySum[i] = 0f;
        }
        int w = 0;
        for (int step = 0; step < 320; step++)
        {
            await System.Threading.Tasks.Task.Delay(16);
            if (php != null && !php.DaChet) php.HoiMau(php.MauToiDa);
            for (int hi = 0; hi < alive.Count; hi++)
                if (alive[hi] != null && !alive[hi].IsDead) fiAllyHealth.SetValue(alive[hi], alive[hi].MaxHealth);
            w++;
            for (int i = 0; i < alive.Count; i++)
            {
                SquadTeammate m = alive[i];
                if (m == null || m.IsDead) continue;
                EnemyAI ae = (EnemyAI)fiAttackEnemy.GetValue(m);
                HealthSystem ath = (HealthSystem)fiAttackTarget.GetValue(m);
                if (ae == null || ath == null || ae.IsDead || ath.DaChet) continue;
                Vector3 cache = (Vector3)fiCache.GetValue(m);
                int cacheId = (int)fiCacheId.GetValue(m);
                bool cacheLatch = (bool)fiCacheLatch.GetValue(m);
                float cacheUntil = (float)fiCacheUntil.GetValue(m);

                if (cacheUntil > prevUntil[i] + 0.0001f)
                {
                    prevUntil[i] = cacheUntil;
                    resolveCount[i]++;
                    Vector3 d = cache - ath.transform.position;
                    d.y = 0f;
                    resolveRadiusSum[i] += d.magnitude;
                }
                else if (!stickyOpen[i])
                {
                    stickyOpen[i] = true; stickyValue[i] = cache; stickyUntil[i] = cacheUntil;
                    stickyId[i] = cacheId; stickyLatch[i] = cacheLatch;
                }
                else if (UnityEngine.Time.time < stickyUntil[i] &&
                         cacheId == stickyId[i] && cacheLatch == stickyLatch[i] &&
                         Vector3.Distance(cache, stickyValue[i]) > 0.01f)
                {
                    if (latchOn) prematureOn++; else prematureOff++;
                    stickyValue[i] = cache;
                }
                allyEnemySum[i] += Vector3.Distance(
                    new Vector3(m.transform.position.x, 0f, m.transform.position.z),
                    new Vector3(ath.transform.position.x, 0f, ath.transform.position.z));
            }
        }
        float mr = 0f;
        int withResolve = 0;
        for (int i = 0; i < alive.Count; i++)
        {
            float r = resolveCount[i] > 0 ? resolveRadiusSum[i] / resolveCount[i] : 0f;
            if (resolveCount[i] > 0) { mr += r; withResolve++; }
            sb.AppendLine("  [" + (latchOn ? "ON " : "OFF") + "] #" + alive[i].SquadIndex +
                          " resolves=" + resolveCount[i] +
                          " meanWedgeRadius=" + (resolveCount[i] > 0 ? r.ToString("0.00") : "n/a") +
                          " m | meanAllyToEnemy=" + (allyEnemySum[i] / w).ToString("0.00") + " m");
        }
        // Average only over allies that actually resolved a wedge in this pass (an ally parked in
        // melee range never calls ResolveScatterPoint and must not dilute the radius average).
        if (withResolve > 0) mr /= withResolve;
        if (latchOn) { onRadius = mr; onAllies = withResolve; }
        else { offRadius = mr; offAllies = withResolve; }
    }
    sb.AppendLine("  meanWedgeRadius: ON=" + onRadius.ToString("0.00") + " m (" + onAllies + " allies) | OFF=" +
                  offRadius.ToString("0.00") + " m (" + offAllies + " allies) | delta=" +
                  (onRadius - offRadius).ToString("0.00") + " m");
    sb.AppendLine("  expected: ON = clamp(scatterCombatRadius=" + cfg.scatterCombatRadius + ", floor=" +
                  (cfg.rangedBandMin + 0.5f).ToString("0.00") + ", ceil=" + cfg.scatterFlankRadius + ") ; OFF = clamp(min(dist, cohesive=" +
                  cfg.scatterCombatCohesiveRadius + "), same floor/ceil)");
    sb.AppendLine("  stickyViolations: ON=" + prematureOn + " OFF=" + prematureOff + " (both must be 0)");

    bool passAll = src1Frames > 0 && aimSamples > 0 && (aimErrSum / aimSamples) <= 8f &&
                   framesAllTargeted == win && maxClaim < alive.Count &&
                   prematureChanges == 0 && prematureOn == 0 && prematureOff == 0 &&
                   onRadius > offRadius + 1f &&
                   meanDistinctA > meanDistinctB;
    sb.AppendLine("--- RESULT ---");
    sb.AppendLine("smartCombat=" + (passAll ? "PASS" : "FAIL"));
    System.IO.File.WriteAllText(outDir + "verify_combat.txt", sb.ToString(), new System.Text.UTF8Encoding(false));
}
finally
{
    SquadManager.SetScatterCombat(savedScatter);
    SquadManager.SetAllLatch(savedAll);
    for (int i = 0; i < alive.Count; i++) fiClaimPenalty.SetValue(alive[i], cfg.targetClaimPenalty);
    for (int i = 0; i < pool.Count; i++)
    {
        if (pool[i] == null) continue;
        HealthSystem hp = pool[i].GetComponent<HealthSystem>();
        if (hp != null)
        {
            fiMauToiDa.SetValue(hp, origHpMax[i]);
            fiMauHienTai.SetValue(hp, origHp[i]);
        }
        UnityEngine.AI.NavMeshAgent ea = pool[i].GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (ea != null && ea.isOnNavMesh) ea.Warp(origPos[i]);
    }
    for (int i = 0; i < alive.Count; i++)
    {
        if (alive[i] != null && !alive[i].IsDead) alive[i].ExecuteCommand(savedCmds[i]);
    }
    if (php != null && !php.DaChet) php.HoiMau(php.MauToiDa);
}
return sb.ToString();
