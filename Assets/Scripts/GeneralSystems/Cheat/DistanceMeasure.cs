using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// =====================================================================
//  DistanceMeasure: ein kleines Mess-Werkzeug fuer die Scene-Ansicht (nur zum Entwickeln, im Spiel unsichtbar).
//
//  SO BENUTZT DU ES:
//    1) Leeres Objekt anlegen, Skript "DistanceMeasure" anhaengen.
//    2) Zwei Objekte als "Point A" und "Point B" einsetzen (z. B. zwei leere Hilfsobjekte, die du auf die Radmitte
//       und den Kurbelzapfen schiebst - oder die Raeder selbst).
//    3) In der Scene-Ansicht (Gizmos muessen an sein) siehst du eine Linie mit dem Abstand in METERN (Welt) und den
//       Abstand pro Achse. Mit "Space Reference" (z. B. das Lok-Objekt) bekommst du die Achsenwerte im Raum der Lok
//       (X = quer, Y = hoch, Z = laengs), unabhaengig von einer Drehung im Szenenaufbau.
//    Zusaetzlich: Rechtsklick auf das Skript > "Abstand in die Konsole schreiben".
// =====================================================================
public class DistanceMeasure : MonoBehaviour
{
    [SerializeField] private Transform pointA;
    [SerializeField] private Transform pointB;

    [Tooltip("Optional: Achsenwerte im Raum dieses Objekts (z. B. die Lok) statt im Weltraum.")]
    [SerializeField] private Transform spaceReference;

    // Zusammenfassung als Text (Welt-Abstand in m und Achsenwerte).
    public string Describe()
    {
        if (pointA == null || pointB == null)
            return "";

        Vector3 d = pointB.position - pointA.position;
        Vector3 axes = spaceReference != null ? spaceReference.InverseTransformVector(d) : d;

        return string.Format("{0:0.000} m\nX {1:0.000}  Y {2:0.000}  Z {3:0.000}", d.magnitude, axes.x, axes.y, axes.z);
    }

    [ContextMenu("Abstand in die Konsole schreiben")]
    private void LogDistance()
    {
        Debug.Log("DistanceMeasure: " + Describe().Replace("\n", " | "), this);
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (pointA == null || pointB == null)
            return;

        Gizmos.color = Color.magenta;
        Gizmos.DrawLine(pointA.position, pointB.position);
        Gizmos.DrawSphere(pointA.position, 0.01f);
        Gizmos.DrawSphere(pointB.position, 0.01f);

        Handles.Label((pointA.position + pointB.position) * 0.5f, Describe());
    }
#endif
}