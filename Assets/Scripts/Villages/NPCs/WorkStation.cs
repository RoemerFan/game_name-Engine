using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  WorkStation: Ein Arbeitsplatz an einer Maschine (z. B. Kessel, Generator, Pumpe).
//
//  So benutzt du es:
//   1. Dieses Skript auf das Maschinen-Prefab legen (oder ein Kind-Objekt davon).
//   2. "Standpunkt" setzen: eine Stelle, wo der Arbeiter stehen soll (leeres Kind-Objekt, Fuesse am Boden).
//      Ohne Standpunkt steht der Arbeiter 1,5 m vor der Maschine.
//   3. Unter "Bedienung" die Schalter eintragen, die der Arbeiter ein- und ausschalten soll
//      (leer = alle MachineSwitch im Prefab). Beim Kessel optional das Kohlelager.
//   4. Im Spiel: Am Empfang (ReceptionDesk) die Stelle ausschreiben. Es melden sich Bewerber.
//
//  Der Arbeitsplatz speichert selbst, ob er ausgeschrieben ist und wer dort arbeitet.
// =====================================================================
// Art der Stelle: Maschinenwaerter bedient Schalter/Kessel, Traeger bringt Gegenstaende von einem Lager zum anderen.
public enum StationJob { Operator = 0, Hauler = 1, Miner = 2 }

public class WorkStation : MonoBehaviour, ISaveable
{
    public static readonly List<WorkStation> All = new List<WorkStation>();

    [Header("Anzeige")]
    [Tooltip("Name der Stelle (Loc-Schluessel oder Klartext), z. B. 'Kesselwaerter'.")]
    public string stationName = "Maschinenwaerter";

    [Header("Art der Stelle")]
    [Tooltip("Maschinenwaerter: bedient Schalter und versorgt den Kessel. Traeger: traegt Gegenstaende von 'Abholen' nach 'Ablegen'. " +
             "Bergmann: baut ein Vorkommen in der Naehe ab und legt das Erz/die Kohle in 'Ablegen'.")]
    public StationJob job = StationJob.Operator;

    [Header("Ort")]
    [Tooltip("Hier steht der Arbeiter (Fuesse am Boden). Leer = 1,5 m vor der Maschine.")]
    public Transform standPoint;

    [Header("Bedienung")]
    [Tooltip("Diese Schalter bedient der Arbeiter. Leer = alle MachineSwitch im Prefab.")]
    public MachineSwitch[] switches;

    [Tooltip("Optional: Kessel, den der Arbeiter mit Kohle versorgt.")]
    public Boiler boiler;

    [Tooltip("Optional: Lager, aus dem der Arbeiter die Kohle nimmt (z. B. eine Kiste neben dem Kessel).")]
    public ItemStorage coalSupply;

    [Tooltip("Der Arbeiter legt Kohle nach, wenn der Kohlevorrat im Kessel unter diesen Wert faellt.")]
    public int refillBelow = 8;

    [Tooltip("An: Zum Feierabend schaltet der Arbeiter die Maschine aus.")]
    public bool switchOffAtShiftEnd = true;

    [Header("Traeger (nur bei Art = Traeger)")]
    [Tooltip("Lager, aus dem der Traeger ein Stueck nach dem anderen nimmt (z. B. Ausgabe eines Ofens).")]
    public ItemStorage pickup;

    [Tooltip("Lager, in das er die Stuecke legt. Es muss die Art der Gegenstaende annehmen (accepts).")]
    public ItemStorage dropoff;

    [Tooltip("Optional: genauer Punkt, an dem er beim Abholen steht (sonst am Lager selbst).")]
    public Transform pickupPoint;

    [Tooltip("Optional: genauer Punkt, an dem er ablegt (sonst am Lager selbst).")]
    public Transform dropoffPoint;

    [Tooltip("An: Der Traeger schiebt eine Schubkarre und faehrt mehrere Stuecke auf einmal. Aus: Er traegt ein Stueck per Hand.")]
    public bool useWheelbarrow = false;

    [Tooltip("So viele Stuecke passen auf die Schubkarre (nur mit Schubkarre).")]
    [Range(1, 40)] public int wheelbarrowCapacity = 10;

    [Tooltip("Optional: Modell der Schubkarre (nur zur Anzeige; Rigidbody/Collider werden entfernt). Leer = einfache Platzhalter-Karre. " +
             "Das Modell sollte mit der Front nach +Z und dem Rad vorn ausgerichtet sein.")]
    public GameObject wheelbarrowModel;

    [Tooltip("Tempo des Traegers mit voller Schubkarre im Verhaeltnis zum normalen Gehen (0.5 = halb so schnell).")]
    [Range(0.3f, 1f)] public float loadedSpeed = 0.75f;

