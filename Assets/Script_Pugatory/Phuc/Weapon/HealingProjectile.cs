using System;
using System.Reflection;
using UnityEngine;

public class HealingProjectile : MonoBehaviour
{
    [Header("Projectile Movement & Lifetime")]
    [Tooltip("Default movement speed (units/sec) if not overridden by spawner.")]
    [SerializeField] private float speed = 30f;

    [Tooltip("Default heal amount if not overridden by spawner.")]
    [SerializeField] private float healAmount = 20f;

    [Tooltip("Maximum travel distance before auto-destroying.")]
    [SerializeField] private float maxDistance = 25f;

    [Tooltip("Maximum lifetime in seconds before auto-destroying.")]
    [SerializeField] private float lifeTime = 4f;

    [Header("Team & Enemy Filtering")]
    [Tooltip("Tags treated as valid teammates.")]
    [SerializeField] private string[] teammateTags = { "Player", "Ally", "Teammate" };

    [Tooltip("Tags treated as enemies that must NEVER be healed.")]
    [SerializeField] private string[] enemyTags = { "Enemy" };

    [Tooltip("Allow healing targets that do not carry enemy tags or enemy AI components.")]
    [SerializeField] private bool allowNonEnemyWithHealth = true;

    [Header("Optional Hit Effect")]
    [Tooltip("Optional particle/effect prefab spawned on valid heal hit.")]
    [SerializeField] private GameObject hitEffectPrefab;

    private static readonly string[] HealMethodNames = { "HoiMau", "Heal", "RestoreHealth", "AddHealth", "ApplyHeal" };
    private static readonly string[] CurrentHealthNames = { "mauHienTai", "currentHealth", "CurrentHealth", "health", "Health" };
    private static readonly string[] MaxHealthNames = { "mauToiDa", "maxHealth", "MaxHealth", "maximumHealth", "MaximumHealth" };

