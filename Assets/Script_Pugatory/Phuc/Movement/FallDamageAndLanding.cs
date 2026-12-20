using UnityEngine;

[DisallowMultipleComponent]
public class FallDamageAndLanding : MonoBehaviour
{
    [Header("1. Ngưỡng rơi & Sát thương")]
    [Tooltip("Khoảng cách rơi tối thiểu (mét) để kích hoạt hiệu ứng landing, rung cam và mất máu.")]
    [Min(0.1f)]
    [SerializeField] private float fallDamageThresholdHeight = 6f;

    [Tooltip("Sát thương cơ bản khi rơi đạt đúng ngưỡng (hoặc sát thương cố định nếu hệ số tăng theo độ cao = 0).")]
    [Min(0f)]
    [SerializeField] private float baseFallDamage = 15f;

    [Tooltip("Sát thương cộng thêm cho mỗi mét rơi vượt quá ngưỡng.")]
    [Min(0f)]
    [SerializeField] private float damagePerExtraMeter = 6f;

    [Tooltip("Giới hạn sát thương rơi tối đa (0 = không giới hạn).")]
    [Min(0f)]
    [SerializeField] private float maxFallDamage = 0f;

    [Header("2. Rung Camera & Hiệu ứng Landing")]
    [Tooltip("Thời gian rung camera khi đáp đất.")]
    [Min(0f)]
    [SerializeField] private float landingShakeDuration = 0.25f;

    [Tooltip("Cường độ rung camera tối thiểu khi đạt ngưỡng rơi.")]
    [Min(0f)]
    [SerializeField] private float minLandingShakeIntensity = 0.35f;

    [Tooltip("Cường độ rung camera tối đa khi rơi rất cao.")]
    [Min(0f)]
    [SerializeField] private float maxLandingShakeIntensity = 1.1f;

    [Tooltip("Prefab hiệu ứng VFX sinh ra tại chân khi đáp đất (tùy chọn).")]
    [SerializeField] private GameObject landingVfxPrefab;

    [Tooltip("Điểm neo VFX landing (để trống sẽ tự lấy vị trí chân nhân vật).")]
    [SerializeField] private Transform landingVfxAnchor;

    [Header("3. Âm thanh Landing (Tùy chọn)")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip landingSound;
    [Range(0f, 1f)]
    [SerializeField] private float landingSoundVolume = 0.9f;

    [Header("4. Tham chiếu (Để trống tự tìm)")]
    [SerializeField] private CharacterController controller;
    [SerializeField] private IronStormMovement movement;
    [SerializeField] private SpaceMarineJumpPack jumpPack;
    [SerializeField] private GrappleGun grappleGun;
    [SerializeField] private HealthSystem healthSystem;
    [SerializeField] private IronStormCamera cameraScript;

    private bool isTrackingFall;
    private float fallStartY;
    private float lowestYDuringFall;
    private bool wasGrounded;

    private void Awake()
    {
        if (controller == null) controller = GetComponent<CharacterController>();
        if (movement == null) movement = GetComponent<IronStormMovement>();
        if (jumpPack == null) jumpPack = GetComponent<SpaceMarineJumpPack>();
        if (grappleGun == null) grappleGun = GetComponentInChildren<GrappleGun>(true);
        if (healthSystem == null) healthSystem = GetComponent<HealthSystem>();
        if (cameraScript == null) cameraScript = GetComponentInChildren<IronStormCamera>(true);

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
        }
    }

    private void OnEnable()
    {
        isTrackingFall = false;
        wasGrounded = IsGroundedNow();
    }

    private void Update()
    {
        if (healthSystem != null && healthSystem.DaChet)
        {
            isTrackingFall = false;
            return;
        }

        if (IsBypassedByMovementSkill())
        {
            isTrackingFall = false;
            wasGrounded = IsGroundedNow();
            return;
        }

        bool grounded = IsGroundedNow();
        float currentY = transform.position.y;

        if (!grounded)
        {
            if (!isTrackingFall)
            {
                isTrackingFall = true;
                fallStartY = currentY;
                lowestYDuringFall = currentY;
            }
            else if (currentY < lowestYDuringFall)
            {
                lowestYDuringFall = currentY;
            }
        }
        else if (isTrackingFall)
        {
            float fallDistance = Mathf.Max(fallStartY - currentY, fallStartY - lowestYDuringFall);
            isTrackingFall = false;

            if (fallDistance >= fallDamageThresholdHeight)
            {
                ApplyLandingEffects(fallDistance);
            }
        }

        wasGrounded = grounded;
    }

    private bool IsGroundedNow()
    {
        if (movement != null && movement.enabled)
        {
            return movement.IsGrounded;
        }

        return controller != null && controller.isGrounded;
    }

    private bool IsBypassedByMovementSkill()
    {
        if (jumpPack != null && jumpPack.enabled && jumpPack.IsJumpPackActive)
        {
            return true;
        }

        if (grappleGun != null && grappleGun.enabled && grappleGun.IsPulling)
        {
            return true;
        }

        if (movement != null && movement.enabled && (movement.IsDashing || movement.IsSliding))
        {
            return true;
        }

        return false;
    }

    private void ApplyLandingEffects(float fallDistance)
    {
        float extraHeight = Mathf.Max(0f, fallDistance - fallDamageThresholdHeight);
        float damage = baseFallDamage + extraHeight * damagePerExtraMeter;
        if (maxFallDamage > 0f)
        {
            damage = Mathf.Min(damage, maxFallDamage);
        }

        if (healthSystem != null && damage > 0f)
        {
            healthSystem.TakeDamage(damage);
        }

        if (cameraScript != null && landingShakeDuration > 0f)
        {
            float t = Mathf.Clamp01(extraHeight / Mathf.Max(1f, fallDamageThresholdHeight));
            float shakeIntensity = Mathf.Lerp(minLandingShakeIntensity, maxLandingShakeIntensity, t);
            cameraScript.TriggerCameraShake(landingShakeDuration, shakeIntensity);
        }

        if (landingVfxPrefab != null)
        {
            Vector3 spawnPos = landingVfxAnchor != null ? landingVfxAnchor.position : transform.position;
            Instantiate(landingVfxPrefab, spawnPos, Quaternion.identity);
        }

        if (audioSource != null && landingSound != null)
        {
            audioSource.PlayOneShot(landingSound, landingSoundVolume);
        }
    }
}