using System.Collections.Generic;
using UnityEngine;

// Ein Bauteil mit universellen Ports (Any), das seinen Stoff vom Angesteckten uebernimmt
// (UniversalJunction, InlineDevice).
public interface IAdaptiveDevice
{
    // Der aktuelle Stoff (Any = noch nichts angesteckt).
    PortMedium CurrentMedium { get; }

    // Sucht den Stoff ueber die Ports und ueber weitere angesteckte Bauteile hinweg ("seen" gegen Endlosschleifen).
    PortMedium ResolveMedium(HashSet<IAdaptiveDevice> seen);
}

public enum PortMedium
{
    Water,
    Steam,
    Soot,
    Power,

    // Universell: Der Port nimmt den Stoff an, der an einer Seite des Bauteils
    // angesteckt wird (siehe UniversalJunction). Steht am Ende der Liste,
    // damit die Werte bestehender Prefabs gleich bleiben.
    Any,

    // Fluessiges Metall (Schmelze). Anders als Wasser hat sie eine Metallart und eine
    // Temperatur, deshalb gibt es dafuer die Schnittstelle IMeltOwner (siehe Metals/MetalRegistry).
    // Schmelze-Ports passen nicht an universelle Ports.
    Melt,

    // Mechanische Welle (Drehzahl und Drehmoment, siehe ShaftGrid). Wie Strom beidseitig, passt nicht an universelle Ports.
    Shaft
}

public enum PortDirection
{
    Input,
    Output,

    // Beidseitig: Anschluss ist Ein- UND Ausgang zugleich, wie ein Stecker.
    // Gilt automatisch fuer alle Strom-Ports (siehe Port.Direction).
    // Steht am Ende der Liste, damit gespeicherte Prefab-Werte gleich bleiben.
    Both
}

// Kabelstaerke eines Strom-Ports. Duenne Kabel sind fuer kleine Geraete gedacht (Lampen,
// Schalter): Sie sind duenner, haben eine kleine Leistungsgrenze und passen nur an
// Ports derselben Staerke.
public enum PortCableSize
{
    Normal,
    Small
}

// Wird von Maschinen implementiert, die Stoffe (Wasser, Dampf, Ruß) austauschen.
public interface IPortOwner
{
    // Ausgang: Wie viel kann gerade abgegeben werden?
    float GetAvailable(Port port);

    // Eingang: Wie viel Platz ist noch frei?
    float GetFreeSpace(Port port);

    // Entnimmt bis zu "amount" und gibt die tatsaechliche Menge zurueck.
    float TakeFrom(Port port, float amount);

    // Nimmt bis zu "amount" auf und gibt die angenommene Menge zurueck.
    float GiveTo(Port port, float amount);
}

// An ein leeres Kind-Objekt der Maschine haengen (Anschlussstelle).
// Die blaue Z-Achse (forward) zeigt in die Richtung, in die spaeter
// die Leitung abgeht.
//
// Power-Ports sind Steckverbindungen: Sie sind immer Ein- und Ausgang
// zugleich (PortDirection.Both), egal was im Inspector steht. Zwei beliebige
// Stecker passen also zusammen, wie bei einem echten Kabel. Es fliesst nichts
// ueber den Port selbst: Das Stromnetz (PowerGrid) wertet nur aus,
// welche Geraete ueber Kabel zusammenhaengen.
// An jedem Strom-Port erscheint automatisch eine Steckdose bzw. ein Stecker
// (siehe PowerPlugVisual).
public class Port : MonoBehaviour
{
    [SerializeField] private PortMedium medium = PortMedium.Water;
    [SerializeField] private PortDirection direction = PortDirection.Input;

    [Tooltip("Nur fuer Strom: Normal = dickes Kabel fuer Maschinen, Small = duennes Kabel fuer " +
             "kleine Geraete (Lampen). Nur gleiche Staerken lassen sich verbinden.")]
    [SerializeField] private PortCableSize cableSize = PortCableSize.Normal;

