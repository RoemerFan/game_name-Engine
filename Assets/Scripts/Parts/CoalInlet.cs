using UnityEngine;

// An ein Kind-Objekt des Kessels hängen (Collider mit "Is Trigger" an der Öffnung).
// Nimmt Kohle, Holzkohle und Holz an. Holz brennt schlechter: mehrere Stücke ergeben eine Kohle-Einheit.
[RequireComponent(typeof(Collider))]
public class CoalInlet : MonoBehaviour
{
    [SerializeField] private Boiler boiler;

    [Header("Holz")]
    [Tooltip("Nimmt der Kessel auch Holzstaemme an?")]
    [SerializeField] private bool acceptWood = true;

    [Tooltip("So viele Holzstaemme entsprechen einer Kohle-Einheit (Heizwert). Holzkohle zaehlt wie Kohle.")]
    [SerializeField, Min(1)] private int woodPiecesPerCoal = 3;

    // Bereits eingeworfenes Holz, das noch keine volle Kohle-Einheit ergibt.
    private int woodCount;

    private void Reset()
    {
        GetComponent<Collider>().isTrigger = true;
        boiler = GetComponentInParent<Boiler>();
    }

    private void Awake()
    {
        if (boiler == null)
            boiler = GetComponentInParent<Boiler>();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (boiler == null)
            return;

        CollectibleCoal coal = other.GetComponentInParent<CollectibleCoal>();

        if (coal == null)
            return;

        // Dieselkanister, Werkzeuge (Axt, Taschenlampe ...) sind keine Kohle.
        if (coal is FuelCanister || coal is DigTool || coal.UsesPrimary)
            return;

        // Eisenerz, Barren und Schlacke brennen nicht. Kohle, Holzkohle und Holz schon.
        ItemKind kind = ItemTag.KindOf(coal);
        bool isWood = kind == ItemKind.Wood;

        if (kind != ItemKind.Coal && kind != ItemKind.Charcoal && !isWood)
            return;

        if (isWood && !acceptWood)
            return;

        // Im Mehrspieler fuehrt nur der Besitzer des Gegenstands den Einwurf aus.
        if (!NetItems.CanAct(coal.gameObject))
            return;

        // Kessel voll: Der Gegenstand bleibt liegen bzw. fällt wieder heraus.
        if (!boiler.HasCoalSpace)
            return;

        // Der Gegenstand wird verbraucht (bei allen Spielern entfernt).
        NetItems.Consume(coal.gameObject);

        if (isWood)
        {
            // Erst nach genug Holzstuecken kommt eine Kohle-Einheit in den Kessel.
            woodCount++;

            if (woodCount < woodPiecesPerCoal)
                return;

            woodCount = 0;
        }

        // Was wurde geworfen? (Heizwert und Asche unterscheiden sich; das Stueck erscheint im Feuerraum.)
        boiler.NoteThrown(kind);

        // Der Kessel nimmt die Einheit ueber ein Kommando auf (im Mehrspieler sehen alle Spieler dasselbe).
        NetSync.AddCoal(boiler);
    }
}