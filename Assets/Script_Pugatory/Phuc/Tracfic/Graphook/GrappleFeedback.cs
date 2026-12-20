using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Phần hình ảnh của súng bắn móc: dây hình trụ tạo bằng code (co giãn), rung camera, đổi FOV.
/// Tự được thêm khi gắn GrappleGun. Chỉ đọc trạng thái từ GrappleGun, không điều khiển logic.
/// Rung camera và FOV dùng API public sẵn có của IronStormCamera, không sửa camera.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(200)]
public class GrappleFeedback : MonoBehaviour
{
    [Header("1. Dây (hình trụ tạo bằng code)")]
    [Tooltip("Màu dây. Chỉ có tác dụng khi KHÔNG gán Rope Material bên dưới.")]
    [SerializeField] private Color ropeColor = new Color(0.1f, 0.9f, 1f, 1f);

    [Tooltip("Material cho dây (tùy chọn). Để trống = dùng material mặc định của render pipeline, tô bằng Rope Color.")]
    [SerializeField] private Material ropeMaterial;

    [Tooltip("Độ dày dây lúc bình thường (mét). Quá mỏng = khó thấy. Quá dày = giống cột.")]
    [Min(0.005f)]
    [SerializeField] private float ropeThickness = 0.04f;

    [Header("2. Co giãn")]
    [Tooltip("Độ dày khi dây căng hết cỡ so với bình thường (1 = không đổi). Nhỏ hơn 1 = dây mảnh lại khi bị kéo căng.")]
    [Range(0.2f, 1f)]
    [SerializeField] private float tautThicknessScale = 0.6f;

    [Tooltip("Độ mượt khi dây chuyển giữa chùng và căng. Cao = đổi nhanh.")]
    [Min(0.5f)]
    [SerializeField] private float tensionSmoothness = 8f;

    [Tooltip("Biên độ co giãn lúc móc trúng (0 = tắt). Quá lớn dây sẽ phình mỏng bất thường.")]
    [Range(0f, 2f)]
    [SerializeField] private float wobbleAmplitude = 0.6f;

    [Tooltip("Tần số dao động của dây sau khi móc trúng. Cao = rung nhanh.")]
    [Min(1f)]
    [SerializeField] private float wobbleFrequency = 28f;

    [Tooltip("Độ tắt dần của dao động. Cao = tắt nhanh. Thấp = rung lâu.")]
    [Min(0.5f)]
    [SerializeField] private float wobbleDamping = 7f;

    [Header("3. Rung camera (cường độ 0.1 ≈ nhẹ, 0.3 ≈ vừa, 1 ≈ mạnh)")]
    [Tooltip("Thời gian rung khi bắn (giây).")]
    [Min(0f)]
    [SerializeField] private float fireShakeDuration = 0.12f;

    [Tooltip("Cường độ rung khi bắn. 0 = tắt.")]
    [Min(0f)]
    [SerializeField] private float fireShakeIntensity = 0.12f;

    [Tooltip("Thời gian rung khi móc trúng (giây).")]
    [Min(0f)]
    [SerializeField] private float hitShakeDuration = 0.2f;

    [Tooltip("Cường độ rung khi móc trúng. 0 = tắt.")]
    [Min(0f)]
    [SerializeField] private float hitShakeIntensity = 0.3f;

    [Tooltip("Thời gian rung khi tới nơi hoặc va bề mặt (giây).")]
    [Min(0f)]
    [SerializeField] private float arriveShakeDuration = 0.25f;

    [Tooltip("Cường độ rung khi tới nơi. 0 = tắt.")]
    [Min(0f)]
    [SerializeField] private float arriveShakeIntensity = 0.35f;

    [Tooltip("Cường độ rung liên tục trong lúc bị kéo (nhân theo tốc độ). Nên nhỏ, 0.03 đến 0.08. 0 = tắt.")]
    [Min(0f)]
    [SerializeField] private float pullShakeIntensity = 0.05f;

    [Header("4. FOV khi bị kéo")]
    [Tooltip("Số độ FOV tăng thêm khi đang kéo. Quá lớn gây méo hình và chóng mặt. 0 = tắt.")]
    [Min(0f)]
    [SerializeField] private float fovBoost = 14f;

    [Tooltip("Thời gian FOV mở rộng khi bắt đầu kéo (giây).")]
    [Min(0.01f)]
    [SerializeField] private float fovInTime = 0.25f;

    [Tooltip("Thời gian FOV thu về khi hết kéo (giây).")]
    [Min(0.01f)]
    [SerializeField] private float fovOutTime = 0.5f;

    [Tooltip("Đường cong mở rộng FOV (trục ngang 0 đến 1 là tiến độ, trục dọc 0 đến 1 là tỉ lệ FOV tăng).")]
    [SerializeField] private AnimationCurve fovCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    private GrappleGun gun;
    private IronStormCamera cameraScript;
    private Camera cameraComponent;

    private Transform ropeTransform;
    private bool ropeVisible;
    private float tension;
    private float wobbleTime = 100f;

    private float fovT;
    private float restFov;
    private bool fovActive;

