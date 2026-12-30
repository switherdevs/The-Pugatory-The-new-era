// Phase 5 Item 3a — overkill de-stacking A/B (shipped claim penalty 9 vs harness-only 0).
//
// Scenario: 4 allies vs exactly 2 live enemies. With fewer targets than allies, a plain
// nearest-target rule piles every ally onto the same enemy; the Phase 5 claim penalty is what
// makes them split 2+2. The two runs are the SAME fight, only targetClaimPenalty differs.
//
// HARNESS NOTE (honest): enemies are temporarily warped onto the NavMesh near the Player and
// their HP is boosted so the fight lasts the window; Player + allies are topped up so one enemy
// swing cannot end the run. No EnemyAI / ally combat code is modified or bypassed (the real
// ScanNearestEnemy / TickAttack run). Everything is restored in finally.
var sb = new System.Text.StringBuilder();
string outDir = @"D:\unity 3d\Pugatory the new era ultra\Docs\Phase5_Verify\";
sb.AppendLine("=== PHASE 5 ITEM 3a: OVERKILL DE-STACKING (LIVE A/B, 4 allies vs 3 enemies) ===");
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

var BF = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
var cfg = SquadConfig.Active;
var fiAttackEnemy = typeof(SquadTeammate).GetField("attackEnemy", BF);
var fiAttackTarget = typeof(SquadTeammate).GetField("attackTarget", BF);
var fiClaimPenalty = typeof(SquadTeammate).GetField("targetClaimPenalty", BF);
var fiAllyHealth = typeof(SquadTeammate).GetField("health", BF);
var fiMauHienTai = typeof(HealthSystem).GetField("mauHienTai", BF);
var fiMauToiDa = typeof(HealthSystem).GetField("mauToiDa", BF);

HealthSystem php = pl.GetComponent<HealthSystem>();
if (php == null) php = pl.GetComponentInParent<HealthSystem>();

bool savedAll = SquadManager.AllLatch;
bool savedScatter = SquadManager.ScatterCombat;
SquadCommand[] savedCmds = new SquadCommand[alive.Count];
for (int i = 0; i < alive.Count; i++) savedCmds[i] = alive[i].CurrentCommand;

var all = EnemyAI.AllEnemies;
var origPos = new System.Collections.Generic.List<Vector3>();
var origHp = new System.Collections.Generic.List<float>();
var origHpMax = new System.Collections.Generic.List<float>();
var chosen = new System.Collections.Generic.List<EnemyAI>();

