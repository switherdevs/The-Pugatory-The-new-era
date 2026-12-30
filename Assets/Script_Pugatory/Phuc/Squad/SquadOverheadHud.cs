using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// PHASE 4 — Overhead Squad HUD + speech bubbles.
///
/// One world-anchored plate per living teammate, drawn above the ally's head:
///   row 1 : "#n NAME" (left) and the numeric HP (right)
///   row 2 : a brass/iron health bar whose width tracks health / maxHealth
/// and, above the plate, the bubble that shows the latest line produced by the offline
/// <see cref="SquadSpeechAgent"/>.
///
/// Health is read from <see cref="SquadTeammate.Health"/> / <see cref="SquadTeammate.MaxHealth"/>
/// / <see cref="SquadTeammate.IsDead"/>: NO edit to HealthSystem.cs is required or made.
///
/// Visual direction shares SquadWheelChatUI / SquadPingMarkerUI (ui-ux-pro-max style domain
/// "hud-sci-fi-fui"): iron plate, brass 2 px frame, uppercase text, no sprite assets. The canvas
/// sits at sortingOrder 470, i.e. under the ping marker (480) and under the wheel (500).
/// </summary>
public class SquadOverheadHud : MonoBehaviour
{
    private static SquadOverheadHud s_instance;
    public static SquadOverheadHud Instance => s_instance;

    private const int MaxAllies = 4;
    private const float PlateWidth = 146f;
    private const float PlateHeight = 40f;
    private const float BubbleWidth = 264f;
    private const float BubbleHeight = 46f;
    private const float HeadOffset = 2.15f;

    // Grimdark palette (same family as SquadPingMarkerUI / SquadWheelChatUI).
    private static readonly Color PanelColor = new Color(0.055f, 0.063f, 0.075f, 0.90f);
    private static readonly Color FrameIdle = new Color(0.310f, 0.263f, 0.176f, 0.90f);
    private static readonly Color FrameWounded = new Color(0.706f, 0.404f, 0.196f, 0.95f);
    private static readonly Color FrameCritical = new Color(0.741f, 0.267f, 0.227f, 0.98f);
    private static readonly Color TextIdle = new Color(0.855f, 0.847f, 0.804f, 0.95f);
    private static readonly Color HpTextIdle = new Color(0.620f, 0.647f, 0.686f, 0.95f);
    private static readonly Color BarBack = new Color(0.035f, 0.040f, 0.048f, 0.95f);
    private static readonly Color BarHealthy = new Color(0.427f, 0.647f, 0.404f, 1f);
    private static readonly Color BarWounded = new Color(0.847f, 0.678f, 0.298f, 1f);
    private static readonly Color BarCritical = new Color(0.741f, 0.267f, 0.227f, 1f);
    private static readonly Color BubblePanel = new Color(0.043f, 0.049f, 0.059f, 0.92f);
    private static readonly Color BubbleFrame = new Color(0.235f, 0.251f, 0.271f, 0.85f);
    private static readonly Color BubbleText = new Color(0.925f, 0.902f, 0.831f, 0.98f);

    private sealed class AllyPlate
    {
        public RectTransform root;
        public Image border;
        public Image fill;
        public Text nameText;
        public Text hpText;
        public Image barBg;
        public Image barFill;
        public RectTransform bubbleRoot;
        public Image bubbleBg;
        public Text bubbleText;
        public float bubbleUntil;
        public float nextSpeakTime;
        public string lastLine = string.Empty;
        public int lineCount;
        public SquadCommand lastCommand;
        public bool hadCommand;
        public int lastBand;
        public bool wasEngaged;
        public bool wasAtPost;
        public bool visible;
    }

    private readonly AllyPlate[] plates = new AllyPlate[MaxAllies];
    private readonly List<string> spokenLines = new List<string>(128);
    private Canvas canvas;
    private Font font;

    private int visiblePlateCount;
    private int totalLinesSpoken;

