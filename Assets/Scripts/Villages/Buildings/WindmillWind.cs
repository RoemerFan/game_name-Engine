using UnityEngine;

// =====================================================================
//  WindmillWind: Kopf einer Windmuehle, der dem Wind folgt.
//
//  Liegt auf dem drehbaren "Kopf" der Muehle (Kappe + Fluegel). Das Skript
//   - dreht den Kopf langsam so, dass die Fluegel in den Wind schauen (der Wind kommt vom SkyController),
//   - dreht die Fluegel (Objekt "Rotor") umso schneller, je staerker der Wind weht; bei Flaute stehen sie still,
//   - beschleunigt und bremst weich (Traegheit).
//  Wind-Staerke 1 entspricht dem Standardwert des SkyControllers (0,01); der Wind schwankt dort im Lauf des Tages.
//
//  Eigenes Modell: Dieses Skript auf den drehbaren Teil legen und "Rotor" auf den Teil mit den Fluegeln setzen
//  (die Fluegel drehen sich um die lokale Z-Achse des Rotors; +Z des Kopfes zeigt in den Wind).
// =====================================================================
public class WindmillWind : MonoBehaviour
{
    [Tooltip("Das Objekt mit den Fluegeln. Es dreht sich um seine lokale Z-Achse.")]
    public Transform rotor;

    [Tooltip("Optional: Die Wellen-Windmuehle. Ist eine Welle angeschlossen, drehen sich die Fluegel passend zur Wellendrehzahl " +
             "(mit Last langsamer), sonst nach der Windstaerke.")]
    public ShaftWindmill shaftLink;

    [Tooltip("So schnell dreht sich der Kopf in den Wind (Grad pro Sekunde).")]
    public float headTurnSpeed = 6f;

    [Tooltip("Fluegeldrehung (Grad pro Sekunde) bei Windstaerke 1.")]
    public float degreesPerWindUnit = 35f;

    [Tooltip("Schnellste Fluegeldrehung (Grad pro Sekunde).")]
    public float maxDegrees = 110f;

    [Tooltip("Unter dieser Windstaerke stehen die Fluegel still (Flaute).")]
    public float calmBelow = 0.15f;

    [Tooltip("Wie traege die Fluegel anlaufen/auslaufen (kleiner = traeger).")]
    public float inertia = 0.5f;

    private float spin;

    private void Update()
    {
        // Wind: Richtung (Grad, wohin er weht) und Staerke vom SkyController.
        float angle = 30f;
        float strength = 1f;

        SkyController sky = SkyController.Instance;

        if (sky != null)
        {
            angle = sky.WindAngle;
            strength = sky.WindSpeed / 0.01f;
        }

        float rad = angle * Mathf.Deg2Rad;
        Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));   // x = Welt-X, y = Welt-Z (wie bei den Pflanzen)

        // Die Fluegel schauen gegen den Wind: +Z des Kopfes zeigt entgegen der Windrichtung.
        float targetYaw = Mathf.Atan2(-dir.x, -dir.y) * Mathf.Rad2Deg;
        float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y, targetYaw, headTurnSpeed * Time.deltaTime);
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        // Fluegeldrehung
        float target = strength < calmBelow ? 0f : Mathf.Min(maxDegrees, strength * degreesPerWindUnit);

        // Ist eine Welle angeschlossen, bestimmt ihre Drehzahl das Tempo der Fluegel (mit Last drehen sie langsamer).
        if (shaftLink != null && shaftLink.IsConnected)
            target = Mathf.Min(maxDegrees, shaftLink.Rpm / Mathf.Max(1f, shaftLink.RatedRpm) * degreesPerWindUnit * 1.5f);
        spin = Mathf.Lerp(spin, target, 1f - Mathf.Exp(-inertia * Time.deltaTime));

        if (rotor != null && spin > 0.01f)
            rotor.Rotate(Vector3.forward, spin * Time.deltaTime, Space.Self);
    }
}