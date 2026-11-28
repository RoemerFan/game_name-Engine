using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  RailSignal: Blocksignal an der Strecke.
//
//  So benutzt du es:
//   - Das Skript auf ein Prefab legen (leeres Objekt genuegt, ein Modell ist optional) und neben das Gleis stellen.
//   - Die BLAUE Z-Achse (Pfeil nach vorn) zeigt in die FAHRTRICHTUNG, die das Signal bewacht.
//     Die Lampen schauen dem ankommenden Zug entgegen (also nach hinten, -Z).
//   - Das Signal sucht beim Start das naechste Gleisstueck (hoechstens "Max Track Distance" Meter entfernt).
//
//  Was es tut:
//   - ROT, solange im Block dahinter (bis zum naechsten Signal derselben Richtung, hoechstens "Block Length"
//     Meter) ein Fahrzeug steht oder faehrt. Sonst GRUEN.
//   - NPC-Zuege (NpcTrain) halten vor einem roten Signal. Spielerzuege MUESSEN selbst bremsen:
//     das Signal zeigt nur an (spaeter: Strafen/Unfaelle).
//
//  Aussehen (optional): "Red Lamp Object" / "Green Lamp Object" auf eigene Modelle legen (wird ein-/ausgeschaltet).
//  Sonst baut das Skript einen einfachen Mast mit zwei Lampen.
// =====================================================================
public class RailSignal : MonoBehaviour
{
    public static readonly List<RailSignal> All = new List<RailSignal>();

    [Header("Block")]
    [Tooltip("So weit (Meter) schaut das Signal hinter sich auf freie Strecke.")]
    [Min(10f)] public float blockLength = 120f;

    [Tooltip("So weit darf das Signal vom Gleis entfernt stehen (Meter).")]
    [Min(0.5f)] public float maxTrackDistance = 6f;

    [Header("Aussehen (optional)")]
    public GameObject redLampObject;
    public GameObject greenLampObject;

    [Tooltip("Ohne eigenes Modell: Hoehe des Platzhalter-Mastes (Meter).")]
    [Min(1f)] public float fallbackHeight = 3.2f;

    // Bindung ans Gleis.
    private int edge = -1;
    private float dist;
    private int dir = 1;
    private float nextBind;
    private float nextCheck;

    private bool stop;
    private Material redOn, redOff, greenOn, greenOff;
    private Renderer redRenderer, greenRenderer;

    public bool IsBound { get { return edge >= 0; } }
    public bool IsStop { get { return stop; } }

