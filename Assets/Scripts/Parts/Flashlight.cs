using UnityEngine;

// =====================================================================
//  Flashlight: eine Taschenlampe mit eingebauter Batterie.
//
//  BENUTZEN IM SPIEL:
//   - Aufheben wie jeden Gegenstand (E). Solange man sie HAELT: Linksklick (Aktion "Primaer") schaltet sie ein/aus.
//     Liegt sie am Boden, bleibt sie im jeweiligen Zustand (eine eingeschaltete Lampe leuchtet weiter).
//   - Die Lampe braucht Strom aus der eingebauten Batterie (BatteryHolder): Sie wird dunkler und flackert, wenn
//     die Batterie fast leer ist, und geht aus, wenn sie leer ist.
//   - Batterie wechseln: Lampe ablegen, auf sie schauen und die Bedientaste (F) druecken: Die Batterie kommt heraus.
//     Eine andere Batterie (BatteryItem) in die Naehe des hinteren Endes legen: Sie wird aufgenommen.
//   - Keine Verkabelung noetig: Lampe und Batterie sind intern verbunden.
//
//  EINRICHTEN:
//   1. Leeres Objekt (oder dein Taschenlampen-Modell) mit diesem Skript. Es ergaenzt selbst Rigidbody, Collider,
//      Platzhalter-Modell, Licht, Anschluesse und den Batteriehalter, falls im Prefab nichts davon vorhanden ist.
//      Die Lampe zeigt in Richtung +Z ("Blickrichtung" des Objekts). Gehalten richtet sie sich nach dem Blick.
//   2. Eigenes Modell: Als Kind-Objekte in das Prefab setzen. Ein eigenes "Light" als Kind wird benutzt statt des
//      automatischen. Einen eigenen "BatteryHolder" (mit Battery) als Kind einbauen: Dann wird dieser benutzt und
//      nur noch intern mit der Lampe verbunden (sein Strom-Port sollte dann nicht anderweitig verkabelt sein).
//   3. Fuer Speichern und Mehrspieler: wie bei anderen losen Gegenstaenden "SavedItem" aufs Prefab und das Prefab
//      in "Item Prefabs" am SaveSystem eintragen.
//   4. Halten: Die Felder "Hold ..." (von CollectibleCoal geerbt) stellen Lage der Lampe in der Hand ein.
//
//  Hinweis Mehrspieler: Das Ein-/Ausschalten wird noch nicht an andere Spieler gemeldet.
// =====================================================================
public class Flashlight : CollectibleCoal, IInteractable, ISaveable
{
    [Header("Bedienung")]
    [Tooltip("Ist die Lampe beim Start schon an?")]
    public bool startOn = false;

    [Header("Strom")]
    [Tooltip("Leistungsaufnahme in Kilowatt (0,01 = 10 Watt).")]
    [Min(0.0001f)] public float ratedPowerKW = 0.01f;

    [Tooltip("Hoeher = wichtiger. Fuer eine eigene kleine Batterie ohne Bedeutung.")]
    public int importance = 3;

    [Tooltip("Unter diesem Anteil der Versorgung (0 bis 1) bleibt die Lampe aus; darunter flackert sie.")]
    [Range(0f, 0.9f)] public float minSupply = 0.15f;

    [Header("Eingebaute Batterie (nur wenn das Prefab keinen BatteryHolder hat)")]
    [Tooltip("Kapazitaet der eingebauten Batterie in kWh (0,1 = 100 Wh; bei 10 W reicht das fuer 10 Stunden).")]
    [Min(0.001f)] public float batteryCapacityKWh = 0.1f;

    [Tooltip("Ladung beim Erzeugen (0 bis 1).")]
    [Range(0f, 1f)] public float startCharge = 1f;

    [Tooltip("An: Beim Start steckt schon eine Batterie in der Lampe.")]
    public bool startWithBattery = true;

    [Tooltip("Lage des Batterie-Platzes am hinteren Ende (lokal, Meter).")]
    public Vector3 batterySlot = new Vector3(0f, 0f, -0.07f);

    [Tooltip("Groesse der Zone, in der eine daneben gelegte Batterie aufgenommen wird (Meter).")]
    public Vector3 batteryZoneSize = new Vector3(0.22f, 0.14f, 0.22f);

