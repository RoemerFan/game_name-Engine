using UnityEngine;

// =====================================================================
//  WoodLog: ein loser Holzstamm (entsteht, wenn ein Baum gefaellt wird).
//  Aufheben/Ablegen wie jeden Gegenstand (E, R, Q). Er baut sich komplett selbst zusammen
//  (Rigidbody, Collider, Modell) - es ist kein Prefab noetig. Mit "WoodLog.Create" kann man ihn per Code erzeugen.
//  Wird automatisch gespeichert (SavedItem) und beim Laden ohne Prefab neu erzeugt (siehe RuntimeItems).
// =====================================================================
public class WoodLog : CollectibleCoal
{
    [Tooltip("Laenge des Stamms in Metern.")]
    public float length = 1f;

    [Tooltip("Radius in Metern.")]
    public float radius = 0.12f;

    [Tooltip("Masse in Kilogramm.")]
    public float massKg = 8f;

    public Color barkColor = new Color(0.34f, 0.24f, 0.15f);

    private bool built;

    // Erzeugt einen Stamm. lengthScale streckt die Laenge.
    public static WoodLog Create(Vector3 position, Quaternion rotation, float lengthScale)
    {
        GameObject go = new GameObject(RuntimeItems.WoodLogName);
        go.SetActive(false);
        go.transform.SetPositionAndRotation(position, rotation);
        WoodLog log = go.AddComponent<WoodLog>();
        log.length *= Mathf.Max(0.2f, lengthScale);
        go.SetActive(true);
        return log;
    }

    private void Awake()
    {
        if (built) return;
        built = true;

        if (GetComponent<Rigidbody>() == null)
        {
            Rigidbody rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(0.5f, massKg);
        }

        // Damit der Gegenstand gespeichert wird (und im Mehrspieler abgeglichen). Ohne Prefab erzeugt ihn das SaveSystem
        // beim Laden ueber RuntimeItems neu.
        if (GetComponent<SavedItem>() == null)
            gameObject.AddComponent<SavedItem>();

        ItemTag tag = GetComponent<ItemTag>();
        if (tag == null)
            tag = gameObject.AddComponent<ItemTag>();
        tag.kind = ItemKind.Wood;
        tag.massKg = massKg;

        if (GetComponentInChildren<Renderer>(true) == null)
        {
            // Zylinder liegt entlang der Z-Achse (Primitive ist 2 m hoch, daher halbe Laenge als Skalierung).
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            body.name = "Stamm";
            Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(transform, false);
            body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            body.transform.localScale = new Vector3(radius * 2f, length * 0.5f, radius * 2f);
            body.GetComponent<Renderer>().sharedMaterial = TrackManager.MakeMaterial(barkColor, 0f);
        }

        if (GetComponentInChildren<Collider>() == null)
        {
            CapsuleCollider cap = gameObject.AddComponent<CapsuleCollider>();
            cap.direction = 2;
            cap.radius = radius;
            cap.height = length;
        }

        if (holdOffset == Vector3.zero && holdEuler == Vector3.zero)
            holdOffset = new Vector3(0.1f, -0.25f, 0.6f);
    }
}