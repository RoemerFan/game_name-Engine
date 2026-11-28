using UnityEngine;

// =====================================================================
//  ShaftElectricMotor: ein ELEKTROMOTOR, der eine WELLE antreibt (Gegenstueck zum ShaftGenerator).
//  Er ersetzt die Dampfmaschine: Strom rein, Drehmoment auf der Welle raus.
//
//  Ports im Prefab:
//   - Welle (Wellen-Port)
//   - Strom (Power-Port zum Stromnetz)
//
//  So arbeitet er:
//   - Er zieht Strom aus dem Stromnetz (PowerGrid) und gibt ein Drehmoment an die Welle ab. Wie ein echter
//     Drehstrommotor dreht er fast mit Nenndrehzahl; unter Last sinkt die Drehzahl nur ein wenig ("Schlupf").
//   - Beim Anlauf und bei Ueberlast schafft er bis zu "Max Torque Factor" mal das Nenndrehmoment. Mehr geht nicht:
//     Wird die Last zu gross, bleibt die Drehzahl stehen oder faellt weit ab (Welle wird langsam).
//   - Der Strombedarf folgt der abgegebenen mechanischen Leistung (geteilt durch den Wirkungsgrad) plus einer kleinen
//     Leerlaufleistung. Reicht der Strom nicht (Netz ueberlastet), sinkt das Drehmoment mit.
//   - Optional: ein MachineSwitch (Aus = Motor aus, dreht frei mit).
//
//  Gedacht fuer das Walzwerk (RollingMill) und alle anderen Wellen-Maschinen, wenn keine Dampfmaschine da ist.
// =====================================================================
public class ShaftElectricMotor : MonoBehaviour, IPowerConsumer, IShaftDevice, ISaveable
{
    [Header("Leistung")]
    [Tooltip("Mechanische Nennleistung an der Welle (kW).")]
    [SerializeField] private float ratedPowerKW = 30f;

    [Tooltip("Nenndrehzahl (U/min). Sollte zu den angeschlossenen Maschinen passen (z. B. 'Rated Rpm' des Walzwerks).")]
    [SerializeField] private float nominalRpm = 1500f;

    [Tooltip("Leerlaufdrehzahl als Vielfaches der Nenndrehzahl. Kleiner = steifer Motor (Drehzahl haelt besser unter Last).")]
    [Range(1.01f, 1.3f)]
    [SerializeField] private float noLoadFactor = 1.04f;

    [Tooltip("Hoechstes Drehmoment als Vielfaches des Nenndrehmoments (gilt z. B. beim Anlauf).")]
    [Range(1f, 4f)]
    [SerializeField] private float maxTorqueFactor = 2.2f;

    [Tooltip("Wirkungsgrad (Anteil des Stroms, der als Wellenleistung ankommt).")]
    [Range(0.5f, 1f)]
    [SerializeField] private float efficiency = 0.92f;

    [Header("Strom")]
    [Tooltip("Strombedarf im Leerlauf (kW).")]
    [SerializeField] private float idlePowerKW = 0.4f;

    [Tooltip("Hoeher = wichtiger. Unwichtige Verbraucher fallen bei Strommangel zuerst aus.")]
    [SerializeField] private int importance = 20;

    [Header("Mechanik")]
    [Tooltip("Traegheit des Laeufers in kg*m^2.")]
    [SerializeField] private float inertia = 12f;

    [Tooltip("Reibung im Leerlauf in Nm (bei Nenndrehzahl).")]
    [SerializeField] private float frictionNm = 3f;

    [Header("Anzeige")]
    [SerializeField] private Transform rotor;
    [SerializeField] private Vector3 rotorAxis = Vector3.forward;
    [SerializeField] private float rotorVisualFactor = 0.05f;

    [Header("Schalter (optional)")]
    [SerializeField] private MachineSwitch machineSwitch;

    [Header("Debug-Anzeige")]
    [SerializeField] private bool showDebugInfo = true;
    [SerializeField] private float debugDistance = 8f;
    [SerializeField] private Transform infoAnchor;
    [SerializeField] private float debugHeight = 2f;

    private float rpm;
    private float supply = 1f;
    private float torqueNow;
    private float demandKW;
    private RotorSpin spin;

