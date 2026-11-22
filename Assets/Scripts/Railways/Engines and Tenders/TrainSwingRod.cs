using UnityEngine;

// =====================================================================
//  TrainSwingRod: die TREIBSTANGE einer Dampflok (rein Optik, gleiches Schema wie TrainCouplingRod).
//
//  Die Treibstange verbindet den Kreuzkopf (vorn, bewegt sich nur gerade vor und zurueck) mit dem Kurbelzapfen des
//  Treibrads (kreist). Sie schwenkt dabei auf und ab. Dieses Skript haelt die Stange in ihrer Ausgangslage und
//  dreht/verschiebt sie nur so, dass ihre beiden Enden immer an den beiden Ankern bleiben.
//
//  EINRICHTUNG:
//    1) Treibstange im Prefab so hinlegen, wie sie in irgendeiner Raderstellung zwischen Kreuzkopf und Zapfen sitzt
//       (Ausgangslage). Sie darf ein Kind des Lok-Koerpers sein oder woanders haengen (Ausrichtung wird im Raum der Lok
//       gesetzt). KEIN TrainRodLink mehr an der Stange.
//    2) Dieses Skript an die Stange haengen.
//    3) "Crank Pin Anchor": derselbe Anker wie bei der Kuppelstange/beim Kreuzkopf (Kind des Treibrads, siehe AnchorToMesh).
//    4) "Crosshead Anchor": der Anker am Kreuzkopf, dort wo die Treibstange angeschlossen ist (derselbe wie "Hole Anchor"
//       am TrainCrosshead, ein Kind des Kreuzkopfs - er bewegt sich also mit ihm).
//    5) Die Stange liegt im Modell bevorzugt entlang Z oder jede andere Richtung - es zaehlt nur ihre Lage zwischen den
//       Ankern in der Ausgangslage. Die Anker muessen auf derselben Seitenhoehe (X) liegen.
// =====================================================================
[DefaultExecutionOrder(20)]   // nach TrainCrosshead
public class TrainSwingRod : MonoBehaviour
{
    [Tooltip("Anker am Kurbelzapfen des Treibrads (Kind des Rads).")]
    [SerializeField] private Transform crankPinAnchor;

    [Tooltip("Anker am Kreuzkopf, dort wo die Treibstange anschliesst (Kind des Kreuzkopfs).")]
    [SerializeField] private Transform crossheadAnchor;

    private TrainCar car;
    private Transform carT;
    private Vector3 restPosCar;
    private Quaternion restRotCar;
    private Vector3 restHeadCar;     // Lage des Kreuzkopf-Ankers in der Ausgangslage
    private Vector3 restDir;         // Richtung Kreuzkopf -> Zapfen in der Ausgangslage (nur Y/Z)
    private bool ready;

    private void Start()
    {
        car = GetComponentInParent<TrainCar>();

        if (car == null || crankPinAnchor == null || crossheadAnchor == null)
            return;

        carT = car.transform;
        restPosCar = carT.InverseTransformPoint(transform.position);
        restRotCar = Quaternion.Inverse(carT.rotation) * transform.rotation;
        restHeadCar = carT.InverseTransformPoint(crossheadAnchor.position);

        Vector3 pin = carT.InverseTransformPoint(crankPinAnchor.position);
        restDir = FlatDir(pin - restHeadCar);
        ready = restDir.sqrMagnitude > 0.000001f;
    }

    // Nur die Y/Z-Anteile (die Stange schwenkt in der Seitenebene der Lok).
    private static Vector3 FlatDir(Vector3 v)
    {
        return new Vector3(0f, v.y, v.z);
    }

    private void LateUpdate()
    {
        if (!ready)
            return;

        Vector3 head = carT.InverseTransformPoint(crossheadAnchor.position);
        Vector3 pin = carT.InverseTransformPoint(crankPinAnchor.position);
        Vector3 dir = FlatDir(pin - head);

        if (dir.sqrMagnitude < 0.000001f)
            return;

        // Drehung der Stange gegenueber der Ausgangslage (Achse = Quer-Achse der Lok).
        Quaternion swing = Quaternion.FromToRotation(restDir, dir);

        // Stange so setzen, dass der Kreuzkopf-Anker wieder auf ihrem Ende sitzt.
        Vector3 local = head + swing * (restPosCar - restHeadCar);
        transform.SetPositionAndRotation(carT.TransformPoint(local), carT.rotation * (swing * restRotCar));
    }
}