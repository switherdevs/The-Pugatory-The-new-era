using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(AudioSource))]
public class SemiAutoWeapon : MonoBehaviour
{
    [Header("Semi-Auto Config")]
    [SerializeField] private float fireRate = 450f;
    [SerializeField] private bool requireReleaseBeforeNextShot = true;
    [SerializeField] private int maxAmmo = 15;
    private int currentAmmo;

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
    [SerializeField] private bool forceZeroPositionOnPickup = true;
    [SerializeField] private bool resetRotationToZeroOnPickup = false;
    [SerializeField] private bool allowAim = true;
    [SerializeField] private Transform gunTransform;
    [SerializeField] private InputActionReference aimAction;
    [SerializeField] private Vector3 aimLocalPositionOffset = new Vector3(0f, 0.04f, 0.12f);
    [SerializeField] private Vector3 aimLocalEulerOffset = Vector3.zero;
    [SerializeField] private float aimTransitionSpeed = 14f;
    [SerializeField] private float aimMainCameraFov = 45f;
    [SerializeField] private float aimWeaponCameraFov = -1f;
    [SerializeField] private bool cancelAimOnReload = true;

    [Header("Recoil Settings")]
    [SerializeField] private float recoilUp = 2.0f;
    [SerializeField] private float recoilSide = 0.6f;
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
    [SerializeField] private float shootVolume = 1.0f;

    [SerializeField] private AudioClip reloadAudioClip;
    [Range(0f, 1f)]
    [SerializeField] private float reloadVolume = 1.0f;

    [Header("Reload Animation")]
    [SerializeField] private float reloadTiltZAngle = 30f;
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
    private bool hasCachedBaseTransform = false;
    private float currentZOffset = 0f;
    private bool isAiming = false;

    public int CurrentAmmo => currentAmmo;
    public int MaxAmmo => maxAmmo;
    public int ReserveAmmo => reserveAmmo;
    public bool IsAiming => isAiming;
    public string FireModeLabel => "SEMI";

    private Transform ActiveGunTransform => gunTransform != null ? gunTransform : transform;

    private void Awake()
    {
        currentAmmo = maxAmmo;
        EnsureReferences();
        CacheBaseHeldTransform(force: true, snapToZeroIfEquipped: true);
    }

    private void OnEnable()
    {
        nextFireTime = 0f;
        isReloading = false;
        wasFireHeldLastFrame = false;
        isAiming = false;

        EnableAction(fireAction);
        EnableAction(reloadAction);
        EnableAction(aimAction);

        EnsureReferences();
        CacheBaseHeldTransform(force: false, snapToZeroIfEquipped: true);
    }

    private void OnDisable()
    {
        ClearAimState(snapToBase: true);
    }

    private void OnTransformParentChanged()
    {
        EnsureReferences();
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
    }

    public void SyncEquippedTransform(Vector3 equippedLocalPos, Quaternion equippedLocalRot)
    {
        EnsureReferences();
        Transform target = ActiveGunTransform;
        Vector3 finalPos = forceZeroPositionOnPickup ? Vector3.zero : equippedLocalPos;
        Quaternion finalRot = resetRotationToZeroOnPickup ? Quaternion.identity : equippedLocalRot;

        target.localPosition = finalPos;
        target.localRotation = finalRot;
        baseHeldLocalPosition = finalPos;
        baseHeldLocalRotation = finalRot;
        hasCachedBaseTransform = true;
        currentZOffset = 0f;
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

    private bool ReadAimHoldInput()
    {
        if (!allowAim) return false;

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
        }
    }

    private void Update()
    {
        EnsureReferences();

        if (!IsEquippedByPlayer())
        {
            isReloading = false;
            wasFireHeldLastFrame = false;
            ClearAimState(snapToBase: false);
            return;
        }

        CacheBaseHeldTransform(force: false, snapToZeroIfEquipped: false);

        float dt = Time.deltaTime;
        bool wantsAim = ReadAimHoldInput();
        if (cancelAimOnReload && isReloading)
        {
            wantsAim = false;
        }
        isAiming = wantsAim;

        if (cameraRecoilRef == null && Camera.main != null)
        {
            cameraRecoilRef = Camera.main.GetComponent<IronStormCamera>();
        }
        if (cameraRecoilRef != null)
        {
            if (isAiming)
            {
                cameraRecoilRef.SetAimFovOverride(aimMainCameraFov, aimWeaponCameraFov);
            }
            else
            {
                cameraRecoilRef.ClearAimFovOverride();
            }
        }

        if (isReloading)
        {
            reloadTimer -= dt;
            currentZOffset = Mathf.Lerp(currentZOffset, reloadTiltZAngle, reloadTransitionSpeed * dt);

            if (reloadTimer <= 0f)
            {
                CompleteReload();
            }
            return;
        }

        currentZOffset = Mathf.Lerp(currentZOffset, 0f, reloadTransitionSpeed * dt);

        if (ReadReloadTriggered() && currentAmmo < maxAmmo)
        {
            if (infiniteAmmo || reserveAmmo > 0)
            {
                StartReload();
                return;
            }
        }

        if (ReadSemiFireTriggered() && Time.time >= nextFireTime)
        {
            if (currentAmmo > 0)
            {
                Shoot();
                nextFireTime = Time.time + (60f / Mathf.Max(1f, fireRate));
            }
            else if (infiniteAmmo || reserveAmmo > 0)
            {
                StartReload();
            }
        }
    }

    private void LateUpdate()
    {
        if (!IsEquippedByPlayer() || !hasCachedBaseTransform) return;

        float dt = Time.deltaTime;
        float aimLerp = 1f - Mathf.Exp(-aimTransitionSpeed * dt);

        Vector3 desiredPos = baseHeldLocalPosition;
        Quaternion desiredRot = baseHeldLocalRotation;

        if (isAiming)
        {
            desiredPos += aimLocalPositionOffset;
            desiredRot = desiredRot * Quaternion.Euler(aimLocalEulerOffset);
        }

        Transform target = ActiveGunTransform;
        target.localPosition = Vector3.Lerp(target.localPosition, desiredPos, aimLerp);

        Quaternion blendedRot = Quaternion.Slerp(target.localRotation, desiredRot, aimLerp);
        target.localRotation = blendedRot * Quaternion.Euler(0f, 0f, currentZOffset);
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

        currentAmmo--;

        float recoilMultiplier = isAiming ? aimRecoilMultiplier : 1f;
        if (cameraRecoilRef != null)
        {
            cameraRecoilRef.AddRecoil(recoilUp * recoilMultiplier, recoilSide * recoilMultiplier);
        }

        if (crosshairUI != null)
        {
            crosshairUI.SpreadCrosshair(spreadForce);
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

        if (muzzleFlashPrefab != null && firePoint != null)
        {
            Instantiate(muzzleFlashPrefab, firePoint.position, firePoint.rotation, firePoint);
        }

        if (audioSource != null && shootAudioClip != null)
        {
            audioSource.PlayOneShot(shootAudioClip, shootVolume);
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
}
