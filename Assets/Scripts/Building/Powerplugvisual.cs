using UnityEngine;

// Zeigt an jedem Strom-Anschluss (Power-Port) eine Steckdose bzw. einen Stecker.
//
// Wird vom Port beim Start automatisch hinzugefuegt. Du musst also nichts an
// den Prefabs aendern.
//
//  - Anschluss frei:    dunkle Steckdose mit zwei Schlitzen.
//  - Anschluss belegt:  ein Stecker steckt drin (Gehaeuse mit gelbem Ring),
//                       das Kabel kommt hinten heraus.
//
// Es werden bewusst KEINE Collider erzeugt, damit weder das Anvisieren der
// Ports noch das Platzieren der Maschinen beeinflusst wird.
[DisallowMultipleComponent]
public class PowerPlugVisual : MonoBehaviour
{
    // Masse in Metern (Richtung "vorne" = blaue Z-Achse des Ports).
    public const float SocketRadius = 0.04f;
    public const float SocketHeight = 0.012f;

    public const float PlugRadius = 0.04f;
    public const float PlugLength = 0.10f;

    // Das schwarze Gehaeuse endet etwas vor dem Ring (statt buendig),
    // damit es nicht durch den gelben Ring hindurchschaut.
    private const float BodyLength = 0.085f;
    private const float CollarRadius = 0.046f;
    private const float CollarLength = 0.02f;

    private Port port;
    private GameObject socketRoot;
    private GameObject plugRoot;

    // Merkt sich, bei welchem Verbindungsstand die Anzeige zuletzt stimmte.
    private int shownVersion = -1;

    // Haengt die Anzeige an einen Strom-Port (falls noch nicht vorhanden).
    public static void Attach(Port p)
    {
        // Strom-Ports, und universelle Ports (die erst spaeter Strom werden koennen).
        if (p == null ||
            (p.RawMedium != PortMedium.Power && p.RawMedium != PortMedium.Any))
            return;

        if (p.GetComponent<PowerPlugVisual>() == null)
            p.gameObject.AddComponent<PowerPlugVisual>();
    }

    private void Awake()
    {
        port = GetComponent<Port>();

        // Doppelte Komponente? Dann nur die erste behalten.
        PowerPlugVisual[] all = GetComponents<PowerPlugVisual>();

        if (all.Length > 1 && all[0] != this)
        {
            enabled = false;
            Destroy(this);
            return;
        }

        // Alte Steckdosen/Stecker (z. B. aus dem Editor gespeichert oder von einer
        // frueheren Version erzeugt) entfernen, damit nichts doppelt entsteht.
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform c = transform.GetChild(i);

            if (c.name == "PowerSocket" || c.name == "PowerPlug")
            {
                c.gameObject.SetActive(false);
                Destroy(c.gameObject);
            }
        }

        BuildSocket();
        BuildPlug();

        ApplyScale();

        Refresh();