    [Header("Steckdose / Stecker anzeigen (nur Strom-Ports)")]
    [Tooltip("Groesse der Steckdose und des Steckers. 1 = Standard, 2 = doppelt so gross, 0,5 = halb so gross.")]
    [SerializeField, Min(0.05f)] private float plugScale = 1f;

    [Tooltip("Verschiebt Steckdose und Stecker in Metern (X rechts, Y oben, Z = Richtung des Ports). " +
             "Z positiv schiebt sie aus dem Modell heraus, falls sie darin versteckt sind.")]
    [SerializeField] private Vector3 plugOffset = Vector3.zero;

    [Tooltip("An: An diesem Port werden keine Steckdose und kein Stecker angezeigt (das Kabel funktioniert trotzdem).")]
    [SerializeField] private bool hidePlugVisual = false;

    [Tooltip("Nur fuer Ausgaenge: maximale Menge pro Sekunde.")]
    [SerializeField] private float maxFlowPerSecond = 5f;

    private IPortOwner owner;
    private UniversalJunction junction;
    private IAdaptiveDevice adaptive;

    // Der Stoff dieses Ports. Bei universellen Ports (Any) ist es der Stoff, der am
    // Bauteil angesteckt ist, oder "Any", solange noch nichts angesteckt wurde.
    public PortMedium Medium =>
        medium != PortMedium.Any
            ? medium
            : (adaptive != null ? adaptive.CurrentMedium : PortMedium.Any);

    // Der im Inspector eingestellte Stoff (bei universellen Ports immer "Any").
    public PortMedium RawMedium => medium;
    public bool IsAdaptive => medium == PortMedium.Any;
    public UniversalJunction Junction => junction;

    // Das Bauteil, dessen Stoff dieser universelle Port annimmt (Verteiler oder Inline Device), sonst null.
    public IAdaptiveDevice Adaptive => adaptive;

    // Gemeinsame Stoffsuche fuer Bauteile mit universellen Ports: erst direkt angesteckte feste Ports,
    // dann (ueber andere universelle Bauteile hinweg) deren Stoff.
    public static PortMedium ResolveFrom(IEnumerable<Port> ports, IAdaptiveDevice self, HashSet<IAdaptiveDevice> seen)
    {
        if (!seen.Add(self))
            return PortMedium.Any;

        foreach (Port p in ports)
        {
            Port other = p.Connected;

            if (other != null && other.RawMedium != PortMedium.Any)
                return other.RawMedium;
        }

        foreach (Port p in ports)
        {
            Port other = p.Connected;

            if (other == null || other.adaptive == null)
                continue;

            PortMedium m = other.adaptive.ResolveMedium(seen);

            if (m != PortMedium.Any)
                return m;
        }

        return PortMedium.Any;
    }
    // Strom-Ports sind immer beidseitig; bei Wasser/Dampf/Russ gilt der Inspector-Wert.
    public PortDirection Direction =>
        (medium == PortMedium.Power || medium == PortMedium.Any || medium == PortMedium.Shaft)
            ? PortDirection.Both
            : direction;
    // Kabelstaerke (nur bei Strom-Ports von Bedeutung).
    public PortCableSize CableSize => cableSize;
    public float PlugScale => plugScale;
    public Vector3 PlugOffset => plugOffset;

    // Punkt, an dem Kabel an diesem Port beginnen: bei Strom-Ports dort, wo der Stecker sitzt (Port + Plug Offset).
    public Vector3 CablePoint
    {
        get
        {
            return Medium == PortMedium.Power && plugOffset != Vector3.zero
                ? transform.position + transform.rotation * plugOffset
                : transform.position;
        }
    }
    public bool HidePlugVisual => hidePlugVisual;

    // Blendet Steckdose und Stecker per Skript aus (fuer interne Ports, die zur Laufzeit entstehen).
    public void SetHidePlugVisual(bool hide)
    {
        hidePlugVisual = hide;
    }
    public IPortOwner Owner => owner;
    public Port Connected { get; private set; }
    // Belegt = ein Kabel steckt, ODER ein durchgebrannter Kabelrest steckt noch im Port.
    public bool IsConnected => Connected != null || Stub != null;

