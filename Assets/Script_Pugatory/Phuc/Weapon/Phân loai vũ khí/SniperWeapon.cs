using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(AudioSource))]
public class SniperWeapon : MonoBehaviour, IWeaponAttachmentTarget
{
    [Header("Weapon Config")]
    [Tooltip("Số lượng đạn tối đa trong một băng.")]
    [SerializeField] private int maxAmmo = 5;
    private int currentAmmo;
    private int baseMaxAmmo = -1;

    // He so phu kien (do WeaponAttachmentManager day xuong, mac dinh trung tinh)
    private float attachmentRecoilMultiplier = 1f;
    private float attachmentSpreadMultiplier = 1f;
    private float attachmentAdsFovMultiplier = 1f;
    private bool attachmentSuppressMuzzleFlash = false;

    [Header("Ammo & Reserve System (Hệ thống đạn dự phòng)")]
    [Tooltip("Số lượng đạn dự phòng hiện tại.")]
    [SerializeField] private int reserveAmmo = 20;

    [Tooltip("Bật chế độ vô hạn đạn: Không tiêu hao đạn dự phòng.")]
    [SerializeField] private bool infiniteAmmo = false;

    [Header("Reload & Cocking Settings (Thay đạn & Lên đạn chuẩn AWP)")]
    [Tooltip("Thời gian thay băng đạn khi VẪN CÒN đạn trong băng (giây - nhanh hơn).")]
    [SerializeField] private float reloadTime = 2.1f;

    [Tooltip("Thời gian thay băng đạn khi ĐÃ HẾT SẠCH đạn trong băng (giây - lâu hơn chút).")]
    [SerializeField] private float emptyReloadTime = 2.7f;

    [Tooltip("Thời gian thực hiện động tác kéo búa/lên đạn (giây).")]
    [SerializeField] private float cockingTime = 0.6f;

    [Header("Animation Speeds (Tốc độ chuyển động)")]
    [SerializeField] private float cockingAnimSpeed = 16f;
    [SerializeField] private float reloadAnimSpeed = 10f;
    [SerializeField] private float returnSpeed = 12f;

    private bool isReloading = false;
    private bool isCocking = false;
    private bool isRecoiling = false;
    private float actionTimer = 0f;

    [Header("Recoil Settings (Độ giật súng tỉa)")]
    [SerializeField] private float recoilUp = 4.0f;
    [SerializeField] private float recoilSide = 1.0f;

    [Header("Crosshair Spread Settings")]
    [SerializeField] private float spreadForce = 25f;
    private CrosshairController crosshairUI;

    [Header("References")]
    [SerializeField] private GameObject bulletPrefab;
    [SerializeField] private Transform firePoint;
    [SerializeField] private GameObject muzzleFlashPrefab;

    [Header("Audio Settings")]
    [SerializeField] private AudioClip shootAudioClip;
    [Range(0f, 1f)][SerializeField] private float shootVolume = 1.0f;
    [SerializeField] private float banKinhTiengSung = 36f;

    [SerializeField] private AudioClip reloadAudioClip;
    [Range(0f, 1f)][SerializeField] private float reloadVolume = 0.5f;

    [SerializeField] private AudioClip cockingAudioClip;
    [Range(0f, 1f)][SerializeField] private float cockingVolume = 0.45f;

    [SerializeField] private bool hienThiVongTronAmThanh = true;
    [SerializeField] private Color mauVongTronTiengSung = new Color(1f, 0.35f, 0.1f, 0.9f);
    [SerializeField][Range(16, 128)] private int soDoanVongTron = 48;

    private AudioSource shootAudioSource;
    private AudioSource actionAudioSource;
    private IronStormCamera cameraRecoilRef;

    [Header("AWP Animation Settings (Rotation Offsets)")]
    [SerializeField] private float shootRecoilTiltX = 12f;
    [SerializeField] private float cockingTiltZAngle = 25f;
    [SerializeField] private float reloadTiltZAngle = 35f;
    [SerializeField] private float reloadTiltXAngle = 15f;

    private Quaternion originalLocalRotation;
    private float currentXOffset = 0f;
    private float currentZOffset = 0f;

