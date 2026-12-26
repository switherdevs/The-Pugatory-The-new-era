#if UNITY_EDITOR
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Dung hierarchy giao dien "MUNITIONS &amp; ATTACHMENTS" (phong cach gothic-industrial)
/// ben trong Canvas_hub_UI.prefab, roi wire toan bo reference vao AttachmentMenuUI.
/// Chay lai nhieu lan duoc (idempotent: xoa root cu truoc khi dung lai).
/// </summary>
public static class AttachmentMenuBuilder
{
    private const string CanvasPrefabPath = "Assets/Prefab/Phuc/UI_hub/Canvas_hub_UI.prefab";
    private const string RootName = "AttachmentMenuRoot";

    private const string FontAntonPath = "Assets/Asset_stone/TextMesh Pro/Examples & Extras/Resources/Fonts & Materials/Anton SDF.asset";
    private const string FontOswaldPath = "Assets/Asset_stone/TextMesh Pro/Examples & Extras/Resources/Fonts & Materials/Oswald Bold SDF.asset";
    private const string FontRobotoPath = "Assets/Asset_stone/TextMesh Pro/Examples & Extras/Resources/Fonts & Materials/Roboto-Bold SDF.asset";

    private static readonly Color Gold = new Color(0.788f, 0.635f, 0.153f, 1f);
    private static readonly Color GoldBright = new Color(0.92f, 0.79f, 0.42f, 1f);
    private static readonly Color Steel = new Color(0.753f, 0.769f, 0.784f, 1f);
    private static readonly Color Muted = new Color(0.48f, 0.50f, 0.54f, 1f);
    private static readonly Color Blood = new Color(0.545f, 0.106f, 0.106f, 1f);
    private static readonly Color PanelDark = new Color(0.055f, 0.065f, 0.082f, 0.86f);
    private static readonly Color RowDark = new Color(0.086f, 0.101f, 0.125f, 0.82f);

    private const float PanelWidth = 1240f;
    private const float PanelHeight = 900f;
    private const float RowWidth = 1176f;
    private const float RowHeight = 128f;
    private const float RowGap = 10f;
    private const float RowStartY = 152f;

    private class RowRefs
    {
        public RectTransform root;
        public CanvasGroup highlight;
        public TextMeshProUGUI numeral;
        public TextMeshProUGUI slotName;
        public TextMeshProUGUI moduleName;
        public TextMeshProUGUI patternCode;
        public TextMeshProUGUI lore;
        public TextMeshProUGUI effect;
        public TextMeshProUGUI state;
        public TextMeshProUGUI actionLabel;
        public Button button;
        public TextMeshProUGUI dropLabel;
        public Button dropButton;
    }

    private class MenuRefs
    {
        public GameObject root;
        public CanvasGroup group;
        public RectTransform panel;
        public TextMeshProUGUI weaponName;
        public TextMeshProUGUI platform;
        public TextMeshProUGUI armoryStatus;
        public TextMeshProUGUI footerHint;
        public GameObject unarmedNotice;
        public List<RowRefs> rows;
    }

    private static Sprite uiSprite;
    private static Sprite knobSprite;
    private static TMP_FontAsset fontAnton;
    private static TMP_FontAsset fontOswald;
    private static TMP_FontAsset fontRoboto;