    private void OnEnable()
    {
        if (!All.Contains(this))
            All.Add(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
    }

    private void Start()
    {
        if (redLampObject == null && greenLampObject == null && GetComponentInChildren<Renderer>() == null)
            BuildFallback();

        ApplyVisual();
    }

    // Wacht dieses Signal an dieser Stelle fuer einen Zug, der in "travelDir" faehrt?
    // step = Laenge des Pruefschritts des Fragenden (Meter).
    public bool Controls(int onEdge, int travelDir, float atDist, float step)
    {
        if (edge < 0 || onEdge != edge || travelDir != dir)
            return false;

        float ahead = (dist - atDist) * travelDir;
        return ahead >= 0f && ahead < step;
    }

    private void Update()
    {
        if (Time.time >= nextBind)
        {
            nextBind = Time.time + 3f;
            Bind();
        }

        if (Time.time < nextCheck)
            return;

        nextCheck = Time.time + 0.2f;

        bool newStop = edge >= 0 && BlockOccupied();

        if (newStop != stop)
        {
            stop = newStop;
            ApplyVisual();
        }
    }

    // Sucht das naechste Gleis und die Fahrtrichtung.
    private void Bind()
    {
        TrackManager m = TrackManager.Instance;

        if (m == null)
            return;

        int e;
        float d, distance;

        if (!m.Network.Project(transform.position, out e, out d, out distance) || distance > maxTrackDistance)
        {
            edge = -1;
            return;
        }

        TrackEdge te;

        if (!m.Network.edges.TryGetValue(e, out te))
        {
            edge = -1;
            return;
        }

        Vector3 pos, tan;
        te.Evaluate(d, out pos, out tan);

        Vector3 fwd = transform.forward;
        fwd.y = 0f;
        tan.y = 0f;

        edge = e;
        dist = d;
        dir = Vector3.Dot(fwd, tan) >= 0f ? 1 : -1;
    }

    // Steht im Block hinter dem Signal ein Fahrzeug?
    private bool BlockOccupied()
    {
        TrackManager m = TrackManager.Instance;

        if (m == null)
            return false;

        TrackNetwork net = m.Network;

        TrackPos p = new TrackPos();
        p.edge = edge;
        p.dist = dist;
        p.dir = dir;

        const float step = 4f;

        // Etwas hinter das Signal beginnen, damit ein Zug, der davor wartet, nicht selbst "den Block belegt".
        if (!net.Move(ref p, 1f))
            return false;

        for (float d = 0f; d < blockLength; d += step)
        {
            TrackEdge te;

            if (!net.edges.TryGetValue(p.edge, out te))
                return false;

            Vector3 pos, tan;
            te.Evaluate(p.dist, out pos, out tan);

            for (int i = 0; i < TrainCar.All.Count; i++)
            {
                TrainCar car = TrainCar.All[i];

                if (car == null)
                    continue;

                Vector3 delta = car.transform.position - pos;

                if (Mathf.Abs(delta.y) > 2f)
                    continue;

                delta.y = 0f;

                float radius = Mathf.Max(car.EndDist(0), car.EndDist(1)) + 0.5f;

                if (delta.magnitude < radius)
                    return true;
            }

            // Naechstes Signal derselben Richtung beendet den Block.
            for (int i = 0; i < All.Count; i++)
            {
                RailSignal s = All[i];

                if (s != null && s != this && s.Controls(p.edge, p.dir, p.dist, step + 0.1f))
                    return false;
            }

            if (!net.Move(ref p, step))
                return false;
        }

        return false;
    }

    // ---------- Aussehen ----------

    private void ApplyVisual()
    {
        if (redLampObject != null)
            redLampObject.SetActive(stop);

        if (greenLampObject != null)
            greenLampObject.SetActive(!stop);

        if (redRenderer != null)
            redRenderer.sharedMaterial = stop ? redOn : redOff;

        if (greenRenderer != null)
            greenRenderer.sharedMaterial = stop ? greenOff : greenOn;
    }

    // Einfacher Mast mit Kopf und zwei Lampen (in echten Metern, Skalierung des Objekts wird ausgeglichen).
    private void BuildFallback()
    {
        Vector3 ls = transform.lossyScale;
        Vector3 inv = new Vector3(1f / Mathf.Max(0.0001f, Mathf.Abs(ls.x)), 1f / Mathf.Max(0.0001f, Mathf.Abs(ls.y)), 1f / Mathf.Max(0.0001f, Mathf.Abs(ls.z)));

        GameObject root = new GameObject("SignalPlatzhalter");
        root.transform.SetParent(transform, false);
        root.transform.localScale = inv;

        Material dark = TrackManager.MakeMaterial(new Color(0.15f, 0.15f, 0.17f), 0.2f);
        redOn = TrackManager.MakeMaterial(new Color(1f, 0.1f, 0.05f), 0.9f);
        redOff = TrackManager.MakeMaterial(new Color(0.25f, 0.04f, 0.03f), 0.1f);
        greenOn = TrackManager.MakeMaterial(new Color(0.1f, 1f, 0.2f), 0.9f);
        greenOff = TrackManager.MakeMaterial(new Color(0.03f, 0.2f, 0.05f), 0.1f);

        // Mast
        GameObject pole = Part(root.transform, PrimitiveType.Cube, "Mast", new Vector3(0f, fallbackHeight * 0.5f, 0f), new Vector3(0.12f, fallbackHeight, 0.12f), dark);

        // Kopf (die Lampen schauen nach hinten, -Z, dem Zug entgegen)
        float headY = fallbackHeight - 0.45f;
        Part(root.transform, PrimitiveType.Cube, "Kopf", new Vector3(0f, headY, 0f), new Vector3(0.4f, 0.9f, 0.2f), dark);

        GameObject red = Part(root.transform, PrimitiveType.Sphere, "LampeRot", new Vector3(0f, headY + 0.2f, -0.12f), Vector3.one * 0.22f, redOff);
        GameObject green = Part(root.transform, PrimitiveType.Sphere, "LampeGruen", new Vector3(0f, headY - 0.2f, -0.12f), Vector3.one * 0.22f, greenOn);

        redRenderer = red.GetComponent<Renderer>();
        greenRenderer = green.GetComponent<Renderer>();
    }

    private static GameObject Part(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 scale, Material mat)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = name;
        Collider c = g.GetComponent<Collider>();

        if (c != null)
            Destroy(c);

        g.transform.SetParent(parent, false);
        g.transform.localPosition = localPos;
        g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = mat;
        return g;
    }

    // Im Editor: Pfeil in die bewachte Fahrtrichtung.
    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.9f);
        Vector3 a = transform.position + Vector3.up * 0.5f;
        Vector3 b = a + transform.forward * 4f;
        Gizmos.DrawLine(a, b);
        Gizmos.DrawSphere(b, 0.2f);
    }
}