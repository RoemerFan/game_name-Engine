using UnityEngine;
using UnityEngine.Events;

// Kleiner Notstrom-Generator.
//  - Diesel: Reissleine ziehen (mehrmals F), dann laeuft der Motor selbst,
//    solange Diesel im Tank ist. Volle Leistung.
//  - Handkurbel: Auch ohne Diesel. Jedes Druecken dreht den Laeufer kurz an,
//    es gibt nur wenig Leistung, solange man kurbelt.
//
// Diesel kommt ueber FuelCanister (Kanister aufheben und in den Einfuellstutzen
// "FuelInlet" werfen).
//
// Prefab: Modell mit festem Collider, DieselGenerator an der Wurzel, ein
// Port (Power), ein Kind mit FuelInlet. Optional: GeneratorControl-Kinder fuer
// Reissleine, Kurbel und Stopp-Knopf. Ohne diese bedient man alles direkt am
// Gehaeuse (F).
public class DieselGenerator : MonoBehaviour, IPowerProducer, IInteractable, IInteractPriority, IInteractSuppress, ISaveable
{
    // Das Gehaeuse selbst hat niedrige Prioritaet: Einzelne Bedienelemente (Reissleine, Kurbel, Stopp, Umbau-Schalter)
    // gewinnen beim Zielen, auch wenn eine grosse Zone (Einfuellzone) davor liegt.
    public int InteractPriority { get { return -1; } }

    // Steht der Generator auf Raedern (Wheelbarrow) und hat eigene Bedienelemente (GeneratorControl), dann
    // gehoert die Taste F am Gehaeuse dem Karren-Griff; Kurbeln/Starten laeuft ueber die Bedienelemente.
    private Wheelbarrow cart;
    private bool cartChecked;

    public bool SuppressInteract
    {
        get
        {
            if (!cartChecked)
            {
                cartChecked = true;
                cart = GetComponent<Wheelbarrow>();

                if (cart != null && GetComponentInChildren<GeneratorControl>(true) == null)
                    cart = null;   // keine Bedienelemente: dann bleibt das Gehaeuse bedienbar
            }

            return cart != null && cart.enabled;
        }
    }

    [Header("Motor")]
    [SerializeField] private float ratedPowerKW = 12f;
    [SerializeField] private float tankCapacityLiters = 20f;
    [SerializeField] private float startingFuel = 0f;
    [Tooltip("Dieselverbrauch pro Sekunde bei Nennleistung.")]
    [SerializeField] private float litersPerSecondAtRated = 0.05f;
    [Tooltip("Dieselverbrauch pro Sekunde im Leerlauf.")]
    [SerializeField] private float litersPerSecondIdle = 0.008f;

    [Header("Treibstoff")]
    [Tooltip("Welcher Treibstoff der Motor verbrennt. Diesel = normaler Dieselmotor. Benzin = Benzinmotor " +
             "(vertraegt Diesel schlecht). Gleiche Maschine, anderer Motor: einfach hier umstellen.")]
    [SerializeField] private FuelEngineKind engineKind = FuelEngineKind.Diesel;

    [Tooltip("An: Im Spiel kann man den Motor umbauen (Diesel <-> Benzin), solange Motor aus und Tank leer sind. " +
             "Der Umbau-Schalter wird als kleines Kind-Objekt angelegt (oder setze selbst einen EngineKindSwitch " +
             "mit Collider an die gewuenschte Stelle des Modells).")]
    [SerializeField] private bool allowEngineSwap = true;
    [Tooltip("Wo der automatisch angelegte Umbau-Schalter sitzt (lokal zur Maschine).")]
    [SerializeField] private Vector3 swapSwitchPosition = new Vector3(0.45f, 0.35f, 0.45f);

    [Header("Umschalter Diesel / Benzin (optional)")]
    [Tooltip("Optional: Ein eigener Schalter (MachineSwitch) am Modell. AUS = Dieselmotor, AN = Benzinmotor. " +
             "Umstellen geht nur bei stehendem Motor und leerem Tank, sonst springt der Schalter zurueck. " +
             "Ist hier ein Schalter eingetragen, wird der gelbe Umbau-Wuerfel nicht angelegt.")]
    [SerializeField] private MachineSwitch fuelTypeSwitch;

