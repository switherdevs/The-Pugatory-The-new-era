using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(AudioSource))]
public class SemiAutoWeapon : MonoBehaviour, IWeaponAttachmentTarget
{
    [Header("Semi-Auto Config")]
    [SerializeField] private float fireRate = 450f;
    [SerializeField] private bool requireReleaseBeforeNextShot = true;
    [SerializeField] private int maxAmmo = 15;
    private int currentAmmo;
    private int baseMaxAmmo = -1;

    // He so phu kien (do WeaponAttachmentManager day xuong, mac dinh trung tinh)
    private float attachmentRecoilMultiplier = 1f;
    private float attachmentSpreadMultiplier = 1f;
    private float attachmentAdsFovMultiplier = 1f;
    private bool attachmentSuppressMuzzleFlash = false;

    [Header("Ammo & Reserve System")]
    [SerializeField] private int reserveAmmo = 60;
    [SerializeField] private bool infiniteAmmo = false;
    [SerializeField] private float reloadTime = 1.45f;
    [SerializeField] private float emptyReloadTime = 1.95f;

    private bool isReloading = false;
    private float reloadTimer = 0f;
    private float nextFireTime = 0f;
    private bool wasFireHeldLastFrame = false;

    [Header("Pickup & Aim Settings (Hold to Aim)")]
    [Tooltip("Bat de khi nhat sung se ve vi tri (0, 0, 0).")]
    [SerializeField] private bool forceZeroPositionOnPickup = true;
    [SerializeField] private bool resetRotationToZeroOnPickup = false;
    [Tooltip("Neu bat, khi vut hay nhat sung script se giu nguyen localScale setup san va khong thay doi.")]
    [SerializeField] private bool keepSetupScale = false;
    [SerializeField] private bool allowAim = true;
    [SerializeField] private Transform gunTransform;
    [SerializeField] private InputActionReference aimAction;
    [SerializeField] private Vector3 aimLocalPositionOffset = new Vector3(0f, 0.04f, 0.12f);
    [SerializeField] private Vector3 aimLocalEulerOffset = Vector3.zero;
    [SerializeField] private float aimTransitionSpeed = 14f;
    [SerializeField] private float aimMainCameraFov = 45f;
    [SerializeField] private float aimWeaponCameraFov = -1f;
    [SerializeField] private bool cancelAimOnReload = false;

    [Header("Recoil Settings")]
    [SerializeField] private float recoilUp = 2.0f;
    [SerializeField] private float recoilSide = 0.6f;
    [Tooltip("Do sung hat len theo truc Y khi ban.")]
    [SerializeField] private float gunLiftY = 0.015f;
    [Tooltip("Do sung giat lui theo truc Z khi ban.")]
    [SerializeField] private float gunKickbackZ = -0.04f;
    [Tooltip("Goc ngoc nong sung len (truc X) khi ban.")]
    [SerializeField] private float gunPitchUpAngle = -4.5f;
    [SerializeField] private float gunRecoilReturnSpeed = 18f;
    [Range(0f, 1f)]
    [SerializeField] private float aimRecoilMultiplier = 0.55f;

    [Header("Crosshair Spread Settings")]
    [SerializeField] private float spreadForce = 8f;

    [Header("References")]
    [SerializeField] private GameObject bulletPrefab;
    [SerializeField] private Transform firePoint;
    [SerializeField] private GameObject muzzleFlashPrefab;

    [Header("Audio Settings")]
    [SerializeField] private AudioClip shootAudioClip;
    [Range(0f, 1f)]
    [SerializeField] private float shootVolume = 0.75f;
    [SerializeField] private float banKinhTiengSung = 19f;

    [SerializeField] private AudioClip reloadAudioClip;
    [Range(0f, 1f)]
    [SerializeField] private float reloadVolume = 0.4f;

    [SerializeField] private bool hienThiVongTronAmThanh = true;
    [SerializeField] private Color mauVongTronTiengSung = new Color(1f, 0.65f, 0.15f, 0.9f);
    [SerializeField][Range(16, 128)] private int soDoanVongTron = 48;

    [Header("Reload Animation (Xoay Truc X)")]
    [Tooltip("Goc xoay truc X khi dang hoi dan va giu nguyen goc nay den khi hoi dan xong.")]
    [SerializeField] private float reloadTiltXAngle = 30f;
    [SerializeField] private float reloadTransitionSpeed = 10f;

