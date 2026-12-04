using UnityEngine;

// =====================================================================
//  BatteryItem: eine tragbare Batterie (loser Gegenstand).
//
//  - Man kann sie aufheben und in eine Batteriehalterung (BatteryHolder) legen oder stecken.
//  - Sie merkt sich ihre Ladung, Kapazitaet und Gesundheit. Beim Einsetzen geht die Ladung in die Halterung
//    (und wird dort von den angeschlossenen Geraeten benutzt bzw. geladen); beim Herausnehmen kommt sie wieder mit.
//  - Wird mit dem Spielstand gespeichert (das Prefab muss dafuer SavedItem haben und in der Liste
//    "Item Prefabs" am SaveSystem stehen).
//
//  EIGENES MODELL (optional):
//   - Das Skript einfach auf dein Batterie-Prefab legen. Es braucht dazu einen Rigidbody, einen Collider
//     und "CollectibleCoal" (zum Aufheben, wie bei Kohle). Fehlt etwas davon, ergaenzt das Skript es.
//   - Alternativ ein Prefab in "Visual Prefab" eintragen: Es wird als Modell unter dieses Objekt gesetzt.
//   - Ohne Modell und ohne eigene Renderer baut das Skript einen einfachen Ersatz-Quader.
//   - "Indicator": optional ein Renderer, der je nach Ladung gruen -> rot leuchtet.
// =====================================================================
[DisallowMultipleComponent]
public class BatteryItem : MonoBehaviour, ISaveable
{
    [Header("Zelle")]
    [Tooltip("Nenn-Kapazitaet in kWh.")]
    public float capacityKWh = 5f;

    [Tooltip("Ladung beim Erzeugen (0 bis 1). Danach gilt der gespeicherte Wert.")]
    [Range(0f, 1f)]
    public float startingCharge = 0.5f;

    [Tooltip("Gesundheit (1 = neu). Sinkt in der Halterung mit den Ladezyklen.")]
    [Range(0.1f, 1f)]
    public float health = 1f;

    [Header("Aussehen (optional)")]
    [Tooltip("Eigenes Modell. Leer = vorhandene Renderer bzw. ein einfacher Quader.")]
    public GameObject visualPrefab;

    [Tooltip("Groesse des Ersatz-Quaders in Metern.")]
    public Vector3 fallbackSize = new Vector3(0.2f, 0.12f, 0.1f);

    [Tooltip("Optional: Renderer, der den Ladestand als Farbe zeigt (gruen voll, rot leer).")]
    public Renderer indicator;

    [Tooltip("Helligkeit des Leuchtens der Anzeige (Emission).")]
    [Min(0f)] public float indicatorBrightness = 1f;

    [Header("Gewicht")]
    [Tooltip("Gewicht in kg (fuer den Rigidbody, falls dieses Skript ihn ergaenzt).")]
    public float massKg = 3f;

    // Aktuelle Ladung in kWh (Nennwert, nicht um die Gesundheit gekuerzt).
    public float StoredKWh { get; private set; }
    private bool initialised;
    private MaterialPropertyBlock block;
    private float shownCharge = -1f;

    public float Charge01
    {
        get { return capacityKWh * health > 0f ? Mathf.Clamp01(StoredKWh / (capacityKWh * health)) : 0f; }
    }

    private void Awake()
    {
        if (!initialised)
        {
            StoredKWh = Mathf.Clamp01(startingCharge) * capacityKWh * health;
            initialised = true;
        }

        EnsureParts();
        BuildVisual();
    }

    // Wird von der Halterung gerufen, damit eine herausgenommene Batterie ihre Werte behaelt.
    public void SetCell(float nominalCapacityKWh, float storedKWh, float newHealth)
    {
        capacityKWh = Mathf.Max(0.01f, nominalCapacityKWh);
        health = Mathf.Clamp(newHealth, 0.1f, 1f);
        StoredKWh = Mathf.Clamp(storedKWh, 0f, capacityKWh * health);
        initialised = true;
        shownCharge = -1f;
    }

