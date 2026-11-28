using UnityEngine;

// =====================================================================
//  RepairKit: Wartungsset (loser Gegenstand, einmal benutzbar).
//
//  Aufheben (E) und in einen Generator werfen / hineinlegen: stellt dessen Gesundheit wieder her
//  (siehe GeneratorWear). Das Set ist danach verbraucht.
//
//  Prefab: wie ein Kohlestueck bzw. ein Kanister. Skript einfach auf ein Prefab legen, fehlende Teile
//  (Rigidbody, Collider, Aufheben-Skript, Markierung, Modell) ergaenzt das Skript selbst.
// =====================================================================
public class RepairKit : CollectibleCoal
{
    [Header("Wartung")]
    [Tooltip("Wie viel Gesundheit das Set zurueckgibt (0.5 = 50 Prozentpunkte).")]
    [Range(0f, 1f)] [SerializeField] private float repairAmount = 0.5f;

    [Header("Aussehen (optional)")]
    [Tooltip("Eigenes Modell. Leer = vorhandene Renderer bzw. ein einfacher Quader.")]
    [SerializeField] private GameObject visualPrefab;

    [SerializeField] private Vector3 fallbackSize = new Vector3(0.25f, 0.12f, 0.15f);
    [SerializeField] private Color fallbackColor = new Color(0.85f, 0.35f, 0.1f);
    [SerializeField] private float massKg = 2f;

    public float RepairAmount { get { return repairAmount; } }

    private void Awake()
    {
        if (GetComponent<Rigidbody>() == null)
        {
            Rigidbody rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(0.1f, massKg);
        }

        ItemTag tag = GetComponent<ItemTag>();

        if (tag == null)
            tag = gameObject.AddComponent<ItemTag>();

        tag.kind = ItemKind.RepairKit;

        if (visualPrefab != null)
        {
            GameObject v = Instantiate(visualPrefab, transform);
            v.transform.localPosition = Vector3.zero;
            v.transform.localRotation = Quaternion.identity;
        }

        if (GetComponentInChildren<Renderer>(true) == null)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = "WartungssetFallback";
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(transform, false);
            g.transform.localScale = fallbackSize;
            g.GetComponent<Renderer>().sharedMaterial = TrackManager.MakeMaterial(fallbackColor, 0.1f);
        }

        if (GetComponentInChildren<Collider>() == null)
        {
            BoxCollider bc = gameObject.AddComponent<BoxCollider>();
            bc.size = fallbackSize;
        }
    }
}