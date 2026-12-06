using UnityEngine;

// Dreht ein Objekt gleichmaessig um eine eigene Achse (z. B. die Fluegel einer Windmuehle).
// Wird vom VillageSystem an die Muehlenfluegel gehaengt; kann auch auf eigene Modelle gelegt werden.
public class SpinPart : MonoBehaviour
{
    [Tooltip("Drehachse im Raum des Objekts (Z = Blickrichtung der Muehle).")]
    public Vector3 axis = Vector3.forward;

    [Tooltip("Grad pro Sekunde.")]
    public float degreesPerSecond = 25f;

    private void Update()
    {
        transform.Rotate(axis, degreesPerSecond * Time.deltaTime, Space.Self);
    }
}