    [Header("Einfuellzone")]
    [Tooltip("An: Hat der Generator keinen FuelInlet, wird automatisch eine Einfuellzone angelegt. " +
             "Dorthin wirft man einen Kanister, sein Inhalt fliesst in den Tank.")]
    [SerializeField] private bool autoFuelZone = true;
    [Tooltip("Mitte der Einfuellzone (lokal zur Maschine).")]
    [SerializeField] private Vector3 fuelZoneCenter = new Vector3(0f, 0.9f, 0.6f);
    [Tooltip("Groesse der Einfuellzone.")]
    [SerializeField] private Vector3 fuelZoneSize = new Vector3(0.7f, 0.6f, 0.7f);

    [Header("Anlassen (Reissleine)")]
    [Tooltip("Aus = Das Modell hat keine Reissleine. Dann bleibt am Gehaeuse (F) nur die Kurbel, " +
             "und eine PullStart-Bedienung wird ignoriert.")]
    [SerializeField] private bool hasPullCord = true;
    [SerializeField] private int pullsToStart = 3;
    [SerializeField] private float pullWindowSeconds = 2.5f;

    [Header("Handkurbel")]
    [SerializeField] private float handPowerKW = 1.5f;
    [SerializeField] private float crankSecondsPerPress = 1.2f;
    [SerializeField] private float crankSpinUpRpmPerSecond = 1500f;

    [Header("Läufer")]
    [SerializeField] private float nominalRpm = 3000f;
    [SerializeField] private float spinUpRpmPerSecond = 800f;
    [SerializeField] private float spinDownRpmPerSecond = 200f;
    [SerializeField] private float nominalFrequencyHz = 50f;

    [Header("Überlast")]
    [SerializeField] private float overloadDroop = 0.08f;
    [SerializeField] private float droopRpmPerSecond = 60f;

    [Header("Schalter (optional, trennt vom Netz)")]
    [SerializeField] private MachineSwitch machineSwitch;

    // Optionaler zweiter Schalter: Motor AN/AUS (zusaetzlich oder statt Reissleine).
    // An = Motor startet (wenn Sprit im Tank), Aus = Motor stoppt.
    // Der andere Schalter (machineSwitch) bleibt fuers An-/Abkoppeln vom Netz.
    [SerializeField] private MachineSwitch engineSwitch;

    [Header("Optik (optional)")]
    [SerializeField] private Transform rotor;
    private RotorSpin spin; // berechnet die Drehung um die Modellmitte
    [SerializeField] private Vector3 rotorAxis = Vector3.up;
    [SerializeField] private float rotorVisualFactor = 0.05f;
    [Tooltip("Die Kurbel (Modell-Teil). Dreht sich, solange gekurbelt wird.")]
    [SerializeField] private Transform crankHandle;
    [Tooltip("Optional: Leeres Objekt genau auf der Drehachse der Kurbel (Kind der Kurbel). " +
             "Leer = Drehung um die Mitte des Kurbel-Teils.")]
    [SerializeField] private Transform crankPivot;
    [Tooltip("Drehachse (z. B. (0,0,1) = blaue Achse). Mit Pivot im Raum des Pivots, " +
             "sonst im Raum des Kurbel-Objekts.")]
    [SerializeField] private Vector3 crankAxis = Vector3.forward;
    [Tooltip("Volle Umdrehungen der Kurbel pro Druck auf F.")]
    [SerializeField] private float crankTurnsPerPress = 1f;
    private RotorSpin crankSpin;
    [SerializeField] private UnityEvent<bool> onEngineChanged;

    [Header("Debug-Anzeige")]
    [SerializeField] private bool showDebugInfo = true;
    [SerializeField] private float debugDistance = 8f;
    [Tooltip("Optional: Leeres Objekt, an dessen Position der Info-Text erscheint. " +
             "Leer = Hoehe ueber dem Nullpunkt der Maschine (siehe 'Debug Height').")]
    [SerializeField] private Transform infoAnchor;
    [SerializeField] private float debugHeight = 2f;

