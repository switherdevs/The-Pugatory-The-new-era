using System.Collections.Generic;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

public enum WeaponCategory
{
    PrimaryWeapon = 0,   // Index 0: Vu khi chinh
    SecondaryWeapon = 1, // Index 1: Vu khi phu
    MeleeWeapon = 2,     // Index 2: Can chien
    Grenade = 3,         // Index 3: Luu dan / Flashbang
    SupportGear = 4,     // Index 4: Thiet bi ho tro
    Shield = 5           // Index 5 (Slot 6): Khien
}

public enum WeaponHoldState
{
    Unassigned = -1,
    Dropped = 0,
    Held = 1
}

/// <summary>
/// Thuoc tinh hien thi Dropdown danh sach Layer co san trong Unity (-1 = Giu layer goc / Tu tim).
/// </summary>
public class SingleLayerDropdownAttribute : PropertyAttribute
{
    public bool AllowKeepOriginal { get; }

    public SingleLayerDropdownAttribute(bool allowKeepOriginal = true)
    {
        AllowKeepOriginal = allowKeepOriginal;
    }
}

#if UNITY_EDITOR
[CustomPropertyDrawer(typeof(SingleLayerDropdownAttribute))]
public class SingleLayerDropdownDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        SingleLayerDropdownAttribute attr = (SingleLayerDropdownAttribute)attribute;

        string[] projectLayers = new string[32];
        for (int i = 0; i < 32; i++)
        {
            string layerName = LayerMask.LayerToName(i);
            projectLayers[i] = string.IsNullOrEmpty(layerName) ? $"Layer {i} (Unused)" : layerName;
        }

        string[] options;
        int selectedPopupIndex;

        if (attr.AllowKeepOriginal)
        {
            options = new string[33];
            options[0] = "Giu Layer Goc / Tu Tim";
            for (int i = 0; i < 32; i++)
            {
                options[i + 1] = projectLayers[i];
            }
            selectedPopupIndex = property.intValue < 0 ? 0 : Mathf.Clamp(property.intValue + 1, 1, 32);
        }
        else
        {
            options = projectLayers;
            selectedPopupIndex = Mathf.Clamp(property.intValue, 0, 31);
        }

        EditorGUI.BeginProperty(position, label, property);
        Rect fieldRect = EditorGUI.PrefixLabel(position, GUIUtility.GetControlID(FocusType.Passive), label);
        int newPopupIndex = EditorGUI.Popup(fieldRect, selectedPopupIndex, options);

        if (attr.AllowKeepOriginal)
        {
            property.intValue = (newPopupIndex == 0) ? -1 : (newPopupIndex - 1);
        }
        else
        {
            property.intValue = newPopupIndex;
        }

        EditorGUI.EndProperty();
    }
}
#endif

public class WeaponClassifier : MonoBehaviour
{
    [Header("Phan Loai Vu Khi (6 Nhom = Index 0..5)")]
    [Tooltip("Chon loai cua vu khi nay: 0 Vu khi chinh, 1 Vu khi phu, 2 Can chien, 3 Luu dan/Flashbang, 4 Thiet bi ho tro, 5 Khien (Slot 6).")]
    [SerializeField] private WeaponCategory category = WeaponCategory.PrimaryWeapon;

    [Tooltip("Neu bat, script se tu doan loai vu khi dua tren component/ten khi chua tu chon.")]
    [SerializeField] private bool autoDetectIfUnset = true;

    [Header("Ban Kinh Nhat Vu Khi (Pickup Radius)")]
    [Tooltip("Bat/tat bat buoc phai nam trong ban kinh moi duoc phep nhat vu khi.")]
    [SerializeField] private bool requirePickupRadius = true;

    [Tooltip("Ban kinh nhat vu khi (don vi met). Phai gan trong khoang nay moi nhat duoc.")]
    [Min(0.1f)]
    [SerializeField] private float pickupRadius = 2.5f;

    [Tooltip("Neu bat, chi tinh khoang cach theo mat phang XZ (tranh lech do cao pivot Player/vu khi).")]
    [SerializeField] private bool useHorizontalDistanceXZ = false;

    [Tooltip("Diem tam tuy chon de do ban kinh nhat (neu de trong se dung vi tri vu khi hien tai).")]
    [SerializeField] private Transform pickupAnchorOverride;

