using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(AudioSource))]
public class WeaponSystem : MonoBehaviour, IWeaponAttachmentTarget
{
    public enum WeaponType { SemiAuto, FullAuto }

    [Header("Weapon Config")]
    [Tooltip("Chọn chế độ bắn riêng cho khẩu súng này: SemiAuto (nhấp từng viên) hoặc FullAuto (giữ để bắn liên thanh).")]
    [SerializeField] private WeaponType weaponType = WeaponType.FullAuto;

    [Tooltip("Cho phép chuyển đổi chế độ bắn (SemiAuto / FullAuto) trên khẩu súng này.")]
    [SerializeField] private bool canSwitchWeaponMode = true;

    [Tooltip("Tốc độ bắn (số viên đạn mỗi phút).")]
    [SerializeField] private float fireRate = 600f;

    [Tooltip("Số lượng đạn tối đa trong một băng.")]
    [SerializeField] private int maxAmmo = 30;
    private int currentAmmo;
    private int baseMaxAmmo = -1;

    // He so phu kien (do WeaponAttachmentManager day xuong, mac dinh trung tinh)
    private float attachmentRecoilMultiplier = 1f;
    private float attachmentSpreadMultiplier = 1f;
    private bool attachmentSuppressMuzzleFlash = false;

    [Header("Ammo & Reserve System (Hệ thống đạn dự phòng)")]
    [Tooltip("Số lượng đạn dự phòng hiện tại.")]
    [SerializeField] private int reserveAmmo = 90;

    [Tooltip("Bật chế độ vô hạn đạn: Súng sẽ tự động nạp đầy liên tục mà không cần tiêu hao đạn dự phòng.")]
    [SerializeField] private bool infiniteAmmo = false;

    [Tooltip("Thời gian thay đạn khi VẪN CÒN đạn trong băng (giây - nhanh hơn).")]
    [SerializeField] private float reloadTime = 1.75f;

    [Tooltip("Thời gian thay đạn khi ĐÃ HẾT SẠCH đạn trong băng (giây - lâu hơn chút).")]
    [SerializeField] private float emptyReloadTime = 2.35f;

    private bool isReloading = false;
    private float reloadTimer = 0f;
    private float nextFireTime = 0f;

    [Header("Recoil Settings (Độ giật súng)")]
    [Tooltip("Độ giật hướng lên trên mỗi khi bắn.")]
    [SerializeField] private float recoilUp = 1.5f;

    [Tooltip("Độ giật sang trái/phải ngẫu nhiên mỗi khi bắn.")]
    [SerializeField] private float recoilSide = 0.5f;

    [Tooltip("Hệ số nhân độ giật khi đang Aim (0.5 = giảm 50% độ giật).")]
    [Range(0f, 1f)]
    [SerializeField] private float aimRecoilMultiplier = 0.5f;

    [Header("Crosshair Spread Settings")]
    [Tooltip("Lực bung tâm ngắm mỗi khi bắn một viên đạn.")]
    [SerializeField] private float spreadForce = 5f;
    private CrosshairController crosshairUI;

    [Header("References")]
    [Tooltip("Prefab của viên đạn.")]
    [SerializeField] private GameObject bulletPrefab;

    [Tooltip("Điểm xuất phát đạn (Nòng súng).")]
    [SerializeField] private Transform firePoint;

    [Tooltip("Hiệu ứng lóe lửa khi bắn.")]
    [SerializeField] private GameObject muzzleFlashPrefab;

    [Header("Audio Settings")]
    [SerializeField] private AudioClip shootAudioClip;
    [Range(0f, 1f)]
    [SerializeField] private float shootVolume = 0.85f;
    [SerializeField] private float banKinhTiengSung = 24f;

    [SerializeField] private AudioClip reloadAudioClip;
    [Range(0f, 1f)]
    [SerializeField] private float reloadVolume = 0.45f;

    [SerializeField] private bool hienThiVongTronAmThanh = true;
    [SerializeField] private Color mauVongTronTiengSung = new Color(1f, 0.55f, 0.1f, 0.9f);
    [SerializeField][Range(16, 128)] private int soDoanVongTron = 48;