    private Rigidbody _rb;
    private bool _hasRigidbody;
    private GameObject _ownerRoot;
    private GameObject _intendedTarget;
    private HealingGun _sourceGun;
    private Vector3 _startPos;
    private float _lifeTimer;
    private bool _consumed;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        _hasRigidbody = _rb != null;
        _startPos = transform.position;
        _lifeTimer = Mathf.Max(0.1f, lifeTime);
    }

    public void Initialize(
        float amount,
        float moveSpeed,
        float maxRange,
        GameObject ownerRoot = null,
        GameObject intendedTarget = null,
        GameObject hitVfx = null,
        HealingGun sourceGun = null)
    {
        healAmount = Mathf.Max(0f, amount);
        speed = Mathf.Max(0.1f, moveSpeed);
        maxDistance = Mathf.Max(0.1f, maxRange);
        _ownerRoot = ownerRoot;
        _intendedTarget = intendedTarget;
        _sourceGun = sourceGun;

        if (hitVfx != null)
        {
            hitEffectPrefab = hitVfx;
        }

        _startPos = transform.position;

        if (_hasRigidbody)
        {
            _rb.linearVelocity = transform.forward * speed;
        }
    }

    private void Update()
    {
        if (_consumed)
        {
            return;
        }

        _lifeTimer -= Time.deltaTime;
        float traveled = Vector3.Distance(_startPos, transform.position);

        if (_lifeTimer <= 0f || traveled >= maxDistance)
        {
            Destroy(gameObject);
            return;
        }

        if (!_hasRigidbody)
        {
            transform.position += transform.forward * (speed * Time.deltaTime);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other == null)
        {
            return;
        }

        HandleHit(other.gameObject, other.ClosestPoint(transform.position));
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision == null || collision.collider == null)
        {
            return;
        }

        Vector3 hitPoint = collision.contactCount > 0
            ? collision.GetContact(0).point
            : transform.position;

        HandleHit(collision.collider.gameObject, hitPoint);
    }

    private void HandleHit(GameObject hitObj, Vector3 hitPoint)
    {
        if (_consumed || hitObj == null)
        {
            return;
        }

        GameObject candidate = ResolveTargetRoot(hitObj);
        if (candidate == null)
        {
            return;
        }

        if (_ownerRoot != null &&
            (candidate == _ownerRoot || candidate.transform.IsChildOf(_ownerRoot.transform) || _ownerRoot.transform.IsChildOf(candidate.transform)))
        {
            return;
        }

        if (_intendedTarget != null &&
            candidate != _intendedTarget &&
            !candidate.transform.IsChildOf(_intendedTarget.transform) &&
            !_intendedTarget.transform.IsChildOf(candidate.transform))
        {
            return;
        }

        _consumed = true;

        if (IsValidTeammate(candidate) && healAmount > 0f)
        {
            if (ApplyHealToTarget(candidate, healAmount, out float actualHealed))
            {
                if (_sourceGun != null)
                {
                    _sourceGun.NotifyProjectileHealed(candidate, actualHealed);
                }

                if (hitEffectPrefab != null)
                {
                    Instantiate(hitEffectPrefab, hitPoint, Quaternion.identity);
                }
            }
        }

        Destroy(gameObject);
    }

    private static GameObject ResolveTargetRoot(GameObject hitObj)
    {
        if (hitObj == null)
        {
            return null;
        }

        HealthSystem hs = hitObj.GetComponentInParent<HealthSystem>();
        if (hs != null)
        {
            return hs.gameObject;
        }

        Rigidbody rb = hitObj.GetComponentInParent<Rigidbody>();
        if (rb != null)
        {
            return rb.gameObject;
        }

        return hitObj.transform.root != null ? hitObj.transform.root.gameObject : hitObj;
    }

    private bool IsValidTeammate(GameObject target)
    {
        if (target == null)
        {
            return false;
        }

        HealthSystem hs = target.GetComponentInParent<HealthSystem>();
        if (hs != null)
        {
            if (hs.DaChet || hs.Phe == HealthSystem.LoaiDoiTuong.QuaiVat)
            {
                return false;
            }
            if (hs.Phe == HealthSystem.LoaiDoiTuong.NguoiChoi)
            {
                return true;
            }
        }

        if (HasMatchingTag(target, enemyTags) || HasEnemyAIComponent(target))
        {
            return false;
        }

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

    private static bool ApplyHealToTarget(GameObject target, float amount, out float actualHealed)
    {
        actualHealed = 0f;
        if (target == null || amount <= 0f)
        {
            return false;
        }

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

        bool hasSnapshot = TryGetNumericMemberSnapshot(target, out float beforeCur, out float beforeMax);
        if (hasSnapshot && beforeMax > 0f && beforeCur >= beforeMax - 0.0001f)
        {
            return false;
        }

        MonoBehaviour[] behaviours = target.GetComponentsInChildren<MonoBehaviour>(true);
        bool invokedHealMethod = false;

        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour mb = behaviours[i];
            if (mb == null)
            {
                continue;
            }

            Type type = mb.GetType();
            for (int m = 0; m < HealMethodNames.Length; m++)
            {
                MethodInfo method = type.GetMethod(
                    HealMethodNames[m],
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null,
                    new[] { typeof(float) },
                    null
                );

                if (method != null)
                {
                    method.Invoke(mb, new object[] { amount });
                    invokedHealMethod = true;
                    break;
                }
            }
        }

        ClampHealthToMax(target);

        if (!invokedHealMethod)
        {
            target.SendMessage("HoiMau", amount, SendMessageOptions.DontRequireReceiver);
            target.SendMessage("Heal", amount, SendMessageOptions.DontRequireReceiver);
            ClampHealthToMax(target);
        }

        if (TryGetNumericMemberSnapshot(target, out float afterCur, out _))
        {
            actualHealed = Mathf.Max(0f, afterCur - beforeCur);
            return actualHealed > 0.0001f;
        }

        if (invokedHealMethod)
        {
            actualHealed = amount;
            return true;
        }

        return false;
    }

    private static bool TryGetNumericMemberSnapshot(GameObject target, out float current, out float max)
    {
        current = 0f;
        max = 0f;
        if (target == null) return false;

        MonoBehaviour[] behaviours = target.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour mb = behaviours[i];
            if (mb == null) continue;

            Type type = mb.GetType();
            if (TryGetNumericMember(mb, type, CurrentHealthNames, out current))
            {
                TryGetNumericMember(mb, type, MaxHealthNames, out max);
                return true;
            }
        }

        return false;
    }

    private static void ClampHealthToMax(GameObject target)
    {
        MonoBehaviour[] behaviours = target.GetComponentsInChildren<MonoBehaviour>(true);

        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour mb = behaviours[i];
            if (mb == null)
            {
                continue;
            }

            Type type = mb.GetType();
            if (!TryGetNumericMember(mb, type, MaxHealthNames, out float maxVal))
            {
                continue;
            }

            for (int c = 0; c < CurrentHealthNames.Length; c++)
            {
                if (TryGetNumericMember(mb, type, CurrentHealthNames[c], out float curVal) && curVal > maxVal)
                {
                    TrySetNumericMember(mb, type, CurrentHealthNames[c], maxVal);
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
}