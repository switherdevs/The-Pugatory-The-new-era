using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// PHASE 4 — All-Squad NavMesh Path Preview.
///
/// Draws the PLANNED/ACTIVE NavMesh path for EVERY living teammate at once, each one with its own
/// colour and its own line style so 4 overlapping routes stay readable:
///   #1 BRASS   solid, wide      #2 STEEL   dashed, thin
///   #3 BLOOD   solid, thin      #4 VERDIGRIS dashed, wide
///
/// The path is the REAL NavMesh path (NavMesh.CalculatePath), not a straight line: corners are
/// kept and long legs are subdivided so the dashed style reads as dashes and the line follows
/// the walkable surface. Teardown is explicit and total: a dead ally, a cleared destination, a
/// closed wheel or the config toggle turning off all hide the line on the same frame (no leaked
/// renderers, no leftover material instances).
///
/// Visual direction shares SquadWheelChatUI / SquadPingMarkerUI (ui-ux-pro-max style domain
/// "hud-sci-fi-fui"): thin technical lines, muted iron/brass, no sprite assets.
/// </summary>
public class SquadPathPreview : MonoBehaviour
{
    private static SquadPathPreview s_instance;

    private const int MaxAllies = 4;
    private const float RecalcInterval = 0.12f;
    private const float SubdivideStep = 0.55f;
    private const int MaxLinePoints = 512;

    // Per-ally palette + style. Authored by hand for the grimdark 40K brief.
    private static readonly Color[] AllyColors =
    {
        new Color(0.847f, 0.678f, 0.298f, 0.95f), // #1 brass
        new Color(0.392f, 0.588f, 0.784f, 0.95f), // #2 steel
        new Color(0.757f, 0.243f, 0.212f, 0.95f), // #3 blood
        new Color(0.298f, 0.678f, 0.545f, 0.95f)  // #4 verdigris
    };
    private static readonly float[] AllyWidths = { 0.14f, 0.09f, 0.11f, 0.16f };
    private static readonly bool[] AllyDashed = { false, true, false, true };

    private readonly List<LineRenderer> lines = new List<LineRenderer>(MaxAllies);
    private readonly List<Material> materials = new List<Material>(MaxAllies);
    private readonly NavMeshPath[] paths = new NavMeshPath[MaxAllies];
    private readonly List<Vector3> pointBuffer = new List<Vector3>(512);
    private readonly List<Vector3> dashedBuffer = new List<Vector3>(512);

    private SquadTeammate[] boundAllies = new SquadTeammate[MaxAllies];
    private bool[] lineVisible = new bool[MaxAllies];
    private float nextRecalcTime;
    private int lastVisibleLineCount;
    private int lastDrawnPointCount;
    private int lastTeardownCount;

    /// <summary>Lines currently drawn (0..4). Evidence hook for the PlayMode verification run.</summary>
    public int VisibleLineCount => lastVisibleLineCount;
    /// <summary>Total line points pushed to the renderers on the last rebuild.</summary>
    public int DrawnPointCount => lastDrawnPointCount;
    /// <summary>How many times a line was torn down (death / clear / wheel open / toggle off).</summary>
    public int TeardownCount => lastTeardownCount;
    /// <summary>Colour of the line for a given ally index (#1..#4), for the verification readout.</summary>
    public static Color GetAllyColor(int squadIndex)
    {
        int i = Mathf.Clamp(squadIndex - 1, 0, MaxAllies - 1);
        return AllyColors[i];
    }
    public static bool IsAllyDashed(int squadIndex)
    {
        int i = Mathf.Clamp(squadIndex - 1, 0, MaxAllies - 1);
        return AllyDashed[i];
    }