    private AudioSource audioSource;
    private IronStormCamera cameraRecoilRef;
    private PlayerAimAndLean aimAndLeanRef;

    [Header("Reload Animation (Nghiêng súng theo trục Z)")]
    [SerializeField] private float reloadTiltZAngle = 30f;
    [SerializeField] private float reloadTransitionSpeed = 10f;

    private Quaternion originalLocalRotation;
    private float currentZOffset = 0f;

    [Header("Input Action References")]
    [SerializeField] private InputActionReference fireAction;
    [SerializeField] private InputActionReference reloadAction;
    [SerializeField] private InputActionReference switchFireModeAction;

    public int CurrentAmmo => currentAmmo;
    public int MaxAmmo => maxAmmo;
    public int ReserveAmmo => reserveAmmo;
    public WeaponType CurrentWeaponType => weaponType;
    public bool CanSwitchWeaponMode => canSwitchWeaponMode;

    private void Awake()
    {
        currentAmmo = maxAmmo;
        originalLocalRotation = transform.localRotation;
    }

    private void OnEnable()
    {
        nextFireTime = 0f;
        isReloading = false;

        EnableAction(fireAction);
        EnableAction(reloadAction);
        EnableAction(switchFireModeAction);
    }

    private static void EnableAction(InputActionReference actionRef)
    {
        if (actionRef != null && actionRef.action != null && !actionRef.action.enabled)
        {
            actionRef.action.Enable();
        }
    }

    public void SyncEquippedTransform(Vector3 equippedLocalPos, Quaternion equippedLocalRot)
    {
        transform.localPosition = equippedLocalPos;
        transform.localRotation = equippedLocalRot;
        originalLocalRotation = equippedLocalRot;
        currentZOffset = 0f;
    }

    public void SetWeaponType(WeaponType newType)
    {
        weaponType = newType;
    }

    public void SetCanSwitchWeaponMode(bool allowed)
    {
        canSwitchWeaponMode = allowed;
    }

    private bool IsEquippedByPlayer()
    {
        if (!gameObject.activeInHierarchy || !enabled) return false;
        if (transform.parent == null) return false;
        return GetComponentInParent<CharacterController>() != null || GetComponentInParent<WeaponSwitcher>() != null;
    }

    private bool IsCurrentlyAiming()
    {
        if (SquadWheelChatUI.IsOpen) return false;
        if (aimAndLeanRef == null)
        {
            aimAndLeanRef = GetComponentInParent<PlayerAimAndLean>();
            if (aimAndLeanRef == null)
            {
                aimAndLeanRef = FindFirstObjectByType<PlayerAimAndLean>();
            }
        }

        if (aimAndLeanRef != null && aimAndLeanRef.enabled)
        {
            return aimAndLeanRef.IsAiming;
        }

        return Mouse.current != null && Mouse.current.rightButton.isPressed;
    }

    private bool ReadFireInputForCurrentMode()
    {
        if (SquadWheelChatUI.IsOpen) return false;
        bool actionPressed = fireAction != null && fireAction.action != null && fireAction.action.IsPressed();
        bool actionTriggered = fireAction != null && fireAction.action != null && fireAction.action.WasPressedThisFrame();
        bool mousePressed = Mouse.current != null && Mouse.current.leftButton.isPressed;
        bool mouseTriggered = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

        if (weaponType == WeaponType.FullAuto)
        {
            return actionPressed || mousePressed;
        }

        return actionTriggered || mouseTriggered;
    }

    private bool ReadReloadTriggered()
    {
        bool actionReload = reloadAction != null && reloadAction.action != null && reloadAction.action.WasPressedThisFrame();
        bool keyReload = Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
        return actionReload || keyReload;
    }

    private bool ReadSwitchModeTriggered()
    {
        return switchFireModeAction != null &&
               switchFireModeAction.action != null &&
               switchFireModeAction.action.WasPressedThisFrame();
    }

    public bool TryToggleWeaponMode()
    {
        if (!canSwitchWeaponMode) return false;

        weaponType = (weaponType == WeaponType.FullAuto) ? WeaponType.SemiAuto : WeaponType.FullAuto;
        return true;
    }

