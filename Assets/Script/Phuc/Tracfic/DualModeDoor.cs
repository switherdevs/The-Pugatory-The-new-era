using UnityEngine;
using UnityEngine.Serialization;

public class DualModeDoor : MonoBehaviour
{
    public enum DoorMode
    {
        Manual,
        Automatic
    }

    public enum RotationAxis
    {
        X,
        Y,
        Z
    }

    public enum PivotSourceMode
    {
        TransformPivot,     // Xoay quanh localRotation của một Transform bản lề (cha của cánh cửa)
        CustomLocalPoint    // Xoay trực tiếp cánh cửa quanh một điểm bản lề tùy chỉnh (không cần tạo object cha)
    }

    [Header("Door Mode")]
    [Tooltip("Manual: nhấn phím tương tác trong vùng quét. Automatic: tự mở khi vào vùng quét và giữ yên ổn định.")]
    [SerializeField] private DoorMode doorMode = DoorMode.Manual;

    [Header("Player Detection & Custom Scan Position")]
    [Tooltip("Tag gắn trên Player.")]
    [SerializeField] private string playerTag = "Player";

    [Tooltip("Tâm vùng quét tùy chỉnh (kéo một Empty Object vào đây để đặt vùng scan ở bất cứ đâu). Nếu để trống, vùng scan sẽ lấy theo vị trí cửa ban đầu + Detection Offset.")]
    [SerializeField] private Transform detectionCenterOverride;

    [Tooltip("Dịch chuyển vị trí tâm vùng scan (theo tọa độ thế giới / không gian cố định, không bị xoay theo cánh cửa).")]
    [SerializeField] private Vector3 detectionPositionOffset = Vector3.zero;

    [Tooltip("Bán kính phát hiện người chơi (m).")]
    [FormerlySerializedAs("interactionRange")]
    [SerializeField] private float detectionRange = 3f;

    [Tooltip("Khoảng đệm chống giật cho chế độ Auto: người chơi phải đi xa hơn (Detection Range + Exit Buffer) thì cửa mới tính là đã rời vùng.")]
    [SerializeField] private float exitRangeBuffer = 0.65f;

    [Tooltip("Chu kỳ quét (giây).")]
    [SerializeField] private float scanInterval = 0.05f;

    [Header("Open Method (Tick Position or Rotation)")]
    [Tooltip("Bật xoay cửa quanh trục bản lề.")]
    [SerializeField] private bool useRotation = true;

    [Tooltip("Bật trượt/tịnh tiến cửa.")]
    [SerializeField] private bool usePosition = false;

    [Header("Code Rotation Animation (No Animator)")]
    [Tooltip("Thời gian hoàn thành chuyển động mở cửa (giây).")]
    [SerializeField] private float openDuration = 0.65f;

    [Tooltip("Thời gian hoàn thành chuyển động đóng cửa (giây).")]
    [SerializeField] private float closeDuration = 0.75f;

    [Tooltip("Đường cong gia tốc chuyển động xoay cửa (mặc định Ease-In-Out mượt 2 đầu, có thể chỉnh đỉnh > 1 để tạo độ nảy nhẹ).")]
    [SerializeField]
    private AnimationCurve rotationEaseCurve = new AnimationCurve(
        new Keyframe(0f, 0f, 0f, 0f),
        new Keyframe(0.5f, 0.5f, 1.65f, 1.65f),
        new Keyframe(1f, 1f, 0f, 0f)
    );

    [Header("Rotation Pivot & Angle Settings")]
    [Tooltip("TransformPivot: xoay object bản lề (cánh cửa là con của bản lề).\nCustomLocalPoint: tự định nghĩa vị trí & hướng trục bản lề ngay trên cánh cửa.")]
    [SerializeField] private PivotSourceMode pivotMode = PivotSourceMode.TransformPivot;

    [Tooltip("Transform đóng vai trò bản lề/trục cửa.")]
    [SerializeField] private Transform doorPivot;

    [Tooltip("Độ lệch vị trí bản lề theo hệ tọa độ Local của cánh cửa.")]
    [SerializeField] private Vector3 localPivotOffset = Vector3.zero;

