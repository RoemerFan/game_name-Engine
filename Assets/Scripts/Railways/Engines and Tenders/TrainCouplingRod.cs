using UnityEngine;

// =====================================================================
//  TrainCouplingRod: die KUPPELSTANGE, die sich im Kreis verschiebt (rein Optik, ohne Punkte A/B).
//
//  Eine Kuppelstange verbindet die Kurbelzapfen mehrerer Raeder. Sie dreht sich NICHT, sondern bleibt immer
//  waagrecht und wandert dabei auf einem Kreis (so gross wie der Abstand des Zapfens zur Radmitte). Genau das
//  macht dieses Skript: Die Stange bleibt in ihrer Ausgangslage (so, wie du sie im Prefab hingelegt hast) und
//  bekommt je nach gefahrener Strecke einen Kreis-Versatz. Sie braucht deshalb keine Zapfen-Objekte und kann
//  nicht "wild" werden.
//
//  EINRICHTUNG:
//    1) Stange im Prefab dort hinlegen, wo sie in einer beliebigen Raderstellung sitzt (Ausgangslage).
//    2) Dieses Skript an die Stange haengen. Am besten ist sie ein Kind des Lok-Koerpers. Sie darf auch woanders
//       haengen: Das Skript setzt Lage UND Ausrichtung selbst im Raum der Lok, ein drehendes Eltern-Objekt
//       (z. B. ein Rad) dreht die Stange also nicht mit.
//       WICHTIG: An der Stange darf KEIN TrainRodLink mehr haengen (der dreht sie).
//    3) "Crank Radius": Abstand Kurbelzapfen - Radmitte in Metern (meist 0,1 bis 0,3).
//    4) "Start Angle Degrees": Wo steht der Zapfen in der Ausgangslage, gesehen von der Seite (Lok schaut nach +Z)?
//         0 = oben, 90 = vorn (Richtung Lok-Front), 180 = unten, 270 = hinten.
//       Die rechte Seite sitzt bei einer Dampflok meist 90 Grad versetzt (z. B. links 0, rechts 90 oder 270).
//    5) "Wheel Radius" muss der Radius der gekuppelten Raeder sein (0 = Wert aus TrainWheels). Die Raeder, die
//       die Stange verbindet, muessen alle denselben Radius haben.
//    Faellt die Stange im Takt falsch herum (Kreis laeuft rueckwaerts), setze "Reverse".
//
//  AM GENAUESTEN: "Crank Pin" (Kurbelzapfen-Anker) eintragen. Das ist ein leeres Objekt, das KIND eines gekuppelten
//  Rads ist und genau dort sitzt, wo der Zapfen am Rad ist (also ausserhalb der Radmitte). Die Stange macht dann
//  exakt dieselbe Bewegung wie dieser Anker, nur ohne dessen Drehung. Damit ist sie immer synchron zum Rad, und
//  "Crank Radius", "Start Angle", "Wheel Radius" und "Reverse" werden nicht gebraucht. Ohne Anker rechnet das Skript
//  die Kreisbewegung aus der gefahrenen Strecke.
//
//  Das Skript nimmt sonst die gefahrene Strecke von TrainWheels (so laeuft es im Gleichklang mit den Raedern).
// =====================================================================
public class TrainCouplingRod : MonoBehaviour
{
    [Header("Genau: dem Zapfen folgen")]
    [Tooltip("Kurbelzapfen-Anker: leeres Objekt, Kind eines gekuppelten Rads, genau am Zapfen. Wenn gesetzt, folgt die " +
             "Stange exakt dessen Bewegung (alle Werte darunter entfallen).")]
    [SerializeField] private Transform crankPin;

    [Header("Ohne Anker: Kreis berechnen")]
    [Tooltip("Abstand des Kurbelzapfens von der Radmitte in Einheiten der Lok (= Radius des Kreises, auf dem die Stange wandert).")]
    [SerializeField] private float crankRadius = 0.15f;

    [Tooltip("Wo steht der Zapfen in der Ausgangslage? Seitenansicht, Lok schaut nach +Z: 0 = oben, 90 = vorn, " +
             "180 = unten, 270 = hinten.")]
    [SerializeField] private float startAngleDegrees = 0f;

    [Tooltip("Radius der gekuppelten Raeder in Metern. 0 = Wert aus TrainWheels. Muss zu den Raedern passen.")]
    [SerializeField] private float wheelRadius = 0f;

    [Tooltip("Haken setzen, wenn die Stange rueckwaerts im Kreis laeuft.")]
    [SerializeField] private bool reverse = false;

    [Tooltip("Optional: das TrainWheels der Lok. Leer = wird automatisch gesucht.")]
    [SerializeField] private TrainWheels wheels;

    private TrainCar car;
    private Transform carT;
    private Vector3 restCarPos;        // Ausgangslage im Raum der Lok
    private Quaternion restCarRot;     // Ausgangs-Ausrichtung im Raum der Lok
    private Vector3 restPinCar;        // Ausgangslage des Zapfen-Ankers im Raum der Lok
    private float ownDistance;   // eigene Strecke, falls kein TrainWheels da ist

    private void Start()
    {
        car = GetComponentInParent<TrainCar>();

        if (car != null)
        {
            carT = car.transform;
            restCarPos = carT.InverseTransformPoint(transform.position);
            restCarRot = Quaternion.Inverse(carT.rotation) * transform.rotation;

            if (crankPin != null)
                restPinCar = carT.InverseTransformPoint(crankPin.position);
        }

        if (GetComponent<TrainRodLink>() != null)
            Debug.LogWarning("TrainCouplingRod an " + name + ": Es haengt noch ein TrainRodLink daran, das die Stange dreht. " +
                             "Bitte entfernen.", this);

        if (wheels == null && car != null)
            wheels = car.GetComponentInChildren<TrainWheels>(true);
    }

    private void LateUpdate()
    {
        if (car == null)
            return;

        // Genaue Variante: Verschiebung des Ankers seit dem Start uebernehmen (ohne dessen Drehung).
        if (crankPin != null)
        {
            Vector3 delta = carT.InverseTransformPoint(crankPin.position) - restPinCar;
            transform.SetPositionAndRotation(carT.TransformPoint(restCarPos + delta), carT.rotation * restCarRot);
            return;
        }

        float distance;
        float radius = wheelRadius;

        if (wheels != null)
        {
            distance = wheels.Distance;

            if (radius <= 0.001f)
                radius = wheels.DefaultRadius;
        }
        else
        {
            ownDistance += car.speed * Time.deltaTime;
            distance = ownDistance;
        }

        if (radius <= 0.001f)
            radius = 0.3f;

        float dir = reverse ? -1f : 1f;
        float a = distance / radius * dir;
        float phi = startAngleDegrees * Mathf.Deg2Rad;

        // Zapfenlage relativ zur Radmitte: (y = cos, z = sin), Winkel von oben nach vorn. Die Stange bekommt nur
        // die Aenderung gegenueber der Ausgangslage.
        float dy = Mathf.Cos(a + phi) - Mathf.Cos(phi);
        float dz = Mathf.Sin(a + phi) - Mathf.Sin(phi);

        // Lage und Ausrichtung im Raum der Lok setzen: Die Stange bleibt immer gleich ausgerichtet, nur der Ort kreist.
        Vector3 local = restCarPos + new Vector3(0f, dy, dz) * crankRadius;
        transform.SetPositionAndRotation(carT.TransformPoint(local), carT.rotation * restCarRot);
    }
}