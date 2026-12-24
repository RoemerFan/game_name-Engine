using UnityEngine;

// =====================================================================
//  CoachSeat: ein Sitzplatz (im Waggon, aber auch fuer Baenke, Stuehle usw. brauchbar).
//
//  Einrichten:
//   1. Leeres Kind-Objekt auf die SITZFLAECHE setzen (Mitte, da wo das Becken sitzt). Seine BLAUE Achse (Z) zeigt
//      in Blickrichtung des Sitzenden. Das ist "Sit Point".
//   2. Dieses Skript auf ein Objekt mit Collider legen (z. B. die Sitzbank oder ein Trigger-Wuerfel ueber der Sitzflaeche),
//      damit man den Sitz anvisieren kann. "Sit Point" eintragen.
//   3. Optional "Exit Point": leeres Objekt auf dem Boden, wo man beim Aufstehen steht
//      (leer = 0,7 m vor dem Sitz, Hoehe per Strahl nach unten gesucht).
//
//  Bedienung: Sitz anvisieren, Bedientaste = hinsetzen. Aufstehen mit Springen oder nochmal Bedientaste am Sitz.
//  Beim Sitzen ist die Bewegung gesperrt, Umschauen geht weiter. Der Spieler faehrt mit dem Waggon mit.
//
//  Mehrspieler: Die anderen sehen dich sitzen. Besetzte Sitze (von Mitspielern oder NPC-Fahrgaesten) sind gesperrt.
//  Das Sitzen ist rein lokal pro Spieler und wird nicht gespeichert.
// =====================================================================
public class CoachSeat : MonoBehaviour, IInteractable
{
    // Huefthoehe ueber den Fuessen eines Stehenden (m). Daran haengt, wie tief die Kamera beim Sitzen liegt.
    public const float HipHeight = 0.95f;

    // Der Sitz, auf dem DIESER Spieler gerade sitzt (null = steht).
    public static CoachSeat Current { get; private set; }

    [Tooltip("Sitzflaeche (Mitte). Blaue Achse = Blickrichtung des Sitzenden.")]
    public Transform sitPoint;

    [Tooltip("Optional: Stelle am Boden, an der man nach dem Aufstehen steht.")]
    public Transform exitPoint;

    [Tooltip("Wie weit (m) ein sitzender Mitspieler/Fahrgast noch als \"auf diesem Sitz\" zaehlt.")]
    public float occupiedRadius = 0.5f;

    // Vom Waggon gesetzt: der sitzende NPC-Fahrgast (nur Anzeige).
    [HideInInspector] public NpcFigure npcPassenger;

    private static FirstPersonController player;

    public bool Occupied
    {
        get
        {
            if (Current == this || npcPassenger != null)
                return true;

            return RemotePlayer.SeatedNear(SitPosition, occupiedRadius);
        }
    }

    public Vector3 SitPosition { get { return sitPoint != null ? sitPoint.position : transform.position; } }

    void Reset()
    {
        if (sitPoint == null)
            sitPoint = transform;
    }

    public string GetPrompt()
    {
        if (Current == this)
            return Loc.T("coach.seat.stand");

        return Loc.T(Occupied ? "coach.seat.taken" : "coach.seat.sit");
    }

    public void Interact()
    {
        if (Current == this)
        {
            Stand();
            return;
        }

        if (Current != null || Occupied)
            return;

        if (player == null)
            player = FindObjectOfType<FirstPersonController>();

        if (player == null || player.Seated)
            return;

        Transform anchor = sitPoint != null ? sitPoint : transform;
        player.Sit(anchor, SitPosition - Vector3.up * HipHeight);
        Current = this;
    }

    void Update()
    {
        if (Current != this)
            return;

        // Springen = aufstehen.
        if (GameInput.Pressed(GameAction.Jump, KeyCode.Space))
            Stand();
    }

    public void Stand()
    {
        if (Current != this || player == null)
        {
            if (Current == this)
                Current = null;

            return;
        }

        player.Stand(StandPosition());
        Current = null;
    }

    // Fuesse nach dem Aufstehen: Exit Point, sonst 0,7 m vor dem Sitz auf dem Boden.
    private Vector3 StandPosition()
    {
        if (exitPoint != null)
            return exitPoint.position;

        Transform t = sitPoint != null ? sitPoint : transform;
        Vector3 from = t.position + t.forward * 0.7f + Vector3.up * 0.3f;
        RaycastHit hit;

        if (Physics.Raycast(from, Vector3.down, out hit, 2f, ~0, QueryTriggerInteraction.Ignore))
            return hit.point + Vector3.up * 0.05f;

        return t.position + t.forward * 0.7f - Vector3.up * 0.45f;
    }

    void OnDisable()
    {
        // Wird der Waggon entfernt, waehrend man darauf sitzt: sicher aufstehen.
        if (Current == this && player != null)
            Stand();
    }
}