    public void ToggleWeaponMode()
    {
        TryToggleWeaponMode();
    }

    public void AddReserveAmmo(int amount)
    {
        reserveAmmo += Mathf.Max(0, amount);
    }

    private void Start()
    {
        if (currentAmmo <= 0 && maxAmmo > 0)
        {
            currentAmmo = maxAmmo;
        }
        originalLocalRotation = transform.localRotation;
        audioSource = GetComponent<AudioSource>();

        if (Camera.main != null)
        {
            cameraRecoilRef = Camera.main.GetComponent<IronStormCamera>();
        }

        aimAndLeanRef = GetComponentInParent<PlayerAimAndLean>();
        if (aimAndLeanRef == null)
        {
            aimAndLeanRef = FindFirstObjectByType<PlayerAimAndLean>();
        }

        crosshairUI = FindFirstObjectByType<CrosshairController>();

        EnableAction(fireAction);
        EnableAction(reloadAction);
        EnableAction(switchFireModeAction);
    }

    private void Update()
    {
        if (!IsEquippedByPlayer())
        {
            isReloading = false;
            return;
        }

        if (AttachmentMenuGate.IsOpen || SquadWheelChatUI.IsOpen)
        {
            return;
        }

        if (isReloading)
        {
            reloadTimer -= Time.deltaTime;
            currentZOffset = Mathf.Lerp(currentZOffset, reloadTiltZAngle, reloadTransitionSpeed * Time.deltaTime);

            if (reloadTimer <= 0f)
            {
                CompleteReload();
            }

            ApplyRotation();
            return;
        }
        else
        {
            currentZOffset = Mathf.Lerp(currentZOffset, 0f, reloadTransitionSpeed * Time.deltaTime);
        }

        ApplyRotation();

        if (ReadSwitchModeTriggered())
        {
            TryToggleWeaponMode();
        }

        if (ReadReloadTriggered() && !isReloading && currentAmmo < maxAmmo)
        {
            if (!infiniteAmmo && reserveAmmo <= 0)
            {
                return;
            }

            StartReload();
            return;
        }

        bool isFiringInput = ReadFireInputForCurrentMode();

        if (isFiringInput && Time.time >= nextFireTime)
        {
            if (currentAmmo > 0)
            {
                Shoot();
                nextFireTime = Time.time + (60f / Mathf.Max(1f, fireRate));
            }
            else
            {
                if (infiniteAmmo || reserveAmmo > 0)
                {
                    StartReload();
                }
            }
        }
    }

    private void ApplyRotation()
    {
        Quaternion reloadTiltRotation = Quaternion.Euler(0f, 0f, currentZOffset);
        transform.localRotation = originalLocalRotation * reloadTiltRotation;
    }

    private void Shoot()
    {
        if (!IsEquippedByPlayer()) return;

        PlayerAttackSignal.Notify();
        EnemyNoiseBus.Emit(firePoint != null ? firePoint.position : transform.position,
            attachmentSuppressMuzzleFlash ? 8f : 28f, NoiseKind.Gunshot, transform, attachmentSuppressMuzzleFlash);
        if (!attachmentSuppressMuzzleFlash) EnemyStealthSensor.NotifyPlayerExposed(3f);
        currentAmmo--;

        float recoilMultiplier = (IsCurrentlyAiming() ? aimRecoilMultiplier : 1f) * attachmentRecoilMultiplier;
        float appliedRecoilUp = recoilUp * recoilMultiplier;
        float appliedRecoilSide = recoilSide * recoilMultiplier;

        if (cameraRecoilRef != null)
        {
            cameraRecoilRef.AddRecoil(appliedRecoilUp, appliedRecoilSide);
        }

        if (crosshairUI != null)
        {
            crosshairUI.SpreadCrosshair(spreadForce * attachmentSpreadMultiplier);
        }

        if (bulletPrefab != null && firePoint != null)
        {
            Vector3 targetPoint;
            Ray ray = Camera.main != null
                ? Camera.main.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))
                : new Ray(firePoint.position, firePoint.forward);