    [Header("Input Action References")]
    [SerializeField] private InputActionReference fireAction;
    [SerializeField] private InputActionReference reloadAction;

    private AudioSource audioSource;
    private CrosshairController crosshairUI;
    private IronStormCamera cameraRecoilRef;
    private PlayerAimAndLean aimAndLeanRef;
    private WeaponSwitcher weaponSwitcherRef;

    private Vector3 baseHeldLocalPosition;
    private Quaternion baseHeldLocalRotation;
    private Vector3 _setupLocalScale = Vector3.one;
    private bool _hasCachedSetupScale = false;
    private bool hasCachedBaseTransform = false;
    private float currentXOffset = 0f;
    private Vector3 _currentRecoilPosOffset = Vector3.zero;
    private Vector3 _currentRecoilEulerOffset = Vector3.zero;
    private bool isAiming = false;

    public int CurrentAmmo => currentAmmo;
    public int MaxAmmo => maxAmmo;
    public int ReserveAmmo => reserveAmmo;
    public bool InfiniteAmmo
    {
        get => infiniteAmmo;
        set
        {
            infiniteAmmo = value;
            if (infiniteAmmo && maxAmmo > 0 && currentAmmo < maxAmmo)
            {
                currentAmmo = maxAmmo;
            }
        }
    }
    public bool IsReloading => isReloading;
    public bool IsAiming => isAiming;
    public bool KeepSetupScale
    {
        get => keepSetupScale;
        set
        {
            keepSetupScale = value;
            if (keepSetupScale)
            {
                CacheSetupScaleIfNeeded(force: false);
                ApplySetupScaleIfNeeded();
            }
        }
    }
    public string FireModeLabel => "SEMI";

    private Transform ActiveGunTransform => gunTransform != null ? gunTransform : transform;

    private void CacheSetupScaleIfNeeded(bool force)
    {
        Transform target = ActiveGunTransform;
        if (target == null) return;

        if (!_hasCachedSetupScale || force)
        {
            _setupLocalScale = target.localScale;
            _hasCachedSetupScale = true;
        }
    }

    private void ApplySetupScaleIfNeeded()
    {
        if (!keepSetupScale) return;
        CacheSetupScaleIfNeeded(force: false);

        Transform target = ActiveGunTransform;
        if (target != null && _hasCachedSetupScale && target.localScale != _setupLocalScale)
        {
            target.localScale = _setupLocalScale;
        }
    }

    private void Awake()
    {
        currentAmmo = maxAmmo;
        EnsureReferences();
        CacheSetupScaleIfNeeded(force: true);
        ApplySetupScaleIfNeeded();
        CacheBaseHeldTransform(force: true, snapToZeroIfEquipped: true);
    }

    private void OnEnable()
    {
        nextFireTime = 0f;
        isReloading = false;
        wasFireHeldLastFrame = false;
        isAiming = false;
        currentXOffset = 0f;
        _currentRecoilPosOffset = Vector3.zero;
        _currentRecoilEulerOffset = Vector3.zero;

        EnableAction(fireAction);
        EnableAction(reloadAction);
        EnableAction(aimAction);

        EnsureReferences();
        CacheSetupScaleIfNeeded(force: false);
        ApplySetupScaleIfNeeded();
        CacheBaseHeldTransform(force: false, snapToZeroIfEquipped: true);
    }

    private void OnDisable()
    {
        currentXOffset = 0f;
        ApplySetupScaleIfNeeded();
        ClearAimState(snapToBase: false);
    }

    private void OnTransformParentChanged()
    {
        EnsureReferences();
        ApplySetupScaleIfNeeded();

        if (!IsEquippedByPlayer())
        {
            hasCachedBaseTransform = false;
            ClearAimState(snapToBase: false);
            return;
        }
        CacheBaseHeldTransform(force: true, snapToZeroIfEquipped: true);
    }

    private static void EnableAction(InputActionReference actionRef)
    {
        if (actionRef != null && actionRef.action != null && !actionRef.action.enabled)
        {
            actionRef.action.Enable();
        }
    }

    private void Start()
    {
        if (currentAmmo <= 0 && maxAmmo > 0)
        {
            currentAmmo = maxAmmo;
        }

        EnsureReferences();
        CacheSetupScaleIfNeeded(force: false);
        ApplySetupScaleIfNeeded();
        CacheBaseHeldTransform(force: false, snapToZeroIfEquipped: true);

        audioSource = GetComponent<AudioSource>();
        if (Camera.main != null)
        {
            cameraRecoilRef = Camera.main.GetComponent<IronStormCamera>();
        }

        EnableAction(fireAction);
        EnableAction(reloadAction);
        EnableAction(aimAction);
    }

