using UnityEngine;

/// <summary>
/// Inspector-editable tuning for the runtime squad. Loaded from Resources/SquadConfig;
/// falls back to built-in defaults when the asset is missing.
/// </summary>
[CreateAssetMenu(menuName = "Pugatory/Squad Config", fileName = "SquadConfig")]
public class SquadConfig : ScriptableObject
{
    public const string ResourcePath = "SquadConfig";

    [Header("Squad")]
    [Min(1)] public int teammateCount = 4;
    public float spawnRadius = 2.2f;
    public float formationRadius = 2.8f;

    [Header("Teammate Agent")]
    public float allyRadius = 0.35f;
    public float allyHeight = 1.8f;
    public float allySpeed = 4.2f;
    public float allyStoppingDistance = 0.5f;
    public float allyAngularSpeed = 540f;

    [Header("Combat")]
    [Tooltip("Legacy: giu lai cho tuong thich asset. Iron Storm dung meleeSwitchDistance (~2.0m).")]
    public float rangedMeleeThreshold = 8f;
    public float maxRangedRange = 24f;
    public float meleeDamage = 12f;
    public float rangedDamage = 6f;
    public float meleeCooldown = 0.8f;
    public float rangedCooldown = 0.35f;
    public float maxHealth = 100f;
    [Tooltip("Khoang cach (met) de kich hoat warp khan cap khi Player qua xa (tang len de tranh warp non).")]
    public float warpTriggerDistance = 140f;
    [Tooltip("Khoang cach (met) de tai kich hoat warp (hysteresis chong spam sau khi da warp).")]
    public float warpReleaseDistance = 18f;
    [Tooltip("Thoi gian hoi (giay) giua hai lan warp khan cap.")]
    public float warpCooldown = 2f;
    [Tooltip("So lan warp toi da trong mot dot Player o qua xa truoc khi ngung warp.")]
    [Min(1)] public int warpMaxAttempts = 3;
    [Tooltip("Thoi gian im lang buoc chan sau khi warp (giay).")]
    public float warpPostWarpGrace = 1.5f;

    [Header("Input")]
    public float holdThreshold = 0.3f;
    public float gazeRange = 30f;

    [Header("Follow Hysteresis")]
    [Tooltip("Player phai di xa hon nguong nay so voi moc truoc thi dong doi moi bat dau bam theo.")]
    public float followActivationDistance = 1.5f;
    [Tooltip("Khi cach slot khong qua ban kinh nay thi dung han, khong giat theo tung buoc chan nho.")]
    public float followDeadzone = 0.6f;
    [Tooltip("Tre phan ung (giay) sau khi kich hoat bam theo truoc khi cap nhat duong di.")]
    public float followReactionDelay = 0.35f;
    [Tooltip("Chi goi SetDestination lai khi diem dich lech qua nguong nay.")]
    public float destinationRepathThreshold = 0.25f;

    [Header("Formation Spacing & Anti-Shove")]
    [Tooltip("Khoang cach toi thieu giua cac dong doi de tranh chong len nhau.")]
    public float separationRadius = 0.9f;
    [Tooltip("Khoang cach toi thieu giua dong doi va Player.")]
    public float playerSeparationRadius = 2.0f;
    [Tooltip("Bat dau giam toc do khi con cach diem dich trong khoang nay.")]
    public float arrivalBrakeDistance = 2.0f;
    [Tooltip("He so toc do toi thieu khi giam toc vao diem dich (0..1).")]
    [Range(0.05f, 1f)] public float arrivalMinSpeedFactor = 0.35f;
    public bool useObstacleAvoidance = true;

    [Header("Table / Prop Gun Pickup")]
    public float pickupDetectRadius = 12f;
    public float pickupScanInterval = 0.8f;
    [Tooltip("Ban kinh sample NavMesh quanh vi tri khai/web ban dau.")]
    public float pickupNavSampleRadius = 2.5f;
    [Tooltip("Ban kinh sample NavMesh mo rong khi diem ban dau khong nam tren NavMesh.")]
    public float pickupNavSampleExpandedRadius = 5f;
    [Tooltip("Chieu cao toi da tu chan dong doi den khai (ban tren ban/ke cao).")]
    public float pickupReachHeight = 2.0f;
    [Tooltip("Khoang cach ngang toi da de nhat khai.")]
    public float pickupReachRadius = 1.6f;
    public float pickupLineOfSightHeight = 1.0f;
    [Tooltip("Chi nhat khi tay khong; tat de cho phep doi khai (khai cu tu dong rot xuong).")]
    public bool pickupOnlyWhenUnarmed = false;