    [MenuItem("Tools/Attachments/Rebuild Attachment Menu UI")]
    public static void Build()
    {
        GameObject canvasRoot = PrefabUtility.LoadPrefabContents(CanvasPrefabPath);
        if (canvasRoot == null)
        {
            Debug.LogError("[AttachmentMenuBuilder] Khong load duoc " + CanvasPrefabPath);
            return;
        }

        try
        {
            uiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            knobSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            fontAnton = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAntonPath);
            fontOswald = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontOswaldPath);
            fontRoboto = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontRobotoPath);

            if (fontAnton == null || fontOswald == null || fontRoboto == null)
            {
                Debug.LogError("[AttachmentMenuBuilder] Thieu TMP font asset.");
                return;
            }

            Transform old = canvasRoot.transform.Find(RootName);
            if (old != null)
            {
                UnityEngine.Object.DestroyImmediate(old.gameObject);
            }

            MenuRefs refs = BuildHierarchy(canvasRoot);

            AttachmentMenuUI menu = canvasRoot.GetComponent<AttachmentMenuUI>();
            if (menu == null)
            {
                menu = canvasRoot.AddComponent<AttachmentMenuUI>();
            }

            WireReferences(menu, refs);

            PrefabUtility.SaveAsPrefabAsset(canvasRoot, CanvasPrefabPath);
            AssetDatabase.SaveAssets();
            Debug.Log("[AttachmentMenuBuilder] Da dung Attachment Menu UI (" + refs.rows.Count + " rows).");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(canvasRoot);
        }
    }

    // ------------------------------------------------------------------ Hierarchy

    private static MenuRefs BuildHierarchy(GameObject canvasRoot)
    {
        MenuRefs refs = new MenuRefs();

        RectTransform menuRoot = Rect(RootName, canvasRoot.transform);
        Stretch(menuRoot);
        CanvasGroup menuGroup = menuRoot.gameObject.AddComponent<CanvasGroup>();
        menuGroup.alpha = 1f;
        menuGroup.interactable = true;
        menuGroup.blocksRaycasts = true;
        refs.root = menuRoot.gameObject;
        refs.group = menuGroup;

        // --- Backdrop + cac lop "haze" mo phong do mo (stacked translucent shapes) ---
        RectTransform backdrop = Rect("Backdrop", menuRoot);
        Stretch(backdrop);
        Img(backdrop, null, new Color(0.008f, 0.010f, 0.014f, 0.68f), false, true);

        RectTransform hazeA = Rect("HazeA", menuRoot);
        Center(hazeA, 0f, 40f, 1660f, 720f);
        hazeA.localRotation = Quaternion.Euler(0f, 0f, -8f);
        Img(hazeA, uiSprite, new Color(0.16f, 0.19f, 0.24f, 0.10f), true, false);

        RectTransform hazeB = Rect("HazeB", menuRoot);
        Center(hazeB, 120f, -120f, 1420f, 460f);
        hazeB.localRotation = Quaternion.Euler(0f, 0f, 11f);
        Img(hazeB, uiSprite, new Color(0.25f, 0.21f, 0.12f, 0.07f), true, false);

        // --- Panel chinh ---
        RectTransform panel = Rect("Panel", menuRoot);
        Center(panel, 0f, 0f, PanelWidth, PanelHeight);
        refs.panel = panel;

        RectTransform frame = Rect("Frame", panel);
        Stretch(frame, 4f, 4f, 4f, 4f);
        Img(frame, uiSprite, new Color(0.788f, 0.635f, 0.153f, 0.55f), true, false);

        RectTransform fill = Rect("Fill", panel);
        Stretch(fill);
        Img(fill, uiSprite, PanelDark, true, false);

        RectTransform headerBand = Rect("HeaderBand", panel);
        PlaceTopLeft(headerBand, 4f, 4f, PanelWidth - 8f, 136f);
        Img(headerBand, uiSprite, new Color(0.10f, 0.115f, 0.145f, 0.55f), true, false);

        RectTransform topBar = Rect("TopBar", panel);
        PlaceTopLeft(topBar, 0f, 0f, PanelWidth, 5f);
        Img(topBar, null, new Color(0.85f, 0.70f, 0.25f, 0.85f), false, false);

        // --- Goc kim loai + dinh tan trang tri ---
        BuildCornerStud(panel, 14f, 14f);
        BuildCornerStud(panel, PanelWidth - 14f, 14f);
        BuildCornerStud(panel, 14f, PanelHeight - 14f);
        BuildCornerStud(panel, PanelWidth - 14f, PanelHeight - 14f);

        for (int i = 0; i < 7; i++)
        {
            RectTransform rivet = Rect("Rivet_" + i, panel);
            PlaceTopLeftCentered(rivet, 160f + i * 152f, PanelHeight - 16f, 8f, 8f);
            Img(rivet, knobSprite, new Color(0.753f, 0.769f, 0.784f, 0.28f), false, false);
        }

        // --- Header: emblem + title ---
        RectTransform emblem = Rect("Emblem", panel);
        PlaceTopLeftCentered(emblem, 46f, 30f, 30f, 30f);
        emblem.localRotation = Quaternion.Euler(0f, 0f, 45f);
        Img(emblem, null, new Color(0.85f, 0.70f, 0.25f, 0.92f), false, false);

        RectTransform emblemCore = Rect("EmblemCore", emblem);
        Stretch(emblemCore, 7f, 7f, 7f, 7f);
        Img(emblemCore, null, new Color(0.055f, 0.065f, 0.082f, 1f), false, false);

        RectTransform titleRt = Rect("TitleText", panel);
        PlaceTopLeft(titleRt, 98f, 16f, 760f, 56f);
        Txt(titleRt, fontAnton, 40f, GoldBright, TextAlignmentOptions.Left, "MUNITIONS & ATTACHMENTS", 3f).overflowMode = TextOverflowModes.Overflow;

        RectTransform subtitleRt = Rect("SubtitleText", panel);
        PlaceTopLeft(subtitleRt, 100f, 76f, 760f, 22f);
        Txt(subtitleRt, fontOswald, 14f, new Color(0.62f, 0.65f, 0.70f, 1f), TextAlignmentOptions.Left,
            "ARMORY PATTERN // MACHINE CULT // CLEARANCE SIGMA-9", 5f).overflowMode = TextOverflowModes.Overflow;

        // --- Header: khoi thong tin vu khi dang cam (canh phai) ---
        RectTransform weaponCaption = Rect("WeaponCaption", panel);
        PlaceTopRight(weaponCaption, 48f, 20f, 320f, 18f);
        Txt(weaponCaption, fontOswald, 12f, Muted, TextAlignmentOptions.Right, "PATTERN", 6f);

        RectTransform weaponNameRt = Rect("WeaponNameText", panel);
        PlaceTopRight(weaponNameRt, 48f, 38f, 520f, 40f);
        refs.weaponName = Txt(weaponNameRt, fontOswald, 34f, Gold, TextAlignmentOptions.Right, "UNARMED", 2f);
        refs.weaponName.enableAutoSizing = true;
        refs.weaponName.fontSizeMin = 16f;
        refs.weaponName.fontSizeMax = 34f;

        RectTransform platformRt = Rect("PlatformText", panel);
        PlaceTopRight(platformRt, 48f, 84f, 420f, 20f);
        refs.platform = Txt(platformRt, fontOswald, 15f, Steel, TextAlignmentOptions.Right, "UNKNOWN", 3f);

        RectTransform armoryRt = Rect("ArmoryStatusText", panel);
        PlaceTopRight(armoryRt, 48f, 108f, 420f, 20f);
        refs.armoryStatus = Txt(armoryRt, fontOswald, 15f, new Color(0.788f, 0.635f, 0.153f, 0.9f),
            TextAlignmentOptions.Right, "0 ENGAGED / 0 ISSUED", 3f);

        RectTransform headerDivider = Rect("HeaderDivider", panel);
        PlaceTopLeft(headerDivider, 0f, 140f, PanelWidth, 2f);
        Img(headerDivider, null, new Color(0.788f, 0.635f, 0.153f, 0.30f), false, false);

        // --- 5 rows ---
        RectTransform rowsContainer = Rect("Rows", panel);
        Stretch(rowsContainer);
        refs.rows = new List<RowRefs>(5);
        for (int i = 0; i < 5; i++)
        {
            refs.rows.Add(BuildRow(rowsContainer, i));
        }

        // --- Unarmed notice (phu len vung rows khi chua cam vu khi nao) ---
        RectTransform notice = Rect("UnarmedNotice", panel);
        PlaceTopLeft(notice, 32f, RowStartY, RowWidth, 680f);
        Img(notice, uiSprite, new Color(0.09f, 0.022f, 0.022f, 0.95f), true, false);

        RectTransform noticeFrame = Rect("NoticeFrame", notice);
        Stretch(noticeFrame, 3f, 3f, 3f, 3f);
        Img(noticeFrame, uiSprite, new Color(0.545f, 0.106f, 0.106f, 0.55f), true, false);

        RectTransform noticeInner = Rect("NoticeInner", notice);
        Stretch(noticeInner, 6f, 6f, 6f, 6f);
        Img(noticeInner, uiSprite, new Color(0.07f, 0.02f, 0.02f, 0.96f), true, false);

        RectTransform noticeTitle = Rect("NoticeTitle", notice);
        Center(noticeTitle, 0f, 26f, 1100f, 60f);
        Txt(noticeTitle, fontAnton, 40f, new Color(0.80f, 0.25f, 0.22f, 1f), TextAlignmentOptions.Center,
            "NO PATTERN BOUND", 4f).overflowMode = TextOverflowModes.Overflow;

        RectTransform noticeBody = Rect("NoticeBody", notice);
        Center(noticeBody, 0f, -34f, 900f, 30f);
        Txt(noticeBody, fontOswald, 18f, Steel, TextAlignmentOptions.Center,
            "Recover a weapon pattern in the field to administer attachments.", 1.5f);

        refs.unarmedNotice = notice.gameObject;

        // --- Footer ---
        RectTransform footerDivider = Rect("FooterDivider", panel);
        PlaceTopLeft(footerDivider, 0f, 836f, PanelWidth, 2f);
        Img(footerDivider, null, new Color(0.788f, 0.635f, 0.153f, 0.22f), false, false);

        RectTransform footerHintRt = Rect("FooterHintText", panel);
        PlaceTopLeft(footerHintRt, 44f, 850f, 820f, 26f);
        refs.footerHint = Txt(footerHintRt, fontOswald, 15f, new Color(0.60f, 0.63f, 0.68f, 1f),
            TextAlignmentOptions.Left, "[TAB] CLOSE    [UP/DOWN] SELECT    [ENTER] ISSUE / FIT / STRIP", 2f);

        RectTransform footerRightRt = Rect("FooterRightText", panel);
        PlaceTopRight(footerRightRt, 44f, 852f, 520f, 20f);
        Txt(footerRightRt, fontOswald, 13f, Muted, TextAlignmentOptions.Right,
            "LEDGER 7-ALPHA // COGITATOR LINK NOMINAL", 3f);

        return refs;
    }

    private static void BuildCornerStud(Transform parent, float centerX, float centerY)
    {
        RectTransform stud = Rect("CornerStud", parent);
        PlaceTopLeftCentered(stud, centerX - 9f, centerY - 9f, 18f, 18f);
        stud.localRotation = Quaternion.Euler(0f, 0f, 45f);
        Img(stud, null, new Color(0.85f, 0.70f, 0.25f, 0.75f), false, false);
    }

    private static RowRefs BuildRow(Transform parent, int index)
    {
        RowRefs refs = new RowRefs();

        float y = RowStartY + index * (RowHeight + RowGap);
        RectTransform row = Rect("Row_" + index, parent);
        PlaceTopLeft(row, 32f, y, RowWidth, RowHeight);
        CanvasGroup rowGroup = row.gameObject.AddComponent<CanvasGroup>();
        rowGroup.alpha = 1f;
        refs.root = row;

        RectTransform rowBg = Rect("RowBg", row);
        Stretch(rowBg);
        Img(rowBg, uiSprite, RowDark, true, true);

        // Lop hover (AttachmentRowHover dieu khien alpha)
        RectTransform hoverRt = Rect("HoverHighlight", row);
        Stretch(hoverRt);
        Image hoverImg = Img(hoverRt, uiSprite, new Color(0.753f, 0.769f, 0.784f, 0.07f), true, false);
        hoverImg.raycastTarget = false;
        CanvasGroup hoverGroup = hoverRt.gameObject.AddComponent<CanvasGroup>();
        hoverGroup.alpha = 0f;
        hoverGroup.interactable = false;
        hoverGroup.blocksRaycasts = false;

        // Lop selection (AttachmentMenuUI dieu khien alpha)
        RectTransform selRt = Rect("SelectionHighlight", row);
        Stretch(selRt);
        Image selImg = Img(selRt, uiSprite, new Color(0.788f, 0.635f, 0.153f, 0.13f), true, false);
        selImg.raycastTarget = false;
        CanvasGroup selGroup = selRt.gameObject.AddComponent<CanvasGroup>();
        selGroup.alpha = 0f;
        selGroup.interactable = false;
        selGroup.blocksRaycasts = false;
        refs.highlight = selGroup;

        RectTransform selBar = Rect("SelectionBar", selRt);
        selBar.anchorMin = new Vector2(0f, 0f);
        selBar.anchorMax = new Vector2(0f, 1f);
        selBar.pivot = new Vector2(0f, 0.5f);
        selBar.anchoredPosition = Vector2.zero;
        selBar.sizeDelta = new Vector2(6f, 0f);
        Img(selBar, null, new Color(0.88f, 0.73f, 0.28f, 0.95f), false, false);

        // Noi dung dong (duoc day nhe sang phai khi hover)
        RectTransform content = Rect("Content", row);
        Stretch(content);

        // Cot 1: numeral
        RectTransform numeralFrame = Rect("NumeralFrame", content);
        PlaceTopLeft(numeralFrame, 17f, 17f, 94f, 94f);
        Img(numeralFrame, uiSprite, new Color(0.788f, 0.635f, 0.153f, 0.30f), true, false);

        RectTransform numeralPlate = Rect("NumeralPlate", content);
        PlaceTopLeft(numeralPlate, 19f, 19f, 90f, 90f);
        Img(numeralPlate, uiSprite, new Color(0.039f, 0.047f, 0.059f, 0.95f), true, false);

        RectTransform numeralRt = Rect("NumeralText", numeralPlate);
        Stretch(numeralRt, 4f, 4f, 4f, 4f);
        refs.numeral = Txt(numeralRt, fontAnton, 46f, Gold, TextAlignmentOptions.Center, "I", 0f);

        // Cot 2: ten slot / ma / trang thai
        RectTransform slotNameRt = Rect("SlotNameText", content);
        PlaceTopLeft(slotNameRt, 132f, 14f, 230f, 28f);
        refs.slotName = Txt(slotNameRt, fontOswald, 22f, Steel, TextAlignmentOptions.Left, "OPTIC", 3f);

        RectTransform patternRt = Rect("PatternCodeText", content);
        PlaceTopLeft(patternRt, 132f, 46f, 230f, 20f);
        refs.patternCode = Txt(patternRt, fontOswald, 15f, new Color(0.55f, 0.50f, 0.36f, 1f),
            TextAlignmentOptions.Left, "---", 2f);

        RectTransform stateRt = Rect("StateText", content);
        PlaceTopLeft(stateRt, 132f, 72f, 230f, 22f);
        refs.state = Txt(stateRt, fontOswald, 16f, Blood, TextAlignmentOptions.Left, "UNISSUED", 3f);

        RectTransform rule = Rect("VerticalRule", content);
        PlaceTopLeft(rule, 368f, 18f, 2f, 92f);
        Img(rule, null, new Color(1f, 1f, 1f, 0.07f), false, false);

        // Cot 3: module
        RectTransform moduleRt = Rect("ModuleNameText", content);
        PlaceTopLeft(moduleRt, 390f, 12f, 440f, 34f);
        refs.moduleName = Txt(moduleRt, fontOswald, 26f, Gold, TextAlignmentOptions.Left, "AWAITING ISSUE", 1f);

        RectTransform loreRt = Rect("LoreText", content);
        PlaceTopLeft(loreRt, 390f, 50f, 440f, 24f);
        refs.lore = Txt(loreRt, fontRoboto, 15f, new Color(0.60f, 0.63f, 0.68f, 1f),
            TextAlignmentOptions.Left, string.Empty, 0f);

        RectTransform effectRt = Rect("EffectText", content);
        PlaceTopLeft(effectRt, 390f, 78f, 440f, 24f);
        refs.effect = Txt(effectRt, fontOswald, 16f, new Color(0.80f, 0.70f, 0.40f, 1f),
            TextAlignmentOptions.Left, string.Empty, 1f);

        // Cot 4: nut hanh dong (EQUIP / UNEQUIP / REQUISITION)
        RectTransform buttonRt = Rect("ActionButton", content);
        PlaceTopLeft(buttonRt, 848f, 38f, 186f, 52f);
        Image buttonFrame = Img(buttonRt, uiSprite, new Color(0.62f, 0.50f, 0.17f, 1f), true, true);
        buttonFrame.raycastTarget = true;

        RectTransform buttonFillRt = Rect("Fill", buttonRt);
        Stretch(buttonFillRt, 3f, 3f, 3f, 3f);
        Image buttonFill = Img(buttonFillRt, uiSprite, new Color(0.086f, 0.101f, 0.125f, 0.98f), true, false);
        buttonFill.raycastTarget = false;

        RectTransform actionLabelRt = Rect("ActionLabel", buttonRt);
        Stretch(actionLabelRt, 6f, 4f, 6f, 4f);
        refs.actionLabel = Txt(actionLabelRt, fontOswald, 18f, Gold, TextAlignmentOptions.Center, "REQUISITION", 2f);

        Button button = buttonRt.gameObject.AddComponent<Button>();
        button.targetGraphic = buttonFill;
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = button.colors;
        colors.normalColor = new Color(0.086f, 0.101f, 0.125f, 0.98f);
        colors.highlightedColor = new Color(0.20f, 0.23f, 0.28f, 1f);
        colors.pressedColor = new Color(0.42f, 0.34f, 0.14f, 1f);
        colors.selectedColor = new Color(0.086f, 0.101f, 0.125f, 0.98f);
        colors.disabledColor = new Color(0.07f, 0.08f, 0.09f, 0.55f);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        Navigation nav = button.navigation;
        nav.mode = Navigation.Mode.None;
        button.navigation = nav;
        refs.button = button;

        // Cot 5: nut DROP (chi bat khi da UNEQUIP va da so huu)
        RectTransform dropRt = Rect("DropButton", content);
        PlaceTopLeft(dropRt, 1044f, 38f, 108f, 52f);
        Image dropFrame = Img(dropRt, uiSprite, new Color(0.545f, 0.106f, 0.106f, 0.85f), true, true);
        dropFrame.raycastTarget = true;

        RectTransform dropFillRt = Rect("Fill", dropRt);
        Stretch(dropFillRt, 3f, 3f, 3f, 3f);
        Image dropFill = Img(dropFillRt, uiSprite, new Color(0.086f, 0.101f, 0.125f, 0.98f), true, false);
        dropFill.raycastTarget = false;

        RectTransform dropLabelRt = Rect("DropLabel", dropRt);
        Stretch(dropLabelRt, 4f, 4f, 4f, 4f);
        refs.dropLabel = Txt(dropLabelRt, fontOswald, 13f, Muted, TextAlignmentOptions.Center, "DROP", 1f);

        Button dropButton = dropRt.gameObject.AddComponent<Button>();
        dropButton.targetGraphic = dropFill;
        dropButton.transition = Selectable.Transition.ColorTint;
        ColorBlock dropColors = dropButton.colors;
        dropColors.normalColor = new Color(0.086f, 0.101f, 0.125f, 0.98f);
        dropColors.highlightedColor = new Color(0.32f, 0.12f, 0.12f, 1f);
        dropColors.pressedColor = new Color(0.545f, 0.106f, 0.106f, 1f);
        dropColors.selectedColor = new Color(0.086f, 0.101f, 0.125f, 0.98f);
        dropColors.disabledColor = new Color(0.07f, 0.08f, 0.09f, 0.35f);
        dropColors.colorMultiplier = 1f;
        dropColors.fadeDuration = 0.08f;
        dropButton.colors = dropColors;
        Navigation dropNav = dropButton.navigation;
        dropNav.mode = Navigation.Mode.None;
        dropButton.navigation = dropNav;
        refs.dropButton = dropButton;

        // Hover: bat lop HoverHighlight va day Content sang phai nhe
        AttachmentRowHover hover = row.gameObject.AddComponent<AttachmentRowHover>();
        SerializedObject hoverSo = new SerializedObject(hover);
        hoverSo.FindProperty("highlightGroup").objectReferenceValue = hoverGroup;
        hoverSo.FindProperty("contentRoot").objectReferenceValue = content;
        hoverSo.FindProperty("hoverOffsetX").floatValue = 8f;
        hoverSo.FindProperty("fadeSpeed").floatValue = 12f;
        hoverSo.ApplyModifiedPropertiesWithoutUndo();

        return refs;
    }

    // ------------------------------------------------------------------ Wiring

    private static void WireReferences(AttachmentMenuUI menu, MenuRefs refs)
    {
        SerializedObject so = new SerializedObject(menu);
        so.FindProperty("weaponSwitcher").objectReferenceValue = null;
        so.FindProperty("menuRoot").objectReferenceValue = refs.root;
        so.FindProperty("menuGroup").objectReferenceValue = refs.group;
        so.FindProperty("panelTransform").objectReferenceValue = refs.panel;
        so.FindProperty("weaponNameText").objectReferenceValue = refs.weaponName;
        so.FindProperty("platformText").objectReferenceValue = refs.platform;
        so.FindProperty("armoryStatusText").objectReferenceValue = refs.armoryStatus;
        so.FindProperty("footerHintText").objectReferenceValue = refs.footerHint;
        so.FindProperty("unarmedNotice").objectReferenceValue = refs.unarmedNotice;

        SerializedProperty rowsProp = so.FindProperty("rows");
        rowsProp.arraySize = refs.rows.Count;
        for (int i = 0; i < refs.rows.Count; i++)
        {
            SerializedProperty element = rowsProp.GetArrayElementAtIndex(i);
            RowRefs r = refs.rows[i];
            element.FindPropertyRelative("root").objectReferenceValue = r.root;
            element.FindPropertyRelative("highlightGroup").objectReferenceValue = r.highlight;
            element.FindPropertyRelative("numeralText").objectReferenceValue = r.numeral;
            element.FindPropertyRelative("slotNameText").objectReferenceValue = r.slotName;
            element.FindPropertyRelative("moduleNameText").objectReferenceValue = r.moduleName;
            element.FindPropertyRelative("patternCodeText").objectReferenceValue = r.patternCode;
            element.FindPropertyRelative("loreText").objectReferenceValue = r.lore;
            element.FindPropertyRelative("effectText").objectReferenceValue = r.effect;
            element.FindPropertyRelative("stateText").objectReferenceValue = r.state;
            element.FindPropertyRelative("actionLabel").objectReferenceValue = r.actionLabel;
            element.FindPropertyRelative("actionButton").objectReferenceValue = r.button;
            element.FindPropertyRelative("dropLabel").objectReferenceValue = r.dropLabel;
            element.FindPropertyRelative("dropButton").objectReferenceValue = r.dropButton;
        }

        so.FindProperty("allowLegacyInput").boolValue = true;
        so.FindProperty("fadeSpeed").floatValue = 14f;
        so.FindProperty("slideOffset").floatValue = 48f;
        so.ApplyModifiedPropertiesWithoutUndo();

        if (refs.root != null)
        {
            refs.root.SetActive(false);
        }

        EditorUtility.SetDirty(menu);
    }

    // ------------------------------------------------------------------ Helpers

    private static RectTransform Rect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.localScale = Vector3.one;
        rt.localRotation = Quaternion.identity;
        return rt;
    }

    private static RectTransform Stretch(RectTransform rt, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
        return rt;
    }

    private static RectTransform PlaceTopLeft(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    private static RectTransform PlaceTopLeftCentered(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(x + w * 0.5f, -(y + h * 0.5f));
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    private static RectTransform PlaceTopRight(RectTransform rt, float xFromRight, float y, float w, float h)
    {
        rt.anchorMin = new Vector2(1f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-xFromRight, -y);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    private static RectTransform Center(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    private static Image Img(RectTransform rt, Sprite sprite, Color color, bool sliced, bool raycast)
    {
        Image img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = raycast;
        if (sliced && sprite != null)
        {
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1f;
        }
        return img;
    }

    private static TextMeshProUGUI Txt(RectTransform rt, TMP_FontAsset font, float size, Color color,
        TextAlignmentOptions align, string text, float charSpacing)
    {
        TextMeshProUGUI t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.text = text;
        t.characterSpacing = charSpacing;
        t.richText = false;
        t.raycastTarget = false;
        t.enableAutoSizing = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        t.margin = Vector4.zero;
        t.extraPadding = false;
        return t;
    }
}
#endif
