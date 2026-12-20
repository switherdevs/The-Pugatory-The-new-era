using UnityEngine;

public sealed class SentryTurret : MonoBehaviour
{
    public enum FireMode
    {
        Sequential,
        Simultaneous
    }

    [Header("Target Detection")]
    [Tooltip("Bán kính vòng tròn quét quái 3D (áp dụng cho cả quái đi bộ và quái bay).")]
    [SerializeField] private float detectionRadius = 15f;

    [Tooltip("Chu kỳ quét lại danh sách quái (giây). Giá trị 0.1 - 0.2s cân bằng tốt giữa phản xạ và hiệu năng.")]
    [SerializeField] private float scanInterval = 0.15f;

    [Tooltip("Số lượng collider tối đa có thể nằm trong vùng quét cùng lúc.")]
    [SerializeField] private int maxDetectedColliders = 32;

    [Tooltip("Layer của quái vật để lọc mục tiêu.")]
    [SerializeField] private LayerMask enemyLayerMask;

    [Header("Rotation & Aiming")]
    [Tooltip("Phần đầu/thân súng sẽ xoay về phía mục tiêu. Để trống sẽ xoay chính GameObject này.")]
    [SerializeField] private Transform headPivot;

    [Tooltip("Tốc độ xoay đầu súng (độ/giây).")]
    [SerializeField] private float turnSpeed = 360f;

    [Tooltip("Góc lệch tối đa (độ) so với hướng mục tiêu để được phép bắn.")]
    [SerializeField] private float fireAngleTolerance = 6f;

    [Header("Firing")]
    [Tooltip("Prefab viên đạn đã có sẵn script đạn của bạn.")]
    [SerializeField] private GameObject projectilePrefab;

    [Tooltip("Danh sách các điểm đầu nòng (fire point). Hỗ trợ số lượng nòng tùy ý.")]
    [SerializeField] private Transform[] firePoints;

    [Tooltip("Sequential: bắn luân phiên từng nòng. Simultaneous: bắn tất cả nòng cùng lúc.")]
    [SerializeField] private FireMode fireMode = FireMode.Sequential;

    [Tooltip("Khoảng cách thời gian giữa mỗi lần bắn (giây).")]
    [SerializeField] private float fireCooldown = 0.25f;

    private Collider[] _overlapBuffer;
    private Transform _currentTarget;
    private Collider _currentTargetCollider;
    private float _nextScanTime;
    private float _nextFireTime;
    private int _nextFirePointIndex;
    private float _sqrDetectionRadius;

    private void Awake()
    {
        if (headPivot == null)
        {
            headPivot = transform;
        }

        int bufferSize = Mathf.Max(1, maxDetectedColliders);
        _overlapBuffer = new Collider[bufferSize];
        _sqrDetectionRadius = detectionRadius * detectionRadius;
    }

    private void OnValidate()
    {
        detectionRadius = Mathf.Max(0.1f, detectionRadius);
        scanInterval = Mathf.Max(0.02f, scanInterval);
        maxDetectedColliders = Mathf.Max(1, maxDetectedColliders);
        turnSpeed = Mathf.Max(1f, turnSpeed);
        fireAngleTolerance = Mathf.Clamp(fireAngleTolerance, 0.5f, 90f);
        fireCooldown = Mathf.Max(0.01f, fireCooldown);
        _sqrDetectionRadius = detectionRadius * detectionRadius;
    }

    private void Update()
    {
        if (!IsTargetValid(_currentTarget, _currentTargetCollider))
        {
            ClearTarget();

            if (Time.time >= _nextScanTime)
            {
                _nextScanTime = Time.time + scanInterval;
                AcquireNearestTarget();
            }
        }

        if (_currentTarget == null)
        {
            return;
        }

        bool isAimed = RotateTowardsTarget(_currentTarget);

        if (isAimed && Time.time >= _nextFireTime)
        {
            _nextFireTime = Time.time + fireCooldown;
            Fire();
        }
    }

    private void AcquireNearestTarget()
    {
        int hitCount = Physics.OverlapSphereNonAlloc(
            transform.position,
            detectionRadius,
            _overlapBuffer,
            enemyLayerMask,
            QueryTriggerInteraction.Ignore
        );

        Transform bestTarget = null;
        Collider bestCollider = null;
        float closestSqrDistance = float.MaxValue;
        Vector3 origin = transform.position;

        for (int i = 0; i < hitCount; i++)
        {
            Collider candidateCollider = _overlapBuffer[i];
            if (candidateCollider == null)
            {
                continue;
            }

            Transform candidateTransform = candidateCollider.transform;
            if (!IsTargetValid(candidateTransform, candidateCollider))
            {
                continue;
            }

            float sqrDist = (candidateTransform.position - origin).sqrMagnitude;
            if (sqrDist < closestSqrDistance)
            {
                closestSqrDistance = sqrDist;
                bestTarget = candidateTransform;
                bestCollider = candidateCollider;
            }
        }

        _currentTarget = bestTarget;
        _currentTargetCollider = bestCollider;
    }

    private bool IsTargetValid(Transform target, Collider targetCollider)
    {
        if (target == null || targetCollider == null)
        {
            return false;
        }

        if (!target.gameObject.activeInHierarchy || !targetCollider.enabled)
        {
            return false;
        }

        float sqrDist = (target.position - transform.position).sqrMagnitude;
        return sqrDist <= _sqrDetectionRadius;
    }

    private void ClearTarget()
    {
        _currentTarget = null;
        _currentTargetCollider = null;
    }

    private bool RotateTowardsTarget(Transform target)
    {
        Vector3 aimPoint = GetAimPoint(target);
        Vector3 toTarget = aimPoint - headPivot.position;

        if (toTarget.sqrMagnitude <= 0.0001f)
        {
            return true;
        }

        Quaternion desiredRotation = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
        headPivot.rotation = Quaternion.RotateTowards(
            headPivot.rotation,
            desiredRotation,
            turnSpeed * Time.deltaTime
        );

        float angleToTarget = Quaternion.Angle(headPivot.rotation, desiredRotation);
        return angleToTarget <= fireAngleTolerance;
    }

    private Vector3 GetAimPoint(Transform target)
    {
        if (_currentTargetCollider != null && _currentTargetCollider.enabled)
        {
            return _currentTargetCollider.bounds.center;
        }

        return target.position;
    }

    private void Fire()
    {
        if (projectilePrefab == null || firePoints == null || firePoints.Length == 0)
        {
            return;
        }

        if (fireMode == FireMode.Simultaneous)
        {
            for (int i = 0; i < firePoints.Length; i++)
            {
                SpawnAtFirePoint(firePoints[i]);
            }
            return;
        }

        for (int attempt = 0; attempt < firePoints.Length; attempt++)
        {
            int index = _nextFirePointIndex % firePoints.Length;
            _nextFirePointIndex = (index + 1) % firePoints.Length;

            Transform point = firePoints[index];
            if (point != null)
            {
                SpawnAtFirePoint(point);
                break;
            }
        }
    }

    private void SpawnAtFirePoint(Transform point)
    {
        if (point == null)
        {
            return;
        }

        Instantiate(projectilePrefab, point.position, point.rotation);
    }
}