    [Tooltip("Góc xoay tinh chỉnh hướng trục bản lề (Euler độ) nếu trục bản lề bị nghiêng.")]
    [SerializeField] private Vector3 localAxisEulerOffset = Vector3.zero;

    [Tooltip("Trục xoay cục bộ của cửa.")]
    [SerializeField] private RotationAxis rotationAxis = RotationAxis.Y;

    [Tooltip("Góc mở cửa (độ).")]
    [SerializeField] private float openingAngle = 90f;

    [Header("Position Target Settings")]
    [SerializeField] private Transform openPositionTarget;
    [SerializeField] private Vector3 openPositionOffset = new Vector3(0f, 3f, 0f);
    [SerializeField] private float positionSmoothTime = 0.25f;

    [Header("Manual Mode Settings")]
    [SerializeField] private KeyCode interactionKey = KeyCode.E;

    [Header("Automatic Mode Settings")]
    [Tooltip("Tự đóng cửa khi người chơi rời khỏi vùng quét.")]
    [SerializeField] private bool closeWhenPlayerLeaves = true;

    [Tooltip("Thời gian trễ (giây) sau khi người chơi rời vùng quét mới bắt đầu đóng cửa, giúp tránh đóng/mở nhấp nháy.")]
    [SerializeField] private float autoCloseDelay = 0.35f;

    [Header("Gizmos Visualization")]
    [SerializeField] private bool showPivotGizmos = true;
    [SerializeField] private float gizmoAxisLength = 1.2f;
    [SerializeField] private float gizmoSweepRadius = 1.0f;

    private Transform _rotationTransform;
    private Quaternion _closedLocalRotation;
    private Vector3 _tiltedLocalAxis;

    private Vector3 _closedDoorLocalPos;
    private Quaternion _closedDoorLocalRot;
    private Vector3 _closedPivotOffsetInTargetSpace;
    private Vector3 _closedHingeAxisInTargetSpace;

    private Transform _positionTransform;
    private Vector3 _closedLocalPosition;
    private Vector3 _openLocalPosition;
    private Vector3 _positionVelocity;

    private Vector3 _fixedBaseWorldPos;
    private bool _hasFixedBaseWorldPos;

    private bool _isOpen;
    private float _openProgress; // 0 = đóng hoàn toàn, 1 = mở hoàn toàn
    private bool _playerInDetectionZone;
    private float _scanTimer;
    private float _leaveZoneTimer;
    private Transform _playerTransform;
    private DoorMode _lastKnownMode;

    private void Awake()
    {
        _fixedBaseWorldPos = doorPivot != null ? doorPivot.position : transform.position;
        _hasFixedBaseWorldPos = true;

        InitializeTargets();
        _lastKnownMode = doorMode;
        _scanTimer = 0f;
        _leaveZoneTimer = 0f;
    }

    private void OnValidate()
    {
        openDuration = Mathf.Max(0.05f, openDuration);
        closeDuration = Mathf.Max(0.05f, closeDuration);
        positionSmoothTime = Mathf.Max(0.02f, positionSmoothTime);
        detectionRange = Mathf.Max(0.1f, detectionRange);
        exitRangeBuffer = Mathf.Max(0f, exitRangeBuffer);
        autoCloseDelay = Mathf.Max(0f, autoCloseDelay);
        scanInterval = Mathf.Max(0.01f, scanInterval);
        gizmoAxisLength = Mathf.Max(0.2f, gizmoAxisLength);
        gizmoSweepRadius = Mathf.Max(0.2f, gizmoSweepRadius);
    }

    private void Update()
    {
        if (_lastKnownMode != doorMode)
        {
            HandleModeChanged();
            _lastKnownMode = doorMode;
        }

        _scanTimer -= Time.deltaTime;
        if (_scanTimer <= 0f)
        {
            _scanTimer = scanInterval;
            _playerInDetectionZone = ScanPlayerInRange();
        }

        if (doorMode == DoorMode.Manual)
        {
            HandleManualInput(_playerInDetectionZone);
        }
        else
        {
            HandleAutomaticState(_playerInDetectionZone);
        }

        UpdateDoorMovement();
    }

