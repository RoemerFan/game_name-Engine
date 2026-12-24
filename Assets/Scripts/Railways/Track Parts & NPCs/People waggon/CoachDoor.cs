using UnityEngine;

// =====================================================================
//  CoachDoor: eine Waggontuer (aufschwingend oder schiebend).
//
//  Einrichten:
//   1. Dieses Skript auf das Tuerblatt legen (oder auf ein Eltern-Objekt und das Blatt unter "Leaf" eintragen).
//      Das Blatt braucht einen Collider (geschlossen versperrt er den Weg). Fehlt einer, wird ein Quader gebaut.
//   2. Aufschwingend ("Hinged"): leeres Objekt auf die Scharnierlinie -> "Hinge Point"; "Hinge Axis" = Drehachse
//      (im Raum des Eltern-Objekts, senkrechte Tuer: 0,1,0); "Open Angle" = Winkel (Vorzeichen = Richtung).
//   3. Schiebend ("Sliding"): "Slide Offset" = Verschiebung im Raum des Eltern-Objekts, z. B. (0.9, 0, 0).
//   4. Der Waggon braucht ein PassengerCoach (findet die Tueren automatisch). Dann gilt:
//        - Tuer oeffnen/schliessen sehen alle Spieler gleichzeitig,
//        - bei fahrendem Zug laesst sie sich nicht oeffnen und schliesst sich beim Losfahren von selbst.
//      Ohne PassengerCoach funktioniert die Tuer nur lokal (wie DecorDoor).
// =====================================================================
public class CoachDoor : MonoBehaviour, IInteractable
{
    public enum DoorStyle { Hinged, Sliding }

    [Header("Tuer")]
    [Tooltip("Das Tuerblatt, das sich bewegt. Leer = dieses Objekt.")]
    public Transform leaf;

    public DoorStyle style = DoorStyle.Hinged;

    [Header("Aufschwingend")]
    [Tooltip("Leeres Objekt auf der Scharnierlinie. Leer = Ursprung des Tuerblatts.")]
    public Transform hingePoint;

    [Tooltip("Drehachse im Raum des Eltern-Objekts vom Tuerblatt.")]
    public Vector3 hingeAxis = Vector3.up;

    [Tooltip("Oeffnungswinkel in Grad (Vorzeichen = Richtung).")]
    public float openAngle = 95f;

    [Header("Schiebend")]
    [Tooltip("Verschiebung bei offener Tuer, im Raum des Eltern-Objekts vom Tuerblatt (Meter).")]
    public Vector3 slideOffset = new Vector3(0.9f, 0f, 0f);

    [Header("Bewegung")]
    [Tooltip("So lange (Sekunden) dauert Oeffnen oder Schliessen.")]
    public float openSeconds = 1.1f;

    [Tooltip("An: Die Tuer ist beim Aufstellen offen.")]
    public bool startOpen = false;

    [Header("Ton (optional)")]
    public AudioClip openSound;
    public AudioClip closeSound;
    [Range(0f, 1f)] public float soundVolume = 0.7f;

    // Vom PassengerCoach gesetzt.
    [HideInInspector] public PassengerCoach coach;
    [HideInInspector] public int index;

    private bool open;
    private float t;                 // 0 = zu, 1 = offen
    private Vector3 basePos;
    private Quaternion baseRot;
    private Vector3 hingeLocal;
    private Vector3 axis;
    private Transform parent;

    public bool IsOpen { get { return open; } }

    void Awake()
    {
        if (leaf == null)
            leaf = transform;

        parent = leaf.parent;
        basePos = leaf.localPosition;
        baseRot = leaf.localRotation;
        axis = hingeAxis.sqrMagnitude > 0.0001f ? hingeAxis.normalized : Vector3.up;

        if (hingePoint != null)
            hingeLocal = parent != null ? parent.InverseTransformPoint(hingePoint.position) : hingePoint.position;
        else
            hingeLocal = basePos;

        if (leaf.GetComponentInChildren<Collider>() == null)
            BuildCollider();

        if (startOpen)
        {
            open = true;
            t = 1f;
            Apply();
        }
    }

    void Update()
    {
        float target = open ? 1f : 0f;

        if (Mathf.Approximately(t, target))
            return;

        t = Mathf.MoveTowards(t, target, Time.deltaTime / Mathf.Max(0.05f, openSeconds));
        Apply();
    }

    private void Apply()
    {
        float e = Mathf.SmoothStep(0f, 1f, t);

        if (style == DoorStyle.Sliding)
        {
            leaf.localPosition = basePos + slideOffset * e;
            leaf.localRotation = baseRot;
            return;
        }

        Quaternion q = Quaternion.AngleAxis(openAngle * e, axis);
        leaf.localPosition = hingeLocal + q * (basePos - hingeLocal);
        leaf.localRotation = q * baseRot;
    }

    // Setzt den Zustand (Kommando vom Netzwerk bzw. Abgleich). Mit Ton, wenn er sich aendert.
    public void SetOpen(bool value)
    {
        if (open == value)
            return;

        open = value;
        AudioClip clip = value ? openSound : closeSound;

        if (clip != null)
            AudioSource.PlayClipAtPoint(clip, leaf.position, soundVolume);
    }

    public string GetPrompt()
    {
        if (coach != null && !open && coach.DoorsLocked)
            return Loc.T("coach.door.locked");

        return Loc.T(open ? "coach.door.close" : "coach.door.open");
    }

    public void Interact()
    {
        if (coach != null)
            coach.RequestDoor(index);
        else
            SetOpen(!open);
    }

    private void BuildCollider()
    {
        Renderer[] rs = leaf.GetComponentsInChildren<Renderer>();

        if (rs.Length == 0)
            return;

        Bounds b = rs[0].bounds;

        for (int i = 1; i < rs.Length; i++)
            b.Encapsulate(rs[i].bounds);

        BoxCollider box = leaf.gameObject.AddComponent<BoxCollider>();
        box.center = leaf.InverseTransformPoint(b.center);
        Vector3 ls = leaf.lossyScale;
        box.size = new Vector3(b.size.x / Mathf.Max(0.0001f, ls.x), b.size.y / Mathf.Max(0.0001f, ls.y), b.size.z / Mathf.Max(0.0001f, ls.z));
    }
}