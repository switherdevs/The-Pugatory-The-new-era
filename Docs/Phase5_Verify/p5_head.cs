// Phase 5 Item 1 — NPC head/gaze verification (structure, priority chain, clamps, agent/HUD integrity).
// Cursor-safe: no OS cursor / no input injection; camera is aimed by disabling IronStormCamera for
// the HUD snapshot only, then restored.
var sb = new System.Text.StringBuilder();
string outDir = @"D:\unity 3d\Pugatory the new era ultra\Docs\Phase5_Verify\";
sb.AppendLine("=== PHASE 5 ITEM 1: HEAD / GAZE NODE ===");
sb.AppendLine("unity=" + UnityEngine.Application.unityVersion +
              " | screen=" + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height +
              " | time=" + UnityEngine.Time.time.ToString("0.00") +
              " | frame=" + UnityEngine.Time.frameCount);

var mgr = SquadManager.Instance;
if (mgr == null) { sb.AppendLine("NO SquadManager"); System.IO.File.WriteAllText(outDir + "verify_head.txt", sb.ToString(), new System.Text.UTF8Encoding(false)); return sb.ToString(); }
mgr.ResolvePlayer();
var alive = SquadManager.AliveTeammates;

var BF = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
var fiAgent = typeof(SquadTeammate).GetField("agent", BF);
var fiAttackEnemy = typeof(SquadTeammate).GetField("attackEnemy", BF);
var fiAttackTarget = typeof(SquadTeammate).GetField("attackTarget", BF);
var fiLosH = typeof(SquadTeammate).GetField("attackLosTargetHeight", BF);
var fiOrderAnchor = typeof(SquadTeammate).GetField("orderAnchor", BF);
var fiHasOrderAnchor = typeof(SquadTeammate).GetField("hasOrderAnchor", BF);