    [Header("Idle Wander Around Stationary Player")]
    public bool idleWanderEnabled = true;
    [Tooltip("Player dung yen bao lau (giay) thi dong doi bat dau di dao.")]
    public float playerIdleDelay = 2.5f;
    [Tooltip("Nguong dich chuyen (met) de coi la Player dang di chuyen.")]
    public float playerMoveEpsilon = 0.05f;
    public float wanderMinRadius = 2.5f;
    public float wanderMaxRadius = 6f;
    public float wanderIntervalMin = 2.5f;
    public float wanderIntervalMax = 5.5f;
    public float wanderNavSampleRadius = 2f;
    public float wanderLosCheckHeight = 1.2f;
    public bool wanderRequireLos = true;
    [Tooltip("Thoi gian toi da (giay) cho mot diem dao truoc khi bo qua.")]
    public float wanderMoveTimeout = 8f;
    [Tooltip("Ban kinh an toan quanh Player: diem dao va duong di khong duoc cat qua vung nay.")]
    public float wanderAvoidPlayerRadius = 2.0f;

    [Header("Yield / Step-Back When Player Approaches")]
    [Tooltip("Bat/tat dong doi tu dong ne duong khi Player di thang vao.")]
    public bool enablePlayerYield = true;
    [Tooltip("Khoang cach bat dau ne khi Player tien lai gan (met).")]
    public float playerYieldRadius = 1.8f;
    [Tooltip("Khoang cach nha ne (hysteresis) de khong giat qua lai.")]
    public float playerYieldExitRadius = 2.8f;
    [Tooltip("Khoang cach buoc sang ben/ra sau khi ne duong.")]
    public float playerYieldStepDistance = 1.8f;
    [Tooltip("Nguong tich vo huong (0..1): Player phai dang di ve phia dong doi moi kich hoat ne.")]
    [Range(0f, 1f)] public float playerYieldApproachDot = 0.35f;
    [Tooltip("He so toc do khi dang ne duong (>= 1).")]
    public float playerYieldSpeedMultiplier = 1.15f;

    [Header("Catch-Up Sprint")]
    [Tooltip("Bat/tat tang toc bat kip khi Player di qua xa.")]
    public bool catchUpEnabled = true;
    [Tooltip("Khoang cach bat dau tang toc bat kip (met, phai nho hon warpTriggerDistance).")]
    public float catchUpActivationDistance = 8f;
    [Tooltip("Khoang cach nha tang toc (hysteresis, met).")]
    public float catchUpReleaseDistance = 5f;
    [Tooltip("He so toc do toi da khi bat kip (1 = khong boost).")]
    public float catchUpSpeedMultiplier = 1.6f;
    [Tooltip("Thoi gian (giay) de tang/giam toc do bat kip muot ma.")]
    public float catchUpRampTime = 0.6f;

    [Header("Weapon Layer Rule (Default = 0)")]
    [Tooltip("Bat/tat viec ep layer vu khi dong doi ve Default (0) khi cam va khi vut.")]
    public bool enforceDefaultWeaponLayer = true;
    [Tooltip("Layer ap cho vu khi cua dong doi (mac dinh 0 = Default).")]
    [Range(0, 31)] public int squadWeaponLayer = 0;
    [Tooltip("Ap dung layer cho ca cac GameObject con ben trong vu khi.")]
    public bool applyLayerToWeaponChildren = true;

    // -----------------------------------------------------------------
    // IRON STORM — Ambush Gate
    // -----------------------------------------------------------------
    [Header("Iron Storm - Ambush Gate")]
    [Tooltip("Bat/tat Ambush Gate: dong doi khong khai hoa truoc khi co tin hieu mo khoa.")]
    public bool ambushGateEnabled = true;
    [Tooltip("Ban kinh (met) quanh Player de tu dong doanh trai/danh thuc khi phat hien quai.")]
    public float ambushAwarenessRadius = 15f;
    [Tooltip("Thoi gian (giay) tin hieu PlayerAttackSignal con hieu luc sau phat ban/danh.")]
    public float playerAttackSignalWindow = 3f;
    [Tooltip("Khoang cach (met) Player di chuyen ve phia quai thi mo khoa ambush.")]
    public float playerApproachUnlockDistance = 10f;
    [Tooltip("Nguong dot huong toi thieu (0..1) de coi la Player dang tien lai quai.")]
    [Range(0f, 1f)] public float playerApproachDot = 0.5f;
    [Tooltip("Khoang cach (met) quai phai o trong de tinh la 'dang nham vao dong doi' (self-defense unlock).")]
    public float allyThreatUnlockRange = 18f;

