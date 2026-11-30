using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

public class HealingGun : MonoBehaviour
{
    public enum FireInputMode
    {
        FireButtonOrTrigger,
        ContinuousBeamWhileHeld
    }

    [Header("Weapon & Aim References")]
    [Tooltip("Transform of the healing gun mesh/pivot that rotates during self-healing. Defaults to this GameObject.")]
    [SerializeField] private Transform gunTransform;

    [Tooltip("Muzzle / origin Transform for healing raycast or projectile spawn. Defaults to gunTransform.")]
    [SerializeField] private Transform muzzlePoint;

    [Tooltip("Root Transform of the owning player character.")]
    [SerializeField] private Transform playerRoot;

    [Tooltip("Target point on the player's own body/chest/head the gun aims toward while holding U for self-healing.")]
    [SerializeField] private Transform selfAimTarget;

    [Header("Teammate Healing (Shooting Allies)")]
    [Tooltip("Healing amount applied per shot or per second when healing teammates.")]
    [SerializeField] private float healAmount = 20f;

    [Tooltip("Maximum healing raycast distance in meters.")]
    [SerializeField] private float maxHealRange = 25f;

    [Tooltip("Cooldown in seconds between shots in single-shot mode.")]
    [SerializeField] private float fireCooldown = 0.25f;

    [Tooltip("Mouse button or key used to fire the healing gun at teammates.")]
    [SerializeField] private KeyCode fireKey = KeyCode.Mouse0;

    [Tooltip("Single shot per click/cooldown or continuous healing while fireKey is held.")]
    [SerializeField] private FireInputMode fireInputMode = FireInputMode.FireButtonOrTrigger;

    [Tooltip("LayerMask of valid healing targets (teammates / player).")]
    [SerializeField] private LayerMask healableLayers = ~0;

    [Tooltip("Obstacle layers that block healing raycast.")]
    [SerializeField] private LayerMask obstacleLayers;

    [Header("Team & Enemy Filtering")]
    [Tooltip("Optional explicit list of valid teammate Transforms.")]
    [SerializeField] private List<Transform> explicitTeammates = new List<Transform>();

    [Tooltip("Tags treated as valid teammates (e.g., Player, Ally, Teammate).")]
    [SerializeField] private string[] teammateTags = { "Player", "Ally", "Teammate" };

    [Tooltip("Tags treated as enemies that must NEVER be healed.")]
    [SerializeField] private string[] enemyTags = { "Enemy" };

    [Tooltip("Optional: if true, also allows healing targets that do not carry an enemy tag or enemy AI component.")]
    [SerializeField] private bool allowNonEnemyWithHealth = true;

    [Header("Self-Healing (Hold U)")]
    [Tooltip("Key held down to perform self-healing.")]
    [SerializeField] private KeyCode selfHealKey = KeyCode.U;

    [Tooltip("Health restored per second while holding the self-heal key.")]
    [SerializeField] private float selfHealPerSecond = 15f;

    [Tooltip("Rotation speed (degrees/sec) when aiming the gun toward the player during self-healing or returning.")]
    [SerializeField] private float selfAimRotateSpeed = 720f;

    [Tooltip("Local Euler offset applied when aiming toward selfAimTarget during self-healing.")]
    [SerializeField] private Vector3 selfAimEulerOffset = Vector3.zero;

    [Header("Optional Projectile Reuse")]
    [Tooltip("Optional healing projectile prefab. If assigned, spawns projectile toward teammate hit point; otherwise uses direct raycast healing.")]
    [SerializeField] private GameObject healingProjectilePrefab;

    [Tooltip("Speed of spawned healing projectile if healingProjectilePrefab is assigned.")]
    [SerializeField] private float projectileSpeed = 30f;

    private float _fireTimer;
    private bool _isSelfHealing;
    private Quaternion _restLocalRotation;
    private bool _hasCachedRestRotation;

    private void Awake()
    {
        ResolveReferences();
        CacheRestRotation();
    }

    private void OnValidate()
    {
        healAmount = Mathf.Max(0f, healAmount);
        maxHealRange = Mathf.Max(0.1f, maxHealRange);
        fireCooldown = Mathf.Max(0.02f, fireCooldown);
        selfHealPerSecond = Mathf.Max(0f, selfHealPerSecond);
        selfAimRotateSpeed = Mathf.Max(10f, selfAimRotateSpeed);
        projectileSpeed = Mathf.Max(1f, projectileSpeed);
    }

