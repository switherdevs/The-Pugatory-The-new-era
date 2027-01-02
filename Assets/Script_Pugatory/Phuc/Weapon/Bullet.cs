using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class TagSelectorAttribute : PropertyAttribute { }

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(Collider))]
public class Bullet : MonoBehaviour
{
    [Header("Settings")]
    [SerializeField] private float speed = 50f;
    [SerializeField] private float lifeTime = 5f;
    [SerializeField] private float damage = 20f;
    [SerializeField] private float hitCastRadius = 0.04f;
    [SerializeField] private HealthSystem.LoaiDoiTuong pheMucTieu = HealthSystem.LoaiDoiTuong.QuaiVat;

    [Header("Stun / Body Part Effect")]
    [Tooltip("Bật nếu đây là loại đạn có khả năng gây choáng khi trúng vùng Thân (vùng Đầu luôn gây choáng).")]
    [SerializeField] private bool gayChoangKhiTrungThan = false;

    [Header("Physics Impact Settings")]
    [Tooltip("Lực đẩy tác động lên vật thể có Rigidbody khi trúng đạn (không áp dụng cho NavMeshAgent).")]
    [SerializeField] private float hitForce = 15f;

    [Header("Collision Targets (Dropdown)")]
    [TagSelector]
    [SerializeField] private string targetTag = "Wall";
    [SerializeField] private LayerMask groundLayer;

    [Header("Damage Popup Settings (Hiện Ngay Khi Trúng)")]
    [Tooltip("Bật/tắt hiện Damage Popup 3D ngay khi trúng mục tiêu.")]
    [SerializeField] private bool hienThiDamagePopup = true;

    [Tooltip("Cho phép hiện popup khi trúng Player (mặc định TẮT, chỉ hiện với Quái vật).")]
    [SerializeField] private bool hienThiPopupVoiPlayer = false;

    [Tooltip("Prefab gắn script DamagePopup3D (TextMeshPro 3D).")]
    [SerializeField] private DamagePopup3D damagePopupPrefab;

    [Tooltip("Độ lệch vị trí cộng thêm tính từ điểm va chạm / tâm collider.")]
    [SerializeField] private Vector3 popupOffset = new Vector3(0f, 0.25f, 0f);

    [Tooltip("Độ lệch ngẫu nhiên nhẹ để các số sát thương không đè khít nhau.")]
    [SerializeField] private float popupJitter = 0.15f;

    [Header("Effects & Impact Audio")]
    [SerializeField] private GameObject bulletHolePrefab;
    [SerializeField] private GameObject dustEffectPrefab;
    [Tooltip("Khoảng cách bù trừ đẩy lỗ đạn lùi ra xa bề mặt để không bị chìm lấp.")]
    [SerializeField] private float offsetDistance = 0.005f;

    [SerializeField] private AudioClip impactAudioClip;
    [Range(0f, 1f)]
    [SerializeField] private float impactVolume = 0.45f;
    [SerializeField] private float banKinhTiengVaCham = 7f;
    [SerializeField] private bool hienThiVongTronAmThanh = true;
    [SerializeField] private Color mauVongTronVaCham = new Color(0.2f, 0.85f, 1f, 0.9f);
    [SerializeField][Range(16, 128)] private int soDoanVongTron = 48;

    private static readonly List<GameObject> activeBulletHoles = new List<GameObject>();
    private const int maxBulletHoles = 30;

    private Rigidbody rb;
    private Collider bulletCollider;
    private Transform ownerRoot;
    private bool ownerIsAlly;
    private Vector3 moveDirection = Vector3.forward;
    private bool hasCollided;
    private bool hasDamaged;
    private Vector3 lastPosition;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        bulletCollider = GetComponent<Collider>();

        if (rb != null)
        {
            rb.useGravity = false;
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.None;
            rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
        }

        if (bulletCollider != null)
        {
            bulletCollider.isTrigger = true;
        }

