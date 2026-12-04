using UnityEngine;

// Trafo bzw. Netzstation: Sie trennt die Freileitung (Masten) vom Ortsnetz. Hinter ihr haengen die
// Haeuser eines Bezirks. Sie hat zwei Strom-Ports: "Netz" (zur Freileitung) und "Ortsnetz" (zu den Haeusern).
//
// Fuer das Stromnetz ist sie eine Trennstelle (wie eine Sicherung) mit eigener Leistungsgrenze:
//  - Ueber der Grenze erwaermt sie sich und loest aus. Dann ist der ganze Bezirk dunkel, aber nur dieser.
//    Deshalb macht es Sinn, ein grosses Dorf auf mehrere Trafos aufzuteilen.
//  - Nach einer Wartezeit schaltet der Netzbetreiber automatisch wieder ein (einstellbar, 0 = nur von Hand).
//    Ist die Last dann immer noch zu hoch, loest sie erneut aus.
//  - Den Hebel kann man von Hand ausschalten (zum Trennen eines Bezirks) und wieder einschalten.
//
// Prefab: leeres Objekt mit diesem Skript reicht (Platzhalter-Gehaeuse und Ports entstehen zur Laufzeit,
// wenn keine eigenen Power-Ports da sind). Eigenes Modell: zwei eigene Power-Ports als Kinder anlegen,
// die ERSTE ist die Netzseite, die ZWEITE das Ortsnetz.
public class PowerTransformer : MonoBehaviour, IPowerGate, ISaveable
{
    [Header("Leistung")]
    [SerializeField, Min(1f)] private float ratingKW = 40f;
    [Tooltip("Nach wie vielen Sekunden loest sie bei doppelter Last aus?")]
    [SerializeField, Min(0.1f)] private float tripSecondsAtDoubleLoad = 4f;
    [SerializeField, Min(0.1f)] private float coolSeconds = 12f;

    [Header("Wiedereinschalten durch den Netzbetreiber")]
    [Tooltip("Nach so vielen Sekunden wird nach einer Ausloesung automatisch wieder eingeschaltet. 0 = nur von Hand.")]
    [SerializeField, Min(0f)] private float autoResetSeconds = 30f;

    [Header("Platzhalter-Gehaeuse")]
    [SerializeField] private Vector3 housingSize = new Vector3(1.2f, 1.6f, 1.0f);
    [SerializeField] private Color housingColor = new Color(0.55f, 0.58f, 0.60f);

    [Header("Anzeigelampe (optional)")]
    [SerializeField] private Renderer indicator;
    [SerializeField] private Color closedColor = new Color(0.2f, 0.85f, 0.2f);
    [SerializeField] private Color warmColor = new Color(1f, 0.7f, 0.1f);
    [SerializeField] private Color trippedColor = new Color(0.95f, 0.15f, 0.1f);
    [SerializeField] private Color openColor = new Color(0.45f, 0.45f, 0.45f);

    [Header("Debug-Anzeige")]
    [SerializeField] private bool showDebugInfo = true;
    [SerializeField] private float debugDistance = 8f;
    [SerializeField] private float debugHeight = 2.2f;

    private MachineSwitch handle;
    private float heat;
    private float flowKW;
    private float reportedFlow;
    private bool tripped;
    private bool lastConducting;
    private float trippedFor;
    private int tripCount;

    public float RatingKW => ratingKW;
    public float FlowKW => flowKW;
    public bool IsTripped => tripped;
    public int TripCount => tripCount;

    public bool IsConducting => !tripped && (handle == null || handle.IsOn);

    public void ReportFlow(float kw)
    {
        reportedFlow = kw;
    }

    private void Awake()
    {
        if (GetComponentInChildren<Port>(true) == null)
            BuildPlaceholder();

        handle = GetComponentInChildren<MachineSwitch>();

        if (handle == null)
        {
            handle = gameObject.AddComponent<MachineSwitch>();
            handle.Label = "@trafo.label";
        }

        lastConducting = IsConducting;
    }

    private void OnEnable()
    {
        handle.Changed += OnHandleChanged;
        PowerGrid.Register(this);
    }

    private void OnDisable()
    {
        if (handle != null)
            handle.Changed -= OnHandleChanged;

        PowerGrid.Unregister(this);
    }

    private void OnHandleChanged(bool on)
    {
        if (on)
        {
            tripped = false;
            trippedFor = 0f;
        }
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        bool conducting = IsConducting;

        flowKW = conducting ? reportedFlow : 0f;
        reportedFlow = 0f;

        if (conducting)
        {
            heat = Overload.Step(heat, flowKW, ratingKW, tripSecondsAtDoubleLoad, coolSeconds, dt);

            if (heat >= 1f)
                Trip();
        }
        else
        {
            heat = Mathf.Max(0f, heat - dt / coolSeconds);

            // Der Netzbetreiber schaltet nach einer Weile wieder ein (nur nach Ausloesung, nicht nach Handabschaltung).
            if (tripped && autoResetSeconds > 0f)
            {
                trippedFor += dt;

                if (trippedFor >= autoResetSeconds)
                    handle.SetOn(true);   // loest OnHandleChanged aus und setzt "tripped" zurueck
            }
        }

        conducting = IsConducting;

        if (conducting != lastConducting)
        {
            lastConducting = conducting;
            PowerGrid.TopologyChanged();
        }

        UpdateVisuals();
    }