    [Tooltip("Hien thi vong ban kinh nhat vu khi trong Scene view khi chon object.")]
    [SerializeField] private bool drawPickupGizmo = true;

    [Header("Tu Dong Doi Layer Khi Nhat / Vut Vu Khi")]
    [Tooltip("Bat/tat tu dong doi layer theo trang thai duoc Player cam hay nam ngoai.")]
    [SerializeField] private bool autoSwitchLayerOnEquipDrop = true;

    [Tooltip("Ap dung doi layer cho ca cac GameObject con ben trong vu khi.")]
    [SerializeField] private bool applyToChildren = true;

    [Tooltip("Dropdown chon Layer vu khi khi duoc Player cam / nhat len (mac dinh tu tim layer 'Weapon' neu chon 'Giu Layer Goc / Tu Tim').")]
    [SingleLayerDropdown(allowKeepOriginal: true)]
    [SerializeField] private int weaponLayerIndex = -1;

    [Tooltip("Dropdown chon Layer khi vu khi KHONG duoc Player cam / bi vut ra (mac dinh la Default = 0).")]
    [SingleLayerDropdown(allowKeepOriginal: false)]
    [SerializeField] private int unheldLayerIndex = 0;

    [Header("Outline Khi Vut / Nhat (Material)")]
    [Tooltip("Bat/tat tu dong bat Outline Material khi vut vu khi va tat khi nhat vu khi.")]
    [SerializeField] private bool autoToggleOutlineOnDropPickup = true;

    [Tooltip("Material outline se duoc gan them len mesh khi vu khi bi vut ra ngoai.")]
    [SerializeField] private Material outlineMaterial;

    [Tooltip("Danh sach Renderer/Mesh can bat/tat outline. Neu de trong se tu lay tat ca Renderer con.")]
    [SerializeField] private Renderer[] targetMeshRenderers;

    [Tooltip("Neu bat, se tu nhan dien material co ten/shader chua 'outline' neu khong gan Outline Material.")]
    [SerializeField] private bool autoDetectOutlineMaterial = false;

    [Tooltip("Neu bat, giu outline ngay ca khi dang cam (mac dinh tat khi nhat).")]
    [SerializeField] private bool keepOutlineWhenHeld = false;

    private bool hasManualCategory = false;
    private int defaultLayerIndex = 0;
    private int cachedInitialLayerIndex = -1;
    private bool hasCachedInitialLayer = false;
    private bool lastHeldState = false;
    private bool hasEvaluatedHeldState = false;
    private bool lastOutlineEnabledState = false;
    private bool hasEvaluatedOutlineState = false;
    private Transform[] cachedChildTransforms;
    private readonly Dictionary<Renderer, Material[]> originalRendererMaterials = new Dictionary<Renderer, Material[]>();
    private readonly List<Material> tempMaterialsList = new List<Material>(8);

    // Squad layer rule: when a teammate owns the weapon, the layer is pinned to this value
    // (Default = 0) both while held and after it is dropped, overriding the "Weapon" layer rule.
    private bool squadLayerOverrideActive = false;
    private int squadLayerOverride = 0;
    private bool squadLayerOverrideChildren = true;

    public WeaponCategory Category => category;

    // Tra ve dung index tuong ung (0..5) de WeaponSwitcher nhan dien
    public int SlotIndex => (int)category;

    public bool IsHeldByPlayer => CheckIsHeldByPlayer();

    public bool IsDropped => !CheckIsHeldByPlayer();

    public WeaponHoldState HoldState => CheckIsHeldByPlayer() ? WeaponHoldState.Held : WeaponHoldState.Dropped;

    public bool RequirePickupRadius => requirePickupRadius;

    public float PickupRadius => Mathf.Max(0.1f, pickupRadius);

    public bool SquadLayerOverrideActive => squadLayerOverrideActive;
    public int SquadLayerOverride => squadLayerOverride;

    public Material OutlineMaterial
    {
        get => outlineMaterial;
        set
        {
            outlineMaterial = value;
            EvaluateAndApplyOutlineState(forceApply: true);
        }
    }

    private Vector3 PickupWorldOrigin => pickupAnchorOverride != null ? pickupAnchorOverride.position : transform.position;

