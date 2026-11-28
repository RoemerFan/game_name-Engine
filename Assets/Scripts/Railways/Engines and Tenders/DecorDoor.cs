using UnityEngine;

// =====================================================================
//  DecorDoor: eine reine Deko-Tuer (z. B. die Tuer am Kessel / Fuehrerstand).
//
//  - Hat KEINEN Einfluss auf die Simulation (nicht die Feuerklappe, keine Kohle, kein Druck).
//  - Fadenkreuz auf die Tuer, Bedientaste: sie schwingt um das Scharnier auf bzw. zu.
//  - Die Bewegung ist nur lokal (jeder Spieler sieht seine eigene Tuer); sie wird nicht ueber das Netzwerk
//    abgeglichen und nicht gespeichert.
//
//  Einrichten (Schritt fuer Schritt):
//   1. Dieses Skript auf das Tuerblatt legen (das Objekt, das sich bewegen soll).
//      Oder auf ein Eltern-Objekt und das Tuerblatt unter "Door Leaf" eintragen.
//   2. Scharnier festlegen - zwei Moeglichkeiten:
//        a) EMPFOHLEN: ein leeres Kind-Objekt GENAU auf die Scharnierlinie setzen (links an der Tuer),
//           bei "Hinge Point" eintragen. Seine Position ist der Drehpunkt.
//        b) Nichts eintragen: dann nimmt das Skript automatisch die Kante des Tuerblatts
//           (siehe "Auto Hinge Edge Axis" und "Hinge On Min Side").
//   3. "Hinge Axis" = Drehachse (im Raum des Eltern-Objekts). Bei einer senkrechten Tuer: (0,1,0).
//   4. "Open Angle" = wie weit sie aufgeht. Geht sie in die falsche Richtung auf: Vorzeichen umdrehen (-100).
//   5. Ein Collider ist noetig, damit man die Tuer anvisieren kann. Fehlt er, baut das Skript einen
//      einfachen Trigger-Collider aus der Groesse der Tuer.
// =====================================================================
public class DecorDoor : MonoBehaviour, IInteractable
{
    public enum EdgeAxis { X, Z }

    [Header("Tuer")]
    [Tooltip("Das Tuerblatt, das sich dreht. Leer = dieses Objekt.")]
    public Transform doorLeaf;

    [Header("Scharnier")]
    [Tooltip("Leeres Objekt auf der Scharnierlinie (empfohlen). Leer = Kante des Tuerblatts automatisch.")]
    public Transform hingePoint;

    [Tooltip("Drehachse im Raum des Eltern-Objekts vom Tuerblatt. Senkrechte Tuer: (0, 1, 0).")]
    public Vector3 hingeAxis = Vector3.up;

    [Tooltip("Nur ohne 'Hinge Point': An welcher Achse des Eltern-Objekts liegt die Scharnier-Kante? " +
             "X = links/rechts, Z = vorne/hinten.")]
    public EdgeAxis autoHingeEdgeAxis = EdgeAxis.X;

    [Tooltip("Nur ohne 'Hinge Point': An = Scharnier an der kleineren Seite (bei X: links), aus = an der groesseren (rechts).")]
    public bool hingeOnMinSide = true;

    [Header("Bewegung")]
    [Tooltip("Winkel der geoeffneten Tuer in Grad. Vorzeichen bestimmt die Richtung.")]
    public float openAngle = 100f;

    [Tooltip("Drehgeschwindigkeit in Grad pro Sekunde.")]
    public float speed = 140f;

    [Tooltip("An: Die Tuer ist beim Start schon offen.")]
    public bool startOpen = false;

    [Header("Bedienung")]
    [Tooltip("Collider fuer die Anvisierung automatisch bauen, falls keiner da ist.")]
    public bool buildColliderIfMissing = true;

    [Header("Ton (optional)")]
    public AudioClip openSound;
    public AudioClip closeSound;
    [Range(0f, 1f)] public float soundVolume = 0.7f;

