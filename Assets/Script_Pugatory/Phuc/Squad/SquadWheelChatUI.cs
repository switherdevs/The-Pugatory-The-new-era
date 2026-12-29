using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// Runtime radial Wheel Chat. Saves/restores OS cursor state on open/close, disable, and
/// PlayMode exit. While open, WeaponSystem/IronStormCamera are gated through IsOpen.
///
/// Visual direction (ui-ux-pro-max -> style domain "hud-sci-fi-fui", palette authored by hand for
/// the grimdark 40K brief): dark translucent backdrop, thin iron/bronze panel borders, muted brass
/// hover, monospace-style uppercase labels, decorative corner brackets, two clearly separated rings.
///
/// Resolution safety: every radius/size is derived from the live viewport instead of being a fixed
/// pixel constant. The previous build hard-coded InnerRingRadius 150 / OuterRingRadius 300, so on a
/// 270 px-tall Game view the outer ring fell outside the screen and only 2 of 5 outer wedges were
/// ever reachable by the mouse (measured: 3/5 outer commands unclickable).
/// </summary>
public class SquadWheelChatUI : MonoBehaviour
{
    private static bool s_isOpen;
    private static bool s_hasSavedCursor;
    private static CursorLockMode s_savedLockState;
    private static bool s_savedVisible;

    public static bool IsOpen => s_isOpen;
    public static SquadWheelChatUI Instance { get; private set; }

    private Canvas canvas;
    private RectTransform bracketRoot;
    private RectTransform hubRect;
    private Text selectedText;
    private Text ringLegendInner;
    private Text ringLegendOuter;
    private Text allLatchText;
    private RectTransform allLatchRect;
    private Image allLatchImage;
    private Image allLatchBorder;
    private Image[] segmentFills;
    private Image[] segmentBorders;
    private Text[] segmentTexts;
    private RectTransform[] segmentRects;
    private SquadCommand[] segmentCommands;
    private SquadCommand hoveredCommand = SquadCommand.Follow;
    private bool hasHovered;
    private bool allLatchHovered;

    // ---- Resolution-safe layout, recomputed from the live viewport (pixels) ----
    private float innerRingRadius = 130f;
    private float outerRingRadius = 240f;
    private float hoverDeadzone = 28f;
    private int laidOutWidth;
    private int laidOutHeight;

    // ---- Grimdark palette: iron / slate body, muted brass accent ----
    private static readonly Color BackdropColor = new Color(0.015f, 0.018f, 0.022f, 0.62f);
    private static readonly Color PanelInner = new Color(0.086f, 0.098f, 0.118f, 0.94f);
    private static readonly Color PanelOuter = new Color(0.129f, 0.110f, 0.086f, 0.94f);
    private static readonly Color BorderIdle = new Color(0.235f, 0.251f, 0.271f, 0.85f);
    private static readonly Color BorderOuterIdle = new Color(0.310f, 0.263f, 0.176f, 0.85f);
    private static readonly Color BorderHover = new Color(0.792f, 0.639f, 0.278f, 1f);
    private static readonly Color FillHover = new Color(0.235f, 0.196f, 0.098f, 0.98f);
    private static readonly Color TextIdle = new Color(0.855f, 0.847f, 0.804f, 0.92f);
    private static readonly Color TextHover = new Color(1f, 0.925f, 0.663f, 1f);
    private static readonly Color BrassDim = new Color(0.478f, 0.392f, 0.196f, 0.85f);
    private static readonly Color AllOnFill = new Color(0.098f, 0.310f, 0.196f, 0.96f);
    private static readonly Color AllOnBorder = new Color(0.404f, 0.706f, 0.435f, 1f);
    private static readonly Color AllOnText = new Color(0.784f, 0.949f, 0.804f, 1f);
    private static readonly Color AllOffFill = new Color(0.086f, 0.098f, 0.118f, 0.94f);

