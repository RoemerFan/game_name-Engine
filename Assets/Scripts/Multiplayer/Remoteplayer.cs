using UnityEngine;

// Die Spielfigur eines Mitspielers: eine Gelenkfigur (NpcFigure, geht beim Laufen) mit dem Namen darueber. Wird vom NetSync angelegt und
// bewegt sich weich zu den empfangenen Positionen.
public class RemotePlayer : MonoBehaviour
{
    private static readonly Color[] colors =
    {
        new Color(0.95f, 0.45f, 0.25f),
        new Color(0.3f, 0.7f, 0.95f),
        new Color(0.45f, 0.85f, 0.4f),
        new Color(0.9f, 0.8f, 0.3f)
    };

    // Alle Mitspieler-Figuren nach Spieler-Nummer (zum Nachschlagen, z. B. wer den Schlauch traegt).
    private static readonly System.Collections.Generic.Dictionary<int, RemotePlayer> all =
        new System.Collections.Generic.Dictionary<int, RemotePlayer>();

    public static RemotePlayer Find(int id)
    {
        RemotePlayer p;
        return all.TryGetValue(id, out p) && p != null ? p : null;
    }

    void OnDestroy()
    {
        if (all.ContainsKey(PlayerId) && all[PlayerId] == this)
            all.Remove(PlayerId);
    }

    public int PlayerId { get; private set; }
    public string PlayerName { get; set; }

    [Tooltip("So nah (in Metern) wird der Name angezeigt.")]
    public float nameDistance = 40f;

    private NpcFigure figure;
    private float smoothSpeed;

    private Vector3 targetFeet;
    private float targetYaw;
    private bool hasTarget;

    public static RemotePlayer Create(int id, string playerName)
    {
        GameObject root = new GameObject("RemotePlayer_" + playerName);
        RemotePlayer player = root.AddComponent<RemotePlayer>();
        player.PlayerId = id;
        player.PlayerName = playerName;
        all[id] = player;

        Color color = colors[Mathf.Abs(id) % colors.Length];

        // Gelenkfigur (siehe NpcFigure; eigenes Prefab: Assets/Resources/Npc/player.prefab). Fuesse am Ursprung.
        player.figure = NpcFigure.CreateAvatar(root.transform, color, Color.Lerp(color, Color.white, 0.5f), false);

        return player;
    }

    // Neue Position vom Netzwerk.
    // Eigenes Gehtempo des Spielers (vom Besitzer mitgeschickt; < 0 = unbekannt, dann aus der Bewegung geschaetzt).
    private float ownSpeed = -1f;

    // Sitzt dieser Mitspieler gerade (Waggonsitz)? Wird vom Besitzer mitgeschickt.
    public bool Seated { get; private set; }

    // Ist irgendein sitzender Mitspieler in dieser Naehe (Meter) dieser Weltposition? (Sitz besetzt?)
    public static bool SeatedNear(Vector3 position, float radius)
    {
        foreach (RemotePlayer p in all.Values)
        {
            if (p != null && p.Seated && (p.transform.position - position).sqrMagnitude < radius * radius)
                return true;
        }

        return false;
    }

    public void SetTarget(Vector3 feet, float yaw, float ownWalkSpeed = -1f, bool seated = false)
    {
        Seated = seated;

        // Sitzend ist der Ursprung der Figur die Sitzflaeche (Fuesse + Huefthoehe).
        if (seated)
            feet += Vector3.up * CoachSeat.HipHeight;

        targetFeet = feet;
        targetYaw = yaw;
        ownSpeed = ownWalkSpeed;

        if (!hasTarget)
        {
            // Erstes Mal: direkt dorthin.
            hasTarget = true;
            transform.position = feet;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }
    }

    private void Update()
    {
        if (!hasTarget)
            return;

        float t = 1f - Mathf.Exp(-12f * Time.deltaTime);

        Vector3 before = transform.position;
        transform.position = Vector3.Lerp(transform.position, targetFeet, t);

        // Gehbewegung aus der tatsaechlichen Geschwindigkeit ableiten (waagerecht).
        if (figure != null && Time.deltaTime > 0f)
        {
            Vector3 d = transform.position - before;
            d.y = 0f;
            float speed = Seated ? 0f : ownSpeed >= 0f ? ownSpeed : d.magnitude / Time.deltaTime;
            figure.SetSeated(Seated);
            smoothSpeed = Mathf.Lerp(smoothSpeed, speed, 1f - Mathf.Exp(-10f * Time.deltaTime));

            figure.walking = smoothSpeed > 0.5f;
            figure.stepSpeed = 7f * Mathf.Clamp(smoothSpeed / 5f, 0.6f, 1.6f);
        }

        transform.rotation = Quaternion.Slerp(
            transform.rotation, Quaternion.Euler(0f, targetYaw, 0f), t);
    }

    private void OnGUI()
    {
        if (!hasTarget || string.IsNullOrEmpty(PlayerName))
            return;

        Camera cam = Camera.main;

        if (cam == null)
            return;

        Vector3 world = transform.position + Vector3.up * 2.2f;

        if ((world - cam.transform.position).sqrMagnitude > nameDistance * nameDistance)
            return;

        Vector3 screen = cam.WorldToScreenPoint(world);

        if (screen.z <= 0f)
            return;

        GameSettings.DrawBoxAbove(screen, PlayerName);
    }
}