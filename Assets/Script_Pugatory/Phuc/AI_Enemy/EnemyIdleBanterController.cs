using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Code-only idle banter: pairs of idle/standing-still enemies glance at each other in short
/// windows. No Animator required: only the root yaw is rotated and restored. Aborts and snaps back
/// immediately when the player or a threat is close, visible, or a grenade is present.
/// </summary>
[DisallowMultipleComponent]
public class EnemyIdleBanterController : MonoBehaviour
{
    private struct Pair
    {
        public EnemyAI a;
        public EnemyAI b;
        public Quaternion baseA;
        public Quaternion baseB;
        public float nextGlanceTime;
        public float glanceEndTime;
        public bool glancing;
        public float swaySeed;
        public GameObject cueA;
        public GameObject cueB;
    }

    private static readonly string[] BanterLines =
    {
        "Yen lang qua...",
        "Co dong tinh gi khong?",
        "Vung nay rong that.",
        "May nghe thay gi chua?",
        "Di tuan tiep thoi.",
        "Cho lenh thoi.",
        "Co mui gi la khong?",
        "Giu canh nhe."
    };

    /// <summary>Xi suat banter moi chu ky (50/50). Skip se cho chu ky ke tiep, khong co failStreak.</summary>
    public const float DefaultBanterRollChance = 0.5f;

    [SerializeField] private float minPairDistance = 2f;
    [SerializeField] private float maxPairDistance = 4f;
    [Tooltip("(Chu ky banter: thoi gian toi thieu giua 2 lan quay so 50/50)")]
    [SerializeField] private float minCooldown = 8f;
    [Tooltip("(Chu ky banter: thoi gian toi da giua 2 lan quay so 50/50)")]
    [SerializeField] private float maxCooldown = 16f;
    [Tooltip("(Xi suat quay so thanh cong moi chu ky - 0.5 = 50/50)")]
    [Range(0f, 1f)]
    [SerializeField] private float banterRollChance = DefaultBanterRollChance;
    [SerializeField] private float minGlanceDuration = 0.6f;
    [SerializeField] private float maxGlanceDuration = 1.2f;
    [Tooltip("(San toi thieu cua khoang nghi giua 2 chu ky banter - chi la san an toan, chu ky that van la minCooldown..maxCooldown)")]
    [SerializeField] private float minGlanceInterval = 3f;
    [SerializeField] private float maxGlanceInterval = 6f;
    [SerializeField] private float abortRadius = 15f;
    [SerializeField] private float turnSharpness = 10f;

    [Header("Speech Cue (Fix 3 - world-space bubble, code-only, no animation clips)")]
    [Tooltip("Do cao bubble so voi chan nhan vat.")]
    [SerializeField] private float cueHeight = 2.55f;
    [Tooltip("Bien do lac ngang cua bubble (met).")]
    [SerializeField] private float cueSwayAmplitude = 0.06f;
    [SerializeField] private float cueSwaySpeed = 2.6f;
    [Tooltip("Goc nghieng nhe cua than khi glance (do).")]
    [SerializeField] private float bodySwayDegrees = 3.5f;
    [SerializeField] private float bodySwaySpeed = 3.4f;

    private static EnemyIdleBanterController s_instance;

    private readonly List<Pair> pairs = new List<Pair>();
    private readonly Dictionary<EnemyAI, int> pairByEnemy = new Dictionary<EnemyAI, int>();
    private float nextPairScanTime;

    public static EnemyIdleBanterController Instance
    {
        get
        {
            if (s_instance == null && Application.isPlaying)
            {
                EnsureInstance();
            }
            return s_instance;
        }
    }

