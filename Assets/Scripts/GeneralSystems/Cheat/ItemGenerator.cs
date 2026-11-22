using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  ItemGenerator: ein Test-Spender, der alle paar Sekunden ein Stueck (Kohle, Erz, Barren ...) fallen laesst.
//  Praktisch zum Testen von Kessel, Hochofen, Gieﬂerei, Walzwerk usw., ohne erst graben zu muessen.
//
//  SO BENUTZT DU ES:
//    1) Leeres Objekt in die Szene (oder an ein Bauteil), in der Luft ueber der Stelle, wo es hinfallen soll
//       (z. B. ueber dem Einwurf des Hochofens oder neben dem Tender).
//    2) Skript "ItemGenerator" anhaengen.
//    3) Fertig. Ohne weitere Einstellung faellt alle 3 Sekunden ein Stueck Kohle (Platzhalter-Wuerfel).
//
//  EIGENE STUECKE: Bei "Item Prefab" das Prefab einsetzen (z. B. dein CoalChunk). Fuer Mehrspieler und Speichern
//  muss das Prefab in der Liste "Item Prefabs" am SaveSystem stehen. Ohne Prefab baut das Skript einen einfachen
//  Wuerfel (Fallback), der aufhebbar ist und in Einwuerfe passt, aber nicht gespeichert wird.
//
//  Im Mehrspieler laeuft der Spender nur beim Host (die Stuecke bekommen alle Mitspieler vom Host).
// =====================================================================
public class ItemGenerator : MonoBehaviour
{
    [Header("Was faellt")]
    [Tooltip("Art des Stuecks: Coal = Kohle, Ore = Erz, Ingot = Barren ...")]
    [SerializeField] private ItemKind kind = ItemKind.Coal;

    [Tooltip("Nur bei Erz/Barren: Metall-ID aus der MetalRegistry, z. B. Iron. Leer = Eisen. " +
             "Optional mit Zusammensetzung: Iron#Fe:96,C:3.")]
    [SerializeField] private string metal = "";

    [Tooltip("Gewicht in kg (nur Barren, Blech, Stab). 0 = unbekannt.")]
    [SerializeField] private float massKg = 0f;

    [Tooltip("Eigenes Prefab. Leer = einfacher Platzhalter-Wuerfel.")]
    [SerializeField] private GameObject itemPrefab;

    [Header("Wann und wo")]
    [Tooltip("Sekunden zwischen zwei Stuecken.")]
    [SerializeField] private float intervalSeconds = 3f;

    [Tooltip("Zufaellige Abweichung des Takts in Sekunden (0 = gleichmaessig).")]
    [SerializeField] private float intervalJitter = 0f;

    [Tooltip("Hoechstens so viele Stuecke dieses Spenders gleichzeitig in der Welt. Verbrauchte Stuecke zaehlen nicht " +
             "mehr. 0 = unbegrenzt. So fuellt sich der Boden nicht, wenn nichts weggenommen wird.")]
    [SerializeField] private int maxAlive = 10;

    [Tooltip("Der Punkt, an dem die Stuecke erscheinen. Leer = dieses Objekt.")]
    [SerializeField] private Transform spawnPoint;

    [Tooltip("Streuung um den Punkt in Metern (seitlich).")]
    [SerializeField] private float spread = 0.1f;

    [Tooltip("Anfangsgeschwindigkeit (lokal, Meter pro Sekunde). 0 = einfach fallen lassen.")]
    [SerializeField] private Vector3 launchVelocity = Vector3.zero;

    [Tooltip("Haken weg = Spender pausiert.")]
    [SerializeField] private bool running = true;

    [Header("Platzhalter (nur ohne Prefab)")]
    [SerializeField] private Vector3 fallbackSize = new Vector3(0.25f, 0.2f, 0.25f);

    private float timer;
    private GameObject fallbackTemplate;
    private readonly List<GameObject> alive = new List<GameObject>();

    public bool Running { get { return running; } set { running = value; } }

    private void Start()
    {
        timer = NextInterval();
    }

    private float NextInterval()
    {
        return Mathf.Max(0.05f, intervalSeconds + Random.Range(-intervalJitter, intervalJitter));
    }

