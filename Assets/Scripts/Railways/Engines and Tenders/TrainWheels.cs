using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  TrainWheels: laesst die Raeder eines Zuges (Lok oder Wagen) sich passend zur Geschwindigkeit drehen.
//
//  Das Skript liegt am Lok-/Wagen-Objekt (oder an einem Kind davon). Fehlt es im Prefab, wird es von
//  TrainCar automatisch ergaenzt - es findet dann die Raeder selbst.
//
//  SO FINDET ES DIE RAEDER (der Reihe nach, das Erste das etwas liefert, gilt):
//    1) "Wheel Pairs": Radpaare. Je Paar trägst du das LINKE und das RECHTE Rad ein, dazu optional je einen
//       Pivot-Punkt, den Radius und die Drehrichtung. Empfohlen fuer eigene Modelle.
//    2) "Wheels": eine lose Liste einzelner Raeder.
//    3) Beides leer: alle Kinder, deren Name mit einem Wort aus "Auto Find Prefixes" beginnt (z. B. "RadL0").
//
//  PIVOT (Drehpunkt): Liegt der Ursprung eines Rad-Objekts nicht in der Achse, eiert das Rad. Dagegen hilft:
//    - Im Radpaar einen "Pivot" eintragen: ein leeres Kind-Objekt, das du genau in die Radmitte schiebst. Das Rad
//      dreht dann um diesen Punkt (der Ursprung des Rads ist egal).
//    - Oder "Use Mesh Center" anhaken: die Mitte des Modells wird als Drehpunkt genommen.
//    Markierst du das Lok-Objekt, zeigen Gizmos in der Scene-Ansicht die Drehpunkte (gelbe Kugel) und die
//    Drehachse (Linie) jedes Rades - so siehst du sofort, ob alles stimmt.
//
//  DREHACHSE: "Axle" (Standard X = quer zur Fahrtrichtung, die Lok schaut nach +Z). "Axle Space" bestimmt, worin
//  diese Achse gemeint ist: im Raum des RADES (Wheel Local, wie bisher) oder im Raum der LOK (Car). Hat dein
//  Modell gedrehte Rad-Objekte (z. B. importiert mit 90 Grad), nimm "Car": dann ist es egal, wie das Rad
//  innen ausgerichtet ist. Dreht ein Rad falschherum, setze bei diesem Rad "Invert" (oder allgemein "Reverse").
//
//  Drehung: Winkel = zurueckgelegte Strecke / Radradius. Die Strecke kommt aus TrainCar.speed (wird im
//  Mehrspielermodus ohnehin an alle verteilt) - so drehen die Raeder bei allen Spielern gleich.
// =====================================================================
public class TrainWheels : MonoBehaviour
{
    // Ein Radpaar: links und rechts an derselben Achse.
    [System.Serializable]
    public class WheelPair
    {
        [Tooltip("Nur zur Orientierung im Inspector, z. B. 'Treibrad vorn'.")]
        public string label = "Radpaar";

        [Header("Linkes Rad")]
        public Transform left;
        [Tooltip("Optional: leeres Kind-Objekt in der Radmitte (Drehpunkt). Leer = siehe 'Use Mesh Center'.")]
        public Transform leftPivot;
        [Tooltip("Dreht dieses Rad falschherum? Dann haken setzen.")]
        public bool invertLeft = false;

        [Header("Rechtes Rad")]
        public Transform right;
        public Transform rightPivot;
        public bool invertRight = false;

        [Header("Paar")]
        [Tooltip("Radius dieses Paars in Metern. 0 = der allgemeine 'Wheel Radius' unten. " +
                 "Grosse Treibraeder und kleine Laufraeder drehen so mit passender Geschwindigkeit.")]
        public float radius = 0f;

        [Tooltip("Versatz des RECHTEN Rads in Grad. Bei einer Dampflok sitzt die rechte Kurbel 90 Grad versetzt zur linken, " +
                 "damit die Lok aus jeder Stellung anfahren kann. Nur noetig, wenn dein Modell das nicht schon so baut.")]
        public float rightPhaseDegrees = 0f;
    }

    // Ein einzelnes Rad, fertig vorbereitet.
    private class Entry
    {
        public Transform t;
        public Vector3 basePos;          // Ausgangslage im Eltern-Raum
        public Quaternion baseRot;
        public Vector3 pivotParent;      // Drehpunkt im Eltern-Raum
        public float radius;
        public float sign;
        public float phase;
    }

