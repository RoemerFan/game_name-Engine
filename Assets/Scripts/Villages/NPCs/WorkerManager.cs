using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  WorkerManager: Verwaltet alle angestellten NPC-Arbeiter und die Bewerber.
//
//  Ablauf:
//   - Der HOST (oder Einzelspieler) rechnet alles: Bewerber melden sich, Arbeiter gehen zur Schicht, bedienen
//     ihre Maschine (ueber die normalen Netzwerk-Kommandos, damit alle Mitspieler die Wirkung sehen),
//     bekommen Lohn, werden unzufrieden und kuendigen.
//   - Mitspieler bekommen die Liste (Roster) und die Positionen vom Host (siehe NetWork.cs) und zeigen nur die Figuren.
//   - Einstellen / Entlassen / Ausschreiben am Empfang laeuft als Anfrage an den Host.
//
//  Wie die Arbeiter gehen: Es gibt kein NavMesh. Sie laufen geradeaus zum Ziel, bleiben am Boden (Raycast),
//  weichen Hindernissen seitlich aus und werden - falls sie haengenbleiben - nach einigen Sekunden ans Ziel gesetzt.
//
//  Das Objekt wird automatisch erzeugt, sobald ein WorkStation oder ReceptionDesk aktiv ist.
// =====================================================================
public class WorkerManager : MonoBehaviour
{
    public enum WState { Home = 0, ToWork = 1, Working = 2, ToHome = 3 }

    public class Worker
    {
        public int id;
        public int seed;
        public float wage;
        public float satisfaction = 1f;
        public int unpaid;
        public WState state = WState.Home;

        public Vector3 pos;
        public float yaw;
        public bool visible;
        public int carryCount;  // so viele Stuecke traegt/faehrt er gerade (alle sehen die Ladung)
        public NpcFigure figure;

        // nur Host
        public float stuck;
        public Vector3 stuckRef;
        public float actTimer;
        public float orphanTimer;
        public Vector3 offset;
        public int haul;               // Traeger: 0 wartet, 1 geht zum Abholen, 2 geht zum Ablegen
        public readonly List<CarryItem> load = new List<CarryItem>();   // nur Host: die Stuecke selbst
        public float stepTimer;
        public float groundWait;
        public bool anchored;
        public Transform anchor;   // haelt das Gelaende um den Arbeiter geladen (nur Host)
        public float speedMul = 1f;

        // nur Mitspieler: Zielposition der Netzwerk-Nachricht (weich nachlaufen)
        public Vector3 netPos;
        public float netYaw;
        public bool walking;
    }

    public struct CarryItem
    {
        public string prefab;
        public string metal;
        public ItemKind kind;
        public float mass;
    }

    public class Applicant
    {
        public int id;
        public int seed;
        public float expected;
        public int receptionKey;
        public int stationKey;
        public float age;     // Spielstunden
        public NpcFigure figure;
    }

    public static WorkerManager Instance { get; private set; }

    // Zuletzt als Mitspieler gelaufen? (Dann werden beim Trennen die fremden Arbeiter entfernt.)
    public bool mirror;

    [Header("Arbeiter")]
    [Tooltip("Gehgeschwindigkeit der Arbeiter (m/s).")]
    public float walkSpeed = 1.7f;

    [Tooltip("Wenn ein Arbeiter so viele Sekunden nicht vorankommt, wird er ans Ziel gesetzt.")]
    public float stuckSeconds = 5f;

    [Tooltip("Hoehe (m) ueber der Figur, ab der nach dem Boden gesucht wird.")]
    public float groundProbeHeight = 2f;

    [Header("Gelaende")]
    [Tooltip("So viele Chunk-Spalten (je 8 m) rund um einen arbeitenden Arbeiter werden geladen gehalten (auch ohne Spieler in der Naehe). " +
             "Nur der Host. 0 = aus.")]
    [Range(0, 4)] public int workerTerrainChunks = 1;

    [Tooltip("So viele Sekunden wartet ein Arbeiter, bis unter seinem naechsten Schritt Gelaende geladen ist; danach geht er trotzdem weiter.")]
    public float groundWaitSeconds = 20f;

    [Header("Zufriedenheit")]
    [Tooltip("Wie stark die Zufriedenheit pro Tag sinkt, wenn der Lohn ganz bei 0 laege (bei halbem fairem Lohn die Haelfte).")]
    public float lowWagePenaltyPerDay = 0.3f;

    [Tooltip("Zufriedenheit, die pro Tag bei fairem Lohn zurueckkommt.")]
    public float recoverPerDay = 0.1f;

    [Tooltip("So viele Tage ohne Lohn (Kasse leer) und der Arbeiter kuendigt.")]
    public int quitAfterUnpaidDays = 3;

    [Header("Bewerber")]
    [Tooltip("An: Bewerber werden sofort eingestellt (am Empfang umschaltbar).")]
    public bool autoHire = false;

    public readonly List<Worker> Employed = new List<Worker>();
    public readonly List<Applicant> Applicants = new List<Applicant>();

    private int nextId = 1;
    private float lastHour = -1f;
    private readonly Dictionary<int, float> applicantProgress = new Dictionary<int, float>();
    private bool rosterDirty;
    private float rosterTimer;
    private float posTimer;

    private static readonly Color[] Shirts =
    {
        new Color(0.25f, 0.35f, 0.6f), new Color(0.55f, 0.3f, 0.2f), new Color(0.3f, 0.5f, 0.3f),
        new Color(0.5f, 0.5f, 0.55f), new Color(0.6f, 0.45f, 0.2f)
    };