try
{
    // ---- stage exactly 2 enemies on the NavMesh around the Player ----
    // Build a pool of valid NavMesh landing spots first, then warp enemies into them one by one
    // until 2 are staged (some enemy agents refuse a warp onto an unwalkable island).
    Vector3 ppos = pl.position;
    var spots = new System.Collections.Generic.List<Vector3>();
    for (int a = 0; a < 360; a += 45)
    {
        Vector3 want = ppos + Quaternion.Euler(0f, a + 20f, 0f) * Vector3.forward * 12f;
        UnityEngine.AI.NavMeshHit hit;
        if (!UnityEngine.AI.NavMesh.SamplePosition(want, out hit, 10f, UnityEngine.AI.NavMesh.AllAreas)) continue;
        if (Mathf.Abs(hit.position.y - ppos.y) > 2.5f) continue;
        spots.Add(hit.position);
    }
    sb.AppendLine("navSpotsAroundPlayer=" + spots.Count);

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
            if (!ea.Warp(spots[s])) continue;
            placed = true;
            origPos.Add(e.transform.position);
            origHp.Add((float)fiMauHienTai.GetValue(hp));
            origHpMax.Add((float)fiMauToiDa.GetValue(hp));
            fiMauToiDa.SetValue(hp, 20000f);
            fiMauHienTai.SetValue(hp, 20000f);
            chosen.Add(e);
        }
    }

    await System.Threading.Tasks.Task.Delay(800);
    // Drop any staged enemy that fell off the mesh / died, keep the bookkeeping arrays aligned.
    for (int i = chosen.Count - 1; i >= 0; i--)
    {
        UnityEngine.AI.NavMeshAgent ea = chosen[i].GetComponent<UnityEngine.AI.NavMeshAgent>();
        bool meshOk = chosen[i] != null && !chosen[i].IsDead && ea != null && ea.isOnNavMesh &&
                      Mathf.Abs(chosen[i].transform.position.y - pl.position.y) < 3f;
        if (meshOk) continue;
        chosen.RemoveAt(i); origPos.RemoveAt(i); origHp.RemoveAt(i); origHpMax.RemoveAt(i);
    }

    sb.AppendLine("--- SETUP ---");
    sb.AppendLine("alive=" + alive.Count + " | enemiesTotal=" + all.Count + " | enemiesStaged=" + chosen.Count +
                  " | playerHP=" + (php != null ? php.MauHienTai.ToString("0") + "/" + php.MauToiDa.ToString("0") : "n/a"));
    sb.AppendLine("cfg: targetClaimPenalty=" + cfg.targetClaimPenalty + " targetLosBonus=" + cfg.targetLosBonus +
                  " targetThreatBonus=" + cfg.targetThreatBonus +
                  " | combatCommitDuration=" + cfg.combatCommitDuration + " | scanInterval=0.4");
    for (int i = 0; i < chosen.Count; i++)
    {
        sb.AppendLine("  staged[" + i + "] " + chosen[i].name + " pos=" + chosen[i].transform.position.ToString("0.00") +
                      " flatDistToPlayer=" + Vector3.Distance(
                          new Vector3(chosen[i].transform.position.x, 0f, chosen[i].transform.position.z),
                          new Vector3(pl.position.x, 0f, pl.position.z)).ToString("0.00"));
    }

    // ---- one measurement window per penalty value ----
    float[] penaltyValues = new float[] { cfg.targetClaimPenalty, 0f };
    string[] labels = new string[] { "SHIPPED penalty=" + cfg.targetClaimPenalty, "BASELINE penalty=0 (harness-only)" };
    float[] meanDistinct = new float[2];
    int[] maxClaimOut = new int[2];
    int[] framesAllOneOut = new int[2];
    int[] framesSplitOut = new int[2];

    for (int pass = 0; pass < 2; pass++)
    {
        for (int i = 0; i < alive.Count; i++) fiClaimPenalty.SetValue(alive[i], penaltyValues[pass]);
        // Reset the commitment lock so each pass starts from a clean target choice.
        var fiLock = typeof(SquadTeammate).GetField("targetLockUntil", BF);
        for (int i = 0; i < alive.Count; i++) fiLock.SetValue(alive[i], 0f);

        int win = 0, distinctSum = 0, distinctFrames = 0;
        int framesAllOne = 0, framesPerfectSplit = 0, maxClaim = 0;
        int[] hist = new int[alive.Count + 1];
        for (int step = 0; step < 240; step++)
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
                if (ae == null || ath == null || ae.IsDead || ath.DaChet) continue;
                targeted++;
                int id = ae.GetInstanceID();
                if (!ids.Contains(id)) ids.Add(id);
                for (int c = 0; c < chosen.Count; c++) if (chosen[c] == ae) claims[c]++;
            }
            int top = 0, bottom = 99;
            for (int c = 0; c < chosen.Count; c++)
            {
                int k = Mathf.Min(claims[c], hist.Length - 1);
                if (claims[c] > 0) hist[k]++;
                if (claims[c] > top) top = claims[c];
                if (claims[c] < bottom) bottom = claims[c];
            }
            if (top > maxClaim) maxClaim = top;
            if (targeted == alive.Count)
            {
                if (top == alive.Count) framesAllOne++;
                // Overkill metric: at least 3 of 4 allies on ONE enemy. With 3 enemies available a
                // de-stacked squad spreads at most 2+1+1, so this can only happen when the claim
                // penalty is absent.
                if (top >= 3) framesPerfectSplit++;
                distinctSum += ids.Count;
                distinctFrames++;
            }
        }
        meanDistinct[pass] = distinctFrames > 0 ? (float)distinctSum / distinctFrames : 0f;
        maxClaimOut[pass] = maxClaim;
        framesAllOneOut[pass] = framesAllOne;
        framesSplitOut[pass] = framesPerfectSplit;

        sb.AppendLine("--- " + labels[pass] + " (240 frames / 3.8 s) ---");
        sb.AppendLine("  frames3plusOnOneEnemy=" + framesPerfectSplit + "/" + win +
                      " framesAllOnOneEnemy=" + framesAllOne + "/" + win +
                      " maxAlliesOnOneEnemy=" + maxClaim +
                      " meanDistinctTargets=" + meanDistinct[pass].ToString("0.00") + "/" + chosen.Count);
        sb.AppendLine("  claimantHistogram (frames x allies per enemy): 1=" + hist[Mathf.Min(1, hist.Length - 1)] +
                      " 2=" + hist[Mathf.Min(2, hist.Length - 1)] +
                      " 3=" + hist[Mathf.Min(3, hist.Length - 1)] +
                      " 4=" + hist[Mathf.Min(4, hist.Length - 1)]);
    }
    for (int i = 0; i < alive.Count; i++) fiClaimPenalty.SetValue(alive[i], cfg.targetClaimPenalty);

    sb.AppendLine("--- SUMMARY ---");
    sb.AppendLine("  meanDistinctTargets: shipped=" + meanDistinct[0].ToString("0.00") +
                  " vs baseline=" + meanDistinct[1].ToString("0.00") +
                  " | delta=" + (meanDistinct[0] - meanDistinct[1]).ToString("0.00"));
    sb.AppendLine("  maxAlliesOnOneEnemy: shipped=" + maxClaimOut[0] + " vs baseline=" + maxClaimOut[1]);
    sb.AppendLine("  framesAllOnOneEnemy: shipped=" + framesAllOneOut[0] + " vs baseline=" + framesAllOneOut[1]);
    sb.AppendLine("  frames3plusOnOneEnemy: shipped=" + framesSplitOut[0] + " vs baseline=" + framesSplitOut[1]);

    bool passAll = chosen.Count == 3 && alive.Count == 4 &&
                   framesSplitOut[0] + 30 < framesSplitOut[1] &&
                   meanDistinct[0] >= meanDistinct[1];
    sb.AppendLine("  deStack=" + (passAll ? "PASS" : "FAIL"));
    System.IO.File.WriteAllText(outDir + "verify_destack.txt", sb.ToString(), new System.Text.UTF8Encoding(false));
}
finally
{
    SquadManager.SetScatterCombat(savedScatter);
    SquadManager.SetAllLatch(savedAll);
    for (int i = 0; i < alive.Count; i++)
    {
        fiClaimPenalty.SetValue(alive[i], cfg.targetClaimPenalty);
        if (alive[i] != null && !alive[i].IsDead) alive[i].ExecuteCommand(savedCmds[i]);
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
        UnityEngine.AI.NavMeshAgent ea = chosen[i].GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (ea != null && ea.isOnNavMesh) ea.Warp(origPos[i]);
    }
    if (php != null && !php.DaChet) php.HoiMau(php.MauToiDa);
}
return sb.ToString();