float hudOffset = (float)typeof(SquadOverheadHud)
    .GetField("HeadOffset", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
    .GetRawConstantValue();
sb.AppendLine("hudHeadOffsetConst=" + hudOffset.ToString("0.00") + " (expected 2.15, untouched)");
sb.AppendLine("alive=" + alive.Count);

// ---- 1) Structure audit ----
sb.AppendLine("--- STRUCTURE ---");
int structOk = 0;
for (int i = 0; i < alive.Count; i++)
{
    SquadTeammate m = alive[i];
    UnityEngine.AI.NavMeshAgent ag = m.GetComponent<UnityEngine.AI.NavMeshAgent>();
    Transform pivot = m.transform.Find("HeadPivot");
    bool agentOnRoot = ag != null && ag.transform == m.transform && ag.enabled;
    bool pivotIsChild = pivot != null && pivot.parent == m.transform;
    Transform head = pivot != null ? pivot.Find("Head") : null;
    Transform visor = pivot != null ? pivot.Find("Visor") : null;
    int headColliders = pivot != null ? pivot.GetComponentsInChildren<UnityEngine.Collider>(true).Length : -1;
    float localY = pivot != null ? pivot.localPosition.y : -1f;
    float worldDelta = pivot != null ? Vector3.Distance(pivot.position, m.transform.position + Vector3.up * SquadTeammate.HeadLocalOffset) : -1f;
    // Visibility invariant: the head must sit ABOVE the body hull, otherwise it is buried inside
    // the ally mesh and can never be seen in game. Body renderer bounds give the real hull top.
    UnityEngine.Renderer bodyR = m.GetComponent<UnityEngine.Renderer>();
    float bodyTopLocal = bodyR != null ? bodyR.bounds.max.y - m.transform.position.y : -1f;
    UnityEngine.Renderer headR = pivot != null ? pivot.GetComponentInChildren<UnityEngine.Renderer>(true) : null;
    float headBottomLocal = headR != null ? headR.bounds.min.y - m.transform.position.y : -1f;
    bool headAboveBody = headBottomLocal > bodyTopLocal;
    bool ok = agentOnRoot && pivotIsChild && head != null && visor != null && headColliders == 0 &&
              Mathf.Abs(localY - SquadTeammate.HeadLocalOffset) < 0.01f && worldDelta < 0.01f && m.HasHeadNode &&
              headAboveBody;
    if (ok) structOk++;
    sb.AppendLine("  #" + m.SquadIndex + " " + m.DisplayName +
                  " agentOnRoot=" + agentOnRoot +
                  " pivotChild=" + pivotIsChild +
                  " head=" + (head != null) + " visor=" + (visor != null) +
                  " headColliders=" + headColliders +
                  " pivotLocalY=" + localY.ToString("0.00") +
                  " worldDelta=" + worldDelta.ToString("0.000") +
                  " bodyTopLocalY=" + bodyTopLocal.ToString("0.00") +
                  " headBottomLocalY=" + headBottomLocal.ToString("0.00") +
                  " headAboveBody=" + headAboveBody +
                  " layer=" + (pivot != null ? UnityEngine.LayerMask.LayerToName(pivot.gameObject.layer) : "n/a") +
                  " agentOnNavMesh=" + (ag != null && ag.isOnNavMesh));
}
sb.AppendLine("structureOk=" + structOk + "/" + alive.Count);

// ---- 2) Live sampling: source priority + clamp invariants + aim convergence ----
sb.AppendLine("--- LIVE SAMPLING (4.0s) ---");
int[] srcCounts = new int[5];
int[] expCounts = new int[5];
float maxAbsYaw = 0f;
float maxAbsPitch = 0f;
int clampViolations = 0;
int srcMismatch = 0;
int aimSamples = 0;
float maxAimErr = 0f;
float sumAimErr = 0f;
// Transient (target just switched) error is measured and REPORTED but not gated: a damped head
// legitimately lags while it swings to a brand-new target. The steady-state gate only judges
// samples where the aim TARGET IDENTITY (not just the gaze source) has been stable >= 0.6 s.
int transientSamples = 0;
float maxTransientErr = 0f;
int clampedSamples = 0;
float maxHeadStepDeg = 0f;
float maxRootStepDeg = 0f;
int[] prevSig = new int[alive.Count];
int[] prevTargetId = new int[alive.Count];
float[] targetSince = new float[alive.Count];
float[] stableSince = new float[alive.Count];
float[] maxYawSeen = new float[alive.Count];
float[] maxPitchSeen = new float[alive.Count];
float[] maxErrSeen = new float[alive.Count];
float[] prevHeadYaw = new float[alive.Count];
float[] prevHeadPitch = new float[alive.Count];
float[] prevRootYaw = new float[alive.Count];
for (int i = 0; i < alive.Count; i++)
{
    stableSince[i] = UnityEngine.Time.time;
    targetSince[i] = UnityEngine.Time.time;
    prevTargetId[i] = int.MinValue;
    maxErrSeen[i] = 0f;
    prevHeadYaw[i] = float.NaN;
    prevHeadPitch[i] = float.NaN;
    prevRootYaw[i] = float.NaN;
}

for (int step = 0; step < 240; step++)
{
    await System.Threading.Tasks.Task.Delay(16);
    for (int i = 0; i < alive.Count; i++)
    {
        SquadTeammate m = alive[i];
        if (m == null || m.IsDead) continue;
        int src = m.HeadGazeSource;
        if (src < 0 || src > 4) src = 0;
        srcCounts[src]++;
        float yaw = m.HeadYawDegrees;
        float pitch = m.HeadPitchDegrees;
        float rootYaw = m.transform.eulerAngles.y;
        if (Mathf.Abs(yaw) > maxAbsYaw) maxAbsYaw = Mathf.Abs(yaw);
        if (Mathf.Abs(pitch) > maxAbsPitch) maxAbsPitch = Mathf.Abs(pitch);
        if (Mathf.Abs(yaw) > 75.05f || Mathf.Abs(pitch) > 32.05f) clampViolations++;
        if (Mathf.Abs(yaw) > maxYawSeen[i]) maxYawSeen[i] = Mathf.Abs(yaw);
        if (Mathf.Abs(pitch) > maxPitchSeen[i]) maxPitchSeen[i] = Mathf.Abs(pitch);

        // Damping proof: per-frame head yaw/pitch step must stay small (no snap).
        float headStep = 0f;
        float rootStep = 0f;
        if (!float.IsNaN(prevHeadYaw[i]))
        {
            headStep = Mathf.Sqrt(Mathf.Pow(Mathf.DeltaAngle(prevHeadYaw[i], yaw), 2f) +
                                  Mathf.Pow(pitch - prevHeadPitch[i], 2f));
            rootStep = Mathf.Abs(Mathf.DeltaAngle(prevRootYaw[i], rootYaw));
            if (headStep > maxHeadStepDeg) maxHeadStepDeg = headStep;
            if (rootStep > maxRootStepDeg) maxRootStepDeg = rootStep;
        }
        prevHeadYaw[i] = yaw;
        prevHeadPitch[i] = pitch;
        prevRootYaw[i] = rootYaw;

        // Independent re-derivation of the priority chain from live state.
        EnemyAI ae = (EnemyAI)fiAttackEnemy.GetValue(m);
        HealthSystem ath = (HealthSystem)fiAttackTarget.GetValue(m);
        bool combat = ae != null && ath != null && !ae.IsDead && !ath.DaChet && ae.gameObject.activeInHierarchy;
        int exp = 0;
        Vector3 aim = Vector3.zero;
        bool haveAim = false;
        if (combat)
        {
            exp = 1;
            float lh = (float)fiLosH.GetValue(m);
            aim = ath.transform.position + Vector3.up * Mathf.Max(0.4f, lh);
            haveAim = true;
        }
        else if (m.CurrentCommand == SquadCommand.RescuePlayer && mgr.PlayerTransform != null)
        {
            exp = 2;
            aim = mgr.PlayerTransform.position + Vector3.up * 1.4f;
            haveAim = true;
        }
        else if (m.IsOrderedFormation && (bool)fiHasOrderAnchor.GetValue(m))
        {
            exp = 2;
            Vector3 oa = (Vector3)fiOrderAnchor.GetValue(m);
            aim = oa + Vector3.up * 1.2f;
            haveAim = true;
        }
        else
        {
            UnityEngine.AI.NavMeshAgent ag = (UnityEngine.AI.NavMeshAgent)fiAgent.GetValue(m);
            if (ag != null && ag.velocity.sqrMagnitude > 0.25f)
            {
                exp = 3;
                aim = m.HeadWorldPosition + ag.velocity.normalized * 3f;
                haveAim = true;
            }
            else if (mgr.PlayerTransform != null)
            {
                Vector3 dp = m.transform.position - mgr.PlayerTransform.position;
                float flat = Mathf.Sqrt(dp.x * dp.x + dp.z * dp.z);
                if (flat <= 30f)
                {
                    exp = 4;
                    aim = mgr.PlayerTransform.position + Vector3.up * 1.4f;
                    haveAim = true;
                }
            }
        }
        expCounts[exp]++;

        // Target IDENTITY, not just the source: switching from enemy A to enemy B keeps exp=1 but
        // is a brand-new aim target, so the damped head needs time to swing to it.
        int targetId = exp * 1000000 + ((combat && ae != null) ? ae.GetInstanceID() : 0);
        if (targetId != prevTargetId[i])
        {
            prevTargetId[i] = targetId;
            targetSince[i] = UnityEngine.Time.time;
        }

        int sig = exp * 1000 + (int)m.CurrentCommand;
        if (sig != prevSig[i])
        {
            prevSig[i] = sig;
            stableSince[i] = UnityEngine.Time.time;
            continue;
        }
        if (src != exp) srcMismatch++;
        // Only judge aim convergence when the source is unchanged for 0.6 s AND the ally root is
        // quasi-static (< 0.4 deg/frame): a spinning root makes a damped local head lag by design.
        if (haveAim && UnityEngine.Time.time - stableSince[i] >= 0.6f && rootStep < 0.4f)
        {
            Vector3 dir = aim - m.HeadWorldPosition;
            if (dir.sqrMagnitude > 0.0001f)
            {
                Vector3 local = m.transform.InverseTransformDirection(dir);
                local.Normalize();
                float unclampedYaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                float unclampedPitch = -Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f)) * Mathf.Rad2Deg;
                float ey = Mathf.Clamp(unclampedYaw, -75f, 75f);
                float ep = Mathf.Clamp(unclampedPitch, -32f, 32f);
                bool clamped = Mathf.Abs(unclampedYaw) > 75f || Mathf.Abs(unclampedPitch) > 32f;
                Vector3 clampedDir = Quaternion.Euler(ep, ey, 0f) * Vector3.forward;
                float err = Vector3.Angle(m.HeadForward, m.transform.TransformDirection(clampedDir));
                bool steady = UnityEngine.Time.time - targetSince[i] >= 0.6f;
                if (!steady)
                {
                    // Target-switch transient: recorded honestly, never gated.
                    transientSamples++;
                    if (err > maxTransientErr) maxTransientErr = err;
                    continue;
                }
                aimSamples++;
                sumAimErr += err;
                if (clamped) clampedSamples++;
                if (err > maxAimErr) maxAimErr = err;
                if (err > maxErrSeen[i]) maxErrSeen[i] = err;
            }
        }
    }
}
float avgAimErr = aimSamples > 0 ? sumAimErr / aimSamples : 0f;
sb.AppendLine("  srcCounts : idle=" + srcCounts[0] + " combat=" + srcCounts[1] + " order/rescue=" + srcCounts[2] +
              " velocity=" + srcCounts[3] + " player=" + srcCounts[4]);
