using UnityEngine;

// =====================================================================
//  CoalLiquefier: die KOHLEVERFLUESSIGUNG (Raffinerie). Macht aus Kohle Diesel.
//  Vorbild ist das Fischer-Tropsch-Verfahren: Kohle wird vergast, das Gas wird an einem Eisen-Katalysator zu
//  langen Kohlenwasserstoffketten (Diesel). Der Katalysator verschleisst mit der Zeit und muss ersetzt werden.
//
//  BENUTZEN IM SPIEL:
//   1. Strom anschliessen (Strom-Port, siehe unten) und die Maschine mit E einschalten.
//   2. Einen EISENBARREN in die Katalysator-Zone werfen (gelbe Flaeche). Er wird eingesetzt und haelt eine
//      bestimmte Menge Diesel. Ist er verbraucht, kommt Schlacke heraus und man setzt den naechsten ein.
//   3. KOHLE (oder Holzkohle) in die Kohle-Zone werfen (schwarze Flaeche).
//   4. Einen LEEREN KANISTER in die Ausgabe-Zone stellen (blaue Flaeche). Sobald die Maschine warm ist, fuellt sie ihn.
//
//  QUALITAET: Der Diesel ist ein GEMISCH (siehe FuelMix.cs: Diesel, Benzin, Wachs, Teer, Schwefel, Wasser). Was herauskommt,
//  haengt ab von der Temperatur (Regler), dem Zustand des Katalysators, der Kohle (Schwefel) und der Stromversorgung.
//  REGLER: Ein Drehknopf (LiquefierDial) stellt die Betriebstemperatur in fuenf Stufen ein (E = naechste Stufe).
//  Kalt: viel Wachs und Wasser, langsam. Optimal: sauberer Diesel. Heiss: schnell, aber Benzin und Teer.
//
//  EINRICHTEN:
//   - Leeres Objekt, dieses Skript drauf. Als Prefab speichern und bei BuildMenuController > Machine Prefabs eintragen.
//   - Ohne eigenes Modell baut das Skript einen einfachen Platzhalter (und die drei Zonen als bunte Platten).
//     Eigenes Modell: "Build Fallback Model" ausschalten, die Zonen ueber die Positionen/Groessen anpassen.
//   - STROM: ein Kind-Objekt mit Port (Medium = Power) wie bei den Pumpen. Optional ein MachineSwitch.
//   - Optional "Slag Prefab": der Schlacken-Gegenstand (wie beim Hochofen). Ohne ihn verschwindet der alte Katalysator.
//   - Alle Zahlen (Verbrauch, Menge, Verschleiss, Anlaufzeit) stehen im Inspector.
//  Mehrspieler: Gerechnet wird nur beim Host/Einzelspieler. Der Kanisterstand wird ueber NetItems abgeglichen.
// =====================================================================
public class CoalLiquefier : MonoBehaviour, IInteractable, IPowerConsumer, ISaveable
{
    [Header("Strom")]
    [SerializeField] private float ratedPowerKW = 12f;
    [SerializeField] private float idlePowerKW = 0.5f;
    [Tooltip("Hoeher = wichtiger. Unwichtige Verbraucher fallen zuerst aus.")]
    [SerializeField] private int importance = 8;

    [Header("Herstellung")]
    [Tooltip("Liter Diesel pro Sekunde bei voller Stromversorgung und warmer Maschine.")]
    [SerializeField] private float litersPerSecond = 0.1f;
    [Tooltip("So viele Kohlestuecke braucht es fuer 1 Liter Diesel (0,5 = ein 10-l-Kanister kostet 5 Stuecke).")]
    [SerializeField] private float coalPiecesPerLiter = 0.5f;
    [Tooltip("Holzkohle zaehlt wie so viele Kohlestuecke.")]
    [SerializeField] private float charcoalValue = 1f;
    [Tooltip("So viele Kohlestuecke passen in den Vorrat.")]
    [SerializeField] private float coalCapacity = 20f;
    [Tooltip("So lange dauert das Anheizen (Sekunden) bis zur optimalen Temperatur. Beim Abschalten kuehlt sie langsam wieder ab.")]
    [SerializeField] private float warmUpSeconds = 60f;
    [Tooltip("Die fuenf Reglerstufen (Betriebstemperatur, 0,9 = optimal). Anzeige in Grad: Wert x 350.")]
    [SerializeField] private float[] dialSteps = { 0.6f, 0.75f, 0.9f, 1.05f, 1.2f };
    [Tooltip("Welche Reglerstufe beim Aufbau gilt (0 = kaelteste).")]
    [SerializeField] private int dialIndex = 2;
    [Tooltip("Die Temperatur mit dem saubersten Diesel.")]
    [SerializeField] private float optimalTemp = 0.9f;
    [Tooltip("Unter dieser Temperatur entsteht noch gar nichts.")]
    [SerializeField] private float minRunTemp = 0.5f;