    [Header("CS2 Sniper Scope / Zoom Settings")]
    [Tooltip("Kéo GameObject chứa ảnh tâm ngắm (Scope UI Canvas/Panel) vào đây.")]
    [SerializeField] private GameObject scopeUIObject;
    [Tooltip("Kéo các GameObject chứa mesh súng (kể cả ở object khác) vào đây để ẩn khi đang ngắm scope.")]
    [SerializeField] private GameObject[] weaponMeshesToHideOnScope;
    [Tooltip("Góc nhìn (FOV) mặc định của Camera khi không zoom.")]
    [SerializeField] private float normalFOV = 60f;
    [Tooltip("Góc nhìn (FOV) khi Zoom mức 1.")]
    [SerializeField] private float zoomLevel1FOV = 40f;
    [Tooltip("Góc nhìn (FOV) khi Zoom mức 2 (Gần hơn nữa).")]
    [SerializeField] private float zoomLevel2FOV = 15f;
    [Tooltip("Tốc độ chuyển đổi FOV mượt mà (Zoom Speed).")]
    [SerializeField] private float zoomTransitionSpeed = 15f;

    [Tooltip("Tỷ lệ scale của RectTransform ảnh tâm ngắm ở mức Zoom 1.")]
    [SerializeField] private Vector3 zoom1ImageScale = new Vector3(1f, 1f, 1f);
    [Tooltip("Tỷ lệ scale của RectTransform ảnh tâm ngắm ở mức Zoom 2 (Phóng to hơn).")]
    [SerializeField] private Vector3 zoom2ImageScale = new Vector3(1.5f, 1.5f, 1f);

    private int zoomStage = 0;
    private float targetFOV;
    private Camera mainCam;
    private PlayerAimAndLean aimAndLeanRef;
    private bool aimAndLeanWasEnabledBeforeScope = true;
    private bool hasOverriddenAimAndLean = false;

    [Header("Input Action References")]
    [SerializeField] private InputActionReference fireAction;
    [SerializeField] private InputActionReference reloadAction;
    [Tooltip("InputAction dạng Button cho phím chuột phải (Right Click) để Zoom.")]
    [SerializeField] private InputActionReference zoomAction;

    public int CurrentAmmo => currentAmmo;
    public int MaxAmmo => maxAmmo;
    public int ReserveAmmo => reserveAmmo;

    private bool IsEquippedByPlayer()
    {
        if (!gameObject.activeInHierarchy || !enabled) return false;
        if (transform.parent == null) return false;
        return GetComponentInParent<CharacterController>() != null || GetComponentInParent<WeaponSwitcher>() != null;
    }

    public void AddReserveAmmo(int amount)
    {
        reserveAmmo += Mathf.Max(0, amount);
    }

    private void Awake()
    {
        aimAndLeanRef = GetComponentInParent<PlayerAimAndLean>();
        if (aimAndLeanRef == null)
        {
            aimAndLeanRef = FindFirstObjectByType<PlayerAimAndLean>();
        }
    }

    private void SetWeaponMeshesVisible(bool visible)
    {
        if (weaponMeshesToHideOnScope == null) return;

        for (int i = 0; i < weaponMeshesToHideOnScope.Length; i++)
        {
            GameObject meshObj = weaponMeshesToHideOnScope[i];
            if (meshObj != null && meshObj.activeSelf != visible)
            {
                meshObj.SetActive(visible);
            }
        }
    }

    private void DongBoTrangThaiAimAndLean(bool dangNgamScope)
    {
        if (aimAndLeanRef == null)
        {
            aimAndLeanRef = GetComponentInParent<PlayerAimAndLean>();
            if (aimAndLeanRef == null)
            {
                aimAndLeanRef = FindFirstObjectByType<PlayerAimAndLean>();
            }
        }

        if (aimAndLeanRef == null) return;

        if (dangNgamScope)
        {
            if (!hasOverriddenAimAndLean)
            {
                aimAndLeanWasEnabledBeforeScope = aimAndLeanRef.enabled;
                hasOverriddenAimAndLean = true;
            }
            if (aimAndLeanRef.enabled)
            {
                aimAndLeanRef.enabled = false;
            }
        }
        else if (hasOverriddenAimAndLean)
        {
            aimAndLeanRef.enabled = aimAndLeanWasEnabledBeforeScope;
            hasOverriddenAimAndLean = false;
        }
    }

