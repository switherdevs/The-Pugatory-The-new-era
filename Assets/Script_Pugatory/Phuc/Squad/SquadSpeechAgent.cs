using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// PHASE 4 — Dedicated Offline Speech Agent.
///
/// A standalone, offline, PROCEDURAL line generator for the squad. It is deliberately NOT a
/// canned-line table: there is no list of finished sentences anywhere in this file. Every
/// utterance is assembled at call time from
///     1. a GRAMMAR  — sentence skeletons made of literal connectives plus typed slots,
///     2. a LEXICON  — short slot fragments (address forms, deeds, targets, codas) grouped by
///                     Warhammer / grimdark register,
///     3. a CONTEXT  — the live squad state (order, health band, combat, traversal, ping),
///                     which selects WHICH lexicon buckets and WHICH grammar productions are legal,
///     4. an ANTI-REPEAT history — a bounded ring of recent utterance hashes so the same line
///                     is never spoken twice in a row (and a deterministic mutation step if the
///                     generator keeps colliding).
///
/// The output is non-diacritic Vietnamese in a grimdark / 40K register, matching the rest of the
/// project's UI text (see SquadWheelChatUI / SquadPingMarkerUI labels).
/// </summary>
public static class SquadSpeechAgent
{
    /// <summary>What the squad is doing right now; selects the legal grammar + lexicon buckets.</summary>
    public enum SpeechContext
    {
        Idle,
        AcknowledgeOrder,
        Marching,
        Arrived,
        Engaged,
        Wounded,
        Critical,
        Traversal,
        PingSeen
    }

    // ---------------------------------------------------------------------
    // Grammar: skeletons only. {SLOT} is filled from the lexicon; the words between slots are
    // connectives (punctuation / conjunctions), never a whole sentence.
    // ---------------------------------------------------------------------
    private static readonly string[] GrammarIdle =
    {
        "{OATH} {SUBJECT} {VERB} {OBJECT}",
        "{SUBJECT} {VERB} {OBJECT}, {CODA}",
        "{OATH}! {SUBJECT} {VERB} {ADJ} {OBJECT}",
        "{CODA} — {SUBJECT} {VERB} {OBJECT}",
        "{SUBJECT} {VERB} {OBJECT}; {CODA}",
        "{OATH}, {SUBJECT} {VERB} {ADJ} {OBJECT}"
    };

    private static readonly string[] GrammarOrder =
    {
        "{OATH}! {SUBJECT} {VERB} {ORDER_OBJECT}",
        "{SUBJECT} {VERB} {ORDER_OBJECT}; {CODA}",
        "{ORDER_OBJECT} — {SUBJECT} {VERB} {ADJ} {CODA}",
        "{OATH}, {ORDER_OBJECT} {VERB} {SUBJECT} {CODA}"
    };

    private static readonly string[] GrammarCombat =
    {
        "{OATH}! {SUBJECT} {COMBAT_VERB} {COMBAT_OBJECT}",
        "{COMBAT_OBJECT} {COMBAT_VERB} — {CODA}",
        "{SUBJECT} {COMBAT_VERB} {ADJ} {COMBAT_OBJECT}; {OATH}",
        "{CODA}! {SUBJECT} {COMBAT_VERB} {COMBAT_OBJECT}"
    };

    private static readonly string[] GrammarWounded =
    {
        "{SUBJECT} {WOUND_VERB} — {CODA}",
        "{OATH}, {WOUND_OBJECT} {WOUND_VERB} {SUBJECT}",
        "{WOUND_OBJECT}! {SUBJECT} {WOUND_VERB}; {CODA}",
        "{CODA} — {WOUND_OBJECT} {WOUND_VERB}"
    };

    private static readonly string[] GrammarTraversal =
    {
        "{SUBJECT} {MOVE_VERB} {MOVE_OBJECT}; {CODA}",
        "{OATH}! {SUBJECT} {MOVE_VERB} {ADJ} {MOVE_OBJECT}",
        "{MOVE_OBJECT} — {SUBJECT} {MOVE_VERB}, {CODA}"
    };

    private static readonly string[] GrammarPing =
    {
        "{OATH}! {SUBJECT} {SIGHT_VERB} {SIGHT_OBJECT}",
        "{SIGHT_OBJECT} — {SUBJECT} {SIGHT_VERB}; {CODA}",
        "{CODA}, {SUBJECT} {SIGHT_VERB} {SIGHT_OBJECT}"
    };

