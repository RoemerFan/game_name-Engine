using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  RollingMill: das WALZWERK. Walzt Metall-Barren zu Blech oder Stab. Es wird von einer WELLE angetrieben
//  (Dampfmaschine, Elektromotor "ShaftElectricMotor" ... egal was die Welle dreht) und braucht dafuer viel
//  Drehmoment.
//
//  So funktioniert es:
//   1. Barren (ItemKind.Ingot mit Metall) in den EINLAUF werfen oder per Foerderband einlaufen lassen.
//   2. Solange die Welle schnell genug dreht, walzt das Werk den Barren: Das dauert "Seconds Per Ingot" bei
//      Nenndrehzahl, bei niedrigerer Drehzahl entsprechend laenger. Waehrend des Walzens bremst es die Welle
//      mit "Rated Power KW" - eine zu schwache Maschine faellt in der Drehzahl ab und das Walzen wird langsam.
//   3. Am AUSLAUF kommt das fertige Teil heraus (Blech oder Stab, je nach "Product"). Metall und Gewicht
//      bleiben erhalten (mit "Mass Yield" kann man Verlust einstellen).
//
//  Im PREFAB (alles optional ausser dem Wellen-Port):
//   - Wellen-Port (Port-Stoff "Welle").
//   - "Input Zone": Trigger-Box (BoxCollider) am Einlauf. Leer = Kind namens "Einlauf", sonst eine Box vor dem Werk
//                   ("Zone Center/Size", lokal).
//   - "Output Point": Auswurfpunkt. Leer = Kind namens "Auswurf", sonst lokal "Output Offset". Die blaue Achse
//                   zeigt in Auswurfrichtung.
//   - "Rollers": die Walzen; sie drehen sich mit der Welle (die zweite Walze gegenlaeufig).
//   - Item-Prefabs fuer Blech und Stab ("Sheet Prefab", "Rod Prefab"). Fehlt eines, wird "Fallback Item Prefab"
//     genommen (z. B. dein Barren-Prefab), damit es auch ohne eigenes Modell funktioniert.
//
//  Mehrspieler: Nur der Host arbeitet die Barren ab (Verbrauch und Auswurf sind dann bei allen sichtbar).
// =====================================================================
public class RollingMill : MonoBehaviour, IShaftDevice, ISaveable
{
    public enum Product
    {
        Sheet,   // Blech
        Rod      // Stab
    }

    [Header("Erzeugnis")]
    [SerializeField] private Product product = Product.Sheet;

    [Tooltip("Anteil des Gewichts, der im fertigen Teil ankommt (1 = verlustfrei).")]
    [Range(0.5f, 1f)]
    [SerializeField] private float massYield = 1f;

    [Header("Antrieb")]
    [Tooltip("Leistung (kW), die das Walzwerk beim Walzen aufnimmt.")]
    [SerializeField] private float ratedPowerKW = 25f;

    [Tooltip("Drehzahl, bei der es mit vollem Tempo walzt (U/min).")]
    [SerializeField] private float ratedRpm = 1500f;

    [Tooltip("Unter diesem Anteil der Nenndrehzahl walzt es gar nicht.")]
    [Range(0.05f, 0.9f)]
    [SerializeField] private float minRpmFraction = 0.35f;

    [Tooltip("Leerlauflast (Anteil), wenn nichts gewalzt wird.")]
    [Range(0f, 0.5f)]
    [SerializeField] private float idleLoad = 0.08f;

    [Tooltip("Traegheit der Walzen in kg*m^2 (grosse Walzen = traege).")]
    [SerializeField] private float inertia = 25f;

    [Header("Walzen")]
    [Tooltip("So lange (Sekunden) dauert ein Barren bei Nenndrehzahl.")]
    [SerializeField] private float secondsPerIngot = 4f;

    [Tooltip("So viele Barren duerfen warten (innen aufgenommen), bis der Einlauf zu ist.")]
    [SerializeField] private int queueSize = 3;

    [Header("Einlauf")]
    [SerializeField] private BoxCollider inputZone;
    [SerializeField] private Vector3 zoneCenter = new Vector3(0f, 0.8f, -1.6f);
    [SerializeField] private Vector3 zoneSize = new Vector3(1.2f, 0.8f, 1.2f);

    [Header("Auslauf")]
    [SerializeField] private Transform outputPoint;
    [SerializeField] private Vector3 outputOffset = new Vector3(0f, 0.8f, 1.6f);

    [Tooltip("Mit dieser Geschwindigkeit (m/s) wird das fertige Teil ausgeworfen.")]
    [SerializeField] private float outputSpeed = 1.2f;

    [Header("Item-Prefabs")]
    [SerializeField] private GameObject sheetPrefab;
    [SerializeField] private GameObject rodPrefab;

    [Tooltip("Wird benutzt, wenn fuer das Erzeugnis kein eigenes Prefab eingetragen ist (z. B. das Barren-Prefab).")]
    [SerializeField] private GameObject fallbackItemPrefab;

