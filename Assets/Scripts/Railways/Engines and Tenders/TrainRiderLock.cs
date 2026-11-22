using UnityEngine;

// =====================================================================
//  TrainRiderLock: "Festhalten" auf einem Fahrzeug (Lok oder Wagen).
//
//  Steht der Spieler im Mitfahr-Bereich des Fahrzeugs (TrainCar > Rider Offset / Rider Half Extents), kann er mit
//  einer Taste JEDERZEIT das Festhalten ein- und ausschalten, auch mitten in der Fahrt. Solange es an ist, kommt er
//  nicht mehr aus diesem Bereich heraus (seitlich und vorn/hinten), er kann also nicht versehentlich herunterfallen.
//  Springen bleibt moeglich. Ob der Spieler im Bereich steht, prueft das Skript selbst jedes Bild (nicht erst beim
//  Aufsteigen), die Taste reagiert also immer.
//
//  Das Skript wird vom TrainCar automatisch angelegt. Willst du Taste oder Abstand aendern, haengst du es selbst in
//  das Prefab des Fahrzeugs (dann wird kein zweites angelegt).
//
//  Nur der eigene Spieler wird festgehalten (Mitspieler steuern sich selbst).
// =====================================================================
[DefaultExecutionOrder(10)]   // nach dem Mitnehmen der Mitfahrer im TrainCar
public class TrainRiderLock : MonoBehaviour
{
    [Tooltip("Taste zum Festhalten / Loslassen.")]
    [SerializeField] private KeyCode holdKey = KeyCode.C;

    [Tooltip("Abstand zum Rand des Mitfahr-Bereichs (Meter), den der Spieler einhaelt. Etwa die Breite des Spielers.")]
    [SerializeField] private float edgeMargin = 0.35f;

    [Tooltip("An: Das Festhalten endet von selbst, sobald der Spieler den Bereich verlaesst (z. B. Teleport).")]
    [SerializeField] private bool releaseWhenOffBoard = true;

    [Tooltip("An: Der Tastenhinweis steht dauerhaft unten im Bild, solange man im Bereich ist.")]
    [SerializeField] private bool alwaysShowHint = true;

    [Tooltip("Toleranz (Meter) am Rand des Bereichs, damit man nicht durch kleine Schwankungen herausfaellt.")]
    [SerializeField] private float zoneTolerance = 0.3f;

    private TrainCar car;
    private FirstPersonController player;
    private float nextFind;
    private bool locked;
    private bool inZone;

    public bool Locked { get { return locked; } }

    private void Awake()
    {
        car = GetComponent<TrainCar>();

        if (car == null)
            car = GetComponentInParent<TrainCar>();
    }

    // Eigenen Spieler suchen (nur gelegentlich, nicht jedes Bild).
    private FirstPersonController FindPlayer()
    {
        if (player == null && Time.unscaledTime >= nextFind)
        {
            nextFind = Time.unscaledTime + 1f;
            player = FindObjectOfType<FirstPersonController>();
        }

        return player;
    }

    // Steht der Spieler im Mitfahr-Bereich des Fahrzeugs? Eigene Pruefung per Geometrie, jedes Bild.
    private bool PlayerInZone(FirstPersonController fp)
    {
        if (fp == null || car == null)
            return false;

        Transform t = car.transform;
        Vector3 local = Quaternion.Inverse(t.rotation) * (fp.transform.position - t.position) - car.riderOffset;
        Vector3 h = car.riderHalfExtents;

        return Mathf.Abs(local.x) <= h.x + zoneTolerance &&
               Mathf.Abs(local.y) <= h.y + zoneTolerance &&
               Mathf.Abs(local.z) <= h.z + zoneTolerance;
    }

    private void Update()
    {
        if (car == null)
            return;

        inZone = PlayerInZone(FindPlayer());

        if (!inZone)
        {
            if (locked && releaseWhenOffBoard)
                locked = false;

            return;
        }

        if (SettingsMenu.IsOpen)
            return;

        // Jederzeit umschalten, solange der Spieler im Bereich steht.
        if (Input.GetKeyDown(holdKey))
            locked = !locked;
    }

    // Nach dem Mitnehmen der Mitfahrer: Spieler wieder in den Bereich schieben.
    private void LateUpdate()
    {
        if (!locked || car == null)
            return;

        FirstPersonController fp = FindPlayer();

        if (fp == null)
            return;

        CharacterController cc = fp.GetComponent<CharacterController>();

        if (cc == null || !cc.enabled)
            return;

        Transform t = car.transform;
        Vector3 local = Quaternion.Inverse(t.rotation) * (fp.transform.position - t.position) - car.riderOffset;

        float hx = Mathf.Max(0.05f, car.riderHalfExtents.x - edgeMargin);
        float hz = Mathf.Max(0.05f, car.riderHalfExtents.z - edgeMargin);

        float cx = Mathf.Clamp(local.x, -hx, hx);
        float cz = Mathf.Clamp(local.z, -hz, hz);

        if (Mathf.Approximately(cx, local.x) && Mathf.Approximately(cz, local.z))
            return;

        // Nur seitlich und laengs zurueckschieben, die Hoehe bleibt (Springen geht weiter).
        Vector3 push = t.rotation * new Vector3(cx - local.x, 0f, cz - local.z);
        cc.Move(push);
    }

    private void OnGUI()
    {
        if (car == null || !inZone || SettingsMenu.IsOpen)
            return;

        if (locked)
            GameSettings.DrawBoxBelowCenter(Loc.T("car.hold.on", holdKey.ToString()));
        else if (alwaysShowHint)
            GameSettings.DrawBoxBelowCenter(Loc.T("car.hold.hint", holdKey.ToString()));
    }
}