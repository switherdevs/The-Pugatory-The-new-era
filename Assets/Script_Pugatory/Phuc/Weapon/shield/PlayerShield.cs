using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public class PlayerShield : MonoBehaviour
{
    [Header("1. Vị trí lệch trái so với Holder")]
    [Tooltip("Độ lệch trục X so với Holder (số âm = nằm bên trái).")]
    [SerializeField] private float shieldLeftOffsetX = -0.38f;

    [Tooltip("Độ lệch vị trí (Y, Z) so với Holder.")]
    [SerializeField] private Vector3 shieldPositionOffset = new Vector3(0f, -0.08f, 0.35f);

    [Tooltip("Góc xoay local của khiên.")]
    [SerializeField] private Vector3 shieldEulerOffset = Vector3.zero;

    [Header("1b. Hạ khiên (Giữ chuột phải để nâng, thả để hạ)")]
    [Tooltip("Độ hạ trục Y của khiên khi đang ở trạng thái hạ khiên (số âm = hạ thấp xuống).")]
    [SerializeField] private float loweredOffsetY = -0.28f;

    [Tooltip("Tốc độ nội suy nâng/hạ trục Y của khiên.")]
    [Min(0.1f)]
    [SerializeField] private float stanceTransitionSpeed = 14f;

    [Tooltip("Tỉ lệ giảm sát thương khi hạ khiên (0.35 = giảm 35%, còn lại 65%).")]
    [Range(0f, 1f)]
    [SerializeField] private float loweredDamageReduction = 0.35f;

    [Header("2. Cơ chế Block & Quá tải")]
    [Tooltip("Góc đỡ tối đa tính từ hướng nhìn/mặt trước (độ).")]
    [Range(15f, 180f)]
    [SerializeField] private float blockHalfAngle = 75f;

    [Tooltip("Số đòn đỡ trong cửa sổ thời gian để kích hoạt quá tải.")]
    [Min(1)]
    [SerializeField] private int overloadHitCount = 5;

    [Tooltip("Cửa sổ thời gian tính đòn quá tải (giây).")]
    [Min(0.1f)]
    [SerializeField] private float overloadWindowSeconds = 1.5f;

    [Tooltip("Thời gian khóa không thể dùng khiên sau khi quá tải (giây).")]
    [Min(0.1f)]
    [SerializeField] private float overloadLockDuration = 10f;

    [Header("3. Lực đẩy bật ra khi quá tải")]
    [Tooltip("Lực đẩy mạnh về sau khi quá tải (m/s).")]
    [Min(0f)]
    [SerializeField] private float overloadKnockbackSpeed = 14f;

    [Tooltip("Hất nhẹ lên trên khi bật ra (m/s).")]
    [Min(0f)]
    [SerializeField] private float overloadUpwardVelocity = 3.5f;

    [Tooltip("Thời gian duy trì đà bật ra (giây).")]
    [Min(0.05f)]
    [SerializeField] private float overloadKnockbackDuration = 0.25f;

    [Header("4. Phản hồi (Tùy chọn, không gán vẫn chạy)")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip blockSound;
    [SerializeField] private AudioClip overloadSound;
    [Range(0f, 1f)]
    [SerializeField] private float soundVolume = 0.9f;
    [SerializeField] private GameObject blockVfxPrefab;
    [SerializeField] private GameObject overloadVfxPrefab;

    private readonly Queue<float> recentBlockTimestamps = new Queue<float>();

    private CharacterController controller;
    private IronStormMovement movement;
    private IronStormCamera cameraScript;
    private WeaponSwitcher switcher;

    private Vector3 configuredLocalScale;
    private bool hasCachedScale;
    private bool isEquipped;
    private bool isLowered = true;
    private float lockRemaining;
    private float knockbackRemaining;
    private Vector3 knockbackVelocity;

    public bool IsLocked => lockRemaining > 0f;
    public float LockRemaining => Mathf.Max(0f, lockRemaining);
    public bool IsEquipped => isEquipped;
    public bool IsLowered => isLowered;
    public bool IsBlocking => isEquipped && !isLowered && !IsLocked && isActiveAndEnabled;
    public float ShieldLeftOffsetX => shieldLeftOffsetX;

    private void CacheConfiguredScaleIfNeeded()
    {
        if (!hasCachedScale)
        {
            configuredLocalScale = transform.localScale;
            hasCachedScale = true;
        }
    }

    private void RestoreConfiguredScale()
    {
        CacheConfiguredScaleIfNeeded();
        transform.localScale = configuredLocalScale;
    }

    private void Awake()
    {
        CacheConfiguredScaleIfNeeded();

        controller = GetComponentInParent<CharacterController>();
        Transform root = controller != null ? controller.transform : transform.root;

        movement = root.GetComponent<IronStormMovement>();
        cameraScript = root.GetComponentInChildren<IronStormCamera>(true);
        switcher = root.GetComponentInChildren<WeaponSwitcher>(true);

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
        }
    }

    private void OnEnable()
    {
        CacheConfiguredScaleIfNeeded();
        isLowered = true;
        ApplyLeftOffsetTransform(instant: true);
    }

    private void OnDisable()
    {
        isLowered = true;
    }

    private void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);

        if (lockRemaining > 0f)
        {
            lockRemaining = Mathf.Max(0f, lockRemaining - dt);
        }

        if (knockbackRemaining > 0f)
        {
            knockbackRemaining = Mathf.Max(0f, knockbackRemaining - dt);
            if (controller != null && controller.enabled)
            {
                controller.Move(knockbackVelocity * dt);
            }
        }

        if (isEquipped && !IsLocked)
        {
            bool isHoldingRightMouse = Mouse.current != null && Mouse.current.rightButton.isPressed;
            isLowered = !isHoldingRightMouse;
            ApplyLeftOffsetTransform(instant: false, dt);
        }

        PruneOldBlockTimestamps(Time.time);
    }

    public void SetEquipped(bool equipped, Transform holder = null)
    {
        CacheConfiguredScaleIfNeeded();

        if (equipped && IsLocked)
        {
            isEquipped = false;
            isLowered = true;
            gameObject.SetActive(false);
            return;
        }

        isEquipped = equipped;
        isLowered = true;

        if (holder != null && transform.parent != holder)
        {
            Vector3 scaleBeforeReparent = configuredLocalScale;
            transform.SetParent(holder, false);
            transform.localScale = scaleBeforeReparent;
        }

        ApplyLeftOffsetTransform(instant: true);
        gameObject.SetActive(equipped);
    }

    public void ApplyLeftOffsetTransform()
    {
        ApplyLeftOffsetTransform(instant: true);
    }

    private void ApplyLeftOffsetTransform(bool instant, float dt = 0f)
    {
        float targetY = shieldPositionOffset.y + (isLowered ? loweredOffsetY : 0f);
        Vector3 targetPos = new Vector3(shieldLeftOffsetX, targetY, shieldPositionOffset.z);

        if (instant || dt <= 0f)
        {
            transform.localPosition = targetPos;
        }
        else
        {
            float t = 1f - Mathf.Exp(-stanceTransitionSpeed * dt);
            transform.localPosition = Vector3.Lerp(transform.localPosition, targetPos, t);
        }

        transform.localRotation = Quaternion.Euler(shieldEulerOffset);
        RestoreConfiguredScale();
    }

    public bool TryBlockIncomingHit(Vector3 hitSourcePosition, float incomingDamage, out float remainingDamage)
    {
        remainingDamage = incomingDamage;
        if (!isEquipped || IsLocked || !isActiveAndEnabled || incomingDamage <= 0f)
        {
            return false;
        }

        if (isLowered)
        {
            float reduction = Mathf.Clamp01(loweredDamageReduction);
            remainingDamage = incomingDamage * (1f - reduction);
            RecordHitAndCheckOverload(hitSourcePosition, shakeIntensity: 0.14f);
            return true;
        }

        Transform refTransform = cameraScript != null ? cameraScript.transform : (controller != null ? controller.transform : transform);
        Vector3 dirToSource = hitSourcePosition - refTransform.position;
        dirToSource.y = 0f;
        Vector3 forward = refTransform.forward;
        forward.y = 0f;

        if (dirToSource.sqrMagnitude > 0.0001f && forward.sqrMagnitude > 0.0001f)
        {
            float angle = Vector3.Angle(forward.normalized, dirToSource.normalized);
            if (angle > blockHalfAngle)
            {
                return false;
            }
        }

        remainingDamage = 0f;
        RecordHitAndCheckOverload(hitSourcePosition, shakeIntensity: 0.25f);
        return true;
    }

    private void RecordHitAndCheckOverload(Vector3 hitSourcePosition, float shakeIntensity)
    {
        float now = Time.time;
        PruneOldBlockTimestamps(now);
        recentBlockTimestamps.Enqueue(now);

        if (cameraScript != null)
        {
            cameraScript.TriggerCameraShake(0.12f, shakeIntensity);
        }

        if (blockVfxPrefab != null)
        {
            Instantiate(blockVfxPrefab, transform.position, Quaternion.identity);
        }

        if (audioSource != null && blockSound != null)
        {
            audioSource.PlayOneShot(blockSound, soundVolume);
        }

        if (recentBlockTimestamps.Count >= overloadHitCount)
        {
            TriggerOverload(hitSourcePosition);
        }
    }

    private void TriggerOverload(Vector3 hitSourcePosition)
    {
        recentBlockTimestamps.Clear();
        lockRemaining = overloadLockDuration;
        isEquipped = false;
        isLowered = true;

        Transform root = controller != null ? controller.transform : transform.root;
        Vector3 pushDir = -root.forward;
        Vector3 fromSource = root.position - hitSourcePosition;
        fromSource.y = 0f;
        if (fromSource.sqrMagnitude > 0.01f)
        {
            pushDir = fromSource.normalized;
        }
        pushDir.y = 0f;

        knockbackVelocity = pushDir * overloadKnockbackSpeed + Vector3.up * overloadUpwardVelocity;
        knockbackRemaining = overloadKnockbackDuration;

        if (movement != null)
        {
            movement.OverrideHorizontalVelocityFromSlide(new Vector3(knockbackVelocity.x, 0f, knockbackVelocity.z));
            movement.SetVerticalVelocity(overloadUpwardVelocity);
        }

        if (cameraScript != null)
        {
            cameraScript.TriggerCameraShake(0.35f, 0.85f);
        }

        if (overloadVfxPrefab != null)
        {
            Instantiate(overloadVfxPrefab, transform.position, Quaternion.identity);
        }

        if (audioSource != null && overloadSound != null)
        {
            audioSource.PlayOneShot(overloadSound, soundVolume);
        }

        if (switcher != null)
        {
            switcher.XuLyKhiKhienQuaTai();
        }
        else
        {
            gameObject.SetActive(false);
        }
    }

    private void PruneOldBlockTimestamps(float now)
    {
        while (recentBlockTimestamps.Count > 0 && (now - recentBlockTimestamps.Peek()) > overloadWindowSeconds)
        {
            recentBlockTimestamps.Dequeue();
        }
    }
}