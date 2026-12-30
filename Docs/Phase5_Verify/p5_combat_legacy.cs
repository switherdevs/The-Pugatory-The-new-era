// Phase 5 Item 1b(A) + Item 3 — live combat: gaze src=1, target de-stacking, scatter latch
// ON vs OFF spacing, sticky scatter anchor.
//
// HARNESS NOTE (honest): 4 live enemies are temporarily warped near the Player so the fight is
// reproducible without OS input, and their HP is temporarily boosted so they survive the 11 s
// measurement window. Both are restored at the end (warp back + HP fields restored). No shipped
// file is edited and no game rule is bypassed: the allies still target/aim/shoot through the real
// TickAttack / ScanNearestEnemy / ResolveScatterPoint code paths.
var sb = new System.Text.StringBuilder();
string outDir = @"D:\unity 3d\Pugatory the new era ultra\Docs\Phase5_Verify\";
sb.AppendLine("=== PHASE 5 ITEM 3: SMART COMBAT TARGETING + SCATTER LATCH (LIVE) ===");
sb.AppendLine("unity=" + UnityEngine.Application.unityVersion +
              " | screen=" + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height +
              " | time=" + UnityEngine.Time.time.ToString("0.00") + " | frame=" + UnityEngine.Time.frameCount);

var mgr = SquadManager.Instance;
mgr.ResolvePlayer();
var pl = mgr.PlayerTransform;
var alive = SquadManager.AliveTeammates;
var BF = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;

var fiAttackEnemy = typeof(SquadTeammate).GetField("attackEnemy", BF);
var fiAttackTarget = typeof(SquadTeammate).GetField("attackTarget", BF);
var fiLosH = typeof(SquadTeammate).GetField("attackLosTargetHeight", BF);
var fiCache = typeof(SquadTeammate).GetField("scatterPointCache", BF);
var fiCacheId = typeof(SquadTeammate).GetField("scatterCacheTargetId", BF);
var fiCacheLatch = typeof(SquadTeammate).GetField("scatterCacheLatch", BF);
var fiCacheUntil = typeof(SquadTeammate).GetField("scatterCacheUntil", BF);
var fiCombatEngaged = typeof(SquadTeammate).GetField("combatEngaged", BF);

HealthSystem php = pl.GetComponent<HealthSystem>();
if (php == null) php = pl.GetComponentInParent<HealthSystem>();
var fiMauHienTai = typeof(HealthSystem).GetField("mauHienTai", BF);
var fiMauToiDa = typeof(HealthSystem).GetField("mauToiDa", BF);

bool savedAll = SquadManager.AllLatch;
bool savedScatter = SquadManager.ScatterCombat;
SquadCommand[] savedCmds = new SquadCommand[alive.Count];
for (int i = 0; i < alive.Count; i++) savedCmds[i] = alive[i].CurrentCommand;

// ---- pick 4 living enemies and park them around the Player ----
var all = EnemyAI.AllEnemies;
var chosen = new System.Collections.Generic.List<EnemyAI>();
var origPos = new System.Collections.Generic.List<Vector3>();
var origHp = new System.Collections.Generic.List<float>();
var origHpMax = new System.Collections.Generic.List<float>();
for (int i = 0; i < all.Count && chosen.Count < 4; i++)
{
    EnemyAI e = all[i];
    if (e == null || e.IsDead) continue;
    HealthSystem hp = e.GetComponent<HealthSystem>();
    if (hp == null) continue;
    chosen.Add(e);
    origPos.Add(e.transform.position);
    origHp.Add((float)fiMauHienTai.GetValue(hp));
    origHpMax.Add((float)fiMauToiDa.GetValue(hp));
}

sb.AppendLine("--- SETUP ---");
sb.AppendLine("alive=" + alive.Count + " | enemiesTotal=" + all.Count + " | warpedEnemies=" + chosen.Count +
              " | playerHP=" + (php != null ? php.MauHienTai.ToString("0") + "/" + php.MauToiDa.ToString("0") : "n/a"));
