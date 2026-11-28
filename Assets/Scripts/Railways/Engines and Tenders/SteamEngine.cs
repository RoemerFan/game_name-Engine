using UnityEngine;

// =====================================================================
//  SteamEngine: Dampfantrieb. Braucht einen Boiler (Kessel) am selben Objekt
//  oder darunter. Der Kessel wird wie ueberall im Spiel mit Kohle gefeuert; die Lok
//  verbraucht Dampf aus dem Kessel.
//
//  Einstellungen am BOILER (nicht hier): wie lange ein Stueck Kohle brennt
//  ("Burn Seconds Per Coal"), wie viel Wasser pro Sekunde verdampft
//  ("Evaporation Per Second"), Kohle- und Wasserfassungsvermoegen, Dampfspeicher.
//  Einstellungen HIER: wie viel Dampf die Lok bei vollem Regler verbraucht.
// =====================================================================
public class SteamEngine : TrainEngine
{
    [Tooltip("Der Kessel (wird automatisch gefunden).")]
    public Boiler boiler;

    [Tooltip("Dampfverbrauch pro Sekunde bei vollem Regler. Zum Vergleich: Der Kessel fasst standardmaessig " +
             "100 Einheiten und erzeugt bei Feuer 2 pro Sekunde.")]
    public float steamPerSecondFull = 2.5f;

    [Tooltip("Ab diesem Druck (0-1) hat die Lok volle Leistung, darunter wird sie schwaecher.")]
    [Range(0.05f, 1f)] public float fullPowerPressure = 0.4f;

    public override FuelType Fuel { get { return FuelType.Coal; } }

    // Dampf: kraeftiges Anfahrmoment, wird bei hoher Geschwindigkeit schwaecher.
    protected override float StandstillAccel { get { return 1.25f; } }
    protected override float TopSpeedAccel { get { return 0.85f; } }

    [Header("Verschleiss")]
    [Tooltip("Wie stark Russ im Kessel den Verschleiss erhoeht: 1,5 = bei vollem Russ-Speicher 2,5-faches Tempo. " +
             "Russ regelmaessig entleeren (Pumpe oder Stuecke herausholen) schont den Antrieb.")]
    [Min(0f)] public float sootWearPenalty = 1.5f;

    public override float WearRate
    {
        get { return boiler != null ? 1f + sootWearPenalty * boiler.Soot01 : 1f; }
    }

    // Dampf braucht am meisten Pflege (Kessel, Ruﬂ): verschleisst am schnellsten.
    public override void ConfigureWear(EngineWear w)
    {
        w.wearPerMinuteAtFull = 0.008f;
        w.idleWearFactor = 0.3f;
        w.minPowerFactor = 0.5f;
    }

    void Awake()
    {
        if (boiler == null)
            boiler = GetComponent<Boiler>();

        if (boiler == null)
            boiler = GetComponentInChildren<Boiler>();

        if (boiler == null)
            boiler = GetComponentInParent<Boiler>();
    }

    public override float UseFuel(float throttle, float dt, TrainTender tender)
    {
        if (boiler == null)
            return 0f;

        float demand = throttle * steamPerSecondFull * dt;

        if (demand <= 0f)
            return 0f;

        float pressureFactor = Mathf.Clamp01(boiler.Pressure01 / fullPowerPressure);
        float got = boiler.ConsumeSteam(demand);

        return (got / demand) * pressureFactor;
    }

    public override string StatusText()
    {
        if (boiler == null)
            return "";

        return Loc.T("train.hud2",
            Mathf.RoundToInt(boiler.Pressure01 * 100f),
            Mathf.RoundToInt(boiler.WaterLevel01 * 100f),
            boiler.CoalTotal);
    }
}