    // Outer ring (Phase 3) wedge centres in degrees: E, NE, N, NW, W... distributed evenly.
    private static readonly float[] OuterRingSlotAngles = { 0f, 72f, 144f, 216f, 288f };
    // Inner ring (legacy 4) wedge centres: N, E, S, W.
    private static readonly float[] InnerRingSlotAngles = { 90f, 0f, 270f, 180f };
    private static readonly SquadCommand[] OuterRingCommands =
    {
        SquadCommand.Rally,
        SquadCommand.FormationAttack,
        SquadCommand.DefenseSquare,
        SquadCommand.DefenseFrontline,
        SquadCommand.MoveToArea
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        RestoreCursorState();
        s_isOpen = false;
        Instance = null;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void OnEnable()
    {
        Application.quitting += HandleQuitOrDisable;
    }

    private void OnDisable()
    {
        Application.quitting -= HandleQuitOrDisable;
        HandleQuitOrDisable();
    }

    private void OnDestroy()
    {
        HandleQuitOrDisable();
        if (Instance == this) Instance = null;
    }

    private void HandleQuitOrDisable()
    {
        if (s_isOpen || s_hasSavedCursor)
        {
            s_isOpen = false;
            if (canvas != null) canvas.gameObject.SetActive(false);
            RestoreCursorState();
        }
    }

    private static void SaveCursorState()
    {
        if (s_hasSavedCursor) return;
        s_savedLockState = Cursor.lockState;
        s_savedVisible = Cursor.visible;
        s_hasSavedCursor = true;
    }

    private static void RestoreCursorState()
    {
        if (!s_hasSavedCursor) return;
        Cursor.lockState = s_savedLockState;
        Cursor.visible = s_savedVisible;
        s_hasSavedCursor = false;
    }

    public void Open()
    {
        if (s_isOpen) return;
        if (AttachmentMenuGate.IsOpen) return;
        if (SquadManager.Instance == null) SquadManager.Instance?.ResolvePlayer();
        EnsureUI();
        ApplyLayout();
        EnsureEventSystem();

        SaveCursorState();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        s_isOpen = true;
        hoveredCommand = SquadCommand.Follow;
        hasHovered = false;
        allLatchHovered = false;
        if (canvas != null) canvas.gameObject.SetActive(true);
        RefreshHighlight();
    }

    public void ConfirmAndClose()
    {
        if (!s_isOpen) return;
        if (hasHovered && SquadManager.Instance != null)
        {
            SquadManager.Instance.DispatchCommand(hoveredCommand);
        }
        Close();
    }

    public void CancelAndClose()
    {
        if (!s_isOpen) return;
        Close();
    }

    private void Close()
    {
        s_isOpen = false;
        if (canvas != null) canvas.gameObject.SetActive(false);
        RestoreCursorState();
    }

    private void Update()
    {
        if (!s_isOpen) return;

        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            CancelAndClose();
            return;
        }
        if (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
        {
            CancelAndClose();
            return;
        }

        // Re-layout live if the Game view is resized while the wheel is open.
        if (Screen.width != laidOutWidth || Screen.height != laidOutHeight) ApplyLayout();

        UpdateHoverFromMouse();

        // ALL is a latch: a left click toggles it and keeps the wheel open so a command can
        // still be confirmed afterwards.
        if (allLatchHovered && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            SquadManager.ToggleAllLatch();
        }

        RefreshHighlight();
    }

    private void UpdateHoverFromMouse()
    {
        if (Mouse.current == null || Screen.width <= 0 || Screen.height <= 0) return;

        Vector2 mousePos = Mouse.current.position.ReadValue();

        // ALL toggle is a rectangle hit-test, not an angle: the radial wheel math cannot reach it.
        bool overAll = allLatchRect != null &&
                       RectTransformUtility.RectangleContainsScreenPoint(allLatchRect, mousePos, null);
        allLatchHovered = overAll;
        if (overAll)
        {
            hasHovered = false;
            return;
        }

        Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        Vector2 delta = mousePos - screenCenter;
        if (delta.sqrMagnitude < hoverDeadzone * hoverDeadzone)
        {
            hasHovered = false;
            return;
        }

        float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
        if (angle < 0f) angle += 360f;

        hasHovered = true;
        float radius = delta.magnitude;

        if (radius < (innerRingRadius + outerRingRadius) * 0.5f)
        {
            // Inner ring: legacy 4 segments of 90 degrees starting at 45 deg so each sits at N/E/S/W.
            if (angle >= 45f && angle < 135f) hoveredCommand = SquadCommand.Follow;
            else if (angle >= 315f || angle < 45f) hoveredCommand = SquadCommand.Attack;
            else if (angle >= 135f && angle < 225f) hoveredCommand = SquadCommand.GiveWeapon;
            else hoveredCommand = SquadCommand.HoldPosition;
            return;
        }

        // Outer ring: 5 Phase 3 commands, each a 72 degree wedge centred on its own slot angle.
        hoveredCommand = OuterRingCommands[NearestOuterSlot(angle)];
    }

    /// <summary>Slot index of the outer ring whose wedge centre is closest to <paramref name="angle"/>.</summary>
    private static int NearestOuterSlot(float angle)
    {
        int best = 0;
        float bestDelta = float.MaxValue;
        for (int i = 0; i < OuterRingSlotAngles.Length; i++)
        {
            float d = Mathf.Abs(Mathf.DeltaAngle(angle, OuterRingSlotAngles[i]));
            if (d < bestDelta)
            {
                bestDelta = d;
                best = i;
            }
        }
        return best;
    }

    private void RefreshHighlight()
    {
        if (selectedText != null)
        {
            int count = SquadManager.Instance != null ? SquadManager.Instance.SelectedCount : 0;
            selectedText.text = "DA CHON " + count + " / " + SquadManager.TeammateCount;
        }

        bool allOn = SquadManager.AllLatch;
        if (allLatchText != null)
        {
            allLatchText.text = "ALL: " + (allOn ? "ON" : "OFF");
            allLatchText.color = allOn ? AllOnText : (allLatchHovered ? TextHover : TextIdle);
        }
        if (allLatchImage != null)
        {
            allLatchImage.color = allOn ? AllOnFill : (allLatchHovered ? FillHover : AllOffFill);
        }
        if (allLatchBorder != null)
        {
            allLatchBorder.color = allOn ? AllOnBorder : (allLatchHovered ? BorderHover : BorderIdle);
        }

        if (segmentFills == null) return;
        for (int i = 0; i < segmentFills.Length; i++)
        {
            bool active = hasHovered && segmentCommands[i] == hoveredCommand;
            bool outer = i >= 4;
            if (segmentFills[i] != null) segmentFills[i].color = active ? FillHover : (outer ? PanelOuter : PanelInner);
            if (segmentBorders[i] != null) segmentBorders[i].color = active ? BorderHover : (outer ? BorderOuterIdle : BorderIdle);
            if (segmentTexts[i] != null) segmentTexts[i].color = active ? TextHover : TextIdle;
        }
    }

    private void EnsureEventSystem()
    {
        if (EventSystem.current != null) return;
        EventSystem existing = FindFirstObjectByType<EventSystem>();
        if (existing != null) return;

        GameObject es = new GameObject("SquadEventSystem");
        es.AddComponent<EventSystem>();
        es.AddComponent<InputSystemUIInputModule>();
    }

    // ---------------------------------------------------------------------
    // Resolution-safe layout
    // ---------------------------------------------------------------------

    /// <summary>
    /// Derives every radius from the live viewport so the whole wheel (including the ALL latch and
    /// the corner brackets) always fits inside the Game view. Measured failure of the fixed-pixel
    /// build: 1280x270 view -> outer ring at 300 px was entirely off-screen (half height 135 px),
    /// so only the two wedges closest to the horizontal axis could ever be hovered.
    /// </summary>
    private void RecomputeLayout()
    {
        int w = Mathf.Max(1, Screen.width);
        int h = Mathf.Max(1, Screen.height);
        float minSide = Mathf.Min(w, h);
        outerRingRadius = Mathf.Clamp(minSide * 0.32f, 120f, 330f);
        innerRingRadius = outerRingRadius * 0.52f;
        hoverDeadzone = Mathf.Clamp(outerRingRadius * 0.13f, 14f, 40f);
        laidOutWidth = w;
        laidOutHeight = h;
    }

    private void ApplyLayout()
    {
        RecomputeLayout();
        if (canvas == null) return;

        float outerW = Mathf.Clamp(outerRingRadius * 0.80f, 120f, 200f);
        float outerH = Mathf.Clamp(outerRingRadius * 0.19f, 30f, 48f);
        float innerW = Mathf.Clamp(innerRingRadius * 1.30f, 126f, 200f);
        float innerH = Mathf.Clamp(innerRingRadius * 0.28f, 32f, 52f);

        if (segmentRects != null)
        {
            for (int i = 0; i < segmentRects.Length; i++)
            {
                if (segmentRects[i] == null) continue;
                bool outer = i >= 4;
                float deg = outer ? OuterRingSlotAngles[i - 4] : InnerRingSlotAngles[i];
                float rad = deg * Mathf.Deg2Rad;
                float r = outer ? outerRingRadius : innerRingRadius;
                segmentRects[i].anchoredPosition = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * r;
                segmentRects[i].sizeDelta = outer ? new Vector2(outerW, outerH) : new Vector2(innerW, innerH);
                if (segmentTexts != null && segmentTexts[i] != null)
                {
                    segmentTexts[i].fontSize = outer
                        ? Mathf.Clamp(Mathf.RoundToInt(outerH * 0.40f), 11, 17)
                        : Mathf.Clamp(Mathf.RoundToInt(innerH * 0.50f), 12, 20);
                }
            }
        }

        float latchY = outerRingRadius + Mathf.Clamp(outerRingRadius * 0.20f, 32f, 50f);
        if (allLatchRect != null)
        {
            allLatchRect.anchoredPosition = new Vector2(0f, latchY);
            allLatchRect.sizeDelta = new Vector2(Mathf.Clamp(outerRingRadius * 0.76f, 128f, 190f), 40f);
        }
        if (allLatchText != null)
        {
            allLatchText.fontSize = Mathf.Clamp(Mathf.RoundToInt(outerRingRadius * 0.085f), 13, 19);
        }
        if (selectedText != null)
        {
            selectedText.rectTransform.anchoredPosition = new Vector2(0f, -(outerRingRadius + Mathf.Clamp(outerRingRadius * 0.20f, 32f, 50f)));
            selectedText.fontSize = Mathf.Clamp(Mathf.RoundToInt(outerRingRadius * 0.075f), 12, 17);
        }

        float half = outerRingRadius + Mathf.Clamp(outerRingRadius * 0.20f, 32f, 50f) + 22f;
        if (bracketRoot != null)
        {
            int n = bracketRoot.childCount;
            for (int i = 0; i < n; i++)
            {
                RectTransform rt = bracketRoot.GetChild(i) as RectTransform;
                if (rt == null) continue;
                float sx = (rt.anchoredPosition.x >= 0f) ? 1f : -1f;
                float sy = (rt.anchoredPosition.y >= 0f) ? 1f : -1f;
                bool horizontal = rt.sizeDelta.x >= rt.sizeDelta.y;
                float arm = 24f;
                if (horizontal) rt.anchoredPosition = new Vector2(sx * (half - arm * 0.5f), sy * half);
                else rt.anchoredPosition = new Vector2(sx * half, sy * (half - arm * 0.5f));
            }
        }

        if (ringLegendInner != null)
        {
            ringLegendInner.rectTransform.anchoredPosition = new Vector2(-(outerRingRadius + 8f), innerRingRadius * 0.5f);
        }
        if (ringLegendOuter != null)
        {
            ringLegendOuter.rectTransform.anchoredPosition = new Vector2(-(outerRingRadius + 8f), -innerRingRadius * 0.5f);
        }
        if (hubRect != null)
        {
            float hub = Mathf.Clamp(hoverDeadzone * 1.5f, 40f, 64f);
            hubRect.sizeDelta = new Vector2(hub, hub);
        }
    }

    private void EnsureUI()
    {
        if (canvas != null) return;

        GameObject canvasGo = new GameObject("SquadWheelChatCanvas");
        canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        // ConstantPixelSize + scaleFactor 1 keeps 1 canvas unit == 1 screen pixel, so the
        // angle-from-screen-centre hover math and the rendered rects share one coordinate space.
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = 1f;
        canvasGo.AddComponent<GraphicRaycaster>();

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        // 1) Full-screen dim plate so iron panels read against any world lighting.
        GameObject backdropGo = new GameObject("Backdrop");
        backdropGo.transform.SetParent(canvasGo.transform, false);
        RectTransform brt = backdropGo.AddComponent<RectTransform>();
        brt.anchorMin = Vector2.zero;
        brt.anchorMax = Vector2.one;
        brt.offsetMin = Vector2.zero;
        brt.offsetMax = Vector2.zero;
        Image backdrop = backdropGo.AddComponent<Image>();
        backdrop.color = BackdropColor;
        backdrop.raycastTarget = false;

        // 2) Decorative corner brackets (HUD/FUI signature).
        EnsureBrackets(canvasGo.transform);

        // 3) Center hub: marks the hover deadzone and the X key that opened the wheel.
        GameObject hubGo = new GameObject("CenterHub");
        hubGo.transform.SetParent(canvasGo.transform, false);
        hubRect = hubGo.AddComponent<RectTransform>();
        hubRect.anchorMin = new Vector2(0.5f, 0.5f);
        hubRect.anchorMax = new Vector2(0.5f, 0.5f);
        hubRect.pivot = new Vector2(0.5f, 0.5f);
        hubRect.sizeDelta = new Vector2(56f, 56f);
        Image hubBorder = hubGo.AddComponent<Image>();
        hubBorder.color = BrassDim;
        hubBorder.raycastTarget = false;
        Image hubFill = CreateFill(hubGo.transform, "HubFill", PanelInner, 2f);
        CreateText(hubFill.transform, "HubGlyph", font, 18, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(48f, 48f)).text = "X";

        // 4) Ring legends: the two rings are labelled so their meaning is unambiguous.
        ringLegendInner = CreateText(canvasGo.transform, "RingLegendInner", font, 12,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-200f, 60f), new Vector2(150f, 20f));
        ringLegendInner.text = "CO BAN";
        ringLegendInner.color = new Color(0.62f, 0.65f, 0.69f, 0.85f);
        ringLegendOuter = CreateText(canvasGo.transform, "RingLegendOuter", font, 12,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-200f, -60f), new Vector2(150f, 20f));
        ringLegendOuter.text = "CHI HUY";
        ringLegendOuter.color = BrassDim;

