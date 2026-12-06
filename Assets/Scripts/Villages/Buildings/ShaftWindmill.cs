using UnityEngine;

// =====================================================================
//  ShaftWindmill: eine Windmuehle als ANTRIEB fuer das Wellennetz (wie die Dampfmaschine, aber mit Windkraft).
//
//  Ports: ein Wellen-Port (am Fuss des Turms). Hast du ein eigenes Modell mit einem Wellen-Port (Port-Stoff "Welle")
//  unter der Muehle, wird dieser benutzt. Sonst legt das Skript selbst einen an ("Port Offset" / "Port Yaw").
//
//  So arbeitet sie:
//   - Die Leistung haengt vom Wind ab (SkyController: Wind-Staerke 1 = Standardwind). Unter "Cut In Wind" steht sie,
//     bei "Rated Wind" gibt sie die volle "Rated Power KW" ab. Dazwischen steigt die Leistung weich an.
//   - Das Drehmoment ist am groessten im Stillstand und faellt mit der Drehzahl (wie bei der Dampfmaschine).
//     Ohne Last dreht sie bis "Rated Rpm" mal "No Load Factor". Es gibt keinen Regler: Schwankt der Wind,
//     schwankt auch die Drehzahl. Mit Getriebe/Kupplung (ShaftGearbox/ShaftClutch) und einer Last
//     (Generator, Pumpe, Foerderband) laeuft sie ruhiger.
//   - Die Fluegel (WindmillWind) drehen sich passend zur Wellendrehzahl, sobald eine Welle angeschlossen ist.
//
//  Passende Werte: Generator-Nenndrehzahl = "Rated Rpm" der Muehle (oder ein Getriebe dazwischen).
// =====================================================================
public class ShaftWindmill : MonoBehaviour, IShaftDevice
{
    [Header("Leistung")]
    [Tooltip("Leistung (kW) bei Nennwind und Nenndrehzahl.")]
    [SerializeField] private float ratedPowerKW = 40f;

    [Tooltip("Drehzahl, bei der die Nennleistung abgegeben wird (U/min).")]
    [SerializeField] private float ratedRpm = 1500f;

    [Tooltip("Leerlaufdrehzahl im Verhaeltnis zur Nenndrehzahl (1.3 = dreht ohne Last bis 130 %).")]
    [SerializeField] private float noLoadFactor = 1.3f;

    [Header("Wind")]
    [Tooltip("Unter dieser Windstaerke steht die Muehle (1 = Standardwind des SkyControllers).")]
    [SerializeField] private float cutInWind = 0.35f;

    [Tooltip("Ab dieser Windstaerke gibt sie die volle Leistung ab.")]
    [SerializeField] private float ratedWind = 1.5f;

    [Header("Mechanik")]
    [Tooltip("Traegheit der Fluegel und Welle in kg*m^2 (gross = laeuft traege an und aus).")]
    [SerializeField] private float inertia = 40f;

    [Tooltip("Reibung in Nm bei Nenndrehzahl.")]
    [SerializeField] private float frictionNm = 4f;

    [Header("Wellen-Anschluss (nur wenn das Modell keinen eigenen Wellen-Port hat)")]
    [Tooltip("Lage des Wellen-Anschlusses relativ zur Muehle (Meter).")]
    [SerializeField] private Vector3 portOffset = new Vector3(0f, 1.1f, 3.1f);

    [Tooltip("Richtung des Anschlusses in Grad um die Hochachse (0 = nach +Z, vorn).")]
    [SerializeField] private float portYaw = 0f;

    [Tooltip("An: Der Anschluss nimmt Wellen aus jeder Richtung an (Kugelgelenk). " +
             "Aus: Die Welle muss innerhalb von 45 Grad vor dem Anschluss liegen, wie bei anderen Maschinen.")]
    [SerializeField] private bool anyAngle = true;

    [Header("Anzeige")]
    [SerializeField] private bool showDebugInfo = true;
    [SerializeField] private float debugDistance = 10f;
    [SerializeField] private float debugHeight = 3f;

    private float rpm;
    private float windFactor = 1f;
    private float powerAvailableKW;
    private float powerKW;
    private Port shaftPort;
    private Transform spinner;      // drehender Wellenstumpf (Optik)
    private float spinAngle;

    public float Rpm { get { return rpm; } }

    // Nenndrehzahl (fuer die Fluegel-Animation)
    public float RatedRpm { get { return ratedRpm; } }

    // Ist eine Welle angeschlossen?
    public bool IsConnected { get { return shaftPort != null && shaftPort.IsConnected; } }

    // Aktuelle Windstaerke (1 = Standardwind)
    public float WindFactor { get { return windFactor; } }