    [Header("Kohlequalitaet")]
    [Tooltip("Schwefelgehalt der Kohle in Prozent. Der Schwefel landet teilweise im Diesel.")]
    [SerializeField] private float coalSulfurPercent = 1.2f;
    [Tooltip("Schwefelgehalt von Holzkohle in Prozent.")]
    [SerializeField] private float charcoalSulfurPercent = 0.1f;
    [Tooltip("Wie schnell sie im Stillstand auskuehlt (Sekunden bis kalt).")]
    [SerializeField] private float coolDownSeconds = 120f;

    [Header("Katalysator (Eisen)")]
    [Tooltip("Welches Metall als Katalysator taugt (ID aus der MetalRegistry).")]
    [SerializeField] private string catalystMetal = "Iron";
    [Tooltip("So viele Liter Diesel schafft ein Barren, bevor er verbraucht ist.")]
    [SerializeField] private float catalystLiters = 100f;
    [Tooltip("Optional: Schlacken-Gegenstand, der beim Verbrauch des Katalysators herauskommt.")]
    [SerializeField] private GameObject slagPrefab;

    [Header("Zonen (lokal zur Maschine)")]
    [SerializeField] private Vector3 coalZoneCenter = new Vector3(-1.2f, 0.5f, 0f);
    [SerializeField] private Vector3 catalystZoneCenter = new Vector3(0f, 0.5f, -1.2f);
    [SerializeField] private Vector3 outputZoneCenter = new Vector3(1.2f, 0.5f, 0f);
    [SerializeField] private Vector3 zoneSize = new Vector3(1.0f, 1.0f, 1.0f);
    [Tooltip("Wo der verbrauchte Katalysator als Schlacke erscheint (lokal).")]
    [SerializeField] private Vector3 slagPoint = new Vector3(0f, 1.2f, -1.4f);

    [Header("Schalter (optional)")]
    [SerializeField] private MachineSwitch machineSwitch;

    [Header("Aussehen (Platzhalter)")]
    [SerializeField] private bool buildFallbackModel = true;

    [Header("Anzeige")]
    [SerializeField] private bool showInfo = true;
    [SerializeField] private float infoDistance = 8f;
    [SerializeField] private float infoHeight = 2.6f;

    // Zustand
    private float coal;             // Kohlestuecke im Vorrat
    private float catalystLeft;     // Liter, die der eingesetzte Katalysator noch schafft (0 = keiner)
    private float temp;             // aktuelle Temperatur (0 = kalt, 0,9 = optimal)
    private float sulfurAvg = 1f;   // mittlerer Schwefelgehalt der Kohle im Vorrat (Prozent)
    private float[] lastMix = FuelMix.Standard();   // zuletzt hergestellte Mischung (nur Anzeige)
    private bool localOn;           // Ein/Aus, falls kein MachineSwitch da ist
    private float supply;           // Stromversorgung 0 bis 1
    private float scanTimer;
    private bool working;           // gerade am Herstellen (fuer Anzeige und Strombedarf)
    private string statusKey = "liq.status.off";

    private static readonly Collider[] buffer = new Collider[32];

    // Zieltemperatur laut Regler.
    private float TargetTemp
    {
        get { return dialSteps[Mathf.Clamp(dialIndex, 0, dialSteps.Length - 1)]; }
    }

    // Regler eine Stufe weiter (nach der heissesten wieder die kaelteste).
    public void CycleSetting()
    {
        dialIndex = (dialIndex + 1) % dialSteps.Length;
    }

    public string DialPrompt()
    {
        return Loc.T("liq.dial.prompt", Mathf.RoundToInt(TargetTemp * 350f), dialIndex + 1, dialSteps.Length);
    }

    private bool IsOn
    {
        get { return machineSwitch != null ? machineSwitch.IsOn : localOn; }
    }

    // ---------- Strom ----------

    public float DemandKW { get { return IsOn ? (working ? ratedPowerKW : idlePowerKW) : 0f; } }
    public float RatedPowerKW { get { return ratedPowerKW; } }
    public int Importance { get { return importance; } }