    private void OnDisable()
    {
        _isSelfHealing = false;
        if (_hasCachedRestRotation && gunTransform != null)
        {
            gunTransform.localRotation = _restLocalRotation;
        }
    }

    private void Update()
    {
        ResolveReferences();

        if (_fireTimer > 0f)
        {
            _fireTimer -= Time.deltaTime;
        }

        HandleSelfHealing();
        HandleTeammateHealingInput();
        UpdateGunOrientation();
    }

    private void ResolveReferences()
    {
        if (gunTransform == null)
        {
            gunTransform = transform;
        }

        if (muzzlePoint == null)
        {
            muzzlePoint = gunTransform;
        }

        if (playerRoot == null)
        {
            Transform current = transform;
            while (current != null)
            {
                if (HasMatchingTag(current.gameObject, teammateTags))
                {
                    playerRoot = current;
                    break;
                }
                current = current.parent;
            }

            if (playerRoot == null)
            {
                playerRoot = transform.root;
            }
        }

        if (!_hasCachedRestRotation && gunTransform != null)
        {
            CacheRestRotation();
        }
    }

    private void CacheRestRotation()
    {
        if (gunTransform != null)
        {
            _restLocalRotation = gunTransform.localRotation;
            _hasCachedRestRotation = true;
        }
    }

    private void HandleSelfHealing()
    {
        bool holdingU = Input.GetKey(selfHealKey);

        if (!holdingU)
        {
            _isSelfHealing = false;
            return;
        }

        _isSelfHealing = true;

        if (playerRoot == null || selfHealPerSecond <= 0f)
        {
            return;
        }

        float amountThisFrame = selfHealPerSecond * Time.deltaTime;
        ApplyHealToTarget(playerRoot.gameObject, amountThisFrame);
    }

    private void HandleTeammateHealingInput()
    {
        // Do not block or interfere with self-healing when U is held
        if (_isSelfHealing)
        {
            return;
        }

        bool wantsFire = fireInputMode == FireInputMode.ContinuousBeamWhileHeld
            ? Input.GetKey(fireKey)
            : Input.GetKeyDown(fireKey);

        if (!wantsFire || _fireTimer > 0f)
        {
            return;
        }

        _fireTimer = fireCooldown;
        FireAtTeammate();
    }

    private void FireAtTeammate()
    {
        if (muzzlePoint == null)
        {
            return;
        }

        Vector3 origin = muzzlePoint.position;
        Vector3 direction = muzzlePoint.forward.normalized;

        RaycastHit[] hits = Physics.RaycastAll(origin, direction, maxHealRange, healableLayers, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0)
        {
            if (healingProjectilePrefab != null)
            {
                SpawnHealingProjectile(origin + direction * maxHealRange, null);
            }
            return;
        }

        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.collider == null)
            {
                continue;
            }

            // Stop raycast if blocked by an obstacle layer
            if (obstacleLayers.value != 0 && ((1 << hit.collider.gameObject.layer) & obstacleLayers.value) != 0)
            {
                if (healingProjectilePrefab != null)
                {
                    SpawnHealingProjectile(hit.point, null);
                }
                return;
            }

            GameObject candidate = ResolveTargetRoot(hit.collider.gameObject);
            if (candidate == null)
            {
                continue;
            }

            if (!IsValidTeammate(candidate))
            {
                continue;
            }

            if (healingProjectilePrefab != null)
            {
                SpawnHealingProjectile(hit.point, candidate);
            }
            else if (healAmount > 0f)
            {
                ApplyHealToTarget(candidate, healAmount);
            }

