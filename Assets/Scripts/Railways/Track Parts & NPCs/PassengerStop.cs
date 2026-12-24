using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// =====================================================================
//  PassengerStop: ein Bahnsteig mit wartenden Fahrgaesten.
//
//  So benutzt du es:
//   1. Leeres Objekt neben das Gleis setzen, Skript PassengerStop drauflegen. Der Bahnsteig wird als flache Platte gebaut
//      (Laenge entlang der blauen Z-Achse, Breite entlang X). Die Gleisseite ist standardmaessig die LINKE Seite (-X), einstellbar ueber "Track Local Dir". Drehe das Objekt
//      so, dass die linke Kante am Gleis liegt. Mitte des Gleises = 1,25 m neben der Kante bei 2,2 m breiten Waggons.
//   2. Haelt ein Personenwagen (PassengerCoach) im Bereich des Bahnsteigs an, passiert (nur Host/Einzelspieler):
//        - Die Tueren zur Bahnsteigseite oeffnen sich.
//        - Ein Teil der Fahrgaeste steigt aus.
//        - Wartende steigen ein, solange Sitze frei sind.
//        - Danach schliessen sich die Tueren wieder (spaetestens beim Losfahren automatisch).
//   3. Neue Fahrgaeste erscheinen von selbst, bis "Max Wartende" erreicht ist.
//
//  Mehrspieler: Die Wartenden werden ueber den Schnappschuss abgeglichen, alle sehen dieselben Leute.
//  Eigene Bahnsteig-Modelle: "Visual Platte bauen" ausschalten, das Skript auf ein Objekt mit eigenem Modell legen.
// =====================================================================
public class PassengerStop : MonoBehaviour, ISaveable
{
    [Header("Bahnsteig")]
    [Tooltip("Name der Haltestelle (nur zur Anzeige im Editor / fuer Fehlermeldungen).")]
    public string stopName = "Haltestelle";

    [Tooltip("Laenge des Bahnsteigs (m) entlang Z.")]
    [Min(2f)] public float platformLength = 14f;

    [Tooltip("Breite des Bahnsteigs (m) entlang X.")]
    [Min(1f)] public float platformWidth = 2.5f;

    [Tooltip("Hoehe der Bahnsteigkante ueber dem Objekt-Ursprung (m). Der Personenwagen hat seinen Boden bei 0,5 m ueber der Schiene.")]
    public float platformHeight = 0.5f;

    [Tooltip("An: Die Laenge des Bahnsteigs liegt entlang X (so baut das Dorfsystem seine Bahnsteige), sonst entlang Z.")]
    public bool lengthAlongX = false;

    [Tooltip("Richtung vom Bahnsteig zum Gleis im Raum dieses Objekts (waagerecht, quer zur Laenge). Standard: links (-X).")]
    public Vector3 trackLocalDir = new Vector3(-1f, 0f, 0f);

    [Tooltip("An: Der Bahnsteig wird als graue Platte gebaut. Aus: Eigenes Modell.")]
    public bool buildVisual = true;

    [Header("Fahrgaeste")]
    [Tooltip("So viele Leute warten hoechstens gleichzeitig.")]
    [Min(0)] public int maxWaiting = 8;

    [Tooltip("Zeit (Sekunden) zwischen neu ankommenden Fahrgaesten, ungefaehr.")]
    [Min(1f)] public float arrivalSeconds = 15f;

    [Tooltip("So viele Leute warten schon beim Start.")]
    [Min(0)] public int startWaiting = 3;

    [Range(0f, 1f)]
    [Tooltip("Anteil der Fahrgaeste im Wagen, der an dieser Haltestelle aussteigt (mindestens einer, wenn jemand drin sitzt).")]
    public float alightFraction = 0.5f;

    [Header("Halt")]
    [Tooltip("Der Zug gilt als haltend, wenn er langsamer als dieses Tempo (m/s) ist.")]
    public float stopSpeed = 0.15f;

    [Tooltip("Zeit (Sekunden) zwischen Oeffnen der Tueren und dem Aussteigen.")]
    public float doorDelay = 1.5f;

    [Tooltip("Zeit (Sekunden) zwischen zwei Fahrgaesten beim Ein-/Aussteigen.")]
    public float stepSeconds = 0.8f;

    [Tooltip("Nach dem letzten Fahrgast bleiben die Tueren noch so lange offen (Sekunden).")]
    public float closeDelay = 3f;

    // Warteliste: Zufallszahl je Wartendem (Name, Farbe, Platz auf dem Bahnsteig).
    private readonly List<int> waiting = new List<int>();
    private readonly Dictionary<int, NpcFigure> figures = new Dictionary<int, NpcFigure>();
    private bool waitingChanged = true;
    private float arrivalTimer;
    private bool started;

    // Halt-Ablauf je Wagen (nur Host).
    private class Dwell
    {
        public float time;          // seit Halt
        public float nextStep;      // Zeit des naechsten Ein-/Aussteigens
        public bool alighted;       // Aussteigen schon erledigt
        public float lastAction;    // Zeit des letzten Ein-/Aussteigens
        public int alightLeft = -1; // wie viele noch aussteigen muessen (-1 = noch nicht bestimmt)
        public bool closed;         // Tueren wurden nach dem Halt wieder geschlossen
    }