    // Kabelrest eines durchgebrannten Kabels (siehe Pipe.Burn). Der Port bleibt belegt,
    // bis der Spieler den Rest im Leitungsmodus entfernt.
    public Pipe Stub { get; set; }

    public void ReleaseStub()
    {
        Stub = null;
        ConnectionVersion++;
    }

    // Maximale Menge pro Sekunde (nur Ausgaenge). Fuer Ports, die per Skript angelegt werden (z. B. Schlauchduese).
    public float MaxFlowPerSecond
    {
        get { return maxFlowPerSecond; }
        set { maxFlowPerSecond = value; }
    }

    // Stellt Stoff, Richtung und Durchfluss per Skript ein (fuer Ports, die zur Laufzeit entstehen).
    public void Configure(PortMedium newMedium, PortDirection newDirection, float newMaxFlow)
    {
        medium = newMedium;
        direction = newDirection;
        maxFlowPerSecond = newMaxFlow;
    }

    // Stellt die Kabelstaerke per Skript ein (fuer Ports, die zur Laufzeit entstehen).
    public void SetCableSize(PortCableSize size)
    {
        cableSize = size;
    }

    // Das Kabel, das an diesem Power-Port haengt (vom PipeBuilder gesetzt).
    public Pipe Cable { get; set; }

    // Zaehlt hoch, sobald irgendwo eine Verbindung entsteht oder getrennt wird.
    public static int ConnectionVersion { get; private set; }

    // Wie viele AutoWire-Verbindungen (Lampen, die sich selbst anschliessen) enden an diesem Port?
    // Solange es welche gibt, zeigt der Port einen Stecker statt der leeren Steckdose.
    public int AutoLinks { get; private set; }

    public void AddAutoLink(int delta)
    {
        AutoLinks = Mathf.Max(0, AutoLinks + delta);
        ConnectionVersion++;
    }

    private void Reset()
    {
        // Kleiner Trigger, damit man den Port spaeter anvisieren kann.
        if (GetComponent<Collider>() == null)
        {
            SphereCollider col = gameObject.AddComponent<SphereCollider>();
            col.isTrigger = true;
            col.radius = 0.15f;
        }
    }

    private void Awake()
    {
        owner = GetComponentInParent<IPortOwner>();

        if (medium == PortMedium.Any)
        {
            junction = GetComponentInParent<UniversalJunction>();
            adaptive = GetComponentInParent<IAdaptiveDevice>();
        }

        // Strom-Ports (und universelle Ports, die Strom werden koennen)
        // bekommen eine sichtbare Steckdose / einen Stecker.
        if (medium == PortMedium.Power || medium == PortMedium.Any)
            PowerPlugVisual.Attach(this);

        if (owner == null && medium != PortMedium.Power && medium != PortMedium.Any && medium != PortMedium.Shaft)
        {
            Debug.LogWarning(
                "Port hat keine Maschine als Besitzer!",
                this
            );
        }
    }

    private void Update()
    {
        // Strom fliesst nicht ueber Ports, das erledigt das PowerGrid.
        PortMedium current = Medium;

        if (current == PortMedium.Melt)
        {
            PushMelt();
            return;
        }

        if (current == PortMedium.Power || current == PortMedium.Any || current == PortMedium.Shaft)
            return;

        // Nur Ausgaenge (und universelle Ports) schieben Material in die
        // verbundene Leitung/Maschine.
        bool pushes = direction == PortDirection.Output || medium == PortMedium.Any;

        if (!pushes ||
            Connected == null ||
            owner == null)
            return;

        Port target = Connected;

        if (target.owner == null)
            return;

        float amount = maxFlowPerSecond * Time.deltaTime;
        amount = Mathf.Min(amount, owner.GetAvailable(this));
        amount = Mathf.Min(amount, target.owner.GetFreeSpace(target));

        if (amount <= 0f)
            return;

        float taken = owner.TakeFrom(this, amount);
        target.owner.GiveTo(target, taken);
    }