    [Header("Raeder")]
    [Tooltip("Radpaare (links + rechts). Hat Vorrang vor der losen Liste.")]
    [SerializeField] private WheelPair[] wheelPairs;

    [Tooltip("Lose Liste einzelner Raeder (nur benutzt, wenn keine Radpaare eingetragen sind).")]
    [SerializeField] private Transform[] wheels;

    [Tooltip("Namensanfaenge (durch Komma getrennt), an denen Raeder automatisch erkannt werden, wenn nichts eingetragen ist.")]
    [SerializeField] private string autoFindPrefixes = "Rad,Wheel";

    [Header("Drehung")]
    [Tooltip("Standard-Radius der Raeder in Metern (bestimmt, wie schnell sie sich bei einer Geschwindigkeit drehen).")]
    [SerializeField] private float wheelRadius = 0.3f;

    [Tooltip("Drehachse. Quer zur Fahrtrichtung = X.")]
    [SerializeField] private Vector3 axle = Vector3.right;

    public enum AxleSpace
    {
        WheelLocal,   // Achse im Raum des Rad-Objekts (wie bisher)
        Car           // Achse im Raum der Lok/des Wagens (unabhaengig von der Ausrichtung des Rad-Objekts)
    }

    [Tooltip("Worin die Achse gemeint ist. Bei Modellen mit gedrehten Rad-Objekten 'Car' waehlen.")]
    [SerializeField] private AxleSpace axleSpace = AxleSpace.WheelLocal;

    [Tooltip("Haken setzen, wenn ALLE Raeder rueckwaerts laufen.")]
    [SerializeField] private bool reverse = false;

    [Tooltip("An: Ohne eigenen Pivot dreht ein Rad um die Mitte seines Modells statt um seinen Ursprung. " +
             "Hilft, wenn der Ursprung nicht in der Radmitte sitzt. Ein eingetragener Pivot hat Vorrang.")]
    [SerializeField] private bool useMeshCenter = false;

    [Tooltip("Unter dieser Geschwindigkeit (m/s) stehen die Raeder still.")]
    [SerializeField] private float minSpeed = 0.01f;

    private TrainCar car;
    private readonly List<Entry> list = new List<Entry>();
    private float distance;   // gefahrene Strecke (Meter, vorzeichenbehaftet)

    // Fuer Skripte, die im Takt der Raeder laufen (z. B. TrainCouplingRod).
    public float Distance { get { return distance; } }
    public float DefaultRadius { get { return wheelRadius; } }
    public bool Reversed { get { return reverse; } }

    private void Start()
    {
        car = GetComponentInParent<TrainCar>();
        Collect();
    }

    // Vordere und hintere Radachse in Fahrtrichtung (z im Raum von "reference"), gemessen an den Raedern des Modells.
    // false, wenn keine Raeder gefunden wurden. Wird von TrainCar fuer "Measure Axles" benutzt.
    public bool GetWheelZRange(Transform reference, out float zMin, out float zMax)
    {
        zMin = float.MaxValue;
        zMax = float.MinValue;

        if (list.Count == 0)
        {
            if (car == null)
                car = GetComponentInParent<TrainCar>();

            Collect();
        }

        foreach (Entry e in list)
        {
            if (e.t == null || e.t.parent == null)
                continue;

            float z = reference.InverseTransformPoint(e.t.parent.TransformPoint(e.pivotParent)).z;
            zMin = Mathf.Min(zMin, z);
            zMax = Mathf.Max(zMax, z);
        }

        return zMax > zMin;
    }

    // Raeder einsammeln (Radpaare, lose Liste oder Namenssuche).
    private void Collect()
    {
        list.Clear();

        bool any = false;

        if (wheelPairs != null)
        {
            foreach (WheelPair p in wheelPairs)
            {
                if (p == null)
                    continue;

                Add(p.left, p.leftPivot, p.radius, p.invertLeft, 0f);
                Add(p.right, p.rightPivot, p.radius, p.invertRight, p.rightPhaseDegrees);
                any = any || p.left != null || p.right != null;
            }
        }

        if (any)
            return;

        if (wheels != null && wheels.Length > 0)
        {
            foreach (Transform w in wheels)
                Add(w, null, 0f, false, 0f);

            return;
        }

        string[] prefixes = autoFindPrefixes.Split(',');
        Transform root = car != null ? car.transform : transform;

        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t == root)
                continue;

