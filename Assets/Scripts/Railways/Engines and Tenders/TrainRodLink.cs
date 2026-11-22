using UnityEngine;

// =====================================================================
//  TrainRodLink: eine Stange, die zwei bewegte Punkte verbindet (rein Optik).
//
//  Typische Verwendung an einer Dampflok:
//    KUPPELSTANGE : Punkt A = Kurbelzapfen am ersten Rad, Punkt B = Kurbelzapfen am letzten Rad.
//                   Die Zapfen liegen gleich weit aussen, die Stange bleibt waagrecht und kreist mit.
//    TREIBSTANGE  : Punkt A = Kreuzkopf (TrainCrosshead), Punkt B = Kurbelzapfen des Treibrads.
//    KOLBENSTANGE : Punkt A = Zylinder (fester Punkt), Punkt B = Kreuzkopf, mit "Stretch" an.
//
//  Das Stangen-Objekt wird jedes Bild in die Mitte zwischen A und B gesetzt und so gedreht, dass seine
//  lokale Z-Achse von A nach B zeigt. Das Stangenmodell soll daher entlang Z liegen.
//
//  Stretch: Ist es an, wird die Stange in Z-Richtung auf die Laenge A-B gestreckt (praktisch fuer einfache
//  Quader). Bei eigenen Modellen besser aus lassen (sonst verzerrt es das Mesh).
// =====================================================================
[DefaultExecutionOrder(20)]   // nach TrainCrosshead, damit die Stange dessen aktuelle Lage nimmt
public class TrainRodLink : MonoBehaviour
{
    public enum ModelAxis
    {
        Z,   // Stange liegt im Modell entlang Z (wie die Platzhalter)
        X,   // Stange liegt im Modell entlang X
        Y    // Stange liegt im Modell entlang Y (z. B. ein stehender Zylinder)
    }

    [Tooltip("Anfangspunkt der Stange.")]
    public Transform pointA;

    [Tooltip("Endpunkt der Stange.")]
    public Transform pointB;

    [Tooltip("Versatz zur Mitte (im Raum des Eltern-Objekts), z.B. ein Stueck nach aussen, damit die Stange " +
             "nicht im Rad steckt.")]
    public Vector3 localOffset = Vector3.zero;

    [Header("Pivot (Drehpunkt)")]
    [Tooltip("Optional: leeres Kind-Objekt in der MITTE der Stange. Sitzt der Ursprung deines Modells nicht in der Mitte, " +
             "schiebe dieses Objekt dorthin: Die Stange wird dann so gesetzt, dass dieser Punkt zwischen A und B liegt.")]
    public Transform pivot;

    [Tooltip("An: Ohne eigenen Pivot gilt die Mitte des Modells (Mesh) als Mitte der Stange.")]
    public bool useMeshCenter = false;

    [Header("Ausrichtung des Modells")]
    [Tooltip("Entlang welcher Achse liegt DEIN Stangenmodell? Steht die Stange im Spiel quer oder senkrecht, " +
             "waehle hier die Achse, in der sie im Modell lang ist (X oder Y). Die Stange wird dann passend gedreht.")]
    public ModelAxis modelAxis = ModelAxis.Z;

    [Tooltip("Dreht die Stange zusaetzlich um ihre Laengsachse (Grad), falls sie nach dem Ausrichten gekippt aussieht, " +
             "z. B. 90.")]
    public float rollDegrees = 0f;

    [Header("Form")]
    [Tooltip("An: Stange wird in Z auf die Laenge A-B gestreckt.")]
    public bool stretch = false;

    [Tooltip("Zusaetzliche Laenge (Meter) bei Stretch, damit die Enden ueber die Zapfen ragen.")]
    public float stretchPadding = 0.08f;

    private void LateUpdate()
    {
        if (pointA == null || pointB == null)
            return;

        Vector3 a = pointA.position;
        Vector3 b = pointB.position;
        Vector3 dir = b - a;
        float dist = dir.magnitude;

        Transform parent = transform.parent;
        Vector3 offset = parent != null ? parent.TransformVector(localOffset) : localOffset;
        Vector3 up = parent != null ? parent.up : Vector3.up;

        Vector3 wanted = (a + b) * 0.5f + offset;
        transform.position = wanted;

        if (dist > 0.0001f)
        {
            // Zuerst Z auf A-B ausrichten, dann die Modellachse (X/Y) auf Z abbilden und evtl. rollen.
            Quaternion look = Quaternion.LookRotation(dir / dist, up);
            Quaternion fix = Quaternion.identity;

            if (modelAxis == ModelAxis.X)
                fix = Quaternion.Euler(0f, -90f, 0f);
            else if (modelAxis == ModelAxis.Y)
                fix = Quaternion.Euler(90f, 0f, 0f);

            // Rollen um die Modell-Laengsachse: vor der Achsenkorrektur um Z drehen.
            transform.rotation = look * Quaternion.Euler(0f, 0f, rollDegrees) * fix;
        }

        if (stretch)
        {
            Vector3 s = transform.localScale;
            float len = dist + stretchPadding;

            if (modelAxis == ModelAxis.X)
                s.x = len;
            else if (modelAxis == ModelAxis.Y)
                s.y = len;
            else
                s.z = len;

            transform.localScale = s;
        }

        // Pivot: Den gewaehlten Mittelpunkt (statt des Ursprungs) auf die Mitte zwischen A und B legen.
        if (pivot != null || useMeshCenter)
            PivotUtil.PlacePivot(transform, PivotUtil.PivotLocal(transform, pivot, useMeshCenter), wanted);
    }
}