    /// <summary>Plates currently on screen (0..4). Evidence hook.</summary>
    public int VisiblePlateCount => visiblePlateCount;
    /// <summary>Total speech lines spoken this session. Evidence hook.</summary>
    public int TotalLinesSpoken => totalLinesSpoken;
    /// <summary>Every line spoken this session, in order. Evidence hook for the anti-repeat check.</summary>
    public List<string> SpokenLines => spokenLines;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_instance = null;
    }

    private void Awake()
    {
        if (s_instance != null && s_instance != this)
        {
            Destroy(gameObject);
            return;
        }
        s_instance = this;
        EnsureCanvas();
    }

    private void OnDestroy()
    {
        if (s_instance == this) s_instance = null;
    }

    private void OnDisable()
    {
        visiblePlateCount = 0;
        for (int i = 0; i < MaxAllies; i++)
        {
            if (plates[i] != null && plates[i].root != null) plates[i].root.gameObject.SetActive(false);
        }
    }

    // ---------------------------------------------------------------------
    // Construction
    // ---------------------------------------------------------------------

    private void EnsureCanvas()
    {
        if (canvas != null) return;

        GameObject canvasGo = new GameObject("SquadOverheadHudCanvas");
        canvasGo.transform.SetParent(transform, false);
        canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 470;
        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        // 1 canvas unit == 1 screen pixel: WorldToScreenPoint coordinates map directly.
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = 1f;

        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        for (int i = 0; i < MaxAllies; i++)
        {
            plates[i] = BuildPlate(canvasGo.transform, i);
        }
    }

    private AllyPlate BuildPlate(Transform parent, int index)
    {
        AllyPlate p = new AllyPlate();

        GameObject rootGo = new GameObject("AllyPlate_" + (index + 1));
        rootGo.transform.SetParent(parent, false);
        p.root = rootGo.AddComponent<RectTransform>();
        p.root.anchorMin = new Vector2(0f, 0f);
        p.root.anchorMax = new Vector2(0f, 0f);
        p.root.pivot = new Vector2(0.5f, 0f);
        p.root.sizeDelta = new Vector2(PlateWidth, PlateHeight);
        p.root.anchoredPosition = new Vector2(-9999f, -9999f);

        p.border = rootGo.AddComponent<Image>();
        p.border.color = FrameIdle;
        p.border.raycastTarget = false;

        GameObject fillGo = new GameObject("PlateFill");
        fillGo.transform.SetParent(rootGo.transform, false);
        RectTransform fillRt = fillGo.AddComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = new Vector2(1.5f, 1.5f);
        fillRt.offsetMax = new Vector2(-1.5f, -1.5f);
        p.fill = fillGo.AddComponent<Image>();
        p.fill.color = PanelColor;
        p.fill.raycastTarget = false;

        p.nameText = CreateText(fillGo.transform, "AllyName", 13, TextAnchor.MiddleLeft, TextIdle);
        RectTransform nameRt = p.nameText.rectTransform;
        nameRt.anchorMin = new Vector2(0f, 1f);
        nameRt.anchorMax = new Vector2(0f, 1f);
        nameRt.pivot = new Vector2(0f, 1f);
        nameRt.sizeDelta = new Vector2(104f, 16f);
        nameRt.anchoredPosition = new Vector2(6f, -4f);

        p.hpText = CreateText(fillGo.transform, "AllyHp", 12, TextAnchor.MiddleRight, HpTextIdle);
        RectTransform hpRt = p.hpText.rectTransform;
        hpRt.anchorMin = new Vector2(1f, 1f);
        hpRt.anchorMax = new Vector2(1f, 1f);
        hpRt.pivot = new Vector2(1f, 1f);
        hpRt.sizeDelta = new Vector2(44f, 16f);
        hpRt.anchoredPosition = new Vector2(-6f, -4f);

        GameObject barGo = new GameObject("HpBarBack");
        barGo.transform.SetParent(fillGo.transform, false);
        RectTransform barRt = barGo.AddComponent<RectTransform>();
        barRt.anchorMin = new Vector2(0f, 0f);
        barRt.anchorMax = new Vector2(1f, 0f);
        barRt.pivot = new Vector2(0.5f, 0f);
        barRt.offsetMin = new Vector2(6f, 5f);
        barRt.offsetMax = new Vector2(-6f, 13f);
        p.barBg = barGo.AddComponent<Image>();
        p.barBg.color = BarBack;
        p.barBg.raycastTarget = false;

        GameObject barFillGo = new GameObject("HpBarFill");
        barFillGo.transform.SetParent(barGo.transform, false);
        RectTransform barFillRt = barFillGo.AddComponent<RectTransform>();
        barFillRt.anchorMin = Vector2.zero;
        barFillRt.anchorMax = new Vector2(1f, 1f);
        barFillRt.offsetMin = Vector2.zero;
        barFillRt.offsetMax = Vector2.zero;
        p.barFill = barFillGo.AddComponent<Image>();
        p.barFill.color = BarHealthy;
        p.barFill.raycastTarget = false;

        // ---- speech bubble (child of the plate so it follows the ally) ----
        GameObject bubbleGo = new GameObject("SpeechBubble");
        bubbleGo.transform.SetParent(rootGo.transform, false);
        p.bubbleRoot = bubbleGo.AddComponent<RectTransform>();
        p.bubbleRoot.anchorMin = new Vector2(0.5f, 1f);
        p.bubbleRoot.anchorMax = new Vector2(0.5f, 1f);
        p.bubbleRoot.pivot = new Vector2(0.5f, 0f);
        p.bubbleRoot.sizeDelta = new Vector2(BubbleWidth, BubbleHeight);
        p.bubbleRoot.anchoredPosition = new Vector2(0f, 5f);

        p.bubbleBg = bubbleGo.AddComponent<Image>();
        p.bubbleBg.color = BubblePanel;
        p.bubbleBg.raycastTarget = false;

        GameObject bFrameGo = new GameObject("BubbleFrame");
        bFrameGo.transform.SetParent(bubbleGo.transform, false);
        RectTransform bfRt = bFrameGo.AddComponent<RectTransform>();
        bfRt.anchorMin = Vector2.zero;
        bfRt.anchorMax = Vector2.one;
        bfRt.offsetMin = Vector2.zero;
        bfRt.offsetMax = Vector2.zero;
        Image bf = bFrameGo.AddComponent<Image>();
        bf.color = BubbleFrame;
        bf.raycastTarget = false;

        GameObject bInnerGo = new GameObject("BubbleInner");
        bInnerGo.transform.SetParent(bFrameGo.transform, false);
        RectTransform biRt = bInnerGo.AddComponent<RectTransform>();
        biRt.anchorMin = Vector2.zero;
        biRt.anchorMax = Vector2.one;
        biRt.offsetMin = new Vector2(1.5f, 1.5f);
        biRt.offsetMax = new Vector2(-1.5f, -1.5f);
        Image bi = bInnerGo.AddComponent<Image>();
        bi.color = BubblePanel;
        bi.raycastTarget = false;

        p.bubbleText = CreateText(bInnerGo.transform, "BubbleText", 12, TextAnchor.MiddleCenter, BubbleText);
        RectTransform btRt = p.bubbleText.rectTransform;
        btRt.anchorMin = Vector2.zero;
        btRt.anchorMax = Vector2.one;
        btRt.offsetMin = new Vector2(8f, 4f);
        btRt.offsetMax = new Vector2(-8f, -4f);
        p.bubbleText.horizontalOverflow = HorizontalWrapMode.Wrap;
        p.bubbleText.verticalOverflow = VerticalWrapMode.Truncate;

        p.bubbleRoot.gameObject.SetActive(false);
        rootGo.SetActive(false);
        return p;
    }

    private static Text CreateText(Transform parent, string name, int size, TextAnchor anchor, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(100f, 18f);
        Text t = go.AddComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = size;
        t.alignment = anchor;
        t.color = color;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    // ---------------------------------------------------------------------
    // Per-frame update
    // ---------------------------------------------------------------------

    private void LateUpdate()
    {
        if (canvas == null) return;

        SquadConfig cfg = SquadConfig.Active;
        if (cfg == null || !cfg.squadOverheadHudEnabled || SquadWheelChatUI.IsOpen)
        {
            HideAll();
            return;
        }

        Camera cam = Camera.main;
        if (cam == null)
        {
            HideAll();
            return;
        }

        List<SquadTeammate> alive = SquadManager.AliveTeammates;
        float maxDistance = Mathf.Max(1f, cfg.squadOverheadHudMaxDistance);
        Vector3 playerPos = Vector3.zero;
        bool hasPlayer = false;
        if (SquadManager.Instance != null && SquadManager.Instance.PlayerTransform != null)
        {
            playerPos = SquadManager.Instance.PlayerTransform.position;
            hasPlayer = true;
        }

        int visible = 0;
        for (int i = 0; i < MaxAllies; i++)
        {
            AllyPlate p = plates[i];
            if (p == null) continue;

            SquadTeammate mate = ResolveAlly(alive, i);
            if (mate == null || mate.IsDead)
            {
                SetPlateVisible(p, false);
                continue;
            }

            float distance = hasPlayer
                ? Vector3.Distance(playerPos, mate.transform.position)
                : Vector3.Distance(cam.transform.position, mate.transform.position);
            if (distance > maxDistance)
            {
                SetPlateVisible(p, false);
                continue;
            }

            Vector3 head = mate.transform.position + Vector3.up * HeadOffset;
            Vector3 screen = cam.WorldToScreenPoint(head);
            if (screen.z <= 0.05f)
            {
                SetPlateVisible(p, false);
                continue;
            }

            float halfW = PlateWidth * 0.5f;
            float minX = halfW + 6f;
            float maxX = Mathf.Max(minX, Screen.width - halfW - 6f);
            float minY = 6f;
            float maxY = Mathf.Max(minY, Screen.height - PlateHeight - BubbleHeight - 12f);
            p.root.anchoredPosition = new Vector2(
                Mathf.Clamp(screen.x, minX, maxX),
                Mathf.Clamp(screen.y, minY, maxY));

            ApplyReadout(p, mate);
            SetPlateVisible(p, true);
            visible++;

            UpdateSpeech(p, mate, i, cfg);
        }

        // Any plate beyond the living roster must not linger.
        for (int i = alive.Count; i < MaxAllies; i++)
        {
            if (plates[i] != null) SetPlateVisible(plates[i], false);
        }

        visiblePlateCount = visible;
    }

    private static SquadTeammate ResolveAlly(List<SquadTeammate> alive, int slot)
    {
        // Match by squad order (#1..#4) so a death never shifts the other allies' plates.
        for (int i = 0; i < alive.Count; i++)
        {
            SquadTeammate mate = alive[i];
            if (mate != null && !mate.IsDead && mate.SquadIndex == slot + 1) return mate;
        }
        return null;
    }

    private void SetPlateVisible(AllyPlate p, bool on)
    {
        if (p.root == null) return;
        if (p.root.gameObject.activeSelf != on) p.root.gameObject.SetActive(on);
        p.visible = on;
    }

    private void HideAll()
    {
        for (int i = 0; i < MaxAllies; i++)
        {
            if (plates[i] != null) SetPlateVisible(plates[i], false);
        }
        visiblePlateCount = 0;
    }

    /// <summary>Writes name / index / numeric HP / bar width from the LIVE ally state.</summary>
    private void ApplyReadout(AllyPlate p, SquadTeammate mate)
    {
        float maxHp = Mathf.Max(1f, mate.MaxHealth);
        float hp = Mathf.Clamp(mate.Health, 0f, maxHp);
        float frac = hp / maxHp;

        string nm = string.IsNullOrEmpty(mate.DisplayName) ? ("ALLY_" + mate.SquadIndex) : mate.DisplayName;
        p.nameText.text = "#" + mate.SquadIndex + " " + nm;
        p.hpText.text = Mathf.CeilToInt(hp) + "/" + Mathf.RoundToInt(maxHp);

        Color barColor = frac < 0.3f ? BarCritical : (frac < 0.6f ? BarWounded : BarHealthy);
        p.barFill.color = barColor;
        p.barFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(frac), 1f);
        p.barFill.rectTransform.offsetMax = Vector2.zero;

        p.border.color = frac < 0.3f ? FrameCritical : (frac < 0.6f ? FrameWounded : FrameIdle);
        p.hpText.color = frac < 0.3f ? BarCritical : HpTextIdle;
    }

    // ---------------------------------------------------------------------
    // Speech
    // ---------------------------------------------------------------------

    private void UpdateSpeech(AllyPlate p, SquadTeammate mate, int slot, SquadConfig cfg)
    {
        float lifetime = Mathf.Max(0.5f, cfg.squadSpeechBubbleLifetime);
        float minInterval = Mathf.Max(1f, cfg.squadSpeechMinInterval);

        if (p.bubbleRoot.gameObject.activeSelf && Time.time >= p.bubbleUntil)
        {
            p.bubbleRoot.gameObject.SetActive(false);
        }

        if (p.bubbleRoot.gameObject.activeSelf) return;
        if (Time.time < p.nextSpeakTime) return;

        float maxHp = Mathf.Max(1f, mate.MaxHealth);
        float frac = Mathf.Clamp01(mate.Health / maxHp);
        int band = frac < 0.3f ? 2 : (frac < 0.6f ? 1 : 0);

        SquadSpeechAgent.SpeechContext ctx = SquadSpeechAgent.SpeechContext.Idle;
        bool urgent = false;

        if (band > p.lastBand)
        {
            ctx = band >= 2 ? SquadSpeechAgent.SpeechContext.Critical : SquadSpeechAgent.SpeechContext.Wounded;
            urgent = true;
        }
        else if (mate.IsCombatEngaged && !p.wasEngaged)
        {
            ctx = SquadSpeechAgent.SpeechContext.Engaged;
        }
        else if (!p.hadCommand || mate.CurrentCommand != p.lastCommand)
        {
            ctx = SquadSpeechAgent.SpeechContext.AcknowledgeOrder;
        }
        else if (mate.IsAtOrderPost && !p.wasAtPost)
        {
            ctx = SquadSpeechAgent.SpeechContext.Arrived;
        }
        else if (mate.IsDetouring || mate.IsJumping || mate.IsLedgeDropping)
        {
            ctx = SquadSpeechAgent.SpeechContext.Traversal;
        }

        p.lastBand = band;
        p.wasEngaged = mate.IsCombatEngaged;
        p.wasAtPost = mate.IsAtOrderPost;
        p.lastCommand = mate.CurrentCommand;
        p.hadCommand = true;

        Speak(p, ctx, mate, frac, urgent, lifetime, minInterval, slot);
    }

    private void Speak(AllyPlate p, SquadSpeechAgent.SpeechContext ctx, SquadTeammate mate,
                       float healthFraction, bool urgent, float lifetime, float minInterval, int slot)
    {
        string orderTag = OrderTagFor(mate.CurrentCommand);
        string line = SquadSpeechAgent.Generate(ctx, mate.SquadIndex, healthFraction, orderTag);
        if (string.IsNullOrEmpty(line)) return;
        if (line == p.lastLine)
        {
            // Deterministic mutation (procedural, never a canned fallback sentence).
            line = SquadSpeechAgent.Generate(ctx, mate.SquadIndex, healthFraction, orderTag);
        }

        p.lastLine = line;
        p.lineCount++;
        totalLinesSpoken++;
        spokenLines.Add(line);

        p.bubbleText.text = line;
        p.bubbleUntil = Time.time + lifetime;
        p.bubbleRoot.gameObject.SetActive(true);
        p.nextSpeakTime = Time.time + (urgent ? Mathf.Min(minInterval, 1.5f) : minInterval);
    }

    /// <summary>
    /// Verification / scripted hook: forces one utterance on a given ally slot (0..3) and shows it
    /// in that ally's bubble. Returns the generated line, or null when the slot is empty.
    /// </summary>
    public string ForceSpeak(int slot, SquadSpeechAgent.SpeechContext ctx)
    {
        if (slot < 0 || slot >= MaxAllies) return null;
        AllyPlate p = plates[slot];
        if (p == null) return null;

        List<SquadTeammate> alive = SquadManager.AliveTeammates;
        SquadTeammate mate = ResolveAlly(alive, slot);
        if (mate == null) return null;

        float maxHp = Mathf.Max(1f, mate.MaxHealth);
        float frac = Mathf.Clamp01(mate.Health / maxHp);
        string orderTag = OrderTagFor(mate.CurrentCommand);
        string line = SquadSpeechAgent.Generate(ctx, mate.SquadIndex, frac, orderTag);

        p.lastLine = line;
        p.lineCount++;
        totalLinesSpoken++;
        spokenLines.Add(line);

        SquadConfig cfg = SquadConfig.Active;
        float lifetime = cfg != null ? Mathf.Max(0.5f, cfg.squadSpeechBubbleLifetime) : 4.5f;
        p.bubbleText.text = line;
        p.bubbleUntil = Time.time + lifetime;
        p.bubbleRoot.gameObject.SetActive(true);
        return line;
    }

    /// <summary>One-line readout of a plate for the verification log, e.g. "#1 VORN HP 100/100".</summary>
    public string DescribePlate(int slot)
    {
        if (slot < 0 || slot >= MaxAllies) return "slot out of range";
        AllyPlate p = plates[slot];
        if (p == null || p.root == null) return "no plate";
        if (!p.root.gameObject.activeSelf) return "hidden";
        return p.nameText.text + " HP " + p.hpText.text + " bar=" +
               p.barFill.rectTransform.anchorMax.x.ToString("0.00");
    }

    public string LastLineFor(int slot)
    {
        if (slot < 0 || slot >= MaxAllies) return string.Empty;
        return plates[slot] != null ? plates[slot].lastLine : string.Empty;
    }

    /// <summary>Uppercase order tag fed to the speech generator's ORDER_OBJECT slot.</summary>
    public static string OrderTagFor(SquadCommand command)
    {
        switch (command)
        {
            case SquadCommand.Follow: return "GIU DOI HINH";
            case SquadCommand.HoldPosition: return "DUNG VUNG";
            case SquadCommand.Attack: return "TAN CONG";
            case SquadCommand.GiveWeapon: return "DOI VU KHI";
            case SquadCommand.Rally: return "TAP HOP";
            case SquadCommand.FormationAttack: return "DOI HINH TIEN CONG";
            case SquadCommand.DefenseSquare: return "THU VUONG";
            case SquadCommand.DefenseFrontline: return "TUYEN DAU";
            case SquadCommand.MoveToArea: return "DIEM HEN";
            case SquadCommand.RescuePlayer: return "GOI GIUP DO";
            default: return "MENH LENH";
        }
    }
}
