using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class HealingGun : MonoBehaviour
{
    public enum SelfHealRotationSpace
    {
        AddToBaseRotation,
        ExactLocalEuler
    }

    [Header("Player Layer & Gun References")]
    [SerializeField] private LayerMask playerLayer;
    [SerializeField] private Transform gunTransform;
    [SerializeField] private Transform firePoint;
    [SerializeField] private Transform selfAimPoint;
    [SerializeField] private bool invertFirePointDirection = false;

    [Header("UI & Weapon References")]
    [SerializeField] private CrosshairController crosshairUI;
    [SerializeField] private WeaponUI weaponUI;

    [Header("Giu Truc Xoay Khi Nhat & Trang Thai Vut Sung")]
    [Tooltip("Bat de khi nhat sung se ep localPosition ve (0, 0, 0).")]
    [SerializeField] private bool forceZeroPositionOnPickup = true;
    [Tooltip("Bat de khi nhat sung se tra localRotation ve (0, 0, 0) thay vi giu goc roi tren map (giu nguyen scale).")]
    [SerializeField] private bool resetRotationToZeroOnPickup = true;
    [SerializeField] private bool preserveOriginalLocalRotation = true;
    [SerializeField] private Vector3 pickupEulerOffset = Vector3.zero;
    [SerializeField] private bool disableWhenDropped = true;

    [Header("Aim Settings (Ngam Sung)")]
    [SerializeField] private bool allowAim = true;
    [SerializeField] private InputActionReference aimAction;
    [SerializeField] private Vector3 aimLocalPositionOffset = new Vector3(0f, 0.03f, 0.06f);
    [SerializeField] private Vector3 aimLocalEulerOffset = Vector3.zero;
    [SerializeField] private float aimTransitionSpeed = 14f;

    [Header("Crosshair Spread Settings")]
    [SerializeField] private float crosshairSpreadForce = 5f;

    [Header("Ban Hoi Mau Dong Doi & Player (New Input System)")]
    [SerializeField] private InputActionReference fireAction;
    [SerializeField] private bool aimAtCrosshair = true;
    [SerializeField] private float healAmount = 20f;
    [SerializeField] private float maxHealRange = 25f;
    [SerializeField] private float fireCooldown = 0.25f;
    [SerializeField] private string enemyTag = "Enemy";

    [Header("Xoay Sung & Tu Hoi Mau Khi Giu Action (New Input System)")]
    [SerializeField] private InputActionReference selfHealAction;
    [SerializeField] private bool aimShotAtPlayerWhenHeld = true;
    [SerializeField] private SelfHealRotationSpace selfHealRotationSpace = SelfHealRotationSpace.AddToBaseRotation;
    [SerializeField] private Vector3 selfHealFreeRotationEuler = new Vector3(0f, 180f, 0f);
    [Tooltip("Tat (false) de khi giu phim U khong tu hoi mau/hieu ung hoi mau truc tiep; hieu ung hoi mau chi bat khi dan hoi mau hoi that su.")]
    [SerializeField] private bool enableDirectSelfHealWhenHoldingU = false;
    [SerializeField] private float selfHealPerSecond = 15f;
    [SerializeField] private float aimRotateSpeed = 720f;
    [SerializeField] private float returnRotateSpeed = 720f;

    [Header("Hieu Ung Vien Man Hinh Hoi Mau (Volume Vignette)")]
    [Tooltip("Chi gan Volume rieng cho hieu ung hoi mau (de trong neu khong dung de tranh anh huong Volume chung).")]
    [SerializeField] private Volume healVolume;
    [SerializeField] private Color healVignetteColor = new Color(0.15f, 0.95f, 0.4f, 1f);
    [Range(0f, 1f)]
    [SerializeField] private float healVignetteIntensity = 0.42f;
    [Range(0f, 1f)]
    [SerializeField] private float healVignetteSmoothness = 0.45f;
    [SerializeField] private float healVignetteFadeSpeed = 5f;

    [Header("Dan Hoi Mau (Tuy Chon)")]
    [SerializeField] private GameObject healingProjectilePrefab;
    [SerializeField] private float projectileSpeed = 30f;

    private static readonly string[] HealMethodNames = { "HoiMau", "Heal", "RestoreHealth", "AddHealth", "ApplyHeal" };
    private static readonly string[] CurrentHealthNames = { "mauHienTai", "currentHealth", "CurrentHealth", "health", "Health" };
    private static readonly string[] MaxHealthNames = { "mauToiDa", "maxHealth", "MaxHealth", "maximumHealth", "MaximumHealth" };

    private Transform _detectedPlayer;
    private Vector3 _lockedHeldLocalPosition;
    private Quaternion _lockedHeldLocalRotation;
    private bool _hasLockedTransform;
    private float _fireTimer;
    private bool _isHoldingSelfHeal;
    private bool _wasHoldingSelfHeal;
    private bool _returningFromSelfHeal;
    private float _selfHealFeedbackTimer;
    private float _currentVignetteIntensity;

    private InputAction _runtimeSelfHealAction;
    private InputAction _runtimeFireAction;
    private InputAction _runtimeAimAction;
    private WeaponClassifier _classifier;
    private WeaponSwitcher _weaponSwitcher;
    private PlayerAimAndLean _aimAndLeanRef;
    private Vignette _vignetteOverride;
    private bool _hasCachedVignetteBase;
    private Color _baseVignetteColor;
    private float _baseVignetteIntensity;
    private float _baseVignetteSmoothness;

    private InputAction ActiveSelfHealAction =>
        selfHealAction != null && selfHealAction.action != null ? selfHealAction.action : _runtimeSelfHealAction;

    private InputAction ActiveFireAction =>
        fireAction != null && fireAction.action != null ? fireAction.action : _runtimeFireAction;

    private InputAction ActiveAimAction =>
        aimAction != null && aimAction.action != null ? aimAction.action : _runtimeAimAction;

    public bool InvertFirePointDirection
    {
        get => invertFirePointDirection;
        set => invertFirePointDirection = value;
    }

    public void SyncEquippedTransform(Vector3 localPos, Quaternion localRot)
    {
        EnsureReferences();
        Vector3 finalPos = forceZeroPositionOnPickup ? Vector3.zero : localPos;
        Quaternion baseRot = resetRotationToZeroOnPickup ? Quaternion.identity : localRot;
        Quaternion finalRot = baseRot;
        if (pickupEulerOffset.sqrMagnitude > 0.00001f)
        {
            finalRot = baseRot * Quaternion.Euler(pickupEulerOffset);
        }

        _lockedHeldLocalPosition = finalPos;
        _lockedHeldLocalRotation = finalRot;
        _hasLockedTransform = true;
        _returningFromSelfHeal = false;
        _isHoldingSelfHeal = false;
        _wasHoldingSelfHeal = false;

        if (gunTransform != null)
        {
            gunTransform.localPosition = _lockedHeldLocalPosition;
            gunTransform.localRotation = _lockedHeldLocalRotation;
        }
    }

    public void NotifyProjectileHealed(GameObject target, float actualAmount)
    {
        if (target == null || actualAmount <= 0f) return;
        if (!IsCurrentlyActiveWeapon()) return;
        TriggerHealVignette(0.35f);
    }

    public bool IsEquippedAndHeld()
    {
        if (!gameObject.activeInHierarchy || !enabled) return false;

        if (_weaponSwitcher == null) _weaponSwitcher = GetComponentInParent<WeaponSwitcher>();
        if (_classifier == null)
        {
            _classifier = GetComponent<WeaponClassifier>();
            if (_classifier == null) _classifier = GetComponentInChildren<WeaponClassifier>(true);
        }

        if (_weaponSwitcher != null && _weaponSwitcher.IsWeaponDropped(gameObject)) return false;
        if (_classifier != null && _classifier.IsDropped) return false;
        if (transform.parent == null) return false;

        return GetComponentInParent<CharacterController>() != null || _weaponSwitcher != null;
    }

    public bool IsCurrentlyActiveWeapon()
    {
        if (!IsEquippedAndHeld()) return false;

        if (_weaponSwitcher == null) _weaponSwitcher = GetComponentInParent<WeaponSwitcher>();
        if (_weaponSwitcher != null)
        {
            GameObject currentObj = _weaponSwitcher.CurrentWeaponObject;
            if (currentObj == null) return false;
            if (gameObject != currentObj && !transform.IsChildOf(currentObj.transform))
            {
                return false;
            }
        }

        return true;
    }

    private bool ReadSelfHealPressed()
    {
        return ActiveSelfHealAction != null && ActiveSelfHealAction.IsPressed();
    }

    private bool ReadFireTriggered()
    {
        if (ActiveFireAction != null)
        {
            return ActiveFireAction.WasPressedThisFrame();
        }
        return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
    }

    private bool IsCurrentlyAiming()
    {
        if (!allowAim || !IsCurrentlyActiveWeapon() || _isHoldingSelfHeal) return false;

        if (ActiveAimAction != null && ActiveAimAction.IsPressed())
        {
            return true;
        }

        if (Mouse.current != null && Mouse.current.rightButton.isPressed)
        {
            return true;
        }

        if (_aimAndLeanRef == null)
        {
            _aimAndLeanRef = GetComponentInParent<PlayerAimAndLean>();
            if (_aimAndLeanRef == null) _aimAndLeanRef = FindFirstObjectByType<PlayerAimAndLean>();
        }

        if (_aimAndLeanRef != null && _aimAndLeanRef.enabled && _aimAndLeanRef.IsAiming)
        {
            return true;
        }

        return false;
    }

    private Vector3 GetCurrentFirePointForward()
    {
        Transform fp = firePoint != null ? firePoint : gunTransform;
        Vector3 dir = fp != null ? fp.forward : transform.forward;
        if (invertFirePointDirection) dir = -dir;
        return dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.forward;
    }

    private Vector3 GetPlayerAimPosition()
    {
        if (selfAimPoint != null) return selfAimPoint.position;
        if (_detectedPlayer != null) return _detectedPlayer.position + Vector3.up * 1.1f;
        return transform.position;
    }

    private void Awake()
    {
        if (selfHealAction == null)
        {
            _runtimeSelfHealAction = new InputAction("SelfHealRotate", InputActionType.Button, "<Keyboard>/u");
        }

        if (fireAction == null)
        {
            _runtimeFireAction = new InputAction("HealingGunFire", InputActionType.Button, "<Mouse>/leftButton");
        }

        if (aimAction == null)
        {
            _runtimeAimAction = new InputAction("HealingGunAim", InputActionType.Button, "<Mouse>/rightButton");
        }

        EnsureReferences();
        CacheVignetteProfile();
        FindPlayerByLayer();
        SyncHolderParentAndCache(forceSnap: false);
    }

    private void OnEnable()
    {
        if (selfHealAction != null && selfHealAction.action != null && !selfHealAction.action.enabled)
        {
            selfHealAction.action.Enable();
        }
        _runtimeSelfHealAction?.Enable();

        if (fireAction != null && fireAction.action != null && !fireAction.action.enabled)
        {
            fireAction.action.Enable();
        }
        _runtimeFireAction?.Enable();

        if (aimAction != null && aimAction.action != null && !aimAction.action.enabled)
        {
            aimAction.action.Enable();
        }
        _runtimeAimAction?.Enable();

        EnsureReferences();
        CacheVignetteProfile();
        FindPlayerByLayer();
        SyncHolderParentAndCache(forceSnap: false);
    }

    private void OnTransformParentChanged()
    {
        EnsureReferences();
        _isHoldingSelfHeal = false;
        _wasHoldingSelfHeal = false;
        _returningFromSelfHeal = false;

        if (!IsEquippedAndHeld())
        {
            _hasLockedTransform = false;
            return;
        }

        SyncHolderParentAndCache(forceSnap: true);
        FindPlayerByLayer();
    }

    private void OnValidate()
    {
        healAmount = Mathf.Max(0f, healAmount);
        maxHealRange = Mathf.Max(0.1f, maxHealRange);
        fireCooldown = Mathf.Max(0.02f, fireCooldown);
        selfHealPerSecond = Mathf.Max(0f, selfHealPerSecond);
        aimRotateSpeed = Mathf.Max(10f, aimRotateSpeed);
        returnRotateSpeed = Mathf.Max(10f, returnRotateSpeed);
        aimTransitionSpeed = Mathf.Max(1f, aimTransitionSpeed);
        crosshairSpreadForce = Mathf.Max(0f, crosshairSpreadForce);
        healVignetteFadeSpeed = Mathf.Max(0.1f, healVignetteFadeSpeed);
        projectileSpeed = Mathf.Max(1f, projectileSpeed);
    }

    private void OnDisable()
    {
        _runtimeSelfHealAction?.Disable();
        _runtimeFireAction?.Disable();
        _runtimeAimAction?.Disable();

        _isHoldingSelfHeal = false;
        _wasHoldingSelfHeal = false;
        _returningFromSelfHeal = false;
        _selfHealFeedbackTimer = 0f;
        RestoreVignetteImmediate();
    }

    private void OnDestroy()
    {
        if (selfHealAction == null && _runtimeSelfHealAction != null)
        {
            _runtimeSelfHealAction.Dispose();
        }
        if (fireAction == null && _runtimeFireAction != null)
        {
            _runtimeFireAction.Dispose();
        }
        if (aimAction == null && _runtimeAimAction != null)
        {
            _runtimeAimAction.Dispose();
        }
    }

    private void SyncHolderParentAndCache(bool forceSnap)
    {
        if (gunTransform == null) return;
        if (!IsEquippedAndHeld()) return;

        Transform holder = _weaponSwitcher != null ? _weaponSwitcher.HolderTransform : transform.parent;
        if (holder != null && transform.parent != holder)
        {
            transform.SetParent(holder, false);
        }

        if (forceSnap)
        {
            if (forceZeroPositionOnPickup)
            {
                gunTransform.localPosition = Vector3.zero;
            }
            if (resetRotationToZeroOnPickup)
            {
                gunTransform.localRotation = Quaternion.identity;
            }
        }

        if (!_hasLockedTransform || forceSnap)
        {
            Vector3 pos = forceZeroPositionOnPickup ? Vector3.zero : gunTransform.localPosition;
            Quaternion baseRot = resetRotationToZeroOnPickup ? Quaternion.identity : gunTransform.localRotation;
            Quaternion rot = baseRot;
            if (pickupEulerOffset.sqrMagnitude > 0.00001f)
            {
                rot = baseRot * Quaternion.Euler(pickupEulerOffset);
            }

            _lockedHeldLocalPosition = pos;
            _lockedHeldLocalRotation = rot;
            _hasLockedTransform = true;

            if (forceSnap)
            {
                gunTransform.localPosition = _lockedHeldLocalPosition;
                if (preserveOriginalLocalRotation)
                {
                    gunTransform.localRotation = _lockedHeldLocalRotation;
                }
            }
        }
    }

    private void Update()
    {
        EnsureReferences();

        if (!IsCurrentlyActiveWeapon())
        {
            if (_isHoldingSelfHeal)
            {
                _returningFromSelfHeal = true;
            }
            _isHoldingSelfHeal = false;
            _wasHoldingSelfHeal = false;
            _selfHealFeedbackTimer = 0f;
            RestoreVignetteImmediate();
            return;
        }

        UpdateHealVignetteEffect();

        if (disableWhenDropped && !IsEquippedAndHeld())
        {
            if (_isHoldingSelfHeal)
            {
                _returningFromSelfHeal = true;
            }
            _isHoldingSelfHeal = false;
            _wasHoldingSelfHeal = false;
            return;
        }

        SyncHolderParentAndCache(forceSnap: false);
        FindPlayerByLayer();

        if (_fireTimer > 0f) _fireTimer -= Time.deltaTime;

        HandleSelfHealing();
        HandleHealingShot();
    }

    private void LateUpdate()
    {
        if (gunTransform == null) return;
        if (!IsCurrentlyActiveWeapon()) return;
        if (disableWhenDropped && !IsEquippedAndHeld()) return;

        if (_isHoldingSelfHeal)
        {
            RotateGunToCustomAxis();
            return;
        }

        SyncHolderParentAndCache(forceSnap: false);

        if (_hasLockedTransform)
        {
            Vector3 desiredPos = _lockedHeldLocalPosition;
            Quaternion desiredRot = _lockedHeldLocalRotation;

            if (IsCurrentlyAiming())
            {
                desiredPos += aimLocalPositionOffset;
                desiredRot = desiredRot * Quaternion.Euler(aimLocalEulerOffset);
            }

            if (_returningFromSelfHeal)
            {
                float rotStep = returnRotateSpeed * Time.deltaTime;
                float posStep = Mathf.Max(0.5f, aimTransitionSpeed * 0.5f) * Time.deltaTime;

                gunTransform.localPosition = Vector3.MoveTowards(gunTransform.localPosition, desiredPos, posStep);
                if (preserveOriginalLocalRotation)
                {
                    gunTransform.localRotation = Quaternion.RotateTowards(gunTransform.localRotation, desiredRot, rotStep);
                }

                if (Vector3.Distance(gunTransform.localPosition, desiredPos) <= 0.0005f &&
                    (!preserveOriginalLocalRotation || Quaternion.Angle(gunTransform.localRotation, desiredRot) <= 0.1f))
                {
                    gunTransform.localPosition = desiredPos;
                    if (preserveOriginalLocalRotation)
                    {
                        gunTransform.localRotation = desiredRot;
                    }
                    _returningFromSelfHeal = false;
                }
                return;
            }

            float aimLerp = 1f - Mathf.Exp(-aimTransitionSpeed * Time.deltaTime);
            gunTransform.localPosition = Vector3.Lerp(gunTransform.localPosition, desiredPos, aimLerp);

            if (preserveOriginalLocalRotation)
            {
                gunTransform.localRotation = Quaternion.Slerp(gunTransform.localRotation, desiredRot, aimLerp);
            }
        }
    }

    private void EnsureReferences()
    {
        if (gunTransform == null) gunTransform = transform;
        if (firePoint == null) firePoint = gunTransform;

        if (_classifier == null)
        {
            _classifier = GetComponent<WeaponClassifier>();
            if (_classifier == null) _classifier = GetComponentInChildren<WeaponClassifier>(true);
        }

        if (_weaponSwitcher == null) _weaponSwitcher = GetComponentInParent<WeaponSwitcher>();

        if (_aimAndLeanRef == null)
        {
            _aimAndLeanRef = GetComponentInParent<PlayerAimAndLean>();
            if (_aimAndLeanRef == null) _aimAndLeanRef = FindFirstObjectByType<PlayerAimAndLean>();
        }

        if (crosshairUI == null) crosshairUI = FindFirstObjectByType<CrosshairController>();
        if (weaponUI == null) weaponUI = FindFirstObjectByType<WeaponUI>();
    }

    private void CacheVignetteProfile()
    {
        if (healVolume == null || healVolume.profile == null) return;

        if (healVolume.profile.TryGet(out Vignette vig))
        {
            _vignetteOverride = vig;
            if (!_hasCachedVignetteBase)
            {
                _baseVignetteColor = vig.color.value;
                _baseVignetteIntensity = vig.intensity.value;
                _baseVignetteSmoothness = vig.smoothness.value;
                _currentVignetteIntensity = vig.intensity.value;
                _hasCachedVignetteBase = true;
            }
        }
    }

    private void TriggerHealVignette(float duration = 0.25f)
    {
        _selfHealFeedbackTimer = Mathf.Max(_selfHealFeedbackTimer, duration);
    }

    private void UpdateHealVignetteEffect()
    {
        if (healVolume == null) return;
        if (_vignetteOverride == null)
        {
            CacheVignetteProfile();
            if (_vignetteOverride == null) return;
        }

        if (_selfHealFeedbackTimer > 0f)
        {
            _selfHealFeedbackTimer = Mathf.Max(0f, _selfHealFeedbackTimer - Time.deltaTime);
        }

        bool showHealVignette = IsCurrentlyActiveWeapon() && _selfHealFeedbackTimer > 0f;
        float targetIntensity = showHealVignette ? healVignetteIntensity : (_hasCachedVignetteBase ? _baseVignetteIntensity : 0f);
        Color targetColor = showHealVignette ? healVignetteColor : (_hasCachedVignetteBase ? _baseVignetteColor : Color.black);
        float targetSmoothness = showHealVignette ? healVignetteSmoothness : (_hasCachedVignetteBase ? _baseVignetteSmoothness : 0.2f);

        float t = 1f - Mathf.Exp(-healVignetteFadeSpeed * Time.deltaTime);
        _currentVignetteIntensity = Mathf.Lerp(_currentVignetteIntensity, targetIntensity, t);

        _vignetteOverride.active = true;
        _vignetteOverride.color.overrideState = true;
        _vignetteOverride.color.value = Color.Lerp(_vignetteOverride.color.value, targetColor, t);
        _vignetteOverride.intensity.overrideState = true;
        _vignetteOverride.intensity.value = _currentVignetteIntensity;
        _vignetteOverride.smoothness.overrideState = true;
        _vignetteOverride.smoothness.value = Mathf.Lerp(_vignetteOverride.smoothness.value, targetSmoothness, t);
    }

    private void RestoreVignetteImmediate()
    {
        if (_vignetteOverride != null && _hasCachedVignetteBase)
        {
            _vignetteOverride.color.value = _baseVignetteColor;
            _vignetteOverride.intensity.value = _baseVignetteIntensity;
            _vignetteOverride.smoothness.value = _baseVignetteSmoothness;
            _currentVignetteIntensity = _baseVignetteIntensity;
        }
    }

    private void FindPlayerByLayer()
    {
        if (playerLayer.value == 0) return;

        if (_detectedPlayer != null &&
            _detectedPlayer.gameObject.activeInHierarchy &&
            ((1 << _detectedPlayer.gameObject.layer) & playerLayer.value) != 0)
        {
            return;
        }

        Transform[] allTransforms = FindObjectsByType<Transform>(FindObjectsSortMode.None);
        float bestDistSqr = float.MaxValue;
        Transform bestMatch = null;

        for (int i = 0; i < allTransforms.Length; i++)
        {
            Transform t = allTransforms[i];
            if (t == null || !t.gameObject.activeInHierarchy) continue;
            if (((1 << t.gameObject.layer) & playerLayer.value) == 0) continue;

            float dSqr = (t.position - transform.position).sqrMagnitude;
            if (dSqr < bestDistSqr)
            {
                bestDistSqr = dSqr;
                bestMatch = t;
            }
        }

        _detectedPlayer = bestMatch;
    }

    private void HandleSelfHealing()
    {
        if (!IsCurrentlyActiveWeapon())
        {
            if (_isHoldingSelfHeal)
            {
                _returningFromSelfHeal = true;
            }
            _isHoldingSelfHeal = false;
            _wasHoldingSelfHeal = false;
            return;
        }

        _isHoldingSelfHeal = ReadSelfHealPressed();

        if (_isHoldingSelfHeal)
        {
            _returningFromSelfHeal = false;
        }
        else if (_wasHoldingSelfHeal)
        {
            _returningFromSelfHeal = true;
        }

        _wasHoldingSelfHeal = _isHoldingSelfHeal;

        if (!_isHoldingSelfHeal || !enableDirectSelfHealWhenHoldingU) return;
        if (_detectedPlayer == null || selfHealPerSecond <= 0f) return;

        if (ApplyHealWithResult(_detectedPlayer.gameObject, selfHealPerSecond * Time.deltaTime, out _))
        {
            TriggerHealVignette(0.18f);
        }
    }

    private void ComputeShotOriginAndDirection(out Vector3 origin, out Vector3 dir)
    {
        origin = firePoint != null ? firePoint.position : transform.position;

        if (_isHoldingSelfHeal)
        {
            if (aimShotAtPlayerWhenHeld && (_detectedPlayer != null || selfAimPoint != null))
            {
                Vector3 toPlayer = GetPlayerAimPosition() - origin;
                if (toPlayer.sqrMagnitude > 0.0001f)
                {
                    dir = invertFirePointDirection ? -toPlayer.normalized : toPlayer.normalized;
                    return;
                }
            }

            dir = GetCurrentFirePointForward();
            return;
        }

        if (aimAtCrosshair && Camera.main != null)
        {
            Ray ray = Camera.main.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 targetPoint = ray.GetPoint(1000f);

            RaycastHit[] hits = Physics.RaycastAll(ray, 1000f, ~0, QueryTriggerInteraction.Ignore);
            if (hits != null && hits.Length > 0)
            {
                Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                for (int i = 0; i < hits.Length; i++)
                {
                    GameObject hitObj = hits[i].collider != null ? hits[i].collider.gameObject : null;
                    if (hitObj == null) continue;
                    if (hitObj.transform == transform || hitObj.transform.IsChildOf(transform.root)) continue;

                    targetPoint = hits[i].point;
                    break;
                }
            }

            Vector3 toTarget = targetPoint - origin;
            if (toTarget.sqrMagnitude > 0.0001f)
            {
                dir = toTarget.normalized;
                if (invertFirePointDirection) dir = -dir;
                return;
            }
        }

        dir = GetCurrentFirePointForward();
    }

    private void HandleHealingShot()
    {
        if (!IsCurrentlyActiveWeapon()) return;
        if (_fireTimer > 0f || !ReadFireTriggered()) return;
        if (firePoint == null) return;

        _fireTimer = fireCooldown;

        if (crosshairUI != null && crosshairSpreadForce > 0f)
        {
            crosshairUI.SpreadCrosshair(crosshairSpreadForce);
        }

        ComputeShotOriginAndDirection(out Vector3 origin, out Vector3 dir);

        RaycastHit[] hits = Physics.RaycastAll(origin, dir, maxHealRange, ~0, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0)
        {
            if (healingProjectilePrefab != null) SpawnProjectile(origin + dir * maxHealRange, dir);
            return;
        }

        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        for (int i = 0; i < hits.Length; i++)
        {
            GameObject hitObj = hits[i].collider != null ? hits[i].collider.gameObject : null;
            if (hitObj == null || IsEnemyTarget(hitObj)) continue;

            if (healingProjectilePrefab != null)
            {
                SpawnProjectile(hits[i].point, dir);
            }
            else if (healAmount > 0f)
            {
                if (ApplyHealWithResult(hitObj, healAmount, out _) && IsSelfTarget(hitObj))
                {
                    TriggerHealVignette(0.45f);
                }
            }
            return;
        }
    }

    private bool IsSelfTarget(GameObject target)
    {
        if (target == null) return false;
        if (target.transform == transform.root || target.transform.IsChildOf(transform.root)) return true;
        if (_detectedPlayer != null && (target.transform == _detectedPlayer || target.transform.IsChildOf(_detectedPlayer))) return true;
        return false;
    }

    private void SpawnProjectile(Vector3 aimPoint, Vector3 fireDir)
    {
        Vector3 spawnPos = firePoint.position;
        Vector3 dir = fireDir.sqrMagnitude > 0.0001f ? fireDir.normalized : GetCurrentFirePointForward();

        GameObject proj = Instantiate(healingProjectilePrefab, spawnPos, Quaternion.LookRotation(dir));
        if (proj.TryGetComponent<Rigidbody>(out Rigidbody rb))
        {
            rb.linearVelocity = dir * projectileSpeed;
        }

        if (proj.TryGetComponent<HealingProjectile>(out HealingProjectile hp))
        {
            GameObject ownerObj = _detectedPlayer != null ? _detectedPlayer.gameObject : transform.root.gameObject;
            hp.Initialize(healAmount, projectileSpeed, maxHealRange, ownerObj, hitVfx: null, sourceGun: this);
        }
    }

    private void RotateGunToCustomAxis()
    {
        Quaternion customOffset = Quaternion.Euler(selfHealFreeRotationEuler);
        Quaternion targetLocalRot = selfHealRotationSpace == SelfHealRotationSpace.ExactLocalEuler
            ? customOffset
            : (_hasLockedTransform ? _lockedHeldLocalRotation * customOffset : customOffset);

        gunTransform.localRotation = Quaternion.RotateTowards(
            gunTransform.localRotation,
            targetLocalRot,
            aimRotateSpeed * Time.deltaTime
        );
    }

    private bool IsEnemyTarget(GameObject target)
    {
        if (target == null) return false;

        Transform t = target.transform;
        while (t != null)
        {
            if (!string.IsNullOrWhiteSpace(enemyTag))
            {
                try
                {
                    if (t.gameObject.CompareTag(enemyTag)) return true;
                }
                catch (UnityException)
                {
                }
            }

            if (t.GetComponent<EnemyAI>() != null || t.GetComponent<EnemyTargetSensor>() != null) return true;
            t = t.parent;
        }

        return false;
    }

    public static bool ApplyHealWithResult(GameObject target, float amount, out float actualHealed)
    {
        actualHealed = 0f;
        if (target == null || amount <= 0f) return false;

        HealthSystem hs = target.GetComponentInParent<HealthSystem>();
        if (hs == null) hs = target.GetComponentInChildren<HealthSystem>(true);
        if (hs != null)
        {
            if (hs.DaChet || hs.MauHienTai >= hs.MauToiDa - 0.0001f) return false;
            float before = hs.MauHienTai;
            hs.HoiMau(amount);
            actualHealed = Mathf.Max(0f, hs.MauHienTai - before);
            return actualHealed > 0.0001f;
        }

        bool hadHealthBefore = TryGetHealthSnapshot(target, out float beforeCur, out float beforeMax);
        if (hadHealthBefore && beforeMax > 0f && beforeCur >= beforeMax - 0.0001f)
        {
            return false;
        }

        bool invokedMethod = false;
        MonoBehaviour[] behaviours = target.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour mb = behaviours[i];
            if (mb == null) continue;

            Type type = mb.GetType();
            for (int m = 0; m < HealMethodNames.Length; m++)
            {
                MethodInfo healMethod = type.GetMethod(
                    HealMethodNames[m],
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null,
                    new[] { typeof(float) },
                    null
                );

                if (healMethod != null)
                {
                    healMethod.Invoke(mb, new object[] { amount });
                    invokedMethod = true;
                    break;
                }
            }
            ClampMaxHealth(mb, type);
        }

        if (!invokedMethod)
        {
            target.SendMessage("HoiMau", amount, SendMessageOptions.DontRequireReceiver);
            target.SendMessage("Heal", amount, SendMessageOptions.DontRequireReceiver);
        }

        if (TryGetHealthSnapshot(target, out float afterCur, out _))
        {
            actualHealed = Mathf.Max(0f, afterCur - beforeCur);
            return actualHealed > 0.0001f;
        }

        if (invokedMethod)
        {
            actualHealed = amount;
            return true;
        }

        return false;
    }

    private static bool TryGetHealthSnapshot(GameObject target, out float currentHealth, out float maxHealth)
    {
        currentHealth = 0f;
        maxHealth = 0f;
        if (target == null) return false;

        MonoBehaviour[] behaviours = target.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour mb = behaviours[i];
            if (mb == null) continue;

            Type type = mb.GetType();
            if (TryGetFloatField(mb, type, CurrentHealthNames, out currentHealth))
            {
                TryGetFloatField(mb, type, MaxHealthNames, out maxHealth);
                return true;
            }
        }

        return false;
    }

    private static bool TryGetFloatField(object instance, Type type, string[] names, out float val)
    {
        for (int i = 0; i < names.Length; i++)
        {
            FieldInfo f = type.GetField(names[i], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f != null && f.FieldType == typeof(float))
            {
                val = (float)f.GetValue(instance);
                return true;
            }
        }
        val = 0f;
        return false;
    }

    private static void ClampMaxHealth(object instance, Type type)
    {
        if (TryGetFloatField(instance, type, MaxHealthNames, out float maxVal))
        {
            for (int i = 0; i < CurrentHealthNames.Length; i++)
            {
                FieldInfo curField = type.GetField(CurrentHealthNames[i], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (curField != null && curField.FieldType == typeof(float))
                {
                    float curVal = (float)curField.GetValue(instance);
                    if (curVal > maxVal) curField.SetValue(instance, maxVal);
                    break;
                }
            }
        }
    }
}