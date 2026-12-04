using UnityEngine;

// =====================================================================
//  Charcoal: ein Stueck Holzkohle (entsteht im Meiler, siehe CharcoalKiln).
//  Aufheben wie jeden Gegenstand. Brennt im Boiler wie Kohle, zaehlt im Hochofen wie Kohle und ist eine Ware
//  ("Charcoal"). Baut sich komplett selbst zusammen (Rigidbody, Collider, Modell), kein Prefab noetig.
//  Wird automatisch gespeichert (SavedItem) und beim Laden ohne Prefab neu erzeugt (siehe RuntimeItems).
// =====================================================================
public class Charcoal : CollectibleCoal
{
    public float size = 0.12f;
    public float massKg = 1.5f;
    public Color color = new Color(0.07f, 0.07f, 0.08f);

    public static Charcoal Create(Vector3 position, Quaternion rotation)
    {
        GameObject go = new GameObject(RuntimeItems.CharcoalName);
        go.SetActive(false);
        go.transform.SetPositionAndRotation(position, rotation);
        Charcoal c = go.AddComponent<Charcoal>();
        go.SetActive(true);
        return c;
    }

    private void Awake()
    {
        if (GetComponent<Rigidbody>() == null)
        {
            Rigidbody rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(0.1f, massKg);
        }

        // Damit der Gegenstand gespeichert wird (und im Mehrspieler abgeglichen). Ohne Prefab erzeugt ihn das SaveSystem
        // beim Laden ueber RuntimeItems neu.
        if (GetComponent<SavedItem>() == null)
            gameObject.AddComponent<SavedItem>();

        ItemTag tag = GetComponent<ItemTag>();
        if (tag == null)
            tag = gameObject.AddComponent<ItemTag>();
        tag.kind = ItemKind.Charcoal;
        tag.massKg = massKg;

        if (GetComponentInChildren<Renderer>(true) == null)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = "Kohlestueck";
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(transform, false);
            g.transform.localScale = new Vector3(size * 1.3f, size * 0.8f, size);
            g.transform.localRotation = Quaternion.Euler(10f, 25f, 8f);
            g.GetComponent<Renderer>().sharedMaterial = TrackManager.MakeMaterial(color, 0.15f);
        }

        if (GetComponentInChildren<Collider>() == null)
        {
            BoxCollider bc = gameObject.AddComponent<BoxCollider>();
            bc.size = new Vector3(size * 1.3f, size * 0.8f, size);
        }
    }
}