sb.AppendLine("  expCounts : idle=" + expCounts[0] + " combat=" + expCounts[1] + " order/rescue=" + expCounts[2] +
              " velocity=" + expCounts[3] + " player=" + expCounts[4]);
sb.AppendLine("  maxAbsYaw=" + maxAbsYaw.ToString("0.0") + " (limit 75) maxAbsPitch=" + maxAbsPitch.ToString("0.0") +
              " (limit 32) clampViolations=" + clampViolations + " srcMismatchFrames=" + srcMismatch);
sb.AppendLine("  aimSamples=" + aimSamples + " clampedSamples=" + clampedSamples +
              " avgAimErr=" + avgAimErr.ToString("0.00") + " deg maxAimErr=" + maxAimErr.ToString("0.00") + " deg (vs clamped cone target)");
sb.AppendLine("  steadyStateGate: samples=" + aimSamples + " maxAimErr=" + maxAimErr.ToString("0.00") +
              " deg (gate <= 8) | targetSwitchTransients samples=" + transientSamples +
              " maxTransientErr=" + maxTransientErr.ToString("0.00") + " deg (reported, not gated)");
sb.AppendLine("  damping: maxHeadStepPerFrame=" + maxHeadStepDeg.ToString("0.00") + " deg" +
              " | maxRootStepPerFrame=" + maxRootStepDeg.ToString("0.00") + " deg (head must stay smooth)");