    // Rigidbody, Collider und Aufheben-Skript ergaenzen, falls im Prefab vergessen.
    private void EnsureParts()
    {
        if (GetComponent<CollectibleCoal>() == null)
            gameObject.AddComponent<CollectibleCoal>();

        if (GetComponent<Rigidbody>() == null)
        {
            Rigidbody rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(0.1f, massKg);
        }

        // Ein Tag, damit Lager und Einwuerfe wissen, dass das KEINE Kohle ist.
        ItemTag tag = GetComponent<ItemTag>();

        if (tag == null)
            tag = gameObject.AddComponent<ItemTag>();

        tag.kind = ItemKind.Battery;
    }

    private void BuildVisual()
    {
        // Schutz gegen Endlosschleife: Enthaelt das Modell selbst wieder eine BatteryItem (z. B. das Batterie-Prefab
        // wurde als "Visual Prefab" eingetragen), wuerde jede Kopie die naechste erzeugen und Unity abstuerzen.
        if (visualPrefab != null && visualPrefab.GetComponentInChildren<BatteryItem>(true) != null)
        {
            Debug.LogError("BatteryItem: 'Visual Prefab' darf selbst keine BatteryItem enthalten (Endlosschleife). Es wird ignoriert.", this);
            visualPrefab = null;
        }

        if (visualPrefab != null)
        {
            GameObject v = Instantiate(visualPrefab, transform);
            v.transform.localPosition = Vector3.zero;
            v.transform.localRotation = Quaternion.identity;
        }

        bool hasRenderer = GetComponentInChildren<Renderer>(true) != null;

        if (!hasRenderer)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = "BatterieFallback";
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(transform, false);
            g.transform.localScale = fallbackSize;
            Renderer r = g.GetComponent<Renderer>();
            r.sharedMaterial = TrackManager.MakeMaterial(new Color(0.15f, 0.17f, 0.2f), 0.2f);
            r.material.EnableKeyword("_EMISSION");
            indicator = indicator != null ? indicator : r;
        }

        // Ohne Collider laesst sich nichts aufheben: groben Quader ergaenzen.
        if (GetComponentInChildren<Collider>() == null)
        {
            BoxCollider bc = gameObject.AddComponent<BoxCollider>();
            bc.size = fallbackSize;
        }
    }

    private void Update()
    {
        TryInsertHeld();

        if (indicator == null)
            return;

        float c = Charge01;

        if (Mathf.Abs(c - shownCharge) < 0.01f)
            return;

        shownCharge = c;

        if (block == null)
            block = new MaterialPropertyBlock();

        Color col = Color.Lerp(new Color(0.9f, 0.1f, 0.05f), new Color(0.1f, 0.9f, 0.2f), c);

        indicator.GetPropertyBlock(block);
        block.SetColor("_Color", col);
        block.SetColor("_EmissionColor", col * indicatorBrightness);
        indicator.SetPropertyBlock(block);
    }

    // In der Hand + Linksklick auf eine anvisierte Halterung = hineinsetzen (ohne Werfen).
    private void TryInsertHeld()
    {
        CollectibleCoal c = GetComponent<CollectibleCoal>();

        if (c == null || CoalPickup.LocalHeldItem != c)
            return;

        if (BuildingSystem.IsBuildingActive || Cursor.lockState != CursorLockMode.Locked)
            return;

        if (!GameInput.Pressed(GameAction.Primary))
            return;

        BatteryHolder holder = BatteryHolder.AimedHolder();

        if (holder != null)
            holder.InsertHeld(this);
        else if (debugInsert)
            Debug.Log("BatteryItem Linksklick: keine Halterung gefunden. " + BatteryHolder.DescribeAim(), this);
    }

    [Tooltip("An: Schreibt beim Linksklick in die Konsole, warum keine Halterung gefunden wurde.")]
    public bool debugInsert = true;

    public void SaveState(StateBag bag)
    {
        bag.SetFloat("cap", capacityKWh);
        bag.SetFloat("stored", StoredKWh);
        bag.SetFloat("health", health);
    }

    public void LoadState(StateBag bag)
    {
        SetCell(bag.GetFloat("cap", capacityKWh), bag.GetFloat("stored", StoredKWh), bag.GetFloat("health", health));
    }
}