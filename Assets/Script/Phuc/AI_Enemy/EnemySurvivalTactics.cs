using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum SurvivalActionMode { None, SupportBehindAllies, RetreatToHeal, FrenzyCombat }

[RequireComponent(typeof(NavMeshAgent))]
public class EnemySurvivalTactics : MonoBehaviour
{
    private static readonly Collider[] Colliders = new Collider[24];
    private static readonly HashSet<string> ValidTags = new HashSet<string>();
    private static readonly HashSet<string> InvalidTags = new HashSet<string>();

    [Header("Máu & Hồi Máu")]
    [Range(0.05f, 0.9f)][SerializeField] private float lowHpThreshold = 0.25f;
    [Range(0.1f, 1f)][SerializeField] private float healTargetThreshold = 0.75f;
    [SerializeField] private float healDurationToTarget = 5f;
    [SerializeField] private float retreatMoveSpeed = 4.8f;

    [Header("Đồng Đội & Góc Khuất (TH1 & TH2)")]
    [SerializeField] private int minAlliesCount = 1;
    [SerializeField] private float allySearchRadius = 16f;
    [SerializeField] private float nearCoverMaxDistance = 8f;
    [SerializeField] private float maxMoveTimeToCover = 5f;
    [SerializeField] private float coverSearchRadius = 22f;
    [SerializeField] private float behindAllyDistance = 3.2f;
    [SerializeField] private float behindAllySideOffset = 1.4f;
    [SerializeField] private string[] coverTags = { "Wall", "Bush" };

    [Header("Bất Lực 45 Độ & Cuồng Nộ (TH2 & TH3)")]
    [SerializeField] private Transform tiltVisualTarget;
    [SerializeField] private float helplessTiltAngle = 45f;
    [SerializeField] private float helplessDuration = 1.1f;
    [SerializeField] private string grenadeTag = "Grenade";
    [SerializeField] private float grenadeAlertRadius = 9f;
    [SerializeField] private GameObject hieuUngCuongNo;
    [SerializeField] private float meleeFrenzySpeedMultiplier = 1.45f;
    [SerializeField] private float rangedFrenzyFireCooldownMultiplier = 0.45f;
    [SerializeField] private float rangedFrenzySpreadAngle = 14f;

    [Header("Hiển Thị Vùng Radius (Gizmos)")]
    [SerializeField] private bool showAllOnlyWhenSelected = true;
    [SerializeField] private float debugHeightOffset = 1f;
    [SerializeField] private bool showAllySearchRadius = true;
    [SerializeField] private bool showNearCoverRadius = true;
    [SerializeField] private bool showCoverSearchRadius = true;
    [SerializeField] private bool showGrenadeAlertRadius = true;

    private NavMeshAgent agent;
    private HealthSystem health;
    private NavMeshPath path;

    private bool inLowHp;
    private float healRate;
    private float sideSign;
    private bool hasCover;
    private Vector3 coverPos;
    private float moveElapsed;
    private bool reachedCover;
    private bool skipCoverForSupport;
    private float helplessTimer;
    private Quaternion baseRot;
    private bool hasBaseRot;

    public SurvivalActionMode CurrentMode { get; private set; } = SurvivalActionMode.None;
    public Transform ShieldAlly { get; private set; }
    public Vector3 HealSpot => coverPos;
    public bool HasHealSpot => hasCover;
    public float RetreatSpeed => retreatMoveSpeed;
    public float MeleeFrenzySpeedMultiplier => meleeFrenzySpeedMultiplier;
    public float RangedFrenzyFireCooldownMultiplier => rangedFrenzyFireCooldownMultiplier;
    public float RangedFrenzySpreadAngle => rangedFrenzySpreadAngle;
    public bool IsFrenzyActive => CurrentMode == SurvivalActionMode.FrenzyCombat;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        health = GetComponent<HealthSystem>();
        path = new NavMeshPath();
        sideSign = (GetInstanceID() & 1) == 0 ? 1f : -1f;