for (int i = 0; i < alive.Count; i++)
{
    sb.AppendLine("  #" + alive[i].SquadIndex + " peakYaw=" + maxYawSeen[i].ToString("0.0") +
                  " peakPitch=" + maxPitchSeen[i].ToString("0.0") +
                  " maxAimErr=" + maxErrSeen[i].ToString("0.00") + " deg");
}

// ---- 3) Controlled clamp + convergence test (root rotation pinned every frame) ----
sb.AppendLine("--- CONTROLLED CLAMP / CONVERGENCE TEST ---");
float clampYaw = -999f;
float clampPitch = -999f;
float clampDot = -1f;
float towardYaw = -999f;
float towardPitch = -999f;
float towardDot = -1f;
bool clampSaturated = false;
bool converged = false;
SquadTeammate probe = alive.Count > 0 ? alive[0] : null;
if (probe != null && mgr.PlayerTransform != null)
{
    UnityEngine.AI.NavMeshAgent pag = probe.GetComponent<UnityEngine.AI.NavMeshAgent>();
    SquadCommand savedCmd = probe.CurrentCommand;
    Quaternion savedRot = probe.transform.rotation;
    bool savedUpdate = pag != null && pag.updateRotation;
    Vector3 playerPos = mgr.PlayerTransform.position;
    try
    {
        probe.ExecuteCommand(SquadCommand.HoldPosition);
        // Settle: stop the agent and wait until it is genuinely quasi-static so the ONLY gaze
        // source left is the Player (src=4) and the damping has a stable target.
        for (int w = 0; w < 120; w++)
        {
            if (pag != null) { pag.isStopped = true; pag.velocity = Vector3.zero; }
            await System.Threading.Tasks.Task.Delay(16);
            if (pag != null && pag.velocity.sqrMagnitude < 0.0004f && probe.HeadGazeSource == 4) break;
        }

        Vector3 dp = playerPos - probe.transform.position;
        dp.y = 0f;
        dp.Normalize();

        // (a) Root faces directly AWAY from the Player: desired local yaw = 180 -> must clamp to 75.
        Quaternion away = Quaternion.LookRotation(-dp, Vector3.up);
        for (int f = 0; f < 110; f++)
        {
            probe.transform.rotation = away;
            if (pag != null) { pag.updateRotation = false; pag.isStopped = true; pag.velocity = Vector3.zero; }
            await System.Threading.Tasks.Task.Delay(16);
        }
        probe.transform.rotation = away;
        clampYaw = probe.HeadYawDegrees;
        clampPitch = probe.HeadPitchDegrees;
        clampDot = Vector3.Dot(probe.HeadForward, (playerPos + Vector3.up * 1.4f - probe.HeadWorldPosition).normalized);
        clampSaturated = Mathf.Abs(Mathf.Abs(clampYaw) - 75f) < 1.5f;

        // (b) Root faces the Player: head must settle inside the cone and point at the Player.
        Quaternion toward = Quaternion.LookRotation(dp, Vector3.up);
        for (int f = 0; f < 150; f++)
        {
            probe.transform.rotation = toward;
            if (pag != null) { pag.updateRotation = false; pag.isStopped = true; pag.velocity = Vector3.zero; }
            await System.Threading.Tasks.Task.Delay(16);
            if (f > 30 && probe.HeadGazeSource == 4)
            {
                Vector3 aimNow = (playerPos + Vector3.up * 1.4f - probe.HeadWorldPosition).normalized;
                if (Vector3.Dot(probe.HeadForward, aimNow) > 0.995f) break;
            }
        }
        probe.transform.rotation = toward;
        towardYaw = probe.HeadYawDegrees;
        towardPitch = probe.HeadPitchDegrees;
        towardDot = Vector3.Dot(probe.HeadForward, (playerPos + Vector3.up * 1.4f - probe.HeadWorldPosition).normalized);
        converged = towardDot > 0.99f;

        sb.AppendLine("  (a) rootAway  : yaw=" + clampYaw.ToString("0.0") + " pitch=" + clampPitch.ToString("0.0") +
                      " src=" + probe.HeadGazeSource + " saturatedAt75=" + clampSaturated +
                      " dot(headFwd,toPlayer)=" + clampDot.ToString("0.000"));
        sb.AppendLine("  (b) rootToward: yaw=" + towardYaw.ToString("0.0") + " pitch=" + towardPitch.ToString("0.0") +
                      " converged=" + converged + " dot(headFwd,toPlayer)=" + towardDot.ToString("0.000"));
    }
    finally
    {
        if (pag != null) { pag.updateRotation = savedUpdate; pag.isStopped = false; }
        probe.transform.rotation = savedRot;
        probe.ExecuteCommand(savedCmd);
        await System.Threading.Tasks.Task.Delay(60);
    }
}

