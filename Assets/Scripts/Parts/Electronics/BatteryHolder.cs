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
    // Wo das Scharnier der Klappe sitzt (in den eigenen Achsen der Klappe, am Rand ihres Modells).
    public enum HatchHinge { OwnPivot, MinusX, PlusX, MinusY, PlusY, MinusZ, PlusZ }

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

    [Header("Klappe (optional)")]
    [Tooltip("Die Klappe des Batteriefachs: ein Kind-Objekt der Halterung. Der Ursprung (Pivot) dieses Objekts ist das Scharnier - " +
             "oder trage unten 'Hatch Pivot' ein. Leer = keine Klappe, Batterie geht jederzeit rein und raus.")]
    public Transform hatch;

    [Tooltip("Optional: leeres Kind-Objekt auf der Scharnierlinie. Die Klappe dreht dann um diesen Punkt (statt um ihren eigenen Ursprung).")]
    public Transform hatchPivot;

    [Tooltip("Scharnier am RAND der Klappe, ganz ohne eigenen Pivot-Punkt: Welche Seite der Klappe (in den eigenen Achsen der Klappe) " +
             "das Scharnier ist. 'Own Pivot' = die Klappe dreht um ihren eigenen Ursprung (oft die Mitte: dann wirkt sie wie eine Drehtuer). " +
             "'Hatch Pivot' (oben) hat Vorrang. Die gelbe Linie in der Scene-Ansicht zeigt das Scharnier.")]
    public HatchHinge hatchHingeEdge = HatchHinge.OwnPivot;

    [Tooltip("Drehachse = Richtung der Scharnierlinie, im Raum des Scharniers (Pivot bzw. Klappe), z. B. X = (1,0,0). " +
             "Sie muss quer zur gewaehlten Scharnier-Seite liegen (Scharnier an +Z/-Z: Achse X oder Y; an +X/-X: Achse Y oder Z; " +
             "an +Y/-Y: Achse X oder Z). Das Vorzeichen des Winkels dreht die Richtung um.")]
    public Vector3 hatchAxis = Vector3.right;

    [Tooltip("Oeffnungswinkel in Grad (negativ = andere Richtung).")]
    public float hatchOpenAngle = 100f;

    [Tooltip("An: Die Klappe bekommt eine eigene, einstellbare Anklick-Box (statt der Collider des Modells). " +
             "Auf diese Box zielt man, um die Klappe zu oeffnen/schliessen. Cyan Linie in der Scene-Ansicht.")]
    public bool hatchOwnHitbox = true;

    [Tooltip("Groesse der Anklick-Box der Klappe in METERN (in den eigenen Achsen der Klappe).")]
    public Vector3 hatchHitSize = new Vector3(0.2f, 0.05f, 0.15f);

    [Tooltip("Mitte der Anklick-Box, in Metern von der Mitte des Klappen-Objekts aus (eigene Achsen der Klappe).")]
    public Vector3 hatchHitCenter = Vector3.zero;

    [Tooltip("An: Die vorhandenen Collider der Klappe (aus dem Modell) werden abgeschaltet, damit nur die eigene Box zaehlt.")]
    public bool hatchDisableOtherColliders = true;

    [Tooltip("Dauer des Oeffnens/Schliessens in Sekunden.")]
    [Min(0.05f)] public float hatchSeconds = 0.4f;

    [Tooltip("An: Die Klappe ist beim Start offen.")]
    public bool hatchStartsOpen = false;

    [Tooltip("An: Nach dem Einsetzen einer Batterie schliesst sich die Klappe von selbst.")]
    public bool hatchClosesAfterInsert = true;

    [Header("Netz")]
    [Tooltip("An: Die eingesteckte Batterie traegt das Netz auch allein (ohne Erzeuger, ohne Inselschalter), z. B. fuer eine einzelne Lampe. " +
             "Aus: Sie braucht einen Erzeuger oder den 'Island Switch' am Battery-Skript.")]
    public bool alwaysGridForming = true;

    [Header("Herausnehmen")]
    [Tooltip("Hier erscheint die Batterie beim Herausnehmen. Leer = ueber dem Platz.")]
    public Transform ejectPoint;

    [Tooltip("Das lose Batterie-Prefab (mit BatteryItem). Leer = einfacher Ersatz-Quader. " +
             "Fuer Speichern/Mehrspieler muss es in 'Item Prefabs' am SaveSystem stehen.")]
    public GameObject batteryItemPrefab;

    [Tooltip("Alternative zum Feld oben: Name eines Prefabs im Ordner 'Resources' (ohne Endung), z. B. 'Battery'. " +
             "Hilft, wenn Unity das Prefab nicht ins Feld laesst (zyklischer Verweis, z. B. wenn der Halter " +
             "selbst im Batterie-Prefab steckt). Wird nur benutzt, wenn das Feld oben leer ist.")]
    public string batteryItemResourceName = "";

    [Tooltip("An: Die herausgenommene Batterie liegt gleich in der Hand des Spielers (wenn die Hand frei ist).")]
    public bool holdOnEject = true;

    [Tooltip("Schwung beim Herausnehmen (lokal, m/s).")]
    public Vector3 ejectVelocity = new Vector3(0f, 1.2f, 0.4f);

    private Battery battery;
    private bool inserted;

    // Klappe: 0 = zu, 1 = offen. "hatchOpen" ist der Wunschzustand, "hatchT" der aktuelle Stand der Bewegung.
    private bool hatchOpen;
    private float hatchT;
    private Vector3 hatchBasePosLocal, hatchPivotPosLocal, hatchAxisLocal;
    private Quaternion hatchBaseRotLocal;
    private bool hatchReady;
    private float closeAt = -1f;
    private BoxCollider hatchBox;
    private GameObject visual;
    private Renderer visualRenderer;
    private MaterialPropertyBlock block;
    private float shownCharge = -1f;
    private float scanTimer;
    private GameObject lastEjected;   // gerade herausgenommene Batterie: wird nicht sofort wieder aufgenommen
    private GameObject fallbackItemTemplate;
    private static readonly Collider[] buffer = new Collider[32];

    public bool HasBattery { get { return inserted; } }

    // ---------- Anvisieren (Linksklick mit Batterie in der Hand) ----------

    private static readonly System.Collections.Generic.List<BatteryHolder> all = new System.Collections.Generic.List<BatteryHolder>();

    private void OnEnable() { if (!all.Contains(this)) all.Add(this); }
    private void OnDisable() { all.Remove(this); }

    [Tooltip("Wie weit (Meter) man die Halterung anvisieren darf, um eine Batterie per Linksklick einzusetzen.")]
    public float insertReach = 3f;

    // Die freie Halterung, auf die der Spieler gerade zielt (nur wenn er eine tragbare Batterie in der Hand hat), sonst null.
    public static BatteryHolder AimedHolder()
    {
        if (all.Count == 0)
            return null;

        Camera cam = Camera.main;

        if (cam == null)
            return null;

        BatteryHolder best = null;
        float bestDist = float.MaxValue;
        Ray ray = new Ray(cam.transform.position, cam.transform.forward);

        // Zusaetzlich zaehlt jeder Treffer auf einem Collider der Halterung (Klappe, Gehaeuse, Platz) als "gezielt".
        RaycastHit[] hits = Physics.RaycastAll(ray, 6f, ~0, QueryTriggerInteraction.Collide);

        for (int i = 0; i < hits.Length; i++)
        {
            BatteryHolder h = hits[i].collider.GetComponentInParent<BatteryHolder>();

            if (h == null || h.inserted || NetSync.IsClient || !h.HatchAllows)
                continue;

            if (hits[i].distance <= h.insertReach && hits[i].distance < bestDist)
            {
                bestDist = hits[i].distance;
                best = h;
            }
        }

        if (best != null)
            return best;

        for (int i = 0; i < all.Count; i++)
        {
            BatteryHolder h = all[i];

            if (h == null || h.inserted || NetSync.IsClient || !h.HatchAllows)
                continue;

            float d;

            if (h.RayHitsSlot(ray, out d) && d < bestDist)
            {
                bestDist = d;
                best = h;
            }
        }

        return best;
    }

    // Fehlersuche: Warum wird beim Linksklick keine Halterung gefunden? (Text fuer die Konsole)
    public static string DescribeAim()
    {
        Camera cam = Camera.main;

        if (cam == null)
            return "Keine Kamera mit Tag 'MainCamera' gefunden.";

        if (all.Count == 0)
            return "Keine aktive BatteryHolder-Halterung in der Szene.";

        RaycastHit[] hits = Physics.RaycastAll(new Ray(cam.transform.position, cam.transform.forward), 6f, ~0, QueryTriggerInteraction.Collide);
        string txt = "Halterungen: " + all.Count + ", Treffer im Blick: " + hits.Length;

        for (int i = 0; i < hits.Length; i++)
        {
            BatteryHolder h = hits[i].collider.GetComponentInParent<BatteryHolder>();

            if (h != null)
                txt += " | " + h.name + ": Abstand " + hits[i].distance.ToString("0.00") + " (max " + h.insertReach + "), Klappe offen=" + h.HatchAllows + ", schon eingesetzt=" + h.inserted + ", Client=" + NetSync.IsClient;
        }

        return txt;
    }

    // Trifft der Blick die (etwas grosszuegig vergroesserte) Box des Batterie-Platzes?
    private bool RayHitsSlot(Ray ray, out float dist)
    {
        dist = 0f;

        Transform t = slotPoint != null ? slotPoint : transform;
        Quaternion inv = Quaternion.Inverse(t.rotation);

        // Im Raum des Platzes in echten Metern (ohne Skalierung)
        Ray local = new Ray(inv * (ray.origin - t.position), inv * ray.direction);

        // Grosszuegig zielen: Der Platz ist klein, deshalb deutlich groesser machen.
        Bounds b = new Bounds(Vector3.zero, slotSize + new Vector3(0.25f, 0.25f, 0.25f));

        if (!b.IntersectRay(local, out dist))
            return false;

        return dist <= insertReach;
    }

    // Die getragene Batterie einsetzen (Linksklick). Die Hand wird frei, die Ladung geht in die Halterung.
    public void InsertHeld(BatteryItem item)
    {
        if (item == null || inserted || NetSync.IsClient || !HatchAllows)
            return;

        Insert(item);
    }

    private void Awake()
    {
        battery = GetComponent<Battery>();

        if (slotPoint == null)
            slotPoint = transform;

        inserted = startWithBattery;
        battery.Installed = inserted;
        battery.ForceGridForming = alwaysGridForming;

        SetupHatch();
        EnsurePort();
        EnsureZone();
        AddHandle(zone != null ? zone.gameObject : null, false);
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

        // Schutz gegen Endlosschleife: Das Einsteck-Modell darf keine Halterung oder Batterie enthalten.
        if (insertedVisualPrefab != null &&
            (insertedVisualPrefab.GetComponentInChildren<BatteryHolder>(true) != null ||
             insertedVisualPrefab.GetComponentInChildren<BatteryItem>(true) != null))
        {
            Debug.LogError("BatteryHolder: 'Inserted Visual Prefab' darf keine BatteryHolder/BatteryItem enthalten (Endlosschleife). Es wird ignoriert.", this);
            insertedVisualPrefab = null;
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

    // ---------- Klappe ----------

    // Gibt es eine Klappe, und ist sie offen genug? Ohne Klappe geht immer alles.
    private bool HatchAllows { get { return hatch == null || hatchT > 0.85f; } }

    private void SetupHatch()
    {
        if (hatch == null)
            return;

        // Ausgangslage (geschlossen) im Raum der Halterung merken, damit alles mitgeht, wenn die Halterung bewegt wird.
        Transform hinge = hatchPivot != null ? hatchPivot : hatch;
        hatchBasePosLocal = transform.InverseTransformPoint(hatch.position);
        hatchBaseRotLocal = Quaternion.Inverse(transform.rotation) * hatch.rotation;

        // Drehpunkt: eigener Pivot-Punkt, sonst der Rand der Klappe (Scharnier-Seite), sonst der Ursprung der Klappe.
        Vector3 hingeWorld = hinge.position;

        if (hatchPivot == null && hatchHingeEdge != HatchHinge.OwnPivot)
        {
            Vector3 edge;

            if (TryHatchEdgePoint(out edge))
                hingeWorld = hatch.TransformPoint(edge);
        }

        hatchPivotPosLocal = transform.InverseTransformPoint(hingeWorld);
        Vector3 axisWorld = hinge.TransformDirection(hatchAxis.sqrMagnitude > 0.0001f ? hatchAxis : Vector3.right);
        hatchAxisLocal = transform.InverseTransformDirection(axisWorld).normalized;

        hatchOpen = hatchStartsOpen;
        hatchT = hatchOpen ? 1f : 0f;
        hatchReady = true;
        ApplyHatch();
        BuildHatchBox();
    }

    // Eigene Anklick-Box an der Klappe. Sie bewegt sich mit der Klappe mit, ist ein Trigger und gehoert zur Halterung (E trifft sie).
    private void BuildHatchBox()
    {
        if (!hatchOwnHitbox)
            return;

        if (hatchDisableOtherColliders)
        {
            foreach (Collider c in hatch.GetComponentsInChildren<Collider>(true))
                c.enabled = false;
        }

        GameObject go = new GameObject("KlappeAnklickBox");
        go.transform.SetParent(hatch, false);
        Vector3 inv = InverseScale(hatch);

        AddHandle(go, true);
        hatchBox = go.AddComponent<BoxCollider>();
        hatchBox.isTrigger = true;
        hatchBox.center = Vector3.Scale(hatchHitCenter, inv);
        hatchBox.size = Vector3.Scale(hatchHitSize, inv);
    }

    // Rand der Klappe in ihren eigenen Achsen (Mitte der gewaehlten Seite der Modell-Grenzen).
    private bool TryHatchEdgePoint(out Vector3 point)
    {
        point = Vector3.zero;
        bool any = false;
        Bounds b = new Bounds();

        foreach (MeshFilter mf in hatch.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null)
                continue;

            Bounds mb = mf.sharedMesh.bounds;
            Vector3 c = mb.center, e = mb.extents;

            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                Vector3 p = hatch.InverseTransformPoint(mf.transform.TransformPoint(corner));

                if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                else b.Encapsulate(p);
            }
        }

        if (!any)
            return false;

        point = b.center;

        switch (hatchHingeEdge)
        {
            case HatchHinge.MinusX: point.x = b.min.x; break;
            case HatchHinge.PlusX: point.x = b.max.x; break;
            case HatchHinge.MinusY: point.y = b.min.y; break;
            case HatchHinge.PlusY: point.y = b.max.y; break;
            case HatchHinge.MinusZ: point.z = b.min.z; break;
            case HatchHinge.PlusZ: point.z = b.max.z; break;
        }

        return true;
    }

    private void UpdateHatch()
    {
        if (!hatchReady)
            return;

        // Automatisch schliessen, nachdem eine Batterie eingesetzt wurde.
        if (closeAt >= 0f && Time.time >= closeAt)
        {
            closeAt = -1f;
            hatchOpen = false;
        }

        float target = hatchOpen ? 1f : 0f;

        if (Mathf.Approximately(hatchT, target))
            return;

        hatchT = Mathf.MoveTowards(hatchT, target, Time.deltaTime / Mathf.Max(0.05f, hatchSeconds));
        ApplyHatch();
    }

    // Klappe um das Scharnier drehen (weich ein- und ausgeblendet).
    private void ApplyHatch()
    {
        if (!hatchReady || hatch == null)
            return;

        float angle = hatchOpenAngle * Mathf.SmoothStep(0f, 1f, hatchT);
        Quaternion r = Quaternion.AngleAxis(angle, transform.TransformDirection(hatchAxisLocal));

        Vector3 pivot = transform.TransformPoint(hatchPivotPosLocal);
        Vector3 basePos = transform.TransformPoint(hatchBasePosLocal);
        Quaternion baseRot = transform.rotation * hatchBaseRotLocal;

        hatch.SetPositionAndRotation(pivot + r * (basePos - pivot), r * baseRot);
    }

    // ---------- Aufnehmen ----------

    private void Update()
    {
        UpdateIndicator();
        UpdateHatch();

        // Mit eigener Klappen-Box: Der grosse Platz-Collider ist nur anvisierbar, solange die Klappe offen ist
        // (zum Herausnehmen). Die Annahme von Batterien rechnet mit Zahlen und braucht ihn nicht.
        if (hatch != null && hatchOwnHitbox && zone != null)
            zone.enabled = hatchOpen;

        if (inserted || NetSync.IsClient || !HatchAllows)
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
        bool sawEjected = false;

        for (int i = 0; i < n; i++)
        {
            BatteryItem item = buffer[i].GetComponentInParent<BatteryItem>();

            if (item == null)
                continue;

            // Die eben herausgenommene Batterie liegt noch im Platz: ignorieren, bis sie ihn verlassen hat.
            if (item.gameObject == lastEjected)
            {
                sawEjected = true;
                continue;
            }

            // Getragene (kinematische) Batterien bleiben in der Hand.
            Rigidbody rb = item.GetComponent<Rigidbody>();

            if (rb == null || rb.isKinematic)
                continue;

            if (!NetItems.CanAct(item.gameObject))
                continue;

            Insert(item);
            return;
        }

        if (!sawEjected)
            lastEjected = null;
    }

    private void Insert(BatteryItem item)
    {
        battery.SetCell(item.capacityKWh, item.StoredKWh, item.health);
        battery.Installed = true;
        inserted = true;

        NetItems.Consume(item.gameObject);
        ApplyVisual();
        PowerGrid.TopologyChanged();

        if (hatch != null && hatchClosesAfterInsert)
            closeAt = Time.time + 0.5f;
    }

    // ---------- Herausnehmen ----------

    // Haengt an eine Klick-Box einen Helfer, der F je nach Ziel (Klappe oder Platz) unterschiedlich belegt.
    private void AddHandle(GameObject target, bool isHatch)
    {
        if (target == null)
            return;

        BatteryHolderHandle hd = target.GetComponent<BatteryHolderHandle>();

        if (hd == null)
            hd = target.AddComponent<BatteryHolderHandle>();

        hd.holder = this;
        hd.isHatch = isHatch;
    }

    // Hinweistext fuer F, wenn die Klappe (isHatch) oder der Batterie-Platz anvisiert wird.
    public string HandlePrompt(bool isHatch)
    {
        if (hatch == null)
            return GetPrompt();

        if (isHatch)
            return Loc.T(hatchOpen ? "battery.hatch.close" : "battery.hatch.open");

        if (!hatchOpen)
            return Loc.T("battery.hatch.open");

        return Loc.T(inserted ? "battery.eject" : "battery.empty");
    }

    public void HandleInteract(bool isHatch)
    {
        if (hatch == null)
        {
            Interact();
            return;
        }

        if (hatchT > 0.01f && hatchT < 0.99f)
            return;

        // Klappe anvisiert: einfach auf / zu.
        if (isHatch || !hatchOpen)
        {
            hatchOpen = !hatchOpen;
            closeAt = -1f;
            return;
        }

        // Platz anvisiert (Klappe offen): Batterie heraus, sonst Klappe schliessen.
        if (inserted)
        {
            if (!NetSync.IsClient)
                Eject();
        }
        else
        {
            hatchOpen = false;
        }
    }

    public string GetPrompt()
    {
        if (hatch != null)
        {
            if (!hatchOpen)
                return Loc.T("battery.hatch.open");

            return Loc.T(inserted ? "battery.eject" : "battery.hatch.close");
        }

        return Loc.T(inserted ? "battery.eject" : "battery.empty");   // "empty": Hinweis nennt auch den Linksklick
    }

    public void Interact()
    {
        // Mit Klappe: zu -> oeffnen. Offen und Batterie drin -> herausnehmen. Offen und leer -> schliessen.
        if (hatch != null)
        {
            // Klappe bewegt sich noch: nichts tun
            if (hatchT > 0.01f && hatchT < 0.99f)
                return;

            if (!hatchOpen)
            {
                hatchOpen = true;
                closeAt = -1f;
                return;
            }

            if (!inserted)
            {
                hatchOpen = false;
                return;
            }
        }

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

        GameObject itemPrefab = batteryItemPrefab;

        if (itemPrefab == null && !string.IsNullOrEmpty(batteryItemResourceName))
        {
            itemPrefab = Resources.Load<GameObject>(batteryItemResourceName);

            if (itemPrefab == null)
                Debug.LogWarning("BatteryHolder: Kein Prefab '" + batteryItemResourceName + "' in einem Resources-Ordner gefunden.", this);
        }

        GameObject prefab = itemPrefab != null ? itemPrefab : GetFallbackItemTemplate();
        bool usingFallback = itemPrefab == null;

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

            lastEjected = go;

            BatteryItem item = go.GetComponent<BatteryItem>();

            if (item != null)
                item.SetCell(battery.NominalCapacityKWh, battery.StoredKWh, battery.Health);

            // Direkt in die Hand des Spielers (nur wer selbst bedient hat; Hand muss frei sein).
            if (holdOnEject)
            {
                CollectibleCoal c = go.GetComponent<CollectibleCoal>();

                if (c != null)
                    CoalPickup.HoldItem(c);
            }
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
        // Scharnier der Klappe (gelb): nur im Editor ausserhalb des Spiels aussagekraeftig.
        if (hatch != null && !Application.isPlaying)
        {
            Transform hg = hatchPivot != null ? hatchPivot : hatch;
            Vector3 hp = hg.position;
            Vector3 edge;

            if (hatchPivot == null && hatchHingeEdge != HatchHinge.OwnPivot && TryHatchEdgePoint(out edge))
                hp = hatch.TransformPoint(edge);

            Vector3 ax = hg.TransformDirection(hatchAxis.sqrMagnitude > 0.0001f ? hatchAxis.normalized : Vector3.right);
            Gizmos.color = new Color(1f, 0.9f, 0.1f);
            Gizmos.DrawLine(hp - ax * 0.15f, hp + ax * 0.15f);
            Gizmos.DrawWireSphere(hp, 0.015f);

            if (hatchOwnHitbox)
            {
                Vector3 s = hatch.lossyScale;
                Vector3 inv = new Vector3(1f / Mathf.Max(0.0001f, Mathf.Abs(s.x)), 1f / Mathf.Max(0.0001f, Mathf.Abs(s.y)), 1f / Mathf.Max(0.0001f, Mathf.Abs(s.z)));
                Gizmos.color = Color.cyan;
                Gizmos.matrix = Matrix4x4.TRS(hatch.TransformPoint(Vector3.Scale(hatchHitCenter, inv)), hatch.rotation, Vector3.one);
                Gizmos.DrawWireCube(Vector3.zero, hatchHitSize);
                Gizmos.matrix = Matrix4x4.identity;
            }
        }

        Transform p = slotPoint != null ? slotPoint : transform;
        Gizmos.color = new Color(0.2f, 0.9f, 0.3f);
        Gizmos.matrix = Matrix4x4.TRS(p.position, p.rotation, Vector3.one);   // echte Meter
        Gizmos.DrawWireCube(Vector3.zero, slotSize);
    }

    // ---------- Speichern ----------

    public void SaveState(StateBag bag)
    {
        bag.SetBool("in", inserted);
        bag.SetBool("hatch", hatchOpen);
        bag.SetFloat("cap", battery != null ? battery.NominalCapacityKWh : 0f);
        bag.SetFloat("stored", battery != null ? battery.StoredKWh : 0f);
        bag.SetFloat("health", battery != null ? battery.Health : 1f);
    }

    public void LoadState(StateBag bag)
    {
        if (battery == null)
            battery = GetComponent<Battery>();

        if (hatchReady)
        {
            hatchOpen = bag.GetBool("hatch", hatchOpen);
            hatchT = hatchOpen ? 1f : 0f;
            ApplyHatch();
        }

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