    private void EnsureReferences()
    {
        if (gunTransform == null) gunTransform = transform;
        if (firePoint == null) firePoint = ActiveGunTransform;
        if (weaponSwitcherRef == null) weaponSwitcherRef = GetComponentInParent<WeaponSwitcher>();
        if (aimAndLeanRef == null)
        {
            aimAndLeanRef = GetComponentInParent<PlayerAimAndLean>() ?? FindFirstObjectByType<PlayerAimAndLean>();
        }
        if (crosshairUI == null)
        {
            crosshairUI = FindFirstObjectByType<CrosshairController>();
        }
    }

    private void CacheBaseHeldTransform(bool force, bool snapToZeroIfEquipped)
    {
        Transform target = ActiveGunTransform;
        if (target == null) return;

        CacheSetupScaleIfNeeded(force: false);

        if (snapToZeroIfEquipped && IsEquippedByPlayer())
        {
            if (forceZeroPositionOnPickup)
            {
                target.localPosition = Vector3.zero;
            }
            if (resetRotationToZeroOnPickup)
            {
                target.localRotation = Quaternion.identity;
            }
        }

        if (!hasCachedBaseTransform || force)
        {
            baseHeldLocalPosition = target.localPosition;
            baseHeldLocalRotation = target.localRotation;
            hasCachedBaseTransform = true;
        }

        ApplySetupScaleIfNeeded();
    }

    public void SyncEquippedTransform(Vector3 equippedLocalPos, Quaternion equippedLocalRot)
    {
        EnsureReferences();
        CacheSetupScaleIfNeeded(force: false);

        Transform target = ActiveGunTransform;
        Vector3 finalPos = forceZeroPositionOnPickup ? Vector3.zero : equippedLocalPos;
        Quaternion finalRot = resetRotationToZeroOnPickup ? Quaternion.identity : equippedLocalRot;

        target.localPosition = finalPos;
        target.localRotation = finalRot;
        ApplySetupScaleIfNeeded();

        baseHeldLocalPosition = finalPos;
        baseHeldLocalRotation = finalRot;
        hasCachedBaseTransform = true;
        currentXOffset = 0f;
        _currentRecoilPosOffset = Vector3.zero;
        _currentRecoilEulerOffset = Vector3.zero;
        isAiming = false;
    }

    public void AddReserveAmmo(int amount)
    {
        reserveAmmo += Mathf.Max(0, amount);
    }

    private bool IsEquippedByPlayer()
    {
        if (!gameObject.activeInHierarchy || !enabled) return false;
        if (weaponSwitcherRef != null && weaponSwitcherRef.IsWeaponDropped(gameObject)) return false;
        if (transform.parent == null) return false;
        return GetComponentInParent<CharacterController>() != null || weaponSwitcherRef != null;
    }