    private float fuel;

    // Zusammensetzung des Treibstoffs im Tank (Prozent, siehe FuelMix) und die daraus folgende Wirkung.
    private float[] tankMix = FuelMix.Standard();
    private FuelEffects fx = FuelMix.Effects(FuelMix.Standard(), FuelEngineKind.Diesel);

    private bool engineRunning;
    private float rpm;
    private float requestedPowerKW;
    private float deliveredPowerKW;
    private int pullCount;
    private float pullTimer;
    private float crankTimer;

    public bool EngineRunning => engineRunning;
    public bool IsCranking => crankTimer > 0f;
    public float Fuel => fuel;
    public float FuelCapacity => tankCapacityLiters;
    public int PullCount => pullCount;
    public int PullsToStart => pullsToStart + fx.extraPulls;

    // Dunkelheit des Abgases 0 bis 1 (fuer Rauch-Effekte).
    public float ExhaustSmoke => engineRunning ? fx.smoke : 0f;

    // Zusammensetzung des Tankinhalts (Prozent: Diesel, Benzin, Wachs, Teer, Schwefel, Wasser).
    public float[] TankMix => tankMix;

    public FuelEngineKind EngineKind => engineKind;

    // Legt eine Trigger-Zone mit FuelInlet an und eine kleine gelbe Marke als Einfuelloeffnung.
    private void CreateFuelZone()
    {
        GameObject zone = new GameObject("FuelZone");
        zone.transform.SetParent(transform, false);
        zone.transform.localPosition = fuelZoneCenter;

        BoxCollider box = zone.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = fuelZoneSize;
        zone.AddComponent<FuelInlet>();

        // Sichtbare Marke am Boden der Zone.
        GameObject mark = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        mark.name = "FuelZoneMark";
        Destroy(mark.GetComponent<Collider>());
        mark.transform.SetParent(zone.transform, false);
        mark.transform.localPosition = new Vector3(0f, -fuelZoneSize.y * 0.5f, 0f);
        mark.transform.localScale = new Vector3(fuelZoneSize.x, 0.01f, fuelZoneSize.z);
        mark.GetComponent<Renderer>().material = new Material(Shader.Find("Standard")) { color = new Color(0.9f, 0.7f, 0.1f) };
    }

    private void OnDrawGizmosSelected()
    {
        if (!autoFuelZone)
            return;

        Gizmos.color = Color.yellow;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(fuelZoneCenter, fuelZoneSize);
        Gizmos.matrix = Matrix4x4.identity;
    }

    // Motor umbauen (Diesel <-> Benzin). Nur bei stehendem Motor und leerem Tank.
    // Gibt "" zurueck, wenn es geklappt hat, sonst den Textschluessel des Grundes.
    public string TrySwapEngine()
    {
        if (engineRunning || rpm > 5f)
            return "diesel.swap.running";

        if (fuel > 0.05f)
            return "diesel.swap.tankfull";

        engineKind = engineKind == FuelEngineKind.Diesel ? FuelEngineKind.Petrol : FuelEngineKind.Diesel;
        tankMix = engineKind == FuelEngineKind.Diesel ? FuelMix.Standard() : (float[])FuelMix.StandardPetrol.Clone();
        fx = FuelMix.Effects(tankMix, engineKind);
        SyncFuelTypeSwitch();
        return "";
    }
    public float Rpm => rpm;

    private bool IsOn => machineSwitch == null || machineSwitch.IsOn;

    // Verschleiss (siehe GeneratorWear): ein abgenutzter Generator bringt weniger Leistung.
    private GeneratorWear wear;
    private float WearFactor => wear != null ? wear.PowerFactor : 1f;

    // Maximale Leistung im aktuellen Betrieb.
    private float CurrentMaxKW =>
        (engineRunning ? ratedPowerKW
        : crankTimer > 0f ? handPowerKW
        : 0f) * WearFactor * fx.power;

    // 0 = zu langsam, 1 = bei mindestens 90 % der Nenndrehzahl.
    public float RpmFactor =>
        Mathf.Clamp01((rpm / nominalRpm - 0.5f) / 0.4f);

