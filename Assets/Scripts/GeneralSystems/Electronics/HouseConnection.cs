using System.Collections.Generic;
using UnityEngine;

// Stromanschluss eines Dorfgebaeudes. Wird von VillageSystem an jedes passende Gebaeude gehaengt
// (Haeuser, Laeden, Scheunen, Rathaus, Fabriken). Das Gebaeude bekommt einen kleinen Anschlusskasten mit
// einer Strom-Steckdose (Platzhalter, entsteht zur Laufzeit), an die du ein normales Kabel steckst
// (z. B. von einem Trafo-Ortsnetz oder einem Mast-Anschluss).
//
// Ablauf:
//  1. Das Dorf hat genug Wohlstand fuer die naechste Ausbaustufe: Das Gebaeude meldet einen AUFTRAG an
//     (Anzeige beim Anschlusskasten, wenn du in der Naehe bist): Leistung, Zeitpunkt, Praemie.
//  2. Du schliesst es per Kabel an ein Netz mit Erzeuger an.
//  3. Ab dem abgemachten Zeitpunkt (und eine kurze Frist danach) wird geprueft, ob Strom ankommt.
//     Ja: Praemie, das Gebaeude ist jetzt Kunde und zahlt laufend pro kWh. Nein: Ansehen sinkt, spaeter neuer Versuch.
//  4. Spaeter folgen weitere Ausbaustufen (mehr Geraete = mehr Bedarf).
//  5. Faellt das Netz aus, murren die Kunden: Das Ansehen sinkt.
//
// Der Auftrag wird nur geprueft, solange das Gebaeude geladen ist (du in der Naehe bist).
public class HouseConnection : MonoBehaviour, IPowerConsumer
{
    // Ausbaustufen pro Gebaeudetyp: kumulierter Bedarf in kW und noetiger Wohlstand.
    private class Profile
    {
        public float[] kw;
        public float[] wealth;
        public int importance;
        public bool nightLoad;   // Betrieb auch nachts (Fabrik), sonst Lichtkurve (abends mehr)
    }

    private static readonly Dictionary<string, Profile> profiles = new Dictionary<string, Profile>
    {
        { "House",    new Profile { kw = new[] { 0.15f, 0.6f, 1.8f },  wealth = new[] { 10f, 30f, 55f }, importance = 1 } },
        { "BigHouse", new Profile { kw = new[] { 0.25f, 1.0f, 2.8f },  wealth = new[] { 12f, 32f, 58f }, importance = 1 } },
        { "Shop",     new Profile { kw = new[] { 0.3f, 1.2f, 3.0f },   wealth = new[] { 15f, 35f, 60f }, importance = 2 } },
        { "Barn",     new Profile { kw = new[] { 0.1f, 1.5f },         wealth = new[] { 20f, 40f },       importance = 2 } },
        { "TownHall", new Profile { kw = new[] { 0.4f, 1.5f },         wealth = new[] { 15f, 35f },       importance = 3 } },
        { "Factory",  new Profile { kw = new[] { 3f, 10f, 25f },       wealth = new[] { 30f, 50f, 75f },  importance = 4, nightLoad = true } }
    };

    public static bool Supports(string typeName)
    {
        return typeName != null && profiles.ContainsKey(typeName);
    }

    private VillagePlan plan;
    private string typeName;
    private string key;
    private Profile profile;
    private PowerRecord rec;
    private Port port;
    private Renderer lamp;

    private float supply;           // vom Netz gemeldet (0 bis 1)
    private float checkTimer;
    private float restoreUntil;
    private float restoreTimer;
    private float darkHours;
    private float lastDemand;

    private static readonly List<HouseConnection> all = new List<HouseConnection>();

    public static string MakeKey(VillagePlan plan, VillagePart part)
    {
        return plan.id.ToString(System.Globalization.CultureInfo.InvariantCulture) + "_" +
               Mathf.RoundToInt(part.pos.x * 10f) + "_" + Mathf.RoundToInt(part.pos.z * 10f);
    }

    // Haengt den Anschluss an ein gebautes Gebaeude (Position und Drehung muessen schon stimmen).
    public static void Attach(GameObject building, VillagePlan plan, VillagePart part)
    {
        if (!Supports(part.typeName) || building == null)
            return;

        HouseConnection hc = building.AddComponent<HouseConnection>();
        hc.Init(plan, part);

        // Am Rathaus haengt die Uebersichtstafel mit allen offenen Stromauftraegen des Dorfes.
        if (part.typeName == "TownHall")
            PowerBoard.Create(building, plan, part.size);
    }

    // ---------- Abfragen fuer die Uebersichtstafel (PowerBoard) ----------