    bool open;
    float angle;                 // aktueller Winkel (0 = zu, openAngle = offen)

    Vector3 basePos;             // Ausgangslage (zu) im Raum des Eltern-Objekts
    Quaternion baseRot;
    Vector3 hingeLocal;          // Scharnierpunkt im Raum des Eltern-Objekts
    Vector3 axisLocal;
    Transform parent;
    bool ready;

    void Awake()
    {
        if (doorLeaf == null)
            doorLeaf = transform;

        parent = doorLeaf.parent;

        // Ausgangslage merken (die Tuer ist im Prefab geschlossen aufgebaut).
        basePos = doorLeaf.localPosition;
        baseRot = doorLeaf.localRotation;

        axisLocal = hingeAxis.sqrMagnitude > 0.0001f ? hingeAxis.normalized : Vector3.up;
        hingeLocal = ComputeHinge();

        if (buildColliderIfMissing && doorLeaf.GetComponentInChildren<Collider>() == null)
            BuildCollider();

        ready = true;

        if (startOpen)
        {
            open = true;
            angle = openAngle;
            Apply();
        }
    }

    // Scharnierpunkt im Raum des Eltern-Objekts.
    Vector3 ComputeHinge()
    {
        if (hingePoint != null)
            return parent != null ? parent.InverseTransformPoint(hingePoint.position) : hingePoint.position;

        // Automatisch: Kante der Tuer-Begrenzung (alle Renderer des Blatts), im Raum des Eltern-Objekts.
        Bounds b;

        if (!LocalBounds(out b))
            return basePos;

        Vector3 p = b.center;

        if (autoHingeEdgeAxis == EdgeAxis.X)
            p.x = hingeOnMinSide ? b.min.x : b.max.x;
        else
            p.z = hingeOnMinSide ? b.min.z : b.max.z;

        return p;
    }

    // Begrenzungsbox des Tuerblatts im Raum des Eltern-Objekts (aus den 8 Ecken jedes Renderers).
    bool LocalBounds(out Bounds result)
    {
        result = new Bounds();
        bool first = true;

        foreach (Renderer r in doorLeaf.GetComponentsInChildren<Renderer>())
        {
            Bounds w = r.bounds;

            for (int i = 0; i < 8; i++)
            {
                Vector3 c = w.center + Vector3.Scale(w.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));

                Vector3 l = parent != null ? parent.InverseTransformPoint(c) : c;

                if (first)
                {
                    result = new Bounds(l, Vector3.zero);
                    first = false;
                }
                else
                {
                    result.Encapsulate(l);
                }
            }
        }

