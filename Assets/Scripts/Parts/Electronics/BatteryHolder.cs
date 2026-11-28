using UnityEngine;

// =====================================================================
//  BatteryHolder: eine Batteriehalterung. Man steckt eine tragbare Batterie (BatteryItem) hinein, und sie
//  liefert dann Strom ans angeschlossene Netz bzw. wird von dort geladen. Ohne Batterie liefert die Halterung nichts.
//
//  BENUTZEN IM SPIEL:
//   - Batterie in die Halterung LEGEN (Taste R, sanft ablegen) oder fallen lassen: Sie wird aufgenommen.
//   - Auf die Halterung schauen und die Bedientaste (E) druecken: Die Batterie kommt wieder heraus (mit ihrer Ladung).
//   - Strom: ein kleiner Strom-Anschluss (duenne Kabel) an der Halterung. Dort steckst du ein Kabel an
//     (Leitungsmodus, Taste L), z. B. zu einer Lampe oder zum Netz.
//
//  EINRICHTEN (Schritt fuer Schritt):
//   1. Leeres Objekt (oder dein Halterungs-Modell) in die Szene / ins Prefab. Dieses Skript und
//      "Battery" (das Batterie-Skript mit Kapazitaet, Leistung usw.) darauf legen. Der "Battery" dient hier als Rechenwerk;
//      seine Kapazitaet gilt, solange keine BatteryItem andere Werte mitbringt.
//   2. "Slot Point": leeres Kind-Objekt dort, wo die Batterie sitzt (Mitte). Leer = dieses Objekt.
//   3. Strom-Anschluss: ein Kind-Objekt mit "Port" (Stoff Power, Cable Size Small) dorthin setzen, wo das Kabel
//      ankommen soll. Fehlt ein Port, baut das Skript selbst einen kleinen Anschluss ("Auto Create Port",
//      Position "Port Point").
//   4. Modell der Halterung: eigenes Prefab. Fehlt jedes Modell, baut das Skript eine einfache Grundplatte.
//   5. Optional "Inserted Visual Prefab": das Modell, das erscheint, solange eine Batterie steckt.
//      Optional "Battery Item Prefab": das Prefab, das beim Herausnehmen erzeugt wird (BatteryItem darauf, im SaveSystem
//      unter "Item Prefabs" eintragen). Ohne eins baut das Skript einen einfachen Ersatz-Quader.
//
//  Mehrspieler: Aufnehmen und Herausnehmen entscheidet der Host; der Zustand wird mit dem Spielstand-Abgleich verteilt.
// =====================================================================
[DefaultExecutionOrder(-50)]   // vor Battery, damit der Anschluss schon da ist, wenn sich die Batterie ins Netz einträgt
[RequireComponent(typeof(Battery))]
public class BatteryHolder : MonoBehaviour, IInteractable, ISaveable
{
    [Header("Platz")]
    [Tooltip("Mitte des Batterie-Platzes. Leer = dieses Objekt.")]
    public Transform slotPoint;

    [Tooltip("Trigger-Box: Alles Batterie-Artige darin wird aufgenommen. Leer = automatisch aus 'Slot Size' gebaut.")]
    public BoxCollider zone;

    [Tooltip("Groesse des Platzes in Metern (nur fuer die automatische Zone und den Ersatz-Quader).")]
    public Vector3 slotSize = new Vector3(0.24f, 0.16f, 0.14f);

    [Tooltip("An: Beim Start steckt schon eine Batterie drin (mit den Werten des Battery-Skripts).")]
    public bool startWithBattery = false;

    [Header("Aussehen (optional)")]
    [Tooltip("Modell, das erscheint, solange eine Batterie steckt. Leer = vorhandenes Kind 'Inserted Visual' oder ein Ersatz-Quader.")]
    public GameObject insertedVisualPrefab;

    [Tooltip("Alternative: ein Objekt im Prefab, das nur eingeschaltet ist, solange eine Batterie steckt.")]
    public GameObject insertedVisualObject;

    [Tooltip("Optional: Renderer, der den Ladestand als Farbe zeigt (gruen voll, rot leer).")]
    public Renderer chargeIndicator;