    // -----------------------------------------------------------------
    // IRON STORM — Strafe-Shoot
    // -----------------------------------------------------------------
    [Header("Iron Storm - Strafe-Shoot")]
    [Tooltip("Khoang cach (met) chuyen sang can chien: duoi nguong nay dung melee.")]
    public float meleeSwitchDistance = 2.0f;
    [Tooltip("Can duoi cua dai ban xa (met).")]
    public float rangedBandMin = 4f;
    [Tooltip("Can tren cua dai ban xa (met). Neu <= 0 se dung maxRangedRange.")]
    public float rangedBandMax = 14f;
    [Tooltip("Toc do di chuyen ngang (strafe) khi dang ban (m/s).")]
    public float strafeSpeed = 2.4f;
    [Tooltip("Thoi gian (giay) giu mot huong strafe truoc khi doi huong.")]
    public float strafeFlipInterval = 1.6f;
    [Tooltip("Ban kinh (met) quanh vi tri hien tai de tim diem orbit moi.")]
    public float strafeOrbitStep = 3.2f;
    [Tooltip("Do cao (met) tu chan dong doi de raycast kiem tra LOS truoc khi gay damage.")]
    public float attackLosHeight = 1.2f;
    [Tooltip("Do cao (met) tren muc tieu de nham vao khi kiem tra LOS.")]
    public float attackLosTargetHeight = 1.0f;
    [Tooltip("Khoang cach toi da (met) cho mot phat ban xa co LOS.")]
    public float rangedFireRange = 24f;

    // -----------------------------------------------------------------
    // IRON STORM — Obstacle / Lane Detour
    // -----------------------------------------------------------------
    [Header("Iron Storm - Obstacle & Lane Detour")]
    [Tooltip("Bat/tat quet lan duong thay the khi path bi partial/invalid hoac bi ket.")]
    public bool laneDetourEnabled = true;
    [Tooltip("Goc quet lan dau (do) so voi huong toi dich.")]
    public float detourLaneAngleNear = 45f;
    [Tooltip("Goc quet lan sau (do) so voi huong toi dich.")]
    public float detourLaneAngleFar = 70f;
    [Tooltip("Do dai (met) cua moi diem lan duoc sample.")]
    public float detourLaneProbeDistance = 4.5f;
    [Tooltip("Thoi gian (giay) coi la bi ket neu khong di chuyen duoc.")]
    public float detourStallTime = 0.7f;
    [Tooltip("Nguong dich chuyen toi thieu (met) trong detourStallTime de khong bi coi la ket.")]
    public float detourStallMoveEpsilon = 0.12f;
    [Tooltip("Thoi gian (giay) giu lane duong thay te truoc khi quay lai path chinh.")]
    public float detourLaneHoldTime = 1.8f;
    [Tooltip("Luc day (impulse) ap len vat the nho khi dong doi va cham.")]
    public float propPushImpulse = 0.6f;
    [Tooltip("Khoi luong toi da (kg) cua vat the duoc phep day.")]
    public float propPushMaxMass = 25f;
    [Tooltip("Ban kinh (met) quet vat the nho phia truoc mat dong doi.")]
    public float propPushRadius = 0.85f;
    [Tooltip("Thoi gian hoi (giay) giua hai lan day cung mot vat the.")]
    public float propPushCooldown = 0.6f;

    // -----------------------------------------------------------------
    // IRON STORM — Tactical Mobility
    // -----------------------------------------------------------------
    [Header("Iron Storm - Tactical Mobility")]
    [Tooltip("Gia toc NavMeshAgent (m/s^2) de tao quan tinh nang.")]
    public float agentAcceleration = 26f;
    [Tooltip("Quang duong ham (met) cua NavMeshAgent.")]
    public float agentBrakingDistance = 1.6f;
    [Tooltip("Bat/tat blitz sprint khi dong doi can tiep can muc tieu o xa.")]
    public bool blitzSprintEnabled = true;
    [Tooltip("Khoang cach (met) toi muc tieu de kich hoat blitz sprint.")]
    public float blitzSprintDistance = 12f;
    [Tooltip("He so toc do blitz sprint.")]
    public float blitzSprintMultiplier = 1.75f;
    [Tooltip("Thoi gian (giay) ramp toc do blitz.")]
    public float blitzSprintRampTime = 0.35f;
    [Tooltip("Bat/tat state machine nhay tu mep (ledge drop).")]
    public bool ledgeDropEnabled = true;
    [Tooltip("Do cao toi thieu (met) de coi la mot mep co the nhay xuong.")]
    public float ledgeDropMinHeight = 1.2f;
    [Tooltip("Do cao toi da (met) cho phep nhay xuong (tranh nhay vao vuc).")]
    public float ledgeDropMaxHeight = 6.0f;
    [Tooltip("Khoang cach (met) phia truoc de do mep.")]
    public float ledgeDropProbeDistance = 1.4f;
    [Tooltip("Ban kinh (met) kiem tra vung trong truoc khi nhay (clearance).")]
    public float ledgeDropClearanceRadius = 0.6f;
    [Tooltip("Thoi gian hoi (giay) giua hai lan nhay mep.")]
    public float ledgeDropCooldown = 2.5f;
    [Tooltip("Thoi gian toi da (giay) cho mot cu nhay mep truoc khi huy.")]
    public float ledgeDropTimeout = 1.2f;