            foreach (string raw in prefixes)
            {
                string p = raw.Trim();

                if (p.Length > 0 && t.name.StartsWith(p))
                {
                    Add(t, null, 0f, false, 0f);
                    break;
                }
            }
        }
    }

    private void Add(Transform w, Transform pivot, float radius, bool invert, float phase)
    {
        if (w == null)
            return;

        foreach (Entry e in list)
        {
            if (e.t == w)
                return;
        }

        Entry entry = new Entry();
        entry.t = w;
        entry.basePos = w.localPosition;
        entry.baseRot = w.localRotation;
        entry.radius = radius > 0.001f ? radius : wheelRadius;
        entry.sign = invert ? -1f : 1f;
        entry.phase = phase;

        // Drehpunkt im Eltern-Raum: Ausgangsposition + (Pivot im Rad-Raum, mitgedreht und skaliert).
        Vector3 pivotLocal = PivotUtil.PivotLocal(w, pivot, useMeshCenter);
        entry.pivotParent = entry.basePos + entry.baseRot * Vector3.Scale(pivotLocal, w.localScale);

        list.Add(entry);
    }

    // Drehachse eines Rads im Eltern-Raum des Rads.
    private Vector3 AxisInParent(Entry e)
    {
        Vector3 a = axle.sqrMagnitude > 0.0001f ? axle.normalized : Vector3.right;

        if (axleSpace == AxleSpace.WheelLocal)
            return e.baseRot * a;

        Transform carT = car != null ? car.transform : transform;
        Vector3 world = carT.TransformDirection(a);
        return e.t.parent != null ? e.t.parent.InverseTransformDirection(world) : world;
    }

    private void Update()
    {
        if (car == null || list.Count == 0)
            return;

        float speed = car.speed;

        if (Mathf.Abs(speed) >= minSpeed)
            distance += speed * Time.deltaTime;

        float dir = reverse ? -1f : 1f;

        for (int i = 0; i < list.Count; i++)
        {
            Entry e = list[i];

            if (e.t == null)
                continue;

            // Strecke / Radius = Bogenmass, dann in Grad.
            float angle = distance / Mathf.Max(0.01f, e.radius) * Mathf.Rad2Deg * dir * e.sign + e.phase;
            angle = Mathf.Repeat(angle, 360f);

            Quaternion spin = Quaternion.AngleAxis(angle, AxisInParent(e).normalized);

            // Um den Pivot drehen: Rotation und Position gemeinsam (so eiert ein versetzter Ursprung nicht).
            e.t.localRotation = spin * e.baseRot;
            e.t.localPosition = e.pivotParent + spin * (e.basePos - e.pivotParent);
        }
    }

    // ---------- Hilfe in der Scene-Ansicht ----------

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        TrainCar c = GetComponentInParent<TrainCar>();
        Transform carT = c != null ? c.transform : transform;
        Vector3 a = axle.sqrMagnitude > 0.0001f ? axle.normalized : Vector3.right;

        if (wheelPairs != null)
        {
            foreach (WheelPair p in wheelPairs)
            {
                if (p == null)
                    continue;

                DrawWheelGizmo(p.left, p.leftPivot, carT, a);
                DrawWheelGizmo(p.right, p.rightPivot, carT, a);
            }
        }

        if (wheels != null)
        {
            foreach (Transform w in wheels)
                DrawWheelGizmo(w, null, carT, a);
        }
    }

    private void DrawWheelGizmo(Transform w, Transform pivot, Transform carT, Vector3 a)
    {
        if (w == null)
            return;

        Vector3 pw = w.TransformPoint(PivotUtil.PivotLocal(w, pivot, useMeshCenter));
        Vector3 axisWorld = axleSpace == AxleSpace.Car ? carT.TransformDirection(a) : w.TransformDirection(a);

        Gizmos.color = Color.yellow;
        Gizmos.DrawSphere(pw, 0.04f);
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(pw - axisWorld * 0.3f, pw + axisWorld * 0.3f);
    }
#endif
}