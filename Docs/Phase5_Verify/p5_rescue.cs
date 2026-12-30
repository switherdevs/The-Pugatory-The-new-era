// Phase 5 Item 2b — "Gọi giúp đỡ" (Rescue Player) recall/escort contract:
//   A) ARRIVE  : squad warped ~18 m away -> dispatch RescuePlayer -> distance to Player decays,
//                every ally reaches the escort ring, RescueArriveCount increments, command reverts
//                to Follow and the escort slots stay spread (no stacking on one point).
//   B) CANCEL  : a new order mid-flight ends the rescue (no arrival, no timeout, command honoured).
//   C) TIMEOUT : if the Player cannot be reached in rescueTimeout the recall ends on the timeout
//                branch and reverts to Follow (rescueTimeout is temporarily shortened for the test).
//   D) SCATTER : the recall still works while "Phân tán chiến đấu" (scatter latch) is ON, i.e. the
//                rescue order outranks the scatter behaviour.
//
// HARNESS NOTE (honest): every living enemy is warped far outside the scan radius for the run so
// no enemy can interrupt the recall (restored in finally). Allies are warped away from the Player
// so the recall has to travel. In section C the private rescueTimeout field is temporarily set to
// 0.6 s so the timeout branch is observable in a test window (restored in finally). No shipped
// rescue / movement / combat code is modified or bypassed: the real DispatchCommand ->
// ExecuteCommand -> TickRescue path runs.
var sb = new System.Text.StringBuilder();
string outDir = @"D:\unity 3d\Pugatory the new era ultra\Docs\Phase5_Verify\";
sb.AppendLine("=== PHASE 5 ITEM 2b: RESCUE PLAYER (ARRIVE / CANCEL / TIMEOUT / SCATTER) ===");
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
var fiAllyHealth = typeof(SquadTeammate).GetField("health", BF);
var fiRescueTimeout = typeof(SquadTeammate).GetField("rescueTimeout", BF);
var fiArriveRadius = typeof(SquadTeammate).GetField("rescueArriveRadius", BF);
var fiSlotRadius = typeof(SquadTeammate).GetField("rescueSlotRadius", BF);

HealthSystem php = pl.GetComponent<HealthSystem>();
if (php == null) php = pl.GetComponentInParent<HealthSystem>();

sb.AppendLine("alive=" + alive.Count +
              " | cfg: rescueArriveRadius=" + cfg.rescueArriveRadius +
              " rescueTimeout=" + cfg.rescueTimeout +
              " rescueSlotRadius=" + cfg.rescueSlotRadius +
              " rescueSpeedMultiplier=" + cfg.rescueSpeedMultiplier);
sb.AppendLine("private fields: arriveRadius=" + ((float)fiArriveRadius.GetValue(alive[0])).ToString("0.00") +
              " timeout=" + ((float)fiRescueTimeout.GetValue(alive[0])).ToString("0.00") +
              " slotRadius=" + ((float)fiSlotRadius.GetValue(alive[0])).ToString("0.00"));

bool allLatchBefore = SquadManager.AllLatch;
bool scatterBefore = SquadManager.ScatterCombat;
SquadCommand[] cmdsBefore = new SquadCommand[alive.Count];
Vector3[] allyPosBefore = new Vector3[alive.Count];
float[] timeoutBefore = new float[alive.Count];
int[] startBefore = new int[alive.Count];
int[] arriveBefore = new int[alive.Count];
int[] timeoutCountBefore = new int[alive.Count];
for (int i = 0; i < alive.Count; i++)
{
    cmdsBefore[i] = alive[i].CurrentCommand;
    allyPosBefore[i] = alive[i].transform.position;
    timeoutBefore[i] = (float)fiRescueTimeout.GetValue(alive[i]);
    startBefore[i] = alive[i].RescueStartCount;
    arriveBefore[i] = alive[i].RescueArriveCount;
    timeoutCountBefore[i] = alive[i].RescueTimeoutCount;
}