    private bool IsOn { get { return machineSwitch == null || machineSwitch.IsOn; } }

    // Verschleiss (siehe GeneratorWear): ein abgenutzter Motor bringt weniger Moment.
    private GeneratorWear wear;
    private float WearFactor { get { return wear != null ? wear.PowerFactor : 1f; } }

    public float Rpm { get { return rpm; } }
    public float TorqueNm { get { return torqueNow; } }

    private float RatedTorque
    {
        get { return ratedPowerKW * 1000f / (Mathf.Max(1f, nominalRpm) * Mathf.PI / 30f); }
    }

    // ---------- IPowerConsumer ----------

    public float DemandKW { get { return IsOn ? demandKW : 0f; } }
    public float RatedPowerKW { get { return ratedPowerKW / Mathf.Max(0.1f, efficiency) + idlePowerKW; } }
    public int Importance { get { return importance; } }

    public void SetSupply(float fraction)
    {
        supply = Mathf.Clamp01(fraction);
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
        float friction = frictionNm * Mathf.Clamp01(r / Mathf.Max(1f, nominalRpm));

        if (!IsOn || supply <= 0f)
            return -friction;

        // Drehstrom-Kennlinie: Moment waechst linear mit dem Schlupf (Drehzahl unter der Leerlaufdrehzahl).
        float noLoad = nominalRpm * noLoadFactor;
        float slope = RatedTorque / Mathf.Max(1f, nominalRpm * (noLoadFactor - 1f));
        float torque = Mathf.Clamp(slope * (noLoad - r), 0f, RatedTorque * maxTorqueFactor);

        return torque * supply * WearFactor - friction;
    }

    public void ShaftTick(float r, float dt)
    {
        rpm = r;

        // Abgegebene Leistung und daraus der Strombedarf.
        torqueNow = Mathf.Max(0f, ShaftTorque(rpm));
        float mechKW = torqueNow * rpm * Mathf.PI / 30f / 1000f;
        demandKW = idlePowerKW + mechKW / Mathf.Max(0.1f, efficiency);

        if (wear != null)
            wear.Step(dt, rpm > 1f && IsOn, ratedPowerKW > 0f ? mechKW / ratedPowerKW : 0f);

        if (rotor != null)
        {
            if (spin == null)
                spin = new RotorSpin(rotor, rotorAxis);

            spin.Rotate(rpm * 6f * rotorVisualFactor * dt);
        }
    }

    // ---------- Unity ----------

    private void Awake()
    {
        bool hadWear = GetComponent<GeneratorWear>() != null;
        wear = GeneratorWear.Ensure(gameObject);

        // Elektromotoren verschleissen kaum.
        if (!hadWear)
        {
            wear.wearPerMinuteAtRated = 0.002f;
            wear.minPowerFactor = 0.7f;
        }

        if (machineSwitch == null)
            machineSwitch = GetComponentInChildren<MachineSwitch>();
    }

    private void OnEnable()
    {
        PowerGrid.Register(this);
        ShaftGrid.Register(this);
    }

    private void OnDisable()
    {
        PowerGrid.Unregister(this);
        ShaftGrid.Unregister(this);
    }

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

        string status = Loc.T(!IsOn ? "shaftmotor.status.off" : supply < 0.05f ? "shaftmotor.status.nopower" : "shaftmotor.status.running");

        string text = Loc.T("shaftmotor.info", status, rpm.ToString("F0"), demandKW.ToString("F1"),
            torqueNow.ToString("F0"), (RatedTorque * maxTorqueFactor).ToString("F0"));

        if (wear != null)
            text += "\n" + wear.StatusText();

        GameSettings.DrawBoxAbove(screen, text);
    }

    // ---------- Speichern ----------

    public void SaveState(StateBag bag)
    {
        bag.SetFloat("rpm", rpm);

        if (wear != null)
            wear.Save(bag);
    }

    public void LoadState(StateBag bag)
    {
        rpm = Mathf.Max(0f, bag.GetFloat("rpm", rpm));

        if (wear == null)
            wear = GeneratorWear.Ensure(gameObject);

        wear.Load(bag);
    }
}