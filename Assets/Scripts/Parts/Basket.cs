using UnityEngine;

// =====================================================================
//  Basket (Korb): ein tragbarer Behaelter fuer eine kleine Zahl loser Gegenstaende.
//
//  BENUTZEN IM SPIEL:
//   - Auf den GRIFF (oben) schauen + Aufheben-Taste (E) = den Korb tragen.
//   - Gegenstaende von oben in den Korb LEGEN / fallen lassen: Sie werden aufgenommen (siehe ItemStorage)
//     und bleiben im Korb, auch wenn man ihn traegt oder wirft.
//   - Auf den INHALT (den Korbkoerper) schauen + Aufheben-Taste (E) = das oberste Stueck herausnehmen.
//     Ist der Korb leer, nimmt dieselbe Taste den Korb selbst auf.
//   - Die Zahl der Stuecke steht beim Anschauen ueber dem Korb.
//
//  EINRICHTEN:
//   1. Leeres Objekt mit diesem Skript (und optional "SavedItem"). Fehlendes (Rigidbody, Collider, Modell,
//      Lager, Aufnahme-Zone) ergaenzt das Skript selbst. Eigenes Modell: als Kind einsetzen; dann
//      "Handle" (Collider des Griffs) zuweisen, sonst gilt der ganze Korb als Griff.
//   2. Fuer Speichern/Mehrspieler: Prefab in "Item Prefabs" am SaveSystem eintragen (wie bei anderen Items).
//   3. Anzahl, Art der erlaubten Gegenstaende: am ItemStorage (am selben Objekt) einstellbar.
// =====================================================================
public class Basket : CollectibleCoal
{
    [Header("Fassungsvermoegen (nur beim automatischen Aufbau)")]
    [Tooltip("Wie viele Stuecke passen hinein?")]
    [Min(1)] public int capacity = 6;

    [Tooltip("Innenmasse des Korbs (Meter): Breite, Hoehe, Tiefe.")]
    public Vector3 size = new Vector3(0.4f, 0.2f, 0.3f);

    [Tooltip("Griff-Collider. Wer darauf zielt, hebt den Korb auf. Leer = ganzer Korb.")]
    public Collider handle;

    [Header("Aussehen (Platzhalter, wenn das Prefab kein Modell hat)")]
    public bool buildFallbackModel = true;
    public Color woodColor = new Color(0.55f, 0.38f, 0.2f);

    [Header("Masse")]
    public float massKg = 0.8f;

    private ItemStorage storage;

    public ItemStorage Storage { get { return storage; } }

    private void Awake()
    {
        EnsureBody();
        BuildModel();
        EnsureStorage();

        if (holdOffset == Vector3.zero && holdEuler == Vector3.zero)
            holdOffset = new Vector3(0.25f, -0.28f, 0.5f);
    }

    // Soll ein Blick auf diesen Collider den INHALT herausnehmen (statt den Korb aufzuheben)?
    public bool TakesItemsFrom(Collider c)
    {
        if (storage == null || storage.Count <= 0 || handle == null)
            return false;

        return c != handle;
    }

