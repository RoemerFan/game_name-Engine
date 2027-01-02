using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// =====================================================================
//  PlotSystem: Grundstuecke. Gebaut werden darf nur auf EIGENEM Land (oder in der freien Wildnis).
//
//  So funktioniert es:
//   - Rund um jedes Dorf ist das Land in Grundstuecke aufgeteilt. Je weiter vom Dorf entfernt, desto GROESSER
//     sind sie (Ringe: im Dorfradius kleine Parzellen, weiter draussen grosse Flaechen). Die Teilung ergibt sich
//     rein aus der Position (kein Speichern noetig); gespeichert werden nur die Grundstuecke, die dir gehoeren.
//   - DORFGELAENDE (Haeuser, Strassen, Bahnhof, Minenstation) ist nicht verkaeuflich: Dort kann man nicht bauen.
//   - Weit weg von allen Doerfern (siehe "Wildnis ab") ist das Land frei: Dort darf jeder bauen.
//   - Rund um den Startpunkt des Spielers gehoert dir das Land am Anfang schon (Startgelaende).
//   - Im Baumodus: Zielt die Vorschau auf Land, das noch dem Dorf gehoert, wird sie rot und unten steht der Preis.
//     Mit der Taste "Grundstueck kaufen" (Standard F6) kaufst du alle noetigen Grundstuecke unter dem Bauteil.
//   - Der Preis haengt ab von Flaeche, Entfernung zum Dorf (Ring), Stufe des Dorfes, deinem Ansehen dort
//     und davon, ob ein Vorkommen (Kohle, Erz) an der Oberflaeche zu sehen ist (teurer; verborgene Vorkommen zaehlen nicht).
//   - Deine Grundstuecke werden im Baumodus als gruene Umrisse gezeigt, kaufbare in Gelb.
//
//  Fuer das Wachstum der Doerfer: PlotSystem.IsPlayerLand(...) sagt, ob ein Bereich dem Spieler gehoert.
//
//  EINRICHTEN: Nichts noetig, das Skript legt sich selbst an. Zum Einstellen kann man es als leeres
//  Objekt "PlotSystem" in die Szene legen und die Werte im Inspector aendern.
//  Hinweis Mehrspieler: Kaeufe und Pruefung gelten bisher pro Rechner (noch nicht zwischen Spielern abgeglichen).
// =====================================================================
public enum PlotStatus { Wild, Reserved, Owned, ForSale }

public class PlotRef
{
    public string key;
    public int ring;
    public Vector2 min;
    public float size;
    public float price;
    public VillagePlan village;

    public float Area { get { return size * size; } }
}

public class PlotCheck
{
    public bool blocked;
    public bool reserved;                 // steht auf Dorfgelaende (nicht kaeuflich)
    public bool powerAllowed;             // erlaubt wegen eines offenen Elektrifizierungs-Auftrags
    public List<PlotRef> toBuy = new List<PlotRef>();
    public float totalPrice;
    public VillagePlan village;
}

public class PlotSystem : MonoBehaviour
{
    [Header("Allgemein")]
    public bool enablePlots = true;

    [Tooltip("Ab dieser Entfernung (Meter) vom Dorfrand ist Wildnis: Dort darf jeder frei bauen.")]
    [Min(50f)] public float wildernessDistance = 900f;

    [Tooltip("An: Rund um den Startpunkt gehoert dir das Land schon am Anfang. Aus: Du musst auch dort kaufen.")]
    public bool ownStartLand = true;

    [Tooltip("Radius des Startgelaendes in Metern (nur wenn 'Own Start Land' an ist).")]
    [Min(0f)] public float freeStartRadius = 90f;

    [Tooltip("Beim Verkauf bekommst du diesen Anteil des aktuellen Preises (0,6 = 60 %).")]
    [Range(0f, 1f)] public float sellRefund = 0.6f;

    [Header("Ringe (vom Dorfrand nach aussen)")]
    [Tooltip("Bis zu dieser Entfernung (Meter) vom Dorfrand gilt der jeweilige Ring. Ring 0 = innerhalb des Dorfradius.")]
    public float[] ringEnd = { 0f, 150f, 450f, 900f };
    [Tooltip("Kantenlaenge eines Grundstuecks (Meter) je Ring.")]
    public float[] ringCellSize = { 20f, 40f, 80f, 160f };
    [Tooltip("Preis pro Quadratmeter je Ring.")]
    public float[] ringPricePerM2 = { 0.25f, 0.1f, 0.03f, 0.01f };