    [Min(0f)] public float indicatorBrightness = 1f;

    [Tooltip("An: Hat die Halterung kein Modell, baut das Skript eine einfache Grundplatte.")]
    public bool buildFallbackBase = true;

    [Header("Strom-Anschluss")]
    [Tooltip("An: Gibt es keinen Port in der Halterung, baut das Skript einen kleinen Strom-Anschluss (duennes Kabel).")]
    public bool autoCreatePort = true;

    [Tooltip("Wo der automatische Anschluss sitzt (Z-Achse = Richtung, in die das Kabel abgeht). Leer = Seite der Halterung.")]
    public Transform portPoint;

    [Header("Herausnehmen")]
    [Tooltip("Hier erscheint die Batterie beim Herausnehmen. Leer = ueber dem Platz.")]
    public Transform ejectPoint;

    [Tooltip("Das lose Batterie-Prefab (mit BatteryItem). Leer = einfacher Ersatz-Quader. " +
             "Fuer Speichern/Mehrspieler muss es in 'Item Prefabs' am SaveSystem stehen.")]
    public GameObject batteryItemPrefab;

    [Tooltip("Schwung beim Herausnehmen (lokal, m/s).")]
    public Vector3 ejectVelocity = new Vector3(0f, 1.2f, 0.4f);

    private Battery battery;
    private bool inserted;
    private GameObject visual;
    private Renderer visualRenderer;
    private MaterialPropertyBlock block;
    private float shownCharge = -1f;
    private float scanTimer;
    private GameObject fallbackItemTemplate;
    private static readonly Collider[] buffer = new Collider[32];

    public bool HasBattery { get { return inserted; } }

    private void Awake()
    {
        battery = GetComponent<Battery>();

        if (slotPoint == null)
            slotPoint = transform;

        inserted = startWithBattery;
        battery.Installed = inserted;

        EnsurePort();
        EnsureZone();
        EnsureBaseModel();
        BuildInsertedVisual();
        ApplyVisual();
    }

    // ---------- Aufbau ----------

    // Meter -> lokale Einheiten: 1 / echte Skalierung des Objekts. So stimmen Groessen und Abstaende in Metern,
    // auch wenn die Halterung oder das Fahrzeug darueber skaliert ist (sonst landet der Anschluss tief im Koerper).
    private static Vector3 InverseScale(Transform t)
    {
        Vector3 s = t.lossyScale;

        return new Vector3(
            1f / Mathf.Max(0.0001f, Mathf.Abs(s.x)),
            1f / Mathf.Max(0.0001f, Mathf.Abs(s.y)),
            1f / Mathf.Max(0.0001f, Mathf.Abs(s.z)));
    }

    private void EnsurePort()
    {
        if (!autoCreatePort)
            return;

        foreach (Port p in GetComponentsInChildren<Port>(true))
        {
            if (p.RawMedium == PortMedium.Power)
                return;
        }

        // Port inaktiv anlegen, einstellen und erst dann einschalten (sonst laeuft sein Awake mit falschen Werten).
        GameObject go = new GameObject("BatterieAnschluss");
        go.SetActive(false);

        Transform parent = portPoint != null ? portPoint : transform;
        go.transform.SetParent(parent, false);

        Vector3 inv = InverseScale(parent);

        if (portPoint == null)
        {
            // Standard: an der Seite des Platzes, Kabel geht nach rechts ab. Der Versatz ist in Metern.
            Vector3 meters = new Vector3(slotSize.x * 0.5f + 0.02f, 0f, 0f);
            go.transform.position = slotPoint.TransformPoint(Vector3.zero) + transform.TransformDirection(Vector3.right) * meters.x;
            go.transform.rotation = transform.rotation * Quaternion.LookRotation(Vector3.right);
        }

        // Anklick-Kugel: 0,12 m echter Radius, unabhaengig von der Skalierung.
        SphereCollider sc = go.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = 0.12f * Mathf.Max(inv.x, inv.y, inv.z);

        Port port = go.AddComponent<Port>();
        port.Configure(PortMedium.Power, PortDirection.Both, 0f);
        port.SetCableSize(PortCableSize.Small);

        go.SetActive(true);
    }