    private void OnValidate()
    {
        hasManualCategory = true;
        pickupRadius = Mathf.Max(0.1f, pickupRadius);

        defaultLayerIndex = LayerMask.NameToLayer("Default");
        if (defaultLayerIndex < 0) defaultLayerIndex = 0;
        if (unheldLayerIndex < 0 || unheldLayerIndex >= 32) unheldLayerIndex = defaultLayerIndex;
    }

    private void Awake()
    {
        pickupRadius = Mathf.Max(0.1f, pickupRadius);

        defaultLayerIndex = LayerMask.NameToLayer("Default");
        if (defaultLayerIndex < 0) defaultLayerIndex = 0;
        if (unheldLayerIndex < 0 || unheldLayerIndex >= 32) unheldLayerIndex = defaultLayerIndex;

        if (!hasCachedInitialLayer)
        {
            cachedInitialLayerIndex = gameObject.layer;
            hasCachedInitialLayer = true;
        }

        if (applyToChildren && cachedChildTransforms == null)
        {
            cachedChildTransforms = GetComponentsInChildren<Transform>(true);
        }

        if (autoDetectIfUnset && !hasManualCategory)
        {
            category = DetectCategoryAutomatically();
        }

        CacheMeshRenderersAndMaterials();
        EvaluateAndApplyVisualState(forceApply: true);
    }

    private void Start()
    {
        CacheMeshRenderersAndMaterials();
        EvaluateAndApplyVisualState(forceApply: true);
    }

    private void OnEnable()
    {
        CacheMeshRenderersAndMaterials();
        EvaluateAndApplyVisualState(forceApply: true);
    }

    private void OnTransformParentChanged()
    {
        if (applyToChildren)
        {
            cachedChildTransforms = GetComponentsInChildren<Transform>(true);
        }
        CacheMeshRenderersAndMaterials();
        EvaluateAndApplyVisualState(forceApply: true);
    }

    private void Update()
    {
        EvaluateAndApplyVisualState(forceApply: false);
    }

    private void CacheMeshRenderersAndMaterials()
    {
        Renderer[] listToCache = (targetMeshRenderers != null && targetMeshRenderers.Length > 0)
            ? targetMeshRenderers
            : GetComponentsInChildren<Renderer>(true);

        if (listToCache == null) return;

        for (int i = 0; i < listToCache.Length; i++)
        {
            Renderer rend = listToCache[i];
            if (rend == null || originalRendererMaterials.ContainsKey(rend)) continue;

            Material[] sharedMats = rend.sharedMaterials;
            if (sharedMats == null || sharedMats.Length == 0) continue;

            List<Material> cleanOriginals = new List<Material>(sharedMats.Length);
            for (int m = 0; m < sharedMats.Length; m++)
            {
                Material mat = sharedMats[m];
                if (mat == null) continue;
                if (outlineMaterial != null && mat == outlineMaterial) continue;
                if (autoDetectOutlineMaterial && IsOutlineMaterial(mat)) continue;
                cleanOriginals.Add(mat);
            }

            if (cleanOriginals.Count > 0)
            {
                originalRendererMaterials[rend] = cleanOriginals.ToArray();
            }
        }
    }

    private static bool IsOutlineMaterial(Material mat)
    {
        if (mat == null) return false;
        string matName = mat.name.ToLowerInvariant();
        if (matName.Contains("outline")) return true;
        if (mat.shader != null && mat.shader.name.ToLowerInvariant().Contains("outline")) return true;
        return false;
    }

    private Material ResolveOutlineMaterialForRenderer(Renderer rend)
    {
        if (outlineMaterial != null) return outlineMaterial;
        if (!autoDetectOutlineMaterial || rend == null) return null;

        Material[] mats = rend.sharedMaterials;
        if (mats == null) return null;
        for (int i = 0; i < mats.Length; i++)
        {
            if (IsOutlineMaterial(mats[i])) return mats[i];
        }
        return null;
    }

