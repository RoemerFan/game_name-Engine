using UnityEngine;

// =====================================================================
//  TrainBogie: ein DREHGESTELL fuer Lok oder Wagen (rein Optik, keine Physik).
//
//  Was ein Drehgestell macht: Es ist eine Achsgruppe (z. B. zwei Achsen mit vier Raedern), die sich in Kurven
//  unter dem Fahrzeug dreht, damit auch ein langes Fahrzeug enge Kurven schafft, ohne dass Achsen ueber das Gleis
//  ragen. Der Aufbau (Wagenkasten, Kessel) liegt auf den beiden Drehzapfen.
//
//  EINRICHTUNG:
//    1) Alle Raeder, Achsen und Federn EINES Drehgestells kommen in ein gemeinsames Eltern-Objekt (z. B. "DrehgestellVorn").
//       Dessen Ursprung soll im DREHZAPFEN liegen (Mitte des Drehgestells, um den es sich dreht), oder trage unten
//       "Pivot" ein.
//    2) An dieses Eltern-Objekt das Skript TrainBogie haengen.
//    3) Am Fahrzeug (TrainCar) "Wheel Base" auf den Abstand der beiden Drehzapfen setzen (vorn zu hinten). Der Wagenkasten
//       liegt dann genau auf den beiden Drehzapfen.
//    4) Im Drehgestell bleiben die Raeder ganz normal in TrainWheels (Wheel Pairs).
//
//  Die Lage des Drehgestells wird jedes Bild aus dem Gleis berechnet (Querversatz und Drehung um die Hochachse).
//  Der Wagenkasten wird dabei nicht angefasst.
//
//  LOKS: Ein Laufgestell vorn (Fuehrungsraeder) ist ein Drehgestell. Die fest gekuppelten Treibraeder kannst du auch als
//  ein einziges Drehgestell mittig einstellen, dann stimmt die Drehung. Je laenger der feste Radstand, desto weiter muss
//  der engste Kurvenradius sein (TrackManager > Min Curve Radius).
// =====================================================================
[DefaultExecutionOrder(5)]
public class TrainBogie : MonoBehaviour
{
    [Tooltip("Optional: Punkt, um den sich das Drehgestell dreht (Drehzapfen). Leer = der Ursprung dieses Objekts.")]
    [SerializeField] private Transform pivot;

    [Tooltip("Hoechste Drehung des Drehgestells gegenueber dem Fahrzeug in Grad (Sicherheitsgrenze).")]
    [SerializeField] private float maxYaw = 35f;

    [Tooltip("Hoechster Querversatz zum Fahrzeug in Metern (Sicherheitsgrenze).")]
    [SerializeField] private float maxLateral = 0.5f;

    // Drehzapfen in Weltkoordinaten (fuer TrainCar > Measure Axles).
    public Vector3 PivotPosition { get { return pivot != null ? pivot.position : transform.position; } }

    private TrainCar car;
    private Transform carT;
    private Vector3 restPosCar;      // Ausgangslage im Raum des Fahrzeugs
    private Quaternion restRotCar;
    private Vector3 pivotCar;        // Drehzapfen im Raum des Fahrzeugs
    private bool ready;

    private void Start()
    {
        car = GetComponentInParent<TrainCar>();

        if (car == null)
            return;

        carT = car.transform;
        restPosCar = carT.InverseTransformPoint(transform.position);
        restRotCar = Quaternion.Inverse(carT.rotation) * transform.rotation;
        pivotCar = carT.InverseTransformPoint(pivot != null ? pivot.position : transform.position);
        ready = true;
    }

    private void LateUpdate()
    {
        if (!ready)
            return;

        TrackManager tm = TrackManager.Instance;

        if (tm == null || tm.Network == null)
            return;

        // Gleis-Punkt unter dem Drehzapfen: vom Fahrzeugmittelpunkt aus um dessen Laengsabstand verschieben.
        TrackPos p = car.pos;
        Vector3 tp, tf;

        if (!tm.Network.Move(ref p, pivotCar.z - car.AxleCenterZ) || !tm.Network.Pose(p, out tp, out tf))
            return;

        float lateral = Vector3.Dot(tp - carT.position, carT.right) - pivotCar.x;

        Vector3 fwdCar = Vector3.ProjectOnPlane(carT.forward, carT.up);
        Vector3 fwdTrack = Vector3.ProjectOnPlane(tf, carT.up);
        float yaw = fwdTrack.sqrMagnitude > 0.0001f ? Vector3.SignedAngle(fwdCar, fwdTrack, carT.up) : 0f;

        lateral = Mathf.Clamp(lateral, -maxLateral, maxLateral);
        yaw = Mathf.Clamp(yaw, -maxYaw, maxYaw);

        Quaternion r = Quaternion.AngleAxis(yaw, carT.up);

        Vector3 pivotWorld = carT.TransformPoint(pivotCar);
        Vector3 restWorld = carT.TransformPoint(restPosCar);
        Quaternion restRotWorld = carT.rotation * restRotCar;

        transform.SetPositionAndRotation(pivotWorld + carT.right * lateral + r * (restWorld - pivotWorld), r * restRotWorld);
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Vector3 pv = pivot != null ? pivot.position : transform.position;
        Gizmos.color = Color.green;
        Gizmos.DrawSphere(pv, 0.05f);
        Gizmos.DrawLine(pv, pv + Vector3.up * 0.4f);
    }
#endif
}