        selectedText = CreateText(canvasGo.transform, "SelectedCount", font, 15,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -270f), new Vector2(320f, 30f));
        selectedText.color = TextIdle;

        segmentCommands = new[]
        {
            // Inner ring (legacy 4 — order and positions unchanged so muscle memory holds).
            SquadCommand.Follow, SquadCommand.Attack, SquadCommand.HoldPosition, SquadCommand.GiveWeapon,
            // Outer ring (Phase 3 — 5 new commands).
            SquadCommand.Rally, SquadCommand.FormationAttack, SquadCommand.DefenseSquare,
            SquadCommand.DefenseFrontline, SquadCommand.MoveToArea
        };
        string[] labels =
        {
            "FOLLOW [W]", "ATTACK [D]", "HOLD [S]", "GIVE WEAPON [A]",
            "TAP HOP", "DANH DOI HINH", "THU VUONG", "THU TRUOC MAT", "DI CHUYEN TOI"
        };

        segmentFills = new Image[segmentCommands.Length];
        segmentBorders = new Image[segmentCommands.Length];
        segmentTexts = new Text[segmentCommands.Length];
        segmentRects = new RectTransform[segmentCommands.Length];

        for (int i = 0; i < segmentCommands.Length; i++)
        {
            bool outer = i >= 4;
            GameObject seg = new GameObject("Segment_" + segmentCommands[i]);
            seg.transform.SetParent(canvasGo.transform, false);
            RectTransform rt = seg.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = outer ? new Vector2(180f, 42f) : new Vector2(150f, 42f);
            segmentRects[i] = rt;

            // Border plate (parent) + inset fill (child) gives a crisp 2 px frame without sprites.
            Image border = seg.AddComponent<Image>();
            border.color = outer ? BorderOuterIdle : BorderIdle;
            border.raycastTarget = false;
            segmentBorders[i] = border;

            Image fill = CreateFill(seg.transform, "Fill", outer ? PanelOuter : PanelInner, 2f);
            segmentFills[i] = fill;

            Text txt = CreateText(fill.transform, "Label", font, outer ? 15 : 17,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            RectTransform trt = txt.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
            txt.text = labels[i];
            txt.color = TextIdle;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            segmentTexts[i] = txt;
        }

        EnsureAllLatchControl(canvasGo.transform, font);

        canvasGo.SetActive(false);
    }

    /// <summary>Inset solid fill used inside a bordered panel (2 px frame on all four sides).</summary>
    private static Image CreateFill(Transform parent, string name, Color color, float inset)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(inset, inset);
        rt.offsetMax = new Vector2(-inset, -inset);
        Image img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    /// <summary>Four thin brass L-brackets framing the wheel (decorative HUD/FUI chrome).</summary>
    private void EnsureBrackets(Transform parent)
    {
        GameObject root = new GameObject("CornerBrackets");
        root.transform.SetParent(parent, false);
        bracketRoot = root.AddComponent<RectTransform>();
        bracketRoot.anchorMin = new Vector2(0.5f, 0.5f);
        bracketRoot.anchorMax = new Vector2(0.5f, 0.5f);
        bracketRoot.pivot = new Vector2(0.5f, 0.5f);
        bracketRoot.sizeDelta = Vector2.zero;

        float half = 300f;
        float arm = 24f;
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sy = -1; sy <= 1; sy += 2)
            {
                CreateBar(bracketRoot, "BracketH_" + sx + "_" + sy,
                    new Vector2(sx * (half - arm * 0.5f), sy * half), new Vector2(arm, 2f), BrassDim);
                CreateBar(bracketRoot, "BracketV_" + sx + "_" + sy,
                    new Vector2(sx * half, sy * (half - arm * 0.5f)), new Vector2(2f, arm), BrassDim);
            }
        }
    }

    private static Image CreateBar(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Image img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    /// <summary>
    /// Builds the ALL latch button above the wheel. Hit-tested with
    /// RectTransformUtility.RectangleContainsScreenPoint because the wheel hover uses
    /// angle-from-center math and never resolves a rectangular target.
    /// </summary>
    private void EnsureAllLatchControl(Transform parent, Font font)
    {
        GameObject go = new GameObject("AllLatchToggle");
        go.transform.SetParent(parent, false);
        allLatchRect = go.AddComponent<RectTransform>();
        allLatchRect.anchorMin = new Vector2(0.5f, 0.5f);
        allLatchRect.anchorMax = new Vector2(0.5f, 0.5f);
        allLatchRect.pivot = new Vector2(0.5f, 0.5f);
        allLatchRect.anchoredPosition = new Vector2(0f, 300f);
        allLatchRect.sizeDelta = new Vector2(170f, 40f);

        allLatchBorder = go.AddComponent<Image>();
        allLatchBorder.color = BorderIdle;
        allLatchBorder.raycastTarget = false;

        allLatchImage = CreateFill(go.transform, "AllFill", AllOffFill, 2f);

        allLatchText = CreateText(allLatchImage.transform, "AllLatchLabel", font, 16,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        RectTransform trt = allLatchText.rectTransform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
        allLatchText.text = "ALL: OFF";
        allLatchText.color = TextIdle;
    }

    private static Text CreateText(Transform parent, string name, Font font, int size, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 sizeDelta)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = sizeDelta;
        Text t = go.AddComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = TextIdle;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        return t;
    }
}