    // Schmelze: Ein Ausgang schiebt fluessiges Metall (mit Metallart und Temperatur)
    // in den verbundenen Eingang. Beide Maschinen muessen IMeltOwner sein.
    private void PushMelt()
    {
        if (direction != PortDirection.Output || Connected == null || owner == null)
            return;

        IMeltOwner source = owner as IMeltOwner;
        Port target = Connected;
        IMeltOwner sink = target.owner as IMeltOwner;

        if (source == null || sink == null)
            return;

        string metal = source.GetMelt(this);

        if (string.IsNullOrEmpty(metal) || !sink.CanAcceptMelt(target, metal))
            return;

        float amount = maxFlowPerSecond * Time.deltaTime;
        amount = Mathf.Min(amount, source.GetAvailable(this));
        amount = Mathf.Min(amount, sink.GetFreeSpace(target));

        if (amount <= 0f)
            return;

        float temperature = source.GetMeltTemp(this);
        float taken = source.TakeFrom(this, amount);

        if (taken > 0f)
            sink.GiveMelt(target, metal, taken, temperature);
    }

    // Pruefen, ob zwei Ports verbunden werden duerfen.
    // Groesster Winkel (Grad) zwischen Port-Achse und Wellenrichtung (Kardangelenk).
    public const float MaxShaftJointAngle = 45f;

    // Wellen-Port mit Kugelgelenk: nimmt eine Welle aus jeder Richtung an (kein Winkelzwang auf dieser Seite).
    // Die Gegenseite prueft weiter ihren eigenen Winkel. Wird z. B. von der Dorf-Windmuehle genutzt.
    [SerializeField] private bool shaftAnyAngle = false;

    public bool ShaftAnyAngle { get { return shaftAnyAngle; } set { shaftAnyAngle = value; } }

    private bool ShaftAngleOk(Port other)
    {
        Vector3 line = other.transform.position - transform.position;

        if (line.sqrMagnitude < 0.0001f)
            return true;

        bool mineOk = shaftAnyAngle || IsAdaptive || Vector3.Angle(transform.forward, line) <= MaxShaftJointAngle;
        bool theirsOk = other.shaftAnyAngle || other.IsAdaptive || Vector3.Angle(other.transform.forward, -line) <= MaxShaftJointAngle;
        return mineOk && theirsOk;
    }

    // Fuer die Anzeige: Winkel (Grad) zwischen der Port-Achse und der Wellenlinie zur Gegenseite.
    // Ports mit Kugelgelenk (Shaft Any Angle) melden -1 ("frei").
    public void ShaftAngles(Port other, out float mine, out float theirs)
    {
        Vector3 line = other.transform.position - transform.position;

        mine = (shaftAnyAngle || IsAdaptive) ? -1f : Vector3.Angle(transform.forward, line);
        theirs = (other.shaftAnyAngle || other.IsAdaptive) ? -1f : Vector3.Angle(other.transform.forward, -line);
    }