    // -----------------------------------------------------------------
    // IRON STORM — Traversal (Jump Up / Gap Jump / Fallback Warp)
    // -----------------------------------------------------------------
    [Header("Iron Storm - Traversal & Fallback Warp")]
    [Tooltip("Bat/tat nhay len bề cao (step-up / vault).")]
    public bool jumpUpEnabled = true;
    [Tooltip("Chieu cao toi da (met) cua bề co the nhay len.")]
    public float jumpUpMaxHeight = 1.4f;
    [Tooltip("Khoang cach (met) dot vao bề cao de kiem tra.")]
    public float jumpUpProbeDistance = 1.6f;
    [Tooltip("Bat/tat nhay cach (gap jump) qua khoang cach giua hai bề NavMesh.")]
    public bool jumpGapEnabled = true;
    [Tooltip("Khoang cach toi da (met) cua khoang duoc phep nhay qua.")]
    public float jumpGapMaxDistance = 4.5f;
    [Tooltip("Khoang cach (met) kiem tra mat bang o cuoi khoang.")]
    public float jumpGapProbeDistance = 1.5f;
    [Tooltip("Bat/tat warp khan cap khi tat ca duong di, detour va traversal het giai phap.")]
    public bool fallbackWarpEnabled = true;
    [Tooltip("So lan thu warp khan cap boi sang vung Player.")]
    public int fallbackWarpMaxAttempts = 3;
    [Tooltip("Thoi gian hoi (giay) giua hai lan warp khan cap.")]
    public float fallbackWarpCooldown = 3.0f;
    [Tooltip("Ban kinh (met) quanh Player de sample NavMesh khi warp khan cap.")]
    public float fallbackWarpRadius = 8f;
    [Tooltip("Thoi gian (giay) bi ket tren path hong (sau detour + traversal) moi duoc fallback warp.")]
    public float fallbackWarpExhaustionTime = 2.5f;
    [Tooltip("Khoang cach toi thieu (met) toi Player de fallback warp khong bi thanh warp non ve Player.")]
    public float fallbackWarpMinPlayerDistance = 22f;
    [Tooltip("So lan fallback warp toi da trong mot dot xa Player truoc khi ngung.")]
    [Min(1)] public int fallbackWarpAttemptLimit = 3;

    // -----------------------------------------------------------------
    // IRON STORM — Footsteps Audio
    // -----------------------------------------------------------------
    [Header("Iron Storm - Footsteps Audio")]
    [Tooltip("Clip buoc chan dong doi. De trong = im lang (khong loi).")]
    public AudioClip footstepClip;
    [Tooltip("Clip khi tiep dat sau nhay/ro mep. De trong se dung footstepClip.")]
    public AudioClip landingClip;
    [Range(0f, 1f)] public float footstepVolume = 0.45f;
    [Range(0f, 1f)] public float landingVolume = 0.65f;
    [Tooltip("Quang duong (met) giua hai tieng buoc chan.")]
    public float footstepStepDistance = 1.8f;
    [Tooltip("Do lech pitch (0..0.5) cho moi tieng buoc.")]
    [Range(0f, 0.5f)] public float footstepPitchRandomness = 0.08f;
    [Tooltip("Toc do toi thieu (m/s) de phat tieng buoc; thap hon = im lang.")]
    public float footstepMinSpeed = 0.6f;