    public float AvailablePowerKW =>
        IsOn ? CurrentMaxKW * RpmFactor : 0f;

    public float FrequencyHz => nominalFrequencyHz * rpm / nominalRpm;

    public void SetRequestedPower(float kw)
    {
        requestedPowerKW = Mathf.Max(0f, kw);
    }

    private void Awake()
    {
        fuel = Mathf.Clamp(startingFuel, 0f, tankCapacityLiters);
        wear = GeneratorWear.Ensure(gameObject);

        // Einfuellzone anlegen, falls keine da ist.
        if (autoFuelZone && GetComponentInChildren<FuelInlet>(true) == null)
            CreateFuelZone();

        // Umbau-Schalter anlegen, falls keiner da ist.
        if (allowEngineSwap && fuelTypeSwitch == null && GetComponentInChildren<EngineKindSwitch>(true) == null)
            EngineKindSwitch.Create(this, swapSwitchPosition);
        fx = FuelMix.Effects(tankMix, engineKind);

        // Netz-Schalter automatisch suchen, aber nie den Motor-Schalter nehmen.
        if (machineSwitch == null)
        {
            foreach (MachineSwitch sw in GetComponentsInChildren<MachineSwitch>())
            {
                if (sw != engineSwitch && sw != fuelTypeSwitch)
                {
                    machineSwitch = sw;
                    break;
                }
            }
        }
    }

    private void OnEnable()
    {
        PowerGrid.Register(this);

        // Auf Umlegen des Motor-Schalters reagieren.
        if (engineSwitch != null)
            engineSwitch.Changed += OnEngineSwitchChanged;

        if (fuelTypeSwitch != null)
        {
            fuelTypeSwitch.Changed += OnFuelTypeSwitchChanged;
            SyncFuelTypeSwitch();
        }
    }

    private void OnDisable()
    {
        PowerGrid.Unregister(this);

        if (engineSwitch != null)
            engineSwitch.Changed -= OnEngineSwitchChanged;

        if (fuelTypeSwitch != null)
            fuelTypeSwitch.Changed -= OnFuelTypeSwitchChanged;
    }

    private bool syncingFuelSwitch;
    private string swapMessage = "";
    private float swapMessageUntil;

    // Der Umschalter wurde bedient: Motorart wechseln, wenn erlaubt, sonst zuruecklegen.
    private void OnFuelTypeSwitchChanged(bool petrol)
    {
        if (syncingFuelSwitch)
            return;

        bool wantPetrol = petrol;
        bool isPetrol = engineKind == FuelEngineKind.Petrol;

        if (wantPetrol == isPetrol)
            return;

        string reason = TrySwapEngine();

        if (reason.Length > 0)
        {
            swapMessage = Loc.T(reason);
            swapMessageUntil = Time.unscaledTime + 3f;
            SyncFuelTypeSwitch();
        }
    }

    // Schalterstellung an die aktuelle Motorart angleichen (ohne erneut umzubauen).
    private void SyncFuelTypeSwitch()
    {
        if (fuelTypeSwitch == null)
            return;

        syncingFuelSwitch = true;
        fuelTypeSwitch.SetOn(engineKind == FuelEngineKind.Petrol);
        syncingFuelSwitch = false;
    }

    // Motor-Schalter wurde umgelegt: Motor starten oder stoppen.
    private void OnEngineSwitchChanged(bool on)
    {
        if (on)
        {
            // Ohne Sprit springt der Schalter gleich wieder auf AUS.
            if (fuel <= 0f)
                engineSwitch.SetOn(false);
            else
                SetEngine(true);
        }
        else
        {
            SetEngine(false);
        }
    }

    // ---------- Bedienung ----------

    public void PullStart()
    {
        if (!hasPullCord || engineRunning || fuel <= 0f)
            return;

        pullCount++;
        pullTimer = pullWindowSeconds;

        if (pullCount >= PullsToStart)
        {
            // Wachs und Wasser im Treibstoff: Mancher Startversuch verpufft, man muss etwas nachziehen.
            if (fx.startFailChance > 0f && Random.value < fx.startFailChance)
            {
                pullCount = Mathf.Max(0, PullsToStart - 2);
                Debug.Log("Generator: Startversuch verpufft (Treibstoffqualitaet).", this);
                return;
            }

            pullCount = 0;
            SetEngine(true);
        }
    }

