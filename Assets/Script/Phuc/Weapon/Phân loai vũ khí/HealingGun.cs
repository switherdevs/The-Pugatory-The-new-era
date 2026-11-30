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
    [SerializeField] private bool preserveOriginalLocalRotation = true;
    [SerializeField] private Vector3 pickupEulerOffset = Vector3.zero;
    [SerializeField] private bool disableWhenDropped = true;

    [Header("Aim Settings (Ngam Sung)")]
    [SerializeField] private bool allowAim = true;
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

    [Header("Tu Hoi Mau & Xoay Khi Giu Action (New Input System)")]
    [SerializeField] private InputActionReference selfHealAction;
    [SerializeField] private bool aimShotAtPlayerWhenHeld = true;
    [SerializeField] private SelfHealRotationSpace selfHealRotationSpace = SelfHealRotationSpace.AddToBaseRotation;
    [SerializeField] private Vector3 selfHealFreeRotationEuler = new Vector3(0f, 180f, 0f);
    [SerializeField] private float selfHealPerSecond = 15f;
    [SerializeField] private float aimRotateSpeed = 720f;
    [SerializeField] private float returnRotateSpeed = 720f;

    [Header("Hieu Ung Vien Man Hinh Hoi Mau (Volume Vignette)")]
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

    public bool InvertFirePointDirection
    {
        get => invertFirePointDirection;
        set => invertFirePointDirection = value;
    }

    public void SyncEquippedTransform(Vector3 localPos, Quaternion localRot)
    {
        EnsureReferences();
        Quaternion finalRot = localRot;
        if (pickupEulerOffset.sqrMagnitude > 0.00001f)
        {
            finalRot = finalRot * Quaternion.Euler(pickupEulerOffset);
        }

        _lockedHeldLocalPosition = localPos;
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
        if (!allowAim || !IsEquippedAndHeld()) return false;

        if (_aimAndLeanRef == null)
        {
            _aimAndLeanRef = GetComponentInParent<PlayerAimAndLean>();
            if (_aimAndLeanRef == null) _aimAndLeanRef = FindFirstObjectByType<PlayerAimAndLean>();
        }

        if (_aimAndLeanRef != null && _aimAndLeanRef.enabled) return _aimAndLeanRef.IsAiming;
        return Mouse.current != null && Mouse.current.rightButton.isPressed;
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

        EnsureReferences();
        CacheVignetteProfile();
        FindPlayerByLayer();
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

        EnsureReferences();
        CacheVignetteProfile();
        FindPlayerByLayer();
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
        }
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
        if (selfHealAction != null && selfHealAction.action != null)
        {
            selfHealAction.action.Disable();
        }
        _runtimeSelfHealAction?.Disable();

        if (fireAction != null && fireAction.action != null)
        {
            fireAction.action.Disable();
        }
        _runtimeFireAction?.Disable();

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
    }

    private void Update()
    {
        EnsureReferences();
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

        FindPlayerByLayer();

        if (_fireTimer > 0f) _fireTimer -= Time.deltaTime;

        HandleSelfHealing();
        HandleHealingShot();
    }

    private void LateUpdate()
    {
        if (gunTransform == null) return;
        if (disableWhenDropped && !IsEquippedAndHeld()) return;

        if (_isHoldingSelfHeal)
        {
            RotateGunToCustomAxis();
            return;
        }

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
                float step = returnRotateSpeed * Time.deltaTime;
                gunTransform.localPosition = Vector3.MoveTowards(gunTransform.localPosition, desiredPos, step * 0.01f);
                if (preserveOriginalLocalRotation)
                {
                    gunTransform.localRotation = Quaternion.RotateTowards(gunTransform.localRotation, desiredRot, step);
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
        if (healVolume == null) healVolume = FindFirstObjectByType<Volume>();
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
        if (_vignetteOverride == null)
        {
            CacheVignetteProfile();
            if (_vignetteOverride == null) return;
        }

        if (_selfHealFeedbackTimer > 0f)
        {
            _selfHealFeedbackTimer = Mathf.Max(0f, _selfHealFeedbackTimer - Time.deltaTime);
        }

        bool isHealingSelfNow = IsEquippedAndHeld() && (_isHoldingSelfHeal || _selfHealFeedbackTimer > 0f);
        float targetIntensity = isHealingSelfNow ? healVignetteIntensity : (_hasCachedVignetteBase ? _baseVignetteIntensity : 0f);
        Color targetColor = isHealingSelfNow ? healVignetteColor : (_hasCachedVignetteBase ? _baseVignetteColor : Color.black);
        float targetSmoothness = isHealingSelfNow ? healVignetteSmoothness : (_hasCachedVignetteBase ? _baseVignetteSmoothness : 0.2f);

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
        if (!IsEquippedAndHeld())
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

        if (!_isHoldingSelfHeal) return;

        TriggerHealVignette(0.15f);

        if (_detectedPlayer == null || selfHealPerSecond <= 0f) return;
        ApplyHeal(_detectedPlayer.gameObject, selfHealPerSecond * Time.deltaTime);
    }

    private void ComputeShotOriginAndDirection(out Vector3 origin, out Vector3 dir)
    {
        origin = firePoint != null ? firePoint.position : transform.position;

        // Khi dang giu action xoay sung: ban thang vao Player (neu co) thay vi ban phia truoc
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
        if (!IsEquippedAndHeld()) return;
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
                bool isSelf = IsSelfTarget(hitObj);
                ApplyHeal(hitObj, healAmount);
                if (isSelf) TriggerHealVignette(0.45f);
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
            hp.Initialize(healAmount, projectileSpeed, maxHealRange, ownerObj);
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
        if (string.IsNullOrWhiteSpace(enemyTag)) return false;

        Transform t = target.transform;
        while (t != null)
        {
            try
            {
                if (t.gameObject.CompareTag(enemyTag)) return true;
            }
            catch (UnityException)
            {
                return false;
            }

            if (t.GetComponent<MeleeEnemyAI>() != null || t.GetComponent<RangedEnemyAI>() != null) return true;
            t = t.parent;
        }

        return false;
    }

    private static void ApplyHeal(GameObject target, float amount)
    {
        if (target == null || amount <= 0f) return;

        target.SendMessage("Heal", amount, SendMessageOptions.DontRequireReceiver);

        MonoBehaviour[] behaviours = target.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour mb = behaviours[i];
            if (mb == null) continue;

            Type type = mb.GetType();
            MethodInfo healMethod = type.GetMethod(
                "Heal",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                new[] { typeof(float) },
                null
            );

            if (healMethod != null) healMethod.Invoke(mb, new object[] { amount });
            ClampMaxHealth(mb, type);
        }
    }

    private static void ClampMaxHealth(object instance, Type type)
    {
        FieldInfo maxField = type.GetField("maxHealth", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        FieldInfo curField = type.GetField("currentHealth", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        if (maxField != null && curField != null && maxField.FieldType == typeof(float) && curField.FieldType == typeof(float))
        {
            float maxVal = (float)maxField.GetValue(instance);
            float curVal = (float)curField.GetValue(instance);
            if (curVal > maxVal) curField.SetValue(instance, maxVal);
        }
    }
}