    // -----------------------------------------------------------------
    // IRON STORM — Decisive Pathing & Combat Commitment
    // -----------------------------------------------------------------
    [Header("Iron Storm - Combat Commitment")]
    [Tooltip("Cua so cam ket toi thieu (giay): khoa muc tieu/neo combat, khong doi muc tieu truoc khi het cua so.")]
    public float combatCommitDuration = 2.0f;
    [Tooltip("Khoang thoi gian toi thieu (giay) giua hai lan SetDestination trong combat (chong repath moi frame).")]
    public float combatRepathInterval = 0.35f;
    [Tooltip("Nguong lech diem dich (met) de combat moi cap nhat duong di.")]
    public float combatRepathThreshold = 0.6f;
    [Tooltip("Khoang cach (met) melee lunge: dong doi lao toi sat nguong nay roi danh.")]
    public float meleeLungeDistance = 2.0f;
    [Tooltip("Khoang cach (met) bat dau lao vao melee (meleeSwitchDistance + meleeLungeBand).")]
    public float meleeLungeBand = 1.6f;
    [Tooltip("Toc do (m/s) khi lao vao melee.")]
    public float meleeLungeSpeed = 6.5f;
    [Tooltip("So phat ban trong mot loat (burst).")]
    [Min(1)] public int combatBurstSize = 3;
    [Tooltip("Thoi gian nghi (giay) giua hai loat ban.")]
    public float combatBurstPause = 0.45f;

    // -----------------------------------------------------------------
    // IRON STORM — Combat Detachment & Post-Clear Return
    // -----------------------------------------------------------------
    [Header("Iron Storm - Combat Detach")]
    [Tooltip("Bat/tat: khi da unlock + engaged, dong doi tach khoi follow/formation de tu san quai.")]
    public bool combatDetachEnabled = true;
    [Tooltip("Ban kinh (met) quanh dong doi de tim va truy quai khi da engaged.")]
    public float combatEngagementRadius = 38f;
    [Tooltip("Thoi gian (giay) khong con muc tieu hop le truoc khi quay lai doi hinh Player.")]
    public float combatClearTimeout = 1.5f;

    // -----------------------------------------------------------------
    // IRON STORM — Ally Bullet Prefab Wiring
    // -----------------------------------------------------------------
    [Header("Iron Storm - Ally Bullet")]
    [Tooltip("Prefab dan that cho dong doi (mac dinh: Prefab/Phuc/Weapon/Dan_player).")]
    public GameObject allyBulletPrefab;
    [Tooltip("Sat thuong moi vien dan cua dong doi (<= 0 se dung damage cua prefab).")]
    public float allyBulletDamage = 10f;
    [Tooltip("Do cao (met) tu chan dong doi den diem xuat phat dan.")]
    public float allyBulletFireHeight = 1.15f;
    [Tooltip("Bat/tat guard friendly-fire/self-hit: dan dong doi khong bao gio cham Player hay dong doi khac.")]
    public bool allyBulletOwnerGuard = true;

    // -----------------------------------------------------------------
    // IRON STORM — Polish: High-Threshold Warp & Combat Avoidance
    // -----------------------------------------------------------------
    [Header("Iron Storm - Polish Warp & Avoidance")]
    [Tooltip("Ban kinh ne nhau giua cac dong doi trong combat (tranh chong len nhau).")]
    public float combatAllyAvoidRadius = 1.2f;
    [Tooltip("Luc day ne nhau giua cac dong doi trong combat.")]
    public float combatAllyAvoidWeight = 2.5f;
    [Tooltip("Ban kinh ne ke dich (tranh stack vao trong model cua dich khi can chien).")]
    public float combatEnemyAvoidRadius = 1.6f;
    [Tooltip("Luc day ne ke dich khi tiep can.")]
    public float combatEnemyAvoidWeight = 2.0f;
    [Tooltip("He so lam muot chuyen dong combat (smoothing).")]
    public float combatManeuverSmoothing = 8f;