        // Diagnose: Die ersten drei Strom-Ports melden Skalierung und Zustand in der Console.
        // (Hilft herauszufinden, warum eine Steckdose oder ein Stecker nicht zu sehen ist.)
        if (diagnosticCount < 3)
        {
            diagnosticCount++;
            Debug.Log(Describe(), this);
        }
    }

    private static int diagnosticCount;

    private string Describe()
    {
        string path = name;

        for (Transform t = transform.parent; t != null; t = t.parent)
            path = t.name + "/" + path;

        Renderer r = (socketRoot != null ? socketRoot : plugRoot) != null
            ? (socketRoot != null ? socketRoot : plugRoot).GetComponentInChildren<Renderer>(true) : null;

        return "PowerPlugVisual: Port '" + path + "'  lossyScale=" + transform.lossyScale.ToString("F4") +
               "  localScale=" + transform.localScale.ToString("F4") +
               "  Medium=" + (port != null ? port.Medium.ToString() : "?") +
               "  verbunden=" + (port != null && port.IsConnected) +
               "  Steckdose aktiv=" + (socketRoot != null && socketRoot.activeSelf) +
               "  Stecker aktiv=" + (plugRoot != null && plugRoot.activeSelf) +
               "  Renderer=" + (r != null ? "ja (Bounds " + r.bounds.size.ToString("F4") + ")" : "NEIN");
    }

    // Rechtsklick auf den Titel von "Power Plug Visual" im Inspector (im Play-Modus am Port): gibt denselben Bericht aus.
    [ContextMenu("Zustand in die Console schreiben")]
    private void DebugInfo()
    {
        Debug.Log(Describe(), this);
    }

    private Vector3 appliedScale = Vector3.zero;
    private float appliedFactor = -1f;
    private Vector3 appliedOffset = new Vector3(float.NaN, 0f, 0f);

    // Skalierung der Eltern-Objekte ausgleichen: Steckdose und Stecker haben immer ihre echte Groesse in Metern
    // (sonst werden sie bei skalierten Fahrzeugen winzig oder riesig). Wird neu berechnet, falls ein Skript
    // die Skalierung nach dem Start aendert (z. B. beim Platzieren eines Fahrzeugs).
    private void ApplyScale()
    {
        Vector3 ls = transform.lossyScale;

        // Duenne Kabel: kleinere Steckdose und kleiner Stecker; dazu der Faktor "Plug Scale" vom Port.
        float factor = port != null
            ? (port.CableSize == PortCableSize.Small ? 0.45f : 1f) * port.PlugScale
            : 1f;

        Vector3 offset = port != null ? port.PlugOffset : Vector3.zero;

        if ((ls - appliedScale).sqrMagnitude < 0.000001f && Mathf.Approximately(factor, appliedFactor) && offset == appliedOffset)
            return;

        appliedScale = ls;
        appliedFactor = factor;
        appliedOffset = offset;

        Vector3 inv = new Vector3(
            1f / Mathf.Max(0.0001f, Mathf.Abs(ls.x)),
            1f / Mathf.Max(0.0001f, Mathf.Abs(ls.y)),
            1f / Mathf.Max(0.0001f, Mathf.Abs(ls.z)));

        Vector3 localOffset = Vector3.Scale(offset, inv);

        if (socketRoot != null)
        {
            socketRoot.transform.localScale = inv * factor;
            socketRoot.transform.localPosition = localOffset;
        }

        if (plugRoot != null)
        {
            plugRoot.transform.localScale = inv * factor;
            plugRoot.transform.localPosition = localOffset;
        }
    }

    private void Update()
    {
        ApplyScale();

        // Port.ConnectionVersion zaehlt hoch, sobald irgendwo ein Kabel
        // gesteckt oder gezogen wird. Nur dann muss neu entschieden werden.
        if (shownVersion != Port.ConnectionVersion)
            Refresh();
    }

    // Zeigt je nach Zustand die Steckdose oder den Stecker.
    private void Refresh()
    {
        shownVersion = Port.ConnectionVersion;

        // Auch AutoWire-Verbindungen (Lampen) zaehlen: Dort steckt ebenfalls ein Stecker.
        bool connected = port != null && (port.IsConnected || port.AutoLinks > 0);

        // Universelle Ports zeigen nur dann Steckdose/Stecker, wenn sie gerade Strom sind.
        bool isPower = port != null && port.Medium == PortMedium.Power && !port.HidePlugVisual;

        if (socketRoot != null)
            socketRoot.SetActive(isPower && !connected);

        if (plugRoot != null)
            plugRoot.SetActive(isPower && connected);
    }

    // ---------- Steckdose (Anschluss frei) ----------

    private void BuildSocket()
    {
        socketRoot = new GameObject("PowerSocket");
        socketRoot.transform.SetParent(transform, false);

        // Runde dunkle Platte, leicht vor der Huelle.
        CreatePart(
            socketRoot.transform, PrimitiveType.Cylinder, "Plate",
            new Vector3(0f, 0f, SocketHeight * 0.5f),
            new Vector3(SocketRadius * 2f, SocketHeight * 0.5f, SocketRadius * 2f),
            true,
            new Color(0.12f, 0.12f, 0.13f));

        // Zwei helle Schlitze, in die spaeter die Stifte des Steckers kommen.
        for (int i = -1; i <= 1; i += 2)
        {
            CreatePart(
                socketRoot.transform, PrimitiveType.Cube, "Slot",
                new Vector3(i * 0.02f, 0f, SocketHeight + 0.001f),
                new Vector3(0.008f, 0.03f, 0.002f),
                false,
                new Color(0.75f, 0.75f, 0.78f));
        }
    }

    // ---------- Stecker (Anschluss belegt) ----------

    private void BuildPlug()
    {
        plugRoot = new GameObject("PowerPlug");
        plugRoot.transform.SetParent(transform, false);

        // Schwarzes Steckergehaeuse.
        CreatePart(
            plugRoot.transform, PrimitiveType.Cylinder, "Body",
            new Vector3(0f, 0f, BodyLength * 0.5f),
            new Vector3(PlugRadius * 2f, BodyLength * 0.5f, PlugRadius * 2f),
            true,
            new Color(0.10f, 0.10f, 0.11f));

        // Gelber Ring (Farbe der Stromkabel), damit man den Stecker gut sieht.
        CreatePart(
            plugRoot.transform, PrimitiveType.Cylinder, "Collar",
            new Vector3(0f, 0f, PlugLength - CollarLength * 0.5f),
            new Vector3(CollarRadius * 2f, CollarLength * 0.5f, CollarRadius * 2f),
            true,
            new Color(0.95f, 0.75f, 0.10f));
    }

    // Erstellt ein Teil aus einem Standard-Koerper.
    //  localPos / size:  Position und Groesse relativ zum Port.
    //  alongForward:     true = Zylinder wird so gedreht, dass seine Laenge
    //                    entlang der Port-Richtung (Z) zeigt.
    private static void CreatePart(
        Transform parent, PrimitiveType type, string name,
        Vector3 localPos, Vector3 size, bool alongForward, Color color)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = name;

        // Collider sofort entfernen (siehe Kommentar oben).
        Collider col = part.GetComponent<Collider>();

        if (col != null)
            Destroy(col);

        Transform t = part.transform;
        t.SetParent(parent, false);
        t.localPosition = localPos;

        // Ein Unity-Zylinder liegt standardmaessig entlang der Y-Achse.
        // Mit 90 Grad um X zeigt er stattdessen entlang Z (nach vorne).
        t.localRotation = alongForward
            ? Quaternion.Euler(90f, 0f, 0f)
            : Quaternion.identity;

        t.localScale = size;

        // Farbe ueber ein EIGENES Material setzen (Instanz pro Teil).
        // Ein PropertyBlock wurde bei neu gebauten Geraeten teils ignoriert,
        // dann erscheint das Teil weiss. rend.material erzeugt eine eigene Kopie.
        Renderer rend = part.GetComponent<Renderer>();

        if (rend != null)
        {
            Material m = rend.material;
            m.color = color;

            if (m.HasProperty("_BaseColor"))
                m.SetColor("_BaseColor", color);

            rend.shadowCastingMode =
                UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    // Raeumt NUR die selbst erzeugten Material-Kopien auf (Steckdose und Stecker).
    // Wichtig: keine fremden Renderer anfassen, sonst werden geteilte Materialien
    // zerstoert und andere Objekte erscheinen rosa.
    private void OnDestroy()
    {
        DestroyMaterialsOf(socketRoot);
        DestroyMaterialsOf(plugRoot);
    }

    private static void DestroyMaterialsOf(GameObject root)
    {
        if (root == null)
            return;

        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r != null && r.sharedMaterial != null)
                Destroy(r.sharedMaterial);
        }
    }
}