            if (Physics.Raycast(ray, out RaycastHit hit, 1000f))
            {
                targetPoint = hit.point;
            }
            else
            {
                targetPoint = ray.GetPoint(1000f);
            }

            Vector3 shootDir = (targetPoint - firePoint.position).normalized;
            Quaternion shootRot = Quaternion.LookRotation(shootDir, Vector3.up);
            Instantiate(bulletPrefab, firePoint.position, shootRot);
        }

        if (muzzleFlashPrefab != null && firePoint != null && !attachmentSuppressMuzzleFlash)
        {
            Instantiate(muzzleFlashPrefab, firePoint.position, firePoint.rotation, firePoint);
        }

        if (audioSource != null && shootAudioClip != null)
        {
            audioSource.PlayOneShot(shootAudioClip, shootVolume);
        }
    }

    /// <summary>Nhan bo he so phu kien tu WeaponAttachmentManager va ap dung ngay lap tuc.</summary>
    public void ApplyAttachmentModifiers(AttachmentModifiers modifiers)
    {
        if (baseMaxAmmo < 0)
        {
            baseMaxAmmo = maxAmmo;
        }

        attachmentRecoilMultiplier = Mathf.Clamp(modifiers.recoilMultiplier, 0.05f, 2f);
        attachmentSpreadMultiplier = Mathf.Clamp(modifiers.spreadMultiplier, 0.05f, 2f);
        attachmentSuppressMuzzleFlash = modifiers.suppressMuzzleFlash;

        int newMaxAmmo = Mathf.Max(1, baseMaxAmmo + Mathf.Max(0, modifiers.bonusAmmoCapacity));
        if (newMaxAmmo != maxAmmo)
        {
            int delta = newMaxAmmo - maxAmmo;
            maxAmmo = newMaxAmmo;
            if (delta > 0)
            {
                currentAmmo = Mathf.Min(maxAmmo, currentAmmo + delta);
            }
            else
            {
                currentAmmo = Mathf.Clamp(currentAmmo, 0, maxAmmo);
            }
        }
    }

    private void StartReload()
    {
        if (isReloading) return;

        bool hasAmmoInMag = currentAmmo > 0;
        float chosenDuration = hasAmmoInMag
            ? Mathf.Max(0.05f, reloadTime)
            : Mathf.Max(0.05f, emptyReloadTime);

        isReloading = true;
        reloadTimer = chosenDuration;

        if (audioSource != null && reloadAudioClip != null)
        {
            audioSource.Stop();
            audioSource.PlayOneShot(reloadAudioClip, reloadVolume);
        }
    }

    private void CompleteReload()
    {
        if (infiniteAmmo)
        {
            currentAmmo = maxAmmo;
        }
        else
        {
            int ammoNeeded = maxAmmo - currentAmmo;

            if (reserveAmmo >= ammoNeeded)
            {
                reserveAmmo -= ammoNeeded;
                currentAmmo = maxAmmo;
            }
            else
            {
                currentAmmo += reserveAmmo;
                reserveAmmo = 0;
            }
        }

        isReloading = false;
    }

    private void OnDrawGizmosSelected()
    {
        if (!hienThiVongTronAmThanh || banKinhTiengSung <= 0f) return;
        Vector3 tam = firePoint != null ? firePoint.position : transform.position;
        VeVongTron(tam, banKinhTiengSung, mauVongTronTiengSung);
    }

    private void VeVongTron(Vector3 tam, float banKinh, Color mau)
    {
        int segs = Mathf.Max(16, soDoanVongTron);
        Gizmos.color = mau;
        float buocGoc = (Mathf.PI * 2f) / segs;
        Vector3 diemTruoc = tam + new Vector3(banKinh, 0f, 0f);
        for (int i = 1; i <= segs; i++)
        {
            float goc = buocGoc * i;
            Vector3 diemTiep = tam + new Vector3(Mathf.Cos(goc) * banKinh, 0f, Mathf.Sin(goc) * banKinh);
            Gizmos.DrawLine(diemTruoc, diemTiep);
            diemTruoc = diemTiep;
        }
    }
}