    public void Crank()
    {
        if (engineRunning)
            return;

        crankTimer = crankSecondsPerPress;
    }

    public void StopEngine()
    {
        SetEngine(false);
    }

    // Gibt die tatsaechlich eingefuellte Menge zurueck.
    // composition = Zusammensetzung des eingefuellten Treibstoffs als Text (leer = Standard-Diesel).
    public float AddFuel(float liters, string composition = "")
    {
        float accepted = Mathf.Clamp(
            liters, 0f, tankCapacityLiters - fuel
        );

        if (accepted > 0f)
        {
            // Neuer Treibstoff mischt sich nach Menge in den Tank.
            tankMix = FuelMix.Mix(tankMix, fuel, FuelMix.Parse(composition), accepted);
            fx = FuelMix.Effects(tankMix, engineKind);
        }

        fuel += accepted;
        return accepted;
    }

    private void SetEngine(bool on)
    {
        if (engineRunning == on)
            return;

        engineRunning = on;
        pullCount = 0;

        // Motor-Schalter anpassen, falls der Motor anders gestartet/gestoppt
        // wurde (Reissleine, Kurbel, Tank leer).
        if (engineSwitch != null && engineSwitch.IsOn != on)
            engineSwitch.SetOn(on);

        if (onEngineChanged != null)
            onEngineChanged.Invoke(on);
    }

    // Direkt am Gehaeuse (wenn keine eigenen Bedienelemente da sind).
    public string GetPrompt()
    {
        if (engineRunning)
            return Loc.T("diesel.prompt.running");

        // Mit Reissleine und Sprit: erst reissen. Sonst (keine Leine oder kein Sprit): kurbeln.
        if (hasPullCord && fuel > 0f)
            return Loc.T("diesel.prompt.pull", pullCount, PullsToStart);

        // Keine Leine, aber Sprit im Tank: nur den Kurbel-Hinweis zeigen (nicht "Tank leer").
        if (fuel > 0f)
            return Loc.T("control.crank.ready");

        return Loc.T("diesel.prompt.empty");
    }

    public void Interact()
    {
        if (engineRunning)
            StopEngine();
        else if (hasPullCord && fuel > 0f)
            PullStart();
        else
            Crank();
    }

    // ---------- Simulation ----------

    private void Update()
    {
        float dt = Time.deltaTime;

        if (pullCount > 0)
        {
            pullTimer -= dt;

            if (pullTimer <= 0f)
                pullCount = 0;
        }

        if (crankTimer > 0f)
            crankTimer -= dt;

        float max = CurrentMaxKW;
        float load = IsOn ? Mathf.Min(requestedPowerKW, max) : 0f;
        float loadFraction = max > 0f ? load / max : 0f;

        if (wear != null)
            wear.Step(dt, engineRunning, loadFraction, fx.wear);

        if (engineRunning)
        {
            float rate = Mathf.Lerp(
                litersPerSecondIdle,
                litersPerSecondAtRated,
                loadFraction
            );

            fuel = Mathf.Max(0f, fuel - rate * dt);

            // Wasser im Treibstoff: der Motor stottert und kann ausgehen.
            if (fx.stallPerSecond > 0f && Random.value < fx.stallPerSecond * dt)
            {
                Debug.Log("Diesel-Generator: Motor ausgegangen (Wasser im Treibstoff).", this);
                SetEngine(false);
            }

            if (fuel <= 0f)
            {
                Debug.Log("Diesel-Generator: Tank leer, Motor aus.", this);
                SetEngine(false);
            }
        }

        // Ueberlast bremst den Laeufer, die Frequenz sinkt.
        float overload = max > 0f
            ? Mathf.Max(0f, requestedPowerKW / max - 1f)
            : 0f;

        float droop = overloadDroop * Mathf.Clamp01(overload / 0.5f);
        bool driven = engineRunning || crankTimer > 0f;
        float targetRpm = driven ? nominalRpm * (1f - droop) : 0f;

        float change;

        if (rpm < targetRpm)
            change = engineRunning ? spinUpRpmPerSecond * fx.spinUpFactor : crankSpinUpRpmPerSecond;
        else if (!driven)
            change = spinDownRpmPerSecond;
        else
            change = droopRpmPerSecond;

        rpm = Mathf.MoveTowards(rpm, targetRpm, change * dt);

        deliveredPowerKW = load * RpmFactor;

        if (rotor != null)
        {
            // Dreht um die eigene Mitte des Modells (siehe RotorSpin).
            if (spin == null)
                spin = new RotorSpin(rotor, rotorAxis);

            spin.Rotate(rpm * 6f * rotorVisualFactor * dt);
        }

        // Kurbel: dreht sich nur waehrend des Ankurbelns (crankTimer laeuft).
        if (crankHandle != null && crankTimer > 0f)
        {
            if (crankSpin == null)
                crankSpin = new RotorSpin(crankHandle, crankAxis, crankPivot);

            float degreesPerSecond = 360f * crankTurnsPerPress / Mathf.Max(0.1f, crankSecondsPerPress);
            crankSpin.Rotate(degreesPerSecond * dt);
        }
    }

