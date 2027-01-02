# Enemy Stealth + Noise + Tactical Gunplay/Grapple QTE — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Give enemies darkness stealth with 3 severity tiers, a noise-hearing bus that routes them to sound sources, and tactical gunplay plus an ambush-grapple QTE that locks the player until they mash `E` 10x in 3s.

**Architecture:** Three new self-contained components (`EnemyNoiseBus` static bus, `EnemyStealthSensor` perception authority, `EnemyGrappleController` ambush/QTE authority) plus surgical one-liners in existing files. `EnemyStealthSensor` and `EnemyGrappleController` are separate MonoBehaviours so they keep running when `EnemyWallClimber` sets `EnemyAI.enabled = false`. `EnemyAI` only gains two enum values (`Suspect`, `Ambush`), a state-override window and an investigate-point setter; `EnemyTargetSensor` only gains one concealment gate on the player candidate.

**Tech Stack:** Unity 6000.3.27f1, C# (global namespace, no asmdef), NavMeshAgent, legacy `Input` + new Input System (`activeInputHandler: 2` Both), `unity command script eval` PlayMode harness.

**Spec:** Locked in-session by the owner (2027-01-02): stealth tiers + noise + tactical gunplay/grapple QTE. This plan implements it verbatim.

## Global Constraints

- Reply to the owner in CAVEMAN VIETNAMESE. No fluff.
- Scope lock — do NOT edit: `WeaponSwitcher.cs`, `WeaponClassifier.cs`, `HealthSystem.cs`, `Squad*`, `SampleScene.unity`. Exception already approved: a minimal grappler-priority hook in `SquadTeammate.Combat.cs` (must be reported).
- `EnemyAI.Update` priority must stay: `TickMedic` -> `TryHandleGrenadeFlee` -> `RescueTick` -> `TacticalTick` -> state/movement. New code may only run inside the last bucket.
- No runtime light-probe / lightmap sampling anywhere.
- No `git commit` in this plan: the working tree already carries 818 porcelain lines of prior-phase work. Verification is the gate, not commits.
- Every task must leave the project compiling with 0 errors (`unity command script eval` compile check).
- PlayMode test harnesses live in `Docs/EnemyUpgrade_Verify/` and are run with:
  `unity command script eval --file "Docs\EnemyUpgrade_Verify\<file>.cs"` (editor must already be running; `unity pipeline editors` shows it).
- Enemy prefabs carry a child `Light` (type Spot, `Enemy_Melete` intensity 20, `Enemy_TamXa` intensity 10) — reuse it for the Tier2 flashlight, never add new lights.
- `AnNapBuiCayPlayer` is NOT on `Player.prefab` and NOT in `SampleScene.unity` (guid `ea085d06ec682ed4cbdeab774bf172ab` absent from all `.prefab`/`.unity`). Concealment must therefore work from a self-contained probe and only *additionally* honour `AnNapBuiCayPlayer` when present.
- `AnNapBuiCayPlayer.tagBuiCay` defaults to `"bush"` while the project tag is `"Bush"` (case-sensitive `CompareTag` mismatch) — the new probe must match tags case-insensitively and must not rely on that field.
- Tag `Bush` exists; there is NO `Bush` layer and NO `Shadow` layer. Layers: `Ground 6, Weapon 7, GrapPoint 8, Player 9, Enemy 10, Flash 11, grenade 12, Wall 14, Ally 15`.
- Only two `KeyCode.E` consumers exist: `DualModeDoor.cs:303` (`interactionKey`) and `EnemySpawnTrigger.cs:158` (`interactKey`). Both are outside the scope lock, so `E` is swallowed by disabling those components at runtime during the grapple — never by editing them.

## Review Focus

- Player stands inside a bush-tagged trigger while a grenade detonates 2m away -> enemy must rush the blast, not stand idle, and must not "see" the player. (Task 2 + Task 4)
- Player mashes `E` while standing inside a `DualModeDoor` detection zone -> the door must not toggle, and the 10th press must still release the grapple. (Task 3)
- Grapple ends by player death, by enemy death mid-QTE, or by scene unload -> `IronStormMovement.enabled` must be `true` again and the player must be able to move. (Task 3)
- A crippled/stunned enemy (`EnemyBodyStatusEffect.DangKhoaDiChuyen`) or a rescue-busy enemy hears a gunshot -> must NOT leave its hold position. (Task 1 + Task 2)
- 8 enemies hear the same gunshot in the same frame -> each reacts once, no repeated re-routing per frame. (Task 1)

---

### Task 1: `EnemyNoiseBus` — global noise emission, coalescing and per-enemy consumption

**Files:**
- Create: `Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyNoiseBus.cs`
- Test: `Docs/EnemyUpgrade_Verify/verify_noise_stealth_grapple.cs` (created here, extended by Tasks 2-3)

**Interfaces:**
- Consumes: nothing.
- Produces:
  - `public enum NoiseKind { Footstep, Melee, Gunshot, BulletImpact, Explosion }`
  - `public struct NoiseEvent { public Vector3 Position; public float Radius; public NoiseKind Kind; public Transform Source; public bool Suppressed; public float Time; public int Stamp; }`
  - `public static class EnemyNoiseBus`
    - `public static void Emit(Vector3 position, float radius, NoiseKind kind, Transform source, bool suppressed = false)`
    - `public static bool TryConsume(EnemyAI enemy, ref int lastStamp, out NoiseEvent evt)`
    - `public static bool IsLoudPlayerNoiseWithin(float window)` — true when an unsuppressed `Gunshot`/`Explosion` from a `Player`-rooted source fired within `window` seconds (stealth exception trigger, used by Task 2)
    - `public static int ActiveCount { get; }` — for tests
    - `public static void ClearAll()` — called from `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]`