    // ---------------------------------------------------------------------
    // Lexicon: short fragments per slot. No fragment is a full sentence; the grammar does the
    // sentence work, so the combinatorial space is (skeletons x fragments per slot).
    // ---------------------------------------------------------------------
    private static readonly string[] Oath =
    {
        "VI HOANG DE", "VI NGAI VANG", "BANG SAT VA LUA", "NHAN DANH CHIEN DOAN",
        "THEO LOI THE", "BANG MAU", "KHONG LUOT TRUOC", "VI DE CHE"
    };

    private static readonly string[] Subject =
    {
        "TA", "BON TA", "ANH EM", "DOI HINH", "CHIEN BINH", "TIEN PHONG",
        "DOI CAM", "QUAN DOAN", "ANH", "CHUNG TA"
    };

    private static readonly string[] Verb =
    {
        "GIU", "DUNG VUNG", "TIEN", "CANH GIAC", "SIET", "DI THEO",
        "BAO VE", "QUET", "CHINH", "CHO"
    };

    private static readonly string[] Adj =
    {
        "CHAT", "LANH", "MO", "SAT", "THANG", "CU", "TAN", "KIEN"
    };

    private static readonly string[] Object =
    {
        "HANG NGU", "DOI HINH", "CHIEN TUYEN", "VONG NGOAI", "TUYEN SAU",
        "DAU NAI", "NGAI VANG", "LOI THE", "BONG TOI", "HANG RAO THEP"
    };

    private static readonly string[] Coda =
    {
        "KHONG MOT BUOC LUI", "CHO DEN CHET", "THEM XAC", "THEM HOA",
        "CHO LENH", "KHONG THUONG TIEU", "GIU HANG", "DEN GIO CUOI"
    };

    private static readonly string[] OrderObject =
    {
        "MENH LENH", "VI TRI", "TUYEN PHONG", "VONG TRON", "DIEM HEN",
        "DOI HINH", "DAU CAU", "CHIEM TUYEN"
    };

    private static readonly string[] CombatVerb =
    {
        "CHAT", "HA", "QUET", "DAP", "XUYEN", "CAT", "THIEU", "NGHIEN"
    };

    private static readonly string[] CombatObject =
    {
        "DICH", "BON DI GIAO", "HON MANG", "LU BON", "XAC CHET BIET DI",
        "HANG NGU", "BON PHAN LOAN", "QUAI VAT"
    };

    private static readonly string[] WoundVerb =
    {
        "RACH", "CHAY MAU", "VO", "NAT", "THUNG", "GAY"
    };

    private static readonly string[] WoundObject =
    {
        "GIAP", "THIT", "XUONG", "CANH TAY", "NGUC", "VET THUONG"
    };

    private static readonly string[] MoveVerb =
    {
        "VUOT", "LEO", "NHay QUA", "TRUOT", "BAM", "BANG QUA", "LUON"
    };

    private static readonly string[] MoveObject =
    {
        "KHOANG TRONG", "BE CAO", "DAY CAP", "VUC", "TUONG CHAN", "BAC THANG THEP"
    };

    private static readonly string[] SightVerb =
    {
        "THAY", "DANH DAU", "KHOANH", "GIU", "NGAM", "DOC"
    };

    private static readonly string[] SightObject =
    {
        "DAU HIEU", "DIEM CHI DINH", "MUC TIEU", "VET CHAN", "COT KHOI", "VONG TRON"
    };

    // ---------------------------------------------------------------------
    // Anti-repeat history
    // ---------------------------------------------------------------------
    private const int HistorySize = 24;
    private static readonly int[] s_history = new int[HistorySize];
    private static int s_historyCursor;
    private static int s_historyCount;
    private static uint s_seed = 0x9E3779B9u;
    private static int s_generatedCount;

    /// <summary>Total utterances generated this session (evidence hook).</summary>
    public static int GeneratedCount => s_generatedCount;
    /// <summary>How many generations had to be retried because the first draw repeated.</summary>
    public static int CollisionRetries { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_historyCursor = 0;
        s_historyCount = 0;
        s_generatedCount = 0;
        CollisionRetries = 0;
        s_seed = 0x9E3779B9u;
    }

    private static int NextInt(int maxExclusive)
    {
        // xorshift32: deterministic, allocation-free, no UnityEngine.Random state pollution.
        if (s_seed == 0u) s_seed = 0x9E3779B9u;
        s_seed ^= s_seed << 13;
        s_seed ^= s_seed >> 17;
        s_seed ^= s_seed << 5;
        if (maxExclusive <= 1) return 0;
        return (int)(s_seed % (uint)maxExclusive);
    }

    private static string Pick(string[] pool)
    {
        return pool[NextInt(pool.Length)];
    }

    private static int Hash(string s)
    {
        unchecked
        {
            int h = 17;
            for (int i = 0; i < s.Length; i++) h = h * 31 + s[i];
            return h;
        }
    }