    public void SetSupply(float fraction)
    {
        supply = Mathf.Clamp01(fraction);
    }

    // ---------- Start ----------

    private void Awake()
    {
        if (machineSwitch == null)
            machineSwitch = GetComponentInChildren<MachineSwitch>();

        if (buildFallbackModel && transform.childCount == 0)
            BuildPlaceholder();

        // Regler: eigenes Kind-Objekt mit LiquefierDial. Fehlt es, bedient E an der Maschine den Schalter.
        dialIndex = Mathf.Clamp(dialIndex, 0, dialSteps.Length - 1);
    }

    private void OnEnable()
    {
        PowerGrid.Register(this);
    }

    private void OnDisable()
    {
        PowerGrid.Unregister(this);
    }

    // ---------- Bedienung (E auf der Maschine) ----------

    public string GetPrompt()
    {
        return Loc.T(IsOn ? "liq.prompt.off" : "liq.prompt.on");
    }

    public void Interact()
    {
        if (machineSwitch != null)
            machineSwitch.Toggle();
        else
            localOn = !localOn;
    }

    // ---------- Simulation ----------

    private void Update()
    {
        float dt = Time.deltaTime;

        // Im Mehrspieler rechnet nur der Host.
        if (dt <= 0f || NetSync.IsClient)
            return;

        // Zonen regelmaessig absuchen.
        scanTimer -= dt;

        if (scanTimer <= 0f)
        {
            scanTimer = 0.25f;
            ScanZones();
        }

        bool powered = IsOn && supply > 0.05f;
        FuelCanister canister = powered ? FindCanister() : null;

        bool canRun = powered && coal > 0f && catalystLeft > 0f;

        // Auf die Reglertemperatur heizen bzw. abkuehlen.
        float target = TargetTemp;

        if (canRun && temp < target)
            temp = Mathf.Min(target, temp + optimalTemp / Mathf.Max(1f, warmUpSeconds) * supply * dt);
        else if (canRun && temp > target)
            temp = Mathf.Max(target, temp - dt / Mathf.Max(1f, coolDownSeconds));
        else if (!canRun)
            temp = Mathf.Max(0f, temp - dt / Mathf.Max(1f, coolDownSeconds));

        working = false;

        if (!IsOn)
            statusKey = "liq.status.off";
        else if (supply <= 0.05f)
            statusKey = "liq.status.nopower";
        else if (catalystLeft <= 0f)
            statusKey = "liq.status.nocatalyst";
        else if (coal <= 0f)
            statusKey = "liq.status.nocoal";
        else if (temp < minRunTemp)
            statusKey = "liq.status.warming";
        else if (canister == null)
            statusKey = "liq.status.nocanister";
        else
            statusKey = "liq.status.producing";

        if (!canRun || temp < minRunTemp || canister == null)
            return;

        // Diesel herstellen.
        float free = canister.Capacity - canister.Liters;

        if (free <= 0.001f)
        {
            statusKey = "liq.status.full";
            return;
        }

        // Heisser = schneller (Durchsatz folgt der Temperatur).
        float liters = Mathf.Min(litersPerSecond * supply * (temp / Mathf.Max(0.1f, optimalTemp)) * dt, free);
        liters = Mathf.Min(liters, catalystLeft);
        liters = Mathf.Min(liters, coal / Mathf.Max(0.0001f, coalPiecesPerLiter));

        if (liters <= 0f)
            return;

        working = true;

        // Mischung dieser Menge berechnen und in den Kanister einmischen.
        lastMix = ComputeMix();
        canister.Mix = FuelMix.Mix(canister.Mix, canister.Liters, lastMix, liters);
        canister.Liters += liters;
        coal -= liters * coalPiecesPerLiter;
        catalystLeft -= liters;

        if (coal < 0.0001f)
            coal = 0f;

        // Katalysator verbraucht: Schlacke auswerfen.
        if (catalystLeft <= 0.0001f)
        {
            catalystLeft = 0f;
            EjectSlag();
        }
    }

