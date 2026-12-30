using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// Runtime radial Wheel Chat. Saves/restores OS cursor state on open/close, disable, and
/// PlayMode exit. While open, WeaponSystem/IronStormCamera are gated through IsOpen.
///
/// Phase 4 — TRUE RADIAL SECTORS (replaces the Phase 3 rectangular plates).
///   * Inner ring : 4 legacy commands, 90 degree sectors centred on N/E/S/W.
///   * Outer ring : 5 command sectors, 72 degree sectors centred on 0/72/144/216/288.
///   * ALL latch  : separate rectangular latch plate above the wheel (a latch, not a command,
///                  so it cannot be a 6th sector — 5 x 72 already closes the circle).
/// Every sector is drawn as a real annulus wedge (procedural texture, alpha anti-aliased) and the
/// hover resolver is an EXACT angle + radius test over the same spans that are drawn, so what the
/// pointer picks is what the eye sees. No rectangle is used for command hit-testing any more.
///
/// Visual direction (ui-ux-pro-max -> style domain "hud-sci-fi-fui", palette authored by hand for
/// the grimdark 40K brief): dark translucent backdrop, thin iron/bronze sector frames, muted brass
/// hover, uppercase monospace-style labels, decorative corner brackets, two clearly separated rings.
///
/// Resolution safety: every radius/size is derived from the live viewport through ONE scale factor
/// k authored at 1280x720, so the whole wheel always fits the Game view.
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
    private Text hubGlyph;
    private Text selectedText;
    private Text ringLegendInner;
    private Text ringLegendOuter;
    private Text allLatchText;
    private RectTransform allLatchRect;
    private Image allLatchImage;
    private Image allLatchBorder;
    private Text scatterLatchText;
    private RectTransform scatterLatchRect;
    private Image scatterLatchImage;
    private Image scatterLatchBorder;
    private bool scatterLatchHovered;
    private Image[] segmentFills;
    private Image[] segmentBorders;
    private Text[] segmentTexts;
    private RectTransform[] segmentRects;
    private SquadCommand[] segmentCommands;
    private SquadCommand hoveredCommand = SquadCommand.Follow;
    private bool hasHovered;
    private bool allLatchHovered;
    private int hoveredSectorIndex = -1;

    // ---- Resolution-safe layout, recomputed from the live viewport (pixels) ----
    // Authored at a 1280x720 Game view, then multiplied by the single factor k.
    private const float DesignInnerBandInner = 66f;
    private const float DesignInnerBandOuter = 152f;
    private const float DesignOuterBandInner = 160f;
    private const float DesignOuterBandOuter = 250f;
    private const float DesignInnerLabelRadius = 100f;
    private const float DesignOuterLabelRadius = 220f;
    private const float DesignInnerLabelW = 88f;
    private const float DesignInnerLabelH = 30f;
    private const float DesignOuterLabelW = 132f;
    private const float DesignOuterLabelH = 30f;
    private const float DesignLatchH = 38f;
    private const float DesignLatchW = 190f;
    private const float DesignCounterW = 200f;
    private const float DesignCounterH = 26f;
    private const float DesignLegendW = 160f;
    private const float DesignLegendH = 20f;
    private const float DesignHub = 40f;
    private const float DesignGap = 10f;
    private const float DesignMargin = 10f;
    private const float DesignBracketPad = 12f;
    // The wedge texture is authored with a 3% margin so the outer arc keeps its anti-aliasing.
    private const float TextureMargin = 1.03f;

    private float layoutScale = 1f;
    private float innerBandInner = DesignInnerBandInner;
    private float innerBandOuter = DesignInnerBandOuter;
    private float outerBandInner = DesignOuterBandInner;
    private float outerBandOuter = DesignOuterBandOuter;
    private float innerRingRadius = DesignInnerLabelRadius;
    private float outerRingRadius = DesignOuterLabelRadius;
    private float ringSplitRadius = 156f;
    private float innerLabelW = DesignInnerLabelW;
    private float innerLabelH = DesignInnerLabelH;
    private float outerLabelW = DesignOuterLabelW;
    private float outerLabelH = DesignOuterLabelH;
    private float layoutGap = DesignGap;
    private float layoutMargin = DesignMargin;
    private float layoutBracketPad = DesignBracketPad;
    private float layoutLatchH = DesignLatchH;
    private float layoutLatchW = DesignLatchW;
    private float layoutCounterH = DesignCounterH;
    private float layoutCounterW = DesignCounterW;
    private float layoutLegendW = DesignLegendW;
    private float layoutLegendH = DesignLegendH;
    private float layoutBracketHalf = 300f;
    private float latchY = 300f;
    private float counterY = -160f;
    private float hubSize = DesignHub;
    private int laidOutWidth;
    private int laidOutHeight;
    private int lastLayoutOverlapCount;
    private int lastLayoutOutsideCount;
    private int lastSectorOverlapCount;
    private readonly Vector3[] cornerBuffer = new Vector3[4];
    private readonly Rect[] plateRects = new Rect[24];
    private int plateCount;

    public float OuterRingRadius => outerRingRadius;
    public float InnerRingRadius => innerRingRadius;
    public float OuterSlotWidth => outerLabelW;
    public float OuterSlotHeight => outerLabelH;
    public float InnerSlotWidth => innerLabelW;
    public float InnerSlotHeight => innerLabelH;
    public float RingSplitRadius => ringSplitRadius;
    public float LatchY => latchY;
    public float CounterY => counterY;
    public float BracketHalf => layoutBracketHalf;
    public float LayoutScale => layoutScale;
    public float InnerBandInner => innerBandInner;
    public float InnerBandOuter => innerBandOuter;
    public float OuterBandInner => outerBandInner;
    public float OuterBandOuter => outerBandOuter;
    /// <summary>Plate-vs-plate AABB overlaps measured on the REAL rects after the last ApplyLayout.</summary>
    public int LastLayoutOverlapCount => lastLayoutOverlapCount;
    /// <summary>Plate corners that fall outside the live viewport after the last ApplyLayout.</summary>
    public int LastLayoutOutsideCount => lastLayoutOutsideCount;
    /// <summary>Sector-vs-sector angular/radial overlaps (must be 0: the spans tile the circle).</summary>
    public int LastSectorOverlapCount => lastSectorOverlapCount;
    /// <summary>Minimum allowed gap between two adjacent plates, in screen pixels.</summary>
    public const float MinSlotGap = 8f;
    /// <summary>Angular gutter baked into the drawn wedges so neighbouring arcs read as separate.</summary>
    public const float SectorGutterDegrees = 1.0f;

    /// <summary>One measured wheel plate: its label and its real screen-space AABB.</summary>
    public struct WheelPlate
    {
        public string name;
        public Rect rect;
    }

    /// <summary>One drawn command sector: exact angular span and radial band, in screen pixels.</summary>
    public struct WheelSector
    {
        public string name;
        public SquadCommand command;
        public float startAngle;
        public float endAngle;
        public float innerRadius;
        public float outerRadius;
    }

    /// <summary>
    /// The plates the wheel actually draws, measured from the live RectTransforms (world corners,
    /// screen pixels). Nested decorations (the full-screen backdrop, the corner bracket bars) are
    /// intentionally excluded: they are supposed to overlap.
    /// </summary>
    public WheelPlate[] GetPlates()
    {
        WheelPlate[] tmp = new WheelPlate[(segmentRects != null ? segmentRects.Length : 0) + 6];
        int k = 0;
        if (segmentRects != null)
        {
            for (int i = 0; i < segmentRects.Length; i++)
            {
                if (segmentRects[i] == null) continue;
                tmp[k].name = "Segment_" + i + "_" + segmentCommands[i];
                tmp[k].rect = MeasureRect(segmentRects[i]);
                k++;
            }
        }
        tmp[k++] = MakePlate("AllLatch", allLatchRect);
        tmp[k++] = MakePlate("ScatterLatch", scatterLatchRect);
        tmp[k++] = MakePlate("SelectedCount", selectedText != null ? selectedText.rectTransform : null);
        tmp[k++] = MakePlate("RingLegendInner", ringLegendInner != null ? ringLegendInner.rectTransform : null);
        tmp[k++] = MakePlate("RingLegendOuter", ringLegendOuter != null ? ringLegendOuter.rectTransform : null);
        tmp[k++] = MakePlate("CenterHub", hubRect);
        WheelPlate[] result = new WheelPlate[k];
        System.Array.Copy(tmp, result, k);
        return result;
    }

    /// <summary>Exact geometry of every command sector (the same spans the hover resolver uses).</summary>
    public WheelSector[] GetSectors()
    {
        if (segmentCommands == null) return new WheelSector[0];
        WheelSector[] result = new WheelSector[segmentCommands.Length];
        for (int i = 0; i < segmentCommands.Length; i++)
        {
            bool outer = i >= InnerSectorCount;
            float center = SectorCenterFor(i);
            float span = SectorSpanFor(i);
            result[i].name = "Sector_" + i + "_" + segmentCommands[i];
            result[i].command = segmentCommands[i];
            result[i].startAngle = NormalizeAngle(center - span * 0.5f);
            result[i].endAngle = NormalizeAngle(center + span * 0.5f);
            result[i].innerRadius = outer ? outerBandInner : innerBandInner;
            result[i].outerRadius = outer ? outerBandOuter : innerBandOuter;
        }
        return result;
    }

    private static WheelPlate MakePlate(string name, RectTransform rt)
    {
        WheelPlate p;
        p.name = name;
        p.rect = rt != null ? MeasureRect(rt) : new Rect(0f, 0f, 0f, 0f);
        return p;
    }

    private static Rect MeasureRect(RectTransform rt)
    {
        if (rt == null) return new Rect(0f, 0f, 0f, 0f);
        Vector3[] c = new Vector3[4];
        rt.GetWorldCorners(c);
        float xMin = c[0].x, xMax = c[0].x, yMin = c[0].y, yMax = c[0].y;
        for (int i = 1; i < 4; i++)
        {
            if (c[i].x < xMin) xMin = c[i].x;
            if (c[i].x > xMax) xMax = c[i].x;
            if (c[i].y < yMin) yMin = c[i].y;
            if (c[i].y > yMax) yMax = c[i].y;
        }
        return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
    }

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

    // Outer ring sector centres in degrees: 6 sectors of 60 deg (Phase 5 added "Gọi giúp đỡ").
    private static readonly float[] OuterRingSlotAngles = { 0f, 60f, 120f, 180f, 240f, 300f };
    // Inner ring (legacy 4) sector centres: N, E, S, W.
    private static readonly float[] InnerRingSlotAngles = { 90f, 0f, 270f, 180f };
    private const int InnerSectorCount = 4;
    private const float InnerSectorSpan = 90f;
    private const float OuterSectorSpan = 60f;
    private static readonly SquadCommand[] OuterRingCommands =
    {
        SquadCommand.Rally,
        SquadCommand.FormationAttack,
        SquadCommand.DefenseSquare,
        SquadCommand.DefenseFrontline,
        SquadCommand.MoveToArea,
        SquadCommand.RescuePlayer
    };

    /// <summary>Sector angular span for a flat sector index (inner ring first, outer ring after).</summary>
    private static float SectorSpanFor(int index)
    {
        return index < InnerSectorCount ? InnerSectorSpan : OuterSectorSpan;
    }

    /// <summary>Sector centre angle for a flat sector index.</summary>
    private static float SectorCenterFor(int index)
    {
        return index < InnerSectorCount ? InnerRingSlotAngles[index] : OuterRingSlotAngles[index - InnerSectorCount];
    }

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
        scatterLatchHovered = false;
        hoveredSectorIndex = -1;
        if (canvas != null) canvas.gameObject.SetActive(true);
        // Rect geometry (world corners) is only trustworthy once the canvas is live and the
        // hierarchy has been laid out, so re-run the pass and re-measure the plates here.
        Canvas.ForceUpdateCanvases();
        ApplyLayout();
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

        // ALL and PHÂN TÁN are latches: a left click toggles them and keeps the wheel open so a
        // command can still be confirmed afterwards.
        if (allLatchHovered && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            SquadManager.ToggleAllLatch();
        }
        if (scatterLatchHovered && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            SquadManager.ToggleScatterCombat();
        }

        RefreshHighlight();
    }

    // ---------------------------------------------------------------------
    // EXACT angle + radius hover resolution (Phase 4)
    // ---------------------------------------------------------------------

    /// <summary>
    /// Resolves the sector under a screen point with an exact polar test: the point's angle must
    /// fall inside the sector's own angular span and its radius inside the sector's own radial
    /// band. No rectangle is involved, so the pick matches the drawn annulus wedge exactly.
    /// Returns true and the command when a sector is hit; false for the hub dead zone, the gap
    /// between the two rings, and anything beyond the outer radius.
    /// </summary>
    public bool ResolveCommandAt(Vector2 screenPos, out SquadCommand command, out int sectorIndex)
    {
        command = SquadCommand.Follow;
        sectorIndex = -1;
        if (segmentCommands == null) return false;

        Vector2 center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        Vector2 delta = screenPos - center;
        float radius = delta.magnitude;
        float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
        if (angle < 0f) angle += 360f;

        bool inInner = radius >= innerBandInner && radius <= innerBandOuter;
        bool inOuter = radius >= outerBandInner && radius <= outerBandOuter;
        if (!inInner && !inOuter) return false;

        int first = inInner ? 0 : InnerSectorCount;
        int last = inInner ? InnerSectorCount : segmentCommands.Length;
        for (int i = first; i < last; i++)
        {
            float span = SectorSpanFor(i);
            float centerAngle = SectorCenterFor(i);
            float off = Mathf.DeltaAngle(centerAngle, angle);
            if (Mathf.Abs(off) <= span * 0.5f)
            {
                command = segmentCommands[i];
                sectorIndex = i;
                return true;
            }
        }
        return false;
    }

    private void UpdateHoverFromMouse()
    {
        if (Mouse.current == null || Screen.width <= 0 || Screen.height <= 0) return;

        Vector2 mousePos = Mouse.current.position.ReadValue();

        // ALL and PHÂN TÁN toggles are latch plates, not command sectors: rectangular hit-test by
        // design (the radial resolver never resolves a rectangle).
        bool overAll = allLatchRect != null &&
                       RectTransformUtility.RectangleContainsScreenPoint(allLatchRect, mousePos, null);
        bool overScatter = scatterLatchRect != null &&
                           RectTransformUtility.RectangleContainsScreenPoint(scatterLatchRect, mousePos, null);
        allLatchHovered = overAll;
        scatterLatchHovered = overScatter;
        if (overAll || overScatter)
        {
            hasHovered = false;
            hoveredSectorIndex = -1;
            return;
        }

        SquadCommand hit;
        int idx;
        if (ResolveCommandAt(mousePos, out hit, out idx))
        {
            hasHovered = true;
            hoveredCommand = hit;
            hoveredSectorIndex = idx;
        }
        else
        {
            hasHovered = false;
            hoveredSectorIndex = -1;
        }
    }

    private void RefreshHighlight()
    {
        if (selectedText != null)
        {
            int count = SquadManager.Instance != null ? SquadManager.Instance.SelectedCount : 0;
            selectedText.text = "ĐÃ CHỌN " + count + " / " + SquadManager.TeammateCount;
        }

        bool allOn = SquadManager.AllLatch;
        if (allLatchText != null)
        {
            allLatchText.text = "CẢ ĐỘI: " + (allOn ? "BẬT" : "TẮT");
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

        bool scatterOn = SquadManager.ScatterCombat;
        if (scatterLatchText != null)
        {
            scatterLatchText.text = "PHÂN TÁN: " + (scatterOn ? "BẬT" : "TẮT");
            scatterLatchText.color = scatterOn ? AllOnText : (scatterLatchHovered ? TextHover : TextIdle);
        }
        if (scatterLatchImage != null)
        {
            scatterLatchImage.color = scatterOn ? AllOnFill : (scatterLatchHovered ? FillHover : AllOffFill);
        }
        if (scatterLatchBorder != null)
        {
            scatterLatchBorder.color = scatterOn ? AllOnBorder : (scatterLatchHovered ? BorderHover : BorderIdle);
        }

        if (segmentFills == null) return;
        for (int i = 0; i < segmentFills.Length; i++)
        {
            bool active = hasHovered && hoveredSectorIndex == i;
            bool outer = i >= InnerSectorCount;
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

    private static float NormalizeAngle(float a)
    {
        a %= 360f;
        if (a < 0f) a += 360f;
        return a;
    }

    /// <summary>
    /// Derives every radius from the live viewport through ONE scale factor k so the whole wheel
    /// (both rings, the ALL latch, the selection counter, the legends and the brackets) always
    /// fits inside the Game view. Authored at 1280x720; k is capped at 1 so the authored geometry
    /// is exact at 720p and only ever shrinks on smaller views.
    /// </summary>
    private void RecomputeLayout()
    {
        int w = Mathf.Max(1, Screen.width);
        int h = Mathf.Max(1, Screen.height);
        float halfW = w * 0.5f;
        float halfH = h * 0.5f;

        float ringTop = DesignOuterBandOuter;
        float needV = Mathf.Max(ringTop + DesignGap + DesignLatchH,
                                ringTop + DesignGap + DesignCounterH);
        float needH = DesignOuterBandOuter + DesignOuterLabelW * 0.5f;
        // Legends flank the selection counter on its own row.
        needH = Mathf.Max(needH, DesignCounterW * 0.5f + DesignGap + DesignLegendW);
        // Phase 5: two latch plates sit side by side above the wheel (CẢ ĐỘI + PHÂN TÁN).
        needH = Mathf.Max(needH, DesignLatchW + DesignGap * 0.5f);

        float availV = Mathf.Max(40f, halfH - DesignMargin - DesignBracketPad);
        float availH = Mathf.Max(40f, halfW - DesignMargin - DesignBracketPad);
        layoutScale = Mathf.Clamp(Mathf.Min(availV / needV, availH / needH), 0.30f, 1.0f);
        float k = layoutScale;

        innerBandInner = DesignInnerBandInner * k;
        innerBandOuter = DesignInnerBandOuter * k;
        outerBandInner = DesignOuterBandInner * k;
        outerBandOuter = DesignOuterBandOuter * k;
        innerRingRadius = DesignInnerLabelRadius * k;
        outerRingRadius = DesignOuterLabelRadius * k;
        innerLabelW = DesignInnerLabelW * k;
        innerLabelH = DesignInnerLabelH * k;
        outerLabelW = DesignOuterLabelW * k;
        outerLabelH = DesignOuterLabelH * k;
        layoutGap = DesignGap * k;
        layoutMargin = DesignMargin;
        layoutBracketPad = DesignBracketPad;
        layoutLatchH = DesignLatchH * k;
        layoutLatchW = DesignLatchW * k;
        layoutCounterH = DesignCounterH * k;
        layoutCounterW = DesignCounterW * k;
        layoutLegendW = DesignLegendW * k;
        layoutLegendH = DesignLegendH * k;
        hubSize = Mathf.Max(10f, DesignHub * k);
        // Exact midpoint of the dead band between the two rings.
        ringSplitRadius = (innerBandOuter + outerBandInner) * 0.5f;
        laidOutWidth = w;
        laidOutHeight = h;
    }

    private void ApplyLayout()
    {
        RecomputeLayout();
        if (canvas == null) return;

        float k = layoutScale;
        float outerTexHalf = DesignOuterBandOuter * TextureMargin * k;
        float innerTexHalf = DesignInnerBandOuter * TextureMargin * k;

        if (segmentRects != null)
        {
            for (int i = 0; i < segmentRects.Length; i++)
            {
                if (segmentRects[i] == null) continue;
                bool outer = i >= InnerSectorCount;
                float deg = SectorCenterFor(i);
                float span = SectorSpanFor(i);
                float rad = deg * Mathf.Deg2Rad;
                float labelRadius = outer ? outerRingRadius : innerRingRadius;
                float w = outer ? outerLabelW : innerLabelW;
                float h = outer ? outerLabelH : innerLabelH;

                // Label plate sits on the wedge centroid ray.
                segmentRects[i].anchoredPosition = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * labelRadius;
                segmentRects[i].sizeDelta = new Vector2(w, h);

                // The arc image is a full band square centred on the wheel, rotated so its baked
                // wedge lands on this slot's angle. Its local rotation IS the sector angle.
                Image fill = segmentFills[i];
                Image border = segmentBorders[i];
                if (fill != null)
                {
                    RectTransform frt = fill.rectTransform;
                    frt.anchoredPosition = Vector2.zero;
                    frt.sizeDelta = new Vector2(2f * (outer ? outerTexHalf : innerTexHalf),
                                                 2f * (outer ? outerTexHalf : innerTexHalf));
                    frt.localRotation = Quaternion.Euler(0f, 0f, deg - span * 0.5f);
                }
                if (border != null)
                {
                    RectTransform brt = border.rectTransform;
                    brt.anchoredPosition = Vector2.zero;
                    brt.sizeDelta = new Vector2(2f * (outer ? outerTexHalf : innerTexHalf),
                                                2f * (outer ? outerTexHalf : innerTexHalf));
                    brt.localRotation = Quaternion.Euler(0f, 0f, deg - span * 0.5f);
                }

                if (segmentTexts != null && segmentTexts[i] != null)
                {
                    Text t = segmentTexts[i];
                    int maxSize = outer
                        ? Mathf.Clamp(Mathf.RoundToInt(h * 0.44f), 10, 18)
                        : Mathf.Clamp(Mathf.RoundToInt(h * 0.48f), 10, 20);
                    // Never let a label outgrow its plate: step the font down against the REAL
                    // measured text width instead of trusting a fixed size.
                    FitTextToWidth(t, w - 8f, maxSize, 8);
                }
            }
        }

        latchY = outerBandOuter + layoutGap + layoutLatchH * 0.5f;
        float latchGapHalf = layoutLatchW * 0.5f + layoutGap * 0.5f;
        if (allLatchRect != null)
        {
            allLatchRect.anchoredPosition = new Vector2(-latchGapHalf, latchY);
            allLatchRect.sizeDelta = new Vector2(layoutLatchW, layoutLatchH);
        }
        if (allLatchText != null)
        {
            FitTextToWidth(allLatchText, layoutLatchW - 12f,
                Mathf.Clamp(Mathf.RoundToInt(layoutLatchH * 0.42f), 11, 19), 9);
        }
        if (scatterLatchRect != null)
        {
            scatterLatchRect.anchoredPosition = new Vector2(latchGapHalf, latchY);
            scatterLatchRect.sizeDelta = new Vector2(layoutLatchW, layoutLatchH);
        }
        if (scatterLatchText != null)
        {
            FitTextToWidth(scatterLatchText, layoutLatchW - 12f,
                Mathf.Clamp(Mathf.RoundToInt(layoutLatchH * 0.42f), 11, 19), 9);
        }

        counterY = -(outerBandOuter + layoutGap + layoutCounterH * 0.5f);
        if (selectedText != null)
        {
            selectedText.rectTransform.anchoredPosition = new Vector2(0f, counterY);
            selectedText.rectTransform.sizeDelta = new Vector2(layoutCounterW, layoutCounterH);
            FitTextToWidth(selectedText, layoutCounterW - 12f,
                Mathf.Clamp(Mathf.RoundToInt(layoutCounterH * 0.62f), 11, 18), 9);
        }

        float legendX = layoutCounterW * 0.5f + layoutGap + layoutLegendW * 0.5f;
        if (ringLegendInner != null)
        {
            ringLegendInner.rectTransform.anchoredPosition = new Vector2(-legendX, counterY);
            ringLegendInner.rectTransform.sizeDelta = new Vector2(layoutLegendW, layoutLegendH);
            FitTextToWidth(ringLegendInner, layoutLegendW - 8f,
                Mathf.Clamp(Mathf.RoundToInt(layoutLegendH * 0.68f), 9, 15), 8);
        }
        if (ringLegendOuter != null)
        {
            ringLegendOuter.rectTransform.anchoredPosition = new Vector2(legendX, counterY);
            ringLegendOuter.rectTransform.sizeDelta = new Vector2(layoutLegendW, layoutLegendH);
            FitTextToWidth(ringLegendOuter, layoutLegendW - 8f,
                Mathf.Clamp(Mathf.RoundToInt(layoutLegendH * 0.68f), 9, 15), 8);
        }

        float halfW = Mathf.Max(1, Screen.width) * 0.5f;
        float halfH = Mathf.Max(1, Screen.height) * 0.5f;
        float neededHalf = Mathf.Max(latchY + layoutLatchH * 0.5f,
                                     -(counterY - layoutCounterH * 0.5f),
                                     outerBandOuter);
        layoutBracketHalf = Mathf.Min(neededHalf + layoutBracketPad,
                                      Mathf.Min(halfW, halfH) - layoutMargin);
        if (bracketRoot != null)
        {
            float arm = Mathf.Clamp(layoutBracketHalf * 0.08f, 12f, 26f);
            int n = bracketRoot.childCount;
            for (int i = 0; i < n; i++)
            {
                RectTransform rt = bracketRoot.GetChild(i) as RectTransform;
                if (rt == null) continue;
                float sx = (rt.anchoredPosition.x >= 0f) ? 1f : -1f;
                float sy = (rt.anchoredPosition.y >= 0f) ? 1f : -1f;
                bool horizontal = rt.sizeDelta.x >= rt.sizeDelta.y;
                if (horizontal)
                {
                    rt.sizeDelta = new Vector2(arm, 2f);
                    rt.anchoredPosition = new Vector2(sx * (layoutBracketHalf - arm * 0.5f), sy * layoutBracketHalf);
                }
                else
                {
                    rt.sizeDelta = new Vector2(2f, arm);
                    rt.anchoredPosition = new Vector2(sx * layoutBracketHalf, sy * (layoutBracketHalf - arm * 0.5f));
                }
            }
        }

        if (hubRect != null) hubRect.sizeDelta = new Vector2(hubSize, hubSize);
        if (hubGlyph != null)
        {
            hubGlyph.rectTransform.sizeDelta = new Vector2(hubSize, hubSize);
            FitTextToWidth(hubGlyph, hubSize - 4f,
                Mathf.Clamp(Mathf.RoundToInt(hubSize * 0.55f), 9, 20), 8);
        }

        MeasureLayout(Mathf.RoundToInt(halfW * 2f), Mathf.RoundToInt(halfH * 2f));
    }

    /// <summary>
    /// Shrinks the font until the measured label width fits inside the plate. Text.preferredWidth
    /// uses the real font metrics, so this is the honest "never clip a label inside a fixed box"
    /// guard required by the UI guidelines.
    /// </summary>
    private static void FitTextToWidth(Text t, float maxWidth, int startSize, int minSize)
    {
        if (t == null) return;
        int size = Mathf.Max(minSize, startSize);
        t.fontSize = size;
        // preferredWidth is only valid once the font/size are applied.
        while (size > minSize && t.preferredWidth > maxWidth)
        {
            size--;
            t.fontSize = size;
        }
    }

    /// <summary>Measures every wheel plate on its REAL rect and records overlaps / off-screen corners.</summary>
    private void MeasureLayout(int w, int h)
    {
        plateCount = 0;
        AddPlate(allLatchRect);
        AddPlate(scatterLatchRect);
        AddPlate(selectedText != null ? selectedText.rectTransform : null);
        AddPlate(ringLegendInner != null ? ringLegendInner.rectTransform : null);
        AddPlate(ringLegendOuter != null ? ringLegendOuter.rectTransform : null);
        AddPlate(hubRect);
        if (segmentRects != null)
        {
            for (int i = 0; i < segmentRects.Length; i++) AddPlate(segmentRects[i]);
        }

        lastLayoutOverlapCount = 0;
        lastLayoutOutsideCount = 0;
        for (int i = 0; i < plateCount; i++)
        {
            Rect a = plateRects[i];
            if (a.xMin < 0f || a.yMin < 0f || a.xMax > w || a.yMax > h) lastLayoutOutsideCount++;
            for (int j = i + 1; j < plateCount; j++)
            {
                Rect b = plateRects[j];
                if (a.xMin < b.xMax && b.xMin < a.xMax && a.yMin < b.yMax && b.yMin < a.yMax)
                {
                    lastLayoutOverlapCount++;
                }
            }
        }

        // Sector-vs-sector: the drawn spans must tile the circle with no angular overlap, and the
        // two rings must not share any radius.
        lastSectorOverlapCount = 0;
        if (segmentCommands != null)
        {
            for (int i = 0; i < segmentCommands.Length; i++)
            {
                bool outerI = i >= InnerSectorCount;
                float spanI = SectorSpanFor(i);
                float centerI = SectorCenterFor(i);
                float loI = outerI ? outerBandInner : innerBandInner;
                float hiI = outerI ? outerBandOuter : innerBandOuter;
                for (int j = i + 1; j < segmentCommands.Length; j++)
                {
                    bool outerJ = j >= InnerSectorCount;
                    float spanJ = SectorSpanFor(j);
                    float centerJ = SectorCenterFor(j);
                    float loJ = outerJ ? outerBandInner : innerBandInner;
                    float hiJ = outerJ ? outerBandOuter : innerBandOuter;
                    bool radialOverlap = loI < hiJ && loJ < hiI;
                    if (!radialOverlap) continue;
                    float off = Mathf.Abs(Mathf.DeltaAngle(centerI, centerJ));
                    if (off < (spanI + spanJ) * 0.5f - 0.001f) lastSectorOverlapCount++;
                }
            }
        }
    }

    private void AddPlate(RectTransform rt)
    {
        if (rt == null || plateCount >= plateRects.Length) return;
        rt.GetWorldCorners(cornerBuffer);
        float xMin = cornerBuffer[0].x;
        float xMax = cornerBuffer[0].x;
        float yMin = cornerBuffer[0].y;
        float yMax = cornerBuffer[0].y;
        for (int i = 1; i < 4; i++)
        {
            if (cornerBuffer[i].x < xMin) xMin = cornerBuffer[i].x;
            if (cornerBuffer[i].x > xMax) xMax = cornerBuffer[i].x;
            if (cornerBuffer[i].y < yMin) yMin = cornerBuffer[i].y;
            if (cornerBuffer[i].y > yMax) yMax = cornerBuffer[i].y;
        }
        plateRects[plateCount++] = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
    }

    // ---------------------------------------------------------------------
    // Procedural annulus-wedge sprites (true sector arcs, no sprite assets)
    // ---------------------------------------------------------------------

    private Sprite innerFillSprite;
    private Sprite innerBorderSprite;
    private Sprite outerFillSprite;
    private Sprite outerBorderSprite;
    private Texture2D innerFillTex;
    private Texture2D innerBorderTex;
    private Texture2D outerFillTex;
    private Texture2D outerBorderTex;

    /// <summary>
    /// Builds the fill + border sprites for one annulus wedge of <paramref name="spanDeg"/>
    /// degrees starting at 0 degrees (+X) and sweeping counter-clockwise. Alpha is anti-aliased
    /// over roughly one texel, so the arc edges stay clean at any Game view size.
    /// </summary>
    private static void BuildWedgeSprites(float spanDeg, float innerNorm, float outerNorm,
                                          int size, float borderWidth,
                                          out Sprite fillSprite, out Sprite borderSprite,
                                          out Texture2D fillTex, out Texture2D borderTex)
    {
        fillTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        borderTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        fillTex.wrapMode = TextureWrapMode.Clamp;
        borderTex.wrapMode = TextureWrapMode.Clamp;
        fillTex.filterMode = FilterMode.Bilinear;
        borderTex.filterMode = FilterMode.Bilinear;

        Color32[] fillPx = new Color32[size * size];
        Color32[] borderPx = new Color32[size * size];
        float half = size * 0.5f;
        const float aa = 1.1f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - half;
                float dy = y + 0.5f - half;
                float rNorm = Mathf.Sqrt(dx * dx + dy * dy) / half;
                float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                if (ang < 0f) ang += 360f;

                // Signed distances to the four wedge boundaries, all in texture pixels
                // (positive = inside the shape).
                float rPx = rNorm * half;
                float dInner = rPx - innerNorm * half;
                float dOuter = outerNorm * half - rPx;
                float arcPxPerDeg = Mathf.Max(0.0001f, Mathf.Deg2Rad * Mathf.Max(rPx, 0.5f));
                // Angular signed distance: positive inside [0, spanDeg], negative outside,
                // measured along the circle so the AA width stays constant in texels.
                float rel = ang;
                float angDist;
                if (rel <= spanDeg)
                {
                    angDist = Mathf.Min(rel, spanDeg - rel);
                }
                else
                {
                    angDist = -Mathf.Min(rel - spanDeg, 360f - rel);
                }
                float dArc = angDist * arcPxPerDeg;

                float inside = Mathf.Min(Mathf.Min(dInner, dOuter), dArc);

                float fillAlpha = Mathf.Clamp01((inside - borderWidth + aa) / (2f * aa));
                float borderAlpha = Mathf.Clamp01((inside + aa) / (2f * aa)) *
                                    (1f - Mathf.Clamp01((inside - borderWidth + aa) / (2f * aa)));

                byte fa = (byte)Mathf.RoundToInt(fillAlpha * 255f);
                byte ba = (byte)Mathf.RoundToInt(borderAlpha * 255f);
                int idx = y * size + x;
                fillPx[idx] = new Color32(255, 255, 255, fa);
                borderPx[idx] = new Color32(255, 255, 255, ba);
            }
        }

        fillTex.SetPixels32(fillPx);
        fillTex.Apply(false, false);
        borderTex.SetPixels32(borderPx);
        borderTex.Apply(false, false);

        fillSprite = Sprite.Create(fillTex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                                   SpriteMeshType.FullRect);
        borderSprite = Sprite.Create(borderTex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                                     SpriteMeshType.FullRect);
    }

    private void EnsureSectorSprites()
    {
        if (outerFillSprite != null) return;

        const int size = 384;
        const float borderPx = 2.6f;

        // Outer band: 60 degree wedge (6 sectors), normalised against a texture half-size of 1.03 x outerR.
        float outerInnerNorm = DesignOuterBandInner / (DesignOuterBandOuter * TextureMargin);
        float outerOuterNorm = 1f / TextureMargin;
        BuildWedgeSprites(OuterSectorSpan, outerInnerNorm, outerOuterNorm, size, borderPx,
                          out outerFillSprite, out outerBorderSprite, out outerFillTex, out outerBorderTex);

        // Inner band: 90 degree wedge (4 sectors), normalised against a texture half-size of 1.03 x innerR.
        float innerInnerNorm = DesignInnerBandInner / (DesignInnerBandOuter * TextureMargin);
        float innerOuterNorm = 1f / TextureMargin;
        BuildWedgeSprites(InnerSectorSpan, innerInnerNorm, innerOuterNorm, size, borderPx,
                          out innerFillSprite, out innerBorderSprite, out innerFillTex, out innerBorderTex);
    }

    private void EnsureUI()
    {
        if (canvas != null) return;

        EnsureSectorSprites();

        GameObject canvasGo = new GameObject("SquadWheelChatCanvas");
        canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        // ConstantPixelSize + scaleFactor 1 keeps 1 canvas unit == 1 screen pixel, so the
        // polar hover math and the rendered arcs share one coordinate space.
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = 1f;
        canvasGo.AddComponent<GraphicRaycaster>();

        Font font = Resources.Load<Font>("Fonts/LiberationSans");
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font != null)
        {
            // Phase 5: dynamic font must be able to grow to every diacritic glyph we render.
            font.RequestCharactersInTexture(
                "ẠẢÃÀÁÂẦẤẬẨẪĂẰẮẶẲẴÈÉẸẺẼÊỀẾỆỂỄÌÍỊỈĨÒÓỌỎÕÔỒỐỘỔỖƠỜỚỢỞỠÙÚỤỦŨƯỪỨỰỬỮỲÝỴỶỸĐ"
                + "ạảãàáâầấậẩẫăằắặẳẵèéẹẻẽêềếệểễìíịỉĩòóọỏõôồốộổỗơờớợởỡùúụủũưừứựửữỳýỵỷỹđ",
                16, FontStyle.Normal);
        }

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

        // 3) Command sectors: annulus wedges, drawn BEFORE the labels so labels sit on top.
        segmentCommands = new[]
        {
            // Inner ring (legacy 4 — order and positions unchanged so muscle memory holds).
            SquadCommand.Follow, SquadCommand.Attack, SquadCommand.HoldPosition, SquadCommand.GiveWeapon,
            // Outer ring (Phase 3 — 5 orders, Phase 5 appended "Gọi giúp đỡ" as the 6th @60 deg).
            SquadCommand.Rally, SquadCommand.FormationAttack, SquadCommand.DefenseSquare,
            SquadCommand.DefenseFrontline, SquadCommand.MoveToArea, SquadCommand.RescuePlayer
        };
        string[] labels =
        {
            "THEO SAU", "TẤN CÔNG", "GIỮ VỊ TRÍ", "ĐƯA VŨ KHÍ",
            "TẬP HỢP", "ĐỘI HÌNH TIẾN CÔNG", "THỦ VUÔNG", "TUYẾN ĐẦU", "DI CHUYỂN",
            "GỌI GIÚP ĐỠ"
        };

        segmentFills = new Image[segmentCommands.Length];
        segmentBorders = new Image[segmentCommands.Length];
        segmentTexts = new Text[segmentCommands.Length];
        segmentRects = new RectTransform[segmentCommands.Length];

        for (int i = 0; i < segmentCommands.Length; i++)
        {
            bool outer = i >= InnerSectorCount;

            // Border wedge (behind) and fill wedge (in front) share one rect: the full band square.
            GameObject borderGo = new GameObject("Sector_" + segmentCommands[i] + "_Border");
            borderGo.transform.SetParent(canvasGo.transform, false);
            RectTransform borderRt = borderGo.AddComponent<RectTransform>();
            borderRt.anchorMin = new Vector2(0.5f, 0.5f);
            borderRt.anchorMax = new Vector2(0.5f, 0.5f);
            borderRt.pivot = new Vector2(0.5f, 0.5f);
            borderRt.anchoredPosition = Vector2.zero;
            borderRt.sizeDelta = new Vector2(512f, 512f);
            Image border = borderGo.AddComponent<Image>();
            border.sprite = outer ? outerBorderSprite : innerBorderSprite;
            border.color = outer ? BorderOuterIdle : BorderIdle;
            border.raycastTarget = false;
            segmentBorders[i] = border;

            GameObject fillGo = new GameObject("Sector_" + segmentCommands[i] + "_Fill");
            fillGo.transform.SetParent(canvasGo.transform, false);
            RectTransform fillRt = fillGo.AddComponent<RectTransform>();
            fillRt.anchorMin = new Vector2(0.5f, 0.5f);
            fillRt.anchorMax = new Vector2(0.5f, 0.5f);
            fillRt.pivot = new Vector2(0.5f, 0.5f);
            fillRt.anchoredPosition = Vector2.zero;
            fillRt.sizeDelta = new Vector2(512f, 512f);
            Image fill = fillGo.AddComponent<Image>();
            fill.sprite = outer ? outerFillSprite : innerFillSprite;
            fill.color = outer ? PanelOuter : PanelInner;
            fill.raycastTarget = false;
            segmentFills[i] = fill;

            // Label plate on the wedge centroid.
            GameObject labGo = new GameObject("Label_" + segmentCommands[i]);
            labGo.transform.SetParent(canvasGo.transform, false);
            RectTransform rt = labGo.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = outer ? new Vector2(DesignOuterLabelW, DesignOuterLabelH)
                                 : new Vector2(DesignInnerLabelW, DesignInnerLabelH);
            segmentRects[i] = rt;

            Text txt = CreateText(labGo.transform, "Label", font, outer ? 13 : 14,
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

        // 4) Center hub: marks the dead zone at the wheel's centre.
        GameObject hubGo = new GameObject("CenterHub");
        hubGo.transform.SetParent(canvasGo.transform, false);
        hubRect = hubGo.AddComponent<RectTransform>();
        hubRect.anchorMin = new Vector2(0.5f, 0.5f);
        hubRect.anchorMax = new Vector2(0.5f, 0.5f);
        hubRect.pivot = new Vector2(0.5f, 0.5f);
        hubRect.sizeDelta = new Vector2(DesignHub, DesignHub);
        Image hubBorder = hubGo.AddComponent<Image>();
        hubBorder.color = BrassDim;
        hubBorder.raycastTarget = false;
        Image hubFill = CreateFill(hubGo.transform, "HubFill", PanelInner, 2f);
        hubGlyph = CreateText(hubFill.transform, "HubGlyph", font, 16, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f));
        hubGlyph.text = "X";

        // 5) Ring legends: the two rings are labelled so their meaning is unambiguous.
        ringLegendInner = CreateText(canvasGo.transform, "RingLegendInner", font, 12,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-200f, 60f), new Vector2(150f, 20f));
        ringLegendInner.text = "VÒNG TRONG: CƠ BẢN";
        ringLegendInner.color = new Color(0.62f, 0.65f, 0.69f, 0.85f);
        ringLegendOuter = CreateText(canvasGo.transform, "RingLegendOuter", font, 12,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-200f, -60f), new Vector2(150f, 20f));
        ringLegendOuter.text = "VÒNG NGOÀI: CHỈ HUY";
        ringLegendOuter.color = BrassDim;

        selectedText = CreateText(canvasGo.transform, "SelectedCount", font, 15,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -270f), new Vector2(320f, 30f));
        selectedText.color = TextIdle;

        EnsureAllLatchControl(canvasGo.transform, font);
        EnsureScatterLatchControl(canvasGo.transform, font);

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
        allLatchText.text = "CẢ ĐỘI: TẮT";
        allLatchText.color = TextIdle;
    }

    /// <summary>
    /// Builds the "Phân tán chiến đấu" latch button, sitting beside the ALL latch above the wheel.
    /// Same latch contract: rectangular hit-test by design, left click toggles and keeps the wheel
    /// open, and the ON/OFF state persists in SquadManager until toggled again.
    /// </summary>
    private void EnsureScatterLatchControl(Transform parent, Font font)
    {
        GameObject go = new GameObject("ScatterLatchToggle");
        go.transform.SetParent(parent, false);
        scatterLatchRect = go.AddComponent<RectTransform>();
        scatterLatchRect.anchorMin = new Vector2(0.5f, 0.5f);
        scatterLatchRect.anchorMax = new Vector2(0.5f, 0.5f);
        scatterLatchRect.pivot = new Vector2(0.5f, 0.5f);
        scatterLatchRect.anchoredPosition = new Vector2(200f, 300f);
        scatterLatchRect.sizeDelta = new Vector2(190f, 40f);

        scatterLatchBorder = go.AddComponent<Image>();
        scatterLatchBorder.color = BorderIdle;
        scatterLatchBorder.raycastTarget = false;

        scatterLatchImage = CreateFill(go.transform, "ScatterFill", AllOffFill, 2f);

        scatterLatchText = CreateText(scatterLatchImage.transform, "ScatterLatchLabel", font, 16,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        RectTransform trt = scatterLatchText.rectTransform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
        scatterLatchText.text = "PHÂN TÁN: TẮT";
        scatterLatchText.color = TextIdle;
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