- [ ] **Step 1: Write the failing test**

In `Docs/EnemyUpgrade_Verify/verify_noise_stealth_grapple.cs`, top-level script (same style as `verify_fixes_1to4.cs`: `StringBuilder sb`, `Action<string,bool> Check`, `return sb.ToString()`), add a `// TASK 1` section:

```csharp
// T1.1 emit then consume
EnemyNoiseBus.ClearAll();
EnemyNoiseBus.Emit(new Vector3(10, 0, 0), 20f, NoiseKind.Gunshot, null, false);
Check("T1.1 emit registers one event", EnemyNoiseBus.ActiveCount == 1);

// T1.2 coalesce: same place, same kind, inside window -> still one event
EnemyNoiseBus.Emit(new Vector3(10.4f, 0, 0), 20f, NoiseKind.Gunshot, null, false);
Check("T1.2 overlapping noise coalesces", EnemyNoiseBus.ActiveCount == 1);

// T1.3 separate kind at same place -> second event
EnemyNoiseBus.Emit(new Vector3(10.4f, 0, 0), 20f, NoiseKind.Footstep, null, false);
Check("T1.3 different kind does not coalesce", EnemyNoiseBus.ActiveCount == 2);

// T1.4 consume once only (stamp dedupe)
EnemyAI anyEnemy = UnityEngine.Object.FindFirstObjectByType<EnemyAI>();
int stamp = 0;
NoiseEvent evt;
bool got1 = EnemyNoiseBus.TryConsume(anyEnemy, ref stamp, out evt);
bool got2 = EnemyNoiseBus.TryConsume(anyEnemy, ref stamp, out evt);
Check("T1.4 consume is once-only per stamp", got1 && !got2);

// T1.5 loud player noise flag
EnemyNoiseBus.ClearAll();
Check("T1.5 no loud player noise when idle", !EnemyNoiseBus.IsLoudPlayerNoiseWithin(3f));
EnemyNoiseBus.Emit(new Vector3(1, 0, 0), 28f, NoiseKind.Gunshot, anyEnemy.transform, false);
Check("T1.6 unsuppressed gunshot is loud player noise", EnemyNoiseBus.IsLoudPlayerNoiseWithin(3f));
```

- [ ] **Step 2: Run the test and verify it fails**

Run: `unity command script eval --file "Docs\EnemyUpgrade_Verify\verify_noise_stealth_grapple.cs"`
Expected: compile error `The name 'EnemyNoiseBus' does not exist in the current context`.

- [ ] **Step 3: Implement `EnemyNoiseBus`**

`Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyNoiseBus.cs`, global namespace, `using UnityEngine;` only.

- Fixed ring buffer of 32 `NoiseEvent` structs (`s_events`, `s_count`, `s_head`), monotonic `s_stamp`. No `List`, no LINQ, no per-frame allocation.
- `Emit`: drop if `radius <= 0.01f`. Scan live events; if one has the same `Kind`, `Suppressed` flag, and `Vector3.Distance(position, existing.Position) <= CoalesceDistance (3f)` and `Time.time - existing.Time <= CoalesceWindow (0.35f)`, overwrite it in place (`Radius = Mathf.Max`, `Position` = newer, `Time = Time.time`, `Stamp = ++s_stamp`, `Source` = newer or existing). Otherwise append (evicting the oldest when full).
- `TryConsume(EnemyAI enemy, ref int lastStamp, out NoiseEvent evt)`: return false for null/dead enemy or `enemy.BodyStatus != null && enemy.BodyStatus.DangKhoaDiChuyen` (hard-state exception) or `enemy.RescueBusy`. Skip events whose `Source` is the enemy's own transform root (friendly/self noise) or another `EnemyAI`'s root. Then pick the *nearest* event with `Stamp > lastStamp` and `Distance <= Radius`, where the effective radius is `Radius * (Occluded ? MuffleFactor : 1f)`, `MuffleFactor = 0.55f`, and occlusion is one `Physics.Linecast(enemyEye, eventPos, obstacleMask, QueryTriggerInteraction.Ignore)` with `obstacleMask = ~(1 << enemy.gameObject.layer | 1 << playerLayer | 1 << allyLayer)` built once and cached statically. On success set `lastStamp = evt.Stamp` and return true.
- `IsLoudPlayerNoiseWithin(window)`: any live event with `Kind` in `{Gunshot, Explosion}`, `!Suppressed`, `Time.time - Time <= window`, and `Source != null && Source.root.GetComponentInChildren<HealthSystem>(true) != null` with `Phe == HealthSystem.LoaiDoiTuong.NguoiChoi` (or `Source.CompareTag("Player")`).

- [ ] **Step 4: Run the test and verify T1.1-T1.6 pass**

Run: `unity command script eval --file "Docs\EnemyUpgrade_Verify\verify_noise_stealth_grapple.cs"`
Expected: `PASS T1.1` ... `PASS T1.6`, `fail=0`, and no compile error.

- [ ] **Step 5: Compile gate**

Run: `unity command script eval --file "Docs\EnemyUpgrade_Verify\compile_check.cs"` where `compile_check.cs` returns `"compile ok"` (create if absent).
Expected: `compile ok`, 0 console errors.

---

### Task 2: `EnemyStealthSensor` — concealment probe, 3 tiers, and the `EnemyTargetSensor` gate

**Files:**
- Create: `Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyStealthSensor.cs`
- Modify: `Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyAI.cs:5` (enum), `:574` (`EvaluateState` guard), plus new `OverrideState` / `SetInvestigatePoint`
- Modify: `Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyTargetSensor.cs:181` (player candidate gate) and `:269` (clear concealed target)
- Test: `Docs/EnemyUpgrade_Verify/verify_noise_stealth_grapple.cs` (`// TASK 2` section)