    private bool HasEquippedShield()
    {
        if (weaponSwitcherRef != null)
        {
            PlayerShield switcherShield = weaponSwitcherRef.CurrentShieldWeapon;
            if (switcherShield != null && switcherShield.IsEquipped && !switcherShield.IsLocked)
            {
                return true;
            }

            Transform holder = weaponSwitcherRef.HolderTransform;
            if (holder != null)
            {
                PlayerShield[] holderShields = holder.GetComponentsInChildren<PlayerShield>(true);
                for (int i = 0; i < holderShields.Length; i++)
                {
                    PlayerShield s = holderShields[i];
                    if (s != null && s.IsEquipped && !s.IsLocked)
                    {
                        return true;
                    }
                }
            }
        }

        Transform root = transform.root;
        if (root != null)
        {
            PlayerShield[] rootShields = root.GetComponentsInChildren<PlayerShield>(true);
            for (int i = 0; i < rootShields.Length; i++)
            {
                PlayerShield s = rootShields[i];
                if (s != null && s.IsEquipped && !s.IsLocked)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool ReadAimHoldInput()
    {
        if (!allowAim || HasEquippedShield()) return false;

        if (aimAction != null && aimAction.action != null && aimAction.action.IsPressed())
        {
            return true;
        }

        if (Mouse.current != null && Mouse.current.rightButton.isPressed)
        {
            return true;
        }

        if (aimAndLeanRef != null && aimAndLeanRef.enabled && aimAndLeanRef.IsAiming)
        {
            return true;
        }

        return false;
    }

    private bool ReadSemiFireTriggered()
    {
        bool actionPressed = fireAction != null && fireAction.action != null && fireAction.action.IsPressed();
        bool actionTriggered = fireAction != null && fireAction.action != null && fireAction.action.WasPressedThisFrame();
        bool mousePressed = Mouse.current != null && Mouse.current.leftButton.isPressed;
        bool mouseTriggered = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

        bool isHeldNow = actionPressed || mousePressed;
        bool triggeredThisFrame = actionTriggered || mouseTriggered;

        if (!requireReleaseBeforeNextShot)
        {
            wasFireHeldLastFrame = isHeldNow;
            return triggeredThisFrame;
        }

        bool canFire = triggeredThisFrame || (!wasFireHeldLastFrame && isHeldNow);
        wasFireHeldLastFrame = isHeldNow;
        return canFire;
    }

    private bool ReadReloadTriggered()
    {
        bool actionReload = reloadAction != null && reloadAction.action != null && reloadAction.action.WasPressedThisFrame();
        bool keyReload = Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
        return actionReload || keyReload;
    }

    private void ClearAimState(bool snapToBase)
    {
        isAiming = false;

        if (cameraRecoilRef == null && Camera.main != null)
        {
            cameraRecoilRef = Camera.main.GetComponent<IronStormCamera>();
        }
        if (cameraRecoilRef != null)
        {
            cameraRecoilRef.ClearAimFovOverride();
        }

        if (snapToBase && hasCachedBaseTransform)
        {
            Transform target = ActiveGunTransform;
            target.localPosition = baseHeldLocalPosition;
            target.localRotation = baseHeldLocalRotation;
            ApplySetupScaleIfNeeded();
        }
    }

    private void Update()
    {
        EnsureReferences();
        ApplySetupScaleIfNeeded();

        if (!IsEquippedByPlayer())
        {
            isReloading = false;
            wasFireHeldLastFrame = false;
            currentXOffset = 0f;
            ClearAimState(snapToBase: false);
            return;
        }

        if (AttachmentMenuGate.IsOpen || SquadWheelChatUI.IsOpen)
        {
            wasFireHeldLastFrame = false;
            ClearAimState(snapToBase: false);
            return;
        }

        CacheBaseHeldTransform(force: false, snapToZeroIfEquipped: false);

        float dt = Time.deltaTime;
        bool shieldEquipped = HasEquippedShield();
        bool wantsAim = shieldEquipped ? false : ReadAimHoldInput();
        if (cancelAimOnReload && isReloading)
        {
            wantsAim = false;
        }

        if (shieldEquipped && isAiming)
        {
            ClearAimState(snapToBase: true);
        }
        else
        {
            isAiming = wantsAim;
        }

        if (cameraRecoilRef == null && Camera.main != null)
        {
            cameraRecoilRef = Camera.main.GetComponent<IronStormCamera>();
        }
        if (cameraRecoilRef != null)
        {
            if (isAiming && !shieldEquipped)
            {
                cameraRecoilRef.SetAimFovOverride(aimMainCameraFov * attachmentAdsFovMultiplier, aimWeaponCameraFov);
            }
            else
            {
                cameraRecoilRef.ClearAimFovOverride();
            }
        }

        if (isReloading)
        {
            reloadTimer -= dt;
            currentXOffset = Mathf.Lerp(currentXOffset, reloadTiltXAngle, reloadTransitionSpeed * dt);

            if (reloadTimer <= 0f)
            {
                CompleteReload();
            }
            return;
        }

        currentXOffset = Mathf.Lerp(currentXOffset, 0f, reloadTransitionSpeed * dt);

        if (ReadReloadTriggered() && !isReloading && currentAmmo < maxAmmo)
        {
            if (!infiniteAmmo && reserveAmmo <= 0)
            {
                return;
            }

            StartReload();
            return;
        }

        if (ReadSemiFireTriggered() && Time.time >= nextFireTime)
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

    private void LateUpdate()
    {
        if (!IsEquippedByPlayer() || !hasCachedBaseTransform)
        {
            ApplySetupScaleIfNeeded();
            return;
        }

        if (HasEquippedShield() && isAiming)
        {
            ClearAimState(snapToBase: true);
        }

        Transform target = ActiveGunTransform;
        float dt = Time.deltaTime;

        float returnLerp = 1f - Mathf.Exp(-Mathf.Max(1f, gunRecoilReturnSpeed) * dt);
        _currentRecoilPosOffset = Vector3.Lerp(_currentRecoilPosOffset, Vector3.zero, returnLerp);
        _currentRecoilEulerOffset = Vector3.Lerp(_currentRecoilEulerOffset, Vector3.zero, returnLerp);

        if (!isReloading)
        {
            float aimLerp = 1f - Mathf.Exp(-aimTransitionSpeed * dt);
            Vector3 desiredPos = baseHeldLocalPosition + _currentRecoilPosOffset;
            Quaternion desiredRot = baseHeldLocalRotation;

            if (isAiming)
            {
                desiredPos += aimLocalPositionOffset;
                desiredRot = desiredRot * Quaternion.Euler(aimLocalEulerOffset);
            }

            target.localPosition = Vector3.Lerp(target.localPosition, desiredPos, aimLerp);
            Quaternion blendedRot = Quaternion.Slerp(target.localRotation, desiredRot, aimLerp);
            target.localRotation = blendedRot * Quaternion.Euler(currentXOffset + _currentRecoilEulerOffset.x, _currentRecoilEulerOffset.y, 0f);
        }
        else
        {
            Quaternion blendedRot = Quaternion.Slerp(target.localRotation, baseHeldLocalRotation, 1f - Mathf.Exp(-reloadTransitionSpeed * dt));
            target.localRotation = blendedRot * Quaternion.Euler(currentXOffset, 0f, 0f);
        }

        ApplySetupScaleIfNeeded();
    }

    private Vector2 GetCrosshairScreenPoint()
    {
        if (crosshairUI != null)
        {
            RectTransform rt = crosshairUI.GetComponent<RectTransform>();
            if (rt != null)
            {
                Canvas parentCanvas = crosshairUI.GetComponentInParent<Canvas>();
                Camera uiCam = (parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                    ? parentCanvas.worldCamera
                    : null;
                return RectTransformUtility.WorldToScreenPoint(uiCam, rt.position);
            }
        }

        return new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
    }

    private void Shoot()
    {
        if (!IsEquippedByPlayer()) return;

        PlayerAttackSignal.Notify();
        EnemyNoiseBus.Emit(firePoint != null ? firePoint.position : transform.position,
            attachmentSuppressMuzzleFlash ? 8f : 28f, NoiseKind.Gunshot, transform, attachmentSuppressMuzzleFlash);
        if (!attachmentSuppressMuzzleFlash) EnemyStealthSensor.NotifyPlayerExposed(3f);
        currentAmmo--;

        float recoilMultiplier = (isAiming ? aimRecoilMultiplier : 1f) * attachmentRecoilMultiplier;
        if (cameraRecoilRef != null)
        {
            cameraRecoilRef.AddRecoil(recoilUp * recoilMultiplier, recoilSide * recoilMultiplier);
        }

        float sideKick = UnityEngine.Random.Range(-1f, 1f) * (recoilSide * 0.015f) * recoilMultiplier;
        _currentRecoilPosOffset += new Vector3(sideKick, gunLiftY * recoilMultiplier, gunKickbackZ * recoilMultiplier);
        _currentRecoilEulerOffset += new Vector3(gunPitchUpAngle * recoilMultiplier, sideKick * 25f, 0f);

        if (crosshairUI != null)
        {
            crosshairUI.SpreadCrosshair(spreadForce * attachmentSpreadMultiplier);
        }

        if (bulletPrefab != null && firePoint != null)
        {
            Camera cam = Camera.main;
            Vector2 screenPt = GetCrosshairScreenPoint();
            Ray ray = cam != null
                ? cam.ScreenPointToRay(screenPt)
                : new Ray(firePoint.position, firePoint.forward);

            Vector3 targetPoint = Physics.Raycast(ray, out RaycastHit hit, 1000f)
                ? hit.point
                : ray.GetPoint(1000f);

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
        attachmentAdsFovMultiplier = Mathf.Clamp(modifiers.adsFovMultiplier, 0.3f, 1f);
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

        if (cancelAimOnReload)
        {
            ClearAimState(snapToBase: false);
        }

        float chosenDuration = currentAmmo > 0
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