    public void SetOutlineEnabled(bool enableOutline)
    {
        if (!autoToggleOutlineOnDropPickup) return;

        CacheMeshRenderersAndMaterials();
        Renderer[] renderers = (targetMeshRenderers != null && targetMeshRenderers.Length > 0)
            ? targetMeshRenderers
            : GetComponentsInChildren<Renderer>(true);

        if (renderers == null || renderers.Length == 0) return;

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer rend = renderers[i];
            if (rend == null) continue;

            Material activeOutlineMat = ResolveOutlineMaterialForRenderer(rend);
            if (!originalRendererMaterials.TryGetValue(rend, out Material[] baseMats) || baseMats == null || baseMats.Length == 0)
            {
                baseMats = rend.sharedMaterials;
            }

            tempMaterialsList.Clear();
            if (baseMats != null)
            {
                for (int m = 0; m < baseMats.Length; m++)
                {
                    Material bMat = baseMats[m];
                    if (bMat == null) continue;
                    if (activeOutlineMat != null && bMat == activeOutlineMat) continue;
                    if (!tempMaterialsList.Contains(bMat))
                    {
                        tempMaterialsList.Add(bMat);
                    }
                }
            }

            if (enableOutline && activeOutlineMat != null)
            {
                if (!tempMaterialsList.Contains(activeOutlineMat))
                {
                    tempMaterialsList.Add(activeOutlineMat);
                }
            }

            rend.sharedMaterials = tempMaterialsList.ToArray();
        }