    // ---------- Start ----------

    public static void Ensure()
    {
        if (Instance != null)
            return;

        GameObject go = new GameObject("WorkerManager");
        Instance = go.AddComponent<WorkerManager>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    // ---------- Hilfen: Schluessel, Suche ----------

    // Eindeutige Nummer fuer Netzwerk-Nachrichten. Maschinen: Netzwerk-Nummer * 16 + Index.
    // Alles andere: aus der Position abgeleitet (auf allen Rechnern gleich).
    public static int KeyOf(Component c)
    {
        if (c == null)
            return 0;

        int id = NetSync.IsOnline ? NetSync.IdOf(c) : 0;

        if (id > 0)
        {
            Transform root = NetSync.ResolveRoot(id);

            if (root != null)
            {
                Component[] all = c is WorkStation ? (Component[])root.GetComponentsInChildren<WorkStation>(true)
                                                   : (Component[])root.GetComponentsInChildren<ReceptionDesk>(true);
                int index = System.Array.IndexOf(all, c);

                if (index >= 0 && index < 16)
                    return id * 16 + index;
            }
        }

        Vector3 p = c.transform.position;
        int h = Mathf.RoundToInt(p.x * 10f) * 73856093 ^ Mathf.RoundToInt(p.y * 10f) * 19349663 ^ Mathf.RoundToInt(p.z * 10f) * 83492791;
        return 0x40000000 | (h & 0x3FFFFFFF);
    }

    public static WorkStation FindStation(int key)
    {
        foreach (WorkStation s in WorkStation.All)
        {
            if (s != null && s.Key == key)
                return s;
        }

        return null;
    }

    public static ReceptionDesk FindReception(int key)
    {
        foreach (ReceptionDesk r in ReceptionDesk.All)
        {
            if (r != null && r.Key == key)
                return r;
        }

        return null;
    }

    public static WorkStation FindStationOfWorker(int workerId)
    {
        foreach (WorkStation s in WorkStation.All)
        {
            if (s != null && s.workerId == workerId)
                return s;
        }

        return null;
    }

    // Zum Arbeitsplatz gehoerender Empfang: der naechste innerhalb seiner Reichweite.
    public static ReceptionDesk ReceptionFor(WorkStation s)
    {
        ReceptionDesk best = null;
        float bestSq = float.MaxValue;

        foreach (ReceptionDesk r in ReceptionDesk.All)
        {
            if (r == null)
                continue;

            float sq = (r.transform.position - s.transform.position).sqrMagnitude;

            if (sq <= r.radius * r.radius && sq < bestSq)
            {
                bestSq = sq;
                best = r;
            }
        }

        return best;
    }

    public string NameOfWorker(int id)
    {
        Worker w = GetWorker(id);
        return w != null ? NpcFigure.NameFor(w.seed) : "?";
    }

    public Worker GetWorker(int id)
    {
        foreach (Worker w in Employed)
        {
            if (w.id == id)
                return w;
        }

        return null;
    }

    public Applicant GetApplicant(int id)
    {
        foreach (Applicant a in Applicants)
        {
            if (a.id == id)
                return a;
        }

        return null;
    }

    // ---------- Anfragen vom Empfangsfenster ----------
    // Als Host/Einzelspieler sofort ausgefuehrt, als Mitspieler an den Host geschickt.

    public void RequestPost(WorkStation s, bool post)
    {
        Request(NetWork.CmdPost, s.Key, post ? 1f : 0f);
    }

    public void RequestWage(WorkStation s, float wage)
    {
        Request(NetWork.CmdWage, s.Key, wage);
    }

    public void RequestHire(int applicantId)
    {
        Request(NetWork.CmdHire, applicantId, 0f);
    }

    public void RequestReject(int applicantId)
    {
        Request(NetWork.CmdReject, applicantId, 0f);
    }

    public void RequestDismiss(int workerId)
    {
        Request(NetWork.CmdDismiss, workerId, 0f);
    }

    public void RequestAutoHire(bool on)
    {
        Request(NetWork.CmdAutoHire, 0, on ? 1f : 0f);
    }

    private void Request(byte cmd, int a, float value)
    {
        if (NetSync.IsClient)
            NetWork.SendCommand(cmd, a, value);
        else
            ExecuteCommand(cmd, a, value);
    }

    // Nur Host/Einzelspieler.
    public void ExecuteCommand(byte cmd, int a, float value)
    {
        switch (cmd)
        {
            case NetWork.CmdPost:
            {
                WorkStation s = FindStation(a);

                if (s != null && s.Vacant)
                {
                    s.posted = value > 0.5f;
                    rosterDirty = true;
                }

                break;
            }
            case NetWork.CmdWage:
            {
                WorkStation s = FindStation(a);

                if (s != null)
                {
                    s.wage = Mathf.Clamp(Mathf.Round(value), 0f, 100000f);
                    rosterDirty = true;
                }

                break;
            }
            case NetWork.CmdHire:
                Hire(a);
                break;

            case NetWork.CmdReject:
            {
                Applicant ap = GetApplicant(a);

                if (ap != null)
                    RemoveApplicant(ap);

                break;
            }
            case NetWork.CmdDismiss:
            {
                Worker w = GetWorker(a);

                if (w != null)
                    RemoveWorker(w, false);

                break;
            }
            case NetWork.CmdAutoHire:
                autoHire = value > 0.5f;
                rosterDirty = true;
                break;
        }
    }

    private void Hire(int applicantId)
    {
        Applicant ap = GetApplicant(applicantId);

        if (ap == null)
            return;

        WorkStation s = FindStation(ap.stationKey);

        if (s == null || !s.Vacant)
        {
            RemoveApplicant(ap);
            return;
        }

        Worker w = new Worker();
        w.id = nextId++;
        w.seed = ap.seed;
        w.wage = s.wage;

        // Wer weniger bekommt als erwartet, faengt unzufriedener an.
        w.satisfaction = Mathf.Clamp(0.5f + (s.wage / Mathf.Max(1f, ap.expected) - 1f), 0.35f, 1f);
        w.state = WState.Home;
        w.pos = ap.figure != null ? ap.figure.transform.position : s.StandPosition();

        s.workerId = w.id;
        s.posted = false;
        Employed.Add(w);

        RemoveApplicant(ap);
        rosterDirty = true;
    }

    private void RemoveApplicant(Applicant ap)
    {
        if (ap.figure != null)
            Destroy(ap.figure.gameObject);

        Applicants.Remove(ap);
        rosterDirty = true;
    }

    private void RemoveWorker(Worker w, bool quit)
    {
        WorkStation s = FindStationOfWorker(w.id);
        FinishCarry(w, s);

        if (s != null)
        {
            s.workerId = 0;

            // Gekuendigt: Die Stelle wird gleich wieder ausgeschrieben.
            if (quit)
                s.posted = true;
        }

        if (w.figure != null)
            Destroy(w.figure.gameObject);

        Employed.Remove(w);
        rosterDirty = true;
    }

    // ---------- Update ----------

    void Update()
    {
        float dt = Time.deltaTime;
        mirror = NetSync.IsClient;

        if (NetSync.IsClient)
            UpdateClient(dt);
        else
            UpdateHost(dt);

        UpdateFigures(dt);
    }

    private float HourDelta()
    {
        float h = SkyController.Hour;

        if (lastHour < 0f)
            lastHour = h;

        float d = h - lastHour;

        if (d < 0f)
            d += 24f;

        if (d > 12f)
            d = 0f;

        lastHour = h;
        return d;
    }

    private void UpdateHost(float dt)
    {
        float dh = HourDelta();

        UpdateApplicants(dh);

        if (autoHire && Applicants.Count > 0)
            Hire(Applicants[0].id);

        for (int i = Employed.Count - 1; i >= 0; i--)
            UpdateWorker(Employed[i], dt);

        // Netzwerk
        if (NetSync.Mode == NetMode.Host)
        {
            rosterTimer -= dt;

            if (rosterDirty && rosterTimer <= 0f)
            {
                rosterTimer = 0.25f;
                rosterDirty = false;
                NetWork.BroadcastRoster(this);
            }

            posTimer -= dt;

            if (posTimer <= 0f)
            {
                posTimer = 0.2f;
                NetWork.BroadcastPositions(this);
            }
        }
        else
        {
            rosterDirty = false;
        }
    }

    private void UpdateApplicants(float dh)
    {
        // Alte Bewerber gehen wieder.
        for (int i = Applicants.Count - 1; i >= 0; i--)
        {
            Applicants[i].age += dh;
            WorkStation s = FindStation(Applicants[i].stationKey);

            if (s == null || !s.Vacant || !s.posted || Applicants[i].age > ReceptionWait(Applicants[i]))
                RemoveApplicant(Applicants[i]);
        }

        foreach (WorkStation s in WorkStation.All)
        {
            if (s == null || !s.posted || !s.Vacant)
                continue;

            ReceptionDesk r = ReceptionFor(s);

            if (r == null)
                continue;

            int key = s.Key;
            int total = 0, forStation = 0;

            foreach (Applicant a in Applicants)
            {
                if (a.receptionKey == r.Key)
                    total++;

                if (a.stationKey == key)
                    forStation++;
            }

            if (total >= r.maxApplicants || forStation >= 2)
                continue;

            // Je besser der Lohn, desto schneller melden sich Leute: unter halbem fairen Lohn niemand.
            float attract = Mathf.Clamp01((s.wage / Mathf.Max(1f, s.fairWage) - 0.5f) * 2f);
            float p;
            applicantProgress.TryGetValue(key, out p);
            p += dh / Mathf.Max(0.1f, r.applicantEveryHours) * attract;

            if (p >= 1f)
            {
                p = 0f;
                Applicant ap = new Applicant();
                ap.id = nextId++;
                ap.seed = Random.Range(1, 1000000);
                ap.expected = Mathf.Round(s.fairWage * Random.Range(0.8f, 1.2f));
                ap.receptionKey = r.Key;
                ap.stationKey = key;
                Applicants.Add(ap);
                rosterDirty = true;
            }

            applicantProgress[key] = p;
        }
    }

    private static float ReceptionWait(Applicant a)
    {
        ReceptionDesk r = FindReception(a.receptionKey);
        return r != null ? r.applicantWaitHours : 12f;
    }

    private void UpdateWorker(Worker w, float dt)
    {
        WorkStation s = FindStationOfWorker(w.id);

        // Arbeitsplatz fehlt (z. B. abgerissen oder noch nicht geladen): nach kurzer Zeit geht der Arbeiter.
        if (s == null)
        {
            w.orphanTimer += dt;

            if (w.orphanTimer > 30f)
                RemoveWorker(w, false);

            return;
        }

        w.orphanTimer = 0f;
        bool inShift = s.InShift(SkyController.Hour);

        switch (w.state)
        {
            case WState.Home:
                w.visible = false;

                if (inShift)
                {
                    ReceptionDesk r = ReceptionFor(s);
                    w.pos = r != null ? r.ArrivePosition() : s.StandPosition() - s.transform.forward * 3f;
                    w.visible = true;
                    w.state = WState.ToWork;
                    w.stuck = 0f;
                    w.stuckRef = w.pos;
                    w.offset = new Vector3(Random.Range(-0.4f, 0.4f), 0f, Random.Range(-0.4f, 0.4f));
                    rosterDirty = true;
                }

                break;

            case WState.ToWork:
                if (MoveTo(w, s.StandPosition(), dt))
                {
                    w.state = WState.Working;
                    w.yaw = s.StandYaw();
                    w.actTimer = 0.5f;
                    w.walking = false;
                }

                break;

            case WState.Working:
                if (!inShift)
                {
                    FinishCarry(w, s);
                    EndOfShift(w, s);
                    break;
                }

                if (s.job != StationJob.Hauler)
                {
                    w.walking = false;
                    w.yaw = s.StandYaw();
                }

                if (s.job == StationJob.Hauler)
                {
                    Haul(w, s, dt);
                    break;
                }

                if (s.job == StationJob.Miner)
                {
                    Mine(w, s, dt);
                    break;
                }

                w.actTimer -= dt;

                if (w.actTimer <= 0f)
                {
                    w.actTimer = 1.5f;
                    Operate(s);
                }

                break;

            case WState.ToHome:
            {
                ReceptionDesk r = ReceptionFor(s);
                Vector3 home = r != null ? r.ArrivePosition() : s.StandPosition() - s.transform.forward * 3f;

                if (MoveTo(w, home, dt))
                {
                    w.state = WState.Home;
                    w.visible = false;
                    w.walking = false;
                    rosterDirty = true;
                    CheckQuit(w);
                }

                break;
            }
        }
    }

    // Feierabend: Lohn zahlen, Maschine ausschalten, heimgehen.
    private void EndOfShift(Worker w, WorkStation s)
    {
        // Lohn: Der Host bezahlt aus der Kasse (PlayerWallet). Reicht das Geld nicht, bleibt der Lohn offen.
        if (w.wage <= 0f || PlayerWallet.TrySpend(w.wage))
        {
            w.unpaid = 0;
        }
        else
        {
            w.unpaid++;
            w.satisfaction -= 0.3f;
        }

        // Zufriedenheit: fairer Lohn erholt, zu niedriger Lohn nagt.
        float ratio = Mathf.Clamp01(w.wage / Mathf.Max(1f, s.fairWage));

        if (ratio >= 0.999f)
            w.satisfaction += recoverPerDay;
        else
            w.satisfaction -= lowWagePenaltyPerDay * (1f - ratio);

        w.satisfaction = Mathf.Clamp01(w.satisfaction);

        if (s.job == StationJob.Operator && s.switchOffAtShiftEnd)
        {
            foreach (MachineSwitch sw in s.Switches())
            {
                if (sw != null && sw.IsOn)
                    NetSync.Interact(sw);
            }
        }

        w.state = WState.ToHome;
        w.stuck = 0f;
        w.stuckRef = w.pos;
        rosterDirty = true;
    }

    private void CheckQuit(Worker w)
    {
        if (w.satisfaction <= 0.001f || w.unpaid >= quitAfterUnpaidDays)
            RemoveWorker(w, true);
    }

    // ---------- Traeger ----------

    private static Vector3 Approach(ItemStorage st, Transform point)
    {
        return point != null ? point.position : st.transform.position;
    }

    private static bool Accepts(ItemStorage st, ItemKind kind)
    {
        if (st.accepts == null)
            return false;

        foreach (ItemKind k in st.accepts)
        {
            if (k == kind)
                return true;
        }

        return false;
    }

    private static int Capacity(WorkStation s)
    {
        return s.useWheelbarrow ? Mathf.Max(1, s.wheelbarrowCapacity) : 1;
    }

    // Ablauf: warten -> zum Abholen gehen -> aufladen (ein Stueck nach dem anderen) -> zum Ablegen gehen -> abladen -> warten ...
    private void Haul(Worker w, WorkStation s, float dt)
    {
        ItemStorage a = s.pickup;
        ItemStorage b = s.dropoff;

        if (a == null || b == null)
        {
            w.walking = false;
            return;
        }

        // Mit Ladung auf der Schubkarre geht es etwas langsamer.
        w.speedMul = s.useWheelbarrow && w.carryCount > 0 ? s.loadedSpeed : 1f;

        if (w.haul == 0)
        {
            w.walking = false;
            w.actTimer -= dt;

            if (w.actTimer <= 0f)
            {
                w.actTimer = 1.5f;

                if (a.Count > 0 && !b.IsFull)
                {
                    w.haul = 1;
                    w.stuck = 0f;
                    w.stuckRef = w.pos;
                }
            }
        }
        else if (w.haul == 1)
        {
            if (MoveTo(w, Approach(a, s.pickupPoint), dt))
                Load(w, s, a, b, dt);
        }
        else
        {
            if (MoveTo(w, Approach(b, s.dropoffPoint), dt))
                Unload(w, b, dt);
        }
    }

    // Am Abhol-Lager: alle 0,35 s ein Stueck aufladen, bis voll oder das Lager leer ist.
    private void Load(Worker w, WorkStation s, ItemStorage a, ItemStorage b, float dt)
    {
        w.walking = false;
        w.stepTimer -= dt;

        if (w.stepTimer > 0f)
            return;

        w.stepTimer = 0.35f;
        int cap = Capacity(s);
        bool roomAtTarget = b.Count + w.load.Count < b.maxItems;

        if (w.load.Count < cap && a.Count > 0 && roomAtTarget)
        {
            GameObject item = a.TakeOut(a.transform.position + Vector3.up * 0.5f, Quaternion.identity);

            if (item != null)
            {
                ItemTag tag = item.GetComponent<ItemTag>();
                CarryItem c = new CarryItem();
                c.prefab = item.name;
                c.kind = tag != null ? tag.kind : ItemKind.Coal;
                c.metal = tag != null ? tag.Packed : "";
                c.mass = tag != null ? tag.massKg : 0f;
                NetItems.Consume(item);

                // Nimmt das Ziel diese Art nicht an, geht das Stueck zurueck und der Traeger wartet laenger.
                if (!Accepts(b, c.kind))
                {
                    a.AddFromMachine(c.prefab, c.kind, c.metal, c.mass);
                    w.haul = w.load.Count > 0 ? 2 : 0;
                    w.actTimer = 8f;
                    return;
                }

                w.load.Add(c);
                w.carryCount = w.load.Count;
                rosterDirty = true;
                return;
            }
        }

        // Fertig mit Aufladen.
        if (w.load.Count > 0)
        {
            w.haul = 2;
            w.stuck = 0f;
            w.stuckRef = w.pos;
        }
        else
        {
            w.haul = 0;
            w.actTimer = 1.5f;
        }
    }

    // Am Ziel: alle 0,35 s ein Stueck ablegen. Ist das Lager voll, wartet er.
    private void Unload(Worker w, ItemStorage b, float dt)
    {
        w.walking = false;
        w.stepTimer -= dt;

        if (w.stepTimer > 0f)
            return;

        w.stepTimer = 0.35f;

        if (w.load.Count == 0)
        {
            w.haul = 0;
            w.actTimer = 1f;
            return;
        }

        if (b.IsFull)
        {
            w.stepTimer = 1f;
            return;
        }

        CarryItem c = w.load[w.load.Count - 1];
        w.load.RemoveAt(w.load.Count - 1);
        b.AddFromMachine(c.prefab, c.kind, c.metal, c.mass);
        w.carryCount = w.load.Count;
        rosterDirty = true;

        if (w.load.Count == 0)
        {
            w.haul = 0;
            w.actTimer = 1f;
        }
    }

    // Feierabend / Entlassung mit Ladung: Sie wird am Ziel abgelegt, was nicht mehr passt, geht zurueck ins Abhol-Lager.
    private void FinishCarry(Worker w, WorkStation s)
    {
        if (w.load.Count == 0)
        {
            w.carryCount = 0;
            return;
        }

        foreach (CarryItem c in w.load)
        {
            if (s != null && s.dropoff != null && !s.dropoff.IsFull)
                s.dropoff.AddFromMachine(c.prefab, c.kind, c.metal, c.mass);
            else if (s != null && s.pickup != null)
                s.pickup.AddFromMachine(c.prefab, c.kind, c.metal, c.mass);
        }

        w.load.Clear();
        w.carryCount = 0;
        w.haul = 0;
        rosterDirty = true;
    }

    // ---------- Bergmann ----------

    private readonly Dictionary<int, Deposit> depositCache = new Dictionary<int, Deposit>();
    private readonly Dictionary<int, float> depositCacheTime = new Dictionary<int, float>();

    // Sucht (und merkt sich 30 s lang) ein Vorkommen mit Restmenge in der Naehe des Arbeitsplatzes.
    private bool FindDeposit(WorkStation s, VoxelWorld world, out Deposit dep)
    {
        int key = s.Key;
        float t;

        if (depositCache.TryGetValue(key, out dep) && depositCacheTime.TryGetValue(key, out t) && Time.time - t < 30f)
            return true;

        foreach (Deposit d in world.FindDeposits(s.transform.position, s.mineRadius, s.mineBlock))
        {
            if (d.reachableM3 - world.Ore.MinedByVillages(d.id) > s.volumePerPiece)
            {
                dep = d;
                depositCache[key] = d;
                depositCacheTime[key] = Time.time;
                return true;
            }
        }

        depositCache.Remove(key);
        dep = new Deposit();
        return false;
    }

    // Alle 'secondsPerPiece' Sekunden: ein Stueck aus dem Vorkommen abbauen (Grube waechst wie beim Dorf-Tagebau)
    // und ins Ziel-Lager legen.
    private void Mine(Worker w, WorkStation s, float dt)
    {
        w.walking = false;
        w.yaw = s.StandYaw();
        w.actTimer -= dt;

        if (w.actTimer > 0f)
            return;

        w.actTimer = Mathf.Max(1f, s.secondsPerPiece);

        VoxelWorld world = VoxelWorld.Instance;

        if (world == null || !world.IsReady || world.Ore == null || s.pieceItem == null || s.dropoff == null)
        {
            w.actTimer = 3f;
            return;
        }

        // Die Grube kann den Boden unter ihm absenken: Hoehe nachfuehren.
        w.pos = SnapGround(w.pos);

        ItemKind kind = s.mineBlock == BlockType.Coal ? ItemKind.Coal : ItemKind.Ore;

        if (s.dropoff.IsFull)
        {
            w.actTimer = 3f;
            return;
        }

        if (!Accepts(s.dropoff, kind))
        {
            w.actTimer = 10f;
            return;
        }

        Deposit dep;

        if (!FindDeposit(s, world, out dep))
        {
            w.actTimer = 10f;
            return;
        }

        float taken = world.MineDeposit(dep, s.volumePerPiece, float.NaN);

        if (taken < s.volumePerPiece * 0.5f)
        {
            // Vorkommen leer: naechstes Mal neu suchen.
            depositCache.Remove(s.Key);
            return;
        }

        ItemTag tag = s.pieceItem.GetComponent<ItemTag>();
        string metal = tag != null ? tag.metal : "";
        float mass = tag != null ? tag.massKg : 0f;

        if (kind == ItemKind.Ore)
        {
            if (string.IsNullOrEmpty(metal))
                metal = "Iron";

            metal = Composition.Pack(Composition.BaseOf(metal), world.OreCompositionAt(dep.center, 80f, s.mineBlock));
        }

        s.dropoff.AddFromMachine(s.pieceItem.name, kind, metal, mass);
    }

    // Die eigentliche Arbeit: Schalter einschalten, Kohle nachlegen.
    private void Operate(WorkStation s)
    {
        if (s.boiler != null && s.coalSupply != null && s.boiler.CoalStock < s.refillBelow &&
            s.boiler.HasCoalSpace && s.coalSupply.Count > 0)
        {
            // Ein Stueck aus dem Lager nehmen. Ist es Kohle, kommt es in den Kessel.
            GameObject item = s.coalSupply.TakeOut(s.coalSupply.transform.position + Vector3.up * 0.5f, Quaternion.identity);

            if (item != null)
            {
                if (item.GetComponent<CollectibleCoal>() != null)
                {
                    NetItems.Consume(item);
                    NetSync.AddCoal(s.boiler);
                }
            }
        }

        foreach (MachineSwitch sw in s.Switches())
        {
            if (sw != null && !sw.IsOn)
                NetSync.Interact(sw);
        }
    }

    // ---------- Bewegung (ohne NavMesh) ----------

    // Geht ein Stueck Richtung Ziel. true = angekommen.
    private bool MoveTo(Worker w, Vector3 target, float dt)
    {
        Vector3 flatTarget = target + w.offset * Mathf.Clamp01(Vector3.Distance(w.pos, target) / 3f);
        Vector3 to = flatTarget - w.pos;
        to.y = 0f;
        float dist = to.magnitude;

        if (dist < 0.25f)
        {
            w.pos = SnapGround(target);
            w.walking = false;
            return true;
        }

        Vector3 dir = to / dist;
        float step = Mathf.Min(walkSpeed * w.speedMul * dt, dist);

        // Hindernis voraus? Dann seitlich ausweichen.
        Vector3 chest = w.pos + Vector3.up * 1f;
        float[] angles = { 0f, 40f, -40f, 80f, -80f };

        // Kurz vor dem Ziel (Maschine steht oft direkt davor) wird nicht mehr ausgewichen.
        foreach (float a in angles)
        {
            if (dist < 1.2f)
                break;

            Vector3 d = Quaternion.Euler(0f, a, 0f) * dir;
            RaycastHit hit;

            if (!Physics.SphereCast(chest, 0.25f, d, out hit, step + 0.45f, ~0, QueryTriggerInteraction.Ignore) ||
                hit.collider.transform.IsChildOf(transform))
            {
                dir = d;
                break;
            }
        }

        Vector3 next = w.pos + dir * step;

        // Ist unter dem naechsten Schritt noch kein Gelaende geladen? Dann kurz warten (der Anker laedt es nach).
        if (VoxelWorld.Instance != null && w.groundWait < groundWaitSeconds && !HasGround(next))
        {
            w.groundWait += dt;
            w.walking = false;
            return false;
        }

        w.groundWait = 0f;
        w.pos = SnapGround(next);
        w.yaw = Mathf.LerpAngle(w.yaw, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, 1f - Mathf.Exp(-8f * dt));
        w.walking = true;

        // Haengt er fest? Dann ans Ziel setzen.
        w.stuck += dt;

        if ((w.pos - w.stuckRef).sqrMagnitude > 0.5f)
        {
            w.stuck = 0f;
            w.stuckRef = w.pos;
        }
        else if (w.stuck > stuckSeconds)
        {
            w.pos = SnapGround(target);
            w.stuck = 0f;
            w.stuckRef = w.pos;
        }

        return false;
    }

    private bool HasGround(Vector3 p)
    {
        return Physics.Raycast(p + Vector3.up * groundProbeHeight, Vector3.down, groundProbeHeight + 6f, ~0,
            QueryTriggerInteraction.Ignore);
    }

    // Stellt die Hoehe auf den Boden (hoechster Treffer unterhalb der Figur).
    private Vector3 SnapGround(Vector3 p)
    {
        RaycastHit hit;

        if (Physics.Raycast(p + Vector3.up * groundProbeHeight, Vector3.down, out hit, groundProbeHeight + 6f, ~0,
                QueryTriggerInteraction.Ignore))
            p.y = hit.point.y;

        return p;
    }

    // ---------- Mitspieler ----------

    private void UpdateClient(float dt)
    {
        foreach (Worker w in Employed)
        {
            float k = 1f - Mathf.Exp(-8f * dt);
            Vector3 before = w.pos;

            if ((w.netPos - w.pos).sqrMagnitude > 25f)
                w.pos = w.netPos;
            else
                w.pos = Vector3.Lerp(w.pos, w.netPos, k);

            w.yaw = Mathf.LerpAngle(w.yaw, w.netYaw, k);
            w.walking = (w.pos - before).sqrMagnitude > 0.00001f * dt * 60f && w.visible;
        }
    }

    // ---------- Figuren ----------

    private void UpdateFigures(float dt)
    {
        foreach (Worker w in Employed)
        {
            if (w.figure == null)
            {
                WorkStation own = FindStationOfWorker(w.id);
                string role = own != null && own.job == StationJob.Hauler ? "npc.role.hauler"
                            : own != null && own.job == StationJob.Miner ? "npc.role.miner" : "npc.role.operator";
                w.figure = NpcFigure.Create(transform, w.pos, w.yaw, NpcFigure.NameFor(w.seed), role,
                    Shirts[Mathf.Abs(w.seed) % Shirts.Length], new Color(0.2f, 0.2f, 0.2f), false, false);
                w.figure.faceGuests = false;
            }

            // Nur der Host haelt das Gelaende um arbeitende Arbeiter geladen.
            bool wantAnchor = !NetSync.IsClient && w.visible && workerTerrainChunks > 0;

            if (wantAnchor && !w.anchored)
            {
                TerrainKeeper.Attach(w.figure.transform, ref w.anchor, workerTerrainChunks);
                w.anchored = true;
            }
            else if (!wantAnchor && w.anchored)
            {
                TerrainKeeper.Detach(ref w.anchor);
                w.anchored = false;
            }

            w.figure.SetVisible(w.visible);
            w.figure.transform.position = w.pos;
            w.figure.transform.rotation = Quaternion.Euler(0f, w.yaw, 0f);
            w.figure.walking = w.walking;
            ShowProps(w);
        }

        foreach (ReceptionDesk r in ReceptionDesk.All)
        {
            if (r == null)
                continue;

            int slot = 0;

            foreach (Applicant a in Applicants)
            {
                if (a.receptionKey != r.Key)
                    continue;

                Vector3 spot = SnapGround(r.WaitSpot(slot));
                Quaternion look = Quaternion.Euler(0f, (r.arrivePoint != null ? r.arrivePoint.eulerAngles.y : r.transform.eulerAngles.y) + 180f, 0f);

                if (a.figure == null)
                {
                    a.figure = NpcFigure.Create(transform, spot, look.eulerAngles.y, NpcFigure.NameFor(a.seed),
                        "npc.role.applicant", Shirts[Mathf.Abs(a.seed) % Shirts.Length], new Color(0.3f, 0.25f, 0.2f), false, false);
                    a.figure.faceGuests = false;
                }

                a.figure.transform.position = spot;
                a.figure.transform.rotation = look;
                slot++;
            }
        }
    }

    // Anzeige am Arbeiter: Schubkarre (nur Traeger mit Schubkarre) und Ladung. Rein optisch, bei jedem Rechner lokal.
    private void ShowProps(Worker w)
    {
        Transform f = w.figure.transform;
        WorkStation s = FindStationOfWorker(w.id);
        bool barrow = s != null && s.job == StationJob.Hauler && s.useWheelbarrow && w.visible;
        Transform cart = f.Find("Karre");

        if (barrow && cart == null)
            cart = BuildBarrow(f, s);
        else if (!barrow && cart != null)
        {
            Destroy(cart.gameObject);
            cart = null;
        }

        // Ladung: auf der Karre (Karre) oder als kleine Kiste vor der Brust (per Hand).
        Transform load = f.Find("Last");
        bool showLoad = w.carryCount > 0 && w.visible;

        if (showLoad && load == null)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "Last";
            Destroy(box.GetComponent<Collider>());
            box.transform.SetParent(cart != null ? cart : f, false);
            Renderer rend = box.GetComponent<Renderer>();

            if (rend != null)
                rend.material.color = new Color(0.4f, 0.3f, 0.2f);

            load = box.transform;
        }
        else if (!showLoad && load != null)
        {
            Destroy(load.gameObject);
            load = null;
        }

        if (load != null)
        {
            if (cart != null)
            {
                float fill = Mathf.Clamp01(w.carryCount / Mathf.Max(1f, s.wheelbarrowCapacity));
                load.localScale = new Vector3(0.5f, 0.08f + 0.25f * fill, 0.6f);
                load.localPosition = new Vector3(0f, 0.38f + load.localScale.y * 0.5f, 0.35f);
            }
            else
            {
                load.localScale = new Vector3(0.3f, 0.25f, 0.3f);
                load.localPosition = new Vector3(0f, 1.05f, 0.35f);
            }
        }
    }