        if (tiltVisualTarget == null)
        {
            for (int i = 0; i < transform.childCount; i++)
                if (transform.GetChild(i).GetComponentInChildren<Renderer>() != null) { tiltVisualTarget = transform.GetChild(i); break; }
        }
        if (tiltVisualTarget != null) { baseRot = tiltVisualTarget.localRotation; hasBaseRot = true; }
        SetFrenzy(false);
    }

    private void OnDisable()
    {
        SetFrenzy(false);
        helplessTimer = 0f;
        if (hasBaseRot && tiltVisualTarget != null) tiltVisualTarget.localRotation = baseRot;
    }

    public void NotifyDamagedWhileHealing()
    {
        if (CurrentMode == SurvivalActionMode.RetreatToHeal) helplessTimer = Mathf.Max(helplessTimer, helplessDuration);
    }

    public SurvivalActionMode Evaluate(float dt, Transform target, Vector3 fallbackThreat, LayerMask enemyLayer, float heightOffset, float navSampleRadius)
    {
        UpdateTilt(dt);
        if (health == null || health.DaChet) { ResetAll(); return SurvivalActionMode.None; }

        if (!inLowHp && health.TiLeMau <= lowHpThreshold)
        {
            inLowHp = true;
            healRate = Mathf.Max(1f, health.MauToiDa * healTargetThreshold - health.MauHienTai) / Mathf.Max(0.5f, healDurationToTarget);
            ResetCover();
        }
        else if (inLowHp && health.TiLeMau >= healTargetThreshold) { ResetAll(); return SurvivalActionMode.None; }

        if (!inLowHp) { SetFrenzy(false); return CurrentMode = SurvivalActionMode.None; }

        Vector3 threat = target != null ? target.position : fallbackThreat;
        bool hasAllies = CountAllies(enemyLayer, heightOffset, threat, out Transform frontAlly) >= Mathf.Max(1, minAlliesCount);
        ShieldAlly = frontAlly;

        bool foundCover = TryFindCover(threat, heightOffset, navSampleRadius, out Vector3 bestCover, out float distCover);

        if (hasAllies)
        {
            if (foundCover && distCover <= nearCoverMaxDistance && !skipCoverForSupport)
            {
                if (!hasCover || Vector3.Distance(coverPos, bestCover) > 1.2f) { coverPos = bestCover; hasCover = true; moveElapsed = 0f; reachedCover = false; }
                moveElapsed += dt;
                if (moveElapsed > maxMoveTimeToCover && !reachedCover)
                {
                    skipCoverForSupport = true;
                    hasCover = false;
                    SetFrenzy(false);
                    return CurrentMode = SurvivalActionMode.SupportBehindAllies;
                }
                SetFrenzy(false);
                return CurrentMode = SurvivalActionMode.RetreatToHeal;
            }
            SetFrenzy(false);
            return CurrentMode = SurvivalActionMode.SupportBehindAllies;
        }

        if (foundCover)
        {
            if (!hasCover || Vector3.Distance(coverPos, bestCover) > 1.5f) { coverPos = bestCover; hasCover = true; reachedCover = false; }
            SetFrenzy(false);
            return CurrentMode = SurvivalActionMode.RetreatToHeal;
        }

        hasCover = false;
        reachedCover = false;
        SetFrenzy(true);
        return CurrentMode = SurvivalActionMode.FrenzyCombat;
    }

    public void ForceHealFromFrenzy(Vector3 threat, float heightOffset, float navSampleRadius)
    {
        if (!inLowHp) return;
        if (TryFindCover(threat, heightOffset, navSampleRadius, out Vector3 bestCover, out _))
        {
            coverPos = bestCover; hasCover = true; reachedCover = false;
            SetFrenzy(false);
            CurrentMode = SurvivalActionMode.RetreatToHeal;
        }
    }

    public void StepHeal(float dt, float arriveThreshold)
    {
        if (!hasCover || health == null || health.DaChet) return;
        if (FlatDist(transform.position, coverPos) <= Mathf.Max(0.4f, arriveThreshold * 0.85f)) reachedCover = true;
        if (!reachedCover) return;

        if (HasGrenade()) helplessTimer = Mathf.Max(helplessTimer, helplessDuration);
        if (health.TiLeMau < healTargetThreshold) health.HoiMau(healRate * dt);
    }

    public bool TryGetBehindAllyPoint(Transform ally, Vector3 threat, float navSampleRadius, out Vector3 result)
    {
        result = transform.position;
        if (ally == null || agent == null || !agent.isOnNavMesh) return false;

        Vector3 away = ally.position - threat; away.y = 0f;
        away = away.sqrMagnitude < 0.001f ? -transform.forward : away.normalized;
        Vector3 side = Vector3.Cross(Vector3.up, away).normalized * sideSign;

        Vector3[] pts = { ally.position + away * behindAllyDistance + side * behindAllySideOffset, ally.position + away * behindAllyDistance - side * behindAllySideOffset, ally.position + away * (behindAllyDistance + 1.2f) };
        for (int i = 0; i < pts.Length; i++)
            if (NavMesh.SamplePosition(pts[i], out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas) && agent.CalculatePath(hit.position, path) && path.status == NavMeshPathStatus.PathComplete)
            { result = hit.position; return true; }
        return false;
    }

    private void UpdateTilt(float dt)
    {
        if (!hasBaseRot || tiltVisualTarget == null) return;
        if (helplessTimer > 0f) helplessTimer = Mathf.Max(0f, helplessTimer - dt);
        Quaternion target = helplessTimer > 0f ? baseRot * Quaternion.Euler(0f, 0f, helplessTiltAngle * sideSign) : baseRot;
        tiltVisualTarget.localRotation = Quaternion.Slerp(tiltVisualTarget.localRotation, target, 1f - Mathf.Exp(-14f * dt));
    }

    private void SetFrenzy(bool active) { if (hieuUngCuongNo != null && hieuUngCuongNo.activeSelf != active) hieuUngCuongNo.SetActive(active); }
    private void ResetCover() { hasCover = false; moveElapsed = 0f; reachedCover = false; skipCoverForSupport = false; }
    private void ResetAll() { inLowHp = false; healRate = 0f; CurrentMode = SurvivalActionMode.None; ShieldAlly = null; ResetCover(); SetFrenzy(false); }

    private bool HasGrenade()
    {
        if (string.IsNullOrWhiteSpace(grenadeTag) || grenadeAlertRadius <= 0f) return false;
        int n = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up, grenadeAlertRadius, Colliders, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++)
            for (Transform t = Colliders[i]?.transform; t != null; t = t.parent)
                if (HasTag(t.gameObject, grenadeTag)) return true;
        return false;
    }

    private int CountAllies(LayerMask enemyLayer, float heightOffset, Vector3 threat, out Transform closest)
    {
        closest = null;
        int valid = 0;
        float bestD = float.MaxValue;
        int mask = enemyLayer.value != 0 ? enemyLayer.value : ~0;
        int n = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * heightOffset, allySearchRadius, Colliders, mask, QueryTriggerInteraction.Collide);
        HashSet<Transform> seen = new HashSet<Transform>();

        for (int i = 0; i < n; i++)
        {
            Collider c = Colliders[i];
            if (c == null) continue;
            Transform root = c.transform.root;
            if (root == transform.root || seen.Contains(root)) continue;
            if (c.GetComponentInParent<RangedEnemyAI>() == null && c.GetComponentInParent<MeleeEnemyAI>() == null) continue;
            HealthSystem hp = c.GetComponentInParent<HealthSystem>();
            if (hp != null && hp.DaChet) continue;

            seen.Add(root);
            valid++;
            float d = FlatDist(root.position, threat);
            if (d < bestD) { bestD = d; closest = root; }
        }
        return valid;
    }

    private bool TryFindCover(Vector3 threat, float heightOffset, float navSampleRadius, out Vector3 outPos, out float outDist)
    {
        outPos = transform.position; outDist = float.MaxValue;
        if (agent == null || !agent.isOnNavMesh || coverTags == null || coverTags.Length == 0) return false;

        int n = Physics.OverlapSphereNonAlloc(transform.position, coverSearchRadius, Colliders, ~0, QueryTriggerInteraction.Collide);
        float bestScore = float.MinValue;
        bool found = false;

        for (int i = 0; i < n; i++)
        {
            Collider c = Colliders[i];
            if (c == null || c.transform == transform || c.transform.IsChildOf(transform) || !IsCover(c.gameObject)) continue;

            Bounds b = c.bounds;
            Vector3 center = new Vector3(b.center.x, transform.position.y, b.center.z);
            Vector3 away = center - threat; away.y = 0f;
            if (away.sqrMagnitude < 0.01f) continue;
            away.Normalize();

            Vector3 raw = center + away * (Mathf.Max(b.extents.x, b.extents.z) + agent.radius + 0.75f);
            if (!NavMesh.SamplePosition(raw, out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas)) continue;
            if (!IsBlocked(hit.position, threat, heightOffset)) continue;
            if (!agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete) continue;

            float dSelf = FlatDist(transform.position, hit.position);
            float score = FlatDist(hit.position, threat) - dSelf * 1.1f;
            if (score > bestScore) { bestScore = score; outPos = hit.position; outDist = dSelf; found = true; }
        }
        return found;
    }

    private bool IsBlocked(Vector3 stand, Vector3 threat, float heightOffset)
    {
        Vector3 from = threat + Vector3.up * heightOffset;
        Vector3 to = stand + Vector3.up * heightOffset;
        float dist = Vector3.Distance(from, to);
        if (dist <= 0.1f) return false;

        RaycastHit[] hits = Physics.RaycastAll(from, (to - from) / dist, dist, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < hits.Length; i++)
        {
            GameObject go = hits[i].collider?.gameObject;
            if (go != null && go.transform != transform && !go.transform.IsChildOf(transform) && IsCover(go)) return true;
        }
        return false;
    }

    private bool IsCover(GameObject go)
    {
        for (int i = 0; i < coverTags.Length; i++)
        {
            string tag = coverTags[i];
            if (string.IsNullOrWhiteSpace(tag)) continue;
            for (Transform t = go.transform; t != null; t = t.parent)
                if (HasTag(t.gameObject, tag)) return true;
        }
        return false;
    }

    private void OnDrawGizmos()
    {
        if (!showAllOnlyWhenSelected) DrawSurvivalRadii();
    }

    private void OnDrawGizmosSelected()
    {
        if (showAllOnlyWhenSelected) DrawSurvivalRadii();
    }

    private void DrawSurvivalRadii()
    {
        Vector3 origin = transform.position;
        Vector3 eyeOrigin = origin + Vector3.up * debugHeightOffset;

        if (showAllySearchRadius && allySearchRadius > 0f)
        {
            Gizmos.color = new Color(0.2f, 0.75f, 1f, 0.9f);
            Gizmos.DrawWireSphere(eyeOrigin, allySearchRadius);
        }

        if (showNearCoverRadius && nearCoverMaxDistance > 0f)
        {
            Gizmos.color = new Color(0.15f, 0.95f, 0.75f, 0.9f);
            Gizmos.DrawWireSphere(origin, nearCoverMaxDistance);
        }

        if (showCoverSearchRadius && coverSearchRadius > 0f)
        {
            Gizmos.color = new Color(1f, 0.85f, 0.15f, 0.9f);
            Gizmos.DrawWireSphere(origin, coverSearchRadius);
        }

        if (showGrenadeAlertRadius && grenadeAlertRadius > 0f)
        {
            Gizmos.color = new Color(1f, 0.25f, 0.2f, 0.9f);
            Gizmos.DrawWireSphere(origin + Vector3.up, grenadeAlertRadius);
        }

        if (hasCover)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawSphere(coverPos + Vector3.up * 0.2f, 0.28f);
            Gizmos.DrawLine(origin + Vector3.up * 0.2f, coverPos + Vector3.up * 0.2f);
        }

        if (ShieldAlly != null)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(eyeOrigin, ShieldAlly.position + Vector3.up * debugHeightOffset);
        }
    }

    private static bool HasTag(GameObject go, string tag)
    {
        if (InvalidTags.Contains(tag)) return false;
        if (!ValidTags.Contains(tag)) { try { go.CompareTag(tag); ValidTags.Add(tag); } catch (UnityException) { InvalidTags.Add(tag); return false; } }
        return go.CompareTag(tag);
    }

    private static float FlatDist(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
}