    private void InitializeTargets()
    {
        Vector3 baseAxis = GetLocalAxisVector(rotationAxis);
        Quaternion axisTilt = Quaternion.Euler(localAxisEulerOffset);
        _tiltedLocalAxis = (axisTilt * baseAxis).normalized;

        if (pivotMode == PivotSourceMode.TransformPivot)
        {
            _rotationTransform = doorPivot != null ? doorPivot : transform;
            _closedLocalRotation = _rotationTransform.localRotation;
        }
        else
        {
            _rotationTransform = transform;
            _closedDoorLocalPos = _rotationTransform.localPosition;
            _closedDoorLocalRot = _rotationTransform.localRotation;

            GetWorldPivotAndAxis(out Vector3 worldPivot, out Vector3 worldAxis);

            if (_rotationTransform.parent != null)
            {
                _closedPivotOffsetInTargetSpace = _rotationTransform.parent.InverseTransformPoint(worldPivot);
                _closedHingeAxisInTargetSpace = _rotationTransform.parent.InverseTransformDirection(worldAxis).normalized;
            }
            else
            {
                _closedPivotOffsetInTargetSpace = worldPivot;
                _closedHingeAxisInTargetSpace = worldAxis.normalized;
            }
        }

        _positionTransform = (pivotMode == PivotSourceMode.TransformPivot && doorPivot != null) ? doorPivot : transform;
        _closedLocalPosition = _positionTransform.localPosition;

        if (openPositionTarget != null && _positionTransform.parent != null)
        {
            _openLocalPosition = _positionTransform.parent.InverseTransformPoint(openPositionTarget.position);
        }
        else if (openPositionTarget != null)
        {
            _openLocalPosition = openPositionTarget.position;
        }
        else
        {
            _openLocalPosition = _closedLocalPosition + openPositionOffset;
        }

        _positionVelocity = Vector3.zero;
        _isOpen = false;
        _openProgress = 0f;
    }

    private Vector3 GetDetectionWorldCenter()
    {
        if (detectionCenterOverride != null)
        {
            return detectionCenterOverride.position + detectionPositionOffset;
        }

        // Dùng tọa độ gốc cố định lúc khởi tạo để tâm scan không bị xoay/trượt theo cánh cửa khi mở
        Vector3 basePos = Application.isPlaying && _hasFixedBaseWorldPos
            ? _fixedBaseWorldPos
            : (doorPivot != null ? doorPivot.position : transform.position);

        return basePos + detectionPositionOffset;
    }

    private void GetWorldPivotAndAxis(out Vector3 worldPivot, out Vector3 worldAxis)
    {
        Vector3 baseAxis = GetLocalAxisVector(rotationAxis);
        Quaternion axisTilt = Quaternion.Euler(localAxisEulerOffset);

        if (doorPivot != null)
        {
            worldPivot = doorPivot.TransformPoint(localPivotOffset);
            worldAxis = doorPivot.TransformDirection(axisTilt * baseAxis).normalized;
        }
        else
        {
            worldPivot = transform.TransformPoint(localPivotOffset);
            worldAxis = transform.TransformDirection(axisTilt * baseAxis).normalized;
        }
    }

    private static Vector3 GetLocalAxisVector(RotationAxis axis)
    {
        switch (axis)
        {
            case RotationAxis.X:
                return Vector3.right;
            case RotationAxis.Z:
                return Vector3.forward;
            default:
                return Vector3.up;
        }
    }

    private void HandleModeChanged()
    {
        _playerInDetectionZone = ScanPlayerInRange();
        _leaveZoneTimer = 0f;

        if (doorMode == DoorMode.Automatic)
        {
            if (_playerInDetectionZone)
            {
                _isOpen = true;
            }
            else if (closeWhenPlayerLeaves)
            {
                _isOpen = false;
            }
        }
    }

    private void HandleManualInput(bool playerInZone)
    {
        if (!Input.GetKeyDown(interactionKey) || !playerInZone)
        {
            return;
        }

        _isOpen = !_isOpen;
    }