    // Schubkarre vor dem Arbeiter: eigenes Modell (nur Optik) oder einfache Platzhalter-Karre.
    private Transform BuildBarrow(Transform figure, WorkStation s)
    {
        GameObject root = new GameObject("Karre");
        root.transform.SetParent(figure, false);
        root.transform.localPosition = new Vector3(0f, 0f, 0.7f);

        if (s.wheelbarrowModel != null)
        {
            GameObject m = Instantiate(s.wheelbarrowModel, root.transform);
            m.transform.localPosition = Vector3.zero;
            m.transform.localRotation = Quaternion.identity;

            foreach (Rigidbody rb in m.GetComponentsInChildren<Rigidbody>(true))
                Destroy(rb);

            foreach (Collider c in m.GetComponentsInChildren<Collider>(true))
                Destroy(c);

            foreach (MonoBehaviour mb in m.GetComponentsInChildren<MonoBehaviour>(true))
                Destroy(mb);

            return root.transform;
        }

        // Platzhalter: Mulde, Rad, zwei Holme
        Color wood = new Color(0.45f, 0.3f, 0.15f);
        AddPart(root.transform, PrimitiveType.Cube, "Mulde", new Vector3(0f, 0.38f, 0.35f), new Vector3(0.6f, 0.08f, 0.8f), wood);
        AddPart(root.transform, PrimitiveType.Cylinder, "Rad", new Vector3(0f, 0.2f, 0.75f), new Vector3(0.4f, 0.04f, 0.4f), new Color(0.15f, 0.15f, 0.15f))
            .localRotation = Quaternion.Euler(0f, 0f, 90f);
        AddPart(root.transform, PrimitiveType.Cube, "HolmL", new Vector3(-0.25f, 0.45f, -0.05f), new Vector3(0.05f, 0.05f, 0.7f), wood);
        AddPart(root.transform, PrimitiveType.Cube, "HolmR", new Vector3(0.25f, 0.45f, -0.05f), new Vector3(0.05f, 0.05f, 0.7f), wood);

        return root.transform;
    }