    [Header("Bergmann (nur bei Art = Bergmann; Ziel-Lager = 'Ablegen' oben)")]
    [Tooltip("Welches Material er abbaut.")]
    public BlockType mineBlock = BlockType.Iron;

    [Tooltip("Der Gegenstand, der pro Abbau-Schritt entsteht (z. B. dein Erz- oder Kohle-Prefab; muss in der Gegenstands-Liste " +
             "des SaveSystems stehen, wie die Abwurf-Prefabs des VoxelDiggers).")]
    public GameObject pieceItem;

    [Tooltip("So weit (Meter) um diesen Arbeitsplatz sucht er ein Vorkommen.")]
    public float mineRadius = 25f;

    [Tooltip("So viele Sekunden dauert ein Stueck.")]
    public float secondsPerPiece = 12f;

    [Tooltip("So viele Kubikmeter Vorkommen verbraucht ein Stueck (kleiner = mehr Stuecke pro Vorkommen).")]
    public float volumePerPiece = 0.05f;

    [Header("Gelaende")]
    [Tooltip("So viele Chunk-Spalten (je 8 m) rund um den Arbeitsplatz bleiben geladen, auch wenn kein Spieler in der Naehe ist. " +
             "Damit arbeiten die Arbeiter auch weit weg vom Spieler. 0 = nicht halten.")]
    [Range(0, 6)] public int keepTerrainChunks = 2;

    [Header("Arbeitszeit und Lohn")]
    [Tooltip("Schichtbeginn (Uhr, 0-24).")]
    [Range(0f, 24f)] public float shiftStart = 8f;

    [Tooltip("Schichtende (Uhr, 0-24). Kleiner als Beginn = Nachtschicht ueber Mitternacht.")]
    [Range(0f, 24f)] public float shiftEnd = 17f;

    [Tooltip("Ein fairer Tageslohn. Zahlst du weniger, werden die Arbeiter unzufrieden und kuendigen irgendwann.")]
    public float fairWage = 40f;

    [Tooltip("Der Tageslohn, der aktuell geboten wird (kann am Empfang geaendert werden).")]
    public float wage = 40f;

    // Zustand (wird gespeichert und ueber die Maschinen-Schnappschuesse synchronisiert)
    [HideInInspector] public bool posted;     // Stelle ausgeschrieben
    [HideInInspector] public int workerId;    // 0 = niemand

    public bool Vacant { get { return workerId == 0; } }

    void OnEnable()
    {
        if (!All.Contains(this))
            All.Add(this);

        WorkerManager.Ensure();
        TerrainKeeper.Attach(transform, ref anchorObject, keepTerrainChunks);
    }

    void OnDisable()
    {
        All.Remove(this);
        TerrainKeeper.Detach(ref anchorObject);
    }

    private Transform anchorObject;

    void Reset()
    {
        switches = GetComponentsInChildren<MachineSwitch>(true);
        boiler = GetComponentInChildren<Boiler>(true);
    }

    // Die Schalter, die bedient werden.
    public MachineSwitch[] Switches()
    {
        if (switches == null || switches.Length == 0)
            switches = GetComponentsInChildren<MachineSwitch>(true);

        return switches;
    }

    public Vector3 StandPosition()
    {
        if (standPoint != null)
            return standPoint.position;

        return transform.position + transform.forward * 1.5f;
    }

    public float StandYaw()
    {
        if (standPoint != null)
            return standPoint.eulerAngles.y;

        // Zur Maschine hin schauen.
        return transform.eulerAngles.y + 180f;
    }

    public string DisplayName()
    {
        return Loc.Resolve(stationName);
    }

    // Ist jetzt Schichtzeit?
    public bool InShift(float hour)
    {
        if (Mathf.Approximately(shiftStart, shiftEnd))
            return true;

        if (shiftStart < shiftEnd)
            return hour >= shiftStart && hour < shiftEnd;

        return hour >= shiftStart || hour < shiftEnd;
    }

    // Eindeutige Nummer fuer das Netzwerk.
    private int cachedKey;
    private int cachedFrame = -1;

    public int Key
    {
        get
        {
            if (cachedFrame != Time.frameCount)
            {
                cachedKey = WorkerManager.KeyOf(this);
                cachedFrame = Time.frameCount;
            }

            return cachedKey;
        }
    }

    public void SaveState(StateBag bag)
    {
        bag.SetBool("posted", posted);
        bag.SetInt("worker", workerId);
        bag.SetFloat("wage", wage);
    }

    public void LoadState(StateBag bag)
    {
        // Mitspieler uebernehmen Ausschreibung/Lohn ueber die Arbeiter-Nachrichten (NetWork), nicht ueber Schnappschuesse,
        // damit sich nichts widerspricht.
        if (NetSync.IsClient && NetSync.IsReady)
            return;

        posted = bag.GetBool("posted", posted);
        workerId = bag.GetInt("worker", workerId);
        wage = bag.GetFloat("wage", wage);
    }
}