    [Header("Licht")]
    public Color lightColor = new Color(1f, 0.96f, 0.85f);
    [Min(0f)] public float intensity = 2.2f;
    [Min(1f)] public float range = 30f;
    [Range(10f, 120f)] public float spotAngle = 55f;
    [Tooltip("Schatten werfen (huebscher, aber teurer).")]
    public bool castShadows = false;
    [Tooltip("Lage des Lichts (lokal, Meter). Normalerweise vorn an der Linse.")]
    public Vector3 lightPosition = new Vector3(0f, 0f, 0.12f);
    [Tooltip("Wie schnell das Licht auf Aenderungen reagiert (Sekunden bis voll).")]
    [Min(0.01f)] public float fadeSeconds = 0.12f;

    [Header("Aussehen (Platzhalter, wenn das Prefab kein Modell hat)")]
    public bool buildFallbackModel = true;
    public float modelLength = 0.22f;
    public float modelRadius = 0.032f;
    public Color bodyColor = new Color(0.18f, 0.2f, 0.24f);
    [Tooltip("Optional: Teil des Modells, das leuchtet (Linse). Leer = der Platzhalter.")]
    public Renderer lensRenderer;
    [Min(0f)] public float lensBrightness = 2.5f;

    [Header("Masse")]
    public float massKg = 0.4f;

    private bool on;
    private float supply = 1f;
    private float level;
    private float flickerSeed;
    private Light lamp;
    private BatteryHolder holder;
    private Port loadPort;
    private MaterialPropertyBlock block;

    public bool IsOn { get { return on; } }

    // Linksklick schaltet die Lampe: Die blosse Hand soll dabei nicht graben.
    public override bool UsesPrimary { get { return true; } }

    // Die Lampe darf in der zweiten Hand gehalten werden (Taste "Zweite Hand").
    public override bool OffHandCapable { get { return true; } }

    // Ein-/Ausschalten von aussen (z. B. Taste fuer die zweite Hand).
    public void ToggleOn()
    {
        on = !on;
        PowerGrid.TopologyChanged();
    }

    // Wird vom Verbraucher-Teil abgefragt.
    public float DemandKW { get { return on ? ratedPowerKW : 0f; } }

    public void SetSupply(float fraction)
    {
        supply = Mathf.Clamp01(fraction);
    }

    // ---------- Aufbau ----------

    private void Awake()
    {
        flickerSeed = Random.value * 100f;
        on = startOn;

        EnsurePickupParts();
        BuildModel();
        BuildLight();
        BuildLoad();
        EnsureBattery();
    }

    private void Start()
    {
        // Interne Verbindung Lampe <-> Batteriehalter (ohne Kabel).
        Port batteryPort = FindBatteryPort();

        if (loadPort != null && batteryPort != null)
            PowerGrid.Link(loadPort, batteryPort);
        else
            Debug.LogWarning("Flashlight: Kein Strom-Port am Batteriehalter gefunden, die Lampe bleibt dunkel.", this);

        // Standard-Halteposition (nur wenn im Prefab nichts eingestellt wurde).
        if (holdOffset == Vector3.zero && holdEuler == Vector3.zero)
            holdOffset = new Vector3(0.22f, -0.2f, 0.35f);
    }

    private void EnsurePickupParts()
    {
        if (GetComponent<Rigidbody>() == null)
        {
            Rigidbody rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(0.05f, massKg);
        }

        bool hasCollider = false;

        foreach (Collider c in GetComponentsInChildren<Collider>(true))
        {
            if (!c.isTrigger)
                hasCollider = true;
        }

        if (!hasCollider)
        {
            // Kapsel entlang der Z-Achse (Richtung 2).
            CapsuleCollider cap = gameObject.AddComponent<CapsuleCollider>();
            cap.direction = 2;
            cap.radius = modelRadius * 1.15f;
            cap.height = modelLength;
        }
    }