    // Wie viel Leistung (0 bis 1) der Wind gerade hergibt.
    private float WindPowerFraction
    {
        get { return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(cutInWind, Mathf.Max(cutInWind + 0.01f, ratedWind), windFactor)); }
    }

    // ---------- IShaftDevice ----------

    public float ShaftInertia { get { return inertia; } }

    public float ShaftRpm
    {
        get { return rpm; }
        set { rpm = Mathf.Max(0f, value); }
    }

    public float ShaftTorque(float r)
    {
        float friction = frictionNm * Mathf.Clamp01(r / Mathf.Max(1f, ratedRpm));

        float p = ratedPowerKW * WindPowerFraction;

        if (p <= 0.001f)
            return -friction;

        // Stillstandsmoment so, dass bei Nenndrehzahl genau die verfuegbare Leistung herauskommt.
        float omega = ratedRpm * Mathf.PI / 30f;
        float share = 1f - 1f / Mathf.Max(1.01f, noLoadFactor);
        float stall = p * 1000f / Mathf.Max(1f, omega * share);

        float noLoad = ratedRpm * Mathf.Max(1.01f, noLoadFactor);
        float curve = Mathf.Max(0f, 1f - r / noLoad);

        return stall * curve - friction;
    }

    public void ShaftTick(float r, float dt)
    {
        rpm = r;
    }

    // ---------- Unity ----------

    private void Awake()
    {
        // Eigener Wellen-Port im Modell? Sonst einen anlegen (muss vor OnEnable existieren, damit das Netz ihn findet).
        foreach (Port p in GetComponentsInChildren<Port>(true))
        {
            if (p.RawMedium == PortMedium.Shaft)
            {
                shaftPort = p;
                break;
            }
        }

        if (shaftPort == null)
            shaftPort = CreatePort();

        // Auch ein eigener Port im Modell bekommt das Kugelgelenk, wenn es hier eingeschaltet ist.
        if (anyAngle)
            shaftPort.ShaftAnyAngle = true;
    }

    // Setzt den selbst angelegten Wellen-Port an eine andere Stelle (z. B. passend zum Turmradius).
    public void PlacePort(Vector3 localOffset)
    {
        portOffset = localOffset;

        if (shaftPort != null && shaftPort.transform.parent == transform)
            shaftPort.transform.localPosition = localOffset;
    }

    private Port CreatePort()
    {
        GameObject go = new GameObject("WellenPort");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = portOffset;
        go.transform.localRotation = Quaternion.Euler(0f, portYaw, 0f);

        SphereCollider col = go.AddComponent<SphereCollider>();
        col.isTrigger = true;
        col.radius = 0.2f;

        Port port = go.AddComponent<Port>();
        port.Configure(PortMedium.Shaft, PortDirection.Both, 0f);

        // Sichtbarer Wellenstumpf, damit man den Anschluss findet. Er dreht sich mit der Welle (Querbalken als Marke).
        GameObject holder = new GameObject("Drehteil");
        holder.transform.SetParent(go.transform, false);
        holder.transform.localPosition = new Vector3(0f, 0f, -0.35f);
        spinner = holder.transform;

        Material steel = TrackManager.MakeMaterial(new Color(0.55f, 0.55f, 0.58f), 0f);
        Material dark = TrackManager.MakeMaterial(new Color(0.15f, 0.15f, 0.17f), 0f);

        GameObject stub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stub.name = "Wellenstumpf";
        stub.transform.SetParent(holder.transform, false);
        stub.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        stub.transform.localScale = new Vector3(0.28f, 0.35f, 0.28f);   // 0,7 m lang: reicht vom Port bis in den Turm
        Destroy(stub.GetComponent<Collider>());
        stub.GetComponent<Renderer>().sharedMaterial = steel;

        GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.name = "Marke";
        bar.transform.SetParent(holder.transform, false);
        bar.transform.localPosition = new Vector3(0f, 0f, 0.36f);
        bar.transform.localScale = new Vector3(0.42f, 0.06f, 0.04f);
        Destroy(bar.GetComponent<Collider>());
        bar.GetComponent<Renderer>().sharedMaterial = dark;

        return port;
    }

    private void OnEnable()
    {
        ShaftGrid.Register(this);
    }

    private void OnDisable()
    {
        ShaftGrid.Unregister(this);
    }

    private void Update()
    {
        SkyController sky = SkyController.Instance;
        windFactor = sky != null ? sky.WindSpeed / 0.01f : 1f;

        // Der Wellenstumpf dreht sich sichtbar mit (nur Optik, langsamer als echt, sonst flimmert er).
        if (spinner != null)
        {
            spinAngle = Mathf.Repeat(spinAngle + rpm * 6f * 0.08f * Time.deltaTime, 360f);
            spinner.localRotation = Quaternion.Euler(0f, 0f, spinAngle);
        }

        float omega = rpm * Mathf.PI / 30f;
        powerKW = Mathf.Max(0f, ShaftTorque(rpm) * omega / 1000f);
        powerAvailableKW = ratedPowerKW * WindPowerFraction;
    }

    private void OnGUI()
    {
        if (!showDebugInfo || !IsConnected)
            return;

        Camera cam = TrackManager.Instance != null ? TrackManager.Instance.PlayerCamera : null;

        if (cam == null)
            cam = Camera.main;

        if (cam == null)
            return;

        Vector3 world = transform.position + Vector3.up * debugHeight;

        if ((world - cam.transform.position).sqrMagnitude > debugDistance * debugDistance)
            return;

        Vector3 screen = cam.WorldToScreenPoint(world);

        if (screen.z <= 0f)
            return;

        string text = Loc.T("shaftwindmill.info", windFactor.ToString("F1"), rpm.ToString("F0"),
            powerKW.ToString("F1"), powerAvailableKW.ToString("F0"));

        GameSettings.DrawBoxAbove(screen, text);
    }
}