    // -----------------------------------------------------------------
    // PHASE 2 — Flow Motor (prototype, 1-NPC). APPEND-ONLY: old fields above are untouched so
    // an existing SquadConfig.asset keeps loading with its serialized values.
    // -----------------------------------------------------------------
    [Header("Flow Motor (Phase 2 Prototype)")]
    [Tooltip("Bat/tat SquadFlowMotor. Mac dinh TAT = hanh vi Phase 1 (NavMeshAgent) giu nguyen.")]
    public bool useFlowMotor = true;
    [Tooltip("Bat/tat AirFlow step-up / climb len be cao.")]
    public bool flowStepUpEnabled = true;
    [Tooltip("Chieu cao toi da (met) cua be co the step-up.")]
    public float flowStepUpMaxHeight = 1.6f;
    [Tooltip("Khoang cach (met) do phia truoc khi tim be cao.")]
    public float flowStepUpProbeDistance = 1.6f;
    [Tooltip("Bat/tat AirFlow vault vat can thap.")]
    public bool flowVaultEnabled = true;
    [Tooltip("Bat/tat AirFlow nhay qua khoang trong NavMesh.")]
    public bool flowGapJumpEnabled = true;
    [Tooltip("Khoang cach toi da (met) cua khoang trong duoc nhay qua.")]
    public float flowGapJumpMaxDistance = 5.5f;
    [Tooltip("Bat/tat jumppack (so lieu lay tu SpaceMarineJumpPack).")]
    public bool flowJumpPackEnabled = true;
    [Tooltip("Thoi gian hoi (giay) giua hai lan nhay/jumppack.")]
    public float flowJumpPackCooldown = 1.5f;
    [Tooltip("Van toc bat len ban dau (m/s) — SpaceMarineJumpPack.launchUpSpeed.")]
    public float flowJumpPackLaunchUpSpeed = 14f;
    [Tooltip("Van toc bat len khi da o tren khong (m/s) — SpaceMarineJumpPack.midAirBoostUpSpeed.")]
    public float flowJumpPackMidAirBoostUpSpeed = 11f;
    [Tooltip("Trong luc khi dung jumppack (m/s^2) — SpaceMarineJumpPack.airGravity.")]
    public float flowJumpPackAirGravity = -20f;
    [Tooltip("Toc do ngang khi o tren khong (m/s) — SpaceMarineJumpPack.airMoveSpeed.")]
    public float flowJumpPackAirMoveSpeed = 8.5f;
    [Tooltip("Toc do ngang khi boost (m/s) — SpaceMarineJumpPack.boostMoveSpeed.")]
    public float flowJumpPackBoostMoveSpeed = 16f;
    [Tooltip("Nang luong toi da cua jumppack — SpaceMarineJumpPack.maxEnergy.")]
    public float flowJumpPackMaxEnergy = 100f;
    [Tooltip("Nang luong tieu hao moi lan dung — SpaceMarineJumpPack.baseDrainRate.")]
    public float flowJumpPackBaseDrainRate = 12f;
    [Tooltip("Nang luong hoi lai moi giay — SpaceMarineJumpPack.energyRegenRate.")]
    public float flowJumpPackEnergyRegenRate = 16f;
    [Tooltip("Tre truoc khi hoi nang luong (giay) — SpaceMarineJumpPack.regenDelay.")]
    public float flowJumpPackRegenDelay = 1f;
    [Tooltip("Bat/tat zipline (ZipLineTrack chi doc, cache rieng).")]
    public bool flowZipEnabled = true;
    [Tooltip("Ban kinh (met) quanh diem neo dau de bat zipline.")]
    public float flowZipEntryRadius = 10f;
    [Tooltip("Do cao treo duoi day cap khi truot (met).")]
    public float flowZipMountHeight = 1.5f;
    [Tooltip("Toc do bat dau khi truot (m/s).")]
    public float flowZipSpeedStart = 8f;
    [Tooltip("Toc do toi da khi truot (m/s).")]
    public float flowZipSpeedMax = 16f;
    [Tooltip("Gia toc khi truot (m/s^2).")]
    public float flowZipAcceleration = 6f;
    [Tooltip("Ban kinh (met) sample NavMesh khi xuong zipline.")]
    public float flowZipExitSampleRadius = 6f;
    [Tooltip("Thoi gian toi da (giay) cho mot lan o tren khong truoc khi ep tiep dat.")]
    public float flowAirTimeout = 3f;
    [Tooltip("Quang duong (met) giua hai tieng buoc chan khi Flow Motor chay.")]
    public float flowFootstepStepDistance = 1.8f;
    [Tooltip("Toc do toi thieu (m/s) de phat tieng buoc khi Flow Motor chay.")]
    public float flowFootstepMinSpeed = 0.6f;
    [Tooltip("Thoi gian toi da (giay) ma mot route Flow Motor duoc mien far-warp. Co bien: route stall qua han nay thi far-warp lai duoc phep (tranh route chet lam mat catch-up).")]
    public float flowRouteWarpGrace = 8f;

    [Header("Bubble Unification (Phase 1)")]
    [Tooltip("Bat/tat: gioi han ban kinh bubble Player theo formationRadius de khong de formationRadius.")]
    public bool unifyPlayerBubble = true;
    [Tooltip("He so: bubble Player toi da = formationRadius - allyRadius (m).")]
    public float playerBubbleMaxFraction = 1f;

