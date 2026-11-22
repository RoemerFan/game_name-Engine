using UnityEngine;

// =====================================================================
//  TrainCrosshead: der KREUZKOPF einer Dampflok (rein Optik).
//
//  Das ist das Gleitstueck, das vorne zwischen Kolbenstange und Treibstange sitzt und nur gerade vor und
//  zurueck faehrt. Das Skript berechnet seine Position aus dem Kurbelzapfen des Treibrads (klassische
//  Schubkurbel): Die Treibstange hat feste Laenge, der Zapfen kreist - also schiebt es den Kreuzkopf vor
//  und zurueck.
//
//  Einstellungen:
//    Crank Pin   : der Kurbelzapfen (Kind des Treibrads, das mitdreht).
//    Rod Length  : Laenge der Treibstange (Zapfen bis Kreuzkopf). Groesser als der Kurbelradius, sonst gibt es
//                  keine Loesung (dann bleibt der Kreuzkopf stehen).
//    Line Height : Hoehe der Gleitbahn im Raum des Eltern-Objekts (meist Hoehe der Radachse).
//    Forward Sign: +1 = Kreuzkopf liegt VOR dem Rad (Lok schaut nach +Z), -1 = dahinter.
//
//  Das Objekt muss ein Kind des Lok-Koerpers sein (Eltern-Raum = Fahrzeugraum).
//
//  NEU - AUSGANGSLAGE-MODUS ("Use Rest Pose", empfohlen fuer eigene Modelle, gleiches Schema wie TrainCouplingRod):
//    Du legst den Kreuzkopf im Prefab in eine beliebige Raderstellung so hin, wie er dort zum Rad passt. Das Skript
//    rechnet Treibstangenlaenge und Fahrtrichtung selbst aus dieser Lage aus und verschiebt den Kreuzkopf dann nur
//    noch auf seiner Gleitbahn (Laengsrichtung der Lok), ohne ihn zu drehen. Du brauchst nur:
//      Crank Pin   : Anker am Kurbelzapfen des Treibrads (Kind des Rads, siehe AnchorToMesh)
//      Hole Anchor : Anker am Kreuzkopf, genau dort, wo die Treibstange angeschlossen ist (Kind des Kreuzkopfs)
//    Rod Length, Line Height, X Offset und Forward Sign werden dann nicht gebraucht (0 bei Rod Length = automatisch).
//    Die Treibstange selbst macht TrainSwingRod, die Kolbenstange haengst du als Kind unter den Kreuzkopf.
// =====================================================================
[DefaultExecutionOrder(10)]
public class TrainCrosshead : MonoBehaviour
{
    [Header("Ausgangslage-Modus (empfohlen)")]
    [Tooltip("An: Der Kreuzkopf bleibt in seiner Ausgangslage und wird nur auf der Gleitbahn verschoben. " +
             "Die Werte weiter unten (Rod Length ... Forward Sign) entfallen dann.")]
    public bool useRestPose = false;

    [Tooltip("Anker am Kreuzkopf, dort wo die Treibstange angeschlossen ist (Kind des Kreuzkopfs). " +
             "Leer = der Ursprung des Kreuzkopfs.")]
    public Transform holeAnchor;

    [Tooltip("Treibstangenlaenge in Metern. 0 = automatisch aus der Ausgangslage (Abstand Anker - Zapfen).")]
    public float restRodLength = 0f;

    [Header("Klassisch (ohne Ausgangslage-Modus)")]
    [Tooltip("Der Kurbelzapfen am Treibrad.")]
    public Transform crankPin;

    [Tooltip("Laenge der Treibstange in Metern.")]
    public float rodLength = 0.8f;

    [Tooltip("Hoehe der Gleitbahn (lokal im Eltern-Objekt).")]
    public float lineHeight = 0.3f;

    [Tooltip("Seitlicher Versatz zum Zapfen (lokal, X).")]
    public float xOffset = 0f;

    [Tooltip("+1 = vor dem Rad, -1 = hinter dem Rad.")]
    public float forwardSign = 1f;

    [Tooltip("Optional: leeres Kind-Objekt in der Mitte des Kreuzkopfs (Drehpunkt), falls der Ursprung des Modells " +
             "woanders sitzt. Dieser Punkt wird auf die berechnete Stelle gelegt.")]
    public Transform pivot;

    [Tooltip("An: Ohne eigenen Pivot gilt die Mitte des Modells (Mesh) als Drehpunkt.")]
    public bool useMeshCenter = false;

    private TrainCar car;
    private Transform carT;
    private bool restReady;
    private Vector3 restPosCar;          // Ausgangslage des Kreuzkopfs im Raum der Lok
    private Quaternion restRotCar;
    private Vector3 restHoleCar;         // Ausgangslage des Anschlussankers
    private float restLength;            // Treibstangenlaenge
    private float restSign;              // +1 = Kreuzkopf liegt vor dem Zapfen, -1 = dahinter

    private void Start()
    {
        if (!useRestPose || crankPin == null)
            return;

        car = GetComponentInParent<TrainCar>();

        if (car == null)
            return;

        carT = car.transform;
        restPosCar = carT.InverseTransformPoint(transform.position);
        restRotCar = Quaternion.Inverse(carT.rotation) * transform.rotation;

        Vector3 hole = carT.InverseTransformPoint(holeAnchor != null ? holeAnchor.position : transform.position);
        Vector3 pin = carT.InverseTransformPoint(crankPin.position);
        restHoleCar = hole;

        float dy = hole.y - pin.y;
        float dz = hole.z - pin.z;
        restLength = restRodLength > 0.001f ? restRodLength : Mathf.Sqrt(dy * dy + dz * dz);
        restSign = dz >= 0f ? 1f : -1f;
        restReady = true;
    }

    private void LateUpdate()
    {
        if (crankPin == null)
            return;

        if (useRestPose)
        {
            if (!restReady)
                return;

            // Aktuelle Lage des Zapfens im Raum der Lok. Der Anschlussanker bleibt auf seiner Hoehe und rutscht in Z
            // so, dass die Treibstange immer gleich lang ist.
            Vector3 pinNow = carT.InverseTransformPoint(crankPin.position);
            float h = restHoleCar.y - pinNow.y;
            float slideZ = Mathf.Sqrt(Mathf.Max(0f, restLength * restLength - h * h));
            float holeZ = pinNow.z + restSign * slideZ;

            Vector3 local = restPosCar + new Vector3(0f, 0f, holeZ - restHoleCar.z);
            transform.SetPositionAndRotation(carT.TransformPoint(local), carT.rotation * restRotCar);
            return;
        }

        Transform parent = transform.parent;
        Vector3 p = parent != null ? parent.InverseTransformPoint(crankPin.position) : crankPin.position;

        float dy = p.y - lineHeight;
        float dz = Mathf.Sqrt(Mathf.Max(0f, rodLength * rodLength - dy * dy));

        Vector3 target = new Vector3(p.x + xOffset, lineHeight, p.z + forwardSign * dz);
        transform.localPosition = target;

        // Pivot: Den gewaehlten Mittelpunkt statt des Ursprungs auf die berechnete Stelle legen.
        if (pivot != null || useMeshCenter)
        {
            Vector3 wanted = parent != null ? parent.TransformPoint(target) : target;
            PivotUtil.PlacePivot(transform, PivotUtil.PivotLocal(transform, pivot, useMeshCenter), wanted);
        }
    }
}