using UnityEngine;
using UnityEngine.AI;
using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;

var sb = new StringBuilder();
int pass = 0, fail = 0;
Action<string, bool> Check = (n, ok) => { if (ok) pass++; else fail++; sb.AppendLine((ok ? "PASS " : "FAIL ") + n); };
Action<string> Diag = s => sb.AppendLine("DIAG " + s);
Func<object, string, object> GetF = (o, n) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
Action<object, string, object> SetF = (o, n, v) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(o, v);

var savedLock = Cursor.lockState; var savedVis = Cursor.visible;
float savedTimeScale = Time.timeScale;
Time.timeScale = 1f;

GameObject playerGO = GameObject.FindGameObjectWithTag("Player");
Transform pl = playerGO != null ? playerGO.transform : null;
EnemyAI anyEnemy = UnityEngine.Object.FindFirstObjectByType<EnemyAI>();

// Allies auto-shoot any enemy in range; during deterministic stealth assertions that would
// flip enemies into Chase and latch the global alert, so pause them and restore in finally.
var savedMates = new List<SquadTeammate>();
foreach (var m in UnityEngine.Object.FindObjectsByType<SquadTeammate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
{
    if (m == null) continue;
    if (m.enabled) { m.enabled = false; savedMates.Add(m); }
}

GameObject testBush = null;
EnemyAI farEnemy = null;
bool farLightWasEnabled = false;
Light farLight = null;

// E2E scratch state, declared outside the try so the finally can always restore the session.
var e2eWalls = new List<GameObject>();
var e2eUnreg = new List<SquadTeammate>();
EnemyAI[] e2eLive = new EnemyAI[0];
var e2eWasEnabled = new Dictionary<EnemyAI, bool>();
EnemyAI e2eStealth = null;
EnemyAI e2eMelee = null;
EnemyAI e2eRanged = null;
EnemyGrappleController e2eGc = null;
SquadTeammate e2eMate = null;
Vector3 e2eSavedPlayerPos = Vector3.zero;
bool e2eSavedPlayerPosValid = false;

try
{
    // =====================================================================================
    // TASK 1 - EnemyNoiseBus
    // =====================================================================================
    EnemyNoiseBus.ClearAll();
    EnemyNoiseBus.Emit(new Vector3(10f, 0f, 0f), 20f, NoiseKind.Gunshot, null, false);
    Check("T1.1 emit registers one event", EnemyNoiseBus.ActiveCount == 1);

    EnemyNoiseBus.Emit(new Vector3(10.4f, 0f, 0f), 20f, NoiseKind.Gunshot, null, false);
    Check("T1.2 overlapping noise coalesces", EnemyNoiseBus.ActiveCount == 1);

    EnemyNoiseBus.Emit(new Vector3(10.4f, 0f, 0f), 20f, NoiseKind.Footstep, null, false);
    Check("T1.3 different kind does not coalesce", EnemyNoiseBus.ActiveCount == 2);

    EnemyNoiseBus.ClearAll();
    Vector3 enemyPos = anyEnemy != null ? anyEnemy.transform.position : Vector3.zero;
    EnemyNoiseBus.Emit(enemyPos, 20f, NoiseKind.Gunshot, null, false);
    int stamp = 0;
    NoiseEvent evt;
    bool got1 = EnemyNoiseBus.TryConsume(anyEnemy, ref stamp, out evt);
    bool got2 = EnemyNoiseBus.TryConsume(anyEnemy, ref stamp, out evt);
    Check("T1.4 consume is once-only per stamp [got1=" + got1 + " got2=" + got2 + " stamp=" + stamp + "]", got1 && !got2);

    EnemyNoiseBus.ClearAll();
    Check("T1.5 no loud player noise when idle", !EnemyNoiseBus.IsLoudPlayerNoiseWithin(3f));
    EnemyNoiseBus.Emit(pl != null ? pl.position : Vector3.zero, 28f, NoiseKind.Gunshot, pl, false);
    Check("T1.6 unsuppressed gunshot is loud player noise", EnemyNoiseBus.IsLoudPlayerNoiseWithin(3f));

    EnemyNoiseBus.ClearAll();
    EnemyNoiseBus.Emit(pl != null ? pl.position : Vector3.zero, 8f, NoiseKind.Gunshot, pl, true);
    Check("T1.7 suppressed gunshot is NOT loud player noise", !EnemyNoiseBus.IsLoudPlayerNoiseWithin(3f));
    EnemyNoiseBus.ClearAll();

    // =====================================================================================
    // TASK 2 - EnemyStealthSensor (concealment + 3 tiers)
    // =====================================================================================
    Check("T2.1 EnemyState has Suspect + Ambush",
        Enum.IsDefined(typeof(EnemyState), "Suspect") && Enum.IsDefined(typeof(EnemyState), "Ambush"));

    // Deterministic pick: farthest enemy, so the contact exception cannot fire.
    var allE = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
        .Where(e => e != null && e.gameObject.scene.IsValid() && !e.IsDead).ToArray();
    farEnemy = allE.OrderByDescending(e => pl != null ? Vector3.Distance(e.transform.position, pl.position) : 0f).FirstOrDefault();
    Diag("T2 farEnemy=" + (farEnemy != null ? farEnemy.name : "null")
        + " dist=" + (farEnemy != null && pl != null ? Vector3.Distance(farEnemy.transform.position, pl.position).ToString("F1") : "n/a")
        + " state=" + (farEnemy != null ? farEnemy.CurrentState.ToString() : "n/a"));

    EnemyStealthSensor.DebugReset();
    EnemyNoiseBus.ClearAll();
    await Task.Delay(80); // let the frame-cached probe refresh

    Check("T2.2 player in the open is not concealed",
        farEnemy != null && !EnemyStealthSensor.IsPlayerConcealedFor(farEnemy.Sensor));

    // Throwaway bush volume centred on the player.
    testBush = new GameObject("TestBush");
    testBush.tag = "Bush";
    SphereCollider bushCol = testBush.AddComponent<SphereCollider>();
    bushCol.isTrigger = true;
    bushCol.radius = 1.5f;
    testBush.transform.position = pl.position + Vector3.up * 0.65f;
    Physics.SyncTransforms();
    await Task.Delay(80);

    Check("T2.3 player inside bush is concealed",
        farEnemy != null && EnemyStealthSensor.IsPlayerConcealedFor(farEnemy.Sensor));

    EnemyStealthSensor.NotifyPlayerExposed(3f);
    await Task.Delay(80);
    Check("T2.4 unsuppressed shot breaks concealment",
        farEnemy != null && !EnemyStealthSensor.IsPlayerConcealedFor(farEnemy.Sensor));

    EnemyStealthSensor.DebugReset();
    await Task.Delay(80);
    Check("T2.5 concealment restored once the exposure pulse expires",
        farEnemy != null && EnemyStealthSensor.IsPlayerConcealedFor(farEnemy.Sensor));

    string stealthSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyStealthSensor.cs");
    Check("T2.6 exception triggers wired: sprint/run, dash, contact, flashlight, alert",
        stealthSrc.Contains("IsRunning") && stealthSrc.Contains("IsDashing")
        && stealthSrc.Contains("IsFlashlightOn") && stealthSrc.Contains("s_alertUntil"));

    EnemyStealthSensor sens = farEnemy != null ? farEnemy.GetComponent<EnemyStealthSensor>() : null;
    Check("T2.7 stealth sensor auto-attached to a live enemy", sens != null);

    if (sens != null)
    {
        farLight = farEnemy.GetComponentInChildren<Light>(true);
        farLightWasEnabled = farLight != null && farLight.enabled;

        sens.DebugApplyTier(StealthTier.Tier2Suspect);
        Check("T2.8 Tier2 sets Suspect state [state=" + farEnemy.CurrentState + "]", farEnemy.CurrentState == EnemyState.Suspect);
        Check("T2.9 Tier2 turns the enemy flashlight on [on=" + sens.FlashlightOn + "]", sens.FlashlightOn && farLight != null && farLight.enabled);

        sens.DebugApplyTier(StealthTier.Tier1LoudNoise);
        Check("T2.10 Tier1 rushes to Investigate [state=" + farEnemy.CurrentState + "]", farEnemy.CurrentState == EnemyState.Investigate);
        Check("T2.11 Tier1 leaves the flashlight off [on=" + sens.FlashlightOn + "]", !sens.FlashlightOn);

        sens.DebugApplyTier(StealthTier.Tier3Light);
        Check("T2.12 Tier3 also investigates (brief look) [state=" + farEnemy.CurrentState + "]", farEnemy.CurrentState == EnemyState.Investigate);

        sens.DebugApplyTier(StealthTier.None);
        Check("T2.13 tier cleared resets to None", sens.CurrentTier == StealthTier.None && !sens.FlashlightOn);
    }

    // =====================================================================================
    // TASK 3 - EnemyGrappleController (ambush, QTE, hold-fire/hold-melee, ally priority)
    // =====================================================================================
    EnemyAI melee = allE.FirstOrDefault(e => e.GetComponent<EnemyMeleeAttack>() != null
        && e.GetComponent<EnemyRangedAttack>() == null && !e.IsDead);
    EnemyGrappleController gc = melee != null ? melee.GetComponent<EnemyGrappleController>() : null;
    Diag("T3 melee=" + (melee != null ? melee.name : "null")
        + " gc=" + (gc != null) + " dist=" + (melee != null && pl != null
            ? Vector3.Distance(melee.transform.position, pl.position).ToString("F1") : "n/a"));

    Check("T3.1 grapple controller auto-attached to melee enemy", gc != null);

    HealthSystem playerHealth = pl != null ? pl.GetComponentInChildren<HealthSystem>(true) : null;
    IronStormMovement mv = pl != null ? pl.GetComponentInChildren<IronStormMovement>(true) : null;
    Check("T3.1b player has HealthSystem + IronStormMovement", playerHealth != null && mv != null);

    if (gc != null && playerHealth != null && mv != null)
    {
        // Deterministic damage path: strip the energy shield so the QTE hit lands on mauHienTai.
        float savedGiap = (float)GetF(playerHealth, "giapHienTai");
        float savedGiapDef = (float)GetF(playerHealth, "giapPhongThu");
        SetF(playerHealth, "giapHienTai", 0f);
        SetF(playerHealth, "giapPhongThu", 0f);

        if (EnemyGrappleController.PlayerIsGrappled) gc.EndGrapple(false);
        mv.enabled = true;
        await Task.Delay(80);

        bool began = gc.BeginGrapple(pl);
        Check("T3.2 PlayerIsGrappled true after BeginGrapple [began=" + began + "]", began && EnemyGrappleController.PlayerIsGrappled);
        Check("T3.3 ActiveGrappler is the ambusher", EnemyGrappleController.ActiveGrappler == melee.transform);
        Check("T3.4 IronStormMovement disabled during grapple [enabled=" + mv.enabled + "]", !mv.enabled);
        Check("T3.5 QTE starts at 0/10 with 3s [p=" + gc.QtePresses + " t=" + gc.QteTimeLeft.ToString("F2") + "]",
            gc.QtePresses == 0 && gc.QteTimeLeft > 2.5f && gc.QteTimeLeft <= 3f);

        // E-swallow: the only two E-key consumers must be runtime-disabled for the QTE window.
        DualModeDoor[] doorsNow = UnityEngine.Object.FindObjectsByType<DualModeDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        EnemySpawnTrigger[] trigsNow = UnityEngine.Object.FindObjectsByType<EnemySpawnTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int doorsDisabled = doorsNow.Count(d => d != null && !d.enabled);
        int trigsDisabled = trigsNow.Count(t => t != null && !t.enabled);
        Diag("T3 doors=" + doorsNow.Length + " disabled=" + doorsDisabled
            + " triggers=" + trigsNow.Length + " disabled=" + trigsDisabled);
        Check("T3.17 E-key consumers disabled during QTE (DualModeDoor + EnemySpawnTrigger)",
            doorsNow.Length > 0 && doorsDisabled == doorsNow.Length
            && trigsNow.Length > 0 && trigsDisabled == trigsNow.Length);

        // T3.6 no damage while grappling
        float hpBefore = playerHealth.MauHienTai;
        await Task.Delay(220);
        Check("T3.6 no damage while QTE is running [hp=" + playerHealth.MauHienTai.ToString("F1") + "]",
            Mathf.Approximately(playerHealth.MauHienTai, hpBefore));

        // T3.7 hold-fire: a ready ranged unit must be refused while the player is grappled.
        EnemyRangedAttack anyRanged = UnityEngine.Object.FindObjectsByType<EnemyRangedAttack>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .FirstOrDefault(r => r != null && r.GetComponent<EnemyAI>() != null && !r.GetComponent<EnemyAI>().IsDead);
        if (anyRanged != null)
        {
            SetF(anyRanged, "nextAttackTime", 0f);
            int shotsBefore = anyRanged.TotalShotsFired;
            bool fired = anyRanged.TryAttack(pl);
            Check("T3.7 ranged TryAttack is refused while grappled [fired=" + fired
                + " shots=" + shotsBefore + "->" + anyRanged.TotalShotsFired + "]",
                !fired && anyRanged.TotalShotsFired == shotsBefore);
        }
        else
        {
            Check("T3.7 ranged TryAttack is refused while grappled", false);
        }

        // T3.7b hold-melee: ExecuteHit must not damage the player while the QTE runs.
        EnemyMeleeAction anyMeleeAction = UnityEngine.Object.FindObjectsByType<EnemyMeleeAction>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .FirstOrDefault(a => a != null);
        if (anyMeleeAction != null)
        {
            float hpBeforeMelee = playerHealth.MauHienTai;
            anyMeleeAction.ExecuteHit(pl.position + Vector3.forward, pl);
            await Task.Delay(60);
            Check("T3.7b melee ExecuteHit is refused while grappled [hp=" + playerHealth.MauHienTai.ToString("F1") + "]",
                Mathf.Approximately(playerHealth.MauHienTai, hpBeforeMelee));
        }
        else
        {
            Check("T3.7b melee ExecuteHit is refused while grappled", false);
        }

        // T3.8 ally prioritises the grappler (invoke the real ScanNearestEnemy).
        SquadTeammate mate = UnityEngine.Object.FindObjectsByType<SquadTeammate>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(m => m != null && !m.IsDead);
        if (mate != null)
        {
            Vector3 savedMatePos = mate.transform.position;
            SetF(mate, "attackEnemy", null);
            SetF(mate, "attackTarget", null);
            SetF(mate, "targetLockUntil", 0f);
            mate.transform.position = melee.transform.position + new Vector3(4f, 0f, 0f);
            Physics.SyncTransforms();
            MethodInfo scan = typeof(SquadTeammate).GetMethod("ScanNearestEnemy",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (scan != null) scan.Invoke(mate, null);
            EnemyAI picked = mate.AttackEnemy;
            Diag("T3.8 ally=" + mate.name + " picked=" + (picked != null ? picked.name : "null"));
            Check("T3.8 ally scan targets the grappler [picked=" + (picked != null ? picked.name : "null") + "]",
                picked != null && picked.transform == melee.transform);
            mate.transform.position = savedMatePos;
            SetF(mate, "attackEnemy", null);
            SetF(mate, "attackTarget", null);
            SetF(mate, "targetLockUntil", 0f);
        }
        else
        {
            Check("T3.8 ally scan targets the grappler", false);
        }

        // T3.9-T3.11 success path
        for (int i = 0; i < 10; i++) gc.ForceQtePress();
        Check("T3.9 ten presses end the grapple [grappled=" + EnemyGrappleController.PlayerIsGrappled + "]",
            !EnemyGrappleController.PlayerIsGrappled);
        Check("T3.10 IronStormMovement re-enabled after success [enabled=" + mv.enabled + "]", mv.enabled);
        Check("T3.11 no damage on a successful QTE [hp=" + playerHealth.MauHienTai.ToString("F1") + "]",
            Mathf.Approximately(playerHealth.MauHienTai, hpBefore));

        doorsNow = UnityEngine.Object.FindObjectsByType<DualModeDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        trigsNow = UnityEngine.Object.FindObjectsByType<EnemySpawnTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Check("T3.18 E-key consumers restored after grapple",
            doorsNow.All(d => d == null || d.enabled) && trigsNow.All(t => t == null || t.enabled));

        // T3.12-T3.14 failure path: damage via NhanSatThuong and the loop restarts
        float hpBeforeFail = playerHealth.MauHienTai;
        gc.BeginGrapple(pl);
        SetF(gc, "qteTimeLeft", 0.01f);
        await Task.Delay(180);
        Check("T3.13 failed QTE dealt damage [hp=" + hpBeforeFail.ToString("F1") + "->" + playerHealth.MauHienTai.ToString("F1") + "]",
            playerHealth.MauHienTai < hpBeforeFail - 0.01f);
        Check("T3.14 grapple loop restarted after failure [grappled=" + EnemyGrappleController.PlayerIsGrappled
            + " p=" + gc.QtePresses + "]", EnemyGrappleController.PlayerIsGrappled && gc.QtePresses == 0);

        // T3.15-T3.16 clean restore on forced end
        gc.EndGrapple(false);
        Check("T3.15 movement restored after EndGrapple [enabled=" + mv.enabled + "]", mv.enabled);
        Check("T3.16 static flags cleared",
            !EnemyGrappleController.PlayerIsGrappled && EnemyGrappleController.ActiveGrappler == null);

        // Restore the shield so later sections / the live session see the original values.
        SetF(playerHealth, "giapHienTai", savedGiap);
        SetF(playerHealth, "giapPhongThu", savedGiapDef);
    }

    // =====================================================================================
    // TASK 4 - noise emission hooks (source assertions)
    // =====================================================================================
    string wDir = "Assets/Script_Pugatory/Phuc/Weapon/Phân loai vũ khí";
    string wsSrc = System.IO.File.ReadAllText(wDir + "/WeaponSystem.cs");
    Check("T4.1 WeaponSystem emits a suppression-aware Gunshot",
        wsSrc.Contains("EnemyNoiseBus.Emit") && wsSrc.Contains("NoiseKind.Gunshot"));

    string saSrc = System.IO.File.ReadAllText(wDir + "/SemiAutoWeapon.cs");
    Check("T4.2 SemiAutoWeapon emits Gunshot", saSrc.Contains("EnemyNoiseBus.Emit") && saSrc.Contains("NoiseKind.Gunshot"));

    string snSrc = System.IO.File.ReadAllText(wDir + "/SniperWeapon.cs");
    Check("T4.3 SniperWeapon emits Gunshot", snSrc.Contains("EnemyNoiseBus.Emit") && snSrc.Contains("NoiseKind.Gunshot"));

    string grSrc = System.IO.File.ReadAllText(wDir + "/GrenadeWeapon.cs");
    Check("T4.4 GrenadeWeapon emits Explosion", grSrc.Contains("NoiseKind.Explosion"));

    string mlSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/Weapon/Melete/MeleeWeapon.cs");
    Check("T4.5 MeleeWeapon emits Melee", mlSrc.Contains("NoiseKind.Melee"));

    string blSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/Weapon/Bullet.cs");
    Check("T4.6 Bullet impact emits BulletImpact", blSrc.Contains("NoiseKind.BulletImpact"));

    string mvSrc = System.IO.File.ReadAllText("Assets/Script_Pugatory/Phuc/Movement/IronStormMovement.cs");
    Check("T4.7 footsteps emit Footstep and crouch is silent",
        mvSrc.Contains("NoiseKind.Footstep") && mvSrc.Contains("isCrouching ? 0f"));

    Check("T4.8 unsuppressed shots/melee expose the player (NotifyPlayerExposed wired)",
        wsSrc.Contains("EnemyStealthSensor.NotifyPlayerExposed")
        && saSrc.Contains("EnemyStealthSensor.NotifyPlayerExposed")
        && snSrc.Contains("EnemyStealthSensor.NotifyPlayerExposed")
        && mlSrc.Contains("EnemyStealthSensor.NotifyPlayerExposed"));

    // =====================================================================================
    // TASK 5 - E2E (live PlayMode, real components, real timers)
    // =====================================================================================
    if (pl != null && playerHealth != null && mv != null)
    {
        e2eSavedPlayerPos = pl.position;
        e2eSavedPlayerPosValid = true;
        CharacterController e2eCc = playerGO.GetComponent<CharacterController>();

        // Allies auto-shoot anything in range and their bullets emit BulletImpact noise, which
        // would flip the stealth tier machine mid-assertion: unregister AND disable them.
        foreach (var m in UnityEngine.Object.FindObjectsByType<SquadTeammate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (m == null || m.IsDead) continue;
            SquadManager.Unregister(m);
            if (m.enabled) m.enabled = false;
            e2eUnreg.Add(m);
        }

        // Only enemies that are actually ticking: FindObjectsByType(Include) also returns the
        // inactive scene copies whose EnemyStealthSensor.isActiveAndEnabled is false.
        e2eLive = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(e => e != null && e.gameObject.activeInHierarchy && !e.IsDead).ToArray();
        // Prefer plain ranged units (no MedicController) so a heal channel cannot steal the frame
        // from the stealth assertions; fall back to any ranged unit.
        e2eStealth = e2eLive.FirstOrDefault(e => e.GetComponent<EnemyRangedAttack>() != null
                && e.GetComponent<EnemyMedicController>() == null)
            ?? e2eLive.FirstOrDefault(e => e.GetComponent<EnemyRangedAttack>() != null);
        e2eRanged = e2eLive.Where(e => e.GetComponent<EnemyRangedAttack>() != null
                && e.GetComponent<EnemyMedicController>() == null && e != e2eStealth).FirstOrDefault()
            ?? e2eLive.Where(e => e.GetComponent<EnemyRangedAttack>() != null && e != e2eStealth).FirstOrDefault();
        e2eMelee = e2eLive.FirstOrDefault(e => e.GetComponent<EnemyMeleeAttack>() != null
            && e.GetComponent<EnemyRangedAttack>() == null);
        e2eMate = e2eUnreg.FirstOrDefault();
        Diag("E2E live=" + e2eLive.Length + " stealth=" + (e2eStealth != null ? e2eStealth.name : "null")
            + " ranged=" + (e2eRanged != null ? e2eRanged.name : "null")
            + " melee=" + (e2eMelee != null ? e2eMelee.name : "null")
            + " mates=" + e2eUnreg.Count);

        // Floor probe that ignores character colliders: a plain raycast hits the Player's own
        // capsule and lifts the rig several metres off the ground.
        Func<Vector3, float> FloorY = spot =>
        {
            RaycastHit[] hits = Physics.RaycastAll(spot + Vector3.up * 3f, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore);
            float best = spot.y;
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null) continue;
                if (c.transform.root == pl.root) continue;
                if (c.GetComponentInParent<EnemyAI>() != null) continue;
                if (c.GetComponentInParent<SquadTeammate>() != null) continue;
                if (!found || hits[i].point.y > best) { best = hits[i].point.y; found = true; }
            }
            return best;
        };
        Action<Vector3> PlacePlayer = spot =>
        {
            float fy = FloorY(spot);
            float half = e2eCc != null ? e2eCc.height * 0.5f : 1f;
            pl.position = new Vector3(spot.x, fy + half + 0.05f, spot.z);
            Physics.SyncTransforms();
        };
        Func<NavMeshAgent, Vector3, float, bool> HardPlace = (ag, center, radius) =>
        {
            if (ag == null || !ag.enabled) return false;
            Rigidbody rb = ag.GetComponent<Rigidbody>();
            RigidbodyInterpolation savedInterp = rb != null ? rb.interpolation : RigidbodyInterpolation.None;
            for (int i = 0; i < 24; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
                NavMeshHit nh;
                if (!NavMesh.SamplePosition(center + dir * radius, out nh, Mathf.Max(4f, radius * 1.5f), NavMesh.AllAreas)) continue;
                if (rb != null) rb.interpolation = RigidbodyInterpolation.None;
                ag.enabled = false;
                ag.transform.position = nh.position;
                ag.enabled = true;
                ag.updatePosition = true;
                if (ag.isOnNavMesh) { ag.ResetPath(); ag.velocity = Vector3.zero; ag.isStopped = true; }
                Physics.SyncTransforms();
                if (rb != null) rb.interpolation = savedInterp;
                if (ag.isOnNavMesh && Vector3.Distance(ag.transform.position, center) <= radius + 2f) return true;
            }
            return false;
        };
        MethodInfo clearTargetMi = typeof(EnemyTargetSensor).GetMethod("ClearTarget",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Action<EnemyAI> ClearTarget = e =>
        {
            if (e == null || e.Sensor == null || clearTargetMi == null) return;
            clearTargetMi.Invoke(e.Sensor, null);
        };
        // Freeze the AI state machine for one enemy. Without this EvaluateState stomps the state
        // under test every stateCheckInterval (0.1s).
        Action<EnemyAI> Isolate = e =>
        {
            if (e == null) return;
            if (!e2eWasEnabled.ContainsKey(e))
            {
                e2eWasEnabled[e] = (bool)GetF(e, "lockStateFromInspector");
            }
            SetF(e, "lockStateFromInspector", true);
            SetF(e, "enableRandomPatrol", false);
            SetF(e, "stateOverrideUntil", 0f);
            SetF(e, "state", EnemyState.Idle);
            NavMeshAgent ag = e.GetComponent<NavMeshAgent>();
            if (ag != null && ag.isOnNavMesh) { ag.isStopped = true; ag.ResetPath(); }
            ClearTarget(e);
            EnemyStealthSensor st = e.GetComponent<EnemyStealthSensor>();
            if (st != null) st.DebugApplyTier(StealthTier.None);
        };
        Action<EnemyAI, Vector3> Face = (e, target) =>
        {
            Vector3 d = target - e.transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.01f) e.transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            Physics.SyncTransforms();
        };

        if (e2eStealth != null && e2eRanged != null && e2eMelee != null)
        {
            Vector3 arena = new Vector3(-3.24f, 0.48f, 17f);
            PlacePlayer(arena);
            await Task.Delay(200);
            EnemyNoiseBus.ClearAll();
            EnemyStealthSensor.DebugReset();
            Isolate(e2eStealth);
            Isolate(e2eRanged);
            Isolate(e2eMelee);

            // ---- E2E.1 stealth: bush-hidden player is never acquired ----
            GameObject e2eBush = new GameObject("E2E_HideVolume");
            e2eBush.tag = "Bush";
            SphereCollider e2eBushCol = e2eBush.AddComponent<SphereCollider>();
            e2eBushCol.isTrigger = true;
            e2eBushCol.radius = 1.5f;
            e2eBush.transform.position = pl.position + Vector3.up * 0.65f;
            Physics.SyncTransforms();

            bool placed1 = HardPlace(e2eStealth.GetComponent<NavMeshAgent>(), pl.position + new Vector3(0f, 0f, 20f), 1.5f);
            Face(e2eStealth, pl.position);
            await Task.Delay(150);
            bool concealed1 = EnemyStealthSensor.IsPlayerConcealedFor(e2eStealth.Sensor);
            await Task.Delay(1600);
            Diag("E2E.1 placed=" + placed1 + " concealed=" + concealed1
                + " target=" + (e2eStealth.Sensor.CurrentTarget != null ? e2eStealth.Sensor.CurrentTarget.name : "null")
                + " state=" + e2eStealth.CurrentState
                + " tier=" + e2eStealth.GetComponent<EnemyStealthSensor>().CurrentTier);
            Check("E2E.1 bush-hidden player is never acquired over 1.6s",
                placed1 && concealed1 && e2eStealth.Sensor.CurrentTarget == null);

            // ---- E2E.2 stealth tiers: a loud noise from the hidden player escalates to Tier1 ----
            Isolate(e2eStealth);
            await Task.Delay(80);
            Vector3 noiseAtPlayer = pl.position;
            EnemyNoiseBus.Emit(noiseAtPlayer, 28f, NoiseKind.Gunshot, pl, false);
            await Task.Delay(260);
            EnemyStealthSensor e2eStealthComp = e2eStealth.GetComponent<EnemyStealthSensor>();
            Vector3 ipA = (Vector3)GetF(e2eStealth, "investigatePoint");
            float ipErrA = Vector3.Distance(ipA, noiseAtPlayer);
            Diag("E2E.2 tier=" + e2eStealthComp.CurrentTier + " state=" + e2eStealth.CurrentState
                + " ipErr=" + ipErrA.ToString("F2"));
            Check("E2E.2 noise from the bush reaches Tier1LoudNoise and rushes the noise point",
                e2eStealthComp.CurrentTier == StealthTier.Tier1LoudNoise
                && e2eStealth.CurrentState == EnemyState.Investigate
                && ipErrA <= 1.5f);

            // ---- E2E.1c counter-proof: same enemy, bush removed -> it acquires the player ----
            EnemyNoiseBus.ClearAll();
            EnemyStealthSensor.DebugReset();
            if (e2eBush != null) { UnityEngine.Object.Destroy(e2eBush); e2eBush = null; }
            Isolate(e2eStealth);
            Face(e2eStealth, pl.position);
            float tAcq = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - tAcq < 1.6f && e2eStealth.Sensor.CurrentTarget == null)
                await Task.Delay(50);
            Diag("E2E.1c acquired=" + (e2eStealth.Sensor.CurrentTarget != null)
                + " in=" + (Time.realtimeSinceStartup - tAcq).ToString("F2") + "s");
            Check("E2E.1c same enemy acquires the player once the bush is gone",
                e2eStealth.Sensor.CurrentTarget == pl);

            // ---- E2E.3 noise routing: a gunshot 20m away sends a far enemy to investigate it ----
            Isolate(e2eStealth);
            bool placed3 = HardPlace(e2eRanged.GetComponent<NavMeshAgent>(), pl.position + new Vector3(0f, 0f, 30f), 1.5f);
            Vector3 away3 = e2eRanged.transform.position - pl.position;
            away3.y = 0f;
            if (away3.sqrMagnitude > 0.01f) e2eRanged.transform.rotation = Quaternion.LookRotation(away3.normalized, Vector3.up);
            Physics.SyncTransforms();
            EnemyStealthSensor.DebugReset();
            EnemyNoiseBus.ClearAll();
            Isolate(e2eRanged);
            await Task.Delay(120);
            Vector3 shotPoint = pl.position + new Vector3(0f, 0f, 20f);
            EnemyNoiseBus.Emit(shotPoint, 28f, NoiseKind.Gunshot, pl, false);
            await Task.Delay(300);
            EnemyStealthSensor e2eRangedComp = e2eRanged.GetComponent<EnemyStealthSensor>();
            Vector3 ipB = (Vector3)GetF(e2eRanged, "investigatePoint");
            float ipErrB = Vector3.Distance(ipB, shotPoint);
            Diag("E2E.3 placed=" + placed3 + " dNoise=" + Vector3.Distance(e2eRanged.transform.position, shotPoint).ToString("F1")
                + " tier=" + e2eRangedComp.CurrentTier + " state=" + e2eRanged.CurrentState
                + " ipErr=" + ipErrB.ToString("F2")
                + " agOnNav=" + (e2eRanged.GetComponent<NavMeshAgent>() != null && e2eRanged.GetComponent<NavMeshAgent>().isOnNavMesh)
                + " agStopped=" + (e2eRanged.GetComponent<NavMeshAgent>() != null && e2eRanged.GetComponent<NavMeshAgent>().isStopped)
                + " agPath=" + (e2eRanged.GetComponent<NavMeshAgent>() != null && e2eRanged.GetComponent<NavMeshAgent>().hasPath)
                + " agRem=" + (e2eRanged.GetComponent<NavMeshAgent>() != null ? e2eRanged.GetComponent<NavMeshAgent>().remainingDistance.ToString("F1") : "-")
                + " bodyLock=" + (e2eRanged.BodyStatus != null && e2eRanged.BodyStatus.DangKhoaDiChuyen)
                + " crippled=" + e2eRanged.IsCrippled
                + " rescue=" + e2eRanged.RescueBusy
                + " grenade=" + (e2eRanged.Sensor != null && e2eRanged.Sensor.HasGrenadeThreat)
                + " locked=" + (bool)GetF(e2eRanged, "lockStateFromInspector")
                + " rndPatrol=" + (bool)GetF(e2eRanged, "enableRandomPatrol")
                + " enemyPos=" + e2eRanged.transform.position.ToString("F1")
                + " shot=" + shotPoint.ToString("F1"));
            Check("E2E.3 gunshot 20m away routes the enemy to Investigate at the shot point",
                placed3 && e2eRangedComp.CurrentTier == StealthTier.Tier1LoudNoise
                && e2eRanged.CurrentState == EnemyState.Investigate
                && ipErrB <= 1.5f);

            // ---- E2E.4 melee ambusher: hides in a blind corner, then lunges + grapples ----
            EnemyNoiseBus.ClearAll();
            EnemyStealthSensor.DebugReset();
            Vector3 pocket = new Vector3(-3.24f, 0.48f, 24f);
            float wallTop = pocket.y + 2.5f;
            // NOTE: the wall names must NOT contain "bush" (EnemyStealthSensor matches the name
            // substring case-insensitively, so "AmbushBox" would be treated as a bush volume).
            Action<Vector3, Vector3> Wall = (pos, size) =>
            {
                GameObject w = GameObject.CreatePrimitive(PrimitiveType.Cube);
                w.name = "E2E_PocketWall";
                w.transform.position = pos;
                w.transform.localScale = size;
                e2eWalls.Add(w);
            };
            Wall(new Vector3(pocket.x + 2.6f, wallTop, pocket.z), new Vector3(0.5f, 4f, 6.5f));
            Wall(new Vector3(pocket.x - 2.6f, wallTop, pocket.z), new Vector3(0.5f, 4f, 6.5f));
            Wall(new Vector3(pocket.x, wallTop, pocket.z + 2.6f), new Vector3(6.5f, 4f, 0.5f));
            Wall(new Vector3(pocket.x, wallTop, pocket.z - 2.6f), new Vector3(6.5f, 4f, 0.5f));
            PlacePlayer(new Vector3(pocket.x, 0.48f, pocket.z - 3f));
            await Task.Delay(120);
            Isolate(e2eMelee);
            await Task.Delay(80);
            e2eGc = e2eMelee.GetComponent<EnemyGrappleController>();
            bool placed4 = HardPlace(e2eMelee.GetComponent<NavMeshAgent>(), pocket, 0.6f);

            bool sawAmbush = false;
            float tAmb = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - tAmb < 4f && e2eMelee.CurrentState != EnemyState.Ambush)
                await Task.Delay(50);
            sawAmbush = e2eMelee.CurrentState == EnemyState.Ambush;
            Diag("E2E.4 placed=" + placed4 + " ambush=" + sawAmbush
                + " hidePos=" + e2eMelee.transform.position.ToString("F1")
                + " dPlayer=" + Vector3.Distance(e2eMelee.transform.position, pl.position).ToString("F2"));
            Check("E2E.4 melee ambusher enters Ambush behind cover", placed4 && sawAmbush);

            // The ambusher picks its OWN hide point, so walk the player into AmbushTriggerRange of
            // that point rather than assuming it is the synthetic box centre. Pick the approach
            // direction that is actually open air: hidePos is inside the pocket box, so a fixed
            // -z offset lands the player INSIDE the south wall (no LOS from anywhere, and the
            // later hold-fire assertion would be vacuous).
            NavMeshHit ph;
            int airMask = ~0;
            airMask &= ~(1 << pl.gameObject.layer);
            int enemyBitA = LayerMask.NameToLayer("Enemy");
            if (enemyBitA >= 0) airMask &= ~(1 << enemyBitA);
            int allyBitA = LayerMask.NameToLayer("Ally");
            if (allyBitA >= 0) airMask &= ~(1 << allyBitA);
            Vector3 approach = e2eMelee.transform.position + new Vector3(0f, 0f, -3f);
            bool foundApproach = false;
            for (int i = 0; i < 8 && !foundApproach; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
                Vector3 cand = e2eMelee.transform.position + dir * 3f;
                if (!NavMesh.SamplePosition(cand, out ph, 3f, NavMesh.AllAreas)) continue;
                if (Physics.CheckSphere(ph.position + Vector3.up * 1f, 0.5f, airMask, QueryTriggerInteraction.Ignore))
                    continue;
                approach = ph.position;
                foundApproach = true;
            }
            if (!foundApproach && NavMesh.SamplePosition(approach, out ph, 4f, NavMesh.AllAreas)) approach = ph.position;
            PlacePlayer(new Vector3(approach.x, approach.y, approach.z));
            Diag("E2E.4b approach open=" + foundApproach + " pos=" + approach.ToString("F1"));
            float tLunge = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - tLunge < 5f && e2eGc != null && !e2eGc.IsGrappling)
                await Task.Delay(50);
            bool grappled = e2eGc != null && e2eGc.IsGrappling;
            Diag("E2E.4 lunge grappling=" + grappled + " state=" + e2eMelee.CurrentState
                + " t=" + (Time.realtimeSinceStartup - tLunge).ToString("F2")
                + " dist=" + Vector3.Distance(e2eMelee.transform.position, pl.position).ToString("F2"));
            Check("E2E.4b ambusher lunges out of cover and starts the grapple QTE",
                grappled && EnemyGrappleController.PlayerIsGrappled
                && EnemyGrappleController.ActiveGrappler == e2eMelee.transform);

            if (grappled && e2eGc != null)
            {
                // ---- E2E.5 QTE failure loop: 3 fails -> 3 damage ticks, still grappling ----
                float savedGiap2 = (float)GetF(playerHealth, "giapHienTai");
                float savedGiapDef2 = (float)GetF(playerHealth, "giapPhongThu");
                SetF(playerHealth, "giapHienTai", 0f);
                SetF(playerHealth, "giapPhongThu", 0f);
                if (playerHealth.MauHienTai < playerHealth.MauToiDa)
                    playerHealth.HoiMau(playerHealth.MauToiDa - playerHealth.MauHienTai);

                int damageTicks = 0;
                float hpPrev = playerHealth.MauHienTai;
                for (int round = 0; round < 3; round++)
                {
                    SetF(e2eGc, "qteTimeLeft", 0.01f);
                    await Task.Delay(140);
                    if (playerHealth.MauHienTai < hpPrev - 0.01f) damageTicks++;
                    hpPrev = playerHealth.MauHienTai;
                }
                Diag("E2E.5 fails=" + damageTicks + " hp=" + playerHealth.MauHienTai.ToString("F1")
                    + "/" + playerHealth.MauToiDa.ToString("F1")
                    + " grappled=" + EnemyGrappleController.PlayerIsGrappled
                    + " presses=" + e2eGc.QtePresses);
                Check("E2E.5 three failed rounds deal three damage ticks and keep the QTE looping",
                    damageTicks == 3 && EnemyGrappleController.PlayerIsGrappled && e2eGc.QtePresses == 0);

                // ---- E2E.6 hold-fire: a live ranged unit with the player in range fires nothing ----
                int shotsBeforeAll = 0;
                foreach (var ra in UnityEngine.Object.FindObjectsByType<EnemyRangedAttack>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (ra != null && ra.GetComponent<EnemyAI>() != null && !ra.GetComponent<EnemyAI>().IsDead)
                        shotsBeforeAll += ra.TotalShotsFired;
                }
                // Hand the second ranged unit back to its own AI and park it 12m from the player on
                // the first direction that actually has clear line of sight: the ambush pocket and
                // real map props (LuuDan / Table / Cube) block every other side, and a blocked
                // unit never acquires a target -> the hold-fire gate would be vacuously "passing".
                SetF(e2eRanged, "lockStateFromInspector", false);
                SetF(e2eRanged, "stateOverrideUntil", 0f);
                NavMeshAgent e2eAgR = e2eRanged.GetComponent<NavMeshAgent>();
                int losMask = ~0;
                losMask &= ~(1 << pl.gameObject.layer);
                int enemyLayerBit = LayerMask.NameToLayer("Enemy");
                if (enemyLayerBit >= 0) losMask &= ~(1 << enemyLayerBit);
                int allyLayerBit = LayerMask.NameToLayer("Ally");
                if (allyLayerBit >= 0) losMask &= ~(1 << allyLayerBit);
                Vector3 rangedSpot = pl.position + new Vector3(0f, 0f, -12f);
                bool foundOpen = false;
                for (int i = 0; i < 16 && !foundOpen; i++)
                {
                    Vector3 dir = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                    Vector3 cand = pl.position + dir * 12f;
                    NavMeshHit candHit;
                    if (!NavMesh.SamplePosition(cand, out candHit, 3f, NavMesh.AllAreas)) continue;
                    Vector3 eye = candHit.position + Vector3.up * 1.6f;
                    if (Physics.Linecast(eye, pl.position + Vector3.up * 0.8f, losMask, QueryTriggerInteraction.Ignore))
                        continue;
                    rangedSpot = candHit.position;
                    foundOpen = true;
                }
                HardPlace(e2eAgR, rangedSpot, 1.5f);
                Face(e2eRanged, pl.position);
                EnemyStealthSensor.DebugReset();
                EnemyNoiseBus.ClearAll();
                // Wait for it to actually acquire the player: without a live target the
                // hold-fire gate is never exercised and the assertion proves nothing.
                float tLock = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - tLock < 1.2f && e2eRanged.Sensor.CurrentTarget == null)
                    await Task.Delay(50);
                bool rangedHasTarget = e2eRanged.Sensor.CurrentTarget == pl;
                int shotsMid = 0;
                foreach (var ra in UnityEngine.Object.FindObjectsByType<EnemyRangedAttack>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (ra != null && ra.GetComponent<EnemyAI>() != null && !ra.GetComponent<EnemyAI>().IsDead)
                        shotsMid += ra.TotalShotsFired;
                }
                await Task.Delay(1000);
                int shotsAfterAll = 0;
                foreach (var ra in UnityEngine.Object.FindObjectsByType<EnemyRangedAttack>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (ra != null && ra.GetComponent<EnemyAI>() != null && !ra.GetComponent<EnemyAI>().IsDead)
                        shotsAfterAll += ra.TotalShotsFired;
                }
                Diag("E2E.6 shots=" + shotsMid + "->" + shotsAfterAll
                    + " openDir=" + foundOpen
                    + " rangedHasTarget=" + rangedHasTarget
                    + " rangedTarget=" + (e2eRanged.Sensor.CurrentTarget != null ? e2eRanged.Sensor.CurrentTarget.name : "null")
                    + " rangedState=" + e2eRanged.CurrentState
                    + " fireAllowed=" + (e2eRanged.RangedAttack != null && e2eRanged.RangedAttack.FireAllowed)
                    + " dist=" + Vector3.Distance(e2eRanged.transform.position, pl.position).ToString("F1"));
                Check("E2E.6 an enemy that has the grappled player locked fires nothing over 1s",
                    rangedHasTarget && shotsAfterAll == shotsMid);
                Isolate(e2eRanged);

                // ---- E2E.7 ally rescue: the squad re-targets the grappler ----
                if (e2eMate != null)
                {
                    Vector3 savedMatePos = e2eMate.transform.position;
                    SetF(e2eMate, "attackEnemy", null);
                    SetF(e2eMate, "attackTarget", null);
                    SetF(e2eMate, "targetLockUntil", 0f);
                    SetF(e2eMate, "nextEnemyScanTime", 0f);
                    SetF(e2eMate, "ambushUnlocked", true);
                    NavMeshAgent mateAg = e2eMate.GetComponent<NavMeshAgent>();
                    HardPlace(mateAg, e2eMelee.transform.position + new Vector3(0f, 0f, 4f), 1.5f);
                    SquadManager.Register(e2eMate);
                    e2eMate.enabled = true;
                    float tMate = Time.realtimeSinceStartup;
                    while (Time.realtimeSinceStartup - tMate < 2f
                        && (e2eMate.AttackEnemy == null || e2eMate.AttackEnemy.transform != e2eMelee.transform))
                        await Task.Delay(50);
                    EnemyAI picked = e2eMate.AttackEnemy;
                    Diag("E2E.7 mate=" + e2eMate.name + " picked=" + (picked != null ? picked.name : "null")
                        + " grappler=" + e2eMelee.name
                        + " t=" + (Time.realtimeSinceStartup - tMate).ToString("F2"));
                    Check("E2E.7 ally prioritises the grappler within one scan interval",
                        picked != null && picked.transform == e2eMelee.transform);
                    // Put the ally back under test control: an armed ally would otherwise shoot
                    // the ambusher while the QTE success path below runs.
                    e2eMate.enabled = false;
                    SquadManager.Unregister(e2eMate);
                    SetF(e2eMate, "attackEnemy", null);
                    SetF(e2eMate, "attackTarget", null);
                    SetF(e2eMate, "targetLockUntil", 0f);
                    SetF(e2eMate, "ambushUnlocked", false);
                    e2eMate.transform.position = savedMatePos;
                    Physics.SyncTransforms();
                }
                else
                {
                    Check("E2E.7 ally prioritises the grappler within one scan interval", false);
                }

                // ---- E2E.5b QTE success: 10 presses release the player, movement restored ----
                float hpBeforeWin = playerHealth.MauHienTai;
                for (int i = 0; i < 10; i++) e2eGc.ForceQtePress();
                // Checked synchronously: EndGrapple restores movement immediately, and a later
                // delay would let the freed melee unit land a real hit and mask the HP reading.
                bool wonGrapple = !EnemyGrappleController.PlayerIsGrappled;
                bool mvRestored = mv.enabled;
                float hpAfterWin = playerHealth.MauHienTai;
                Diag("E2E.5b grappled=" + !wonGrapple + " mv=" + mvRestored
                    + " hp=" + hpBeforeWin.ToString("F1") + "->" + hpAfterWin.ToString("F1"));
                Check("E2E.5b ten E presses end the grapple and restore player movement",
                    wonGrapple && mvRestored && Mathf.Approximately(hpAfterWin, hpBeforeWin));

                // A fresh grapple can still be started afterwards (no permanent lock).
                bool reGrapple = e2eGc.BeginGrapple(pl);
                e2eGc.EndGrapple(false);
                Check("E2E.5c the same ambusher can grapple again after a won QTE [began=" + reGrapple + "]",
                    reGrapple && !EnemyGrappleController.PlayerIsGrappled && mv.enabled);

                SetF(playerHealth, "giapHienTai", savedGiap2);
                SetF(playerHealth, "giapPhongThu", savedGiapDef2);
            }
        }
        else
        {
            Check("E2E setup: stealth/ranged/melee enemies all available",
                e2eStealth != null && e2eRanged != null && e2eMelee != null);
        }
    }
    else
    {
        Check("E2E setup: player HealthSystem + IronStormMovement present", false);
    }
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
        if (farEnemy != null)
        {
            var s = farEnemy.GetComponent<EnemyStealthSensor>();
            if (s != null) s.DebugApplyTier(StealthTier.None);
            if (farLight != null) farLight.enabled = farLightWasEnabled;
        }
        if (testBush != null) UnityEngine.Object.Destroy(testBush);
        EnemyStealthSensor.DebugReset();
        EnemyNoiseBus.ClearAll();

        // Grapple safety net: never leave the live session with the player frozen or E swallowed.
        foreach (var g in UnityEngine.Object.FindObjectsByType<EnemyGrappleController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (g != null && g.IsGrappling) g.EndGrapple(false);
        }
        if (pl != null)
        {
            var mvFix = pl.GetComponentInChildren<IronStormMovement>(true);
            if (mvFix != null) mvFix.enabled = true;
        }
        foreach (var d in UnityEngine.Object.FindObjectsByType<DualModeDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (d != null) d.enabled = true;
        }
        foreach (var t in UnityEngine.Object.FindObjectsByType<EnemySpawnTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t != null) t.enabled = true;
        }

        foreach (var m in savedMates) if (m != null) m.enabled = true;

        // ---- E2E cleanup: state isolation flags, allies, throwaway geometry, player pose ----
        foreach (var kv in e2eWasEnabled)
        {
            if (kv.Key != null) SetF(kv.Key, "lockStateFromInspector", kv.Value);
        }
        foreach (var e in e2eLive)
        {
            if (e == null) continue;
            SetF(e, "stateOverrideUntil", 0f);
            var st = e.GetComponent<EnemyStealthSensor>();
            if (st != null) st.DebugApplyTier(StealthTier.None);
        }
        foreach (var m in e2eUnreg)
        {
            if (m == null) continue;
            SquadManager.Register(m);
            m.enabled = true;
        }
        foreach (var w in e2eWalls) if (w != null) UnityEngine.Object.Destroy(w);
        if (e2eSavedPlayerPosValid && pl != null)
        {
            pl.position = e2eSavedPlayerPos;
            Physics.SyncTransforms();
        }
    }
    catch { }
    Cursor.lockState = savedLock;
    Cursor.visible = savedVis;
    Time.timeScale = savedTimeScale > 0f ? savedTimeScale : 1f;
}
sb.AppendLine("SUMMARY pass=" + pass + " fail=" + fail);
return sb.ToString();