    private void HandleAutomaticState(bool playerInZone)
    {
        if (playerInZone)
        {
            // Người chơi ở trong vùng scan: khóa trạng thái mở và reset bộ đếm rời vùng -> cửa giữ yên tuyệt đối
            _leaveZoneTimer = 0f;
            if (!_isOpen)
            {
                _isOpen = true;
            }
            return;
        }

        if (closeWhenPlayerLeaves && _isOpen)
        {
            _leaveZoneTimer += Time.deltaTime;
            if (_leaveZoneTimer >= autoCloseDelay)
            {
                _isOpen = false;
                _leaveZoneTimer = 0f;
            }
        }
    }

    private void UpdateDoorMovement()
    {
        float targetProgress = _isOpen ? 1f : 0f;
        float duration = _isOpen ? Mathf.Max(0.05f, openDuration) : Mathf.Max(0.05f, closeDuration);

        // Chỉ cập nhật khi chưa chạm đích để đảm bảo cửa đứng yên 100% khi mở hết hoặc đóng hết
        if (!Mathf.Approximately(_openProgress, targetProgress))
        {
            _openProgress = Mathf.MoveTowards(_openProgress, targetProgress, Time.deltaTime / duration);
        }

        float curvedT = rotationEaseCurve != null ? rotationEaseCurve.Evaluate(_openProgress) : Mathf.SmoothStep(0f, 1f, _openProgress);
        float currentAngle = openingAngle * curvedT;

        if (useRotation && _rotationTransform != null)
        {
            if (pivotMode == PivotSourceMode.TransformPivot)
            {
                _rotationTransform.localRotation = _closedLocalRotation * Quaternion.AngleAxis(currentAngle, _tiltedLocalAxis);
            }
            else
            {
                Quaternion deltaRot = Quaternion.AngleAxis(currentAngle, _closedHingeAxisInTargetSpace);
                Vector3 basePosOffset = usePosition ? (_positionTransform.localPosition - _closedLocalPosition) : Vector3.zero;
                Vector3 pivotNow = _closedPivotOffsetInTargetSpace + basePosOffset;

                _rotationTransform.localPosition = pivotNow + deltaRot * (_closedDoorLocalPos - _closedPivotOffsetInTargetSpace);
                _rotationTransform.localRotation = deltaRot * _closedDoorLocalRot;
            }
        }

        if (usePosition && _positionTransform != null)
        {
            Vector3 targetPos = _isOpen ? _openLocalPosition : _closedLocalPosition;

            if (pivotMode == PivotSourceMode.CustomLocalPoint && useRotation)
            {
                Quaternion deltaRot = Quaternion.AngleAxis(currentAngle, _closedHingeAxisInTargetSpace);
                Vector3 rotatedRestPos = _closedPivotOffsetInTargetSpace + deltaRot * (_closedDoorLocalPos - _closedPivotOffsetInTargetSpace);
                Vector3 currentOffset = _positionTransform.localPosition - rotatedRestPos;
                Vector3 targetOffset = targetPos - _closedLocalPosition;
                Vector3 nextOffset = Vector3.SmoothDamp(currentOffset, targetOffset, ref _positionVelocity, Mathf.Max(0.02f, positionSmoothTime));

                if (Vector3.Distance(nextOffset, targetOffset) <= 0.001f && _positionVelocity.sqrMagnitude <= 0.0001f)
                {
                    nextOffset = targetOffset;
                    _positionVelocity = Vector3.zero;
                }

                _rotationTransform.localPosition = rotatedRestPos + nextOffset;
            }
            else
            {
                _positionTransform.localPosition = Vector3.SmoothDamp(
                    _positionTransform.localPosition,
                    targetPos,
                    ref _positionVelocity,
                    Mathf.Max(0.02f, positionSmoothTime)
                );

                if (Vector3.Distance(_positionTransform.localPosition, targetPos) <= 0.001f && _positionVelocity.sqrMagnitude <= 0.0001f)
                {
                    _positionTransform.localPosition = targetPos;
                    _positionVelocity = Vector3.zero;
                }
            }
        }
    }

