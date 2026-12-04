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


    [Tooltip("An: Das Festhalten endet von selbst, sobald der Spieler den Bereich verlaesst (z. B. Teleport).")]
    [SerializeField] private bool releaseWhenOffBoard = true;

    [Tooltip("An: Der Tastenhinweis steht dauerhaft unten im Bild, solange man im Bereich ist.")]
    [SerializeField] private bool alwaysShowHint = true;

    [Tooltip("Toleranz (Meter) am Rand des Bereichs, damit man nicht durch kleine Schwankungen herausfaellt.")]
    [SerializeField] private float zoneTolerance = 0.3f;

    [Tooltip("Erst wenn der Spieler SO weit (Meter) ausserhalb des Bereichs ist (z. B. Teleport), endet das Festhalten von selbst. " +
             "Darunter wird er immer zurueckgesetzt, auch bei sehr heftigem Rennen/Springen gegen den Rand.")]
    [SerializeField] private float releaseDistance = 4f;

    private TrainCar car;
    private FirstPersonController player;
    private float nextFind;
    private bool locked;
    private bool inZone;

    public bool Locked { get { return locked; } }

    // Der festgehaltene Spieler. Das TrainCar nimmt ihn dann IMMER mit, auch wenn er gerade ausserhalb der Box
    // (z. B. beim Springen oder bei sehr hoher Geschwindigkeit leicht hinterher) waere.
    public CharacterController LockedPlayer
    {
        get
        {
            if (!locked || player == null)
                return null;

            return player.GetComponent<CharacterController>();
        }
    }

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
        return PlayerInZone(fp, zoneTolerance);
    }

    private bool PlayerInZone(FirstPersonController fp, float tolerance)
    {
        if (fp == null || car == null)
            return false;

        Transform t = car.transform;
        Vector3 local = Quaternion.Inverse(t.rotation) * (fp.transform.position - t.position) - car.riderOffset;
        Vector3 h = car.riderHalfExtents;

        return Mathf.Abs(local.x) <= h.x + tolerance &&
               Mathf.Abs(local.y) <= h.y + tolerance &&
               Mathf.Abs(local.z) <= h.z + tolerance;
    }

    // Die Taste wird im Update gelesen. Ob der Spieler im Bereich steht, kommt aus dem letzten LateUpdate
    // (also NACH dem Mitnehmen durch den Wagen). Wuerde man es hier im Update pruefen, laege der Spieler bei hoher
    // Geschwindigkeit scheinbar schon hinter dem Wagen und das Festhalten haette sich selbst geloest.
    private void Update()
    {
        if (car == null)
            return;

        FindPlayer();

        if (!inZone || SettingsMenu.IsOpen)
            return;

        if (Input.GetKeyDown(holdKey))
            locked = !locked;
    }

    // Nach dem Mitnehmen der Mitfahrer: Spieler wieder in den Bereich schieben.
    private void LateUpdate()
    {
        if (car == null)
            return;

        FirstPersonController fp = FindPlayer();

        // Bereichspruefung jetzt, nach dem Mitnehmen durch den Wagen (Ausfuehrungsreihenfolge 10).
        inZone = PlayerInZone(fp);

        // Nur bei wirklich grosser Entfernung loslassen (Teleport u. ae.). Alles darunter wird unten zurueckgeschoben,
        // sonst koennte man sich durch heftiges Rennen/Springen aus dem Festhalten "herausschiessen".
        if (locked && releaseWhenOffBoard && !PlayerInZone(fp, releaseDistance))
            locked = false;

        if (!locked || fp == null)
            return;

        CharacterController cc = fp.GetComponent<CharacterController>();

        if (cc == null || !cc.enabled)
            return;

        Transform t = car.transform;
        Vector3 local = Quaternion.Inverse(t.rotation) * (fp.transform.position - t.position) - car.riderOffset;

        float edgeMargin = car.holdEdgeMargin;
        float hx = Mathf.Max(0.05f, car.riderHalfExtents.x - edgeMargin);
        float hz = Mathf.Max(0.05f, car.riderHalfExtents.z - edgeMargin);

        float cx = Mathf.Clamp(local.x, -hx, hx);
        float cz = Mathf.Clamp(local.z, -hz, hz);

        if (Mathf.Approximately(cx, local.x) && Mathf.Approximately(cz, local.z))
            return;

        // Nur seitlich und laengs zurueckschieben, die Hoehe bleibt (Springen geht weiter).
        Vector3 push = t.rotation * new Vector3(cx - local.x, 0f, cz - local.z);
        cc.Move(push);

        // Hat eine Wand o. ae. das Zurueckschieben blockiert, wird der Spieler direkt an die Grenze gesetzt.
        Vector3 after = Quaternion.Inverse(t.rotation) * (fp.transform.position - t.position) - car.riderOffset;

        if (Mathf.Abs(after.x - cx) > 0.05f || Mathf.Abs(after.z - cz) > 0.05f)
        {
            Vector3 fixedLocal = new Vector3(cx, after.y, cz);
            cc.enabled = false;
            fp.transform.position = t.position + t.rotation * (fixedLocal + car.riderOffset);
            cc.enabled = true;
        }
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