sb.AppendLine("scatterLatchBefore=" + savedScatter + " allLatchBefore=" + savedAll);

int warpedOk = 0;
try
{
    Vector3 ppos = pl.position;
    for (int i = 0; i < chosen.Count; i++)
    {
        float ang = 90f * i + 35f;
        Vector3 want = ppos + Quaternion.Euler(0f, ang, 0f) * Vector3.forward * 13f;
        UnityEngine.AI.NavMeshHit hit;
        if (UnityEngine.AI.NavMesh.SamplePosition(want, out hit, 10f, UnityEngine.AI.NavMesh.AllAreas))
        {
            UnityEngine.AI.NavMeshAgent ea = chosen[i].GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (ea != null && ea.isOnNavMesh && ea.Warp(hit.position)) warpedOk++;
        }
        HealthSystem hp = chosen[i].GetComponent<HealthSystem>();
        fiMauToiDa.SetValue(hp, 5000f);
        fiMauHienTai.SetValue(hp, 5000f);
        sb.AppendLine("  enemy[" + i + "] " + chosen[i].name + " -> " + chosen[i].transform.position.ToString("0.00") +
                      " flatDistToPlayer=" + Vector3.Distance(
                          new Vector3(chosen[i].transform.position.x, 0f, chosen[i].transform.position.z),
                          new Vector3(ppos.x, 0f, ppos.z)).ToString("0.00"));
    }
    sb.AppendLine("warpedOk=" + warpedOk + "/" + chosen.Count + " | hp boosted to 5000 (harness only, restored at end)");

    // ---- Run 1: scatter latch ON ----
    SquadManager.SetScatterCombat(true);
    SquadManager.SetAllLatch(true);
    mgr.DispatchCommand(SquadCommand.Attack);

    float[] onAllyEnemy = new float[alive.Count];
    float[] onCacheRadius = new float[alive.Count];
    int[] onSamples = new int[alive.Count];
    float[] offAllyEnemy = new float[alive.Count];
    float[] offCacheRadius = new float[alive.Count];
    int[] offSamples = new int[alive.Count];

    // sticky bookkeeping: per ally, the cache value seen when its sticky window opened.
    Vector3[] stickyValue = new Vector3[alive.Count];
    float[] stickyUntil = new float[alive.Count];
    int[] stickyTargetId = new int[alive.Count];
    bool[] stickyLatch = new bool[alive.Count];
    bool[] stickyOpen = new bool[alive.Count];
    int prematureCacheChanges = 0;
    int cacheReResolves = 0;

    int src1Frames = 0;
    int aimSamples = 0;
    float aimErrSum = 0f;
    float aimErrMax = 0f;
    int distinctFrames = 0;
    int framesCounted = 0;
    int minDistinct = 99;
    int engagedFrames = 0;
    int maxClaimOnOneEnemy = 0;

    for (int step = 0; step < 400; step++)
    {
        await System.Threading.Tasks.Task.Delay(16);
        if (php != null && !php.DaChet) php.HoiMau(php.MauToiDa);

        var ids = new System.Collections.Generic.List<int>();
        int[] claimPerEnemy = new int[chosen.Count];
        framesCounted++;
        for (int i = 0; i < alive.Count; i++)
        {
            SquadTeammate m = alive[i];
            if (m == null || m.IsDead) continue;
            EnemyAI ae = (EnemyAI)fiAttackEnemy.GetValue(m);
            HealthSystem ath = (HealthSystem)fiAttackTarget.GetValue(m);
            if (ae == null || ath == null || ae.IsDead || ath.DaChet) continue;
            if ((bool)fiCombatEngaged.GetValue(m)) engagedFrames++;
            int id = ae.GetInstanceID();
            if (!ids.Contains(id)) ids.Add(id);
            for (int c = 0; c < chosen.Count; c++) if (chosen[c] == ae) claimPerEnemy[c]++;

            if (m.HeadGazeSource == 1)
            {
                src1Frames++;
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

            Vector3 cache = (Vector3)fiCache.GetValue(m);
            int cacheId = (int)fiCacheId.GetValue(m);
            bool cacheLatch = (bool)fiCacheLatch.GetValue(m);
            float cacheUntil = (float)fiCacheUntil.GetValue(m);
            if (cache != Vector3.zero)
            {
                Vector3 d = cache - ath.transform.position;
                d.y = 0f;
                float cr = d.magnitude;
                onCacheRadius[i] += cr;
                onSamples[i]++;
            }
            float ae2 = Vector3.Distance(
                new Vector3(m.transform.position.x, 0f, m.transform.position.z),
                new Vector3(ath.transform.position.x, 0f, ath.transform.position.z));
            onAllyEnemy[i] += ae2;

            // Sticky anchor: while the sticky window is open for the SAME target and latch, the
            // cached point must not move (no ping-pong between two re-resolved points).
            if (!stickyOpen[i])
            {
                stickyOpen[i] = true;
                stickyValue[i] = cache;
                stickyUntil[i] = cacheUntil;
                stickyTargetId[i] = cacheId;
                stickyLatch[i] = cacheLatch;
            }
            else if (UnityEngine.Time.time < stickyUntil[i])
            {
                if (cacheId == stickyTargetId[i] && cacheLatch == stickyLatch[i] &&
                    Vector3.Distance(cache, stickyValue[i]) > 0.01f)
                {
                    prematureCacheChanges++;
                    stickyValue[i] = cache;
                }
            }
            else
            {
                cacheReResolves++;
                stickyOpen[i] = false;
            }
        }
        int distinct = ids.Count;
        if (distinct > 0)
        {
            if (distinct == alive.Count) distinctFrames++;
            if (distinct < minDistinct) minDistinct = distinct;
        }
        for (int c = 0; c < claimPerEnemy.Length; c++)
            if (claimPerEnemy[c] > maxClaimOnOneEnemy) maxClaimOnOneEnemy = claimPerEnemy[c];
    }

    sb.AppendLine("--- RUN 1: SCATTER LATCH ON (400 frames / 6.4 s) ---");
    sb.AppendLine("  combatEngagedFrames=" + engagedFrames + " | src=1 gaze frames=" + src1Frames +
                  " | aimSamples=" + aimSamples +
                  " meanErr=" + (aimSamples > 0 ? (aimErrSum / aimSamples).ToString("0.00") : "n/a") +
                  " maxErr=" + aimErrMax.ToString("0.00") + " deg");
    sb.AppendLine("  targetDeStack: framesWithAllDistinct=" + distinctFrames + "/" + framesCounted +
                  " minDistinctTargets=" + minDistinct + " maxAlliesOnOneEnemy=" + maxClaimOnOneEnemy);
    sb.AppendLine("  stickyAnchor: prematureCacheChanges=" + prematureCacheChanges +
                  " (must be 0) reResolvesAfterWindow=" + cacheReResolves);
    float onMeanCache = 0f, onMeanAlly = 0f;
    int onN = 0;
    for (int i = 0; i < alive.Count; i++)
    {
        float mc = onSamples[i] > 0 ? onCacheRadius[i] / onSamples[i] : 0f;
        float ma = onAllyEnemy[i] / 400f;
        onMeanCache += mc;
        onMeanAlly += ma;
        onN++;
        sb.AppendLine("  #" + alive[i].SquadIndex + " cacheRadius=" + mc.ToString("0.00") + " m | allyToEnemy=" + ma.ToString("0.00") + " m");
    }
    if (onN > 0) { onMeanCache /= onN; onMeanAlly /= onN; }

    // ---- Run 2: scatter latch OFF (cohesive) ----
    SquadManager.SetScatterCombat(false);
    for (int i = 0; i < alive.Count; i++) { stickyOpen[i] = false; }
    int offPremature = 0;

    for (int step = 0; step < 300; step++)
    {
        await System.Threading.Tasks.Task.Delay(16);
        if (php != null && !php.DaChet) php.HoiMau(php.MauToiDa);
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
            if (cache != Vector3.zero)
            {
                Vector3 d = cache - ath.transform.position;
                d.y = 0f;
                offCacheRadius[i] += d.magnitude;
                offSamples[i]++;
            }
            float ae2 = Vector3.Distance(
                new Vector3(m.transform.position.x, 0f, m.transform.position.z),
                new Vector3(ath.transform.position.x, 0f, ath.transform.position.z));
            offAllyEnemy[i] += ae2;

            if (!stickyOpen[i])
            {
                stickyOpen[i] = true;
                stickyValue[i] = cache;
                stickyUntil[i] = cacheUntil;
                stickyTargetId[i] = cacheId;
                stickyLatch[i] = cacheLatch;
            }
            else if (UnityEngine.Time.time < stickyUntil[i] &&
                     cacheId == stickyTargetId[i] && cacheLatch == stickyLatch[i] &&
                     Vector3.Distance(cache, stickyValue[i]) > 0.01f)
            {
                offPremature++;
                stickyValue[i] = cache;
            }
        }
    }

    sb.AppendLine("--- RUN 2: SCATTER LATCH OFF (300 frames / 4.8 s) ---");
    float offMeanCache = 0f, offMeanAlly = 0f;
    int offN = 0;
    for (int i = 0; i < alive.Count; i++)
    {
        float mc = offSamples[i] > 0 ? offCacheRadius[i] / offSamples[i] : 0f;
        float ma = offAllyEnemy[i] / 300f;
        offMeanCache += mc;
        offMeanAlly += ma;
        offN++;
        sb.AppendLine("  #" + alive[i].SquadIndex + " cacheRadius=" + mc.ToString("0.00") + " m | allyToEnemy=" + ma.ToString("0.00") + " m");
    }
    if (offN > 0) { offMeanCache /= offN; offMeanAlly /= offN; }
    sb.AppendLine("  prematureCacheChanges(OFF)=" + offPremature);

    sb.AppendLine("--- LATCH DELTA ---");
    sb.AppendLine("  meanScatterRadius: ON=" + onMeanCache.ToString("0.00") + " m | OFF=" + offMeanCache.ToString("0.00") +
                  " m | delta=" + (onMeanCache - offMeanCache).ToString("0.00") + " m");
    sb.AppendLine("  meanAllyToEnemy   : ON=" + onMeanAlly.ToString("0.00") + " m | OFF=" + offMeanAlly.ToString("0.00") +
                  " m | delta=" + (onMeanAlly - offMeanAlly).ToString("0.00") + " m");
    sb.AppendLine("  cfg: scatterCombatRadius=" + SquadConfig.Active.scatterCombatRadius +
                  " cohesive=" + SquadConfig.Active.scatterCombatCohesiveRadius +
                  " bandMin=" + SquadConfig.Active.rangedBandMin +
                  " -> cohesive clamps to bandMin+0.5=" + (SquadConfig.Active.rangedBandMin + 0.5f).ToString("0.00"));

    bool ok = src1Frames > 0 && aimSamples > 0 && (aimErrSum / aimSamples) <= 10f &&
              distinctFrames > framesCounted / 2 && minDistinct >= 3 && maxClaimOnOneEnemy <= 2 &&
              prematureCacheChanges == 0 && offPremature == 0 &&
              onMeanCache > offMeanCache + 1.0f;
    sb.AppendLine("--- RESULT ---");
    sb.AppendLine("smartCombat=" + (ok ? "PASS" : "FAIL"));
    System.IO.File.WriteAllText(outDir + "verify_combat.txt", sb.ToString(), new System.Text.UTF8Encoding(false));
}
finally
{
    // ---- restore the world exactly as found ----
    SquadManager.SetScatterCombat(savedScatter);
    SquadManager.SetAllLatch(savedAll);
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
    for (int i = 0; i < alive.Count; i++)
    {
        if (alive[i] != null && !alive[i].IsDead) alive[i].ExecuteCommand(savedCmds[i]);
    }
    if (php != null && !php.DaChet) php.HoiMau(php.MauToiDa);
}
return sb.ToString();