    private readonly Dictionary<PassengerCoach, Dwell> dwells = new Dictionary<PassengerCoach, Dwell>();
    private readonly List<PassengerCoach> leaving = new List<PassengerCoach>();

    private static readonly Color[] Shirts =
    {
        new Color(0.55f, 0.25f, 0.25f), new Color(0.25f, 0.4f, 0.6f), new Color(0.3f, 0.5f, 0.35f),
        new Color(0.6f, 0.5f, 0.25f), new Color(0.45f, 0.3f, 0.55f), new Color(0.5f, 0.5f, 0.5f)
    };

    public int WaitingCount { get { return waiting.Count; } }

    void Start()
    {
        if (buildVisual)
            BuildPlatform();

        arrivalTimer = arrivalSeconds * Random.Range(0.5f, 1.2f);

        // Startbesetzung nur, wenn noch kein Spielstand/Schnappschuss etwas gesetzt hat.
        if (!started && !NetSync.IsClient)
        {
            for (int i = 0; i < startWaiting && waiting.Count < maxWaiting; i++)
                waiting.Add(Random.Range(1, int.MaxValue));

            waitingChanged = true;
        }

        started = true;
    }

    private void BuildPlatform()
    {
        GameObject slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
        slab.name = "Bahnsteig";
        slab.transform.SetParent(transform, false);
        slab.transform.localScale = lengthAlongX ? new Vector3(platformLength, platformHeight, platformWidth) : new Vector3(platformWidth, platformHeight, platformLength);
        slab.transform.localPosition = new Vector3(0f, platformHeight * 0.5f, 0f);
        slab.GetComponent<Renderer>().sharedMaterial = TrackManager.MakeMaterial(new Color(0.5f, 0.5f, 0.52f), 0.1f);
    }

    void Update()
    {
        if (waitingChanged)
            RefreshFigures();

        if (NetSync.IsClient)
            return;

        // Neue Fahrgaeste kommen an.
        arrivalTimer -= Time.deltaTime;

        if (arrivalTimer <= 0f)
        {
            arrivalTimer = arrivalSeconds * Random.Range(0.6f, 1.4f);

            if (waiting.Count < maxWaiting)
            {
                waiting.Add(Random.Range(1, int.MaxValue));
                waitingChanged = true;
            }
        }

        UpdateTrains();
    }

    // ---------- Halt ----------

    // Laengsachse und Richtung zum Gleis (Einheitsvektoren im lokalen Raum).
    private Vector3 AlongAxis { get { return lengthAlongX ? Vector3.right : Vector3.forward; } }

    private Vector3 TrackAxis
    {
        get
        {
            Vector3 v = trackLocalDir;
            v.y = 0f;
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.left;
        }
    }

    // Liegt der Wagen im Bereich des Bahnsteigs (auf der Gleisseite)?
    private bool InZone(PassengerCoach coach)
    {
        Vector3 p = transform.InverseTransformPoint(coach.transform.position);
        float a = Vector3.Dot(p, AlongAxis);
        float b = Vector3.Dot(p, TrackAxis);

        return Mathf.Abs(a) <= platformLength * 0.5f + 1f &&
               b > platformWidth * 0.5f - 0.5f && b < platformWidth * 0.5f + 4f;
    }

    // Die Tueren, die zur Bahnsteigseite zeigen (naeher am Bahnsteig als die Wagenmitte).
    private List<int> PlatformDoors(PassengerCoach coach)
    {
        List<int> result = new List<int>();
        Vector3 center = transform.position;
        // Die Tueren, deren Weltposition naeher an der Bahnsteigmitte liegt als die Wagenmitte.
        float mine = Vector3.Distance(coach.transform.position, center);

        for (int i = 0; coach.doors != null && i < coach.doors.Length; i++)
        {
            CoachDoor d = coach.doors[i];

            if (d == null || d.leaf == null)
                continue;

            if (Vector3.Distance(d.leaf.position, center) < mine)
                result.Add(i);
        }

        return result;
    }

    private void UpdateTrains()
    {
        float dt = Time.deltaTime;
        List<PassengerCoach> all = PassengerCoach.All;

        for (int c = 0; c < all.Count; c++)
        {
            PassengerCoach coach = all[c];

            if (coach == null || coach.Car == null || !InZone(coach))
                continue;

            bool still = Mathf.Abs(coach.Car.speed) <= stopSpeed;
            Dwell d;

            if (!dwells.TryGetValue(coach, out d))
            {
                if (!still)
                    continue;

                d = new Dwell();
                d.nextStep = doorDelay;
                dwells[coach] = d;
            }

            if (!still)
            {
                // Zug faehrt los: Tueren sind schon automatisch zugegangen, Ablauf beenden.
                leaving.Add(coach);
                continue;
            }

            d.time += dt;
            RunDwell(coach, d);
        }

        // Wagen, die den Bereich verlassen haben oder weggefahren sind, vergessen.
        foreach (PassengerCoach key in dwells.Keys)
        {
            if (key == null || !InZone(key) || key.Car == null)
                leaving.Add(key);
        }

        for (int i = 0; i < leaving.Count; i++)
            dwells.Remove(leaving[i]);

        leaving.Clear();
    }

