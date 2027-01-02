using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  VillageGoals: das Dorf-Fenster (Taste F7, einstellbar unter "Sonstiges").
//
//  Zeigt fuer das naechste Dorf: Typ, Eigenheit, Stufe, Zufriedenheit (mit Trend), Fortschritt, Abwanderung,
//  was die naechste Stufe verlangt und was das Dorf JETZT braucht (konkrete naechste Schritte).
//  Darunter eine Uebersicht weiterer bekannter Doerfer. Beim Auf- oder Abstieg erscheint ein Hinweis.
//
//  Dieses Skript legt sich selbst an (kein Einrichten noetig).
// =====================================================================
public class VillageGoals : MonoBehaviour
{
    private bool open;
    private float refreshTimer;
    private VillagePlan shown;
    private VillageState shownState;
    private VillageEval eval;
    private readonly List<string> others = new List<string>();

    private string banner = "";
    private float bannerUntil;

    private GUIStyle boxStyle, titleStyle, textStyle, goodStyle, badStyle, bannerStyle;
    private int styleSize;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (FindObjectOfType<VillageGoals>() != null)
            return;

        GameObject go = new GameObject("VillageGoals");
        go.AddComponent<VillageGoals>();
        DontDestroyOnLoad(go);
    }

    private void OnEnable()
    {
        VillageGrowth.LevelChanged += OnLevelChanged;
    }

    private void OnDisable()
    {
        VillageGrowth.LevelChanged -= OnLevelChanged;
    }

    private void OnLevelChanged(VillagePlan plan, int level, bool up)
    {
        banner = Loc.T(up ? "vg.up" : "vg.down", plan.name, level);
        bannerUntil = Time.unscaledTime + 7f;
    }

    private void Update()
    {
        if (SettingsMenu.IsOpen || Cursor.lockState != CursorLockMode.Locked)
        {
            if (open && SettingsMenu.IsOpen)
                open = false;
        }
        else if (GameInput.Pressed(GameAction.Villages, KeyCode.F7))
        {
            open = !open;
            refreshTimer = 0f;
        }

        if (!open)
            return;

        refreshTimer -= Time.unscaledDeltaTime;

        if (refreshTimer <= 0f)
        {
            refreshTimer = 0.5f;
            Refresh();
        }
    }

    private void Refresh()
    {
        shown = null;
        eval = null;
        others.Clear();

        VillageSystem sys = VillageSystem.Instance;
        Camera cam = Camera.main;

        if (sys == null || cam == null)
            return;

        Vector3 pos = cam.transform.position;
        List<KeyValuePair<float, VillagePlan>> sorted = new List<KeyValuePair<float, VillagePlan>>();

        foreach (VillagePlan plan in sys.KnownVillages)
        {
            Vector3 d = plan.center - pos;
            d.y = 0f;
            sorted.Add(new KeyValuePair<float, VillagePlan>(d.magnitude, plan));
        }

        sorted.Sort((a, b) => a.Key.CompareTo(b.Key));

        if (sorted.Count == 0 || sorted[0].Key > 400f)
            return;

        shown = sorted[0].Value;
        shownState = sys.GetState(shown);
        eval = VillageGrowth.Evaluate(sys, shown, shownState);

        for (int i = 1; i < sorted.Count && others.Count < 5; i++)
        {
            VillagePlan p = sorted[i].Value;
            VillageState st = sys.GetState(p);
            string arrow = st.trend > 0 ? "^" : (st.trend < 0 ? "v" : "-");
            others.Add(Loc.T("vg.row", p.name, Mathf.Max(1, st.level), Mathf.RoundToInt(st.satisfaction), arrow) +
                       "  (" + sorted[i].Key.ToString("F0") + " m)");
        }
    }

    private void MakeStyles()
    {
        int size = Mathf.Max(13, Screen.height / 55);

        if (boxStyle != null && size == styleSize)
            return;

        styleSize = size;

        boxStyle = new GUIStyle(GUI.skin.box);
        boxStyle.alignment = TextAnchor.UpperLeft;

        titleStyle = new GUIStyle(GUI.skin.label);
        titleStyle.fontSize = size + 4;
        titleStyle.fontStyle = FontStyle.Bold;
        titleStyle.normal.textColor = Color.white;

        textStyle = new GUIStyle(GUI.skin.label);
        textStyle.fontSize = size;
        textStyle.wordWrap = true;
        textStyle.normal.textColor = Color.white;

        goodStyle = new GUIStyle(textStyle);
        goodStyle.normal.textColor = new Color(0.55f, 0.95f, 0.55f);

        badStyle = new GUIStyle(textStyle);
        badStyle.normal.textColor = new Color(1f, 0.7f, 0.45f);

        bannerStyle = new GUIStyle(GUI.skin.box);
        bannerStyle.fontSize = size + 3;
        bannerStyle.alignment = TextAnchor.MiddleCenter;
        bannerStyle.normal.textColor = Color.white;
    }

    private static string Bar(float value01)
    {
        int n = 12;
        int filled = Mathf.Clamp(Mathf.RoundToInt(value01 * n), 0, n);
        return new string('#', filled) + new string('.', n - filled);
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint && Event.current.type != EventType.Layout)
            return;

        MakeStyles();

        if (Time.unscaledTime < bannerUntil)
            GUI.Box(new Rect(Screen.width * 0.5f - 300f, 70f, 600f, 44f), banner, bannerStyle);

        if (!open)
            return;

        float w = Mathf.Min(520f, Screen.width * 0.45f);
        Rect area = new Rect(20f, 60f, w, Screen.height - 120f);
        GUI.Box(area, GUIContent.none, boxStyle);
        GUILayout.BeginArea(new Rect(area.x + 12f, area.y + 8f, area.width - 24f, area.height - 16f));

        GUILayout.Label(Loc.T("vg.title"), titleStyle);

        if (shown == null || shownState == null || eval == null)
        {
            GUILayout.Label(Loc.T("vg.none"), textStyle);
            GUILayout.Label(Loc.T("vg.close", GameInput.Hint(GameAction.Villages, KeyCode.F7)), textStyle);
            GUILayout.EndArea();
            return;
        }

        VillageSystem sys = VillageSystem.Instance;
        VillageEval e = eval;
        int level = Mathf.Max(1, shownState.level);
        VillageType type = VillageGrowth.TypeOf(shown);
        VillageTrait trait = VillageGrowth.TraitOf(shown);

        GUILayout.Label(shown.name + "  -  " + Loc.T("vg.type." + (int)type), titleStyle);
        GUILayout.Label(Loc.T("vg.trait", Loc.T("vg.trait." + (int)trait), Loc.T("vg.trait.desc." + (int)trait)), textStyle);
        GUILayout.Label(Loc.T("vg.level", level, e.maxLevel), textStyle);

        string trend = Loc.T(shownState.trend > 0 ? "vg.trend.up" : (shownState.trend < 0 ? "vg.trend.down" : "vg.trend.flat"));
        GUILayout.Label(Loc.T("vg.sat", Mathf.RoundToInt(shownState.satisfaction), trend) + "   " + Bar(shownState.satisfaction / 100f), textStyle);

        if (level < e.maxLevel)
        {
            float need = sys.LevelProgressNeeded(level);
            GUILayout.Label(Loc.T("vg.progress", Mathf.RoundToInt(100f * Mathf.Clamp01(shownState.progress / need))) +
                            "   " + Bar(shownState.progress / need), textStyle);
        }

        if (shownState.decline > 0.5f)
            GUILayout.Label(Loc.T("vg.decline", Mathf.RoundToInt(100f * Mathf.Clamp01(shownState.decline / sys.declineNeeded))), badStyle);

        GUILayout.Space(6f);

        // Bedingungen.
        GUILayout.Label(Loc.T("vg.cond.goods", Mathf.RoundToInt(e.goods * 100f)), e.goods >= 0.8f ? goodStyle : badStyle);

        if (level >= 2)
            GUILayout.Label(Loc.T("vg.cond.power", e.housesPowered, e.housesTotal), e.power >= 0.99f ? goodStyle : badStyle);

        if (e.hasMined)
            GUILayout.Label(Loc.T("vg.cond.res", Mathf.RoundToInt(e.resources * 100f)), e.resources >= 0.3f ? goodStyle : badStyle);

        GUILayout.Label(Loc.T("vg.cond.rep", Mathf.RoundToInt(shownState.reputation)), textStyle);

        GUILayout.Space(6f);

        // Naechste Stufe.
        if (level >= e.maxLevel)
        {
            GUILayout.Label(Loc.T("vg.max"), textStyle);
        }
        else
        {
            GUILayout.Label(Loc.T("vg.next"), textStyle);
            GUILayout.Label("  " + Loc.T("vg.ms." + Mathf.Min(level + 1, 5), Mathf.RoundToInt(e.powerFraction * 100f), Mathf.RoundToInt(shownState.reputation)),
                e.milestoneMet ? goodStyle : badStyle);
        }

        GUILayout.Space(6f);

        // Konkrete naechste Schritte.
        GUILayout.Label(Loc.T("vg.todo.title"), titleStyle);
        bool anything = false;

        if (shown.needs != null)
        {
            foreach (string g in shown.needs)
            {
                float v;
                shownState.stock.TryGetValue(g, out v);

                if (v < sys.stockCapacity * 0.3f)
                {
                    GUILayout.Label("- " + Loc.T("vg.todo.good", g, Mathf.RoundToInt(v), Mathf.RoundToInt(sys.stockCapacity)), textStyle);
                    anything = true;
                }
            }
        }

        if (level >= 2 && e.power < 0.99f)
        {
            GUILayout.Label("- " + Loc.T("vg.todo.power", e.housesPowered, e.housesTotal), textStyle);
            anything = true;
        }

        if (e.hasMined && e.resourcesDepleted)
        {
            GUILayout.Label("- " + Loc.T("vg.todo.depleted"), badStyle);
            anything = true;
        }

        if (shown.isOutpost)
        {
            GUILayout.Label("- " + Loc.T("vg.todo.outpost"), textStyle);
            anything = true;
        }
        else if (!shown.hasStop)
        {
            GUILayout.Label("- " + Loc.T("vg.todo.nostation"), textStyle);
            anything = true;
        }

        if (!anything)
            GUILayout.Label(Loc.T("vg.todo.ok"), goodStyle);

        if (others.Count > 0)
        {
            GUILayout.Space(8f);
            GUILayout.Label(Loc.T("vg.others"), titleStyle);

            foreach (string line in others)
                GUILayout.Label(line, textStyle);
        }

        GUILayout.FlexibleSpace();
        GUILayout.Label(Loc.T("vg.close", GameInput.Hint(GameAction.Villages, KeyCode.F7)), textStyle);
        GUILayout.EndArea();
    }
}