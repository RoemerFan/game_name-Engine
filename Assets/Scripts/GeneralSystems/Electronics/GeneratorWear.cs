using UnityEngine;

// =====================================================================
//  GeneratorWear: Abnutzung eines Generators (Diesel, Dampf, Welle).
//
//  Wird von den Generator-Skripten selbst ergaenzt (GeneratorWear.Ensure). Du musst nichts ins Prefab legen;
//  willst du die Werte pro Prefab aendern, kannst du das Skript aber auch von Hand auf die Wurzel legen.
//
//  - Verschleiss: Jede Betriebsminute kostet Gesundheit, im Leerlauf weniger als unter Last.
//  - Kurzschluss: Solange der Generator in einem Kurzschluss haengt (siehe PowerGrid), kostet das deutlich mehr
//    Gesundheit, die Leistung bricht ein, und es sprueht Funken.
//  - Folgen: Unter "Weak Below" laesst die Leistung nach (bis "Min Power Factor"). Unter "Broken Below" liefert
//    der Generator gar nichts mehr, bis er gewartet ist.
//  - Wartung: Ein Wartungsset (Skript RepairKit) in den Generator werfen stellt Gesundheit wieder her.
//    Alternativ: Generator abreissen und neu bauen = Austausch.
//  - Die Wartungszone (Trigger) wird automatisch um das Modell gelegt. Eigene Zone: "Service Zone" eintragen.
// =====================================================================
public class GeneratorWear : MonoBehaviour
{
    [Header("Verschleiss")]
    [Tooltip("Gesundheit (1 = neu).")]
    [Range(0f, 1f)] public float health = 1f;

    [Tooltip("Gesundheitsverlust pro Betriebsminute bei Nennlast (0.004 = rund 4 Stunden Volllast bis zum Ausfall).")]
    [Min(0f)] public float wearPerMinuteAtRated = 0.004f;

    [Tooltip("Anteil des Verschleisses im Leerlauf (0 bis 1).")]
    [Range(0f, 1f)] public float idleWearFactor = 0.25f;

    [Tooltip("Gesundheitsverlust pro Sekunde, solange der Generator im Kurzschluss haengt.")]
    [Min(0f)] public float shortWearPerSecond = 0.06f;

    [Header("Folgen")]
    [Tooltip("Unter diesem Wert laesst die Leistung nach.")]
    [Range(0f, 1f)] public float weakBelow = 0.5f;

    [Tooltip("Leistungsfaktor kurz vor dem Ausfall (0 bis 1).")]
    [Range(0f, 1f)] public float minPowerFactor = 0.5f;

    [Tooltip("Unter diesem Wert ist der Generator defekt (keine Leistung) und muss gewartet werden.")]
    [Range(0f, 0.5f)] public float brokenBelow = 0.05f;

    [Tooltip("Leistungsfaktor waehrend eines Kurzschlusses (die Spannung bricht ein).")]
    [Range(0f, 1f)] public float shortPowerFactor = 0.4f;

    [Header("Wartung")]
    [Tooltip("Optional: eigener Trigger-Collider, in den man ein Wartungsset wirft. Leer = automatisch ums Modell.")]
    public Collider serviceZone;

    [Tooltip("Wie weit die automatische Zone ueber das Modell hinausragt (Meter).")]
    [Min(0f)] public float zonePadding = 0.25f;

    [Header("Effekte")]
    public bool effects = true;

    private float shortUntil;
    private float nextFx;

    public float Health { get { return health; } }
    public bool IsBroken { get { return health <= brokenBelow; } }
    public bool IsShorted { get { return Time.time < shortUntil; } }

    // Faktor auf die Nennleistung (1 = voll).
    public float PowerFactor
    {
        get
        {
            if (IsBroken)
                return 0f;

            if (IsShorted)
                return shortPowerFactor;

            if (health >= weakBelow)
                return 1f;

            float t = Mathf.InverseLerp(brokenBelow, weakBelow, health);
            return Mathf.Lerp(minPowerFactor, 1f, t);
        }
    }