    private bool ScanPlayerInRange()
    {
        if (_playerTransform == null || !_playerTransform.gameObject.activeInHierarchy)
        {
            FindPlayerByTag();
            if (_playerTransform == null)
            {
                return false;
            }
        }

        Vector3 scanCenter = GetDetectionWorldCenter();
        float distance = Vector3.Distance(scanCenter, _playerTransform.position);

        // Áp dụng Hysteresis cho chế độ Auto: vào bằng detectionRange, thoát ra phải vượt quá (detectionRange + exitRangeBuffer)
        float activeRadius = (doorMode == DoorMode.Automatic && _isOpen)
            ? detectionRange + exitRangeBuffer
            : detectionRange;

        return distance <= activeRadius;
    }

    private void FindPlayerByTag()
    {
        if (string.IsNullOrEmpty(playerTag))
        {
            _playerTransform = null;
            return;
        }

        GameObject foundPlayer = GameObject.FindGameObjectWithTag(playerTag);
        _playerTransform = foundPlayer != null ? foundPlayer.transform : null;
    }

    [ContextMenu("Auto Snap Pivot To Left Edge (X-)")]
    private void SnapPivotToLeftEdge()
    {
        SnapPivotToBoundsEdge(new Vector3(-1f, 0f, 0f));
    }

    [ContextMenu("Auto Snap Pivot To Right Edge (X+)")]
    private void SnapPivotToRightEdge()
    {
        SnapPivotToBoundsEdge(new Vector3(1f, 0f, 0f));
    }

    private void SnapPivotToBoundsEdge(Vector3 localSign)
    {
        MeshFilter mf = GetComponentInChildren<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return;

        Bounds b = mf.sharedMesh.bounds;
        Vector3 meshLocalEdge = b.center + Vector3.Scale(b.extents, localSign);
        Vector3 worldEdge = mf.transform.TransformPoint(meshLocalEdge);

        pivotMode = PivotSourceMode.CustomLocalPoint;
        doorPivot = null;
        localPivotOffset = transform.InverseTransformPoint(worldEdge);
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 scanCenter = GetDetectionWorldCenter();

        // Vẽ tâm vùng quét và bán kính kích hoạt
        Gizmos.color = doorMode == DoorMode.Automatic ? Color.green : Color.cyan;
        Gizmos.DrawSphere(scanCenter, 0.08f);
        Gizmos.DrawWireSphere(scanCenter, detectionRange);

        // Vẽ vòng đệm thoát vùng (Hysteresis) màu xanh nhạt nếu ở chế độ Auto
        if (doorMode == DoorMode.Automatic && exitRangeBuffer > 0.01f)
        {
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.35f);
            Gizmos.DrawWireSphere(scanCenter, detectionRange + exitRangeBuffer);
        }

        // Vẽ đường nối từ cửa tới tâm vùng scan nếu tâm scan được dời đi chỗ khác
        if (Vector3.Distance(transform.position, scanCenter) > 0.05f)
        {
            Gizmos.color = Color.white;
            Gizmos.DrawLine(transform.position, scanCenter);
        }

        if (!showPivotGizmos || !useRotation) return;

        GetWorldPivotAndAxis(out Vector3 pivotPos, out Vector3 axisDir);

        Gizmos.color = Color.yellow;
        Gizmos.DrawSphere(pivotPos, 0.06f);
        Gizmos.DrawLine(pivotPos - axisDir * (gizmoAxisLength * 0.5f), pivotPos + axisDir * (gizmoAxisLength * 0.5f));

        Vector3 sweepDir = Vector3.Cross(axisDir, transform.forward);
        if (sweepDir.sqrMagnitude < 0.001f) sweepDir = Vector3.Cross(axisDir, transform.right);
        sweepDir.Normalize();

        Gizmos.color = new Color(1f, 0.5f, 0f);
        int segments = 16;
        Vector3 prevPoint = pivotPos + sweepDir * gizmoSweepRadius;
        Gizmos.DrawLine(pivotPos, prevPoint);

        for (int i = 1; i <= segments; i++)
        {
            float stepAngle = (openingAngle / segments) * i;
            Vector3 nextDir = Quaternion.AngleAxis(stepAngle, axisDir) * sweepDir;
            Vector3 nextPoint = pivotPos + nextDir * gizmoSweepRadius;
            Gizmos.DrawLine(prevPoint, nextPoint);
            prevPoint = nextPoint;
        }
        Gizmos.DrawLine(pivotPos, prevPoint);
    }
}