    private static Transform AddPart(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Color color)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = name;
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        Renderer r = g.GetComponent<Renderer>();

        if (r != null)
            r.material.color = color;

        return g.transform;
    }

    // ---------- Speichern ----------

    public static void Save(StateBag bag)
    {
        if (Instance != null)
            Instance.WriteSave(bag);
    }

    public static void Load(StateBag bag)
    {
        if (Instance != null)
            Instance.ReadSave(bag);
        else
            PendingBag = bag;
    }

    private static StateBag PendingBag
    {
        set
        {
            // Das Objekt gibt es noch nicht: erzeugen und die Daten uebergeben.
            Ensure();

            if (Instance != null)
                Instance.ReadSave(value);
        }
    }

    private void WriteSave(StateBag bag)
    {
        bag.SetInt("work.next", nextId);
        bag.SetBool("work.auto", autoHire);
        bag.SetInt("work.count", Employed.Count);

        for (int i = 0; i < Employed.Count; i++)
        {
            Worker w = Employed[i];
            string k = "work." + i + ".";
            bag.SetInt(k + "id", w.id);
            bag.SetInt(k + "seed", w.seed);
            bag.SetFloat(k + "wage", w.wage);
            bag.SetFloat(k + "mood", w.satisfaction);
            bag.SetInt(k + "unpaid", w.unpaid);
        }
    }

    private void ReadSave(StateBag bag)
    {
        // Mitspieler bekommen die Arbeiter vom Host.
        if (NetSync.IsClient)
            return;

        foreach (Worker w in Employed)
        {
            if (w.figure != null)
                Destroy(w.figure.gameObject);
        }

        Employed.Clear();
        nextId = Mathf.Max(1, bag.GetInt("work.next", 1));
        autoHire = bag.GetBool("work.auto", false);
        int count = bag.GetInt("work.count", 0);

        for (int i = 0; i < count; i++)
        {
            string k = "work." + i + ".";
            Worker w = new Worker();
            w.id = bag.GetInt(k + "id", 0);
            w.seed = bag.GetInt(k + "seed", 1);
            w.wage = bag.GetFloat(k + "wage", 0f);
            w.satisfaction = bag.GetFloat(k + "mood", 1f);
            w.unpaid = bag.GetInt(k + "unpaid", 0);

            if (w.id > 0)
                Employed.Add(w);
        }

        rosterDirty = true;
    }

    // ---------- Roster vom Host uebernehmen (Mitspieler) ----------

    public Worker EnsureWorker(int id)
    {
        Worker w = GetWorker(id);

        if (w == null)
        {
            w = new Worker();
            w.id = id;
            Employed.Add(w);
        }

        return w;
    }

    public Applicant EnsureApplicant(int id)
    {
        Applicant a = GetApplicant(id);

        if (a == null)
        {
            a = new Applicant();
            a.id = id;
            Applicants.Add(a);
        }

        return a;
    }

    // Entfernt alles, was nicht in den uebergebenen Nummern vorkommt (inkl. Figuren).
    public void KeepOnly(HashSet<int> workerIds, HashSet<int> applicantIds)
    {
        for (int i = Employed.Count - 1; i >= 0; i--)
        {
            if (!workerIds.Contains(Employed[i].id))
            {
                if (Employed[i].figure != null)
                    Destroy(Employed[i].figure.gameObject);

                Employed.RemoveAt(i);
            }
        }

        for (int i = Applicants.Count - 1; i >= 0; i--)
        {
            if (!applicantIds.Contains(Applicants[i].id))
            {
                if (Applicants[i].figure != null)
                    Destroy(Applicants[i].figure.gameObject);

                Applicants.RemoveAt(i);
            }
        }
    }

    // Wenn jemand beitritt oder die Verbindung endet.
    public void MarkRosterDirty()
    {
        rosterDirty = true;
        rosterTimer = 0f;
    }

    public void ClearAll()
    {
        KeepOnly(new HashSet<int>(), new HashSet<int>());
    }
}