            return;
        }
    }

    private void SpawnHealingProjectile(Vector3 aimPoint, GameObject teammateTarget)
    {
        Vector3 spawnPos = muzzlePoint.position;
        Vector3 dir = (aimPoint - spawnPos);
        if (dir.sqrMagnitude < 0.0001f)
        {
            dir = muzzlePoint.forward;
        }
        dir.Normalize();

        GameObject proj = Instantiate(healingProjectilePrefab, spawnPos, Quaternion.LookRotation(dir));
        if (proj.TryGetComponent<Rigidbody>(out Rigidbody rb))
        {
            rb.linearVelocity = dir * projectileSpeed;
        }

        HealingProjectilePayload payload = proj.GetComponent<HealingProjectilePayload>();
        if (payload == null)
        {
            payload = proj.AddComponent<HealingProjectilePayload>();
        }
        payload.Initialize(this, teammateTarget, healAmount, maxHealRange);
    }

    internal void OnProjectileHit(GameObject hitObject, float amount)
    {
        if (hitObject == null || amount <= 0f)
        {
            return;
        }

        GameObject candidate = ResolveTargetRoot(hitObject);
        if (candidate != null && IsValidTeammate(candidate))
        {
            ApplyHealToTarget(candidate, amount);
        }
    }

    private void UpdateGunOrientation()
    {
        if (gunTransform == null)
        {
            return;
        }

        if (_isSelfHealing)
        {
            Vector3 targetPoint = GetSelfAimPoint();
            Vector3 toSelf = targetPoint - gunTransform.position;
            if (toSelf.sqrMagnitude > 0.0001f)
            {
                Quaternion desiredRot = Quaternion.LookRotation(toSelf.normalized) * Quaternion.Euler(selfAimEulerOffset);
                gunTransform.rotation = Quaternion.RotateTowards(
                    gunTransform.rotation,
                    desiredRot,
                    selfAimRotateSpeed * Time.deltaTime
                );
            }
        }
        else if (_hasCachedRestRotation)
        {
            gunTransform.localRotation = Quaternion.RotateTowards(
                gunTransform.localRotation,
                _restLocalRotation,
                selfAimRotateSpeed * Time.deltaTime
            );
        }
    }

    private Vector3 GetSelfAimPoint()
    {
        if (selfAimTarget != null)
        {
            return selfAimTarget.position;
        }

        if (playerRoot != null)
        {
            return playerRoot.position + Vector3.up * 1.1f;
        }

        return transform.position + Vector3.up * 0.5f;
    }

    private GameObject ResolveTargetRoot(GameObject hitObj)
    {
        if (hitObj == null)
        {
            return null;
        }

        Rigidbody rb = hitObj.GetComponentInParent<Rigidbody>();
        if (rb != null)
        {
            return rb.gameObject;
        }

        return hitObj.transform.root != null ? hitObj.transform.root.gameObject : hitObj;
    }

    public bool IsValidTeammate(GameObject target)
    {
        if (target == null)
        {
            return false;
        }

        // Explicitly reject enemies
        if (HasMatchingTag(target, enemyTags))
        {
            return false;
        }

        if (HasEnemyAIComponent(target))
        {
            return false;
        }

        // Check explicit teammate list
        for (int i = 0; i < explicitTeammates.Count; i++)
        {
            Transform ally = explicitTeammates[i];
            if (ally != null && (ally.gameObject == target || target.transform.IsChildOf(ally) || ally.IsChildOf(target.transform)))
            {
                return true;
            }
        }

        // Check configured teammate tags
        if (HasMatchingTag(target, teammateTags))
        {
            return true;
        }

        return allowNonEnemyWithHealth;
    }

    private static bool HasEnemyAIComponent(GameObject target)
    {
        Component[] components = target.GetComponentsInChildren<Component>(true);
        for (int i = 0; i < components.Length; i++)
        {
            Component c = components[i];
            if (c == null)
            {
                continue;
            }

            string typeName = c.GetType().Name;
            if (typeName.IndexOf("EnemyAI", StringComparison.OrdinalIgnoreCase) >= 0 ||
                typeName.IndexOf("EnemySpawner", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasMatchingTag(GameObject obj, string[] tags)
    {
        if (obj == null || tags == null || tags.Length == 0)
        {
            return false;
        }

        Transform t = obj.transform;
        while (t != null)
        {
            for (int i = 0; i < tags.Length; i++)
            {
                string tagCandidate = tags[i];
                if (string.IsNullOrWhiteSpace(tagCandidate))
                {
                    continue;
                }

                try
                {
                    if (t.gameObject.CompareTag(tagCandidate))
                    {
                        return true;
                    }
                }
                catch (UnityException)
                {
                    // Ignore undefined tags safely
                }
            }
            t = t.parent;
        }

        return false;
    }

    private void ApplyHealToTarget(GameObject target, float amount)
    {
        if (target == null || amount <= 0f)
        {
            return;
        }

        // First invoke standard heal methods if present on any component in target or its children
        MonoBehaviour[] behaviours = target.GetComponentsInChildren<MonoBehaviour>(true);
        bool invokedHealMethod = false;

        string[] healMethodNames = { "Heal", "RestoreHealth", "AddHealth", "ApplyHeal" };
        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour mb = behaviours[i];
            if (mb == null)
            {
                continue;
            }

            Type type = mb.GetType();
            for (int m = 0; m < healMethodNames.Length; m++)
            {
                MethodInfo method = type.GetMethod(
                    healMethodNames[m],
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null,
                    new[] { typeof(float) },
                    null
                );

                if (method != null)
                {
                    method.Invoke(mb, new object[] { amount });
                    invokedHealMethod = true;
                }
            }
        }

        // Also enforce max health clamp on any health/maxHealth fields/properties if present
        ClampHealthToMax(target);

        if (!invokedHealMethod)
        {
            target.SendMessage("Heal", amount, SendMessageOptions.DontRequireReceiver);
            ClampHealthToMax(target);
        }
    }

    private static void ClampHealthToMax(GameObject target)
    {
        MonoBehaviour[] behaviours = target.GetComponentsInChildren<MonoBehaviour>(true);
        string[] currentNames = { "currentHealth", "CurrentHealth", "health", "Health" };
        string[] maxNames = { "maxHealth", "MaxHealth", "maximumHealth", "MaximumHealth" };

        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour mb = behaviours[i];
            if (mb == null)
            {
                continue;
            }

            Type type = mb.GetType();

            if (!TryGetNumericMember(mb, type, maxNames, out float maxVal))
            {
                continue;
            }

            for (int c = 0; c < currentNames.Length; c++)
            {
                if (TryGetNumericMember(mb, type, currentNames[c], out float curVal) && curVal > maxVal)
                {
                    TrySetNumericMember(mb, type, currentNames[c], maxVal);
                }
            }
        }
    }

    private static bool TryGetNumericMember(object instance, Type type, string[] names, out float value)
    {
        for (int i = 0; i < names.Length; i++)
        {
            if (TryGetNumericMember(instance, type, names[i], out value))
            {
                return true;
            }
        }
        value = 0f;
        return false;
    }

    private static bool TryGetNumericMember(object instance, Type type, string name, out float value)
    {
        FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (field != null && field.FieldType == typeof(float))
        {
            value = (float)field.GetValue(instance);
            return true;
        }
        if (field != null && field.FieldType == typeof(int))
        {
            value = (int)field.GetValue(instance);
            return true;
        }

        PropertyInfo prop = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (prop != null && prop.CanRead && prop.PropertyType == typeof(float))
        {
            value = (float)prop.GetValue(instance);
            return true;
        }
        if (prop != null && prop.CanRead && prop.PropertyType == typeof(int))
        {
            value = (int)prop.GetValue(instance);
            return true;
        }

        value = 0f;
        return false;
    }

    private static bool TrySetNumericMember(object instance, Type type, string name, float newValue)
    {
        FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (field != null && field.FieldType == typeof(float))
        {
            field.SetValue(instance, newValue);
            return true;
        }
        if (field != null && field.FieldType == typeof(int))
        {
            field.SetValue(instance, Mathf.RoundToInt(newValue));
            return true;
        }

        PropertyInfo prop = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (prop != null && prop.CanWrite && prop.PropertyType == typeof(float))
        {
            prop.SetValue(instance, newValue);
            return true;
        }
        if (prop != null && prop.CanWrite && prop.PropertyType == typeof(int))
        {
            prop.SetValue(instance, Mathf.RoundToInt(newValue));
            return true;
        }

        return false;
    }

    private sealed class HealingProjectilePayload : MonoBehaviour
    {
        private HealingGun _owner;
        private GameObject _intendedTarget;
        private float _healAmount;
        private float _maxDistance;
        private Vector3 _startPos;
        private bool _consumed;

        public void Initialize(HealingGun owner, GameObject intendedTarget, float amount, float maxDistance)
        {
            _owner = owner;
            _intendedTarget = intendedTarget;
            _healAmount = amount;
            _maxDistance = maxDistance;
            _startPos = transform.position;
            _consumed = false;
        }

        private void Update()
        {
            if (Vector3.Distance(_startPos, transform.position) > _maxDistance)
            {
                Destroy(gameObject);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            HandleHit(other != null ? other.gameObject : null);
        }

        private void OnCollisionEnter(Collision collision)
        {
            HandleHit(collision != null && collision.collider != null ? collision.collider.gameObject : null);
        }

        private void HandleHit(GameObject hitObj)
        {
            if (_consumed || hitObj == null || _owner == null)
            {
                return;
            }

            if (_intendedTarget != null && hitObj != _intendedTarget && !hitObj.transform.IsChildOf(_intendedTarget.transform))
            {
                return;
            }

            _consumed = true;
            _owner.OnProjectileHit(hitObj, _healAmount);
            Destroy(gameObject);
        }
    }
}