        return !first;
    }

    // Einfacher Trigger-Collider (im Raum des Tuerblatts), damit man die Tuer anvisieren kann.
    void BuildCollider()
    {
        Bounds w = new Bounds();
        bool first = true;

        foreach (Renderer r in doorLeaf.GetComponentsInChildren<Renderer>())
        {
            if (first) { w = r.bounds; first = false; }
            else w.Encapsulate(r.bounds);
        }

        if (first)
            return;

        BoxCollider bc = doorLeaf.gameObject.AddComponent<BoxCollider>();
        bc.isTrigger = true;
        bc.center = doorLeaf.InverseTransformPoint(w.center);

        // Groesse grob in den Raum des Blatts umrechnen.
        Vector3 s = doorLeaf.lossyScale;
        bc.size = new Vector3(
            w.size.x / Mathf.Max(0.0001f, Mathf.Abs(s.x)),
            w.size.y / Mathf.Max(0.0001f, Mathf.Abs(s.y)),
            w.size.z / Mathf.Max(0.0001f, Mathf.Abs(s.z)));
    }

    void Update()
    {
        if (!ready)
            return;

        float target = open ? openAngle : 0f;

        if (Mathf.Approximately(angle, target))
            return;

        angle = Mathf.MoveTowards(angle, target, Mathf.Max(1f, speed) * Time.deltaTime);
        Apply();
    }

    // Dreht das Tuerblatt aus der Ausgangslage um das Scharnier.
    void Apply()
    {
        Quaternion q = Quaternion.AngleAxis(angle, axisLocal);

        doorLeaf.localPosition = hingeLocal + q * (basePos - hingeLocal);
        doorLeaf.localRotation = q * baseRot;
    }

    public string GetPrompt()
    {
        return Loc.T(open ? "door.close" : "door.open");
    }

    public void Interact()
    {
        open = !open;

        AudioClip clip = open ? openSound : closeSound;

        if (clip != null)
            AudioSource.PlayClipAtPoint(clip, doorLeaf.position, soundVolume);
    }

    // Hilfe gegen "doppelte" Tueren: Sucht in der ganzen Szene alle Objekte, die dasselbe Modell (Mesh) wie dieses
    // Tuerblatt haben, listet sie in der Console auf und waehlt sie aus. Dadurch werden sie in der Hierarchy
    // markiert (blau) und aufgeklappt. Aufruf: Rechtsklick auf den Titel von "Decor Door" im Inspector >
    // "Doppelte Modelle finden und markieren". Am besten im Play-Modus, wenn die Tuer doppelt zu sehen ist.
    [ContextMenu("Doppelte Modelle finden und markieren")]
    void FindDuplicateModels()
    {
#if UNITY_EDITOR
        Transform leaf = doorLeaf != null ? doorLeaf : transform;
        MeshFilter own = leaf.GetComponentInChildren<MeshFilter>();

        if (own == null || own.sharedMesh == null)
        {
            Debug.Log("DecorDoor: Am Tuerblatt wurde kein Mesh gefunden.", this);
            return;
        }

        System.Collections.Generic.List<Object> found = new System.Collections.Generic.List<Object>();

        foreach (MeshFilter mf in FindObjectsOfType<MeshFilter>())
        {
            if (mf.sharedMesh != own.sharedMesh)
                continue;

            found.Add(mf.gameObject);

            string path = mf.name;

            for (Transform t = mf.transform.parent; t != null; t = t.parent)
                path = t.name + "/" + path;

            Debug.Log("DecorDoor: Modell '" + own.sharedMesh.name + "' gefunden bei: " + path +
                      (mf.transform.IsChildOf(leaf) ? "   <- das ist DIESE Tuer" : ""), mf.gameObject);
        }

        Debug.Log("DecorDoor: " + found.Count + " Objekt(e) mit dem Modell '" + own.sharedMesh.name + "'.", this);
        UnityEditor.Selection.objects = found.ToArray();
#endif
    }

    // Im Editor: Scharnier und Achse anzeigen (Objekt markieren).
    void OnDrawGizmosSelected()
    {
        Transform leaf = doorLeaf != null ? doorLeaf : transform;
        Transform par = leaf.parent;

        Vector3 hw;

        if (hingePoint != null)
        {
            hw = hingePoint.position;
        }
        else
        {
            Bounds b = new Bounds();
            bool first = true;

            foreach (Renderer r in leaf.GetComponentsInChildren<Renderer>())
            {
                if (first) { b = r.bounds; first = false; }
                else b.Encapsulate(r.bounds);
            }

            if (first)
                return;

            hw = b.center;

            // Grobe Vorschau der Kante in Weltachsen des Eltern-Objekts.
            Vector3 edge = (par != null ? par.right : Vector3.right);
            if (autoHingeEdgeAxis == EdgeAxis.Z)
                edge = (par != null ? par.forward : Vector3.forward);

            float half = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(edge.x), Mathf.Abs(edge.y), Mathf.Abs(edge.z))));
            hw += edge * (hingeOnMinSide ? -half : half);
        }

        Vector3 ax = (par != null ? par.TransformDirection(hingeAxis) : hingeAxis).normalized;

        Gizmos.color = Color.yellow;
        Gizmos.DrawSphere(hw, 0.02f);
        Gizmos.DrawLine(hw - ax * 0.3f, hw + ax * 0.3f);
    }
}