    [Header("Anzeige")]
    [Tooltip("Die Walzen. Die zweite (und jede weitere zweite) dreht gegenlaeufig.")]
    [SerializeField] private Transform[] rollers;
    [SerializeField] private Vector3 rollerAxis = Vector3.right;
    [SerializeField] private float rotorVisualFactor = 0.05f;

    [Header("Schalter (optional)")]
    [SerializeField] private MachineSwitch machineSwitch;

    [Header("Debug-Anzeige")]
    [SerializeField] private bool showDebugInfo = true;
    [SerializeField] private float debugDistance = 8f;
    [SerializeField] private Transform infoAnchor;
    [SerializeField] private float debugHeight = 2.5f;

    // Ein wartender oder gerade gewalzter Barren.
    private struct Piece
    {
        public string metal;
        public float massKg;
    }

    private readonly Queue<Piece> waiting = new Queue<Piece>();
    private Piece current;
    private bool hasCurrent;
    private float progress;

    private float rpm;
    private float scanTimer;
    private bool warnedFallback;
    private RotorSpin[] spins;
    private Collider[] scanBuf = new Collider[32];

    private bool IsOn { get { return machineSwitch == null || machineSwitch.IsOn; } }

    public Product CurrentProduct { get { return product; } }

    // Ist die Welle schnell genug und die Maschine an?
    private bool CanRoll
    {
        get { return IsOn && rpm >= ratedRpm * minRpmFraction; }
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
        if (!IsOn)
            return 0f;

        // Bei Nenndrehzahl ergibt das genau die Nennleistung; unter Nenndrehzahl bleibt das Moment gleich.
        float omegaRated = Mathf.Max(1f, ratedRpm) * Mathf.PI / 30f;
        float ratedTorque = ratedPowerKW * 1000f / omegaRated;

        // Ein sanfter Anlauf: bei sehr kleiner Drehzahl ist das Moment kleiner, damit nichts "festklemmt".
        float ramp = Mathf.Clamp01(r / Mathf.Max(1f, ratedRpm * 0.1f));
        float load = hasCurrent && CanRoll ? 1f : idleLoad;

        return -ratedTorque * load * ramp;
    }

    public void ShaftTick(float r, float dt)
    {
        rpm = r;

        if (rollers == null || rollers.Length == 0)
            return;

        if (spins == null || spins.Length != rollers.Length)
        {
            spins = new RotorSpin[rollers.Length];

            for (int i = 0; i < rollers.Length; i++)
                spins[i] = rollers[i] != null ? new RotorSpin(rollers[i], rollerAxis) : null;
        }

        for (int i = 0; i < spins.Length; i++)
        {
            if (spins[i] != null)
                spins[i].Rotate((i % 2 == 0 ? 1f : -1f) * rpm * 6f * rotorVisualFactor * dt);
        }
    }

    // ---------- Unity ----------

    private void Awake()
    {
        if (machineSwitch == null)
            machineSwitch = GetComponentInChildren<MachineSwitch>();

        if (inputZone == null)
        {
            Transform t = transform.Find("Einlauf");

            if (t != null)
                inputZone = t.GetComponent<BoxCollider>();
        }

        if (outputPoint == null)
            outputPoint = transform.Find("Auswurf");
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
        // Nur der Host (oder ein Einzelspieler) arbeitet Barren ab.
        if (NetSync.IsClient)
            return;

        if (Time.time >= scanTimer)
        {
            scanTimer = Time.time + 0.25f;
            TakeIngots();
        }

        // Naechsten Barren aus der Warteschlange holen.
        if (!hasCurrent && waiting.Count > 0)
        {
            current = waiting.Dequeue();
            hasCurrent = true;
            progress = 0f;
        }

        if (!hasCurrent || !CanRoll)
            return;

        // Tempo = Drehzahl / Nenndrehzahl (bis 1,2 fach bei Uebertourung).
        float speed = Mathf.Clamp(rpm / Mathf.Max(1f, ratedRpm), 0f, 1.2f);
        progress += speed * Time.deltaTime / Mathf.Max(0.1f, secondsPerIngot);

        if (progress >= 1f)
            Finish();
    }

    // Barren im Einlauf einsammeln (solange Platz in der Warteschlange ist).
    private void TakeIngots()
    {
        if (!IsOn)
            return;

        int free = Mathf.Max(0, queueSize) - waiting.Count - (hasCurrent ? 1 : 0);

        if (free <= 0)
            return;

        Vector3 center, half;
        Quaternion rot;
        GetZone(out center, out half, out rot);

        int n = Physics.OverlapBoxNonAlloc(center, half, scanBuf, rot, ~0, QueryTriggerInteraction.Collide);

        for (int i = 0; i < n && free > 0; i++)
        {
            ItemTag tag = scanBuf[i].GetComponentInParent<ItemTag>();

            if (tag == null || tag.kind != ItemKind.Ingot || string.IsNullOrEmpty(tag.metal))
                continue;

            // Getragene Stuecke (kinematisch) bleiben in der Hand.
            Rigidbody rb = tag.GetComponentInParent<Rigidbody>();

            if (rb != null && rb.isKinematic)
                continue;

            CollectibleCoal pickup = scanBuf[i].GetComponentInParent<CollectibleCoal>();
            GameObject root = pickup != null ? pickup.gameObject : tag.gameObject;

            Piece p;
            p.metal = tag.Packed;   // Metall + Zusammensetzung, bleibt beim Walzen erhalten
            p.massKg = tag.massKg > 0f ? tag.massKg : 10f;

            NetItems.Consume(root);
            waiting.Enqueue(p);
            free--;
        }
    }