    // Zusammensetzung des Diesels aus Temperatur, Katalysator, Kohle und Strom.
    private float[] ComputeMix()
    {
        float dev = temp - optimalTemp;
        float cold = Mathf.Clamp01(-dev / 0.3f);                 // 0 = optimal, 1 = deutlich zu kalt
        float hot = Mathf.Clamp01(dev / 0.3f);                   // 0 = optimal, 1 = deutlich zu heiss
        float worn = catalystLiters > 0f ? 1f - Mathf.Clamp01(catalystLeft / catalystLiters) : 1f;
        float lowPower = 1f - Mathf.Clamp01(supply);

        float[] v = new float[FuelMix.Count];
        v[FuelMix.W] = 1.5f + 14f * cold + 10f * worn;
        v[FuelMix.H] = 0.4f + 8f * cold + 6f * lowPower;
        v[FuelMix.T] = 1f + 12f * hot + 9f * worn;
        v[FuelMix.B] = 1.5f + 18f * hot;
        v[FuelMix.S] = 0.1f + sulfurAvg * 0.8f;
        v[FuelMix.D] = Mathf.Max(0f, 100f - v[FuelMix.W] - v[FuelMix.H] - v[FuelMix.T] - v[FuelMix.B] - v[FuelMix.S]);
        return FuelMix.Normalize(v);
    }

    // Sucht einen Kanister in der Ausgabe-Zone, der noch Platz hat (und nicht getragen wird).
    private FuelCanister FindCanister()
    {
        int n = Physics.OverlapBoxNonAlloc(
            transform.TransformPoint(outputZoneCenter), zoneSize * 0.5f, buffer,
            transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        FuelCanister best = null;

        for (int i = 0; i < n; i++)
        {
            FuelCanister c = buffer[i].GetComponentInParent<FuelCanister>();

            if (c == null || CoalPickup.LocalHeldItem == c)
                continue;

            if (c.Liters >= c.Capacity - 0.001f)
                continue;

            // Den am wenigsten gefuellten zuerst.
            if (best == null || c.Liters < best.Liters)
                best = c;
        }

        return best;
    }

    // Nimmt Kohle und Katalysator aus den Zonen auf.
    private void ScanZones()
    {
        // Kohle
        int n = Physics.OverlapBoxNonAlloc(
            transform.TransformPoint(coalZoneCenter), zoneSize * 0.5f, buffer,
            transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < n; i++)
        {
            CollectibleCoal item = buffer[i].GetComponentInParent<CollectibleCoal>();

            if (item == null || item is FuelCanister || item is DigTool || item.UsesPrimary ||
                CoalPickup.LocalHeldItem == item)
                continue;

            ItemKind kind = ItemTag.KindOf(item);
            float value;

            if (kind == ItemKind.Coal)
                value = 1f;
            else if (kind == ItemKind.Charcoal)
                value = charcoalValue;
            else
                continue;

            if (coal + value > coalCapacity + 0.001f || !NetItems.CanAct(item.gameObject))
                continue;

            NetItems.Consume(item.gameObject);

            // Mittleren Schwefelgehalt des Vorrats nachfuehren.
            float sulfur = kind == ItemKind.Coal ? coalSulfurPercent : charcoalSulfurPercent;
            sulfurAvg = (sulfurAvg * coal + sulfur * value) / Mathf.Max(0.0001f, coal + value);
            coal += value;
        }

        // Katalysator: nur wenn gerade keiner eingesetzt ist.
        if (catalystLeft > 0f)
            return;

        n = Physics.OverlapBoxNonAlloc(
            transform.TransformPoint(catalystZoneCenter), zoneSize * 0.5f, buffer,
            transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < n; i++)
        {
            CollectibleCoal item = buffer[i].GetComponentInParent<CollectibleCoal>();

            if (item == null || item is FuelCanister || CoalPickup.LocalHeldItem == item)
                continue;

            if (ItemTag.KindOf(item) != ItemKind.Ingot || !IsCatalystMetal(item))
                continue;

            if (!NetItems.CanAct(item.gameObject))
                continue;

            NetItems.Consume(item.gameObject);
            catalystLeft = catalystLiters;
            return;
        }
    }

    private bool IsCatalystMetal(Component item)
    {
        ItemTag tag = item.GetComponentInParent<ItemTag>();

        if (tag == null)
            return false;

        // Leeres Metall bei Barren heisst Eisen (wie sonst im Spiel).
        string metal = string.IsNullOrEmpty(tag.metal) ? "Iron" : tag.metal;
        return string.Equals(metal, catalystMetal, System.StringComparison.OrdinalIgnoreCase);
    }

    private void EjectSlag()
    {
        if (slagPrefab == null)
            return;

        Vector3 position = transform.TransformPoint(slagPoint);
        NetItems.Spawn(slagPrefab, position, Random.rotation, Vector3.up * 0.5f, ItemKind.Slag, "", 1f, true);
    }

    // ---------- Platzhalter ----------

    private void BuildPlaceholder()
    {
        MakePart(PrimitiveType.Cube, "Body", new Vector3(0f, 0.8f, 0f), new Vector3(1.4f, 1.6f, 1.4f), new Color(0.35f, 0.37f, 0.4f), true);
        MakePart(PrimitiveType.Cylinder, "Stack", new Vector3(0.3f, 2.1f, 0.3f), new Vector3(0.35f, 0.7f, 0.35f), new Color(0.2f, 0.2f, 0.22f), false);
        GameObject dialObject = MakePart(PrimitiveType.Cylinder, "Dial", new Vector3(0.75f, 1.2f, 0f), new Vector3(0.22f, 0.04f, 0.22f), new Color(0.9f, 0.3f, 0.1f), true);
        dialObject.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        dialObject.AddComponent<LiquefierDial>();
        MakePart(PrimitiveType.Cube, "CoalPad", coalZoneCenter - Vector3.up * (coalZoneCenter.y - 0.03f), new Vector3(zoneSize.x, 0.06f, zoneSize.z), new Color(0.08f, 0.08f, 0.08f), false);
        MakePart(PrimitiveType.Cube, "CatalystPad", catalystZoneCenter - Vector3.up * (catalystZoneCenter.y - 0.03f), new Vector3(zoneSize.x, 0.06f, zoneSize.z), new Color(0.9f, 0.7f, 0.1f), false);
        MakePart(PrimitiveType.Cube, "OutputPad", outputZoneCenter - Vector3.up * (outputZoneCenter.y - 0.03f), new Vector3(zoneSize.x, 0.06f, zoneSize.z), new Color(0.15f, 0.4f, 0.85f), false);
    }

    private GameObject MakePart(PrimitiveType type, string partName, Vector3 localPos, Vector3 scale, Color color, bool collider)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = partName;
        g.transform.SetParent(transform, false);
        g.transform.localPosition = localPos;
        g.transform.localScale = scale;

        Renderer r = g.GetComponent<Renderer>();
        r.material = new Material(Shader.Find("Standard")) { color = color };

        if (!collider)
            Destroy(g.GetComponent<Collider>());

        return g;
    }