    private void EnsureBody()
    {
        if (GetComponent<Rigidbody>() == null)
        {
            Rigidbody rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(0.05f, massKg);
        }

        bool hasCollider = false;

        foreach (Collider c in GetComponentsInChildren<Collider>(true))
        {
            if (!c.isTrigger && c != handle)
                hasCollider = true;
        }

        if (!hasCollider)
        {
            BoxCollider box = gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, size.y * 0.5f, 0f);
            box.size = size;
        }
    }

    private void BuildModel()
    {
        if (!buildFallbackModel || GetComponentInChildren<Renderer>(true) != null)
            return;

        Shader shader = Shader.Find("Standard");

        if (shader == null)
            shader = Shader.Find("Diffuse");

        Material mat = new Material(shader);
        mat.color = woodColor;

        float t = 0.015f;   // Wandstaerke

        MakePart("Boden", new Vector3(0f, t * 0.5f, 0f), new Vector3(size.x, t, size.z), mat, false);
        MakePart("WandVorn", new Vector3(0f, size.y * 0.5f, size.z * 0.5f - t * 0.5f), new Vector3(size.x, size.y, t), mat, false);
        MakePart("WandHinten", new Vector3(0f, size.y * 0.5f, -size.z * 0.5f + t * 0.5f), new Vector3(size.x, size.y, t), mat, false);
        MakePart("WandLinks", new Vector3(-size.x * 0.5f + t * 0.5f, size.y * 0.5f, 0f), new Vector3(t, size.y, size.z), mat, false);
        MakePart("WandRechts", new Vector3(size.x * 0.5f - t * 0.5f, size.y * 0.5f, 0f), new Vector3(t, size.y, size.z), mat, false);

        // Griff: ein Bogen aus drei Latten ueber dem Korb.
        float hh = size.y + 0.12f;
        MakePart("GriffLinks", new Vector3(-size.x * 0.5f + t, (size.y + hh) * 0.5f, 0f), new Vector3(0.02f, hh - size.y, 0.02f), mat, false);
        MakePart("GriffRechts", new Vector3(size.x * 0.5f - t, (size.y + hh) * 0.5f, 0f), new Vector3(0.02f, hh - size.y, 0.02f), mat, false);
        GameObject top = MakePart("GriffOben", new Vector3(0f, hh, 0f), new Vector3(size.x, 0.025f, 0.03f), mat, true);

        if (handle == null && top != null)
            handle = top.GetComponent<Collider>();
    }

    private GameObject MakePart(string partName, Vector3 pos, Vector3 scale, Material mat, bool withCollider)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = partName;

        if (!withCollider)
            Destroy(go.GetComponent<Collider>());

        go.transform.SetParent(transform, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    private void EnsureStorage()
    {
        storage = GetComponent<ItemStorage>();

        if (storage != null)
            return;

        // Aufnahme-Zone: ein Trigger ueber dem Korbinneren.
        GameObject zoneGo = new GameObject("Aufnahme");
        zoneGo.transform.SetParent(transform, false);
        BoxCollider zone = zoneGo.AddComponent<BoxCollider>();
        zone.isTrigger = true;
        zone.center = new Vector3(0f, size.y * 0.6f, 0f);
        zone.size = new Vector3(size.x * 0.85f, size.y * 1.2f, size.z * 0.85f);

        GameObject pile = new GameObject("Haufen");
        pile.transform.SetParent(transform, false);
        pile.transform.localPosition = new Vector3(0f, 0.03f, 0f);

        storage = gameObject.AddComponent<ItemStorage>();
        storage.zone = zone;
        storage.maxItems = capacity;
        storage.pileCenter = pile.transform;
        storage.pileSize = new Vector3(size.x * 0.7f, size.y * 0.6f, size.z * 0.7f);
        storage.piecesPerLayer = 3;
        storage.layerHeight = Mathf.Max(0.04f, size.y * 0.35f);
        storage.accepts = new ItemKind[]
        {
            ItemKind.Coal, ItemKind.Ore, ItemKind.Ingot, ItemKind.Slag, ItemKind.Sheet, ItemKind.Rod,
            ItemKind.Battery, ItemKind.RepairKit, ItemKind.Wood, ItemKind.Charcoal
        };
    }

    // Anzahl ueber dem Korb, wenn man ihn ansieht.
    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || storage == null || CoalPickup.LocalHeldItem == this)
            return;

        Camera cam = Camera.main;

        if (cam == null)
            return;

        Vector3 to = transform.position - cam.transform.position;

        if (to.sqrMagnitude > 9f || Vector3.Dot(cam.transform.forward, to.normalized) < 0.97f)
            return;

        Vector3 screen = cam.WorldToScreenPoint(transform.position + Vector3.up * (size.y + 0.25f));

        if (screen.z <= 0f)
            return;

        GameSettings.DrawBoxAbove(screen, Loc.T("basket.info", storage.Count, storage.maxItems));
    }
}