    private void EnsureZone()
    {
        if (zone != null)
            return;

        GameObject z = new GameObject("BatterieZone");
        z.transform.SetParent(slotPoint, false);
        z.transform.localPosition = Vector3.zero;

        zone = z.AddComponent<BoxCollider>();
        zone.isTrigger = true;
        zone.size = Vector3.Scale(slotSize * 1.3f, InverseScale(zone.transform));
    }

    private void EnsureBaseModel()
    {
        if (!buildFallbackBase)
            return;

        // Gibt es schon ein Modell (ausser unserem Platz und Anzeige), nichts bauen.
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            if (r.GetComponent<ParticleSystemRenderer>() != null)
                continue;

            return;
        }

        GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube);
        b.name = "HalterungFallback";
        b.transform.SetParent(transform, false);
        Vector3 invB = InverseScale(transform);
        b.transform.localPosition = slotPoint.localPosition + Vector3.Scale(Vector3.down * (slotSize.y * 0.5f + 0.01f), invB);
        b.transform.localScale = Vector3.Scale(new Vector3(slotSize.x + 0.06f, 0.02f, slotSize.z + 0.06f), invB);
        b.GetComponent<Renderer>().sharedMaterial = TrackManager.MakeMaterial(new Color(0.3f, 0.3f, 0.33f), 0.3f);
    }

    private void BuildInsertedVisual()
    {
        if (insertedVisualObject != null)
        {
            visual = insertedVisualObject;
            visualRenderer = chargeIndicator;
            return;
        }

        if (insertedVisualPrefab != null)
        {
            visual = Instantiate(insertedVisualPrefab, slotPoint);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visualRenderer = chargeIndicator;
            return;
        }

        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = "BatterieEingesetzt";
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(slotPoint, false);
        g.transform.localScale = Vector3.Scale(slotSize, InverseScale(slotPoint));
        visualRenderer = g.GetComponent<Renderer>();
        visualRenderer.sharedMaterial = TrackManager.MakeMaterial(new Color(0.15f, 0.17f, 0.2f), 0.2f);
        visualRenderer.material.EnableKeyword("_EMISSION");
        visual = g;
    }

    // ---------- Aufnehmen ----------

    private void Update()
    {
        UpdateIndicator();

        if (inserted || NetSync.IsClient)
            return;

        scanTimer -= Time.deltaTime;

        if (scanTimer > 0f)
            return;

        scanTimer = 0.15f;
        Absorb();
    }

    private void Absorb()
    {
        if (zone == null)
            return;

        Transform t = zone.transform;
        Vector3 center = t.TransformPoint(zone.center);
        Vector3 scale = t.lossyScale;
        Vector3 half = Vector3.Scale(zone.size * 0.5f,
            new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));

        int n = Physics.OverlapBoxNonAlloc(center, half, buffer, t.rotation, ~0, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < n; i++)
        {
            BatteryItem item = buffer[i].GetComponentInParent<BatteryItem>();

            if (item == null)
                continue;

            // Getragene (kinematische) Batterien bleiben in der Hand.
            Rigidbody rb = item.GetComponent<Rigidbody>();

            if (rb == null || rb.isKinematic)
                continue;

            if (!NetItems.CanAct(item.gameObject))
                continue;

            Insert(item);
            return;
        }
    }

    private void Insert(BatteryItem item)
    {
        battery.SetCell(item.capacityKWh, item.StoredKWh, item.health);
        battery.Installed = true;
        inserted = true;

        NetItems.Consume(item.gameObject);
        ApplyVisual();
        PowerGrid.TopologyChanged();
    }

    // ---------- Herausnehmen ----------

    public string GetPrompt()
    {
        return Loc.T(inserted ? "battery.eject" : "battery.empty");
    }

    public void Interact()
    {
        // Nur Host / Einzelspiel nimmt heraus (die Batterie entsteht dort und wird allen gemeldet).
        if (!inserted || NetSync.IsClient)
            return;

        Eject();
    }

    private void Eject()
    {
        Transform p = ejectPoint != null ? ejectPoint : slotPoint;
        Vector3 pos = ejectPoint != null ? p.position : p.position + Vector3.up * (slotSize.y + 0.1f);
        Vector3 velocity = p.TransformDirection(ejectVelocity);

        GameObject prefab = batteryItemPrefab != null ? batteryItemPrefab : GetFallbackItemTemplate();
        bool usingFallback = batteryItemPrefab == null;

        GameObject go = NetItems.Spawn(prefab, pos, Quaternion.identity,
            usingFallback ? Vector3.zero : velocity, ItemKind.Battery, "", 0f, true);

        if (go != null)
        {
            if (usingFallback)
            {
                go.SetActive(true);

                Rigidbody rb = go.GetComponent<Rigidbody>();

                if (rb != null)
                    rb.AddForce(velocity, ForceMode.VelocityChange);
            }

            BatteryItem item = go.GetComponent<BatteryItem>();

            if (item != null)
                item.SetCell(battery.NominalCapacityKWh, battery.StoredKWh, battery.Health);
        }

        inserted = false;
        battery.Installed = false;
        ApplyVisual();
        PowerGrid.TopologyChanged();
    }

    // Einfacher Quader als Vorlage (inaktiv), wenn kein eigenes Prefab eingetragen ist.
    private GameObject GetFallbackItemTemplate()
    {
        if (fallbackItemTemplate != null)
            return fallbackItemTemplate;

        GameObject t = new GameObject("BatterieStueck");
        t.AddComponent<BatteryItem>();   // ergaenzt Rigidbody, Collider, Aufheben-Skript und Modell selbst
        t.transform.SetParent(null, true);
        t.SetActive(false);
        fallbackItemTemplate = t;
        return t;
    }

    // ---------- Anzeige ----------

    private void ApplyVisual()
    {
        if (visual != null)
            visual.SetActive(inserted);

        shownCharge = -1f;
    }

    private void UpdateIndicator()
    {
        if (!inserted || visualRenderer == null || battery == null)
            return;

        float c = battery.Charge01;

        if (Mathf.Abs(c - shownCharge) < 0.01f)
            return;

        shownCharge = c;

        if (block == null)
            block = new MaterialPropertyBlock();

        Color col = Color.Lerp(new Color(0.9f, 0.1f, 0.05f), new Color(0.1f, 0.9f, 0.2f), c);

        visualRenderer.GetPropertyBlock(block);
        block.SetColor("_Color", col);
        block.SetColor("_EmissionColor", col * indicatorBrightness);
        visualRenderer.SetPropertyBlock(block);
    }

    private void OnDestroy()
    {
        if (fallbackItemTemplate != null)
            Destroy(fallbackItemTemplate);
    }

    private void OnDrawGizmosSelected()
    {
        Transform p = slotPoint != null ? slotPoint : transform;
        Gizmos.color = new Color(0.2f, 0.9f, 0.3f);
        Gizmos.matrix = Matrix4x4.TRS(p.position, p.rotation, Vector3.one);   // echte Meter
        Gizmos.DrawWireCube(Vector3.zero, slotSize);
    }

    // ---------- Speichern ----------

    public void SaveState(StateBag bag)
    {
        bag.SetBool("in", inserted);
        bag.SetFloat("cap", battery != null ? battery.NominalCapacityKWh : 0f);
        bag.SetFloat("stored", battery != null ? battery.StoredKWh : 0f);
        bag.SetFloat("health", battery != null ? battery.Health : 1f);
    }

    public void LoadState(StateBag bag)
    {
        if (battery == null)
            battery = GetComponent<Battery>();

        bool now = bag.GetBool("in", inserted);

        if (now)
            battery.SetCell(bag.GetFloat("cap", battery.NominalCapacityKWh),
                            bag.GetFloat("stored", battery.StoredKWh),
                            bag.GetFloat("health", battery.Health));

        if (now != inserted)
        {
            inserted = now;
            battery.Installed = now;
            ApplyVisual();
            PowerGrid.TopologyChanged();
        }
    }
}