    public bool HasOffer { get { return rec != null && rec.offered; } }
    public bool IsCustomer { get { return rec != null && rec.level > 0; } }
    public bool IsDark { get { return IsCustomer && lastDemand > 0.001f && supply < 0.3f; } }
    public float DemandNow { get { return IsCustomer ? lastDemand * supply : 0f; } }
    public float DueHour { get { return rec != null ? rec.dueHour : 0f; } }

    // Eine Zeile fuer die Tafel (nur bei offenem Auftrag), sonst leer.
    public string BoardRow()
    {
        if (!HasOffer)
            return null;

        return Loc.T("hp.board.row",
            Loc.T("hp.type." + typeName),
            Loc.T("hp.lvl" + rec.offerLevel),
            profile.kw[rec.offerLevel - 1].ToString("F1"),
            NpcLines.FormatHour(rec.dueHour),
            rec.reward.ToString("F0"));
    }

    // Alle geladenen Anschluesse eines Dorfes.
    public static void Collect(int villageId, List<HouseConnection> list)
    {
        list.Clear();

        foreach (HouseConnection h in all)
        {
            if (h != null && h.plan != null && h.plan.id == villageId)
                list.Add(h);
        }
    }

    private void Init(VillagePlan p, VillagePart part)
    {
        plan = p;
        typeName = part.typeName;
        profile = profiles[typeName];
        key = MakeKey(p, part);
        rec = VillagePowerSystem.Get(key);

        BuildBox(part.size.x * 0.5f + 0.25f);

        // Zufaelliger Start des ersten Auftrags, damit nicht alle Haeuser gleichzeitig anmelden.
        if (!rec.inited)
        {
            rec.inited = true;
            System.Random r = new System.Random(key.GetHashCode());
            VillagePowerSystem sys = VillagePowerSystem.Instance;
            rec.nextOfferHour = VillagePowerSystem.AbsHour + (float)r.NextDouble() * sys.offerIntervalHours;
        }

        // Nach dem Laden: Kabel kurz suchen und wieder stecken.
        if (rec.hasCable)
            restoreUntil = Time.time + 25f;

        PowerGrid.Register(this);
        all.Add(this);
    }

    private void OnDestroy()
    {
        all.Remove(this);
        PowerGrid.Unregister(this);

        // Das Kabel am Anschluss mit entfernen (sonst bliebe ein loses Kabel in der Luft stehen).
        if (port != null)
        {
            for (int i = Pipe.All.Count - 1; i >= 0; i--)
            {
                Pipe p = Pipe.All[i];

                if (p != null && (p.PortA == port || p.PortB == port))
                    Destroy(p.gameObject);
            }
        }
    }

    // ---------- IPowerConsumer ----------

    private float Curve(float hour)
    {
        // Lichtkurve: abends am staerksten, nachts wenig, tagsueber etwas.
        if (profile.nightLoad)
            return (hour >= 6f && hour < 18f) ? 1f : 0.3f;

        if (hour >= 18f && hour < 23f) return 1f;
        if (hour >= 5f && hour < 8f) return 0.6f;
        if (hour >= 23f || hour < 5f) return 0.25f;
        return 0.4f;
    }

    private float CurrentKW()
    {
        return rec.level > 0 ? profile.kw[Mathf.Min(rec.level, profile.kw.Length) - 1] : 0f;
    }

    public float DemandKW
    {
        get
        {
            if (rec == null)
                return 0f;

            float d = CurrentKW() * Curve(SkyController.Hour);

            // Ein offener Auftrag ohne Stufe: winziger Testbedarf, damit das Netz meldet, ob Strom ankommt.
            if (rec.level == 0 && rec.offered && port != null && port.Connected != null)
                d = 0.01f;

            return d;
        }
    }

    public float RatedPowerKW { get { return Mathf.Max(0.01f, CurrentKW()); } }
    public int Importance { get { return profile != null ? profile.importance : 1; } }

    public void SetSupply(float fraction)
    {
        supply = Mathf.Clamp01(fraction);
    }

    // ---------- Platzhalter: Anschlusskasten mit Steckdose ----------

    private void BuildBox(float xOffset)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = "Anschlusskasten";
        Collider c = box.GetComponent<Collider>();

        if (c != null)
            Destroy(c);

        box.transform.SetParent(transform, false);
        box.transform.localPosition = new Vector3(xOffset - 0.05f, 1.3f, 0f);
        box.transform.localScale = new Vector3(0.14f, 0.35f, 0.25f);

        Shader s = Shader.Find("Standard");

        if (s == null)
            s = Shader.Find("Diffuse");