    private void BuildModel()
    {
        bool hasRenderer = GetComponentInChildren<Renderer>(true) != null;

        if (hasRenderer || !buildFallbackModel)
            return;

        Shader shader = Shader.Find("Standard");

        if (shader == null)
            shader = Shader.Find("Diffuse");

        // Koerper: Zylinder, um 90 Grad gedreht, damit er entlang der Z-Achse liegt (Zylinder ist 2 m hoch).
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        body.name = "Koerper";
        Destroy(body.GetComponent<Collider>());
        body.transform.SetParent(transform, false);
        body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        body.transform.localScale = new Vector3(modelRadius * 2f, modelLength * 0.5f, modelRadius * 2f);

        Renderer br = body.GetComponent<Renderer>();
        br.sharedMaterial = new Material(shader);
        br.sharedMaterial.color = bodyColor;

        // Linse vorn (leuchtet).
        GameObject lens = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        lens.name = "Linse";
        Destroy(lens.GetComponent<Collider>());
        lens.transform.SetParent(transform, false);
        lens.transform.localPosition = new Vector3(0f, 0f, modelLength * 0.5f + 0.004f);
        lens.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        lens.transform.localScale = new Vector3(modelRadius * 2.3f, 0.004f, modelRadius * 2.3f);

        lensRenderer = lens.GetComponent<Renderer>();
        lensRenderer.material = new Material(shader);
        lensRenderer.material.color = new Color(0.75f, 0.75f, 0.7f);
        lensRenderer.material.EnableKeyword("_EMISSION");
    }

    private void BuildLight()
    {
        lamp = GetComponentInChildren<Light>(true);

        if (lamp == null)
        {
            GameObject go = new GameObject("Licht");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = lightPosition;
            go.transform.localRotation = Quaternion.identity;

            lamp = go.AddComponent<Light>();
            lamp.type = LightType.Spot;
        }

        lamp.color = lightColor;
        lamp.range = range;

        if (lamp.type == LightType.Spot)
            lamp.spotAngle = spotAngle;

        lamp.shadows = castShadows ? LightShadows.Hard : LightShadows.None;
        lamp.enabled = false;

        if (lensRenderer != null)
            lensRenderer.material.EnableKeyword("_EMISSION");
    }

    // Verbraucher-Teil: eigenes Kind-Objekt mit eigenem (unsichtbarem) Anschluss, damit das Netz ihn vom
    // Batteriehalter unterscheiden kann.
    private void BuildLoad()
    {
        GameObject go = new GameObject("TaschenlampeLast");
        go.SetActive(false);
        go.transform.SetParent(transform, false);

        GameObject portObject = new GameObject("Anschluss");
        portObject.SetActive(false);
        portObject.transform.SetParent(go.transform, false);

        loadPort = portObject.AddComponent<Port>();
        loadPort.Configure(PortMedium.Power, PortDirection.Both, 0f);
        loadPort.SetCableSize(PortCableSize.Small);
        loadPort.SetHidePlugVisual(true);

        FlashlightLoad load = go.AddComponent<FlashlightLoad>();
        load.owner = this;

        portObject.SetActive(true);
        go.SetActive(true);
    }

    private void EnsureBattery()
    {
        holder = GetComponentInChildren<BatteryHolder>(true);

        if (holder != null)
            return;

        // Batteriehalter als Kind-Objekt, erst fertig einstellen und dann einschalten (sein Awake liest die Werte).
        GameObject go = new GameObject("Batterie");
        go.SetActive(false);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = batterySlot;

        // Zone, in der eine daneben gelegte Batterie aufgenommen wird.
        GameObject zoneObject = new GameObject("BatterieZone");
        zoneObject.transform.SetParent(go.transform, false);
        BoxCollider zone = zoneObject.AddComponent<BoxCollider>();
        zone.isTrigger = true;
        zone.size = batteryZoneSize;

        // Interner Strom-Port des Halters (unsichtbar).
        GameObject portObject = new GameObject("BatterieAnschluss");
        portObject.SetActive(false);
        portObject.transform.SetParent(go.transform, false);
        Port port = portObject.AddComponent<Port>();
        port.Configure(PortMedium.Power, PortDirection.Both, 0f);
        port.SetCableSize(PortCableSize.Small);
        port.SetHidePlugVisual(true);

        Battery battery = go.AddComponent<Battery>();   // wird von BatteryHolder verlangt

        holder = go.AddComponent<BatteryHolder>();
        holder.zone = zone;
        holder.slotSize = new Vector3(0.05f, 0.03f, 0.05f);
        holder.autoCreatePort = false;          // wir haben schon einen eigenen Port
        holder.buildFallbackBase = false;
        holder.startWithBattery = startWithBattery;

        portObject.SetActive(true);
        go.SetActive(true);

        // Ohne Erzeuger im Netz muss die Batterie das Mini-Netz allein tragen (Inselbetrieb), sonst bekommt die
        // Lampe nie Strom (sie leuchtete nur, bis das Netz den ersten Durchlauf gemacht hat).
        battery.ForceGridForming = true;

        // Batterie nach hinten auswerfen (nicht nach oben auf die Lampe, sonst wird sie sofort wieder aufgenommen).
        holder.ejectVelocity = new Vector3(0f, 0.6f, -1.4f);

        // Kapazitaet und Ladung der eingebauten Batterie.
        if (startWithBattery)
            battery.SetCell(batteryCapacityKWh, batteryCapacityKWh * startCharge, 1f);
    }