    private void Update()
    {
        if (!running || NetSync.IsClient)
            return;

        timer -= Time.deltaTime;

        if (timer > 0f)
            return;

        timer = NextInterval();

        // Verbrauchte oder entfernte Stuecke aus der Zaehlung nehmen.
        alive.RemoveAll(g => g == null);

        if (maxAlive > 0 && alive.Count >= maxAlive)
            return;

        Drop();
    }

    // Laesst jetzt ein Stueck fallen (auch per Rechtsklick auf das Skript > "Jetzt fallen lassen" im Editor nutzbar).
    [ContextMenu("Jetzt fallen lassen")]
    public void Drop()
    {
        Transform p = spawnPoint != null ? spawnPoint : transform;
        Vector3 offset = new Vector3(Random.Range(-spread, spread), 0f, Random.Range(-spread, spread));
        Vector3 pos = p.TransformPoint(offset);
        Vector3 velocity = p.TransformDirection(launchVelocity);

        string m = metal;

        if (kind != ItemKind.Coal && string.IsNullOrEmpty(m) && kind != ItemKind.Slag)
            m = "Iron";

        GameObject prefab = itemPrefab;
        bool usingFallback = false;

        if (prefab == null)
        {
            prefab = GetFallbackTemplate();
            usingFallback = true;
        }

        // Der Platzhalter ist ein abgeschaltetes Objekt (Vorlage): Fallback ohne Anfangsgeschwindigkeit erzeugen und
        // danach einschalten. So klappt das auch ohne eingetragenes Prefab.
        GameObject go = NetItems.Spawn(prefab, pos, Random.rotation,
            usingFallback ? Vector3.zero : velocity, kind, m, massKg, true);

        if (go == null)
            return;

        if (usingFallback)
        {
            go.SetActive(true);

            Rigidbody rb = go.GetComponent<Rigidbody>();

            if (rb != null && velocity != Vector3.zero)
                rb.AddForce(velocity, ForceMode.VelocityChange);
        }

        alive.Add(go);
    }

    // Einfacher Wuerfel als Vorlage: aufhebbar (CollectibleCoal), mit Physik, farblich nach Art.
    private GameObject GetFallbackTemplate()
    {
        if (fallbackTemplate != null)
            return fallbackTemplate;

        GameObject t = GameObject.CreatePrimitive(PrimitiveType.Cube);
        t.name = "GeneratorStueck_" + kind;
        t.transform.SetParent(transform, false);
        t.transform.localScale = fallbackSize;

        Color color;

        switch (kind)
        {
            case ItemKind.Ore: color = new Color(0.45f, 0.3f, 0.25f); break;
            case ItemKind.Ingot: color = new Color(0.65f, 0.65f, 0.7f); break;
            case ItemKind.Slag: color = new Color(0.3f, 0.3f, 0.32f); break;
            case ItemKind.Sheet: color = new Color(0.75f, 0.75f, 0.8f); break;
            case ItemKind.Rod: color = new Color(0.6f, 0.6f, 0.65f); break;
            default: color = new Color(0.1f, 0.1f, 0.1f); break;
        }

        Renderer r = t.GetComponent<Renderer>();

        if (r != null)
        {
            Material mat = new Material(Shader.Find("Standard"));
            mat.color = color;
            r.sharedMaterial = mat;
        }

        Rigidbody rb = t.AddComponent<Rigidbody>();
        rb.mass = Mathf.Max(0.5f, massKg > 0f ? massKg : 1f);

        t.AddComponent<CollectibleCoal>();

        // Vorlage ausgeschaltet lassen und aus der Hierarchie des Spenders loesen (Kopien sollen frei in der Welt liegen).
        t.transform.SetParent(null, true);
        t.SetActive(false);
        fallbackTemplate = t;
        return t;
    }

    private void OnDestroy()
    {
        if (fallbackTemplate != null)
            Destroy(fallbackTemplate);
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Transform p = spawnPoint != null ? spawnPoint : transform;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireCube(p.position, new Vector3(spread * 2f, 0.05f, spread * 2f));
        Gizmos.DrawLine(p.position, p.position + Vector3.down * 0.5f);
    }
#endif
}