    [Header("Yield Gate (Phase 1 - removed hardcoded double write)")]
    [Tooltip("Bat/tat: dong doi dang combat thi khong bi keo ra khoi tran chi vi Player di ngang qua.")]
    public bool yieldCombatSuppress = true;
    [Tooltip("Khoang cach (met) chan duong khi dang combat (imminent block).")]
    public float yieldBlockDistance = 1.2f;
    [Tooltip("Ban kinh (met) tiep xuc moi kich hoat yield khi dang combat.")]
    public float yieldContactRadius = 0.75f;

    [Header("Flow Motor Audio (null-safe: de trong = im lang)")]
    [Tooltip("Clip jumppack. De trong = im lang (KHONG muon footstepClip).")]
    public AudioClip flowJumpPackClip;
    [Range(0f, 1f)] public float flowJumpPackVolume = 0.7f;
    [Tooltip("Clip zipline. De trong = im lang (KHONG muon footstepClip).")]
    public AudioClip flowZipClip;
    [Range(0f, 1f)] public float flowZipVolume = 0.6f;

    // -----------------------------------------------------------------
    // PHASE 3 — Squad AI / Wheel Chat / Ping / Traversal. APPEND-ONLY: every field above keeps
    // its name and default so an existing SquadConfig.asset still loads unchanged.
    // -----------------------------------------------------------------
    [Header("Phase 3 - Double-X Ping")]
    [Tooltip("Cua so (giay) nhan dien bam X 2 lan lien tiep de chi dinh diem.")]
    public float doubleTapXWindow = 0.3f;
    [Tooltip("Tam xa (met) cua Raycast chi dinh diem.")]
    public float pingMaxDistance = 85f;
    [Tooltip("Thoi gian song (giay) cua marker diem chi dinh. Het han = xoa diem.")]
    public float pingMarkerLifetime = 30f;
    [Tooltip("Clip bao loi khi Raycast khong trung be mat hop le. De trong = im lang (KHONG muon footstepClip).")]
    public AudioClip pingErrorClip;
    [Range(0f, 1f)] public float pingErrorVolume = 0.5f;
    [Tooltip("Ban kinh (met) sample NavMesh quanh diem Raycast trung.")]
    public float pingNavSampleRadius = 2f;

    [Header("Phase 3 - Scatter Hunt & Formation Orders")]
    [Tooltip("Ban kinh toi da (met) NPC tu tach goc flank khoi dong doi khi chien dau phan tan.")]
    public float scatterFlankRadius = 12f;
    [Tooltip("Khoang cach (met) tu tam neo toi 4 goc doi hinh thu hinh vuong.")]
    public float squareDefenseRadius = 2.6f;
    [Tooltip("Khoang cach (met) tuyen phong thu truoc mat Player.")]
    public float frontlineDefenseDistance = 4f;
    [Tooltip("Khoang cach ngang (met) giua cac NPC tren tuyen phong thu truoc mat.")]
    public float frontlineSpacing = 1.8f;
    [Tooltip("Leash giao tranh (met) khi dang giu lenh doi hinh/phong thu.")]
    public float combatEngagementRadiusOrdered = 55f;

    [Header("Phase 3 - Zip Stagger & Exit Fan")]
    [Tooltip("Do tre (giay) giua cac NPC khi vao cung mot duong day.")]
    public float flowZipEntryStaggerDelay = 0.45f;
    [Tooltip("Ban kinh (met) fan cac diem thoat day quanh EndPoint de capsule khong chong len nhau.")]
    public float flowZipExitOffsetRadius = 1f;

    // -----------------------------------------------------------------
    // PHASE 4 — Path-First Traversal, Squad Path Preview, Offline Speech, Overhead HUD.
    // APPEND-ONLY: every field above keeps its name and default.
    // -----------------------------------------------------------------
    [Header("Phase 4 - Path-First Traversal")]
    [Tooltip("Bat/tat: di bo / detour / zip duoc uu tien truoc khi dung Jump / JumpPack / LedgeDrop.")]
    public bool flowPathFirstEnabled = true;
    [Tooltip("Thoi gian ket (giay) tren NavMesh hong truoc khi cho phep nhay / roi mep.")]
    public float flowPathFirstStallTimeout = 1.2f;
    [Tooltip("Thoi gian giu lane detour (giay) truoc khi thu lai hoac cho phep nhay.")]
    public float flowPathFirstDetourHold = 1.5f;
    [Tooltip("Khoang cach (met) do lane detour phia truoc.")]
    public float flowPathFirstDetourProbe = 4.5f;
    [Tooltip("Khoang thoi gian toi thieu (giay) giua hai lan quet lane detour.")]
    public float flowPathFirstDetourScanInterval = 0.35f;

