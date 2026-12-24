using UnityEngine;

// =====================================================================
//  LocalAvatar: dein eigener Koerper in der Ich-Perspektive.
//
//  Wird automatisch beim Spielstart angelegt (kein Einrichten noetig). Du siehst, wenn du nach unten schaust,
//  deine Beine und Schuhe, die beim Gehen schwingen; der restliche Koerper ist unsichtbar, wirft aber einen Schatten
//  (so sieht man im Spiel auch den eigenen Schatten als ganze Figur).
//
//  Die Figur ist dieselbe wie bei den Mitspielern (NpcFigure). Ein eigenes Modell: Assets/Resources/Npc/player.prefab
//  (Regeln fuer Gelenke und Animator stehen oben in NpcFigure.cs). Aus- und einschalten: "Enabled Avatar".
// =====================================================================
public class LocalAvatar : MonoBehaviour
{
    [Tooltip("An: Du siehst deine Beine und deinen Schatten.")]
    public bool enabledAvatar = true;

    [Tooltip("Die Figur steht so weit (Meter) hinter dem Spieler, damit die Beine nicht in die Kamera ragen.")]
    public float backOffset = 0.10f;

    [Tooltip("Farbe der Kleidung (Schatten und Beine sind meist dunkel).")]
    public Color shirt = new Color(0.95f, 0.45f, 0.25f);

    private NpcFigure figure;
    private Transform player;
    private CharacterController controller;
    private float smoothSpeed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (FindObjectOfType<LocalAvatar>() != null)
            return;

        GameObject go = new GameObject("LocalAvatar");
        go.AddComponent<LocalAvatar>();
        DontDestroyOnLoad(go);   // bleibt beim Szenenwechsel (Menue -> Spiel) erhalten
    }

    private FirstPersonController ownController;

    private void LateUpdate()
    {
        VoxelWorld world = VoxelWorld.Instance;
        Transform p = world != null ? world.player : null;

        // Kein Spieler (Hauptmenue, Laden) oder abgeschaltet: Figur verstecken.
        if (!enabledAvatar || p == null || !p.gameObject.activeInHierarchy)
        {
            if (figure != null)
                figure.gameObject.SetActive(false);

            return;
        }

        if (p != player)
        {
            player = p;
            controller = p.GetComponent<CharacterController>();
        }

        if (figure == null)
        {
            figure = NpcFigure.CreateAvatar(transform, shirt, Color.Lerp(shirt, Color.white, 0.5f), true);
        }

        figure.gameObject.SetActive(true);

        // Fuesse: Mitte der Kapsel minus halbe Hoehe (wie beim Netzwerk-Abgleich).
        Vector3 feet = p.position;
        float speed = 0f;
        bool grounded = true;

        if (controller != null)
        {
            feet = p.TransformPoint(controller.center) - Vector3.up * (controller.height * 0.5f * p.lossyScale.y);
            Vector3 v = controller.velocity;
            v.y = 0f;
            speed = v.magnitude;
            grounded = controller.isGrounded;
        }

        // Beine nach der EIGENEN Gehbewegung des Spielers: Mitfahren (Zug, Aufzug, Band) zaehlt nicht.
        if (ownController == null || ownController.gameObject != p.gameObject)
            ownController = p.GetComponent<FirstPersonController>();

        if (ownController != null)
        {
            speed = ownController.OwnSpeed;
            grounded = true;
        }

        // Sitzt der Spieler (Waggonsitz)? Dann sitzt auch die Figur: Ursprung = Sitzflaeche, keine Gehbewegung.
        bool seatedNow = ownController != null && ownController.Seated;
        figure.SetSeated(seatedNow);

        if (seatedNow)
        {
            feet += Vector3.up * CoachSeat.HipHeight;
            speed = 0f;
        }

        Quaternion yaw = Quaternion.Euler(0f, p.eulerAngles.y, 0f);
        transform.position = feet - yaw * Vector3.forward * backOffset;
        transform.rotation = yaw;

        smoothSpeed = Mathf.Lerp(smoothSpeed, grounded ? speed : 0f, 1f - Mathf.Exp(-10f * Time.deltaTime));
        figure.walking = smoothSpeed > 0.5f;
        figure.stepSpeed = 7f * Mathf.Clamp(smoothSpeed / 5f, 0.6f, 1.6f);
    }
}