    private static bool IsRecent(string line)
    {
        int h = Hash(line);
        for (int i = 0; i < s_historyCount; i++)
        {
            if (s_history[i] == h) return true;
        }
        return false;
    }

    private static void Remember(string line)
    {
        s_history[s_historyCursor] = Hash(line);
        s_historyCursor = (s_historyCursor + 1) % HistorySize;
        if (s_historyCount < HistorySize) s_historyCount++;
    }

    private static string[] GrammarFor(SpeechContext ctx)
    {
        switch (ctx)
        {
            case SpeechContext.AcknowledgeOrder: return GrammarOrder;
            case SpeechContext.Marching: return GrammarTraversal;
            case SpeechContext.Arrived: return GrammarOrder;
            case SpeechContext.Engaged: return GrammarCombat;
            case SpeechContext.Wounded: return GrammarWounded;
            case SpeechContext.Critical: return GrammarWounded;
            case SpeechContext.Traversal: return GrammarTraversal;
            case SpeechContext.PingSeen: return GrammarPing;
            default: return GrammarIdle;
        }
    }

    /// <summary>
    /// Builds one utterance for the given context. Every call re-rolls the skeleton and every
    /// slot, then checks the anti-repeat history; on a collision it re-rolls (bounded) and, if
    /// still colliding, appends a contextual vocative drawn from the same lexicon.
    /// </summary>
    public static string Generate(SpeechContext ctx, int squadIndex, float healthFraction, string orderTag)
    {
        string[] grammar = GrammarFor(ctx);
        string line = string.Empty;

        for (int attempt = 0; attempt < 10; attempt++)
        {
            string skeleton = grammar[NextInt(grammar.Length)];
            line = Fill(skeleton, ctx, squadIndex, healthFraction, orderTag);
            if (!IsRecent(line))
            {
                Remember(line);
                s_generatedCount++;
                return line;
            }
            CollisionRetries++;
        }

        // Deterministic mutation: still procedural (a fresh draw from two more slots), never a
        // canned fallback sentence.
        string mutated = line + " — " + Pick(Oath) + ", " + Pick(Subject) + " " + Pick(Coda);
        Remember(mutated);
        s_generatedCount++;
        return mutated;
    }

    private static string Fill(string skeleton, SpeechContext ctx, int squadIndex, float healthFraction, string orderTag)
    {
        StringBuilder sb = new StringBuilder(96);
        int i = 0;
        while (i < skeleton.Length)
        {
            char c = skeleton[i];
            if (c != '{')
            {
                sb.Append(c);
                i++;
                continue;
            }
            int end = skeleton.IndexOf('}', i + 1);
            if (end < 0)
            {
                sb.Append(c);
                i++;
                continue;
            }
            string slot = skeleton.Substring(i + 1, end - i - 1);
            sb.Append(ResolveSlot(slot, ctx, squadIndex, healthFraction, orderTag));
            i = end + 1;
        }
        return sb.ToString();
    }

    private static string ResolveSlot(string slot, SpeechContext ctx, int squadIndex, float healthFraction, string orderTag)
    {
        switch (slot)
        {
            case "OATH": return Pick(Oath);
            case "SUBJECT":
                // Wounded / critical allies speak in the singular; a healthy squad speaks as a body.
                if ((ctx == SpeechContext.Wounded || ctx == SpeechContext.Critical) && NextInt(2) == 0)
                    return "TA";
                return Pick(Subject);
            case "VERB": return Pick(Verb);
            case "ADJ": return Pick(Adj);
            case "OBJECT": return Pick(Object);
            case "CODA":
                // The coda reacts to the health band, so the same grammar never reads the same way.
                if (healthFraction < 0.3f && NextInt(2) == 0) return "VAN CON DUNG DUOC";
                if (healthFraction < 0.6f && NextInt(3) == 0) return "CON MOT HOI THO";
                return Pick(Coda);
            case "ORDER_OBJECT":
                if (!string.IsNullOrEmpty(orderTag) && NextInt(3) == 0) return orderTag;
                return Pick(OrderObject);
            case "COMBAT_VERB": return Pick(CombatVerb);
            case "COMBAT_OBJECT": return Pick(CombatObject);
            case "WOUND_VERB": return Pick(WoundVerb);
            case "WOUND_OBJECT": return Pick(WoundObject);
            case "MOVE_VERB": return Pick(MoveVerb);
            case "MOVE_OBJECT": return Pick(MoveObject);
            case "SIGHT_VERB": return Pick(SightVerb);
            case "SIGHT_OBJECT": return Pick(SightObject);
            default: return string.Empty;
        }
    }
}