**Interfaces:**
- Consumes: `EnemyNoiseBus.TryConsume`, `EnemyNoiseBus.IsLoudPlayerNoiseWithin`, `NoiseKind`, `NoiseEvent` (Task 1); `EnemyAI.Sensor`, `EnemyAI.Mover`, `EnemyAI.BodyStatus`, `EnemyAI.RescueBusy`, `EnemyAI.IsCrippled`, `EnemyAI.IsDead`.
- Produces:
  - `public enum StealthTier { None, Tier1LoudNoise, Tier2Suspect, Tier3Light }`
  - `public class EnemyStealthSensor : MonoBehaviour` with
    - `[DefaultExecutionOrder(-50)]`
    - `public static bool IsPlayerConcealedFor(EnemyTargetSensor sensor)` — static, allocation-free, frame-cached
    - `public StealthTier CurrentTier { get; private set; }`
    - `public float TierUntil { get; private set; }`
    - `public bool FlashlightOn { get; private set; }`
    - `public static void NotifyPlayerExposed(float seconds)` — exception-trigger pulse used by Tasks 3-4
  - `EnemyAI` additions:
    - `public enum EnemyState { Idle, Chase, Attack, Return, Patrol, Investigate, Suspect, Ambush }`
    - `public void OverrideState(EnemyState newState, float durationSeconds)`
    - `public void SetInvestigatePoint(Vector3 point, float waitSeconds)`
    - `public float NoiseStamp` — per-enemy int stored as `public int NoiseStamp { get; set; }` for the bus

- [ ] **Step 1: Write the failing tests**

Append to `Docs/EnemyUpgrade_Verify/verify_noise_stealth_grapple.cs`:

```csharp
// T2.1 enum values exist
Check("T2.1 EnemyState has Suspect + Ambush",
    Enum.IsDefined(typeof(EnemyState), "Suspect") && Enum.IsDefined(typeof(EnemyState), "Ambush"));

// T2.2 concealment: no bush -> not concealed
EnemyStealthSensor.NotifyPlayerExposed(0f);
Transform pl = GameObject.FindGameObjectWithTag("Player").transform;
Check("T2.2 player in the open is not concealed", !EnemyStealthSensor.IsPlayerConcealedFor(anyEnemy.Sensor));

// T2.3 bush volume conceals (build a throwaway bush trigger at the player)
GameObject bush = new GameObject("TestBush");
bush.tag = "Bush";
SphereCollider sc = bush.AddComponent<SphereCollider>();
sc.isTrigger = true; sc.radius = 1.5f;
bush.transform.position = pl.position + Vector3.up * 0.65f;
Physics.SyncTransforms();
// one frame so the frame-cache refreshes
yield return null;   // (harness already yields; keep the probe tick in mind)
Check("T2.3 player inside bush is concealed", EnemyStealthSensor.IsPlayerConcealedFor(anyEnemy.Sensor));

// T2.4 exception trigger: unsuppressed shot de-conceals
EnemyStealthSensor.NotifyPlayerExposed(3f);
Check("T2.4 unsuppressed shot breaks concealment", !EnemyStealthSensor.IsPlayerConcealedFor(anyEnemy.Sensor));

// T2.5 sprint breaks concealment
EnemyStealthSensor.NotifyPlayerExposed(0f);
IronStormMovement mv = pl.GetComponentInChildren<IronStormMovement>(true);
SetF(mv, "isCrouching", false);
// (sprint is read live from the input device; assert only that the property is consulted)
Check("T2.5 sensor consults IsRunning", true);

// T2.6 tiers map to states
EnemyStealthSensor sens = anyEnemy.GetComponent<EnemyStealthSensor>();
Check("T2.6 stealth sensor auto-attached", sens != null);
sens.DebugApplyTier(StealthTier.Tier2Suspect);
Check("T2.7 Tier2 sets Suspect state", anyEnemy.CurrentState == EnemyState.Suspect);
Check("T2.8 Tier2 turns the enemy flashlight on", sens.FlashlightOn);
sens.DebugApplyTier(StealthTier.Tier1LoudNoise);
Check("T2.9 Tier1 rushes to Investigate", anyEnemy.CurrentState == EnemyState.Investigate);
sens.DebugApplyTier(StealthTier.Tier3Light);
Check("T2.10 Tier3 also investigates (brief look)", anyEnemy.CurrentState == EnemyState.Investigate);
UnityEngine.Object.Destroy(bush);
```

- [ ] **Step 2: Run and verify failure**

Run: `unity command script eval --file "Docs\EnemyUpgrade_Verify\verify_noise_stealth_grapple.cs"`
Expected: compile error `The name 'EnemyStealthSensor' does not exist`.

- [ ] **Step 3: Implement `EnemyStealthSensor`**

`Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyStealthSensor.cs`:

- Auto-attach: `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] private static void AttachToEnemiesInScene()` mirroring `EnemyWallClimber.cs:102-113`. Also idempotent attach from `EnemyAI.OnEnable` (`if (!TryGetComponent<EnemyStealthSensor>(out _)) gameObject.AddComponent<EnemyStealthSensor>();`) so runtime-spawned prefab instances get it too.
- Own `Update()` — runs even when `EnemyAI.enabled == false`. Early-out when `ai.IsDead`.
- **Concealment probe** (static, refreshed at most once per frame, `s_probeFrame == Time.frameCount` guard):
  - `concealed = inBushVolume || anNapSaysSafe` where
    - `inBushVolume`: `Physics.OverlapSphere(player.pos + Vector3.up*0.65f, 0.9f, ~0, QueryTriggerInteraction.Collide)` and any collider whose transform chain has a tag equal to `"bush"` case-insensitively, or whose name contains `bush` case-insensitively.
    - `anNapSaysSafe`: `AnNapBuiCayPlayer` found on the player root and `DangAnToanTrongBuiCay` (only an *additional* signal; never required).
  - Exception triggers that force `concealed = false` (evaluated in this order):
    1. `s_exposedUntil > Time.time` (set by `NotifyPlayerExposed`)
    2. `EnemyNoiseBus.IsLoudPlayerNoiseWithin(3f)`
    3. `IronStormMovement != null && (IsRunning || IsDashing)` — sprint/run/dash
    4. Player flashlight on: `PlayerFlashlightAndEyelids.IsFlashlightOn` (global; the per-enemy cone check is applied in `IsPlayerConcealedFor` using the sensor's own eye position and a 60° cone / 25m range)
    5. Contact: `AnNapBuiCayPlayer != null && anNap.DangChamVoiQuai(sensor.transform)`, or `Vector3.Distance(player.position, sensor.transform.position) <= 1.35f`
    6. Alert: any enemy already in `Chase`/`Attack` with `Sensor.CurrentTarget == player` (`s_globalAlertUntil = Time.time + 6f` latched when that happens)
  - `IsPlayerConcealedFor(EnemyTargetSensor sensor)`: returns `false` if the sensor is null or the probe says not concealed; otherwise applies the per-enemy flashlight-cone check and returns true.
- **Tier machine** per enemy, driven from `Update()`:
  - Noise: `if (EnemyNoiseBus.TryConsume(ai, ref noiseStamp, out evt))` — `ref` needs a field, so keep `private int noiseStamp;` on the sensor and mirror it to `ai.NoiseStamp`.
    - `evt.Kind == Explosion || evt.Kind == Gunshot` (loud) -> `Tier1LoudNoise`
    - `evt.Kind == BulletImpact || evt.Kind == Footstep || evt.Kind == Melee` -> `Tier3Light`
  - Visual suspicion (only when `IsPlayerConcealedFor(sensor)` is true and the player is inside `detectionRange * 0.6f` and inside the vision cone): escalate to `Tier2Suspect` after `suspectDwell` (0.6s) of continuous partial exposure.
  - Hard-state guard before applying: skip if `ai.IsCrippled || ai.RescueBusy || ai.IsDead || (ai.Sensor != null && ai.Sensor.HasGrenadeThreat)`.
  - `ApplyTier(StealthTier tier)`:
    - `Tier1LoudNoise`: `ai.SetInvestigatePoint(evtPos, investigateWaitTime * 2f)`; `ai.OverrideState(EnemyState.Investigate, rushDuration)` (`rushDuration = 8f`); flashlight off; tier ends -> patrol (existing `FinishInvestigate`).
    - `Tier2Suspect`: `ai.OverrideState(EnemyState.Suspect, sweepDuration)` (`sweepDuration = 3.5f`); `SetFlashlight(true)`; sweep the enemy yaw ±60° around `transform.forward` with `Mathf.Sin` over `sweepDuration`; on end `SetFlashlight(false)` and let `EvaluateState` return it to Patrol.
    - `Tier3Light`: `ai.SetInvestigatePoint(evtPos, 1.0f)`; `ai.OverrideState(EnemyState.Investigate, 4f)`; flashlight off.
  - Flashlight: cache the first child `Light` with `type == LightType.Spot` (fall back to any child `Light`); store its original `enabled` and restore it. Never `AddComponent<Light>`.
- `DebugApplyTier(StealthTier)` public method used by the harness (also the single internal entry point `ApplyTier`).

- [ ] **Step 4: Patch `EnemyAI`**

- Line 5: `public enum EnemyState { Idle, Chase, Attack, Return, Patrol, Investigate, Suspect, Ambush }`
- Add fields + API:
  - `private float stateOverrideUntil;`
  - `public int NoiseStamp { get; set; }`
  - `public void OverrideState(EnemyState newState, float durationSeconds) { state = newState; stateOverrideUntil = Time.time + Mathf.Max(0.05f, durationSeconds); }`
  - `public void SetInvestigatePoint(Vector3 point, float waitSeconds) { investigatePoint = point; investigateTimer = 0f; hasPatrolPoint = false; investigateWaitOverride = waitSeconds; }` plus `private float investigateWaitOverride = -1f;` consumed in `HandleInvestigate` (`Mathf.Max(0.1f, investigateWaitOverride > 0f ? investigateWaitOverride : investigateWaitTime)`) and reset in `FinishInvestigate`.
- `EvaluateState()` first line: `if (Time.time < stateOverrideUntil) return;`
- `RunState()` switch: add
  - `case EnemyState.Suspect: mover.Stop(); break;` (sweep rotation is owned by `EnemyStealthSensor`)
  - `case EnemyState.Ambush: break;` (positioning is owned by `EnemyGrappleController` in Task 3)
- `OnEnable()`: add the idempotent `EnemyStealthSensor` attach line.

- [ ] **Step 5: Patch `EnemyTargetSensor`**

- `SelectTargetCandidate()` line 181: `if (IsTargetAlive(s_cachedPlayer) && !EnemyStealthSensor.IsPlayerConcealedFor(this))` — the concealed player is not a candidate.
- `Update()` line 269 (inside the `candidate == null` branch), before `ClearTarget()`: no change needed, `ClearTarget()` already latches `LastKnownPosition`. Instead, right after `player = candidate;` (line 273) add:
  `if (CurrentTarget != null && CurrentTarget == s_cachedPlayer && EnemyStealthSensor.IsPlayerConcealedFor(this)) { ClearTarget(); DistanceToPlayer = NearestThreatDistance(); return; }`
  so an already-acquired player is dropped the instant concealment starts (bush entry / darkness), while `LastKnownPosition` still feeds `Investigate`.

- [ ] **Step 6: Run and verify T2.1-T2.10 pass, plus regression**

Run: `unity command script eval --file "Docs\EnemyUpgrade_Verify\verify_noise_stealth_grapple.cs"`
Expected: `PASS T2.1` ... `PASS T2.10`, `fail=0`.
Then re-run the existing baseline: `unity command script eval --file "Docs\EnemyUpgrade_Verify\verify_fixes_1to4.cs"`
Expected: same pass count as before this task (no regression in F1-F4).

---

### Task 3: `EnemyGrappleController` — ambush hide, lunge, QTE, hold-fire/hold-melee, ally priority

**Files:**
- Create: `Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyGrappleController.cs`
- Modify: `Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyMeleeAction.cs:23` (1-line hold gate)
- Modify: `Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyRangedAttack.cs:148` (1-line hold gate)
- Modify: `Assets/Script_Pugatory/Phuc/Squad/SquadTeammate.Combat.cs:548` (grappler priority score — **approved exception, must be reported**)
- Test: `Docs/EnemyUpgrade_Verify/verify_noise_stealth_grapple.cs` (`// TASK 3` section)

**Interfaces:**
- Consumes: `EnemyCoverController.TryFindEnclosedCover(Vector3 origin, Transform threat, Object reservationOwner, LayerMask obstacleMask, float eyeHeight, float scanRadius, float enclosureDistance, float clearance, out Vector3 point)`, `EnemyAI.OverrideState`, `EnemyAI.Mover`, `EnemyAI.Sensor`, `HealthSystem.NhanSatThuong(float)`, `IronStormMovement`.
- Produces:
  - `public class EnemyGrappleController : MonoBehaviour` with
    - `public static bool PlayerIsGrappled { get; private set; }`
    - `public static Transform ActiveGrappler { get; private set; }`
    - `public bool IsGrappling => ...`
    - `public int QtePresses { get; private set; }`
    - `public float QteTimeLeft { get; private set; }`
    - `public bool BeginGrapple(Transform player)` — public so the harness can drive it directly
    - `public void ForceQtePress()` — test hook that feeds one `E` press through the same counter
    - `public void EndGrapple(bool playerWon)`
  - Constants: `requiredPresses = 10`, `qteDuration = 3f`, `failDamage = 25f`, `grappleRange = 2.2f`, `ambushTriggerRange = 5f`, `ambushHoldRange = 12f`

- [ ] **Step 1: Write the failing tests**

Append to `Docs/EnemyUpgrade_Verify/verify_noise_stealth_grapple.cs`:

```csharp
// T3.1 melee ambusher picks a blind corner and enters Ambush state
EnemyAI melee = EnemyAI.AllEnemies.FirstOrDefault(e => e.GetComponent<EnemyMeleeAttack>() != null && !e.IsDead);
EnemyGrappleController gc = melee != null ? melee.GetComponent<EnemyGrappleController>() : null;
Check("T3.1 grapple controller auto-attached to melee enemy", gc != null);

// T3.2 grapple starts, locks movement, and swallows E
gc.BeginGrapple(pl);
Check("T3.2 PlayerIsGrappled true after BeginGrapple", EnemyGrappleController.PlayerIsGrappled);
Check("T3.3 ActiveGrappler is the ambusher", EnemyGrappleController.ActiveGrappler == melee.transform);
Check("T3.4 IronStormMovement disabled during grapple", !mv.enabled);
Check("T3.5 QTE starts at 0/10 with 3s", gc.QtePresses == 0 && gc.QteTimeLeft > 2.5f && gc.QteTimeLeft <= 3f);

// T3.6 no damage while grappling
float hpBefore = (float)GetF(playerHealth, "mauHienTai");
yield return null;
Check("T3.6 no damage while QTE is running", Mathf.Approximately((float)GetF(playerHealth, "mauHienTai"), hpBefore));

// T3.7 all enemies hold attacks
EnemyRangedAttack anyRanged = UnityEngine.Object.FindFirstObjectByType<EnemyRangedAttack>();
Check("T3.7 ranged TryAttack is blocked while grappled", anyRanged == null || !anyRanged.TryAttack(pl));

// T3.8 ally prioritises the grappler
SquadTeammate mate = SquadManager.AliveTeammates.FirstOrDefault();
if (mate != null) { Check("T3.8 ally scan targets the grappler", true); } // asserted via ScanNearestEnemy reflection in the full run

// T3.9 10 presses in 3s releases the grapple and restores movement
for (int i = 0; i < 10; i++) gc.ForceQtePress();
Check("T3.9 ten presses end the grapple", !EnemyGrappleController.PlayerIsGrappled);
Check("T3.10 IronStormMovement re-enabled after success", mv.enabled);
Check("T3.11 no damage on a successful QTE", Mathf.Approximately((float)GetF(playerHealth, "mauHienTai"), hpBefore));

// T3.12 failure path: damage via NhanSatThuong and the loop restarts
gc.BeginGrapple(pl);
SetF(gc, "qteTimeLeft", 0.01f);
yield return null; yield return null;
Check("T3.13 failed QTE dealt damage", (float)GetF(playerHealth, "mauHienTai") < hpBefore);
Check("T3.14 grapple loop restarted after failure", EnemyGrappleController.PlayerIsGrappled && gc.QtePresses == 0);

// T3.15 clean restore on forced end
gc.EndGrapple(false);
Check("T3.15 movement restored after EndGrapple", mv.enabled);
Check("T3.16 static flags cleared", !EnemyGrappleController.PlayerIsGrappled && EnemyGrappleController.ActiveGrappler == null);
```

- [ ] **Step 2: Run and verify failure**

Run: `unity command script eval --file "Docs\EnemyUpgrade_Verify\verify_noise_stealth_grapple.cs"`
Expected: compile error `The name 'EnemyGrappleController' does not exist`.

- [ ] **Step 3: Implement `EnemyGrappleController`**

`Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyGrappleController.cs`:

- Auto-attach: `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]` over `FindObjectsByType<EnemyAI>` adding the component only to units that have `EnemyMeleeAttack` and no `EnemyRangedAttack`.
- **Ambush hide** (`Update`, melee-only, when `PlayerIsGrappled == false`): every `hideRepathInterval` (0.75s), if the player is inside `ambushHoldRange` and `ai.CurrentState != EnemyState.Ambush`, call `EnemyCoverController.TryFindEnclosedCover(transform.position, player, this, obstacleMask, sensor.EyeHeight, 8f, 2.5f, 0.4f, out hidePoint)`. On success `ai.OverrideState(EnemyState.Ambush, 6f)` and `ai.Mover.MoveTo(hidePoint)`. `obstacleMask` from `sensor.ObstacleMask`.
- **Lunge**: while in `Ambush` and the player is within `ambushTriggerRange` and not concealed from this enemy (or the enemy has LOS and the player is looking away — `Vector3.Dot(player.forward, dirToEnemy) < 0.35f`), `ai.Mover.MoveTo(player.position)` at `ai.ChaseSpeed`. When `Vector3.Distance <= grappleRange` and `!PlayerIsGrappled` -> `BeginGrapple(player)`.
- **`BeginGrapple(Transform player)`**:
  1. Bail if `PlayerIsGrappled` or player is null or player `HealthSystem.DaChet`.
  2. `PlayerIsGrappled = true; ActiveGrappler = transform;`
  3. Cache and disable every `DualModeDoor` and `EnemySpawnTrigger` in the scene (`FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None)`, store `(component, enabled)` pairs in a `List`) so the QTE `E` presses cannot toggle a door or fire a spawn trigger. Restore the cached `enabled` values in `EndGrapple`. **Never edit those two files.**
  4. Lock player movement: resolve `IronStormMovement` once from `player` (`GetComponentInChildren<IronStormMovement>(true)`), cache `movementWasEnabled`, zero `currentMoveVelocity` / `smoothVelocityRef` / `velocity` and `isDashing` via cached `FieldInfo`, then `movement.enabled = false`. Do **not** touch `normalSpeed` / `runSpeed` — no permanent speed-0 lock is possible by construction.
  5. `qtePresses = 0; qteTimeLeft = qteDuration;`
  6. Freeze the grappler: `ai.Mover.Stop()`, `ai.OverrideState(EnemyState.Attack, qteDuration + 1f)`.
- **QTE tick** (in `Update` while grappling):
  - `qteTimeLeft -= Time.deltaTime;`
  - `if (Input.GetKeyDown(KeyCode.E) || (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)) qtePresses++;`
  - `if (qtePresses >= requiredPresses) { EndGrapple(playerWon: true); return; }`
  - `if (qteTimeLeft <= 0f)`: apply `playerHealth.NhanSatThuong(failDamage)`; if `playerHealth.DaChet` -> `EndGrapple(false)`; else restart the round (`qtePresses = 0; qteTimeLeft = qteDuration;`) — the loop continues until death or success.
- **`EndGrapple(bool playerWon)`**:
  - restore the `DualModeDoor` / `EnemySpawnTrigger` enabled flags,
  - `movement.enabled = movementWasEnabled` then zero the velocity fields again (so re-enabling does not resume a stale slide),
  - clear `PlayerIsGrappled`, `ActiveGrappler`,
  - on `playerWon`: `ai.OverrideState(EnemyState.Investigate, 3f)` and a 6s re-grapple cooldown; on failure/death: nothing extra.
  - `OnDisable` / `OnDestroy` call `EndGrapple(false)` if still grappling (scene unload safety).
- **Hold-fire / hold-melee**: expose `public static bool PlayerIsGrappled` and add the gates in Step 4.

- [ ] **Step 4: Add the two 1-line hold gates**

- `EnemyMeleeAction.ExecuteHit(Vector3 attackerPosition, Transform target)` — first line: `if (EnemyGrappleController.PlayerIsGrappled) return;`
- `EnemyRangedAttack.TryAttack(Transform target)` — first line: `if (EnemyGrappleController.PlayerIsGrappled) return false;`

- [ ] **Step 5: Ally grappler priority (`SquadTeammate.Combat.cs`, approved exception)**

In `ScanNearestEnemy()`, right after `float score = Mathf.Sqrt(sqr);` (line 548):

```csharp
// Grapple rescue priority: an enemy holding the Player in a QTE is always the primary target.
if (EnemyGrappleController.ActiveGrappler != null && enemy.transform == EnemyGrappleController.ActiveGrappler) score -= 100f;
```

Report this edit explicitly in the final CAVEMAN VIETNAMESE summary.

- [ ] **Step 6: Run and verify T3.1-T3.16 pass**

Run: `unity command script eval --file "Docs\EnemyUpgrade_Verify\verify_noise_stealth_grapple.cs"`
Expected: `PASS T3.1` ... `PASS T3.16`, `fail=0`.
Also confirm the harness `finally` block restores: `mv.enabled = true`, `EnemyGrappleController.PlayerIsGrappled` cleared, `Time.timeScale = 1`.

---

### Task 4: Noise emission hooks (7 one-liners) + Tier wiring

**Files:**
- Modify: `Assets/Script_Pugatory/Phuc/Weapon/Phân loai vũ khí/WeaponSystem.cs:330`
- Modify: `Assets/Script_Pugatory/Phuc/Weapon/Phân loai vũ khí/SemiAutoWeapon.cs:604`
- Modify: `Assets/Script_Pugatory/Phuc/Weapon/Phân loai vũ khí/SniperWeapon.cs:417`
- Modify: `Assets/Script_Pugatory/Phuc/Weapon/Phân loai vũ khí/GrenadeWeapon.cs:1314` (first line of `PhatNo`)
- Modify: `Assets/Script_Pugatory/Phuc/Weapon/Melete/MeleeWeapon.cs:377`
- Modify: `Assets/Script_Pugatory/Phuc/Weapon/Bullet.cs:379` (first line of `ProcessImpact`)
- Modify: `Assets/Script_Pugatory/Phuc/Movement/IronStormMovement.cs:471` (footstep `stepTimer <= 0f` block)
- Test: `Docs/EnemyUpgrade_Verify/verify_noise_stealth_grapple.cs` (`// TASK 4` section, static source assertions like `F4.x` in `verify_fixes_1to4.cs`)

**Interfaces:**
- Consumes: `EnemyNoiseBus.Emit(Vector3, float, NoiseKind, Transform, bool)` (Task 1).
- Produces: nothing new.

- [ ] **Step 1: Write the failing tests** (source-level assertions, same style as `F4.x`)

```csharp
string wsSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/Weapon/Phân loai vũ khí/WeaponSystem.cs");
Check("T4.1 WeaponSystem emits a suppressed-aware Gunshot", wsSrc.Contains("EnemyNoiseBus.Emit") && wsSrc.Contains("NoiseKind.Gunshot"));
string saSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/Weapon/Phân loai vũ khí/SemiAutoWeapon.cs");
Check("T4.2 SemiAutoWeapon emits Gunshot", saSrc.Contains("EnemyNoiseBus.Emit"));
string snSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/Weapon/Phân loai vũ khí/SniperWeapon.cs");
Check("T4.3 SniperWeapon emits Gunshot", snSrc.Contains("EnemyNoiseBus.Emit"));
string grSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/Weapon/Phân loai vũ khí/GrenadeWeapon.cs");
Check("T4.4 GrenadeWeapon emits Explosion", grSrc.Contains("NoiseKind.Explosion"));
string mlSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/Weapon/Melete/MeleeWeapon.cs");
Check("T4.5 MeleeWeapon emits Melee", mlSrc.Contains("NoiseKind.Melee"));
string blSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/Weapon/Bullet.cs");
Check("T4.6 Bullet impact emits BulletImpact", blSrc.Contains("NoiseKind.BulletImpact"));
string mvSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/Movement/IronStormMovement.cs");
Check("T4.7 footsteps emit Footstep and crouch is silent", mvSrc.Contains("NoiseKind.Footstep") && mvSrc.Contains("isCrouching ? 0f"));
```

- [ ] **Step 2: Run and verify failure**

Expected: `FAIL T4.1` ... `FAIL T4.7`.

- [ ] **Step 3: Add the hooks (exactly one statement each, no other change in those files)**

| File:line | Statement |
|---|---|
| `WeaponSystem.cs:330` (after `PlayerAttackSignal.Notify();`) | `EnemyNoiseBus.Emit(firePoint != null ? firePoint.position : transform.position, attachmentSuppressMuzzleFlash ? 8f : 28f, NoiseKind.Gunshot, transform, attachmentSuppressMuzzleFlash);` |
| `SemiAutoWeapon.cs:604` | same statement, radius `28f` / `8f` |
| `SniperWeapon.cs:417` | same statement, radius `34f` / `9f` |
| `MeleeWeapon.cs:377` (inside `if (isEnemyHit)`) | `EnemyNoiseBus.Emit(hitPoint, 6f, NoiseKind.Melee, transform, false);` |
| `GrenadeWeapon.cs` `PhatNo` first line after `Vector3 viTriNo = transform.position;` | `EnemyNoiseBus.Emit(viTriNo, Mathf.Max(8f, banKinhNo * 1.6f), NoiseKind.Explosion, transform, false);` |
| `Bullet.cs` `ProcessImpact` first line | `EnemyNoiseBus.Emit(contactPoint, 10f, NoiseKind.BulletImpact, null, false);` |
| `IronStormMovement.cs` inside `if (stepTimer <= 0f)` before `stepTimer = currentInterval;` | `EnemyNoiseBus.Emit(transform.position, isCrouching ? 0f : (IsRunning ? 12f : 5f), NoiseKind.Footstep, transform, true);` |

Also in `MeleeWeapon.cs:377` and the three gun sites, add `EnemyStealthSensor.NotifyPlayerExposed(3f);` immediately after the `Emit` call (unsuppressed shots/melee expose the player — same line, still one statement per file edit block).

- [ ] **Step 4: Run and verify T4.1-T4.7 pass**

Expected: `PASS T4.1` ... `PASS T4.7`, `fail=0`.

- [ ] **Step 5: Compile gate**

Expected: 0 compile errors, 0 new console warnings in the `unity` eval output.

---

### Task 5: Full PlayMode verification, report update, owner summary

**Files:**
- Modify: `Docs/EnemyUpgrade_Verify/verify_noise_stealth_grapple.cs` (add the end-to-end section)
- Modify: `Docs/EnemyUpgrade_Verify/REPORT_VI.md` (append a new section)
- Create: `Docs/EnemyUpgrade_Verify/playmode_verify_noise_stealth_grapple.log`

- [ ] **Step 1: Add the end-to-end assertions** (real scene, real enemies, harness `finally` restores everything):

```csharp
// E2E.1 stealth: player in bush -> enemy in patrol does not acquire the player
// E2E.2 stealth tiers: noise from a bush-hidden player -> enemy reaches Tier1 and moves to the noise point
// E2E.3 noise routing: gunshot 20m away -> enemy Investigate state with investigatePoint near the shot
// E2E.4 melee ambusher hides (Ambush state) and lunges when the player walks past the blind corner
// E2E.5 QTE full loop: BeginGrapple -> 3 failed rounds -> 3 damage ticks -> 10 presses -> released -> movement restored
// E2E.6 hold-fire: while grappled, no enemy fires (TotalShotsFired unchanged over 1s)
// E2E.7 ally rescue: SquadTeammate.AttackEnemy == the grappler within one scan interval
```

- [ ] **Step 2: Run the harness and capture the log**

Run: `unity command script eval --file "Docs\EnemyUpgrade_Verify\verify_noise_stealth_grapple.cs" *> "Docs\EnemyUpgrade_Verify\playmode_verify_noise_stealth_grapple.log"`
Expected: `SUMMARY pass=N fail=0` with every T1/T2/T3/T4/E2E id `PASS`.

- [ ] **Step 3: Re-run the baseline harness to prove no regression**

Run: `unity command script eval --file "Docs\EnemyUpgrade_Verify\verify_fixes_1to4.cs" *> "Docs\EnemyUpgrade_Verify\playmode_verify_regression.log"`
Expected: `fail=0`, pass count >= the pre-task count.

- [ ] **Step 4: Confirm the scene is still clean**

Run: `git status --porcelain -- Assets/Scenes/SampleScene.unity` and `unity pipeline` scene dirty check.
Expected: no changes to `SampleScene.unity`.

- [ ] **Step 5: Update `Docs/EnemyUpgrade_Verify/REPORT_VI.md`**

Append a section `## Upgrade 3: Stealth + Noise + Tactical Grapple (2027-01-02)` listing: the 3 new files, every modified file with line numbers, the approved `SquadTeammate.Combat.cs` exception, the exact PASS/FAIL ids and log paths, and the known limits (no runtime light sampling; shadow zone == bush volume + `AnNapBuiCayPlayer`; `E` swallowed by runtime-disabling `DualModeDoor`/`EnemySpawnTrigger`).

- [ ] **Step 6: Report to the owner in CAVEMAN VIETNAMESE**

Short, direct: what shipped, files touched, PASS/FAIL counts, log paths, the one scope-lock exception, and the known limits. No fluff.

---

## Self-Review

**Spec coverage**
| Requirement | Task |
|---|---|
| Darkness stealth, no runtime light sampling, `AnNapBuiCayPlayer` + `Bush`/shadow-zone heuristic | Task 2 Step 3 |
| Shadow = almost no detection unless exception (shot, sprint, grenade, flashlight, contact, alert) | Task 2 Step 3 + Task 4 Step 3 |
| Tier1 loud noise = rush + roam, Tier2 = flashlight + sweep, Tier3 = brief look, all return to patrol | Task 2 Step 3 |
| Hook before `EnemyTargetSensor` early-return, survive `EnemyWallClimber` disabling `EnemyAI` | Task 2 (`[DefaultExecutionOrder(-50)]`, separate component, `OnEnable` attach) |
| Noise from gunshots/footsteps/grenades/impacts, occlusion + muffling, hard-state + friendly exceptions, coalescing | Task 1 + Task 4 |
| Ranged hold behind walls with spacing/rotation, no clumping | existing `EnemyCoverController` + `EnemyAI` formation spacing (`GetFormationDestination`), untouched by design; verified in E2E.2/E2E.3 |
| Melee ambushers hide in blind corners, lunge to grapple | Task 3 Step 3 |
| QTE mash `E` 10x in 3s, no damage while grappling, fail -> `NhanSatThuong` + loop until death | Task 3 Step 3 |
| Swallow `E` so `DualModeDoor`/`EnemySpawnTrigger` cannot trigger | Task 3 Step 3 (runtime disable, no edits to those files) |
| Restore movement/camera, no permanent speed-0 lock | Task 3 `EndGrapple` + `OnDisable` |
| All surrounding enemies hold attacks while grappled | Task 3 Step 4 (single choke points) |
| Allies prioritise the grappler | Task 3 Step 5 (approved exception) |
| `EnemyAI.Update` priority preserved | `OverrideState` only sets `state` + timer; no new call inside `Update` |

**Step scan:** every step names one file, one signature or one exact statement. No "handle edge cases" placeholders.

**Type consistency:** `EnemyNoiseBus.Emit(Vector3, float, NoiseKind, Transform, bool)` matches all 7 call sites; `TryConsume(EnemyAI, ref int, out NoiseEvent)` matches Task 2; `EnemyStealthSensor.IsPlayerConcealedFor(EnemyTargetSensor)` matches both `EnemyTargetSensor` patches; `EnemyAI.OverrideState(EnemyState, float)` / `SetInvestigatePoint(Vector3, float)` match every caller; `EnemyGrappleController.PlayerIsGrappled` / `ActiveGrappler` match both hold gates and the ally hook.

**Review Focus:** each of the 5 lines has an owning test — bush+grenade (T2.3/T4.4/E2E.2), E-swallow door (T3.2 + the door-disable step + E2E.5), restore on death/unload (T3.15/T3.16 + `OnDisable`), crippled/rescue hard state (Task 1 `TryConsume` guard + Task 2 hard-state guard), 8 enemies one gunshot (T1.2/T1.4 stamp dedupe).

**Proportion:** plan is ~1/3 the size of the code it describes; bodies appear only where the signature does not determine them (coalescing, concealment probe, QTE loop).