    private void GetZone(out Vector3 center, out Vector3 half, out Quaternion rot)
    {
        if (inputZone != null)
        {
            Transform t = inputZone.transform;
            center = t.TransformPoint(inputZone.center);
            half = Vector3.Scale(inputZone.size, t.lossyScale) * 0.5f;
            rot = t.rotation;
            return;
        }

        center = transform.TransformPoint(zoneCenter);
        half = Vector3.Scale(zoneSize, transform.lossyScale) * 0.5f;
        rot = transform.rotation;
    }

    // Der Barren ist fertig gewalzt: Blech bzw. Stab auswerfen.
    private void Finish()
    {
        hasCurrent = false;
        progress = 0f;

        bool sheet = product == Product.Sheet;
        GameObject prefab = sheet ? sheetPrefab : rodPrefab;

        if (prefab == null)
        {
            prefab = fallbackItemPrefab;

            if (prefab != null && !warnedFallback)
            {
                warnedFallback = true;
                Debug.Log("RollingMill: Kein eigenes Prefab fuer " + product + ", es wird das Fallback-Prefab benutzt.", this);
            }
        }

        if (prefab == null)
        {
            Debug.LogWarning("RollingMill: Weder ein Prefab fuer " + product + " noch ein Fallback Item Prefab eingetragen.", this);
            return;
        }

        Vector3 pos = outputPoint != null ? outputPoint.position : transform.TransformPoint(outputOffset);
        Quaternion rot = outputPoint != null ? outputPoint.rotation : transform.rotation;
        Vector3 dir = (outputPoint != null ? outputPoint.forward : transform.forward) * outputSpeed;

        NetItems.Spawn(prefab, pos, rot, dir, sheet ? ItemKind.Sheet : ItemKind.Rod, current.metal, current.massKg * massYield, true);
    }

    // ---------- Anzeige ----------

    private void OnGUI()
    {
        if (!showDebugInfo)
            return;

        Camera cam = TrackManager.Instance != null ? TrackManager.Instance.PlayerCamera : null;

        if (cam == null)
            cam = Camera.main;

        if (cam == null)
            return;

        Vector3 world = infoAnchor != null ? infoAnchor.position : transform.position + Vector3.up * debugHeight;

        if ((world - cam.transform.position).sqrMagnitude > debugDistance * debugDistance)
            return;

        Vector3 screen = cam.WorldToScreenPoint(world);

        if (screen.z <= 0f)
            return;

        string status = Loc.T(
            !IsOn ? "mill.status.off"
            : !CanRoll ? "mill.status.slow"
            : hasCurrent ? "mill.status.working"
            : "mill.status.idle");

        string text = Loc.T("mill.info", Loc.T(product == Product.Sheet ? "mill.product.sheet" : "mill.product.rod"),
            status, rpm.ToString("F0"), Mathf.RoundToInt(progress * 100f), waiting.Count + (hasCurrent ? 1 : 0), queueSize);

        GameSettings.DrawBoxAbove(screen, text);
    }

    // ---------- Speichern ----------

    public void SaveState(StateBag bag)
    {
        bag.SetFloat("rpm", rpm);
        bag.SetFloat("progress", progress);
        bag.SetFloat("has", hasCurrent ? 1f : 0f);
        bag.SetString("metal", hasCurrent ? current.metal : "");
        bag.SetFloat("mass", hasCurrent ? current.massKg : 0f);

        // Wartende Barren als Liste "Metall#Zusammensetzung|Gewicht;..."
        System.Text.StringBuilder sb = new System.Text.StringBuilder();

        foreach (Piece p in waiting)
            sb.Append(p.metal).Append('|').Append(p.massKg.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)).Append(';');

        bag.SetString("queue", sb.ToString());
    }

    public void LoadState(StateBag bag)
    {
        rpm = Mathf.Max(0f, bag.GetFloat("rpm", rpm));
        progress = Mathf.Clamp01(bag.GetFloat("progress", 0f));
        hasCurrent = bag.GetFloat("has", 0f) > 0.5f;

        if (hasCurrent)
        {
            current.metal = bag.GetString("metal", "");
            current.massKg = bag.GetFloat("mass", 10f);
        }

        waiting.Clear();

        string queue = bag.GetString("queue", "");

        foreach (string entry in queue.Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
        {
            // Neues Format "Metall|Gewicht", altes Format "Metall:Gewicht" (aeltere Spielstaende).
            string[] parts = entry.Split(entry.Contains("|") ? '|' : ':');
            float mass;

            if (parts.Length == 2 && float.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out mass))
            {
                Piece p;
                p.metal = parts[0];
                p.massKg = mass;
                waiting.Enqueue(p);
            }
        }
    }
}