var all = EnemyAI.AllEnemies;
var enemyHome = new System.Collections.Generic.Dictionary<EnemyAI, Vector3>();
for (int i = 0; i < all.Count; i++)
    if (all[i] != null && !all[i].IsDead) enemyHome[all[i]] = all[i].transform.position;

try
{
    // ---- park every enemy far away so nothing can interrupt the recall ----
    Vector3 farPoint = pl.position + new Vector3(120f, 0f, 120f);
    UnityEngine.AI.NavMeshHit hFar;
    bool farOk = UnityEngine.AI.NavMesh.SamplePosition(farPoint, out hFar, 60f, UnityEngine.AI.NavMesh.AllAreas);
    int parked = 0;
    if (farOk)
    {
        for (int e = 0; e < all.Count; e++)
        {
            EnemyAI en = all[e];
            if (en == null || en.IsDead) continue;
            UnityEngine.AI.NavMeshAgent ea = en.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (ea == null || !ea.isOnNavMesh) continue;
            if (ea.Warp(hFar.position)) parked++;
        }
    }
    sb.AppendLine("enemiesParkedFar=" + parked + " (farOk=" + farOk + ")");

    SquadManager.SetAllLatch(true);
    SquadManager.SetScatterCombat(false);

    // ================= A) ARRIVE =================
    sb.AppendLine("--- A) ARRIVE: recall from ~18 m ---");
    for (int i = 0; i < alive.Count; i++)
    {
        SquadTeammate m = alive[i];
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
    await System.Threading.Tasks.Task.Delay(300);

    float[] startDist = new float[alive.Count];
    float[] minDist = new float[alive.Count];
    float[] arrivedAt = new float[alive.Count];
    for (int i = 0; i < alive.Count; i++)
    {
        startDist[i] = Vector3.Distance(alive[i].transform.position, pl.position);
        minDist[i] = startDist[i];
        arrivedAt[i] = -1f;
    }
    float t0 = UnityEngine.Time.time;
    mgr.DispatchCommand(SquadCommand.RescuePlayer);
    int aFrames = 0;
    for (int step = 0; step < 500; step++)
    {
        await System.Threading.Tasks.Task.Delay(16);
        if (php != null && !php.DaChet) php.HoiMau(php.MauToiDa);
        for (int hi = 0; hi < alive.Count; hi++)
            if (alive[hi] != null && !alive[hi].IsDead) fiAllyHealth.SetValue(alive[hi], alive[hi].MaxHealth);
        aFrames++;
        bool anyRescuing = false;
        for (int i = 0; i < alive.Count; i++)
        {
            SquadTeammate m = alive[i];
            if (m == null || m.IsDead) continue;
            if (m.IsRescuing) anyRescuing = true;
            float dd = Vector3.Distance(m.transform.position, pl.position);
            if (dd < minDist[i]) minDist[i] = dd;
            if (arrivedAt[i] < 0f && m.RescueArriveCount > arriveBefore[i])
                arrivedAt[i] = UnityEngine.Time.time - t0;
        }
        if (!anyRescuing && step > 10) break;
    }
    int arrivedCount = 0, startCount = 0;
    for (int i = 0; i < alive.Count; i++)
    {
        if (alive[i].RescueArriveCount > arriveBefore[i]) arrivedCount++;
        if (alive[i].RescueStartCount > startBefore[i]) startCount++;
    }
    float minPairGap = float.MaxValue;
    for (int i = 0; i < alive.Count; i++)
    {
        for (int j = i + 1; j < alive.Count; j++)
        {
            float g = Vector3.Distance(alive[i].transform.position, alive[j].transform.position);
            if (g < minPairGap) minPairGap = g;
        }
    }
    sb.AppendLine("  frames=" + aFrames + " rescueStarts=" + startCount + " arrived=" + arrivedCount + "/" + alive.Count);
    for (int i = 0; i < alive.Count; i++)
    {
        sb.AppendLine("  #" + alive[i].SquadIndex + " " + alive[i].DisplayName +
                      " startDist=" + startDist[i].ToString("0.00") + " m -> minDist=" + minDist[i].ToString("0.00") + " m" +
                      " arriveCount+=" + (alive[i].RescueArriveCount - arriveBefore[i]) +
                      " arriveTime=" + (arrivedAt[i] >= 0f ? arrivedAt[i].ToString("0.00") + " s" : "n/a") +
                      " endCommand=" + alive[i].CurrentCommand +
                      " isRescuing=" + alive[i].IsRescuing);
    }
    sb.AppendLine("  escortSlotsMinPairGap=" + (minPairGap == float.MaxValue ? "n/a" : minPairGap.ToString("0.00") + " m") +
                  " (slotRadius=" + cfg.rescueSlotRadius + " m)");

    // ================= B) CANCEL =================
    sb.AppendLine("--- B) CANCEL: new order mid-flight ends the rescue ---");
    for (int i = 0; i < alive.Count; i++)
    {
        SquadTeammate m = alive[i];
        UnityEngine.AI.NavMeshAgent ma = m.GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (ma == null || !ma.isOnNavMesh) continue;
        Vector3 want = pl.position + Quaternion.Euler(0f, 90f * i + 45f, 0f) * Vector3.forward * 18f;
        UnityEngine.AI.NavMeshHit h4;
        if (UnityEngine.AI.NavMesh.SamplePosition(want, out h4, 10f, UnityEngine.AI.NavMesh.AllAreas)) ma.Warp(h4.position);
    }
    await System.Threading.Tasks.Task.Delay(300);
    int[] arriveB = new int[alive.Count];
    int[] timeoutB = new int[alive.Count];
    for (int i = 0; i < alive.Count; i++)
    {
        arriveB[i] = alive[i].RescueArriveCount;
        timeoutB[i] = alive[i].RescueTimeoutCount;
    }
    mgr.DispatchCommand(SquadCommand.RescuePlayer);
    await System.Threading.Tasks.Task.Delay(250);
    int rescuingMid = 0;
    for (int i = 0; i < alive.Count; i++) if (alive[i].IsRescuing) rescuingMid++;
    mgr.DispatchCommand(SquadCommand.HoldPosition);
    await System.Threading.Tasks.Task.Delay(300);
    int rescuingAfter = 0, cmdOk = 0;
    for (int i = 0; i < alive.Count; i++)
    {
        if (alive[i].IsRescuing) rescuingAfter++;
        if (alive[i].CurrentCommand == SquadCommand.HoldPosition) cmdOk++;
    }
    int arriveDeltaB = 0, timeoutDeltaB = 0;
    for (int i = 0; i < alive.Count; i++)
    {
        arriveDeltaB += alive[i].RescueArriveCount - arriveB[i];
        timeoutDeltaB += alive[i].RescueTimeoutCount - timeoutB[i];
    }
    sb.AppendLine("  rescuingMidFlight=" + rescuingMid + "/" + alive.Count +
                  " afterNewOrder=" + rescuingAfter +
                  " commandHonoured=" + cmdOk + "/" + alive.Count +
                  " arriveDelta=" + arriveDeltaB + " timeoutDelta=" + timeoutDeltaB);

    // ================= C) TIMEOUT =================
    sb.AppendLine("--- C) TIMEOUT: unreachable Player -> recall ends on the timeout branch ---");
    // HARNESS PIN: shorten the private rescueTimeout to 0.6 s so the timeout branch is observable
    // inside a test window; restored in finally.
    for (int i = 0; i < alive.Count; i++) fiRescueTimeout.SetValue(alive[i], 0.6f);
    // Hold every ally in place with its agent pinned so it cannot reach the Player in time.
    var allyAgents = new System.Collections.Generic.List<UnityEngine.AI.NavMeshAgent>();
    var allyAgentWas = new System.Collections.Generic.List<bool>();
    for (int i = 0; i < alive.Count; i++)
    {
        SquadTeammate m = alive[i];
        UnityEngine.AI.NavMeshAgent ma = m.GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (ma == null || !ma.isOnNavMesh) continue;
        Vector3 want = pl.position + Quaternion.Euler(0f, 90f * i + 45f, 0f) * Vector3.forward * 18f;
        UnityEngine.AI.NavMeshHit h5;
        if (UnityEngine.AI.NavMesh.SamplePosition(want, out h5, 10f, UnityEngine.AI.NavMesh.AllAreas)) ma.Warp(h5.position);
    }
    await System.Threading.Tasks.Task.Delay(250);
    int[] timeoutC = new int[alive.Count];
    int[] arriveC = new int[alive.Count];
    for (int i = 0; i < alive.Count; i++)
    {
        timeoutC[i] = alive[i].RescueTimeoutCount;
        arriveC[i] = alive[i].RescueArriveCount;
        // Pin the component off so the agent cannot close the gap; TickRescue still runs on the
        // other allies? No - pinning the component stops TickRescue entirely, so instead pin the
        // agent destination by freezing it via isStopped every frame below.
    }
    mgr.DispatchCommand(SquadCommand.RescuePlayer);
    for (int step = 0; step < 90; step++)
    {
        await System.Threading.Tasks.Task.Delay(16);
        for (int i = 0; i < alive.Count; i++)
        {
            UnityEngine.AI.NavMeshAgent ma = alive[i].GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (ma != null && ma.isOnNavMesh)
            {
                ma.isStopped = true;   // harness pin: freeze travel so arrival is impossible
                if (step == 0) { allyAgents.Add(ma); allyAgentWas.Add(false); }
            }
        }
    }
    int timeoutDeltaC = 0, arriveDeltaC = 0, cmdReverted = 0;
    for (int i = 0; i < alive.Count; i++)
    {
        timeoutDeltaC += alive[i].RescueTimeoutCount - timeoutC[i];
        arriveDeltaC += alive[i].RescueArriveCount - arriveC[i];
        if (alive[i].CurrentCommand == SquadCommand.Follow) cmdReverted++;
    }
    sb.AppendLine("  timeoutCountDelta=" + timeoutDeltaC + "/" + alive.Count +
                  " arriveDelta=" + arriveDeltaC +
                  " revertedToFollow=" + cmdReverted + "/" + alive.Count +
                  " (rescueTimeout pinned to 0.6 s, ally agents frozen so arrival is impossible)");
    for (int i = 0; i < allyAgents.Count; i++)
    {
        if (allyAgents[i] != null && allyAgents[i].isOnNavMesh) allyAgents[i].isStopped = false;
    }
    for (int i = 0; i < alive.Count; i++) fiRescueTimeout.SetValue(alive[i], timeoutBefore[i]);

    // ================= D) SCATTER LATCH ON =================
    sb.AppendLine("--- D) SCATTER LATCH ON: recall still outranks scatter ---");
    SquadManager.SetScatterCombat(true);
    for (int i = 0; i < alive.Count; i++)
    {
        SquadTeammate m = alive[i];
        UnityEngine.AI.NavMeshAgent ma = m.GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (ma == null || !ma.isOnNavMesh) continue;
        Vector3 want = pl.position + Quaternion.Euler(0f, 90f * i + 20f, 0f) * Vector3.forward * 18f;
        UnityEngine.AI.NavMeshHit h6;
        if (UnityEngine.AI.NavMesh.SamplePosition(want, out h6, 10f, UnityEngine.AI.NavMesh.AllAreas)) ma.Warp(h6.position);
    }
    await System.Threading.Tasks.Task.Delay(300);
    float[] startD = new float[alive.Count];
    float[] minD = new float[alive.Count];
    int[] arriveD = new int[alive.Count];
    for (int i = 0; i < alive.Count; i++)
    {
        startD[i] = Vector3.Distance(alive[i].transform.position, pl.position);
        minD[i] = startD[i];
        arriveD[i] = alive[i].RescueArriveCount;
    }
    mgr.DispatchCommand(SquadCommand.RescuePlayer);
    for (int step = 0; step < 500; step++)
    {
        await System.Threading.Tasks.Task.Delay(16);
        if (php != null && !php.DaChet) php.HoiMau(php.MauToiDa);
        for (int hi = 0; hi < alive.Count; hi++)
            if (alive[hi] != null && !alive[hi].IsDead) fiAllyHealth.SetValue(alive[hi], alive[hi].MaxHealth);
        bool anyRescuingD = false;
        for (int i = 0; i < alive.Count; i++)
        {
            if (alive[i].IsRescuing) anyRescuingD = true;
            float dd = Vector3.Distance(alive[i].transform.position, pl.position);
            if (dd < minD[i]) minD[i] = dd;
        }
        if (!anyRescuingD && step > 10) break;
    }
    int arrivedD = 0;
    for (int i = 0; i < alive.Count; i++) if (alive[i].RescueArriveCount > arriveD[i]) arrivedD++;
    for (int i = 0; i < alive.Count; i++)
    {
        sb.AppendLine("  #" + alive[i].SquadIndex + " startDist=" + startD[i].ToString("0.00") +
                      " m -> minDist=" + minD[i].ToString("0.00") + " m" +
                      " arriveCount+=" + (alive[i].RescueArriveCount - arriveD[i]));
    }
    sb.AppendLine("  arrivedWhileScatterOn=" + arrivedD + "/" + alive.Count +
                  " scatterLatchDuringTest=True");

    // ================= SUMMARY =================
    bool arriveOk = arrivedCount == alive.Count && startCount == alive.Count;
    bool decayOk = true;
    for (int i = 0; i < alive.Count; i++) if (!(minDist[i] <= startDist[i] - 5f)) decayOk = false;
    bool cancelOk = rescuingMid > 0 && rescuingAfter == 0 && cmdOk == alive.Count && arriveDeltaB == 0 && timeoutDeltaB == 0;
    bool timeoutOk = timeoutDeltaC == alive.Count && arriveDeltaC == 0 && cmdReverted == alive.Count;
    bool scatterOk = arrivedD == alive.Count;
    sb.AppendLine("--- SUMMARY ---");
    sb.AppendLine("  A arrive : arrived=" + arrivedCount + "/" + alive.Count + " starts=" + startCount +
                  " distDecay(>5m)=" + decayOk);
    sb.AppendLine("  B cancel : midFlight=" + rescuingMid + " afterOrder=" + rescuingAfter +
                  " commandHonoured=" + cmdOk + " spuriousArrive=" + arriveDeltaB + " spuriousTimeout=" + timeoutDeltaB);
    sb.AppendLine("  C timeout: timeoutCount=" + timeoutDeltaC + " arrive=" + arriveDeltaC +
                  " revertedToFollow=" + cmdReverted);
    sb.AppendLine("  D scatter: arrivedWithLatchOn=" + arrivedD + "/" + alive.Count);
    bool passAll = arriveOk && decayOk && cancelOk && timeoutOk && scatterOk;
    sb.AppendLine("  rescue=" + (passAll ? "PASS" : "FAIL"));
    System.IO.File.WriteAllText(outDir + "verify_rescue.txt", sb.ToString(), new System.Text.UTF8Encoding(false));
}
finally
{
    SquadManager.SetScatterCombat(scatterBefore);
    SquadManager.SetAllLatch(allLatchBefore);
    for (int i = 0; i < alive.Count; i++)
    {
        if (alive[i] == null) continue;
        fiRescueTimeout.SetValue(alive[i], timeoutBefore[i]);
        UnityEngine.AI.NavMeshAgent ma = alive[i].GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (ma != null && ma.isOnNavMesh) { ma.isStopped = false; ma.Warp(allyPosBefore[i]); }
        if (!alive[i].IsDead) alive[i].ExecuteCommand(cmdsBefore[i]);
    }
    for (int e = 0; e < all.Count; e++)
    {
        EnemyAI en = all[e];
        if (en == null || en.IsDead) continue;
        if (!enemyHome.ContainsKey(en)) continue;
        UnityEngine.AI.NavMeshAgent ea = en.GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (ea != null && ea.isOnNavMesh) ea.Warp(enemyHome[en]);
    }
    if (php != null && !php.DaChet) php.HoiMau(php.MauToiDa);
}
return sb.ToString();