    // ---------- Anzeige ----------

    private void OnGUI()
    {
        if (!showInfo)
            return;

        Camera cam = Camera.main;

        if (cam == null)
            return;

        Vector3 world = transform.position + Vector3.up * infoHeight;

        if ((world - cam.transform.position).sqrMagnitude > infoDistance * infoDistance)
            return;

        Vector3 screen = cam.WorldToScreenPoint(world);

        if (screen.z <= 0f)
            return;

        string text = Loc.T(
            "liq.info",
            Loc.T(statusKey),
            coal.ToString("F1"), coalCapacity.ToString("F0"),
            Mathf.RoundToInt(catalystLiters > 0f ? catalystLeft / catalystLiters * 100f : 0f),
            Mathf.RoundToInt(temp * 350f),
            DemandKW.ToString("F1"),
            Loc.T("fuel.class." + FuelMix.ClassKey(lastMix)));

        GameSettings.DrawBoxAbove(screen, text);
    }

    private void OnDrawGizmosSelected()
    {
        DrawZone(coalZoneCenter, Color.black);
        DrawZone(catalystZoneCenter, Color.yellow);
        DrawZone(outputZoneCenter, Color.cyan);
    }

    private void DrawZone(Vector3 center, Color color)
    {
        Gizmos.color = color;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(center, zoneSize);
        Gizmos.matrix = Matrix4x4.identity;
    }

    // ---------- Speichern ----------

    public void SaveState(StateBag bag)
    {
        bag.SetFloat("coal", coal);
        bag.SetFloat("cat", catalystLeft);
        bag.SetFloat("temp", temp);
        bag.SetFloat("sulfur", sulfurAvg);
        bag.SetInt("dial", dialIndex);
        bag.SetBool("on", localOn);
    }

    public void LoadState(StateBag bag)
    {
        coal = Mathf.Clamp(bag.GetFloat("coal", coal), 0f, coalCapacity);
        catalystLeft = Mathf.Clamp(bag.GetFloat("cat", catalystLeft), 0f, catalystLiters);
        temp = Mathf.Clamp(bag.GetFloat("temp", temp), 0f, 2f);
        sulfurAvg = Mathf.Max(0f, bag.GetFloat("sulfur", sulfurAvg));
        dialIndex = Mathf.Clamp(bag.GetInt("dial", dialIndex), 0, dialSteps.Length - 1);
        localOn = bag.GetBool("on", localOn);
    }
}