    public bool CanConnect(Port other)
    {
        if (other == null
            || other == this
            || IsConnected
            || other.IsConnected
            || (IsSameMachine(other) && !IsAutoWireLampPort() && !other.IsAutoWireLampPort()))
            return false;

        PortMedium mine = Medium;
        PortMedium theirs = other.Medium;

        // Zwei noch unbestimmte Universal-Ports: Es ist unklar, was das fuer eine
        // Leitung werden soll. Erst muss eine Seite einen festen Stoff haben.
        if (mine == PortMedium.Any && theirs == PortMedium.Any)
            return false;

        // Zwei feste Stoffe muessen gleich sein. Ein unbestimmter Port nimmt
        // den Stoff der Gegenseite an.
        if (mine != PortMedium.Any && theirs != PortMedium.Any && mine != theirs)
            return false;

        PortMedium result = mine != PortMedium.Any ? mine : theirs;

        // Schmelze passt nur an Schmelze (ein universeller Port kennt keine Metallart).
        if (result == PortMedium.Melt && (mine == PortMedium.Any || theirs == PortMedium.Any))
            return false;

        // Eine wellenfuehrende Verbindung geht nur zwischen zwei festen Wellen-Ports.
        // Ausnahme: Ein Universal-Port eines Verteilers (UniversalJunction) darf eine Welle aufnehmen,
        // dann wird der ganze Verteiler zum Wellen-Gelenk.
        if (result == PortMedium.Shaft
            && ((mine == PortMedium.Any && adaptive == null) || (theirs == PortMedium.Any && other.adaptive == null)))
            return false;

        // Wellen laufen gerade von Gelenk zu Gelenk: Zu steile Winkel zur Port-Achse gehen nicht.
        if (result == PortMedium.Shaft && !ShaftAngleOk(other))
            return false;

        // Strom ist immer beidseitig. Bei Wasser/Dampf/Russ muss Ein- an Ausgang
        // passen; beidseitige (universelle) Ports passen an alles.
        if (result == PortMedium.Power)
            return cableSize == other.cableSize;

        return Direction == PortDirection.Both
            || other.Direction == PortDirection.Both
            || Direction != other.Direction;
    }

    // "force" = Regeln ignorieren (nur fuer das Wiederherstellen gespeicherter Leitungen).
    public static bool TryConnect(Port a, Port b, bool force = false)
    {
        if (a == null)
            return false;

        if (force)
        {
            if (b == null || a == b || a.IsConnected || b.IsConnected)
                return false;
        }
        else if (!a.CanConnect(b))
        {
            return false;
        }

        a.Connected = b;
        b.Connected = a;
        ConnectionVersion++;

        // Wird der Lampen-Port einer automatisch verkabelten Lampe von Hand belegt, loest sich
        // die automatische Verbindung (die Lampe haengt dann nur noch am neuen Kabel).
        // Andere Ports im selben Prefab (z. B. weitere Stromanschluesse der Maschine) lassen die Auto-Kabel in Ruhe.
        if (!force)
        {
            ReleaseAutoWire(a);
            ReleaseAutoWire(b);
        }

        return true;
    }

    // Loest die Auto-Verkabelung, wenn "p" der von ihr benutzte Lampen-Port ist.
    private static void ReleaseAutoWire(Port p)
    {
        if (p == null)
            return;

        AutoWire[] wires = p.GetComponentsInParent<AutoWire>(true);

        for (int i = 0; i < wires.Length; i++)
        {
            if (wires[i].UsesLampPort(p))
                wires[i].RemoveByPlayer();
        }
    }

    // Gehoeren beide Ports zur selben Maschine? Nur dann ist eine Verbindung sinnlos.
    // Frueher zaehlte schon dasselbe Wurzel-Objekt (Szene/Zug) als "selbe Maschine";
    // dadurch liessen sich zwei im Editor platzierte Inline Devices nicht verbinden.
    private bool IsSameMachine(Port other)
    {
        if (transform.root != other.transform.root)
            return false;

        // Geschwister-Ports (z. B. Port_In und Port_Out eines Geraets) = dasselbe Geraet.
        if (transform.parent == other.transform.parent)
            return true;

        // Derselbe Besitzer zaehlt nur, wenn er nicht einfach das Wurzel-Objekt ist
        // (sonst waeren alle Geraete auf einem Fahrzeug "dieselbe Maschine").
        Component a = owner as Component;
        Component b = other.owner as Component;

        if (a != null && a == b && a.transform != a.transform.root)
            return true;

        return false;
    }

    // Gehoert dieser Port zu einer Lampe/einem Geraet mit AutoWire?
    // Dann darf er auch mit Ports derselben Maschine verbunden werden.
    private bool IsAutoWireLampPort()
    {
        return GetComponentInParent<AutoWire>() != null;
    }