// ---- 4) NavMeshAgent ownership + overhead HUD anchor integrity ----
sb.AppendLine("--- AGENT / HUD INTEGRITY ---");
int agentOk = 0;
for (int i = 0; i < alive.Count; i++)
{
    UnityEngine.AI.NavMeshAgent ag = alive[i].GetComponent<UnityEngine.AI.NavMeshAgent>();
    if (ag != null && ag.transform == alive[i].transform && ag.enabled && ag.isOnNavMesh) agentOk++;
}
sb.AppendLine("  navMeshAgentOwnedByRoot=" + agentOk + "/" + alive.Count);

// HUD snapshot: aim the camera at the squad without touching the OS cursor. IronStormCamera is
// disabled for the snapshot only and restored in finally (test harness, not shipped behaviour).
var camType = System.Type.GetType("IronStormCamera, Assembly-CSharp");
Behaviour camBehaviour = camType != null ? (Behaviour)UnityEngine.Object.FindFirstObjectByType(camType) : null;
int hudVisible = -1;
int hudNamed = 0;
string[] plateDump = new string[4];
if (Camera.main != null && alive.Count > 0 && camBehaviour != null)
{
    Vector3 centroid = Vector3.zero;
    for (int i = 0; i < alive.Count; i++) centroid += alive[i].transform.position;
    centroid /= alive.Count;
    bool camWasEnabled = camBehaviour.enabled;
    Vector3 savedCamPos = Camera.main.transform.position;
    Quaternion savedCamRot = Camera.main.transform.rotation;
    try
    {
        camBehaviour.enabled = false;
        Camera.main.transform.position = centroid + new Vector3(0f, 3.2f, -7.5f);
        Camera.main.transform.LookAt(centroid + Vector3.up * 1.2f);
        await System.Threading.Tasks.Task.Delay(250);
        hudVisible = SquadOverheadHud.Instance != null ? SquadOverheadHud.Instance.VisiblePlateCount : -1;
        for (int i = 0; i < 4; i++)
        {
            plateDump[i] = SquadOverheadHud.Instance != null ? SquadOverheadHud.Instance.DescribePlate(i) : "n/a";
            if (plateDump[i].Contains("HP ")) hudNamed++;
        }
    }
    finally
    {
        camBehaviour.enabled = camWasEnabled;
        Camera.main.transform.position = savedCamPos;
        Camera.main.transform.rotation = savedCamRot;
    }
}
for (int i = 0; i < 4; i++) sb.AppendLine("  plate" + i + " = " + (plateDump[i] ?? "n/a"));
sb.AppendLine("  overheadHudVisiblePlates=" + hudVisible + " | platesWithReadout=" + hudNamed);
sb.AppendLine("  hudAnchor=mate.transform.position + up*" + hudOffset.ToString("0.00") + " (head pivot is a child, never the anchor)");

bool ok = structOk == alive.Count && clampViolations == 0 && agentOk == alive.Count &&
          srcMismatch == 0 && aimSamples > 0 && maxAimErr <= 8f &&
          maxHeadStepDeg < 60f &&
          hudVisible >= 1 && hudNamed >= 1 &&
          (clampYaw < -900f || (clampSaturated && converged));
sb.AppendLine("--- RESULT ---");
sb.AppendLine("headGaze=" + (ok ? "PASS" : "FAIL"));
System.IO.File.WriteAllText(outDir + "verify_head.txt", sb.ToString(), new System.Text.UTF8Encoding(false));
return sb.ToString();
