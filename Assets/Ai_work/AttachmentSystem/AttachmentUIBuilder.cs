using UnityEngine;
using UnityEngine.UI;
using TMPro;

#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Editor utility: tao toan bo hierarchy UI attachment trong mot Canvas.
/// Menu: Tools > AttachmentSystem > Build Attachment UI
/// </summary>
#if UNITY_EDITOR
public class AttachmentUIBuilder : EditorWindow
{
    [MenuItem("Tools/AttachmentSystem/Build Attachment UI")]
    public static void BuildUI()
    {
        // Tim hoac tao Canvas
        Canvas canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("[AttachmentUIBuilder] Khong tim thay Canvas trong scene. Hay tao Canvas truoc.");
            return;
        }

        // Tao root UI
        GameObject uiRoot = new GameObject("AttachmentSystemUI");
        uiRoot.transform.SetParent(canvas.transform, false);

        RectTransform rootRect = uiRoot.AddComponent<RectTransform>();
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;

        // Background overlay
        Image bg = uiRoot.AddComponent<Image>();
        bg.color = new Color(0, 0, 0, 0.75f);

        // --- Main layout ---
        GameObject mainLayout = CreatePanel(uiRoot.transform, "MainLayout",
            new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f));
        HorizontalLayoutGroup hlg = mainLayout.AddComponent<HorizontalLayoutGroup>();
        hlg.spacing = 20f;
        hlg.childControlHeight = true;
        hlg.childControlWidth = true;
        hlg.padding = new RectOffset(20, 20, 20, 20);

        // --- Left: Slots Panel ---
        GameObject leftPanel = CreatePanel(mainLayout.transform, "SlotsArea",
            Vector2.zero, Vector2.one);
        VerticalLayoutGroup vlgLeft = leftPanel.AddComponent<VerticalLayoutGroup>();
        vlgLeft.spacing = 15f;
        vlgLeft.childControlHeight = false;
        vlgLeft.childControlWidth = true;
        Image leftBg = leftPanel.AddComponent<Image>();
        leftBg.color = new Color(0.1f, 0.12f, 0.15f, 0.95f);
        LayoutElement leftLE = leftPanel.AddComponent<LayoutElement>();
        leftLE.preferredWidth = 400f;

        // Title
        GameObject titleGO = new GameObject("Title");
        titleGO.transform.SetParent(leftPanel.transform, false);
        TextMeshProUGUI titleText = titleGO.AddComponent<TextMeshProUGUI>();
        titleText.text = "PHU KIEN VU KHI";
        titleText.fontSize = 22;
        titleText.fontStyle = FontStyles.Bold;
        titleText.color = new Color(0.8f, 0.9f, 1f);
        titleText.alignment = TextAlignmentOptions.Center;
        LayoutElement titleLE = titleGO.AddComponent<LayoutElement>();
        titleLE.preferredHeight = 40f;

        // Weapon name label
        GameObject weaponNameGO = new GameObject("WeaponNameLabel");
        weaponNameGO.transform.SetParent(leftPanel.transform, false);
        TextMeshProUGUI weaponNameTMP = weaponNameGO.AddComponent<TextMeshProUGUI>();
        weaponNameTMP.text = "Vu khi: Dang tai...";
        weaponNameTMP.fontSize = 16;
        weaponNameTMP.color = new Color(0.7f, 0.85f, 0.7f);
        weaponNameTMP.alignment = TextAlignmentOptions.Center;
        LayoutElement wnLE = weaponNameGO.AddComponent<LayoutElement>();
        wnLE.preferredHeight = 30f;

        // No weapon label
        GameObject noWeaponGO = new GameObject("NoWeaponLabel");
        noWeaponGO.transform.SetParent(leftPanel.transform, false);
        TextMeshProUGUI noWeaponTMP = noWeaponGO.AddComponent<TextMeshProUGUI>();
        noWeaponTMP.text = "Vu khi hien tai khong ho tro phu kien";
        noWeaponTMP.fontSize = 14;
        noWeaponTMP.color = new Color(0.9f, 0.5f, 0.3f);
        noWeaponTMP.alignment = TextAlignmentOptions.Center;
        LayoutElement nwLE = noWeaponGO.AddComponent<LayoutElement>();
        nwLE.preferredHeight = 30f;

        // Rifle Panel
        GameObject riflePanel = CreatePanel(leftPanel.transform, "RiflePanel", Vector2.zero, Vector2.one);
        VerticalLayoutGroup rifleVLG = riflePanel.AddComponent<VerticalLayoutGroup>();
        rifleVLG.spacing = 10f;
        rifleVLG.childControlHeight = false;
        rifleVLG.childControlWidth = true;
        LayoutElement riflePanelLE = riflePanel.AddComponent<LayoutElement>();
        riflePanelLE.preferredHeight = 320f;

        AttachmentSlotUI rifleScopeSlotUI = CreateSlotUI(riflePanel.transform, "RifleScope_Slot", "SCOPE", new Color(0.2f, 0.6f, 1f, 0.3f));
        AttachmentSlotUI rifleMuzzleSlotUI = CreateSlotUI(riflePanel.transform, "RifleMuzzle_Slot", "MUZZLE", new Color(0.9f, 0.5f, 0.1f, 0.3f));
        AttachmentSlotUI rifleGripSlotUI = CreateSlotUI(riflePanel.transform, "RifleGrip_Slot", "GRIP", new Color(0.3f, 0.8f, 0.4f, 0.3f));
        AttachmentSlotUI rifleMagSlotUI = CreateSlotUI(riflePanel.transform, "RifleMag_Slot", "MAGAZINE", new Color(0.9f, 0.9f, 0.2f, 0.3f));

        // Pistol Panel
        GameObject pistolPanel = CreatePanel(leftPanel.transform, "PistolPanel", Vector2.zero, Vector2.one);
        VerticalLayoutGroup pistolVLG = pistolPanel.AddComponent<VerticalLayoutGroup>();
        pistolVLG.spacing = 10f;
        pistolVLG.childControlHeight = false;
        pistolVLG.childControlWidth = true;
        LayoutElement pistolPanelLE = pistolPanel.AddComponent<LayoutElement>();
        pistolPanelLE.preferredHeight = 240f;

        AttachmentSlotUI pistolScopeSlotUI = CreateSlotUI(pistolPanel.transform, "PistolScope_Slot", "SCOPE", new Color(0.2f, 0.6f, 1f, 0.3f));
        AttachmentSlotUI pistolMuzzleSlotUI = CreateSlotUI(pistolPanel.transform, "PistolMuzzle_Slot", "MUZZLE", new Color(0.9f, 0.5f, 0.1f, 0.3f));
        AttachmentSlotUI pistolMagSlotUI = CreateSlotUI(pistolPanel.transform, "PistolMag_Slot", "MAGAZINE", new Color(0.9f, 0.9f, 0.2f, 0.3f));

        // --- Right: Inventory ---
        GameObject rightPanel = CreatePanel(mainLayout.transform, "InventoryArea",
            Vector2.zero, Vector2.one);
        VerticalLayoutGroup vlgRight = rightPanel.AddComponent<VerticalLayoutGroup>();
        vlgRight.spacing = 10f;
        vlgRight.childControlHeight = false;
        vlgRight.childControlWidth = true;
        Image rightBg = rightPanel.AddComponent<Image>();
        rightBg.color = new Color(0.08f, 0.1f, 0.12f, 0.95f);

        GameObject invTitle = new GameObject("InvTitle");
        invTitle.transform.SetParent(rightPanel.transform, false);
        TextMeshProUGUI invTitleTMP = invTitle.AddComponent<TextMeshProUGUI>();
        invTitleTMP.text = "TUI PHU KIEN";
        invTitleTMP.fontSize = 20;
        invTitleTMP.fontStyle = FontStyles.Bold;
        invTitleTMP.color = new Color(0.8f, 0.9f, 1f);
        invTitleTMP.alignment = TextAlignmentOptions.Center;
        LayoutElement invTitleLE = invTitle.AddComponent<LayoutElement>();
        invTitleLE.preferredHeight = 40f;

        GameObject hintGO = new GameObject("HintText");
        hintGO.transform.SetParent(rightPanel.transform, false);
        TextMeshProUGUI hintTMP = hintGO.AddComponent<TextMeshProUGUI>();
        hintTMP.text = "Keo vao slot de cai | Chuot phai slot de go | Tha ra ngoai de huy bo";
        hintTMP.fontSize = 11;
        hintTMP.color = new Color(0.5f, 0.6f, 0.5f);
        hintTMP.alignment = TextAlignmentOptions.Center;
        hintTMP.enableWordWrapping = true;
        LayoutElement hintLE = hintGO.AddComponent<LayoutElement>();
        hintLE.preferredHeight = 36f;

        // ScrollView cho inventory
        GameObject scrollView = new GameObject("InventoryScrollView");
        scrollView.transform.SetParent(rightPanel.transform, false);
        LayoutElement scrollLE = scrollView.AddComponent<LayoutElement>();
        scrollLE.flexibleHeight = 1f;
        ScrollRect scrollRect = scrollView.AddComponent<ScrollRect>();
        Image scrollBg = scrollView.AddComponent<Image>();
        scrollBg.color = new Color(0.06f, 0.08f, 0.1f, 0.9f);

        GameObject viewport = new GameObject("Viewport");
        viewport.transform.SetParent(scrollView.transform, false);
        RectTransform vpRect = viewport.AddComponent<RectTransform>();
        vpRect.anchorMin = Vector2.zero;
        vpRect.anchorMax = Vector2.one;
        vpRect.offsetMin = Vector2.zero;
        vpRect.offsetMax = Vector2.zero;
        viewport.AddComponent<Mask>().showMaskGraphic = false;
        viewport.AddComponent<Image>().color = new Color(0, 0, 0, 0.01f);

        GameObject content = new GameObject("Content");
        content.transform.SetParent(viewport.transform, false);
        RectTransform contentRect = content.AddComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0, 1);
        contentRect.anchorMax = new Vector2(1, 1);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.sizeDelta = new Vector2(0, 0);
        VerticalLayoutGroup contentVLG = content.AddComponent<VerticalLayoutGroup>();
        contentVLG.spacing = 8f;
        contentVLG.padding = new RectOffset(10, 10, 10, 10);
        contentVLG.childControlWidth = true;
        contentVLG.childControlHeight = false;
        ContentSizeFitter csf = content.AddComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scrollRect.content = contentRect;
        scrollRect.viewport = vpRect;
        scrollRect.horizontal = false;
        scrollRect.vertical = true;

        // Close button
        GameObject closeBtnGO = new GameObject("CloseButton");
        closeBtnGO.transform.SetParent(leftPanel.transform, false);
        LayoutElement closeBtnLE = closeBtnGO.AddComponent<LayoutElement>();
        closeBtnLE.preferredHeight = 40f;
        Image closeBtnImg = closeBtnGO.AddComponent<Image>();
        closeBtnImg.color = new Color(0.7f, 0.2f, 0.2f, 0.9f);
        Button closeBtn = closeBtnGO.AddComponent<Button>();
        GameObject closeBtnTextGO = new GameObject("Text");
        closeBtnTextGO.transform.SetParent(closeBtnGO.transform, false);
        RectTransform closeBtnTextRect = closeBtnTextGO.AddComponent<RectTransform>();
        closeBtnTextRect.anchorMin = Vector2.zero;
        closeBtnTextRect.anchorMax = Vector2.one;
        closeBtnTextRect.offsetMin = Vector2.zero;
        closeBtnTextRect.offsetMax = Vector2.zero;
        TextMeshProUGUI closeBtnText = closeBtnTextGO.AddComponent<TextMeshProUGUI>();
        closeBtnText.text = "[P] DONG";
        closeBtnText.fontSize = 15;
        closeBtnText.fontStyle = FontStyles.Bold;
        closeBtnText.color = Color.white;
        closeBtnText.alignment = TextAlignmentOptions.Center;

        // Tao AttachmentItemUI Prefab template (spawn trong content khi runtime)
        GameObject itemTemplate = CreateInventoryItemTemplate(content.transform);

        // --- Gan AttachmentUIManager ---
        AttachmentUIManager manager = uiRoot.AddComponent<AttachmentUIManager>();

        // Set references qua SerializedObject de an toan
        SerializedObject so = new SerializedObject(manager);
        so.FindProperty("attachmentUIRoot").objectReferenceValue = uiRoot;
        so.FindProperty("riflePanel").objectReferenceValue = riflePanel;
        so.FindProperty("pistolPanel").objectReferenceValue = pistolPanel;
        so.FindProperty("rifleScopeSlot").objectReferenceValue = rifleScopeSlotUI;
        so.FindProperty("rifleMuzzleSlot").objectReferenceValue = rifleMuzzleSlotUI;
        so.FindProperty("rifleGripSlot").objectReferenceValue = rifleGripSlotUI;
        so.FindProperty("rifleMagazineSlot").objectReferenceValue = rifleMagSlotUI;
        so.FindProperty("pistolScopeSlot").objectReferenceValue = pistolScopeSlotUI;
        so.FindProperty("pistolMuzzleSlot").objectReferenceValue = pistolMuzzleSlotUI;
        so.FindProperty("pistolMagazineSlot").objectReferenceValue = pistolMagSlotUI;
        so.FindProperty("inventoryContainer").objectReferenceValue = content.transform;
        so.FindProperty("weaponNameLabel").objectReferenceValue = weaponNameTMP;
        so.FindProperty("noWeaponLabel").objectReferenceValue = noWeaponTMP;
        so.ApplyModifiedProperties();

        // Close button onclick
        closeBtn.onClick.AddListener(() => { uiRoot.SetActive(false); });

        // Luu prefab item template rieng
        // shortcut: template la child cua content de de nhin, se bi xoa khi RefreshAll - assign manual
        so.FindProperty("inventoryItemPrefab").objectReferenceValue = itemTemplate;
        so.ApplyModifiedProperties();

        Undo.RegisterCreatedObjectUndo(uiRoot, "Build Attachment UI");
        Selection.activeGameObject = uiRoot;

        // Ban dau tat UI di
        uiRoot.SetActive(false);

        Debug.Log("[AttachmentUIBuilder] Da tao Attachment UI thanh cong! Nho gan WeaponSwitcher vao AttachmentUIManager.");
    }

    private static GameObject CreatePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return go;
    }

    private static AttachmentSlotUI CreateSlotUI(Transform parent, string name, string label, Color bgColor)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);

        LayoutElement le = go.AddComponent<LayoutElement>();
        le.preferredHeight = 70f;
        le.minHeight = 70f;

        Image bg = go.AddComponent<Image>();
        bg.color = bgColor;

        // Add CanvasGroup de ho tro drop
        go.AddComponent<CanvasGroup>();

        // Label
        GameObject labelGO = new GameObject("Label");
        labelGO.transform.SetParent(go.transform, false);
        RectTransform labelRect = labelGO.AddComponent<RectTransform>();
        labelRect.anchorMin = new Vector2(0, 0.5f);
        labelRect.anchorMax = new Vector2(0.3f, 1f);
        labelRect.offsetMin = new Vector2(5, 0);
        labelRect.offsetMax = Vector2.zero;
        TextMeshProUGUI labelTMP = labelGO.AddComponent<TextMeshProUGUI>();
        labelTMP.text = label;
        labelTMP.fontSize = 12;
        labelTMP.fontStyle = FontStyles.Bold;
        labelTMP.color = Color.white;
        labelTMP.alignment = TextAlignmentOptions.MidlineLeft;

        // Icon
        GameObject iconGO = new GameObject("Icon");
        iconGO.transform.SetParent(go.transform, false);
        RectTransform iconRect = iconGO.AddComponent<RectTransform>();
        iconRect.anchorMin = new Vector2(0.3f, 0.1f);
        iconRect.anchorMax = new Vector2(0.55f, 0.9f);
        iconRect.offsetMin = Vector2.zero;
        iconRect.offsetMax = Vector2.zero;
        Image iconImg = iconGO.AddComponent<Image>();
        iconImg.color = new Color(1, 1, 1, 0.15f);

        // Attachment name text
        GameObject attNameGO = new GameObject("AttachmentName");
        attNameGO.transform.SetParent(go.transform, false);
        RectTransform attNameRect = attNameGO.AddComponent<RectTransform>();
        attNameRect.anchorMin = new Vector2(0.55f, 0f);
        attNameRect.anchorMax = new Vector2(1f, 1f);
        attNameRect.offsetMin = new Vector2(5, 5);
        attNameRect.offsetMax = new Vector2(-5, -5);
        TextMeshProUGUI attNameTMP = attNameGO.AddComponent<TextMeshProUGUI>();
        attNameTMP.text = "(Trong)";
        attNameTMP.fontSize = 13;
        attNameTMP.color = new Color(0.8f, 0.8f, 0.8f);
        attNameTMP.alignment = TextAlignmentOptions.MidlineLeft;
        attNameTMP.enableWordWrapping = true;

        // Empty overlay
        GameObject emptyGO = new GameObject("EmptyOverlay");
        emptyGO.transform.SetParent(go.transform, false);
        RectTransform emptyRect = emptyGO.AddComponent<RectTransform>();
        emptyRect.anchorMin = Vector2.zero;
        emptyRect.anchorMax = Vector2.one;
        emptyRect.offsetMin = Vector2.zero;
        emptyRect.offsetMax = Vector2.zero;
        Image emptyImg = emptyGO.AddComponent<Image>();
        emptyImg.color = new Color(0, 0, 0, 0.3f);

        // Them slot hint text
        GameObject slotHintGO = new GameObject("HintText");
        slotHintGO.transform.SetParent(emptyGO.transform, false);
        RectTransform slotHintRect = slotHintGO.AddComponent<RectTransform>();
        slotHintRect.anchorMin = Vector2.zero;
        slotHintRect.anchorMax = Vector2.one;
        slotHintRect.offsetMin = Vector2.zero;
        slotHintRect.offsetMax = Vector2.zero;
        TextMeshProUGUI slotHintTMP = slotHintGO.AddComponent<TextMeshProUGUI>();
        slotHintTMP.text = "Keo vao day";
        slotHintTMP.fontSize = 11;
        slotHintTMP.color = new Color(0.6f, 0.6f, 0.6f, 0.7f);
        slotHintTMP.alignment = TextAlignmentOptions.Center;

        AttachmentSlotUI slotUI = go.AddComponent<AttachmentSlotUI>();
        SerializedObject so = new SerializedObject(slotUI);
        so.FindProperty("slotIcon").objectReferenceValue = iconImg;
        so.FindProperty("slotLabel").objectReferenceValue = labelTMP;
        so.FindProperty("attachmentNameText").objectReferenceValue = attNameTMP;
        so.FindProperty("emptyOverlay").objectReferenceValue = emptyImg;
        so.ApplyModifiedProperties();

        return slotUI;
    }

    private static GameObject CreateInventoryItemTemplate(Transform parent)
    {
        GameObject go = new GameObject("AttachmentItem_Template");
        go.transform.SetParent(parent, false);

        LayoutElement le = go.AddComponent<LayoutElement>();
        le.preferredHeight = 60f;
        le.minHeight = 60f;

        Image bg = go.AddComponent<Image>();
        bg.color = new Color(0.15f, 0.18f, 0.22f, 0.95f);

        CanvasGroup cg = go.AddComponent<CanvasGroup>();

        // Icon
        GameObject iconGO = new GameObject("Icon");
        iconGO.transform.SetParent(go.transform, false);
        RectTransform iconRect = iconGO.AddComponent<RectTransform>();
        iconRect.anchorMin = new Vector2(0, 0.1f);
        iconRect.anchorMax = new Vector2(0.15f, 0.9f);
        iconRect.offsetMin = new Vector2(5, 0);
        iconRect.offsetMax = Vector2.zero;
        Image iconImg = iconGO.AddComponent<Image>();
        iconImg.color = new Color(0.4f, 0.7f, 1f);

        // Name
        GameObject nameGO = new GameObject("NameText");
        nameGO.transform.SetParent(go.transform, false);
        RectTransform nameRect = nameGO.AddComponent<RectTransform>();
        nameRect.anchorMin = new Vector2(0.17f, 0.5f);
        nameRect.anchorMax = new Vector2(0.8f, 1f);
        nameRect.offsetMin = Vector2.zero;
        nameRect.offsetMax = Vector2.zero;
        TextMeshProUGUI nameTMP = nameGO.AddComponent<TextMeshProUGUI>();
        nameTMP.text = "Ten Phu Kien";
        nameTMP.fontSize = 14;
        nameTMP.fontStyle = FontStyles.Bold;
        nameTMP.color = Color.white;
        nameTMP.alignment = TextAlignmentOptions.MidlineLeft;

        // Slot type
        GameObject typeGO = new GameObject("TypeText");
        typeGO.transform.SetParent(go.transform, false);
        RectTransform typeRect = typeGO.AddComponent<RectTransform>();
        typeRect.anchorMin = new Vector2(0.17f, 0f);
        typeRect.anchorMax = new Vector2(0.8f, 0.5f);
        typeRect.offsetMin = Vector2.zero;
        typeRect.offsetMax = Vector2.zero;
        TextMeshProUGUI typeTMP = typeGO.AddComponent<TextMeshProUGUI>();
        typeTMP.text = "Scope";
        typeTMP.fontSize = 11;
        typeTMP.color = new Color(0.5f, 0.8f, 0.5f);
        typeTMP.alignment = TextAlignmentOptions.MidlineLeft;

        AttachmentItemUI itemUI = go.AddComponent<AttachmentItemUI>();
        SerializedObject so = new SerializedObject(itemUI);
        so.FindProperty("icon").objectReferenceValue = iconImg;
        so.FindProperty("nameText").objectReferenceValue = nameTMP;
        so.FindProperty("slotTypeText").objectReferenceValue = typeTMP;
        so.ApplyModifiedProperties();

        // Template an di, se duoc Instantiate luc runtime
        go.SetActive(false);

        return go;
    }
}
#endif