    [Header("Preis")]
    [Tooltip("Aufschlag pro Dorfstufe ueber 1 (0,15 = +15 % je Stufe).")]
    [Min(0f)] public float levelSurcharge = 0.15f;
    [Tooltip("Ansehen im Dorf gibt bis zu diesen Rabatt (0,2 = 20 % bei Ansehen 100).")]
    [Range(0f, 0.5f)] public float maxReputationDiscount = 0.2f;
    [Tooltip("Aufschlag je SICHTBAREM Vorkommen (an der Oberflaeche) auf dem Grundstueck (bis 3). 1 = +100 % je Vorkommen.")]
    [Min(0f)] public float depositSurcharge = 1f;
    [Tooltip("Mindestpreis eines Grundstuecks.")]
    [Min(0f)] public float minPrice = 5f;

    [Header("Darstellung")]
    public Color ownedColor = new Color(0.3f, 1f, 0.4f, 1f);
    public Color saleColor = new Color(1f, 0.85f, 0.2f, 1f);
    [Tooltip("So weit (Meter) werden eigene Grundstuecke als Umriss gezeigt.")]
    [Min(10f)] public float outlineRange = 200f;

    // ---------- Zustand ----------

    private static PlotSystem instance;
    private static readonly HashSet<string> owned = new HashSet<string>();

    private readonly List<VillagePlan> nearVillages = new List<VillagePlan>();
    private Vector3 nearCenter = new Vector3(1e9f, 0f, 1e9f);
    private float nearTimer;
    private readonly Dictionary<string, float> priceCache = new Dictionary<string, float>();

    // Ergebnis der letzten Pruefung der Bauvorschau (null = nichts im Bau).
    public static PlotCheck Current { get; private set; }

    public static PlotSystem Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindObjectOfType<PlotSystem>();

