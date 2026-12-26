using UnityEngine;

// An ein Lampen-Prefab (oder ein anderes kleines Geraet) haengen, das als Kind IN einem
// Maschinen-Prefab steckt. Sobald die Maschine gebaut wird, verbindet sich die Lampe
// selbststaendig mit einem Anschluss fuer duenne Kabel an der Maschine:
//  - elektrisch: Die Lampe haengt danach im Stromnetz der Maschine. Mehrere Lampen
//    duerfen sich denselben Anschluss teilen.
//  - optisch: Ein duennes Kabel fuehrt von der Lampe zum Anschluss (abschaltbar).
// Nichts muss von Hand verdrahtet werden, auch nicht nach dem Laden oder Umplatzieren.
//
// Einrichtung:
//  1. Die Maschine braucht einen Strom-Port, der zum Stromnetz gehoert. Das ist jeder
//     Strom-Port einer Maschine, die selbst am Netz haengt (Pumpe, Foerderband,
//     Giesserei, Hochofen, Aufzug, Generator, Batterie ...). Optional ein eigener Port
//     mit Cable Size = Small, der dann bevorzugt wird.
//     Maschinen OHNE Stromanschluss (z. B. ein Kessel): ein leeres Kind-Objekt mit dem
//     Skript PowerJunction und einem Power-Port anlegen und diesen Port einmal per
//     Kabel ans Netz anschliessen. Die Lampen haengen dann an diesem Kind.
//  2. Die Lampe (Kind der Maschine) bekommt dieses Skript.
//  3. "Socket": den Anschluss der Maschine hineinziehen. Leer = der naechste freie
//     duenne Strom-Port der Maschine wird automatisch gewaehlt.
//  4. "Lamp Port": Port der Lampe (leer = der erste Port im Lampen-Objekt).
public class AutoWire : MonoBehaviour, ISaveable
{
    [Tooltip("Anschluss der Maschine (Port, Typ Power, Cable Size Small). Leer = naechster passender.")]
    [SerializeField] private Port socket;

    [Tooltip("Anschluss der Lampe. Leer = der erste Port in diesem Objekt.")]
    [SerializeField] private Port lampPort;

    [Header("Kabel (nur Optik)")]
    [SerializeField] private bool showCable = true;
    [SerializeField, Min(0.001f)] private float cableRadius = 0.008f;
    [SerializeField] private Color cableColor = new Color(0.95f, 0.75f, 0.1f);
    [SerializeField, Min(0f)] private float stubLength = 0.1f;
    [Tooltip("Optional: Wegpunkte (leere Kind-Objekte, die du selbst platzierst), durch die das Kabel nacheinander laeuft. " +
             "Damit legst du fest, wie das Kabel ums Eck fuehrt, z. B. um einen Kessel herum. Leer = direkter Weg.")]
    [SerializeField] private Transform[] cableWaypoints;
    [Tooltip("An: Das Kabel weicht festen Hindernissen (Zugkoerper, Maschinen, Boden) aus und liegt dann auf deren Oberflaeche.")]
    [SerializeField] private bool avoidObstacles = true;
    [Tooltip("Durchhang in Metern pro Meter Strecke.")]
    [SerializeField, Min(0f)] private float sagPerMeter = 0.06f;
    [SerializeField, Min(0f)] private float maxSag = 0.5f;

    private Pipe cable;
    private bool removedByPlayer;   // Spieler hat das Kabel abgebaut: bleibt auch nach Laden/Umplatzieren weg
    private Port wiredA;
    private Port wiredB;

    private void Start()
    {
        Wire();
    }

    // ---------- Vorschau im Editor ----------

    [Header("Vorschau im Editor")]
    [Tooltip("Zeichnet das Kabel (Durchhang, Stecker) auch ausserhalb des Spiels in der Szenenansicht.")]
    [SerializeField] private bool previewInEditor = true;