    private void Start()
    {
        currentAmmo = maxAmmo;
        originalLocalRotation = transform.localRotation;

        mainCam = Camera.main;
        if (mainCam != null)
        {
            normalFOV = mainCam.fieldOfView;
            targetFOV = normalFOV;
            cameraRecoilRef = mainCam.GetComponent<IronStormCamera>();
        }

        if (scopeUIObject != null)
        {
            scopeUIObject.SetActive(false);
        }
        SetWeaponMeshesVisible(true);

        AudioSource[] sources = GetComponents<AudioSource>();
        if (sources.Length >= 2)
        {
            shootAudioSource = sources[0];
            actionAudioSource = sources[1];
        }
        else
        {
            shootAudioSource = GetComponent<AudioSource>();
            actionAudioSource = gameObject.AddComponent<AudioSource>();
        }

        crosshairUI = FindFirstObjectByType<CrosshairController>();

        if (fireAction != null && fireAction.action != null) fireAction.action.Enable();
        if (reloadAction != null && reloadAction.action != null) reloadAction.action.Enable();
        if (zoomAction != null && zoomAction.action != null) zoomAction.action.Enable();
    }

    private void OnDisable()
    {
        ResetZoomState();
    }

    private void Update()
    {
        if (!IsEquippedByPlayer())
        {
            isReloading = false;
            isCocking = false;
            isRecoiling = false;
            ResetZoomState();
            return;
        }

        if (AttachmentMenuGate.IsOpen || SquadWheelChatUI.IsOpen)
        {
            ResetZoomState();
            if (mainCam != null)
            {
                mainCam.fieldOfView = Mathf.Lerp(mainCam.fieldOfView, normalFOV, zoomTransitionSpeed * Time.deltaTime);
            }
            return;
        }

        HandleZoomInput();

        if (mainCam != null)
        {
            mainCam.fieldOfView = Mathf.Lerp(mainCam.fieldOfView, targetFOV, zoomTransitionSpeed * Time.deltaTime);
        }

        if (isReloading)
        {
            actionTimer -= Time.deltaTime;
            currentZOffset = Mathf.Lerp(currentZOffset, reloadTiltZAngle, reloadAnimSpeed * Time.deltaTime);
            currentXOffset = Mathf.Lerp(currentXOffset, reloadTiltXAngle, reloadAnimSpeed * Time.deltaTime);

            if (actionTimer <= 0f)
            {
                CompleteReload();
            }

            ApplyRotation();
            return;
        }

        if (isCocking)
        {
            actionTimer -= Time.deltaTime;

            float progress = Mathf.Clamp01(1f - (actionTimer / cockingTime));
            float smoothCurve = Mathf.Sin(progress * Mathf.PI);
            float targetTiltZ = smoothCurve * cockingTiltZAngle;

            if (progress > 0.85f)
            {
                currentZOffset = Mathf.Lerp(currentZOffset, 0f, cockingAnimSpeed * Time.deltaTime);
            }
            else
            {
                currentZOffset = Mathf.Lerp(currentZOffset, targetTiltZ, cockingAnimSpeed * Time.deltaTime);
            }

            currentXOffset = Mathf.Lerp(currentXOffset, 0f, cockingAnimSpeed * Time.deltaTime);

            if (actionTimer <= 0f)
            {
                FinishCocking();
            }

            ApplyRotation();
            return;
        }

        if (isRecoiling)
        {
            currentXOffset = Mathf.Lerp(currentXOffset, shootRecoilTiltX, returnSpeed * 4f * Time.deltaTime);
            currentZOffset = Mathf.Lerp(currentZOffset, 0f, returnSpeed * Time.deltaTime);

            ApplyRotation();
            return;
        }

        currentZOffset = Mathf.Lerp(currentZOffset, 0f, returnSpeed * Time.deltaTime);
        currentXOffset = Mathf.Lerp(currentXOffset, 0f, returnSpeed * Time.deltaTime);
        ApplyRotation();

        if (reloadAction != null && reloadAction.action != null &&
            reloadAction.action.triggered && !isReloading && !isCocking && !isRecoiling && currentAmmo < maxAmmo)
        {
            if (!infiniteAmmo && reserveAmmo <= 0)
            {
                return;
            }
            StartReload();
            return;
        }

        bool isFiringInput = fireAction != null && fireAction.action != null && fireAction.action.triggered;

        if (isFiringInput && !isReloading && !isRecoiling && !isCocking)
        {
            if (currentAmmo > 0)
            {
                Shoot();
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

    private void FinishCocking()
    {
        isCocking = false;
        currentZOffset = 0f;
        currentXOffset = 0f;
    }

    private void HandleZoomInput()
    {
        if (zoomAction != null && zoomAction.action != null && zoomAction.action.triggered)
        {
            zoomStage++;

            if (zoomStage == 1)
            {
                targetFOV = zoomLevel1FOV * attachmentAdsFovMultiplier;
                DongBoTrangThaiAimAndLean(true);
                SetWeaponMeshesVisible(false);
                if (scopeUIObject != null)
                {
                    scopeUIObject.SetActive(true);
                    scopeUIObject.transform.localScale = zoom1ImageScale;
                }
            }
            else if (zoomStage == 2)
            {
                targetFOV = zoomLevel2FOV * attachmentAdsFovMultiplier;
                DongBoTrangThaiAimAndLean(true);
                SetWeaponMeshesVisible(false);
                if (scopeUIObject != null)
                {
                    scopeUIObject.SetActive(true);
                    scopeUIObject.transform.localScale = zoom2ImageScale;
                }
            }
            else
            {
                ResetZoomState();
            }
        }
    }

    public void ResetZoomState()
    {
        zoomStage = 0;
        targetFOV = normalFOV;
        SetWeaponMeshesVisible(true);
        DongBoTrangThaiAimAndLean(false);
        if (cameraRecoilRef != null)
        {
            cameraRecoilRef.ClearAimFovOverride();
        }
        if (scopeUIObject != null)
        {
            scopeUIObject.SetActive(false);
            scopeUIObject.transform.localScale = zoom1ImageScale;
        }
    }

    private void ApplyRotation()
    {
        Quaternion tiltRotation = Quaternion.Euler(currentXOffset, 0f, currentZOffset);
        transform.localRotation = originalLocalRotation * tiltRotation;
    }

    private void Shoot()
    {
        if (!IsEquippedByPlayer()) return;

        PlayerAttackSignal.Notify();
        EnemyNoiseBus.Emit(firePoint != null ? firePoint.position : transform.position,
            attachmentSuppressMuzzleFlash ? 9f : 34f, NoiseKind.Gunshot, transform, attachmentSuppressMuzzleFlash);
        if (!attachmentSuppressMuzzleFlash) EnemyStealthSensor.NotifyPlayerExposed(3f);
        currentAmmo--;

        if (shootAudioSource != null && shootAudioClip != null)
        {
            shootAudioSource.PlayOneShot(shootAudioClip, shootVolume);
        }

        if (cameraRecoilRef != null)
        {
            cameraRecoilRef.AddRecoil(recoilUp * attachmentRecoilMultiplier, recoilSide * attachmentRecoilMultiplier);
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

        isRecoiling = true;
        StopAllCoroutines();
        StartCoroutine(ShootSequenceRoutine());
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

    private IEnumerator ShootSequenceRoutine()
    {
        yield return new WaitForSeconds(0.12f);

        isRecoiling = false;
        StartCocking();
    }

    private void StartCocking()
    {
        isCocking = true;
        actionTimer = cockingTime;

        if (actionAudioSource != null && cockingAudioClip != null)
        {
            actionAudioSource.PlayOneShot(cockingAudioClip, cockingVolume);
        }
    }

    private void StartReload()
    {
        if (isReloading) return;

        ResetZoomState();

        StopAllCoroutines();
        isReloading = true;
        isRecoiling = false;
        isCocking = false;

        bool hasAmmoInMag = currentAmmo > 0;
        actionTimer = hasAmmoInMag
            ? Mathf.Max(0.05f, reloadTime)
            : Mathf.Max(0.05f, emptyReloadTime);

        if (actionAudioSource != null && reloadAudioClip != null)
        {
            actionAudioSource.Stop();
            actionAudioSource.PlayOneShot(reloadAudioClip, reloadVolume);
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
        StartCocking();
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