        Renderer r = box.GetComponent<Renderer>();
        r.sharedMaterial = new Material(s);
        r.sharedMaterial.color = new Color(0.35f, 0.37f, 0.40f);

        // Anzeigelampe oben auf dem Kasten.
        GameObject l = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        l.name = "Anzeige";
        Collider lc = l.GetComponent<Collider>();

        if (lc != null)
            Destroy(lc);

        l.transform.SetParent(transform, false);
        l.transform.localPosition = new Vector3(xOffset - 0.05f, 1.55f, 0f);
        l.transform.localScale = Vector3.one * 0.1f;
        lamp = l.GetComponent<Renderer>();
        lamp.sharedMaterial = new Material(s);

        // Port (erst inaktiv einstellen, dann aktivieren).
        GameObject go = new GameObject("Hausanschluss");
        go.SetActive(false);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(xOffset + 0.08f, 1.3f, 0f);
        go.transform.localRotation = Quaternion.LookRotation(Vector3.right);

        SphereCollider sc = go.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = 0.15f;

        port = go.AddComponent<Port>();
        port.Configure(PortMedium.Power, PortDirection.Both, 0f);
        port.SetCableSize(PortCableSize.Normal);
        go.SetActive(true);
    }

    // ---------- Ablauf ----------

    private void Update()
    {
        if (rec == null || port == null)
            return;

        VillagePowerSystem sys = VillagePowerSystem.Instance;
        float hour = VillagePowerSystem.AbsHour;
        float dtHours = SkyController.HoursPerSecond * Time.deltaTime;

        // Kabel merken bzw. nach dem Laden wiederherstellen.
        if (port.Connected != null)
        {
            rec.hasCable = true;
            rec.cablePos = port.Connected.transform.position;
            restoreUntil = 0f;
        }
        else if (rec.hasCable)
        {
            if (Time.time < restoreUntil)
                TryRestore();
            else
                rec.hasCable = false;   // Der Spieler hat das Kabel entfernt.
        }

        // Laufende Einnahmen und Unmut bei Stromausfall.
        if (rec.level > 0)
        {
            float demand = DemandKW;
            lastDemand = demand;

            sys.AddIncome(demand * supply * dtHours * sys.tariffPerKWh);

            if (demand > 0.001f && supply < 0.3f)
            {
                darkHours += dtHours;

                if (darkHours >= 1f)
                {
                    darkHours -= 1f;
                    ChangeReputation(-sys.blackoutReputationPerHour);
                }
            }
            else
            {
                darkHours = Mathf.Max(0f, darkHours - dtHours);
            }
        }

        // Auftrag pruefen bzw. anlegen (nicht jedes Bild).
        checkTimer -= Time.deltaTime;

        if (checkTimer <= 0f)
        {
            checkTimer = 2f;

            if (sys.enableOrders)
                UpdateOrder(sys, hour);
        }

        UpdateLamp();
    }

    private void UpdateOrder(VillagePowerSystem sys, float hour)
    {
        if (rec.offered)
        {
            bool connected = port.Connected != null;

            if (hour >= rec.dueHour && connected && supply >= 0.5f)
            {
                Succeed(sys);
            }
            else if (hour > rec.dueHour + sys.graceHours)
            {
                Fail(sys, hour);
            }

            return;
        }

        // Neuer Auftrag?
        int maxLevel = profile.kw.Length;

        if (rec.level >= maxLevel || hour < rec.nextOfferHour)
            return;

        if (VillagePowerSystem.OpenOffers(plan.id) >= sys.maxOpenOffersPerVillage)
            return;

        // Wohlstand reicht fuer die naechste Stufe?
        float wealth = sys.baseWealth;

        if (VillageSystem.Instance != null)
            wealth += VillageSystem.Instance.GetState(plan).reputation;

        if (wealth < profile.wealth[rec.level])
        {
            rec.nextOfferHour = hour + sys.offerIntervalHours;
            return;
        }

        System.Random r = new System.Random(key.GetHashCode() ^ Mathf.FloorToInt(hour * 10f));
        float lead = Mathf.Lerp(sys.leadHours.x, sys.leadHours.y, (float)r.NextDouble());

        // Zeitpunkt auf volle halbe Stunden runden, damit er auf der Tafel gut lesbar ist.
        float due = Mathf.Round((hour + lead) * 2f) * 0.5f;

        rec.offered = true;
        rec.offerLevel = rec.level + 1;
        rec.dueHour = due;

        float kw = profile.kw[rec.offerLevel - 1];
        rec.reward = Mathf.Round(sys.rewardBase + sys.rewardPerKW * kw + (rec.level == 0 ? sys.firstConnectionBonus : 0f));

        PowerGrid.LogEvent(Loc.T("hp.event.offer", Title(), kw.ToString("F2"), NpcLines.FormatHour(due)), 1);
    }

    private void Succeed(VillagePowerSystem sys)
    {
        rec.level = rec.offerLevel;
        rec.offered = false;
        rec.nextOfferHour = VillagePowerSystem.AbsHour + sys.offerIntervalHours;
        PlayerWallet.Add(rec.reward);
        ChangeReputation(sys.successReputation);
        PowerGrid.LogEvent(Loc.T("hp.event.ok", Title(), rec.reward.ToString("F0")), 1);
    }

    private void Fail(VillagePowerSystem sys, float hour)
    {
        rec.offered = false;
        rec.nextOfferHour = hour + sys.failCooldownHours;
        ChangeReputation(-sys.failReputation);
        PowerGrid.LogEvent(Loc.T("hp.event.fail", Title()), 2);
    }

    private void ChangeReputation(float delta)
    {
        if (VillageSystem.Instance == null || plan == null)
            return;

        VillageState st = VillageSystem.Instance.GetState(plan);
        st.reputation = Mathf.Clamp(st.reputation + delta, 0f, 100f);
    }

    private string Title()
    {
        return plan.name + " (" + Loc.T("hp.type." + typeName) + ")";
    }

    // Sucht am gespeicherten Ort das andere Kabelende und steckt es wieder an.
    private void TryRestore()
    {
        restoreTimer -= Time.deltaTime;

        if (restoreTimer > 0f)
            return;

        restoreTimer = 1f;

        PipeBuilder builder = FindObjectOfType<PipeBuilder>();

        if (builder == null)
            return;

        Port best = null;
        float bestDistance = 0.4f;

        foreach (Port p in FindObjectsOfType<Port>())
        {
            if (p == port || p.Medium != PortMedium.Power || p.IsConnected || p.CableSize != PortCableSize.Normal)
                continue;

            if (p.transform.IsChildOf(transform))
                continue;

            float d = Vector3.Distance(p.transform.position, rec.cablePos);

            if (d < bestDistance)
            {
                bestDistance = d;
                best = p;
            }
        }

        if (best != null && builder.RestorePipe(port, best))
            restoreUntil = 0f;
    }

    private void UpdateLamp()
    {
        if (lamp == null)
            return;

        Color c;

        if (rec.level > 0)
            c = supply > 0.5f ? new Color(0.2f, 0.9f, 0.2f) : new Color(0.95f, 0.15f, 0.1f);
        else if (rec.offered)
            c = new Color(1f, 0.8f, 0.1f);
        else
            c = new Color(0.4f, 0.4f, 0.4f);

        lamp.sharedMaterial.color = c;
    }

    // ---------- Anzeige ----------

    private void OnGUI()
    {
        if (rec == null || port == null)
            return;

        Camera cam = Camera.main;

        if (cam == null && Camera.allCamerasCount > 0)
            cam = Camera.allCameras[0];

        if (cam == null)
            return;

        Vector3 world = port.transform.position + Vector3.up * 0.5f;

        if ((world - cam.transform.position).sqrMagnitude > 100f)
            return;

        Vector3 screen = cam.WorldToScreenPoint(world);

        if (screen.z <= 0f)
            return;

        string text = Title() + "\n";

        if (rec.offered)
        {
            float kw = profile.kw[rec.offerLevel - 1];
            string lvl = Loc.T("hp.lvl" + rec.offerLevel);

            if (port.Connected != null)
            {
                // Ist die Zeit schon da, aber das Netz liefert nicht, den Grund nennen (statt weiter "wartet auf ...").
                if (VillagePowerSystem.AbsHour >= rec.dueHour && supply < 0.5f)
                    text += Loc.T("hp.offer.nosupply", lvl, kw.ToString("F2"));
                else
                    text += Loc.T("hp.offer.ready", lvl, kw.ToString("F2"), NpcLines.FormatHour(rec.dueHour));
            }
            else
                text += Loc.T("hp.offer", lvl, kw.ToString("F2"), NpcLines.FormatHour(rec.dueHour),
                    NpcLines.FormatHour(rec.dueHour + VillagePowerSystem.Instance.graceHours), rec.reward.ToString("F0"));
        }
        else if (rec.level > 0)
        {
            text += supply > 0.5f
                ? Loc.T("hp.live", Loc.T("hp.lvl" + rec.level), CurrentKW().ToString("F2"), lastDemand.ToString("F2"))
                : Loc.T("hp.dark", CurrentKW().ToString("F2"));
        }
        else
        {
            text += Loc.T("hp.none");
        }

        GameSettings.DrawBoxAbove(screen, text);
    }
}