    private Port FindBatteryPort()
    {
        if (holder == null)
            return null;

        foreach (Port p in holder.GetComponentsInChildren<Port>(true))
        {
            if (p.RawMedium == PortMedium.Power && p != loadPort)
                return p;
        }

        return null;
    }

    // ---------- Betrieb ----------

    private void Update()
    {
        // Ein-/Ausschalten: nur die Lampe in meiner Hand, nicht beim Bauen, nicht im Menue.
        if (CoalPickup.LocalHeldItem == this &&
            !BuildingSystem.IsBuildingActive &&
            Cursor.lockState == CursorLockMode.Locked &&
            GameInput.Pressed(GameAction.Primary))
        {
            on = !on;
            PowerGrid.TopologyChanged();
        }

        float target = on && supply > minSupply ? Mathf.Clamp01(Mathf.InverseLerp(minSupply, 1f, supply)) : 0f;
        level = Mathf.MoveTowards(level, target, Time.deltaTime / fadeSeconds);

        // Bei knapper Versorgung flackern.
        float shown = level;

        if (on && supply > minSupply && supply < 0.8f)
        {
            float amount = 1f - supply / 0.8f;
            shown *= Mathf.Lerp(1f, Mathf.PerlinNoise(Time.time * 18f, flickerSeed), amount);
        }

        Apply(shown);
    }

    private void Apply(float brightness)
    {
        if (lamp != null)
        {
            bool lit = brightness > 0.01f;
            lamp.enabled = lit;

            if (lit)
                lamp.intensity = intensity * brightness;
        }

        if (lensRenderer != null)
        {
            if (block == null)
                block = new MaterialPropertyBlock();

            lensRenderer.GetPropertyBlock(block);
            block.SetColor("_EmissionColor", lightColor * (lensBrightness * brightness));
            lensRenderer.SetPropertyBlock(block);
        }
    }

    // ---------- Bedienung am Boden: Batterie herausnehmen ----------

    public string GetPrompt()
    {
        return holder != null ? holder.GetPrompt() : "";
    }

    public void Interact()
    {
        if (holder != null)
            holder.Interact();
    }

    // ---------- Speichern ----------

    public void SaveState(StateBag bag)
    {
        bag.SetBool("on", on);
    }

    public void LoadState(StateBag bag)
    {
        on = bag.GetBool("on", on);
        PowerGrid.TopologyChanged();
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.9f, 0.4f, 0.6f);
        Vector3 p = transform.TransformPoint(lightPosition);
        Gizmos.DrawLine(p, p + transform.forward * Mathf.Min(range, 5f));
        Gizmos.DrawWireSphere(transform.TransformPoint(batterySlot), 0.03f);
    }
}

// Der Verbraucher-Teil der Taschenlampe. Liegt als Kind-Objekt unter der Lampe, damit das Stromnetz seinen
// eigenen Anschluss hat (und nicht mit dem Batteriehalter verwechselt wird). Wird von Flashlight selbst angelegt.
public class FlashlightLoad : MonoBehaviour, IPowerConsumer
{
    [System.NonSerialized] public Flashlight owner;

    public float DemandKW { get { return owner != null ? owner.DemandKW : 0f; } }
    public float RatedPowerKW { get { return owner != null ? owner.ratedPowerKW : 0.01f; } }
    public int Importance { get { return owner != null ? owner.importance : 3; } }

    public void SetSupply(float fraction)
    {
        if (owner != null)
            owner.SetSupply(fraction);
    }

    private void OnEnable()
    {
        PowerGrid.Register(this);
    }

    private void OnDisable()
    {
        PowerGrid.Unregister(this);
    }
}