    // ---------- Testhilfe ----------

    [ContextMenu("Debug: Diesel +10")]
    private void DebugAddFuel()
    {
        AddFuel(10f);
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

        // Position des Info-Textes: am Anker, sonst ueber der Maschine.
        Vector3 world = infoAnchor != null
            ? infoAnchor.position
            : transform.position + Vector3.up * debugHeight;

        if ((world - cam.transform.position).sqrMagnitude
            > debugDistance * debugDistance)
            return;

        Vector3 screen = cam.WorldToScreenPoint(world);

        if (screen.z <= 0f)
            return;

        string status = Loc.T(
            !IsOn ? "diesel.status.decoupled"
            : engineRunning ? "diesel.status.engine"
            : crankTimer > 0f ? "diesel.status.crank"
            : rpm > 1f ? "diesel.status.coast"
            : "diesel.status.stopped");

        string text = Loc.T(
            "diesel.info",
            status,
            fuel.ToString("F1"), tankCapacityLiters,
            rpm.ToString("F0"), FrequencyHz.ToString("F1"),
            deliveredPowerKW.ToString("F1"), CurrentMaxKW.ToString("F1"));

        if (Time.unscaledTime < swapMessageUntil)
            text += "\n" + swapMessage;

        text += "\n" + Loc.T("fuel.tank", Loc.T("fuel.class." + FuelMix.ClassKey(tankMix)),
            Mathf.RoundToInt(fx.power * 100f), fx.wear.ToString("F1"));

        if (wear != null)
            text += "\n" + wear.StatusText();

        GameSettings.DrawBoxAbove(screen, text);
    }

    // ---------- Speichern ----------

    public void SaveState(StateBag bag)
    {
        bag.SetFloat("fuel", fuel);
        bag.SetString("fmix", FuelMix.Pack(tankMix));
        bag.SetInt("engkind", (int)engineKind);
        bag.SetFloat("rpm", rpm);
        bag.SetBool("running", engineRunning);

        if (wear != null)
            wear.Save(bag);
    }

    public void LoadState(StateBag bag)
    {
        fuel = Mathf.Clamp(bag.GetFloat("fuel", fuel), 0f, tankCapacityLiters);
        engineKind = (FuelEngineKind)Mathf.Clamp(bag.GetInt("engkind", (int)engineKind), 0, 1);
        SyncFuelTypeSwitch();
        tankMix = FuelMix.Parse(bag.GetString("fmix", ""));
        fx = FuelMix.Effects(tankMix, engineKind);
        rpm = Mathf.Max(0f, bag.GetFloat("rpm", rpm));

        if (wear == null)
            wear = GeneratorWear.Ensure(gameObject);

        wear.Load(bag);

        // SetEngine stellt auch den Motor-Schalter passend.
        SetEngine(bag.GetBool("running", engineRunning));
    }
}