        lastOutlineEnabledState = enableOutline;
        hasEvaluatedOutlineState = true;
    }

    public void EvaluateAndApplyOutlineState(bool forceApply = false)
    {
        if (!autoToggleOutlineOnDropPickup) return;

        bool held = CheckIsHeldByPlayer();
        bool shouldEnableOutline = held ? keepOutlineWhenHeld : true;

        if (!forceApply && hasEvaluatedOutlineState && shouldEnableOutline == lastOutlineEnabledState)
        {
            return;
        }

        SetOutlineEnabled(shouldEnableOutline);
    }

    public void EvaluateAndApplyVisualState(bool forceApply = false)
    {
        EvaluateAndApplyLayerState(forceApply);
        EvaluateAndApplyOutlineState(forceApply);
    }

    public static void RefreshWeaponVisualState(GameObject weaponObj, bool? forceHeldState = null)
    {
        if (weaponObj == null) return;

        WeaponClassifier classifier = weaponObj.GetComponent<WeaponClassifier>();
        if (classifier == null)
        {
            classifier = weaponObj.GetComponentInChildren<WeaponClassifier>(true);
        }

        if (classifier != null)
        {
            classifier.EvaluateAndApplyLayerState(forceApply: true);
            if (forceHeldState.HasValue)
            {
                bool enableOutline = forceHeldState.Value ? classifier.keepOutlineWhenHeld : true;
                classifier.SetOutlineEnabled(enableOutline);
            }
            else
            {
                classifier.EvaluateAndApplyOutlineState(forceApply: true);
            }
        }
    }

    public float GetDistanceTo(Vector3 worldPoint)
    {
        Vector3 origin = PickupWorldOrigin;

        if (useHorizontalDistanceXZ)
        {
            origin.y = 0f;
            worldPoint.y = 0f;
        }

        return Vector3.Distance(origin, worldPoint);
    }

    public bool IsWithinPickupRadius(Vector3 worldPoint)
    {
        if (!requirePickupRadius) return true;

        float radius = Mathf.Max(0.1f, pickupRadius);
        Vector3 origin = PickupWorldOrigin;

        if (useHorizontalDistanceXZ)
        {
            origin.y = 0f;
            worldPoint.y = 0f;
        }

        float sqrDist = (origin - worldPoint).sqrMagnitude;
        return sqrDist <= radius * radius;
    }

    public bool CanBePickedUp(Transform pickerTransform = null)
    {
        if (!isActiveAndEnabled) return false;
        if (CheckIsHeldByPlayer()) return false;
        if (!requirePickupRadius) return true;

        Transform resolvedPicker = ResolvePickerTransform(pickerTransform);
        if (resolvedPicker == null)
        {
            return false;
        }

        return IsWithinPickupRadius(resolvedPicker.position);
    }

    public bool TryValidatePickup(Transform pickerTransform, out float currentDistance)
    {
        currentDistance = float.MaxValue;

        if (!isActiveAndEnabled || CheckIsHeldByPlayer())
        {
            return false;
        }

        Transform resolvedPicker = ResolvePickerTransform(pickerTransform);
        if (resolvedPicker != null)
        {
            currentDistance = GetDistanceTo(resolvedPicker.position);
        }

        if (!requirePickupRadius)
        {
            return true;
        }

        if (resolvedPicker == null)
        {
            return false;
        }

        return IsWithinPickupRadius(resolvedPicker.position);
    }

    public static bool CanPickUpWeapon(GameObject weaponObj, Transform pickerTransform = null)
    {
        if (weaponObj == null || !weaponObj.activeInHierarchy) return false;

        WeaponClassifier classifier = weaponObj.GetComponent<WeaponClassifier>();
        if (classifier == null)
        {
            classifier = weaponObj.GetComponentInChildren<WeaponClassifier>(true);
        }

        if (classifier != null)
        {
            return classifier.CanBePickedUp(pickerTransform);
        }

        Transform resolvedPicker = pickerTransform;
        if (resolvedPicker == null)
        {
            WeaponSwitcher switcher = Object.FindFirstObjectByType<WeaponSwitcher>();
            if (switcher != null) resolvedPicker = switcher.transform;
        }

        if (resolvedPicker == null && Camera.main != null)
        {
            resolvedPicker = Camera.main.transform;
        }

        if (resolvedPicker == null) return false;

        const float fallbackRadius = 2.5f;
        float sqrDist = (weaponObj.transform.position - resolvedPicker.position).sqrMagnitude;
        return sqrDist <= fallbackRadius * fallbackRadius;
    }

    private Transform ResolvePickerTransform(Transform explicitPicker)
    {
        if (explicitPicker != null)
        {
            return explicitPicker;
        }

        WeaponSwitcher switcher = Object.FindFirstObjectByType<WeaponSwitcher>();
        if (switcher != null)
        {
            return switcher.transform;
        }

        CharacterController cc = Object.FindFirstObjectByType<CharacterController>();
        if (cc != null)
        {
            return cc.transform;
        }

        if (Camera.main != null)
        {
            return Camera.main.transform;
        }

        return null;
    }

    private int ResolveWeaponHeldLayer()
    {
        if (weaponLayerIndex >= 0 && weaponLayerIndex < 32)
        {
            return weaponLayerIndex;
        }

        int namedWeaponLayer = LayerMask.NameToLayer("Weapon");
        if (namedWeaponLayer >= 0)
        {
            return namedWeaponLayer;
        }

        if (cachedInitialLayerIndex >= 0 && cachedInitialLayerIndex != defaultLayerIndex)
        {
            return cachedInitialLayerIndex;
        }

        return gameObject.layer;
    }

    public bool CheckIsHeldByPlayer()
    {
        if (!enabled) return false;
        if (transform.parent == null) return false;

        return GetComponentInParent<CharacterController>() != null ||
               GetComponentInParent<WeaponSwitcher>() != null ||
               GetComponentInParent<SquadTeammate>() != null;
    }

    public void EvaluateAndApplyLayerState(bool forceApply = false)
    {
        if (!autoSwitchLayerOnEquipDrop) return;

        bool currentlyHeld = CheckIsHeldByPlayer();
        if (!forceApply && hasEvaluatedHeldState && currentlyHeld == lastHeldState) return;

        lastHeldState = currentlyHeld;
        hasEvaluatedHeldState = true;

        // Squad rule: weapons handled by a teammate stay on Default (0) both while held and after
        // being dropped. Without this, the held branch resolves the "Weapon" layer (8) and the
        // dropped gun drifts off Default again.
        if (squadLayerOverrideActive)
        {
            int forced = Mathf.Clamp(squadLayerOverride, 0, 31);
            SetLayerRecursive(gameObject, forced, squadLayerOverrideChildren);
            return;
        }

        int targetLayer = currentlyHeld
            ? ResolveWeaponHeldLayer()
            : (unheldLayerIndex >= 0 && unheldLayerIndex < 32 ? unheldLayerIndex : defaultLayerIndex);

        SetLayerRecursive(gameObject, targetLayer, applyToChildren);
    }

    /// <summary>
    /// Pins the weapon (and optionally its children) to a fixed layer for as long as it belongs to
    /// the squad, overriding the automatic held/dropped layer switch.
    /// </summary>
    public void ApplySquadLayerOverride(int layer, bool includeChildren = true)
    {
        squadLayerOverride = Mathf.Clamp(layer, 0, 31);
        squadLayerOverrideChildren = includeChildren;
        squadLayerOverrideActive = true;

        if (includeChildren) cachedChildTransforms = GetComponentsInChildren<Transform>(true);
        SetLayerRecursive(gameObject, squadLayerOverride, includeChildren);
        hasEvaluatedHeldState = true;
        lastHeldState = CheckIsHeldByPlayer();
    }

    public void ClearSquadLayerOverride()
    {
        squadLayerOverrideActive = false;
        hasEvaluatedHeldState = false;
        EvaluateAndApplyLayerState(forceApply: true);
    }

    public static void RefreshWeaponLayer(GameObject weaponObj)
    {
        if (weaponObj == null) return;

        WeaponClassifier classifier = weaponObj.GetComponent<WeaponClassifier>();
        if (classifier == null)
        {
            classifier = weaponObj.GetComponentInChildren<WeaponClassifier>(true);
        }

        if (classifier != null)
        {
            classifier.EvaluateAndApplyLayerState(forceApply: true);
        }
    }

    private void SetLayerRecursive(GameObject target, int layer, bool includeChildren)
    {
        if (target == null || layer < 0 || layer >= 32) return;

        if (!includeChildren)
        {
            target.layer = layer;
            return;
        }

        if (cachedChildTransforms == null || cachedChildTransforms.Length == 0)
        {
            cachedChildTransforms = target.GetComponentsInChildren<Transform>(true);
        }

        for (int i = 0; i < cachedChildTransforms.Length; i++)
        {
            Transform t = cachedChildTransforms[i];
            if (t != null)
            {
                t.gameObject.layer = layer;
            }
        }
    }

    public static WeaponCategory GetWeaponCategory(GameObject weaponObj)
    {
        if (weaponObj == null) return WeaponCategory.PrimaryWeapon;

        WeaponClassifier classifier = weaponObj.GetComponent<WeaponClassifier>();
        if (classifier == null)
        {
            classifier = weaponObj.GetComponentInChildren<WeaponClassifier>(true);
        }

        if (classifier != null)
        {
            return classifier.Category;
        }

        return DetectFromObject(weaponObj);
    }

    public static int GetWeaponSlotIndex(GameObject weaponObj)
    {
        return (int)GetWeaponCategory(weaponObj);
    }

    private WeaponCategory DetectCategoryAutomatically()
    {
        return DetectFromObject(gameObject);
    }

    private static WeaponCategory DetectFromObject(GameObject obj)
    {
        if (obj == null) return WeaponCategory.PrimaryWeapon;

        if (obj.GetComponentInChildren<PlayerShield>(true) != null)
        {
            return WeaponCategory.Shield;
        }

        if (obj.GetComponentInChildren<GrenadeWeapon>(true) != null)
        {
            return WeaponCategory.Grenade;
        }

        string lower = obj.name.ToLowerInvariant();

        if (lower.Contains("shield") || lower.Contains("khien") || lower.Contains("khiên"))
        {
            return WeaponCategory.Shield;
        }

        if (obj.GetComponentInChildren<MeleeWeapon>(true) != null ||
            lower.Contains("melee") || lower.Contains("knife") || lower.Contains("sword"))
        {
            return WeaponCategory.MeleeWeapon;
        }

        if (lower.Contains("grenade") || lower.Contains("flash") || lower.Contains("flashbang") ||
            lower.Contains("luu_dan") || lower.Contains("lựu đạn"))
        {
            return WeaponCategory.Grenade;
        }

        if (lower.Contains("support") || lower.Contains("gear"))
        {
            return WeaponCategory.SupportGear;
        }

        if (lower.Contains("secondary") || lower.Contains("pistol") || lower.Contains("sidearm"))
        {
            return WeaponCategory.SecondaryWeapon;
        }

        return WeaponCategory.PrimaryWeapon;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (!drawPickupGizmo || !requirePickupRadius) return;

        Vector3 center = PickupWorldOrigin;
        float radius = Mathf.Max(0.1f, pickupRadius);
        Transform picker = ResolvePickerTransform(null);
        bool inRange = picker != null && IsWithinPickupRadius(picker.position);

        Handles.color = inRange ? new Color(0.15f, 0.9f, 0.35f, 0.9f) : new Color(0.2f, 0.75f, 1f, 0.85f);
        Handles.DrawWireDisc(center, Vector3.up, radius);

        Gizmos.color = inRange ? new Color(0.15f, 0.9f, 0.35f, 0.14f) : new Color(0.2f, 0.75f, 1f, 0.1f);
        Gizmos.DrawSphere(center, radius);
    }
#endif
}