    private void Awake()
    {
        gun = GetComponent<GrappleGun>();
        if (gun == null)
        {
            enabled = false;
            return;
        }

        CharacterController cc = GetComponentInParent<CharacterController>();
        Transform root = cc != null ? cc.transform : transform.root;

        cameraScript = root.GetComponentInChildren<IronStormCamera>(true);
        if (cameraScript != null)
        {
            cameraComponent = cameraScript.GetComponent<Camera>();
        }
        if (cameraComponent == null)
        {
            cameraComponent = Camera.main;
        }

        CreateRope();
    }

    private void OnEnable()
    {
        if (gun == null)
        {
            return;
        }

        gun.Fired += OnFired;
        gun.Hooked += OnHooked;
        gun.PullEnded += OnPullEnded;
    }

    private void OnDisable()
    {
        if (gun != null)
        {
            gun.Fired -= OnFired;
            gun.Hooked -= OnHooked;
            gun.PullEnded -= OnPullEnded;
        }

        SetRopeVisible(false);

        if (fovActive && cameraScript != null)
        {
            cameraScript.ClearAimFovOverride();
        }
        fovActive = false;
        fovT = 0f;
    }

    private void OnDestroy()
    {
        if (ropeTransform != null)
        {
            Destroy(ropeTransform.gameObject);
        }
    }

    private void LateUpdate()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        UpdateRope(dt);
        UpdateCamera(dt);
    }

    // ───────────────────────── Dây ─────────────────────────

    private void CreateRope()
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "GrappleRope";

        if (go.TryGetComponent(out Collider col))
        {
            Destroy(col);
        }

        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;

        if (ropeMaterial != null)
        {
            mr.sharedMaterial = ropeMaterial;
        }
        else
        {
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", ropeColor);
            block.SetColor("_Color", ropeColor);
            mr.SetPropertyBlock(block);
        }

        ropeTransform = go.transform;
        go.SetActive(false);
    }

    private void SetRopeVisible(bool visible)
    {
        if (ropeTransform == null || ropeVisible == visible)
        {
            return;
        }

        ropeVisible = visible;
        ropeTransform.gameObject.SetActive(visible);
    }

    private void UpdateRope(float dt)
    {
        if (ropeTransform == null)
        {
            return;
        }

        if (gun.Phase == GrappleRopePhase.Idle)
        {
            SetRopeVisible(false);
            tension = 0f;
            return;
        }

        Vector3 start = gun.RopeStart;
        Vector3 d = gun.RopeEnd - start;
        float length = d.magnitude;
        if (length < 0.02f)
        {
            SetRopeVisible(false);
            return;
        }

        SetRopeVisible(true);

        float targetTension = gun.Phase == GrappleRopePhase.Taut ? gun.PullSpeed01 : 0f;
        tension = Mathf.Lerp(tension, targetTension, 1f - Mathf.Exp(-tensionSmoothness * dt));

        wobbleTime += dt;
        float wobble = wobbleAmplitude * Mathf.Exp(-wobbleDamping * wobbleTime) * Mathf.Sin(wobbleFrequency * wobbleTime);

        float thickness = ropeThickness
            * Mathf.Lerp(1f, tautThicknessScale, tension)
            * Mathf.Max(0.1f, 1f + wobble);

        ropeTransform.SetPositionAndRotation(
            start + d * 0.5f,
            Quaternion.FromToRotation(Vector3.up, d / length));
        ropeTransform.localScale = new Vector3(thickness, length * 0.5f, thickness);
    }

    // ───────────────────────── Camera ─────────────────────────

    private void OnFired()
    {
        Shake(fireShakeDuration, fireShakeIntensity);
    }

    private void OnHooked()
    {
        wobbleTime = 0f;
        Shake(hitShakeDuration, hitShakeIntensity);
    }

    private void OnPullEnded(bool reachedSurface)
    {
        if (reachedSurface)
        {
            Shake(arriveShakeDuration, arriveShakeIntensity);
        }
    }

    private void Shake(float duration, float intensity)
    {
        if (cameraScript != null)
        {
            cameraScript.TriggerCameraShake(duration, intensity);
        }
    }

    private void UpdateCamera(float dt)
    {
        if (cameraScript == null)
        {
            return;
        }

        bool pulling = gun.IsPulling;

        if (pulling)
        {
            Shake(0.1f, pullShakeIntensity * gun.PullSpeed01);
        }

        if (cameraComponent == null || fovBoost <= 0f)
        {
            return;
        }

        float duration = pulling ? fovInTime : fovOutTime;
        fovT = Mathf.MoveTowards(fovT, pulling ? 1f : 0f, dt / Mathf.Max(0.01f, duration));

        if (fovT > 0.001f)
        {
            if (!fovActive)
            {
                restFov = cameraComponent.fieldOfView;
                fovActive = true;
            }
            cameraScript.SetAimFovOverride(restFov + fovBoost * fovCurve.Evaluate(fovT));
        }
        else if (fovActive)
        {
            cameraScript.ClearAimFovOverride();
            fovActive = false;
        }
    }
}