    public int ActivePairCount => pairs.Count;
    public int GlancingCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < pairs.Count; i++)
            {
                if (pairs[i].glancing) count++;
            }
            return count;
        }
    }

    /// <summary>So bubble hoi thoai dang hien (Fix 3 verification).</summary>
    public int VisibleCueCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < pairs.Count; i++)
            {
                if (pairs[i].cueA != null && pairs[i].cueA.activeInHierarchy) count++;
                if (pairs[i].cueB != null && pairs[i].cueB.activeInHierarchy) count++;
            }
            return count;
        }
    }

    /// <summary>Tong so lan banter da kich hoat (ke ca khi cue bi huy giua chung).</summary>
    public static int TotalBanterTriggers { get; private set; }

    /// <summary>Tong so lan quay so 50/50 da thuc hien (moi chu ky 1 lan).</summary>
    public static int TotalBanterRolls { get; private set; }

    /// <summary>Tong so lan quay so that bai -> bo qua chu ky, cho chu ky ke tiep.</summary>
    public static int TotalBanterSkips { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        s_instance = null;
        TotalBanterTriggers = 0;
        TotalBanterRolls = 0;
        TotalBanterSkips = 0;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureInstance();
    }

    private static void EnsureInstance()
    {
        if (s_instance != null || !Application.isPlaying)
        {
            return;
        }
        EnemyIdleBanterController existing = FindFirstObjectByType<EnemyIdleBanterController>();
        if (existing != null)
        {
            s_instance = existing;
            return;
        }
        GameObject host = new GameObject("EnemyIdleBanterController (Auto)");
        s_instance = host.AddComponent<EnemyIdleBanterController>();
        DontDestroyOnLoad(host);
    }

    private void Awake()
    {
        if (s_instance == null)
        {
            s_instance = this;
        }
    }

    private void OnDestroy()
    {
        for (int i = pairs.Count - 1; i >= 0; i--)
        {
            DestroyCue(pairs[i].cueA);
            DestroyCue(pairs[i].cueB);
        }
        pairs.Clear();
        pairByEnemy.Clear();

        if (s_instance == this)
        {
            s_instance = null;
        }
    }

    private void Update()
    {
        float now = Time.time;
        PruneAndAbortPairs();

        if (now >= nextPairScanTime)
        {
            nextPairScanTime = now + 0.5f;
            ScanForPairs(now);
        }

        TickPairs(now);
    }

    private void PruneAndAbortPairs()
    {
        for (int i = pairs.Count - 1; i >= 0; i--)
        {
            Pair p = pairs[i];
            if (p.a == null || p.b == null || !IsIdleSafe(p.a) || !IsIdleSafe(p.b)
                || FlatDistance(p.a.transform.position, p.b.transform.position) > maxPairDistance + 1f)
            {
                RemovePair(i);
            }
        }
    }

    private void ScanForPairs(float now)
    {
        IReadOnlyList<EnemyAI> all = EnemyAI.AllEnemies;
        for (int i = 0; i < all.Count; i++)
        {
            EnemyAI a = all[i];
            if (a == null || !IsIdleSafe(a) || pairByEnemy.ContainsKey(a))
            {
                continue;
            }
            for (int j = i + 1; j < all.Count; j++)
            {
                EnemyAI b = all[j];
                if (b == null || !IsIdleSafe(b) || pairByEnemy.ContainsKey(b))
                {
                    continue;
                }
                float d = FlatDistance(a.transform.position, b.transform.position);
                if (d < minPairDistance || d > maxPairDistance)
                {
                    continue;
                }
                AddPair(a, b, now);
                break;
            }
        }
    }

    private void AddPair(EnemyAI a, EnemyAI b, float now)
    {
        Pair p = new Pair
        {
            a = a,
            b = b,
            baseA = a.transform.rotation,
            baseB = b.transform.rotation,
            nextGlanceTime = now + NextCycleDelay(),
            glancing = false,
            swaySeed = Random.Range(0f, Mathf.PI * 2f),
            cueA = null,
            cueB = null
        };
        pairByEnemy[a] = pairs.Count;
        pairByEnemy[b] = pairs.Count;
        pairs.Add(p);
    }

    /// <summary>
    /// Do dai mot chu ky banter: minCooldown..maxCooldown (8-16s), voi san an toan
    /// minGlanceInterval..maxGlanceInterval. Trong cau hinh that (8-16s > 3-6s) chu ky
    /// luon do cooldown quyet dinh.
    /// </summary>
    private float NextCycleDelay()
    {
        float cdMin = Mathf.Max(0f, minCooldown);
        float cdMax = Mathf.Max(cdMin, maxCooldown);
        float cycle = Random.Range(cdMin, cdMax);

        float gapMin = Mathf.Max(0f, minGlanceInterval);
        float gapMax = Mathf.Max(gapMin, maxGlanceInterval);
        float floor = Random.Range(gapMin, gapMax);

        return Mathf.Max(cycle, floor);
    }

    private void RemovePair(int index)
    {
        Pair p = pairs[index];
        if (p.a != null)
        {
            p.a.transform.rotation = p.baseA;
            pairByEnemy.Remove(p.a);
        }
        if (p.b != null)
        {
            p.b.transform.rotation = p.baseB;
            pairByEnemy.Remove(p.b);
        }
        DestroyCue(p.cueA);
        DestroyCue(p.cueB);
        pairs.RemoveAt(index);

        // Rebuild index map after removal (list is tiny).
        pairByEnemy.Clear();
        for (int i = 0; i < pairs.Count; i++)
        {
            if (pairs[i].a != null) pairByEnemy[pairs[i].a] = i;
            if (pairs[i].b != null) pairByEnemy[pairs[i].b] = i;
        }
    }

    private void TickPairs(float now)
    {
        float k = 1f - Mathf.Exp(-Mathf.Max(1f, turnSharpness) * Time.deltaTime);
        for (int i = 0; i < pairs.Count; i++)
        {
            Pair p = pairs[i];
            if (p.a == null || p.b == null)
            {
                continue;
            }

            if (!p.glancing)
            {
                // Restore base rotation while waiting.
                p.a.transform.rotation = Quaternion.Slerp(p.a.transform.rotation, p.baseA, k);
                p.b.transform.rotation = Quaternion.Slerp(p.b.transform.rotation, p.baseB, k);

                if (now >= p.nextGlanceTime)
                {
                    // 50/50 roll per cycle. A skip simply waits for the next cycle: no failStreak,
                    // no escalating odds, no cue created.
                    TotalBanterRolls++;
                    if (Random.value >= Mathf.Clamp01(banterRollChance))
                    {
                        TotalBanterSkips++;
                        p.nextGlanceTime = now + NextCycleDelay();
                        pairs[i] = p;
                        continue;
                    }

                    p.glancing = true;
                    p.glanceEndTime = now + Random.Range(minGlanceDuration, Mathf.Max(minGlanceDuration, maxGlanceDuration));
                    TotalBanterTriggers++;
                    EnsureCues(ref p);
                    pairs[i] = p;
                }
                continue;
            }

            if (now >= p.glanceEndTime)
            {
                p.glancing = false;
                p.nextGlanceTime = now + NextCycleDelay();
                DestroyCue(p.cueA);
                DestroyCue(p.cueB);
                p.cueA = null;
                p.cueB = null;
                pairs[i] = p;
                continue;
            }

            // Visible speech cue + subtle sway/glance (code-only, no Animator).
            UpdateCue(ref p, now, true);
            float swayPhase = now * Mathf.Max(0.1f, bodySwaySpeed) + p.swaySeed;
            float swayYaw = Mathf.Sin(swayPhase) * Mathf.Clamp(bodySwayDegrees, 0f, 12f);

            Quaternion lookA = LookYaw(p.a.transform.position, p.b.transform.position, p.baseA);
            Quaternion lookB = LookYaw(p.b.transform.position, p.a.transform.position, p.baseB);
            lookA *= Quaternion.Euler(0f, swayYaw, 0f);
            lookB *= Quaternion.Euler(0f, -swayYaw, 0f);
            p.a.transform.rotation = Quaternion.Slerp(p.a.transform.rotation, lookA, k);
            p.b.transform.rotation = Quaternion.Slerp(p.b.transform.rotation, lookB, k);
            pairs[i] = p;
        }
    }

    // ---------------------------------------------------------------------------------------
    // Fix 3: world-space speech cue (legacy TextMesh + swaying quad bubble, no Animator)
    // ---------------------------------------------------------------------------------------

    private void EnsureCues(ref Pair p)
    {
        if (p.cueA == null)
        {
            p.cueA = CreateCue(p.a, BanterLines[Random.Range(0, BanterLines.Length)]);
        }
        if (p.cueB == null)
        {
            p.cueB = CreateCue(p.b, BanterLines[Random.Range(0, BanterLines.Length)]);
        }
    }

    private GameObject CreateCue(EnemyAI speaker, string line)
    {
        if (speaker == null)
        {
            return null;
        }

        GameObject cue = new GameObject("BanterCue");
        cue.transform.SetParent(speaker.transform, false);
        cue.transform.localPosition = new Vector3(0f, Mathf.Max(1.5f, cueHeight), 0f);
        cue.transform.localRotation = Quaternion.identity;

        TextMesh text = cue.AddComponent<TextMesh>();
        text.text = line;
        text.fontSize = 48;
        text.characterSize = 0.05f;
        text.anchor = TextAnchor.LowerCenter;
        text.alignment = TextAlignment.Center;
        text.color = new Color(0.96f, 0.99f, 1f, 1f);
        Font font = Resources.Load<Font>("Fonts/LiberationSans");
        if (font != null)
        {
            text.font = font;
        }
        MeshRenderer textRenderer = cue.GetComponent<MeshRenderer>();
        if (textRenderer != null)
        {
            textRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            textRenderer.receiveShadows = false;
        }

        // Bubble background: thin quad behind the text so the cue reads at distance.
        GameObject bubble = GameObject.CreatePrimitive(PrimitiveType.Quad);
        bubble.name = "BanterBubble";
        Collider bubbleCollider = bubble.GetComponent<Collider>();
        if (bubbleCollider != null)
        {
            bubbleCollider.enabled = false;
            Destroy(bubbleCollider);
        }
        bubble.transform.SetParent(cue.transform, false);
        bubble.transform.localPosition = new Vector3(0f, 0.14f, 0.01f);
        // Builtin Quad normal is -Z; identity keeps its visible face toward the camera
        // (the cue root is billboarded so its -Z faces Camera.main).
        bubble.transform.localRotation = Quaternion.identity;
        bubble.transform.localScale = new Vector3(2.6f, 0.62f, 1f);
        Renderer bubbleRenderer = bubble.GetComponent<Renderer>();
        if (bubbleRenderer != null)
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null)
            {
                unlit = Shader.Find("Sprites/Default");
            }
            if (unlit != null)
            {
                Material mat = new Material(unlit);
                mat.color = new Color(0.05f, 0.08f, 0.12f, 0.72f);
                bubbleRenderer.sharedMaterial = mat;
            }
            bubbleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            bubbleRenderer.receiveShadows = false;
        }

        return cue;
    }

    private void UpdateCue(ref Pair p, float now, bool visible)
    {
        UpdateOneCue(p.cueA, p.swaySeed, now, visible);
        UpdateOneCue(p.cueB, p.swaySeed + 1.7f, now, visible);
    }

    private void UpdateOneCue(GameObject cue, float seed, float now, bool visible)
    {
        if (cue == null)
        {
            return;
        }
        if (cue.activeSelf != visible)
        {
            cue.SetActive(visible);
        }
        if (!visible)
        {
            return;
        }

        float sway = Mathf.Sin(now * Mathf.Max(0.1f, cueSwaySpeed) + seed) * Mathf.Clamp(cueSwayAmplitude, 0f, 0.3f);
        Vector3 lp = cue.transform.localPosition;
        lp.x = sway;
        lp.y = Mathf.Max(1.5f, cueHeight) + Mathf.Abs(sway) * 0.25f;
        cue.transform.localPosition = lp;

        // Billboard toward the active camera so the text stays readable.
        Camera cam = Camera.main;
        if (cam != null)
        {
            Vector3 toCam = cam.transform.position - cue.transform.position;
            if (toCam.sqrMagnitude > 0.001f)
            {
                cue.transform.rotation = Quaternion.LookRotation(-toCam.normalized, Vector3.up);
            }
        }
    }

    private static void DestroyCue(GameObject cue)
    {
        if (cue == null)
        {
            return;
        }
        cue.SetActive(false);

        // The bubble material is created per cue at runtime, so it must be destroyed with it or
        // every banter cycle leaks one Material.
        Transform bubble = cue.transform.Find("BanterBubble");
        if (bubble != null)
        {
            Renderer r = bubble.GetComponent<Renderer>();
            if (r != null && r.sharedMaterial != null && r.sharedMaterial.name != "Default-Material")
            {
                Destroy(r.sharedMaterial);
            }
        }

        Destroy(cue);
    }

    private static Quaternion LookYaw(Vector3 from, Vector3 to, Quaternion fallback)
    {
        Vector3 dir = to - from;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f)
        {
            return fallback;
        }
        return Quaternion.LookRotation(dir.normalized, Vector3.up);
    }

    private bool IsIdleSafe(EnemyAI ai)
    {
        if (ai == null || !ai.isActiveAndEnabled || ai.IsDead || ai.IsCrippled
            || ai.RescueBusy || ai.RescueTick != null || ai.TacticalTick != null)
        {
            return false;
        }

        EnemyState st = ai.CurrentState;
        if (st != EnemyState.Idle && st != EnemyState.Patrol && st != EnemyState.Return)
        {
            return false;
        }

        EnemyNavMover mover = ai.Mover;
        if (mover != null && mover.Agent != null)
        {
            NavMeshAgent agent = mover.Agent;
            if (!agent.isOnNavMesh || agent.velocity.sqrMagnitude > 0.05f * 0.05f || !agent.isStopped && agent.hasPath && agent.remainingDistance > 0.5f)
            {
                return false;
            }
        }

        EnemyTargetSensor sensor = ai.Sensor;
        if (sensor == null)
        {
            return true;
        }
        if (sensor.CurrentTarget != null || sensor.HasLineOfSight || sensor.HasGrenadeThreat)
        {
            return false;
        }
        if (sensor.DistanceToPlayer <= Mathf.Max(1f, abortRadius))
        {
            return false;
        }
        return true;
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }
}