    // Holt das Verschleiss-Skript vom Objekt oder legt es an.
    public static GeneratorWear Ensure(GameObject go)
    {
        GeneratorWear w = go.GetComponent<GeneratorWear>();

        if (w == null)
            w = go.AddComponent<GeneratorWear>();

        return w;
    }

    private void Start()
    {
        BuildServiceZone();
    }

    // Vom Generator jedes Bild aufgerufen. loadFraction: 0 = Leerlauf, 1 = Nennlast.
    // wearRate: Faktor auf den Verschleiss (1 = normal), z. B. mehr bei verrusstem Kessel.
    public void Step(float dt, bool running, float loadFraction, float wearRate = 1f)
    {
        if (!running || health <= 0f)
            return;

        float wear = wearPerMinuteAtRated / 60f * Mathf.Lerp(idleWearFactor, 1f, Mathf.Clamp01(loadFraction)) * Mathf.Max(0f, wearRate);
        health = Mathf.Max(0f, health - wear * dt);
    }

    // Vom PowerGrid jedes Bild aufgerufen, solange der Generator im Kurzschluss haengt.
    public void ReportShort()
    {
        shortUntil = Time.time + 0.3f;
        health = Mathf.Max(0f, health - shortWearPerSecond * Time.deltaTime);

        if (effects && Time.time >= nextFx)
        {
            nextFx = Time.time + Random.Range(0.12f, 0.3f);
            Vector3 p = transform.position + Vector3.up * 0.4f + Random.insideUnitSphere * 0.3f;
            ElectricFx.Sparks(p, 8, 3f);
            ElectricFx.Crackle(p, 0.5f);
        }
    }

    // Wartung: stellt Gesundheit wieder her.
    public void Service(float amount)
    {
        float before = health;
        health = Mathf.Clamp01(health + Mathf.Max(0f, amount));

        if (effects && health > before)
            ElectricFx.Crackle(transform.position + Vector3.up * 0.4f, 0.3f);
    }

    // Kurzer Text fuer die Info-Anzeige des Generators.
    public string StatusText()
    {
        if (IsBroken)
            return Loc.T("wear.broken");

        string text = Loc.T("wear.info", Mathf.RoundToInt(health * 100f).ToString());

        if (IsShorted)
            text += "  " + Loc.T("wear.short");
        else if (health < weakBelow)
            text += "  " + Loc.T("wear.weak");

        return text;
    }

    public void Save(StateBag bag)
    {
        bag.SetFloat("wear", health);
    }

    public void Load(StateBag bag)
    {
        health = Mathf.Clamp01(bag.GetFloat("wear", health));
    }

    // Legt (falls keine eigene Zone eingetragen ist) einen Trigger um das ganze Modell.
    private void BuildServiceZone()
    {
        if (serviceZone != null)
        {
            AttachZone(serviceZone.gameObject);
            return;
        }

        Renderer[] renderers = GetComponentsInChildren<Renderer>();

        if (renderers.Length == 0)
            return;

        Bounds b = renderers[0].bounds;

        for (int i = 1; i < renderers.Length; i++)
            b.Encapsulate(renderers[i].bounds);

        GameObject zone = new GameObject("Wartungszone");
        zone.transform.SetParent(transform, false);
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

        AttachZone(zone);
    }

    private void AttachZone(GameObject zone)
    {
        GeneratorServiceZone z = zone.GetComponent<GeneratorServiceZone>();

        if (z == null)
            z = zone.AddComponent<GeneratorServiceZone>();

        z.wear = this;
    }
}

// Haengt am Trigger um den Generator: nimmt ein hineingeworfenes Wartungsset an.
public class GeneratorServiceZone : MonoBehaviour
{
    [HideInInspector] public GeneratorWear wear;

    private void OnTriggerEnter(Collider other)
    {
        if (wear == null)
            return;

        RepairKit kit = other.GetComponentInParent<RepairKit>();

        if (kit == null)
            return;

        // Im Mehrspieler fuehrt nur der Besitzer des Gegenstands die Wartung aus.
        if (!NetItems.CanAct(kit.gameObject))
            return;

        // Ein volles Generator-Skript braucht keine Wartung.
        if (wear.health >= 0.999f)
            return;

        wear.Service(kit.RepairAmount);
        NetItems.Consume(kit.gameObject);
    }
}