    [Header("Phase 4 - All-Squad Path Preview")]
    [Tooltip("Bat/tat: ve duong di NavMesh cho ca 4 dong doi (moi nguoi mot mau).")]
    public bool squadPathPreviewEnabled = true;
    [Tooltip("Do rong (pixel) cua duong preview.")]
    public float squadPathPreviewWidth = 0.12f;

    [Header("Phase 4 - Offline Speech Agent")]
    [Tooltip("Bat/tat: bong thoai tren dau NPC (sinh cau procedural, khong dung kho cau cung).")]
    public bool squadSpeechEnabled = true;
    [Tooltip("Khoang cach (giay) toi thieu giua hai cau thoai cua cung mot NPC.")]
    public float squadSpeechMinInterval = 4f;
    [Tooltip("Thoi gian hien bong thoai (giay).")]
    public float squadSpeechBubbleLifetime = 4.5f;

    [Header("Phase 4 - Overhead Squad HUD")]
    [Tooltip("Bat/tat: thanh mau + so HP + ten + so thu tu tren dau tung NPC.")]
    public bool squadOverheadHudEnabled = true;
    [Tooltip("Khoang cach toi da (met) de hien HUD tren dau NPC.")]
    public float squadOverheadHudMaxDistance = 60f;

    // -----------------------------------------------------------------
    // PHASE 5 — Head/Gaze, Rescue Player, Scatter Combat latch, Smarter Targeting.
    // APPEND-ONLY: every field above keeps its name and default.
    // -----------------------------------------------------------------
    [Header("Phase 5 - NPC Head & Gaze")]
    [Tooltip("Toc do quay dau (do/giay) khi bam muc tieu.")]
    public float headTurnSpeedDeg = 420f;
    [Tooltip("Gioi han goc quay ngang cua dau (do).")]
    public float headYawLimitDeg = 75f;
    [Tooltip("Gioi han goc quay doc cua dau (do).")]
    public float headPitchLimitDeg = 32f;
    [Tooltip("Khoang cach toi da (met) de dau quay ve phia Player khi khong co muc tieu.")]
    public float headPlayerGazeRange = 30f;

    [Header("Phase 5 - Rescue Player (Goi giup do)")]
    [Tooltip("Ban kinh (met) tinh la da toi Player de ket thuc lenh goi giup do.")]
    public float rescueArriveRadius = 2.4f;
    [Tooltip("Thoi gian toi da (giay) cua lenh goi giup do truoc khi tu huy.")]
    public float rescueTimeout = 8f;
    [Tooltip("Ban kinh (met) cua vong tieu doi quanh Player khi chay ve giai cuu.")]
    public float rescueSlotRadius = 1.6f;
    [Tooltip("He so toc do khi dang chay ve giai cuu Player.")]
    public float rescueSpeedMultiplier = 1.4f;

    [Header("Phase 5 - Scatter Combat latch (Phan tan chien dau)")]
    [Tooltip("Ban kinh (met) phan tan toi da quanh muc tieu khi BAT phan tan chien dau.")]
    public float scatterCombatRadius = 7f;
    [Tooltip("Ban kinh (met) giu do quanh muc tieu khi TAT phan tan chien dau (doan ket).")]
    public float scatterCombatCohesiveRadius = 2.2f;
    [Tooltip("Thoi gian (giay) giu diem neo phan tan truoc khi tinh lai.")]
    public float scatterCombatStickyDuration = 2.5f;

    [Header("Phase 5 - Smarter Squad Targeting")]
    [Tooltip("Diem cong uu tien (met) khi duong ban ro rang (LOS).")]
    public float targetLosBonus = 6f;
    [Tooltip("Diem cong uu tien (met) khi dich dang de y Player/dong doi.")]
    public float targetThreatBonus = 8f;
    [Tooltip("Phat (met) moi dong doi khac da nham cung mot dich (chong don hoa luc).")]
    public float targetClaimPenalty = 9f;

    // Phase 6 — prefab dau NPC (tuy chon). Null = dung dau procedural cu.
    public GameObject allyHeadPrefab;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache()
    {
        s_default = null;
    }

    private static SquadConfig s_default;

    public static SquadConfig Active
    {
        get
        {
            SquadConfig loaded = Resources.Load<SquadConfig>(ResourcePath);
            if (loaded != null) return loaded;
            if (s_default == null) s_default = CreateInstance<SquadConfig>();
            return s_default;
        }
    }
}