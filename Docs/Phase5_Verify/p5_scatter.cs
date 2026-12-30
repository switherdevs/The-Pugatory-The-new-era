// Phase 5 Item 3b — "Phân tán chiến đấu" (scatter latch) + sticky anchor, measured directly on
// the shipped ResolveScatterPoint() so the wedge radius is deterministic (a live fight keeps
// pushing allies into melee range where the wedge resolver is legitimately never called).
//
// HARNESS NOTE (honest): this calls the real private ResolveScatterPoint(targetPos, dist) with a
// fixed NavMesh target point and a fixed dist, clears its sticky cache between samples, and
// restores the latch + cache fields afterwards. No combat rule is bypassed - the same function
// the live TickStrafe path calls is the one measured.
var sb = new System.Text.StringBuilder();
string outDir = @"D:\unity 3d\Pugatory the new era ultra\Docs\Phase5_Verify\";
sb.AppendLine("=== PHASE 5 ITEM 3b: SCATTER LATCH + STICKY ANCHOR (DIRECT) ===");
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
var fiCache = typeof(SquadTeammate).GetField("scatterPointCache", BF);
var fiCacheId = typeof(SquadTeammate).GetField("scatterCacheTargetId", BF);
var fiCacheLatch = typeof(SquadTeammate).GetField("scatterCacheLatch", BF);
var fiCacheUntil = typeof(SquadTeammate).GetField("scatterCacheUntil", BF);
var fiAttackTarget = typeof(SquadTeammate).GetField("attackTarget", BF);
var mResolve = typeof(SquadTeammate).GetMethod("ResolveScatterPoint",
    BF | System.Reflection.BindingFlags.Instance);
if (mResolve == null) { sb.AppendLine("FATAL: ResolveScatterPoint not found"); return sb.ToString(); }

bool savedScatter = SquadManager.ScatterCombat;
sb.AppendLine("alive=" + alive.Count + " | method=" + mResolve.Name +
              " | cfg.scatterCombatRadius=" + cfg.scatterCombatRadius +
              " cohesive=" + cfg.scatterCombatCohesiveRadius +
              " sticky=" + cfg.scatterCombatStickyDuration +
              " bandMin=" + cfg.rangedBandMin + " flank=" + cfg.scatterFlankRadius);

// Pick an open NavMesh target point ~10 m from the Player with room to spread.
Vector3 targetPos = pl.position;
bool found = false;
for (int r = 10; r <= 16 && !found; r += 2)
{
    for (int a = 0; a < 360; a += 30)
    {
        Vector3 cand = pl.position + Quaternion.Euler(0f, a, 0f) * Vector3.forward * r;
        UnityEngine.AI.NavMeshHit hit;
        if (!UnityEngine.AI.NavMesh.SamplePosition(cand, out hit, 6f, UnityEngine.AI.NavMesh.AllAreas))
            continue;
        // Require flat ground and a clear 8 m ring around it (so every wedge has a NavMesh landing).
        bool ringOk = true;
        for (int k = 0; k < 8; k++)
        {
            Vector3 p = hit.position + Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward * 8f;
            UnityEngine.AI.NavMeshHit h2;
            if (!UnityEngine.AI.NavMesh.SamplePosition(p, out h2, 2f, UnityEngine.AI.NavMesh.AllAreas) ||
                Mathf.Abs(h2.position.y - hit.position.y) > 1.5f) { ringOk = false; break; }
        }
        if (!ringOk) continue;
        targetPos = hit.position;
        found = true;
        break;
    }
}
sb.AppendLine("targetPos=" + targetPos.ToString("0.00") + " (ring8mClear=" + found +
              ", flatDistToPlayer=" + Vector3.Distance(
                  new Vector3(targetPos.x, 0f, targetPos.z),
                  new Vector3(pl.position.x, 0f, pl.position.z)).ToString("0.00") + " m)");

// Fake "enemy" target id: any live enemy's HealthSystem keeps targetId non-zero and stable.
HealthSystem anyHp = null;
var all = EnemyAI.AllEnemies;
for (int i = 0; i < all.Count && anyHp == null; i++)
    if (all[i] != null && !all[i].IsDead) anyHp = all[i].GetComponent<HealthSystem>();
sb.AppendLine("targetIdSource=" + (anyHp != null ? anyHp.name : "none"));