    // Wird von Unity in der Szenenansicht aufgerufen (nur im Editor sichtbar, kostet im Spiel nichts).
    // Es ist eine Naeherung: Gelb = Kabel, Kugeln = Stecker, Rot = es wurde nichts gefunden.
    private void OnDrawGizmos()
    {
        if (!previewInEditor || Application.isPlaying)
            return;

        Port mine = lampPort != null ? lampPort : FindOwnPort();
        Port target = socket != null ? socket : (mine != null ? FindNearestSocket(mine) : null);

        if (mine == null || target == null)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, 0.1f);
            return;
        }

        // Kabelweg: Stummel aus dem Port heraus, dann haengt das Kabel durch.
        Vector3 a = mine.CablePoint;
        Vector3 b = target.CablePoint;
        Vector3 a2 = a + mine.transform.forward * stubLength;
        Vector3 b2 = b + target.transform.forward * stubLength;

        // Mit Wegpunkten: Linie von Port zu Wegpunkt zu Port (die Kurve im Spiel ist weicher).
        if (cableWaypoints != null && cableWaypoints.Length > 0)
        {
            Gizmos.color = cableColor;
            Gizmos.DrawLine(a, a2);
            Vector3 last = a2;

            for (int i = 0; i < cableWaypoints.Length; i++)
            {
                if (cableWaypoints[i] == null)
                    continue;

                Gizmos.DrawLine(last, cableWaypoints[i].position);
                Gizmos.DrawWireSphere(cableWaypoints[i].position, 0.015f);
                last = cableWaypoints[i].position;
            }

            Gizmos.DrawLine(last, b2);
            Gizmos.DrawLine(b2, b);
            DrawPlug(mine);
            DrawPlug(target);
            return;
        }

        float distance = Vector3.Distance(a2, b2);
        float sag = Mathf.Min(maxSag, sagPerMeter * distance);

        Gizmos.color = cableColor;
        Gizmos.DrawLine(a, a2);
        Gizmos.DrawLine(b, b2);

        Vector3 previous = a2;
        const int steps = 16;

        for (int i = 1; i <= steps; i++)
        {
            float t = i / (float)steps;
            Vector3 p = Vector3.Lerp(a2, b2, t) + Vector3.down * (sag * 4f * t * (1f - t));
            Gizmos.DrawLine(previous, p);
            previous = p;
        }

        // Stecker (so gross wie im Spiel, bei duennen Kabeln kleiner) und Richtung der Ports.
        DrawPlug(mine);
        DrawPlug(target);
    }

    private void DrawPlug(Port p)
    {
        float factor = (p.CableSize == PortCableSize.Small ? 0.45f : 1f) * p.PlugScale;
        float radius = PowerPlugVisual.PlugRadius * factor;
        Vector3 start = p.transform.position + p.transform.TransformVector(p.PlugOffset);
        Vector3 end = start + p.transform.forward * (PowerPlugVisual.PlugLength * factor);

        Gizmos.color = new Color(0.95f, 0.75f, 0.1f);
        Gizmos.DrawWireSphere(end, radius);
        Gizmos.DrawLine(start, end);
    }

    // Verbindet Lampe und Anschluss (kann auch spaeter von Hand aufgerufen werden).
    public void Wire()
    {
        Unwire();

        if (removedByPlayer)
            return;

        Port mine = lampPort != null ? lampPort : FindOwnPort();
        Port target = socket != null ? socket : FindNearestSocket(mine);

        if (mine == null || target == null)
        {
            Debug.LogWarning("AutoWire: Lampen-Port oder Anschluss der Maschine nicht gefunden.", this);
            return;
        }

        if (mine.Medium != PortMedium.Power || target.Medium != PortMedium.Power)
        {
            Debug.LogWarning("AutoWire: Beide Ports muessen vom Typ Power sein.", this);
            return;
        }

        PowerGrid.Link(mine, target);
        wiredA = mine;
        wiredB = target;
        mine.AddAutoLink(1);     // beide Enden zeigen jetzt einen Stecker
        target.AddAutoLink(1);

        StartCoroutine(CheckOwner());

        if (!showCable)
            return;

        GameObject cableObject = new GameObject("AutoCable");
        cable = cableObject.AddComponent<Pipe>();
        cable.AutoOwner = this;
        cable.Build(mine, target, cableRadius, stubLength, cableColor, 0.4f, sagPerMeter, maxSag, cableWaypoints, avoidObstacles);

        // Das Kabel haengt an der Lampe: Es bewegt sich mit, wenn die Maschine versetzt wird.
        cableObject.transform.SetParent(transform, true);
    }

    // Der Spieler baut das Lampenkabel im Leitungsmodus ab (Entfernen-Taste). Die Lampe haengt danach nicht mehr
    // im Netz; ihr Port und der Anschluss sind wieder frei und lassen sich von Hand mit einem normalen Kabel verbinden.
    public void RemoveByPlayer()
    {
        removedByPlayer = true;
        Unwire();
    }

    // Ist das der Lampen-Port, ueber den dieses Skript gerade automatisch verkabelt ist?
    // (Nur wenn ein Spieler GENAU diesen Port von Hand belegt, loest sich die Auto-Verbindung.
    //  Andere Strom-Ports im selben Prefab beruehren sie nicht.)
    public bool UsesLampPort(Port p)
    {
        return p != null && wiredA == p;
    }

    public void SaveState(StateBag bag)
    {
        bag.SetBool("removed", removedByPlayer);
    }

    public void LoadState(StateBag bag)
    {
        bool now = bag.GetBool("removed", false);

        if (now && !removedByPlayer)
            RemoveByPlayer();

        removedByPlayer = now;
    }

    private void Unwire()
    {
        if (wiredA != null && wiredB != null)
            PowerGrid.Unlink(wiredA, wiredB);

        if (wiredA != null)
            wiredA.AddAutoLink(-1);

        if (wiredB != null)
            wiredB.AddAutoLink(-1);

        wiredA = null;
        wiredB = null;

        if (cable != null)
            Destroy(cable.gameObject);

        cable = null;
    }

    private void OnDestroy()
    {
        Unwire();
    }

    // Erster Port im eigenen Objekt (die Lampe selbst).
    private Port FindOwnPort()
    {
        return GetComponentInChildren<Port>(true);
    }

    // Passender Anschluss der Maschine (nicht in der Lampe selbst): bevorzugt der naechste
    // duenne Strom-Port, sonst der naechste Strom-Port ueberhaupt (z. B. der Hauptanschluss
    // einer Pumpe, eines Foerderbands oder einer Giesserei).
    private Port FindNearestSocket(Port mine)
    {
        Transform machine = transform.root;
        Vector3 from = mine != null ? mine.transform.position : transform.position;

        Port bestSmall = null;
        float bestSmallDistance = float.MaxValue;
        Port bestAny = null;
        float bestAnyDistance = float.MaxValue;

        foreach (Port p in machine.GetComponentsInChildren<Port>(true))
        {
            if (p == mine || p.transform.IsChildOf(transform))
                continue;

            if (p.RawMedium != PortMedium.Power)
                continue;

            float d = (p.transform.position - from).sqrMagnitude;

            if (d < bestAnyDistance)
            {
                bestAnyDistance = d;
                bestAny = p;
            }

            if (p.CableSize == PortCableSize.Small && d < bestSmallDistance)
            {
                bestSmallDistance = d;
                bestSmall = p;
            }
        }

        return bestSmall != null ? bestSmall : bestAny;
    }

    // Kurz nach dem Start pruefen: Gehoert der Anschluss einem Stromgeraet?
    private System.Collections.IEnumerator CheckOwner()
    {
        yield return new WaitForSeconds(1f);

        if (wiredB != null && !PowerGrid.HasOwner(wiredB))
        {
            Debug.LogWarning(
                "AutoWire: Der Anschluss '" + wiredB.name + "' gehoert keinem Stromgeraet. " +
                "Haenge an das Objekt mit dem Port ein PowerJunction (oder nutze einen Port " +
                "einer Maschine, die selbst ans Stromnetz gehoert).", this);
        }
    }
}