using UnityEngine;

// =====================================================================
//  EngineWear: Abnutzung eines Lok-Antriebs (Dampf, Diesel, Elektro).
//
//  Wird vom Antrieb (TrainEngine) selbst ergaenzt, du musst nichts ins Prefab legen. Die Standardwerte
//  haengen vom Antriebstyp ab (siehe TrainEngine.ConfigureWear): Dampf nutzt sich am schnellsten ab,
//  Elektro am langsamsten. Willst du eigene Werte, lege das Skript von Hand auf das Antriebs-Prefab.
//
//  - Verschleiss: Je laenger der Antrieb unter Last laeuft, desto weniger Gesundheit hat er.
//  - Folgen: Unter "Weak Below" laesst die Leistung nach, unter "Broken Below" bleibt die Lok liegen.
//  - Wartung: Ein Wartungsset (RepairKit) in die Lok werfen stellt Gesundheit wieder her.
//    Die Wartungszone wird automatisch um die ganze Lok gelegt (oder eigene "Service Zone" eintragen).
//  - Preise: "Build Cost" und "Service Cost" sind Platzhalter fuer die spaetere Wirtschaft (noch ohne Wirkung).
// =====================================================================
public class EngineWear : MonoBehaviour
{
    [Header("Verschleiss")]
    [Range(0f, 1f)] public float health = 1f;

    [Tooltip("Gesundheitsverlust pro Betriebsminute bei vollem Regler.")]
    [Min(0f)] public float wearPerMinuteAtFull = 0.005f;

    [Tooltip("Anteil des Verschleisses bei kaum geoeffnetem Regler.")]
    [Range(0f, 1f)] public float idleWearFactor = 0.25f;

    [Header("Folgen")]
    [Range(0f, 1f)] public float weakBelow = 0.5f;
    [Range(0f, 1f)] public float minPowerFactor = 0.55f;
    [Range(0f, 0.5f)] public float brokenBelow = 0.05f;

    [Header("Wartung")]
    [Tooltip("Optional: eigener Trigger-Collider fuers Wartungsset. Leer = automatisch um die ganze Lok.")]
    public Collider serviceZone;
    [Min(0f)] public float zonePadding = 0.3f;

    [Header("Preise (fuer die spaetere Wirtschaft)")]
    [Min(0f)] public float buildCost = 0f;
    [Min(0f)] public float serviceCost = 0f;

    public float Health { get { return health; } }
    public bool IsBroken { get { return health <= brokenBelow; } }

    public float PowerFactor
    {
        get
        {
            if (IsBroken)
                return 0f;

            if (health >= weakBelow)
                return 1f;

            return Mathf.Lerp(minPowerFactor, 1f, Mathf.InverseLerp(brokenBelow, weakBelow, health));
        }
    }

    public static EngineWear Ensure(TrainEngine engine)
    {
        EngineWear w = engine.GetComponent<EngineWear>();

        if (w == null)
        {
            w = engine.gameObject.AddComponent<EngineWear>();
            engine.ConfigureWear(w);
        }

        return w;
    }

    private void Start()
    {
        BuildServiceZone();
    }

    // Jeden Schritt von der Lok aufgerufen. throttle: 0..1.
    // wearRate: Faktor auf den Verschleiss (1 = normal), z. B. mehr bei verrusstem Kessel.
    public void Step(float dt, float throttle, float wearRate = 1f)
    {
        if (throttle <= 0.01f || health <= 0f)
            return;

        float wear = wearPerMinuteAtFull / 60f * Mathf.Lerp(idleWearFactor, 1f, Mathf.Clamp01(throttle)) * Mathf.Max(0f, wearRate);
        health = Mathf.Max(0f, health - wear * dt);
    }

    public void Service(float amount)
    {
        float before = health;
        health = Mathf.Clamp01(health + Mathf.Max(0f, amount));

        if (health > before)
            ElectricFx.Crackle(transform.position + Vector3.up * 0.5f, 0.3f);
    }

    public string StatusText()
    {
        if (IsBroken)
            return Loc.T("wear.broken");

        string text = Loc.T("wear.info", Mathf.RoundToInt(health * 100f).ToString());

        if (health < weakBelow)
            text += "  " + Loc.T("wear.weak");

        return text;
    }

    private void BuildServiceZone()
    {
        if (serviceZone != null)
        {
            Attach(serviceZone.gameObject);
            return;
        }

        // Um die ganze Lok (nicht nur den Antrieb), damit man das Set irgendwo auf die Lok werfen kann.
        Transform root = GetComponentInParent<Locomotive>() != null
            ? GetComponentInParent<Locomotive>().transform
            : transform;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>();

        if (renderers.Length == 0)
            return;

        Bounds b = renderers[0].bounds;

        for (int i = 1; i < renderers.Length; i++)
            b.Encapsulate(renderers[i].bounds);

        GameObject zone = new GameObject("Wartungszone");
        zone.transform.SetParent(root, false);
        zone.transform.position = b.center;
        zone.transform.rotation = Quaternion.identity;

        Vector3 ls = zone.transform.lossyScale;
        Vector3 size = b.size + Vector3.one * (zonePadding * 2f);

        BoxCollider box = zone.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(
            size.x / Mathf.Max(0.0001f, Mathf.Abs(ls.x)),
            size.y / Mathf.Max(0.0001f, Mathf.Abs(ls.y)),
            size.z / Mathf.Max(0.0001f, Mathf.Abs(ls.z)));

        Attach(zone);
    }

    private void Attach(GameObject zone)
    {
        EngineServiceZone z = zone.GetComponent<EngineServiceZone>();

        if (z == null)
            z = zone.AddComponent<EngineServiceZone>();

        z.wear = this;
    }
}

// Trigger um die Lok: nimmt ein hineingeworfenes Wartungsset an.
public class EngineServiceZone : MonoBehaviour
{
    [HideInInspector] public EngineWear wear;

    private void OnTriggerEnter(Collider other)
    {
        if (wear == null)
            return;

        RepairKit kit = other.GetComponentInParent<RepairKit>();

        if (kit == null || !NetItems.CanAct(kit.gameObject))
            return;

        if (wear.health >= 0.999f)
            return;

        wear.Service(kit.RepairAmount);
        NetItems.Consume(kit.gameObject);
    }
}