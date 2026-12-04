using UnityEngine;

// Freileitungs-Mast. Am Mast haengen mehrere Strom-Ports (oben "Leitung", unten "Anschluss").
// Alle Ports eines Mastes gehoeren zum selben Netz, der Mast verteilt also nur weiter
// (wie ein PowerJunction). Zwischen zwei Masten haengt ein ganz normales Strom-Kabel, das du mit
// dem Leitungswerkzeug steckst: Es haengt durch, hat eine Leistungsgrenze und wird mit dem
// Spielstand gespeichert. Das Kabel darf beliebig lang sein; die 6 m Reichweite gelten nur
// fuer den Klick auf den Port, danach kannst du mit dem angeklickten Port zum naechsten Mast gehen.
//
// Einrichtung: Ein leeres Prefab mit diesem Skript reicht. Fehlen Modell und Ports, baut der Mast
// sich zur Laufzeit einen einfachen Platzhalter (Holzmast, Querholz, Ports). Eigene Modelle:
// einfach eigene Power-Ports als Kinder anlegen, dann wird nichts erzeugt.
//
// Tipp: Die Kabelstaerke und der Durchhang stehen beim PipeBuilder (Cable Rating KW, Cable Sag Per Meter,
// Cable Max Sag). Fuer Freileitungen ruhig Max Sag auf ca. 2 setzen.
public class PowerPole : MonoBehaviour
{
    [Header("Platzhalter (nur wenn das Prefab keine eigenen Ports hat)")]
    [SerializeField, Min(2f)] private float poleHeight = 6f;
    [SerializeField, Min(0.05f)] private float poleRadius = 0.13f;
    [Tooltip("Breite des Querholzes oben, auf dem die drei Leitungs-Ports sitzen.")]
    [SerializeField, Min(0.2f)] private float crossArmWidth = 1.6f;
    [Tooltip("Hoehe des unteren Anschlusses (fuer normale Kabel, vom Boden aus erreichbar).")]
    [SerializeField, Min(0.5f)] private float groundPortHeight = 1.5f;
    [SerializeField] private Color poleColor = new Color(0.42f, 0.30f, 0.18f);
    [SerializeField] private Color armColor = new Color(0.30f, 0.22f, 0.14f);

    private static Material sharedMaterial;

    private void Awake()
    {
        // Eigene Ports vorhanden? Dann baut der Mast nichts dazu.
        if (GetComponentInChildren<Port>(true) != null)
            return;

        BuildPlaceholder();
    }

    private void OnEnable()
    {
        PowerGrid.Register(this);
    }

    private void OnDisable()
    {
        PowerGrid.Unregister(this);
    }

    // ---------- Platzhalter ----------

    private void BuildPlaceholder()
    {
        // Mast (Zylinder, 2 m = Standard-Zylinderhoehe, deshalb Hoehe halbieren).
        GameObject pole = Part(PrimitiveType.Cylinder, "Mast",
            new Vector3(0f, poleHeight * 0.5f, 0f),
            new Vector3(poleRadius * 2f, poleHeight * 0.5f, poleRadius * 2f), poleColor, true);

        // Fester Collider: Der Mast ist ein Hindernis und laesst sich anvisieren/abreissen.
        CapsuleCollider cap = gameObject.GetComponent<CapsuleCollider>();

        if (cap == null && GetComponent<Collider>() == null)
        {
            cap = gameObject.AddComponent<CapsuleCollider>();
            cap.center = new Vector3(0f, poleHeight * 0.5f, 0f);
            cap.radius = poleRadius * 1.2f;
            cap.height = poleHeight;
        }

        // Querholz oben.
        Part(PrimitiveType.Cube, "Querholz",
            new Vector3(0f, poleHeight - 0.35f, 0f),
            new Vector3(crossArmWidth, 0.12f, 0.12f), armColor, false);

        // Drei Leitungs-Ports oben: links, Mitte, rechts. Das Kabel geht nach oben ab.
        for (int i = 0; i < 3; i++)
        {
            float x = (i - 1) * crossArmWidth * 0.5f;
            MakePort("Leitung" + (i + 1), new Vector3(x, poleHeight - 0.2f, 0f), Vector3.up, 0.12f);
        }

        // Kleiner Anschluss unten (Verteilerkasten) fuer normale Kabel.
        Part(PrimitiveType.Cube, "Kasten",
            new Vector3(poleRadius + 0.08f, groundPortHeight, 0f),
            new Vector3(0.16f, 0.3f, 0.22f), armColor, false);

        MakePort("Anschluss", new Vector3(poleRadius + 0.2f, groundPortHeight, 0f), Vector3.right, 0.15f);
    }

    private GameObject Part(PrimitiveType type, string partName, Vector3 localPos, Vector3 localScale, Color color, bool keepName)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = partName;

        // Der Primitive bringt einen Collider mit: weg damit (der Mast hat seinen eigenen).
        Collider c = go.GetComponent<Collider>();

        if (c != null)
            Destroy(c);

        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;

        Renderer r = go.GetComponent<Renderer>();

        // Eine Materialkopie pro Teil, damit die Farben stimmen (nie das gemeinsame Material veraendern).
        r.sharedMaterial = MakeMaterial(color);
        return go;
    }

    private static Material MakeMaterial(Color color)
    {
        if (sharedMaterial == null)
        {
            Shader s = Shader.Find("Standard");

            if (s == null)
                s = Shader.Find("Diffuse");

            sharedMaterial = new Material(s);
        }

        Material m = new Material(sharedMaterial);
        m.color = color;
        return m;
    }

    // Port wie bei BatteryHolder: erst inaktiv anlegen, einstellen, dann aktivieren (Awake sieht die Einstellung).
    private void MakePort(string portName, Vector3 localPos, Vector3 direction, float triggerRadius)
    {
        GameObject go = new GameObject(portName);
        go.SetActive(false);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.LookRotation(direction);

        SphereCollider sc = go.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = triggerRadius;

        Port port = go.AddComponent<Port>();
        port.Configure(PortMedium.Power, PortDirection.Both, 0f);
        port.SetCableSize(PortCableSize.Normal);

        go.SetActive(true);
    }
}