    private void RunDwell(PassengerCoach coach, Dwell d)
    {
        List<int> doorIdx = PlatformDoors(coach);

        if (doorIdx.Count == 0)
            return;

        // Tueren oeffnen (wird ignoriert, wenn sie schon offen sind). Nach dem Schliessen bleiben sie zu.
        if (!d.closed)
        {
            for (int i = 0; i < doorIdx.Count; i++)
                coach.SetDoorOpen(doorIdx[i], true);
        }

        if (d.time < d.nextStep)
            return;

        // Erst aussteigen, dann einsteigen.
        if (!d.alighted)
        {
            if (d.alightLeft < 0)
            {
                int n = coach.PassengerCount;
                d.alightLeft = n == 0 ? 0 : Mathf.Max(1, Mathf.RoundToInt(n * alightFraction));
            }

            if (d.alightLeft > 0 && coach.PassengerCount > 0)
            {
                coach.Alight(1);
                d.alightLeft--;
                d.lastAction = d.time;
                d.nextStep = d.time + stepSeconds;
                return;
            }

            d.alighted = true;
        }

        if (waiting.Count > 0 && coach.PassengerCount < coach.SeatCount)
        {
            int seed = waiting[0];

            if (coach.Board(seed))
            {
                waiting.RemoveAt(0);
                waitingChanged = true;
                d.lastAction = d.time;
                d.nextStep = d.time + stepSeconds;
                return;
            }
        }

        // Niemand mehr zu bewegen: nach der Wartezeit Tueren schliessen.
        float idleSince = Mathf.Max(d.lastAction, doorDelay);

        if (!d.closed && d.time >= idleSince + closeDelay)
        {
            d.closed = true;

            for (int i = 0; i < doorIdx.Count; i++)
                coach.SetDoorOpen(doorIdx[i], false);
        }
    }

    // ---------- Wartende Figuren ----------

    // Platz eines Wartenden auf dem Bahnsteig (aus der Zufallszahl, also stabil und bei allen gleich), nahe der Gleiskante.
    private Vector3 SpotFor(int seed)
    {
        System.Random r = new System.Random(seed);
        float a = ((float)r.NextDouble() - 0.5f) * (platformLength - 1.5f);
        float b = platformWidth * 0.5f - 0.5f - (float)r.NextDouble() * Mathf.Max(0f, platformWidth - 1.2f);
        return AlongAxis * a + TrackAxis * b + Vector3.up * platformHeight;
    }

    private void RefreshFigures()
    {
        waitingChanged = false;

        // Figuren entfernen, die nicht mehr warten.
        List<int> gone = new List<int>();

        foreach (KeyValuePair<int, NpcFigure> kv in figures)
        {
            if (!waiting.Contains(kv.Key))
                gone.Add(kv.Key);
        }

        for (int i = 0; i < gone.Count; i++)
        {
            if (figures[gone[i]] != null)
                Destroy(figures[gone[i]].gameObject);

            figures.Remove(gone[i]);
        }

        // Neue anlegen. Blick zum Gleis (-X).
        for (int i = 0; i < waiting.Count; i++)
        {
            int seed = waiting[i];

            if (figures.ContainsKey(seed))
                continue;

            figures[seed] = NpcFigure.Create(transform, SpotFor(seed), Mathf.Atan2(TrackAxis.x, TrackAxis.z) * Mathf.Rad2Deg, NpcFigure.NameFor(seed), "npc.role.passenger",
                Shirts[Mathf.Abs(seed) % Shirts.Length], new Color(0.25f, 0.2f, 0.2f), false, false);
        }
    }

    // ---------- Speichern / Mehrspieler ----------

    public void SaveState(StateBag bag)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();

        for (int i = 0; i < waiting.Count; i++)
        {
            if (i > 0)
                sb.Append(',');

            sb.Append(waiting[i].ToString(CultureInfo.InvariantCulture));
        }

        bag.SetString("wait", sb.ToString());
    }

    public void LoadState(StateBag bag)
    {
        string text = bag.GetString("wait", "\u0001");

        // Alter Spielstand ohne Eintrag: Startbesetzung behalten.
        if (text == "\u0001")
            return;

        List<int> loaded = new List<int>();

        if (!string.IsNullOrEmpty(text))
        {
            foreach (string part in text.Split(','))
            {
                int v;

                if (int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                    loaded.Add(v);
            }
        }

        bool same = loaded.Count == waiting.Count;

        for (int i = 0; same && i < loaded.Count; i++)
            same = loaded[i] == waiting[i];

        started = true;

        if (same)
            return;

        waiting.Clear();
        waiting.AddRange(loaded);
        waitingChanged = true;
    }
}