        moveDirection = transform.forward.sqrMagnitude > 0.0001f ? transform.forward.normalized : Vector3.forward;
        lastPosition = transform.position;
    }

    private void Start()
    {
        DamageDealer dealer = GetComponent<DamageDealer>();
        if (dealer != null)
        {
            dealer.enabled = false;
        }

        if (transform.forward.sqrMagnitude > 0.0001f)
        {
            moveDirection = transform.forward.normalized;
        }

        lastPosition = transform.position;
        Destroy(gameObject, Mathf.Max(0.05f, lifeTime));

        IgnoreOwnerAndAlliedCollisions();
    }

    private void IgnoreOwnerAndAlliedCollisions()
    {
        if (bulletCollider == null) return;

        if (ownerRoot != null)
        {
            Collider[] ownerCols = ownerRoot.GetComponentsInChildren<Collider>(true);
            IgnoreColliderArray(ownerCols);
        }

        HealthSystem.LoaiDoiTuong pheDongDoi = pheMucTieu == HealthSystem.LoaiDoiTuong.QuaiVat
            ? HealthSystem.LoaiDoiTuong.NguoiChoi
            : HealthSystem.LoaiDoiTuong.QuaiVat;

        HealthSystem[] allHealths = FindObjectsByType<HealthSystem>(FindObjectsSortMode.None);
        for (int i = 0; i < allHealths.Length; i++)
        {
            HealthSystem hp = allHealths[i];
            if (hp != null && hp.Phe == pheDongDoi)
            {
                IgnoreColliderArray(hp.GetComponentsInChildren<Collider>(true));
            }
        }

        // Ally-fired bullets: squadmates are plain capsules with NO HealthSystem, so they are not
        // covered by the faction pass above. Ignore every squadmate and the Player explicitly so
        // the guard is self-contained in Bullet (not dependent on the caller).
        if (ownerIsAlly)
        {
            SquadTeammate[] mates = FindObjectsByType<SquadTeammate>(FindObjectsSortMode.None);
            for (int i = 0; i < mates.Length; i++)
            {
                if (mates[i] == null) continue;
                IgnoreColliderArray(mates[i].GetComponentsInChildren<Collider>(true));
            }

            Transform playerRoot = ResolvePlayerRoot();
            if (playerRoot != null)
            {
                IgnoreColliderArray(playerRoot.GetComponentsInChildren<Collider>(true));
            }
        }
    }

    private void IgnoreColliderArray(Collider[] cols)
    {
        if (cols == null) return;
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] != null)
            {
                Physics.IgnoreCollision(bulletCollider, cols[i], true);
            }
        }
    }

    private Transform ResolvePlayerRoot()
    {
        SquadManager mgr = SquadManager.Instance;
        if (mgr != null && mgr.PlayerTransform != null) return mgr.PlayerTransform.root;

        GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
        return playerObj != null ? playerObj.transform.root : null;
    }

    public void Initialize(Vector3 direction)
    {
        if (direction.sqrMagnitude > 0.0001f)
        {
            moveDirection = direction.normalized;
            transform.rotation = Quaternion.LookRotation(moveDirection, Vector3.up);
        }
        lastPosition = transform.position;
    }

    public void SetDamage(float amount)
    {
        damage = Mathf.Max(0f, amount);
    }

    public void SetOwner(Transform owner)
    {
        ownerRoot = owner != null ? owner.root : null;
        ownerIsAlly = owner != null && IsAllyTransform(owner);
        IgnoreOwnerAndAlliedCollisions();
    }

    /// <summary>
    /// Ally-fired bullets must never be able to damage the Player or any squadmate, even though
    /// squadmates are plain capsules without a HealthSystem. When the owner is an ally, every
    /// collider that belongs to the Player or to a SquadTeammate is treated as friendly.
    /// </summary>
    private static bool IsAllyTransform(Transform t)
    {
        if (t == null) return false;
        if (t.GetComponentInParent<SquadTeammate>() != null) return true;
        if (t.CompareTag("Ally")) return true;
        int allyLayer = LayerMask.NameToLayer("Ally");
        return allyLayer >= 0 && t.gameObject.layer == allyLayer;
    }

    private static bool IsPlayerTransform(Transform t)
    {
        if (t == null) return false;
        HealthSystem hp = t.GetComponentInParent<HealthSystem>();
        if (hp != null && hp.Phe == HealthSystem.LoaiDoiTuong.NguoiChoi) return true;
        return t.CompareTag("Player");
    }

    private bool IsFriendlyTarget(GameObject obj)
    {
        if (obj == null) return false;
        if (ownerRoot != null && obj.transform.root == ownerRoot) return true;

        // Ally bullets: Player and every squadmate are strictly friendly regardless of HealthSystem.
        if (ownerIsAlly)
        {
            if (IsAllyTransform(obj.transform)) return true;
            if (IsPlayerTransform(obj.transform)) return true;
        }

        HealthSystem hp = obj.GetComponentInParent<HealthSystem>();
        return hp != null && hp.Phe != pheMucTieu;
    }

    private void Update()
    {
        if (hasCollided) return;

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        Vector3 startPos = lastPosition;
        float stepDistance = Mathf.Max(0f, speed) * dt;
        Vector3 nextPos = startPos + moveDirection * stepDistance;

        float castRadius = Mathf.Max(0.005f, hitCastRadius);
        if (stepDistance > 0.0001f &&
            Physics.SphereCast(startPos, castRadius, moveDirection, out RaycastHit hit, stepDistance + castRadius, ~0, QueryTriggerInteraction.Collide))
        {
            if (IsIgnoredOwner(hit.collider) || IsFriendlyTarget(hit.collider.gameObject))
            {
                transform.position = nextPos;
                lastPosition = nextPos;
                return;
            }

            if (IsValidTarget(hit.collider.gameObject))
            {
                hasCollided = true;
                Vector3 impactPoint = hit.point.sqrMagnitude > 0.0001f ? hit.point : startPos + moveDirection * hit.distance;
                Vector3 impactNormal = hit.normal.sqrMagnitude > 0.0001f ? hit.normal : -moveDirection;
                transform.position = impactPoint;
                ProcessImpact(hit.collider, impactPoint, impactNormal, hit.transform);
                Destroy(gameObject);
                return;
            }
        }

        transform.position = nextPos;
        lastPosition = nextPos;
    }

    private bool IsIgnoredOwner(Collider col)
    {
        if (col == null) return true;
        if (col == bulletCollider) return true;
        return ownerRoot != null && col.transform.root == ownerRoot;
    }

    private EnemyBodyPartHitbox FindBodyPartHitbox(GameObject obj)
    {
        if (obj == null) return null;
        EnemyBodyPartHitbox hitbox = obj.GetComponent<EnemyBodyPartHitbox>();
        return hitbox != null ? hitbox : obj.GetComponentInParent<EnemyBodyPartHitbox>();
    }

    private bool IsValidTarget(GameObject obj)
    {
        if (obj == null || IsFriendlyTarget(obj)) return false;

        EnemyBodyPartHitbox hitbox = FindBodyPartHitbox(obj);
        if (hitbox != null)
        {
            HealthSystem hitboxHp = hitbox.GetComponentInParent<HealthSystem>();
            if (hitboxHp == null) return true;
            return !hitboxHp.DaChet && hitboxHp.Phe == pheMucTieu;
        }

        HealthSystem hp = obj.GetComponentInParent<HealthSystem>();
        if (hp != null && !hp.DaChet && hp.Phe == pheMucTieu)
        {
            return true;
        }

        if (IsInGroundLayer(obj)) return true;

        if (!string.IsNullOrEmpty(targetTag))
        {
            Transform current = obj.transform;
            while (current != null)
            {
                if (current.CompareTag(targetTag))
                {
                    return true;
                }
                current = current.parent;
            }
        }

        return false;
    }

    private bool IsInGroundLayer(GameObject obj)
    {
        return ((1 << obj.layer) & groundLayer.value) != 0;
    }

    private static Vector3 GetSafeContactPoint(Collider col, Vector3 fallbackPoint)
    {
        if (col == null) return fallbackPoint;

        bool supportsClosestPoint =
            col is BoxCollider ||
            col is SphereCollider ||
            col is CapsuleCollider ||
            (col is MeshCollider meshCol && meshCol.convex);

        if (supportsClosestPoint)
        {
            return col.ClosestPoint(fallbackPoint);
        }

        Vector3 closestOnBounds = col.ClosestPointOnBounds(fallbackPoint);
        return closestOnBounds.sqrMagnitude > 0.0001f ? closestOnBounds : col.bounds.center;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (hasCollided || IsIgnoredOwner(other) || IsFriendlyTarget(other.gameObject)) return;

        if (IsValidTarget(other.gameObject))
        {
            hasCollided = true;

            Vector3 rayOrigin = transform.position + (moveDirection * 0.2f);
            Vector3 rayDir = -moveDirection;
            Vector3 contactPoint = transform.position;
            Vector3 contactNormal = -moveDirection;

            if (other.Raycast(new Ray(rayOrigin, rayDir), out RaycastHit hit, 0.5f))
            {
                contactPoint = hit.point;
                contactNormal = hit.normal;
            }
            else
            {
                contactPoint = GetSafeContactPoint(other, transform.position);
            }

            ProcessImpact(other, contactPoint, contactNormal, other.transform);
            Destroy(gameObject);
        }
    }

    private void ProcessImpact(Collider hitCollider, Vector3 contactPoint, Vector3 contactNormal, Transform hitTransform)
    {
        EnemyNoiseBus.Emit(contactPoint, 10f, NoiseKind.BulletImpact, null, false);

        if (hitCollider == null || IsFriendlyTarget(hitCollider.gameObject))
        {
            return;
        }

        if (!hasDamaged)
        {
            EnemyBodyPartHitbox bodyPart = FindBodyPartHitbox(hitCollider.gameObject);
            HealthSystem heThongMau = hitCollider.GetComponentInParent<HealthSystem>();
            bool hopLePhe = heThongMau == null || (!heThongMau.DaChet && heThongMau.Phe == pheMucTieu);

            if (hopLePhe && damage > 0f)
            {
                hasDamaged = true;

                bool trungDau = bodyPart != null && bodyPart.VungCoThe == EnemyBodyPartHitbox.LoaiVungCoThe.Dau;

                if (bodyPart != null)
                {
                    bodyPart.NhanDan(damage, gayChoangKhiTrungThan, contactPoint);
                }
                else if (heThongMau != null)
                {
                    heThongMau.NhanSatThuong(damage);
                }

                if (heThongMau != null)
                {
                    SpawnDamagePopup(heThongMau, hitCollider, contactPoint, damage, trungDau);
                }
            }
        }

        if (hitTransform != null && hitForce > 0f)
        {
            NavMeshAgent agent = hitTransform.GetComponentInParent<NavMeshAgent>();
            if (agent == null)
            {
                Rigidbody hitRb = hitTransform.GetComponentInParent<Rigidbody>();
                if (hitRb != null && !hitRb.isKinematic)
                {
                    Vector3 forceDir = (moveDirection + Vector3.up * 0.2f).normalized;
                    hitRb.AddForce(forceDir * hitForce, ForceMode.Impulse);
                }
            }
        }

        if (impactAudioClip != null)
        {
            AudioSource.PlayClipAtPoint(impactAudioClip, contactPoint, Mathf.Clamp01(impactVolume));
        }

        bool isGround = IsInGroundLayer(hitCollider.gameObject);
        SpawnEffects(contactPoint, contactNormal, isGround, hitTransform);
    }

    private void SpawnDamagePopup(
        HealthSystem mucTieu,
        Collider colliderTrung,
        Vector3 diemVaCham,
        float luongSatThuong,
        bool laTrungDau)
    {
        if (!hienThiDamagePopup || damagePopupPrefab == null || mucTieu == null || luongSatThuong <= 0f)
            return;

        if (mucTieu.Phe == HealthSystem.LoaiDoiTuong.NguoiChoi && !hienThiPopupVoiPlayer)
            return;

        Vector3 gocViTri = diemVaCham.sqrMagnitude > 0.0001f
            ? diemVaCham
            : (colliderTrung != null ? colliderTrung.bounds.center : mucTieu.transform.position);

        Vector3 jitter = new Vector3(
            Random.Range(-popupJitter, popupJitter),
            Random.Range(-popupJitter * 0.4f, popupJitter),
            Random.Range(-popupJitter, popupJitter)
        );

        Vector3 viTriSpawn = gocViTri + popupOffset + jitter;

        DamagePopup3D popup = Instantiate(damagePopupPrefab, viTriSpawn, Quaternion.identity);
        if (popup != null)
        {
            popup.transform.SetParent(null, true);
            popup.HienThi(luongSatThuong, laTrungDau);
        }
    }

    private void SpawnEffects(Vector3 point, Vector3 normal, bool isGround, Transform hitTransform)
    {
        if (bulletHolePrefab != null)
        {
            Quaternion rot = (isGround && Mathf.Abs(normal.y) > 0.95f)
                ? Quaternion.Euler(90f, transform.eulerAngles.y, 0f)
                : Quaternion.LookRotation(-normal, Vector3.up);

            Vector3 pos = point + (normal * offsetDistance);
            GameObject hole = Instantiate(bulletHolePrefab, pos, rot);

            if (hitTransform != null)
            {
                hole.transform.SetParent(hitTransform, true);
            }

            activeBulletHoles.Add(hole);

            if (activeBulletHoles.Count > maxBulletHoles)
            {
                if (activeBulletHoles[0] != null)
                {
                    Destroy(activeBulletHoles[0]);
                }
                activeBulletHoles.RemoveAt(0);
            }

            Destroy(hole, 10f);
        }

        if (dustEffectPrefab != null)
        {
            Quaternion baseRot = Quaternion.LookRotation(normal);
            Quaternion randomRot = baseRot * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));

            Vector3 dustPos = point + (normal * 0.005f);
            GameObject dust = Instantiate(dustEffectPrefab, dustPos, randomRot);

            if (hitTransform != null)
            {
                dust.transform.SetParent(hitTransform, true);
            }

            ParticleSystem ps = dust.GetComponentInChildren<ParticleSystem>();
            if (ps != null)
            {
                float totalDuration = ps.main.duration + ps.main.startLifetime.constantMax;
                Destroy(dust, Mathf.Max(totalDuration, 2f));
            }
            else
            {
                Destroy(dust, 3f);
            }
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (!hienThiVongTronAmThanh || banKinhTiengVaCham <= 0f) return;
        int segs = Mathf.Max(16, soDoanVongTron);
        Gizmos.color = mauVongTronVaCham;
        float buocGoc = (Mathf.PI * 2f) / segs;
        Vector3 diemTruoc = transform.position + new Vector3(banKinhTiengVaCham, 0f, 0f);
        for (int i = 1; i <= segs; i++)
        {
            float goc = buocGoc * i;
            Vector3 diemTiep = transform.position + new Vector3(Mathf.Cos(goc) * banKinhTiengVaCham, 0f, Mathf.Sin(goc) * banKinhTiengVaCham);
            Gizmos.DrawLine(diemTruoc, diemTiep);
            diemTruoc = diemTiep;
        }
    }
}