                if (instance == null)
                    instance = new GameObject("PlotSystem").AddComponent<PlotSystem>();
            }

            return instance;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnStart()
    {
        instance = null;
        owned.Clear();
        Current = null;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
    }

    // ---------- Oeffentliche Abfragen ----------

    // Beruehrt der Bereich (Kreis auf dem Boden) Land, das dem Spieler gehoert? Dann darf das Dorf dort nicht bauen.
    public static bool IsPlayerLand(Vector3 center, float radius)
    {
        if (!Instance.enablePlots)
            return false;

        Instance.RefreshNear(false);

        for (int i = 0; i < 5; i++)
        {
            Vector3 p = center;

            if (i > 0)
            {
                float a = (i - 1) * Mathf.PI * 0.5f;
                p += new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
            }

            PlotRef plot;

            if (Instance.Classify(p, out plot) == PlotStatus.Owned && plot != null)
                return true;
        }

        return false;
    }

    // Prueft eine Bauflaeche (Mitte, Drehung, halbe Masse) gegen die Grundstuecke.
    // powerInfra = das Bauteil gehoert zum Stromnetz (Mast, Trafo, Inline-Geraet ...): Solange das Dorf einen
    // offenen Elektrifizierungs-Auftrag hat, darf es im Dorf auch auf Dorf- und fremdem Land stehen.
    public static PlotCheck Check(Vector3 center, Quaternion rotation, Vector3 extents, bool powerInfra = false)
    {
        PlotCheck result = new PlotCheck();
        PlotSystem s = Instance;

        if (!s.enablePlots)
            return result;

        s.RefreshNear(false);
        HashSet<string> seen = new HashSet<string>();

        for (int ix = -1; ix <= 1; ix++)
        {
            for (int iz = -1; iz <= 1; iz++)
            {
                Vector3 local = new Vector3(ix * extents.x, 0f, iz * extents.z);
                Vector3 p = center + rotation * local;
                PlotRef plot;
                PlotStatus st = s.Classify(p, out plot);

                if ((st == PlotStatus.Reserved || st == PlotStatus.ForSale) && powerInfra && s.lastVillage != null &&
                    VillagePowerSystem.OpenOffers(s.lastVillage.id) > 0)
                {
                    result.powerAllowed = true;
                }
                else if (st == PlotStatus.Reserved)
                {
                    result.reserved = true;
                    result.blocked = true;
                }
                else if (st == PlotStatus.ForSale && plot != null && seen.Add(plot.key))
                {
                    result.toBuy.Add(plot);
                    result.totalPrice += plot.price;
                    result.village = plot.village;
                    result.blocked = true;
                }
            }
        }

        return result;
    }

    // Vom BuildingSystem jeden Frame aufgerufen (null = nichts im Bau).
    public static void SetCurrent(PlotCheck check)
    {
        Current = check;
    }

    // ---------- Einordnung eines Punktes ----------

    private void RefreshNear(bool force)
    {
        VillageSystem vs = VillageSystem.Instance;
        Camera cam = Camera.main;

        if (vs == null || cam == null)
            return;

        Vector3 pos = cam.transform.position;
        Vector3 d = pos - nearCenter;
        d.y = 0f;

        if (!force && d.magnitude < 60f && Time.unscaledTime < nearTimer)
            return;

        nearTimer = Time.unscaledTime + 3f;
        nearCenter = pos;
        nearVillages.Clear();
        nearVillages.AddRange(vs.FindVillagesAround(pos, wildernessDistance + 600f));
    }

    private int RingOf(float distFromEdge)
    {
        if (distFromEdge <= 0f)
            return 0;

        for (int i = 1; i < ringEnd.Length; i++)
        {
            if (distFromEdge < ringEnd[i])
                return i;
        }

        return -1;
    }

    private VillagePlan lastVillage;   // Dorf, zu dem der zuletzt eingeordnete Punkt gehoert

    private PlotStatus Classify(Vector3 p, out PlotRef plot)
    {
        plot = null;
        lastVillage = null;

        VillagePlan best = null;
        float bestDist = float.MaxValue;

        foreach (VillagePlan plan in nearVillages)
        {
            Vector3 dv = plan.center - p;
            dv.y = 0f;
            float dist = dv.magnitude - plan.radius;

            if (dist < bestDist)
            {
                bestDist = dist;
                best = plan;
            }

            // Dorfgelaende (Haeuser, Strassen, Bahnhof ...) ist nicht verkaeuflich.
            if (dv.magnitude <= plan.radius + 25f && InsideVillagePart(plan, p))
            {
                lastVillage = plan;
                return PlotStatus.Reserved;
            }
        }

        lastVillage = best;

        if (best == null)
            return PlotStatus.Wild;

        int ring = RingOf(bestDist);

        if (ring < 0 || ring >= ringCellSize.Length)
            return PlotStatus.Wild;

        float size = Mathf.Max(5f, ringCellSize[ring]);
        int ix = Mathf.FloorToInt(p.x / size);
        int iz = Mathf.FloorToInt(p.z / size);

        plot = new PlotRef();
        plot.ring = ring;
        plot.size = size;
        plot.min = new Vector2(ix * size, iz * size);
        plot.village = best;
        plot.key = ring.ToString(CultureInfo.InvariantCulture) + ":" + ix + ":" + iz;

        if (owned.Contains(plot.key) || InFreeStart(p))
            return PlotStatus.Owned;

        plot.price = PriceOf(plot);
        return PlotStatus.ForSale;
    }

    private bool InFreeStart(Vector3 p)
    {
        if (!ownStartLand || freeStartRadius <= 0f)
            return false;

        VillageSystem vs = VillageSystem.Instance;
        Vector3 start;

        if (vs == null || !vs.TryGetStartPoint(out start))
            return false;

        start.y = p.y;
        return Vector3.Distance(start, p) <= freeStartRadius;
    }

    private static bool InsideVillagePart(VillagePlan plan, Vector3 p)
    {
        foreach (VillagePart part in plan.parts)
        {
            if (part.type == VillageSystem.PartSign || part.type == VillageSystem.PartBoard)
                continue;

            // Abgerissene Haeuser sind wieder freies Land (Baustellen bleiben Dorfgelaende).
            if (part.removed)
                continue;

            Vector3 l = Quaternion.Euler(0f, -part.yaw, 0f) * (p - part.pos);

            if (Mathf.Abs(l.x) <= part.size.x * 0.5f + 1.5f && Mathf.Abs(l.z) <= part.size.y * 0.5f + 1.5f)
                return true;
        }

        return false;
    }

    private float PriceOf(PlotRef plot)
    {
        float cached;

        if (priceCache.TryGetValue(plot.key, out cached))
            return cached;

        float perM2 = ringPricePerM2[Mathf.Clamp(plot.ring, 0, ringPricePerM2.Length - 1)];
        float price = plot.Area * perM2;

        VillageSystem vs = VillageSystem.Instance;
        VillageState st = vs != null ? vs.GetState(plot.village) : null;

        if (st != null)
        {
            price *= 1f + levelSurcharge * Mathf.Max(0, st.level - 1);
            price *= 1f - maxReputationDiscount * Mathf.Clamp01(st.reputation / 100f);
        }

        // Vorkommen unter dem Grundstueck machen es teurer.
        VoxelWorld world = VoxelWorld.Instance;

        if (world != null && depositSurcharge > 0f)
        {
            Vector3 c = new Vector3(plot.min.x + plot.size * 0.5f, plot.village.center.y, plot.min.y + plot.size * 0.5f);
            int count = 0;

            // Nur Vorkommen, die man an der Oberflaeche schon sieht, machen das Land teurer.
            foreach (Deposit d in world.FindDeposits(c, plot.size * 0.6f, null))
            {
                if (d.outcrops)
                    count++;
            }

            price *= 1f + depositSurcharge * Mathf.Min(3, count);
        }

        price = Mathf.Max(minPrice, Mathf.Round(price));
        priceCache[plot.key] = price;
        return price;
    }

    // ---------- Kaufen ----------

    // Grundbuch-Modus: Land kaufen und verkaufen, ohne etwas zu bauen.
    private bool plotMode;
    private PlotStatus aimedStatus;
    private PlotRef aimedPlot;
    private float aimTimer;

    public static bool PlotModeActive { get { return instance != null && instance.plotMode; } }

    private void Update()
    {
        bool free = Cursor.lockState == CursorLockMode.Locked && !SettingsMenu.IsOpen;

        if (free && GameInput.Pressed(GameAction.PlotMode, KeyCode.F6))
        {
            plotMode = !plotMode;
            aimTimer = 0f;
        }

        if (SettingsMenu.IsOpen)
            plotMode = false;

        if (plotMode)
            UpdatePlotMode(free);

        // Im Baumodus: Grundstuecke unter der Vorschau kaufen.
        if (Current == null || !Current.blocked || Current.reserved || Current.toBuy.Count == 0)
            return;

        if (!free || !GameInput.Pressed(GameAction.BuyPlot, KeyCode.Return))
            return;

        BuyPlots(Current.toBuy, Current.totalPrice);
        Current = null;
    }

    private void BuyPlots(List<PlotRef> plots, float total)
    {
        if (!PlayerWallet.TrySpend(total))
        {
            Say(Loc.T("plot.nomoney", Mathf.RoundToInt(total)));
            return;
        }

        foreach (PlotRef p in plots)
        {
            owned.Add(p.key);
            priceCache.Remove(p.key);
        }

        Say(Loc.T("plot.bought", plots.Count, Mathf.RoundToInt(total)));
    }

    private void Say(string text)
    {
        message = text;
        messageUntil = Time.unscaledTime + 3f;
    }

    private void UpdatePlotMode(bool free)
    {
        aimTimer -= Time.unscaledDeltaTime;

        if (aimTimer <= 0f)
        {
            aimTimer = 0.1f;
            aimedPlot = null;
            aimedStatus = PlotStatus.Wild;

            Camera cam = Camera.main;
            RaycastHit hit;

            if (cam != null && Physics.Raycast(cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)), out hit, 300f, ~0, QueryTriggerInteraction.Ignore))
            {
                RefreshNear(false);
                aimedStatus = Classify(hit.point, out aimedPlot);
            }
        }

        if (!free || aimedPlot == null)
            return;

        if (aimedStatus == PlotStatus.ForSale && GameInput.Pressed(GameAction.BuyPlot, KeyCode.Return))
        {
            List<PlotRef> one = new List<PlotRef>();
            one.Add(aimedPlot);
            BuyPlots(one, aimedPlot.price);
            aimTimer = 0f;
        }
        else if (aimedStatus == PlotStatus.Owned && GameInput.Pressed(GameAction.SellPlot, KeyCode.Delete))
        {
            SellAimed();
        }
    }

    private float SellValue(PlotRef plot)
    {
        return Mathf.Round(PriceOf(plot) * sellRefund);
    }

    private void SellAimed()
    {
        PlotRef p = aimedPlot;

        if (!owned.Contains(p.key))
        {
            Say(Loc.T("plot.sell.start"));
            return;
        }

        if (IsBuiltOn(p))
        {
            Say(Loc.T("plot.sell.built"));
            return;
        }

        float value = SellValue(p);
        owned.Remove(p.key);
        PlayerWallet.Add(value);
        Say(Loc.T("plot.sold", Mathf.RoundToInt(value)));
        aimTimer = 0f;
    }

    // Steht auf dem Grundstueck etwas vom Spieler (Maschine, Bauteil)? Dann kann man es nicht verkaufen.
    private bool IsBuiltOn(PlotRef p)
    {
        Vector3 center = new Vector3(p.min.x + p.size * 0.5f, 0f, p.min.y + p.size * 0.5f);
        VoxelWorld world = VoxelWorld.Instance;

        if (p.village != null)
            center.y = p.village.center.y;

        int layer = LayerMask.NameToLayer("Machines");

        if (layer >= 0)
        {
            Collider[] hits = Physics.OverlapBox(center, new Vector3(p.size * 0.5f, 300f, p.size * 0.5f),
                Quaternion.identity, 1 << layer, QueryTriggerInteraction.Ignore);

            if (hits.Length > 0)
                return true;
        }

        foreach (BuildPiece piece in FindObjectsOfType<BuildPiece>())
        {
            Vector3 q = piece.transform.position;

            if (q.x >= p.min.x && q.x <= p.min.x + p.size && q.z >= p.min.y && q.z <= p.min.y + p.size)
                return true;
        }

        return false;
    }

    // ---------- Anzeige ----------

    private string message = "";
    private float messageUntil;
    private GUIStyle hudStyle;

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint)
            return;

        string text = null;

        if (Time.unscaledTime < messageUntil)
        {
            text = message;
        }
        else if (plotMode)
        {
            text = PlotModeText();
        }
        else if (Current != null && Current.powerAllowed && !Current.blocked)
        {
            text = Loc.T("plot.power");
        }
        else if (Current != null && Current.blocked)
        {
            if (Current.reserved)
                text = Loc.T("plot.reserved");
            else
            {
                float area = 0f;

                foreach (PlotRef p in Current.toBuy)
                    area += p.Area;

                text = Loc.T("plot.buy", Current.village != null ? Current.village.name : "", Mathf.RoundToInt(area),
                    Mathf.RoundToInt(Current.totalPrice), GameInput.Hint(GameAction.BuyPlot, KeyCode.Return));
            }
        }

        if (string.IsNullOrEmpty(text))
            return;

        if (hudStyle == null)
        {
            hudStyle = new GUIStyle(GUI.skin.box);
            hudStyle.alignment = TextAnchor.MiddleCenter;
            hudStyle.normal.textColor = Color.white;
        }

        hudStyle.fontSize = Mathf.Max(14, Screen.height / 45);
        GUI.Box(new Rect(Screen.width * 0.5f - 330f, Screen.height - 150f, 660f, 68f), text, hudStyle);
    }

    private string PlotModeText()
    {
        string head = Loc.T("plot.mode", GameInput.Hint(GameAction.PlotMode, KeyCode.F6));

        if (aimedPlot == null)
        {
            if (aimedStatus == PlotStatus.Reserved)
                return head + "\n" + Loc.T("plot.reserved");

            return head + "\n" + Loc.T("plot.wild");
        }

        int area = Mathf.RoundToInt(aimedPlot.Area);

        if (aimedStatus == PlotStatus.ForSale)
            return head + "\n" + Loc.T("plot.buy", aimedPlot.village != null ? aimedPlot.village.name : "", area,
                Mathf.RoundToInt(aimedPlot.price), GameInput.Hint(GameAction.BuyPlot, KeyCode.Return));

        if (aimedStatus == PlotStatus.Owned)
        {
            if (!owned.Contains(aimedPlot.key))
                return head + "\n" + Loc.T("plot.startland", area);

            return head + "\n" + Loc.T("plot.owned", area, Mathf.RoundToInt(SellValue(aimedPlot)),
                GameInput.Hint(GameAction.SellPlot, KeyCode.Delete));
        }

        return head;
    }

    // ---------- Umrisse auf dem Boden ----------

    private Material lineMaterial;
    private readonly Dictionary<string, Vector3[]> outlines = new Dictionary<string, Vector3[]>();
    private readonly Dictionary<string, float> outlineTime = new Dictionary<string, float>();

    private void OnRenderObject()
    {
        if (!enablePlots || Camera.current != Camera.main || !(BuildingSystem.IsBuildingActive || plotMode))
            return;

        Camera cam = Camera.main;

        if (lineMaterial == null)
        {
            Shader sh = Shader.Find("Hidden/Internal-Colored");

            if (sh == null)
                return;

            lineMaterial = new Material(sh);
            lineMaterial.hideFlags = HideFlags.HideAndDontSave;
            lineMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            lineMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            lineMaterial.SetInt("_Cull", 0);
            lineMaterial.SetInt("_ZWrite", 0);
        }

        lineMaterial.SetPass(0);
        GL.PushMatrix();
        GL.Begin(GL.LINES);

        Vector3 pos = cam.transform.position;
        int drawn = 0;

        // Eigene Grundstuecke in der Naehe.
        foreach (string key in owned)
        {
            if (drawn >= 24)
                break;

            PlotRef p = ParseKey(key);

            if (p == null)
                continue;

            Vector3 c = new Vector3(p.min.x + p.size * 0.5f, pos.y, p.min.y + p.size * 0.5f);
            Vector3 d = c - pos;
            d.y = 0f;

            if (d.magnitude > outlineRange + p.size)
                continue;

            DrawOutline(p, ownedColor, pos.y);
            drawn++;
        }

        // Kaufbare Grundstuecke unter der Vorschau.
        if (Current != null)
        {
            foreach (PlotRef p in Current.toBuy)
                DrawOutline(p, saleColor, pos.y);
        }

        // Das anvisierte Grundstueck im Grundbuch-Modus.
        if (plotMode && aimedPlot != null)
            DrawOutline(aimedPlot, aimedStatus == PlotStatus.ForSale ? saleColor : Color.white, pos.y);

        GL.End();
        GL.PopMatrix();
    }

    private PlotRef ParseKey(string key)
    {
        string[] t = key.Split(':');
        int ring, ix, iz;

        if (t.Length != 3 || !int.TryParse(t[0], out ring) || !int.TryParse(t[1], out ix) || !int.TryParse(t[2], out iz))
            return null;

        if (ring < 0 || ring >= ringCellSize.Length)
            return null;

        PlotRef p = new PlotRef();
        p.key = key;
        p.ring = ring;
        p.size = Mathf.Max(5f, ringCellSize[ring]);
        p.min = new Vector2(ix * p.size, iz * p.size);
        return p;
    }

    private void DrawOutline(PlotRef p, Color color, float fallbackY)
    {
        Vector3[] pts;
        float t;

        if (!outlines.TryGetValue(p.key, out pts) || !outlineTime.TryGetValue(p.key, out t) || Time.unscaledTime - t > 3f)
        {
            pts = BuildOutline(p, fallbackY);
            outlines[p.key] = pts;
            outlineTime[p.key] = Time.unscaledTime;
        }

        GL.Color(color);

        for (int i = 0; i < pts.Length; i++)
        {
            Vector3 a = pts[i];
            Vector3 b = pts[(i + 1) % pts.Length];
            GL.Vertex(a);
            GL.Vertex(b);
        }
    }

    // Umriss des Grundstuecks, auf das Gelaende gelegt (alle paar Meter ein Punkt).
    private Vector3[] BuildOutline(PlotRef p, float fallbackY)
    {
        float step = Mathf.Max(2f, p.size / 12f);
        int n = Mathf.Max(1, Mathf.RoundToInt(p.size / step));
        List<Vector3> list = new List<Vector3>();
        float lastY = fallbackY;

        for (int side = 0; side < 4; side++)
        {
            for (int i = 0; i < n; i++)
            {
                float f = (float)i / n * p.size;
                float x, z;

                switch (side)
                {
                    case 0: x = p.min.x + f; z = p.min.y; break;
                    case 1: x = p.min.x + p.size; z = p.min.y + f; break;
                    case 2: x = p.min.x + p.size - f; z = p.min.y + p.size; break;
                    default: x = p.min.x; z = p.min.y + p.size - f; break;
                }

                RaycastHit hit;

                if (Physics.Raycast(new Vector3(x, lastY + 200f, z), Vector3.down, out hit, 600f, ~0, QueryTriggerInteraction.Ignore))
                    lastY = hit.point.y;

                list.Add(new Vector3(x, lastY + 0.2f, z));
            }
        }

        return list.ToArray();
    }

    // ---------- Speichern ----------

    public static void Save(StateBag bag)
    {
        bag.SetString("plots", string.Join(";", new List<string>(owned).ToArray()));
    }

    public static void Load(StateBag bag)
    {
        owned.Clear();

        if (bag == null)
            return;

        string s = bag.GetString("plots", "");

        if (string.IsNullOrEmpty(s))
            return;

        foreach (string key in s.Split(';'))
        {
            if (key.Length > 0)
                owned.Add(key);
        }
    }
}