    private void Trip()
    {
        tripped = true;
        trippedFor = 0f;
        heat = 1f;
        tripCount++;

        handle.SetOn(false);

        PowerGrid.LogEvent(Loc.T("grid.event.trafo", flowKW.ToString("F1"), ratingKW.ToString("F0")), 2);
    }

    private void UpdateVisuals()
    {
        handle.Info = tripped
            ? Loc.T("trafo.handle.tripped")
            : Loc.T("trafo.handle.load", flowKW.ToString("F1"), ratingKW.ToString("F0"));

        if (indicator == null)
            return;

        Color color;

        if (tripped)
            color = trippedColor;
        else if (!IsConducting)
            color = openColor;
        else
            color = Color.Lerp(closedColor, warmColor, Mathf.Clamp01(heat * 2f));

        indicator.material.color = color;
    }

    // ---------- Platzhalter ----------

    private void BuildPlaceholder()
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = "Gehaeuse";

        // Der Collider des Gehaeuses bleibt (fester Koerper, der Hebel/Hebelabfrage nutzt ihn).
        box.transform.SetParent(transform, false);
        box.transform.localPosition = new Vector3(0f, housingSize.y * 0.5f, 0f);
        box.transform.localScale = housingSize;

        Shader s = Shader.Find("Standard");

        if (s == null)
            s = Shader.Find("Diffuse");

        Renderer r = box.GetComponent<Renderer>();
        r.sharedMaterial = new Material(s);
        r.sharedMaterial.color = housingColor;

        // Anzeigelampe auf der Vorderseite.
        GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        lamp.name = "Anzeige";
        Collider lc = lamp.GetComponent<Collider>();

        if (lc != null)
            Destroy(lc);

        lamp.transform.SetParent(transform, false);
        lamp.transform.localPosition = new Vector3(0f, housingSize.y * 0.8f, -housingSize.z * 0.5f - 0.03f);
        lamp.transform.localScale = Vector3.one * 0.12f;
        indicator = lamp.GetComponent<Renderer>();
        indicator.sharedMaterial = new Material(s);

        // Netzseite links, Ortsnetz rechts; beide Kabel gehen zur Seite ab.
        MakePort("Netz", new Vector3(-housingSize.x * 0.5f - 0.1f, housingSize.y * 0.5f, 0f), Vector3.left);
        MakePort("Ortsnetz", new Vector3(housingSize.x * 0.5f + 0.1f, housingSize.y * 0.5f, 0f), Vector3.right);
    }

    private void MakePort(string portName, Vector3 localPos, Vector3 direction)
    {
        GameObject go = new GameObject(portName);
        go.SetActive(false);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.LookRotation(direction);

        SphereCollider sc = go.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = 0.15f;

        Port port = go.AddComponent<Port>();
        port.Configure(PortMedium.Power, PortDirection.Both, 0f);
        port.SetCableSize(PortCableSize.Normal);

        go.SetActive(true);
    }

    private void OnGUI()
    {
        if (!showDebugInfo)
            return;

        Camera cam = Camera.main;

        if (cam == null && Camera.allCamerasCount > 0)
            cam = Camera.allCameras[0];

        if (cam == null)
            return;

        Vector3 world = transform.position + Vector3.up * debugHeight;

        if ((world - cam.transform.position).sqrMagnitude > debugDistance * debugDistance)
            return;

        Vector3 screen = cam.WorldToScreenPoint(world);

        if (screen.z <= 0f)
            return;

        string status = Loc.T(tripped ? "trafo.status.tripped" : !IsConducting ? "trafo.status.off" : "trafo.status.on");

        GameSettings.DrawBoxAbove(screen, Loc.T("trafo.info", status,
            flowKW.ToString("F1"), ratingKW.ToString("F0"), (heat * 100f).ToString("F0"), tripCount));
    }

    // ---------- Speichern ----------

    public void SaveState(StateBag bag)
    {
        bag.SetFloat("heat", heat);
        bag.SetBool("tripped", tripped);
        bag.SetFloat("trippedFor", trippedFor);
        bag.SetInt("trips", tripCount);
    }

    public void LoadState(StateBag bag)
    {
        heat = Mathf.Clamp01(bag.GetFloat("heat", heat));
        tripped = bag.GetBool("tripped", tripped);
        trippedFor = bag.GetFloat("trippedFor", 0f);
        tripCount = bag.GetInt("trips", 0);
        lastConducting = IsConducting;
        PowerGrid.TopologyChanged();
    }
}