    public static SquadPathPreview Instance => s_instance;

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
        for (int i = 0; i < MaxAllies; i++) paths[i] = new NavMeshPath();
        BuildRenderers();
    }

    private void OnDestroy()
    {
        if (s_instance == this) s_instance = null;
        TeardownAll();
        for (int i = 0; i < materials.Count; i++)
        {
            if (materials[i] != null) Destroy(materials[i]);
        }
        materials.Clear();
    }

    private void OnDisable()
    {
        TeardownAll();
    }

    private void BuildRenderers()
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");

        for (int i = 0; i < MaxAllies; i++)
        {
            GameObject go = new GameObject("PathLine_" + (i + 1));
            go.transform.SetParent(transform, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.alignment = LineAlignment.View;
            lr.textureMode = LineTextureMode.Stretch;
            lr.numCornerVertices = 2;
            lr.numCapVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.positionCount = 0;
            lr.widthMultiplier = AllyWidths[i];
            lr.startColor = AllyColors[i];
            lr.endColor = AllyColors[i];

            Material mat = new Material(shader != null ? shader : Shader.Find("Standard"));
            mat.color = AllyColors[i];
            lr.sharedMaterial = mat;
            materials.Add(mat);
            lines.Add(lr);
            go.SetActive(false);
        }
    }

    private void LateUpdate()
    {
        if (SquadWheelChatUI.IsOpen || !SquadConfig.Active.squadPathPreviewEnabled)
        {
            TeardownAll();
            return;
        }

        if (Time.time < nextRecalcTime) return;
        nextRecalcTime = Time.time + RecalcInterval;

        List<SquadTeammate> alive = SquadManager.AliveTeammates;
        for (int i = 0; i < MaxAllies; i++)
        {
            SquadTeammate mate = i < alive.Count ? alive[i] : null;
            if (mate == null || mate.IsDead)
            {
                HideLine(i);
                continue;
            }

            boundAllies[i] = mate;

            Vector3 target;
            if (!mate.TryGetPathTarget(out target))
            {
                HideLine(i);
                continue;
            }

            Vector3 from = mate.transform.position;
            // The agent's own position is the capsule centre; sample the NavMesh under it.
            if (!NavMesh.SamplePosition(from, out NavMeshHit selfHit, 3f, NavMesh.AllAreas))
            {
                HideLine(i);
                continue;
            }
            if (!NavMesh.CalculatePath(selfHit.position, target, NavMesh.AllAreas, paths[i]))
            {
                HideLine(i);
                continue;
            }
            if (paths[i].status == NavMeshPathStatus.PathInvalid)
            {
                HideLine(i);
                continue;
            }

            Vector3[] corners = paths[i].corners;
            int cornerCount = corners != null ? corners.Length : 0;
            if (cornerCount < 2)
            {
                HideLine(i);
                continue;
            }

            pointBuffer.Clear();
            for (int c = 0; c < cornerCount; c++) pointBuffer.Add(corners[c]);

            if (AllyDashed[i])
            {
                dashedBuffer.Clear();
                BuildDashed(pointBuffer, dashedBuffer);
                ApplyPoints(i, dashedBuffer);
            }
            else
            {
                ApplyPoints(i, pointBuffer);
            }

            // Raise the line a hair off the NavMesh so it does not z-fight the floor.
            Vector3 lift = Vector3.up * 0.08f;
            LineRenderer lr = lines[i];
            int n = lr.positionCount;
            for (int p = 0; p < n; p++)
            {
                lr.SetPosition(p, lr.GetPosition(p) + lift);
            }
            if (!lineVisible[i])
            {
                lineVisible[i] = true;
                lr.gameObject.SetActive(true);
            }
            lastDrawnPointCount += n;
        }

        int visible = 0;
        for (int i = 0; i < MaxAllies; i++) if (lineVisible[i]) visible++;
        lastVisibleLineCount = visible;
    }

    /// <summary>
    /// Turns a corner list into dash pairs: walk the polyline in SubdivideStep increments and keep
    /// every other step as an (a,b) pair, so the rendered line reads as dashes on the real path.
    /// </summary>
    private void BuildDashed(List<Vector3> src, List<Vector3> dst)
    {
        bool on = true;
        for (int c = 0; c + 1 < src.Count; c++)
        {
            Vector3 a = src[c];
            Vector3 b = src[c + 1];
            float len = Vector3.Distance(a, b);
            if (len < 0.0001f) continue;
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / SubdivideStep));
            Vector3 prev = a;
            for (int s = 1; s <= steps; s++)
            {
                Vector3 p = Vector3.Lerp(a, b, s / (float)steps);
                if (on)
                {
                    dst.Add(prev);
                    dst.Add(p);
                }
                on = !on;
                prev = p;
                if (dst.Count >= MaxLinePoints - 2) return;
            }
        }
    }

    private void ApplyPoints(int i, List<Vector3> pts)
    {
        LineRenderer lr = lines[i];
        int n = Mathf.Min(pts.Count, MaxLinePoints);
        lr.positionCount = n;
        for (int p = 0; p < n; p++) lr.SetPosition(p, pts[p]);
        lr.widthMultiplier = AllyWidths[i];
        lr.startColor = AllyColors[i];
        lr.endColor = AllyColors[i];
        if (materials[i] != null) materials[i].color = AllyColors[i];
    }

    private void HideLine(int i)
    {
        if (i < 0 || i >= lines.Count) return;
        if (lineVisible[i]) lastTeardownCount++;
        lineVisible[i] = false;
        LineRenderer lr = lines[i];
        if (lr != null)
        {
            lr.positionCount = 0;
            if (lr.gameObject.activeSelf) lr.gameObject.SetActive(false);
        }
    }

    /// <summary>Hides every preview line immediately (death, clear, wheel open, toggle off).</summary>
    public void TeardownAll()
    {
        for (int i = 0; i < lines.Count; i++) HideLine(i);
        lastVisibleLineCount = 0;
        lastDrawnPointCount = 0;
    }

    /// <summary>Drops a single ally's line (called when the ally dies).</summary>
    public void NotifyAllyLost(SquadTeammate mate)
    {
        for (int i = 0; i < MaxAllies; i++)
        {
            if (boundAllies[i] == mate)
            {
                boundAllies[i] = null;
                HideLine(i);
            }
        }
    }
}