    public void Disconnect()
    {
        if (Connected == null)
            return;

        Port other = Connected;
        Connected = null;
        Cable = null;
        other.Cable = null;

        if (other.Connected == this)
            other.Connected = null;

        ConnectionVersion++;
    }

    private void OnDestroy()
    {
        Disconnect();
    }

    // Kreis um die Z-Achse in der Ebene z (im aktuellen Gizmos.matrix-Raum).
    private static void DrawCircle(float z, float radius)
    {
        const int steps = 24;
        Vector3 previous = new Vector3(radius, 0f, z);

        for (int i = 1; i <= steps; i++)
        {
            float a = i * Mathf.PI * 2f / steps;
            Vector3 next = new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, z);
            Gizmos.DrawLine(previous, next);
            previous = next;
        }
    }

    // Laengslinien eines Zylinders zwischen z0 und z1.
    private static void DrawCylinderLines(float z0, float z1, float radius, int count)
    {
        for (int i = 0; i < count; i++)
        {
            float a = i * Mathf.PI * 2f / count;
            float x = Mathf.Cos(a) * radius;
            float y = Mathf.Sin(a) * radius;
            Gizmos.DrawLine(new Vector3(x, y, z0), new Vector3(x, y, z1));
        }
    }

    private void OnDrawGizmos()
    {
        switch (medium)
        {
            case PortMedium.Water:
                Gizmos.color = new Color(0.2f, 0.5f, 1f);
                break;
            case PortMedium.Steam:
                Gizmos.color = new Color(0.9f, 0.9f, 0.95f);
                break;
            case PortMedium.Power:
                Gizmos.color = new Color(1f, 0.85f, 0.1f);
                break;
            default:
                Gizmos.color = new Color(0.45f, 0.35f, 0.3f);
                break;
        }

        if (medium == PortMedium.Power)
        {
            // Strom-Ports: Die Kugel ist nur noch ein blasser Punkt. Dafuer zeigt ein durchsichtiger Zylinder die
            // ECHTE Groesse und Richtung des Steckers (samt Skalierung der Objekte darueber) und eine Scheibe die der Steckdose.
            Color baseColor = Gizmos.color;

            Color faint = baseColor;
            faint.a = 0.15f;
            Gizmos.color = faint;
            Gizmos.DrawSphere(transform.position, 0.04f);

            float s = cableSize == PortCableSize.Small ? 0.45f : 1f;

            // Stecker und Steckdose haben ihre echte Groesse in Metern (Skalierung der Eltern wird ausgeglichen).
            s *= plugScale;
            Gizmos.matrix = Matrix4x4.TRS(transform.position + transform.rotation * plugOffset, transform.rotation, Vector3.one * s);

            // Alles wird mit Linien gezeichnet (keine Unity-Standardmeshes), damit die Masse GENAU denen der Anzeige im Spiel entsprechen.
            // Steckdose (freier Anschluss): flache Scheibe, mehrere Ringe fuellen sie auf.
            float plateR = PowerPlugVisual.SocketRadius;
            float plateH = PowerPlugVisual.SocketHeight;

            Gizmos.color = baseColor;

            for (int ring = 1; ring <= 4; ring++)
            {
                float r = plateR * ring / 4f;
                DrawCircle(0f, r);
                DrawCircle(plateH, r);
            }

            DrawCylinderLines(0f, plateH, plateR, 8);

            // Stecker (belegter Anschluss): nur blasses Drahtgitter.
            Color wire = baseColor;
            wire.a = 0.45f;
            Gizmos.color = wire;

            DrawCircle(0f, PowerPlugVisual.PlugRadius);
            DrawCircle(PowerPlugVisual.PlugLength, PowerPlugVisual.PlugRadius);
            DrawCylinderLines(0f, PowerPlugVisual.PlugLength, PowerPlugVisual.PlugRadius, 6);

            Gizmos.matrix = Matrix4x4.identity;
        }
        else
        {
            Gizmos.DrawSphere(transform.position, 0.08f);
        }

        Gizmos.DrawLine(
            transform.position,
            transform.position + transform.forward * 0.3f
        );
    }
}