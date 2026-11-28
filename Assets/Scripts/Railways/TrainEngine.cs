using UnityEngine;

// Welche Energie ein Antrieb braucht (und was ein Tender speichert).
public enum FuelType
{
    Coal,      // Kohle (Dampfkessel, Tender = Kohlelager)
    Diesel,    // Diesel (Tender = Dieseltank)
    Electric   // Strom (Tender = Batterie)
}

// =====================================================================
//  TrainEngine: Grundlage aller austauschbaren Antriebe einer Lok.
//
//  Ein Antrieb liegt als eigenes Prefab im Lok-Typ (TrackManager > Locomotives > Engine Prefab)
//  und wird an den "Engine Socket" der Lok gesetzt. Es gibt drei fertige Antriebe:
//    SteamEngine    - Dampfkessel, wird mit Kohle gefeuert
//    DieselEngine   - Dieselmotor, zieht Diesel aus dem Tender
//    ElectricEngine - Elektromotor, zieht Strom aus der Tender-Batterie
//
//  Eigene Antriebe: von dieser Klasse ableiten.
// =====================================================================
public abstract class TrainEngine : MonoBehaviour, ISaveable
{
    // Welchen Brennstoff der Antrieb braucht.
    public abstract FuelType Fuel { get; }

    // Wird jeden Physik-Schritt von der Lok aufgerufen. Verbraucht Brennstoff fuer diesen Schritt
    // und gibt die verfuegbare Leistung (0 = keine, 1 = voll) zurueck.
    public abstract float UseFuel(float throttle, float dt, TrainTender tender);

    // Kurzer Text fuer die Anzeige im Fuehrerstand (Zustand des Antriebs).
    public abstract string StatusText();

    // ---------- Fahrverhalten (jeder Antrieb hat seine Eigenheiten) ----------

    [Header("Fahrverhalten")]
    [Tooltip("Faktor auf die Beschleunigung der Lok (1 = wie im Lok-Typ eingestellt). Zusaetzlich zur Eigenart des Antriebs.")]
    public float accelMultiplier = 1f;

    [Tooltip("Faktor auf die Hoechstgeschwindigkeit der Lok (1 = wie im Lok-Typ eingestellt).")]
    public float topSpeedMultiplier = 1f;

    // Beschleunigung aus dem Stand und bei Hoechstgeschwindigkeit (relativ, 1 = normal). Dazwischen wird gemischt.
    protected virtual float StandstillAccel { get { return 1f; } }
    protected virtual float TopSpeedAccel { get { return 1f; } }

    // Antriebstypische Hoechstgeschwindigkeit (relativ).
    protected virtual float TypeTopSpeed { get { return 1f; } }

    // speed01: aktuelle Geschwindigkeit im Verhaeltnis zur Hoechstgeschwindigkeit (0..1).
    public float AccelFactor(float speed01)
    {
        return Mathf.Lerp(StandstillAccel, TopSpeedAccel, Mathf.Clamp01(speed01)) * accelMultiplier;
    }

    public float TopSpeedFactor { get { return TypeTopSpeed * topSpeedMultiplier; } }

    // ---------- Verschleiss (siehe EngineWear) ----------

    private EngineWear wear;

    public EngineWear Wear
    {
        get
        {
            if (wear == null)
                wear = EngineWear.Ensure(this);

            return wear;
        }
    }

    // Standardwerte des Verschleisses je Antriebstyp (nur wenn EngineWear automatisch angelegt wurde).
    public virtual void ConfigureWear(EngineWear w) { }

    // Faktor auf das Verschleisstempo (1 = normal). Dampf: mehr bei verrusstem Kessel.
    public virtual float WearRate { get { return 1f; } }

    // Faktor auf die Leistung durch Verschleiss (1 = voll, 0 = defekt).
    public float WearPowerFactor { get { return Wear.PowerFactor; } }

    public virtual void SaveState(StateBag bag) { }
    public virtual void LoadState(StateBag bag) { }
}