// Saved per-ally state for the finally block.
Vector3[] savedCache = new Vector3[alive.Count];
int[] savedCacheId = new int[alive.Count];
bool[] savedCacheLatch = new bool[alive.Count];
float[] savedCacheUntil = new float[alive.Count];
HealthSystem[] savedAttackTarget = new HealthSystem[alive.Count];
for (int i = 0; i < alive.Count; i++)
{
    savedCache[i] = (Vector3)fiCache.GetValue(alive[i]);
    savedCacheId[i] = (int)fiCacheId.GetValue(alive[i]);
    savedCacheLatch[i] = (bool)fiCacheLatch.GetValue(alive[i]);
    savedCacheUntil[i] = (float)fiCacheUntil.GetValue(alive[i]);
    savedAttackTarget[i] = (HealthSystem)fiAttackTarget.GetValue(alive[i]);
}

try
{
    float[] onR = new float[alive.Count];
    float[] offR = new float[alive.Count];
    int stickyHoldFrames = 0, stickyMoved = 0;
    float[] pairGapOn = new float[alive.Count];
    float[] pairGapOff = new float[alive.Count];

    for (int pass = 0; pass < 2; pass++)
    {
        bool latchOn = pass == 0;
        SquadManager.SetScatterCombat(latchOn);
        for (int i = 0; i < alive.Count; i++)
        {
            SquadTeammate m = alive[i];
            // Force a fresh resolve: clear the sticky cache and bind a stable target id.
            fiCache.SetValue(m, Vector3.zero);
            fiCacheId.SetValue(m, 0);
            fiCacheUntil.SetValue(m, 0f);
            fiAttackTarget.SetValue(m, anyHp);

            object[] args = new object[] { targetPos, 12f };
            Vector3 p = (Vector3)mResolve.Invoke(m, args);
            Vector3 d = p - targetPos; d.y = 0f;
            float radius = d.magnitude;
            if (latchOn) onR[i] = radius; else offR[i] = radius;

            // Pairwise spread between the 4 wedges.
            float minGap = float.MaxValue;
            for (int j = 0; j < alive.Count; j++)
            {
                if (j == i) continue;
                // Recompute the other ally's wedge in the same latch state (fresh resolve).
                fiCache.SetValue(alive[j], Vector3.zero);
                fiCacheId.SetValue(alive[j], 0);
                fiCacheUntil.SetValue(alive[j], 0f);
                fiAttackTarget.SetValue(alive[j], anyHp);
                Vector3 pj = (Vector3)mResolve.Invoke(alive[j], new object[] { targetPos, 12f });
                float gap = Vector3.Distance(
                    new Vector3(p.x, 0f, p.z), new Vector3(pj.x, 0f, pj.z));
                if (gap < minGap) minGap = gap;
            }
            if (latchOn) pairGapOn[i] = minGap; else pairGapOff[i] = minGap;

            sb.AppendLine("  [" + (latchOn ? "ON " : "OFF") + "] #" + m.SquadIndex + " " + m.DisplayName +
                          " wedgeRadius=" + radius.ToString("0.00") + " m" +
                          " anchor=" + p.ToString("0.00") +
                          " minGapToOtherAnchor=" + minGap.ToString("0.00") + " m");
        }
    }

    // ---- sticky anchor: inside the window the cached point must not move, even if the target
    // point it was resolved against changes. ----
    // HARNESS PIN: the probe ally's own Update() also calls ResolveScatterPoint every combat
    // repath, which would overwrite the cache under us; the component is disabled for the
    // duration of this measurement only and re-enabled in finally.
    SquadManager.SetScatterCombat(true);
    SquadTeammate probe = alive[0];
    bool probeWasEnabled = probe.enabled;
    bool reResolved = false;
    probe.enabled = false;
    try
    {
        fiCache.SetValue(probe, Vector3.zero);
        fiCacheId.SetValue(probe, 0);
        fiCacheUntil.SetValue(probe, 0f);
        fiAttackTarget.SetValue(probe, anyHp);
        Vector3 first = (Vector3)mResolve.Invoke(probe, new object[] { targetPos, 12f });
        float until = (float)fiCacheUntil.GetValue(probe);
        Vector3 drifted = targetPos + new Vector3(3.5f, 0f, -2.5f);
        int probes = 0;
        while (UnityEngine.Time.time < until && probes < 200)
        {
            await System.Threading.Tasks.Task.Delay(16);
            // Re-check AFTER the delay: the sample must be taken while the window is still open,
            // otherwise the boundary sample would legitimately re-resolve and be miscounted.
            if (UnityEngine.Time.time >= until) break;
            Vector3 again = (Vector3)mResolve.Invoke(probe, new object[] { drifted, 12f });
            probes++;
            if (Vector3.Distance(again, first) < 0.001f) stickyHoldFrames++;
            else stickyMoved++;
        }
        Vector3 afterWindow = (Vector3)mResolve.Invoke(probe, new object[] { drifted, 12f });
        reResolved = Vector3.Distance(afterWindow, first) > 0.01f;

        sb.AppendLine("--- STICKY ANCHOR (window=" + cfg.scatterCombatStickyDuration + " s) ---");
        sb.AppendLine("  firstAnchor=" + first.ToString("0.00") + " cacheUntil=" + until.ToString("0.00"));
        sb.AppendLine("  probesInsideWindow=" + probes + " held=" + stickyHoldFrames + " moved=" + stickyMoved);
        sb.AppendLine("  afterWindowAnchor=" + afterWindow.ToString("0.00") + " reResolved=" + reResolved +
                      " delta=" + Vector3.Distance(afterWindow, first).ToString("0.00") + " m");
    }
    finally
    {
        probe.enabled = probeWasEnabled;
    }

    float onMean = 0f, offMean = 0f, gapOnMean = 0f, gapOffMean = 0f;
    for (int i = 0; i < alive.Count; i++)
    {
        onMean += onR[i]; offMean += offR[i];
        gapOnMean += pairGapOn[i]; gapOffMean += pairGapOff[i];
    }
    onMean /= alive.Count; offMean /= alive.Count;
    gapOnMean /= alive.Count; gapOffMean /= alive.Count;

    sb.AppendLine("--- SUMMARY ---");
    sb.AppendLine("  meanWedgeRadius: ON=" + onMean.ToString("0.00") + " m | OFF=" + offMean.ToString("0.00") +
                  " m | delta=" + (onMean - offMean).ToString("0.00") + " m");
    sb.AppendLine("  expected: ON=clamp(" + cfg.scatterCombatRadius + ", floor " +
                  (cfg.rangedBandMin + 0.5f).ToString("0.00") + ", ceil " + cfg.scatterFlankRadius +
                  ") = " + Mathf.Clamp(cfg.scatterCombatRadius, cfg.rangedBandMin + 0.5f, Mathf.Max(cfg.rangedBandMin + 0.5f, cfg.scatterFlankRadius)).ToString("0.00") +
                  " ; OFF=clamp(min(12," + cfg.scatterCombatCohesiveRadius + "), same) = " +
                  Mathf.Clamp(Mathf.Min(12f, cfg.scatterCombatCohesiveRadius), cfg.rangedBandMin + 0.5f, Mathf.Max(cfg.rangedBandMin + 0.5f, cfg.scatterFlankRadius)).ToString("0.00"));
    sb.AppendLine("  meanMinAnchorGap: ON=" + gapOnMean.ToString("0.00") + " m | OFF=" + gapOffMean.ToString("0.00") +
                  " m | delta=" + (gapOnMean - gapOffMean).ToString("0.00") + " m");
    sb.AppendLine("  sticky: held=" + stickyHoldFrames + " moved=" + stickyMoved +
                  " reResolvedAfterWindow=" + reResolved);

    bool passAll = onMean > offMean + 1f && gapOnMean > gapOffMean + 0.5f &&
                   stickyMoved == 0 && stickyHoldFrames > 0 && reResolved;
    sb.AppendLine("  scatterLatch=" + (passAll ? "PASS" : "FAIL"));
    System.IO.File.WriteAllText(outDir + "verify_scatter.txt", sb.ToString(), new System.Text.UTF8Encoding(false));
}
finally
{
    SquadManager.SetScatterCombat(savedScatter);
    for (int i = 0; i < alive.Count; i++)
    {
        fiCache.SetValue(alive[i], savedCache[i]);
        fiCacheId.SetValue(alive[i], savedCacheId[i]);
        fiCacheLatch.SetValue(alive[i], savedCacheLatch[i]);
        fiCacheUntil.SetValue(alive[i], savedCacheUntil[i]);
        fiAttackTarget.SetValue(alive[i], savedAttackTarget[i]);
    }
}
return sb.ToString();
