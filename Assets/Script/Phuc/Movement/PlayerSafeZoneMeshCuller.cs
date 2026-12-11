using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class PlayerSafeZoneMeshCuller : MonoBehaviour
{
    [Header("Camera & Player")]
    [SerializeField] private Camera targetCamera;
    [SerializeField] private Transform playerTransform;

    [Header("Vùng Tròn An Toàn Quanh Player (3D)")]
    [SerializeField] private float safeRadius3D = 9f;

    [Header("Vùng Quét Hình Cánh Quạt (Từ Camera)")]
    [SerializeField] private float fanRadius = 35f;
    [Range(10f, 360f)]
    [SerializeField] private float fanHorizontalAngle = 100f;
    [Range(10f, 180f)]
    [SerializeField] private float fanVerticalAngle = 75f;

    [Header("Gizmos Cánh Quạt & Vùng An Toàn")]
    [SerializeField] private bool showSafeZoneGizmo = true;
    [SerializeField] private bool showCameraFanGizmo = true;
    [SerializeField] private bool showFanGizmoAlways = true;

    [Header("Quét & Lưu Mesh Từ Từ (Gần Player Trước)")]
    [SerializeField] private int scanBatchSize = 128;
    [SerializeField] private float scanStepDelay = 0.02f;
    [SerializeField] private bool includeInactiveObjects = false;
    [SerializeField] private bool rescanPeriodically = true;
    [SerializeField] private float rescanInterval = 3.0f;

    [Header("Cập Nhật Ẩn / Hiện")]
    [SerializeField] private float visibilityCheckInterval = 0.05f;
    [SerializeField] private int visibilityBatchSize = 256;

    private static Transform s_cachedPlayer;

    private readonly List<Renderer> trackedRenderers = new List<Renderer>(512);
    private readonly HashSet<int> trackedInstanceIds = new HashSet<int>();

    private Coroutine gradualScanRoutine;
    private float nextVisibilityTime;
    private int visibilityCursor;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticCache()
    {
        s_cachedPlayer = null;
    }

    private void Awake()
    {
        ResolvePlayerAndCamera();
    }

    private void OnEnable()
    {
        ResolvePlayerAndCamera();
        nextVisibilityTime = 0f;
        visibilityCursor = 0;

        if (gradualScanRoutine == null)
        {
            gradualScanRoutine = StartCoroutine(GradualScanNearPlayerFirstRoutine());
        }
    }

    private void OnDisable()
    {
        if (gradualScanRoutine != null)
        {
            StopCoroutine(gradualScanRoutine);
            gradualScanRoutine = null;
        }
    }

    private void Update()
    {
        if (Time.time < nextVisibilityTime)
        {
            return;
        }
        nextVisibilityTime = Time.time + Mathf.Max(0.01f, visibilityCheckInterval);

        ResolvePlayerAndCamera();
        if (targetCamera == null || trackedRenderers.Count == 0)
        {
            return;
        }

        bool hasPlayer = playerTransform != null;
        Vector3 playerPos = hasPlayer ? playerTransform.position : Vector3.zero;
        float safeRadiusSqr = Mathf.Max(0f, safeRadius3D) * Mathf.Max(0f, safeRadius3D);
        float clampedFanRadius = Mathf.Max(0.1f, fanRadius);
        float fanRadiusSqr = clampedFanRadius * clampedFanRadius;
        float halfHoriz = Mathf.Clamp(fanHorizontalAngle, 10f, 360f) * 0.5f;
        float halfVert = Mathf.Clamp(fanVerticalAngle, 10f, 180f) * 0.5f;

        Transform camTf = targetCamera.transform;
        Vector3 camOrigin = camTf.position;
        Vector3 camForward = camTf.forward;
        Vector3 camRight = camTf.right;
        Vector3 camUp = camTf.up;

        int total = trackedRenderers.Count;
        int countToCheck = visibilityBatchSize > 0 ? Mathf.Min(visibilityBatchSize, total) : total;

        for (int i = 0; i < countToCheck; i++)
        {
            if (visibilityCursor >= total)
            {
                visibilityCursor = 0;
            }

            Renderer rend = trackedRenderers[visibilityCursor];
            visibilityCursor++;

            if (rend == null)
            {
                continue;
            }

            bool shouldShow = EvaluateVisibility(
                rend,
                hasPlayer,
                playerPos,
                safeRadiusSqr,
                camOrigin,
                camForward,
                camRight,
                camUp,
                fanRadiusSqr,
                halfHoriz,
                halfVert
            );

            if (rend.enabled != shouldShow)
            {
                rend.enabled = shouldShow;
            }
        }
    }

    [ContextMenu("Scan Now Near Player First")]
    public void TriggerImmediateGradualScan()
    {
        if (gradualScanRoutine != null)
        {
            StopCoroutine(gradualScanRoutine);
            gradualScanRoutine = null;
        }
        gradualScanRoutine = StartCoroutine(GradualScanNearPlayerFirstRoutine());
    }

    private IEnumerator GradualScanNearPlayerFirstRoutine()
    {
        WaitForSeconds waitStep = scanStepDelay > 0f ? new WaitForSeconds(scanStepDelay) : null;

        while (isActiveAndEnabled)
        {
            ResolvePlayerAndCamera();

            FindObjectsInactive inactiveFlag = includeInactiveObjects
                ? FindObjectsInactive.Include
                : FindObjectsInactive.Exclude;

            Renderer[] foundRenderers = UnityEngine.Object.FindObjectsByType<Renderer>(inactiveFlag, FindObjectsSortMode.None);

            if (foundRenderers != null && foundRenderers.Length > 0)
            {
                Vector3 anchorPos = playerTransform != null
                    ? playerTransform.position
                    : (targetCamera != null ? targetCamera.transform.position : transform.position);

                List<Renderer> candidates = new List<Renderer>(foundRenderers.Length);
                for (int i = 0; i < foundRenderers.Length; i++)
                {
                    Renderer r = foundRenderers[i];
                    if (IsValidMeshRenderer(r))
                    {
                        candidates.Add(r);
                    }
                }

                candidates.Sort((a, b) =>
                {
                    float distA = (a.bounds.center - anchorPos).sqrMagnitude;
                    float distB = (b.bounds.center - anchorPos).sqrMagnitude;
                    return distA.CompareTo(distB);
                });

                int batch = Mathf.Max(16, scanBatchSize);
                int processedInBatch = 0;

                for (int i = 0; i < candidates.Count; i++)
                {
                    Renderer r = candidates[i];
                    if (r == null)
                    {
                        continue;
                    }

                    int id = r.GetInstanceID();
                    if (!trackedInstanceIds.Contains(id))
                    {
                        trackedInstanceIds.Add(id);
                        trackedRenderers.Add(r);
                    }

                    processedInBatch++;
                    if (processedInBatch >= batch)
                    {
                        processedInBatch = 0;
                        if (waitStep != null)
                        {
                            yield return waitStep;
                        }
                        else
                        {
                            yield return null;
                        }
                    }
                }
            }

            if (!rescanPeriodically)
            {
                break;
            }

            yield return new WaitForSeconds(Mathf.Max(0.5f, rescanInterval));
        }

        gradualScanRoutine = null;
    }

    private bool IsValidMeshRenderer(Renderer r)
    {
        if (r == null || r.gameObject == gameObject)
        {
            return false;
        }

        if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer)
        {
            return false;
        }

        return true;
    }

    private bool EvaluateVisibility(
        Renderer rend,
        bool hasPlayer,
        Vector3 playerPos,
        float safeRadiusSqr,
        Vector3 camOrigin,
        Vector3 camForward,
        Vector3 camRight,
        Vector3 camUp,
        float fanRadiusSqr,
        float halfHoriz,
        float halfVert)
    {
        Bounds bounds = rend.bounds;

        if (hasPlayer && safeRadiusSqr > 0f)
        {
            float sqrDist3D = bounds.SqrDistance(playerPos);
            if (sqrDist3D <= safeRadiusSqr)
            {
                return true;
            }
        }

        Vector3 closestPoint = bounds.ClosestPoint(camOrigin);
        Vector3 toPoint = closestPoint - camOrigin;
        float sqrDistToCam = toPoint.sqrMagnitude;

        if (sqrDistToCam > fanRadiusSqr)
        {
            return false;
        }

        if (sqrDistToCam <= 0.0001f)
        {
            return true;
        }

        Vector3 dir = toPoint.normalized;

        Vector3 horizDir = Vector3.ProjectOnPlane(dir, camUp);
        Vector3 horizForward = Vector3.ProjectOnPlane(camForward, camUp);
        if (horizDir.sqrMagnitude > 0.0001f && horizForward.sqrMagnitude > 0.0001f)
        {
            float yawDelta = Vector3.Angle(horizForward.normalized, horizDir.normalized);
            if (yawDelta > halfHoriz)
            {
                return false;
            }
        }

        Vector3 vertDir = Vector3.ProjectOnPlane(dir, camRight);
        Vector3 vertForward = Vector3.ProjectOnPlane(camForward, camRight);
        if (vertDir.sqrMagnitude > 0.0001f && vertForward.sqrMagnitude > 0.0001f)
        {
            float pitchDelta = Vector3.Angle(vertForward.normalized, vertDir.normalized);
            if (pitchDelta > halfVert)
            {
                return false;
            }
        }

        return true;
    }

    private void ResolvePlayerAndCamera()
    {
        if (targetCamera == null)
        {
            targetCamera = Camera.main;
            if (targetCamera == null)
            {
                targetCamera = UnityEngine.Object.FindFirstObjectByType<Camera>();
            }
        }

        if (playerTransform == null)
        {
            if (s_cachedPlayer == null)
            {
                GameObject found = GameObject.FindGameObjectWithTag("Player");
                if (found != null)
                {
                    s_cachedPlayer = found.transform;
                }
            }
            playerTransform = s_cachedPlayer;
        }
        else if (s_cachedPlayer == null)
        {
            s_cachedPlayer = playerTransform;
        }
    }

    private void OnDrawGizmos()
    {
        if (!showFanGizmoAlways)
        {
            return;
        }
        DrawVisibilityGizmos(alphaScale: 0.5f);
    }

    private void OnDrawGizmosSelected()
    {
        DrawVisibilityGizmos(alphaScale: 1f);
    }

    private void DrawVisibilityGizmos(float alphaScale)
    {
        float s = Mathf.Clamp01(alphaScale);

        if (showSafeZoneGizmo)
        {
            Transform centerTf = playerTransform != null ? playerTransform : s_cachedPlayer;
            if (centerTf != null)
            {
                Gizmos.color = new Color(0.15f, 0.95f, 0.55f, 0.85f * s);
                Gizmos.DrawWireSphere(centerTf.position, Mathf.Max(0.1f, safeRadius3D));
            }
        }

        if (showCameraFanGizmo)
        {
            Camera cam = targetCamera != null ? targetCamera : Camera.main;
            if (cam == null)
            {
                cam = UnityEngine.Object.FindFirstObjectByType<Camera>();
            }
            if (cam != null)
            {
                DrawCameraFanGizmo(cam, s);
            }
        }
    }

    private void DrawCameraFanGizmo(Camera cam, float alphaScale)
    {
        float radius = Mathf.Max(0.5f, fanRadius);
        float halfHorizDeg = Mathf.Clamp(fanHorizontalAngle, 10f, 360f) * 0.5f;
        float halfVertDeg = Mathf.Clamp(fanVerticalAngle, 10f, 180f) * 0.5f;

        Transform camTf = cam.transform;
        Vector3 origin = camTf.position;
        Vector3 forward = camTf.forward;
        Vector3 right = camTf.right;
        Vector3 up = camTf.up;

        Vector3 leftDir = Quaternion.AngleAxis(-halfHorizDeg, up) * forward;
        Vector3 rightDir = Quaternion.AngleAxis(halfHorizDeg, up) * forward;

        Color edgeColor = new Color(1f, 0.85f, 0.15f, 0.95f * alphaScale);
        Color arcColor = new Color(1f, 0.65f, 0.1f, 0.75f * alphaScale);

        Gizmos.color = edgeColor;
        Gizmos.DrawLine(origin, origin + leftDir * radius);
        Gizmos.DrawLine(origin, origin + rightDir * radius);

        int segments = 32;
        Vector3 prevHoriz = origin + leftDir * radius;
        for (int i = 1; i <= segments; i++)
        {
            float t = (float)i / segments;
            float yaw = Mathf.Lerp(-halfHorizDeg, halfHorizDeg, t);
            Vector3 dir = Quaternion.AngleAxis(yaw, up) * forward;
            Vector3 nextHoriz = origin + dir * radius;
            Gizmos.color = arcColor;
            Gizmos.DrawLine(prevHoriz, nextHoriz);
            prevHoriz = nextHoriz;
        }

        Vector3 topEdge = Quaternion.AngleAxis(-halfVertDeg, right) * forward;
        Vector3 bottomEdge = Quaternion.AngleAxis(halfVertDeg, right) * forward;
        Gizmos.color = new Color(0.25f, 0.85f, 1f, 0.65f * alphaScale);
        Gizmos.DrawLine(origin, origin + topEdge * radius);
        Gizmos.DrawLine(origin, origin + bottomEdge * radius);

        int vertSegments = 16;
        Vector3 prevVert = origin + topEdge * radius;
        for (int i = 1; i <= vertSegments; i++)
        {
            float t = (float)i / vertSegments;
            float pitch = Mathf.Lerp(-halfVertDeg, halfVertDeg, t);
            Vector3 dir = Quaternion.AngleAxis(pitch, right) * forward;
            Vector3 nextVert = origin + dir * radius;
            Gizmos.DrawLine(prevVert, nextVert);
            prevVert = nextVert;
        }
    }
}