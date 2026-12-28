using System.Collections.Generic;
using UnityEngine;

// Eine sichtbare Leitung (Rohr oder Kabel) zwischen zwei Ports.
// Wird vom PipeBuilder erzeugt.
//
// Aufbau der Linie:
//   Port A -> kurzes gerades Stueck -> sanfte Kurve -> kurzes gerades Stueck -> Port B
// Die Kurve ist eine "Bezier-Kurve": Sie verlaesst jeden Port genau in dessen
// Blickrichtung (blaue Z-Achse) und biegt dann weich zum anderen Port.
// Aus der Linie wird ein einziges rundes Rohr-Mesh gebaut (statt vieler Zylinder).
//
// Strom-Kabel haben zusaetzlich eine Leistungsgrenze: Bei Ueberlast erhitzen
// sie sich (Farbe wird roter) und brennen irgendwann durch.
public class Pipe : MonoBehaviour
{
    // Wie rund der Querschnitt ist (mehr Ecken = runder, aber mehr Dreiecke).
    private const int PipeSides = 12;
    private const int CableSides = 8;

    public Port PortA { get; private set; }
    public Port PortB { get; private set; }

    // 0 = keine Grenze (normale Rohre).
    public float RatingKW { get; private set; }
    public float LoadKW { get; private set; }

    // 0 = kalt, 1 = durchgebrannt.
    public float Heat { get; private set; }

    // Durchgebrannt: Das Kabel ist in zwei Reste zerfallen, die noch in den Ports stecken.
    public bool IsBurnt { get; private set; }

    private readonly List<GameObject> stubObjects = new List<GameObject>();
    private readonly List<Vector3[]> stubPaths = new List<Vector3[]>();
    private readonly List<Port> stubPorts = new List<Port>();
    private readonly List<Mesh> stubMeshes = new List<Mesh>();

    public int StubCount { get { return stubPorts.Count; } }
    public Vector3[] GetStubPath(int i) { return stubPaths[i]; }
    public Port GetStubPort(int i) { return stubPorts[i]; }
    public bool HasStub(Port p) { return stubPorts.Contains(p); }

    // Ein Kurzschluss belastet dieses Kabel weit ueber seine Grenze (vom PowerGrid aufgerufen).
    // Faktor 4: Das Kabel brennt nach ca. 1-2 Sekunden durch, eine Sicherung (loest schneller aus) kommt ihm zuvor.
    public void ReportShort()
    {
        if (IsBurnt || RatingKW <= 0f)
            return;

        reportedFlow = Mathf.Max(reportedFlow, RatingKW * 4f);
    }

    private float tripSecondsAtDouble = 6f;
    private float coolSeconds = 10f;
    private float reportedFlow;
    private Color baseColor;
    private bool hover;

    // Alle Leitungen der Szene (auch die automatisch gebauten Lampenkabel von AutoWire), damit man jede anvisieren kann.
    public static readonly List<Pipe> All = new List<Pipe>();

    // Gesetzt bei Kabeln, die ein AutoWire gebaut hat: Das Entfernen laeuft dann ueber dieses Skript.
    public AutoWire AutoOwner { get; set; }

    private void OnEnable()
    {
        if (!All.Contains(this))
            All.Add(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
    }

    // Mittellinie der Leitung in Weltkoordinaten (zum Anvisieren und Entfernen) und Rohrradius.
    public Vector3[] PathPoints { get; private set; }
    public float TubeRadius { get; private set; }

    // Hebt die Leitung hell hervor, solange der Spieler sie anvisiert (Leitungsmodus).
    public void SetHover(bool on)
    {
        hover = on;

        if (material == null)
            return;

        // Rohre mit Leistungsgrenze faerben sich in Update selbst; hier nur die einfachen.
        if (RatingKW <= 0f || IsBurnt)
            material.color = on ? Color.Lerp(baseColor, Color.white, 0.6f) : baseColor;
    }
    private Material material;
    private Mesh mesh;

    // Wellen drehen sich sichtbar: ein Streifenmuster wandert um das Rohr (siehe ShaftGrid).
    private bool isShaft;
    private float spinOffset;
    private static Texture2D shaftTexture;
    private const float ShaftVisualFactor = 0.04f;

    // Standard-Material der Pipeline, einmal geliehen und fuer alle Leitungen genutzt.
    private static Material sharedBaseMaterial;

    // Baut die Leitung. "bendStrength" bestimmt, wie weit die Kurve ausholt
    // (klein = enge Kurve, gross = weiter Bogen).
    // "sagPerMeter" laesst die Leitung durchhaengen: 0 = starr, 0.08 = pro Meter
    // waagerechter Strecke haengt sie 8 cm durch. "maxSag" begrenzt das (in Metern).
    public void Build(
        Port a, Port b, float radius, float stubLength, Color color,
        float bendStrength = 0.4f, float sagPerMeter = 0f, float maxSag = 1.5f,
        Transform[] via = null, bool avoidObstacles = false)
    {
        PortA = a;
        PortB = b;
        baseColor = color;

        // 1) Verlauf der Mittellinie berechnen.
        // Wellen sind immer gerade (Kardangelenke an den Enden), alles andere wird weich gebogen.
        // Medium (nicht RawMedium): Auch ein Universal-Verteiler, an dem eine Welle haengt, fuehrt eine Welle.
        bool shaft = a.Medium == PortMedium.Shaft || b.Medium == PortMedium.Shaft;

        List<Vector3> path = shaft
            ? BuildShaftPath(a, b, radius)
            : (via != null && via.Length > 0
                ? BuildViaPath(a, b, stubLength, via)
                : BuildPath(a, b, stubLength, bendStrength, sagPerMeter, maxSag, radius));

        // Optional: Hindernissen (Zug, Maschinen, Boden) ausweichen, statt hindurchzulaufen.
        if (avoidObstacles && !shaft)
            path = AvoidObstacles(path, radius, a, b);

        PathPoints = path.ToArray();
        TubeRadius = radius;

        // 2) Aus der Mittellinie ein rundes Rohr formen.
        int sides = radius < 0.012f ? 6 : (radius < 0.03f ? CableSides : PipeSides);
        mesh = BuildTube(path, radius, sides);

        // 3) Mesh und Material anbringen.
        material = new Material(GetBaseMaterial());
        material.color = color;

        if (shaft)
        {
            isShaft = true;
            material.mainTexture = GetShaftTexture();
            BuildShaftFittings(a, b, radius);
            BuildShaftFittings(b, a, radius);
        }

        MeshFilter filter = gameObject.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;

        MeshRenderer meshRenderer = gameObject.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = material;
    }

    // ---------- Wellen: gerade Stange mit Gelenken ----------

    // Laenge des Anschlussstuecks zwischen Port und Gelenkmitte.
    private static float JointLength(float radius)
    {
        return Mathf.Max(0.07f, radius * 1.8f);
    }

    // Die Welle laeuft in einer geraden Linie von Gelenk zu Gelenk. Das Gelenk sitzt ein Stueck vor dem Port.
    private static List<Vector3> BuildShaftPath(Port a, Port b, float radius)
    {
        float jl = JointLength(radius);
        Vector3 start = a.transform.position + a.transform.forward * jl;
        Vector3 end = b.transform.position + b.transform.forward * jl;

        // Zu kurz fuer eine Rohrberechnung: etwas verlaengern.
        if ((end - start).sqrMagnitude < 0.0004f)
            end = start + (b.transform.position - a.transform.position).normalized * 0.02f + Vector3.up * 0.0001f;

        List<Vector3> path = new List<Vector3>();
        path.Add(start);
        path.Add(end);
        return path;
    }

    // Anschlussstueck an einem Port: immer ein Flansch an der Maschine.
    // Verlaeuft die Welle schraeg zur Achse des Ports, erklaert ein Kreuzgelenk den Knick.
    private void BuildShaftFittings(Port port, Port other, float radius)
    {
        Vector3 pos = port.transform.position;
        Vector3 axis = port.transform.forward;
        Vector3 toOther = other.transform.position + other.transform.forward * JointLength(radius) - pos;

        // Richtung der Welle von diesem Gelenk aus gesehen.
        float jl = JointLength(radius);
        Vector3 jointCenter = pos + axis * jl;
        Vector3 shaftDir = (other.transform.position + other.transform.forward * jl - jointCenter);
        shaftDir = shaftDir.sqrMagnitude > 0.000001f ? shaftDir.normalized : axis;

        float angle = Vector3.Angle(axis, shaftDir);

        Material dark = FittingMaterial(new Color(0.2f, 0.2f, 0.22f));
        Material steel = FittingMaterial(new Color(0.62f, 0.64f, 0.68f));

        // Flansch (Scheibe) an der Maschine
        FittingCylinder("Flansch", pos + axis * 0.012f, axis, radius * 2.4f, 0.024f, dark);

        if (angle < 2f)
        {
            // Gerade: nur eine Muffe ueber dem Anschlussstueck.
            FittingCylinder("Muffe", pos + axis * (jl * 0.5f), axis, radius * 1.4f, jl, steel);
            return;
        }

        // Schraeg: Gelenkgabel am Port, Kreuzgelenk als Kugel, Gabel an der Welle.
        FittingCylinder("Gelenknabe", pos + axis * (jl * 0.5f), axis, radius * 1.3f, jl, dark);

        GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ball.name = "Kreuzgelenk";
        ball.transform.SetParent(transform, true);
        ball.transform.position = jointCenter;
        ball.transform.localScale = Vector3.one * radius * 3.4f;
        ball.GetComponent<Renderer>().sharedMaterial = steel;
        Destroy(ball.GetComponent<Collider>());

        FittingCylinder("Gabel", jointCenter + shaftDir * (jl * 0.5f), shaftDir, radius * 1.3f, jl, dark);
    }

    private readonly List<Material> fittingMaterials = new List<Material>();

    private Material FittingMaterial(Color color)
    {
        Material m = new Material(GetBaseMaterial());
        m.color = color;
        fittingMaterials.Add(m);
        return m;
    }

    // Zylinder entlang einer Richtung (Mitte, Richtung, Durchmesser, Laenge).
    private void FittingCylinder(string name, Vector3 center, Vector3 direction, float diameter, float length, Material m)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        g.name = name;
        g.transform.SetParent(transform, true);
        g.transform.position = center;
        g.transform.rotation = Quaternion.FromToRotation(Vector3.up, direction);
        g.transform.localScale = new Vector3(diameter, length * 0.5f, diameter);
        g.GetComponent<Renderer>().sharedMaterial = m;
        Destroy(g.GetComponent<Collider>());
    }

    // Macht aus der Leitung ein Kabel mit Leistungsgrenze.
    public void ConfigureCable(float ratingKW, float tripSeconds)
    {
        RatingKW = ratingKW;
        tripSecondsAtDouble = tripSeconds;
    }

    // Das Stromnetz meldet hier die Leistung, die gerade durchfliesst.
    public void ReportFlow(float kw)
    {
        reportedFlow = kw;
    }

    private void Update()
    {
        // Durchgebrannt: Reste an entfernten Maschinen verschwinden, der Rest bleibt stehen.
        if (IsBurnt)
        {
            for (int i = stubPorts.Count - 1; i >= 0; i--)
            {
                if (stubPorts[i] != null)
                    continue;

                Destroy(stubObjects[i]);

                if (stubMeshes[i] != null)
                    Destroy(stubMeshes[i]);

                stubObjects.RemoveAt(i);
                stubPaths.RemoveAt(i);
                stubPorts.RemoveAt(i);
                stubMeshes.RemoveAt(i);
            }

            if (stubPorts.Count == 0)
                Destroy(gameObject);

            return;
        }

        // Wird eine der Maschinen entfernt, verschwindet die Leitung.
        if (PortA == null || PortB == null)
        {
            Destroy(gameObject);
            return;
        }

        // Welle: das Streifenmuster dreht sich mit der Drehzahl.
        if (isShaft && material != null)
        {
            float rpm = ShaftGrid.RpmAt(PortA);
            spinOffset = Mathf.Repeat(spinOffset + rpm / 60f * ShaftVisualFactor * Time.deltaTime, 1f);
            material.mainTextureOffset = new Vector2(spinOffset, 0f);
            return;
        }

        // Rohre ohne Leistungsgrenze sind hier fertig.
        if (RatingKW <= 0f)
            return;

        // Gemeldete Last uebernehmen und fuer das naechste Bild zuruecksetzen.
        LoadKW = reportedFlow;
        reportedFlow = 0f;

        // Waermemodell: Ueber der Grenze heizt sich das Kabel auf, darunter kuehlt es ab.
        Heat = Overload.Step(
            Heat, LoadKW, RatingKW,
            tripSecondsAtDouble, coolSeconds, Time.deltaTime
        );

        // Warnung: Ein heisses Kabel knistert und sprueht Funken, bevor es durchbrennt.
        if (Heat > 0.4f && PathPoints != null && PathPoints.Length > 1 && Random.value < Heat * 3f * Time.deltaTime)
        {
            Vector3 sparkPoint = PathPoints[Random.Range(0, PathPoints.Length)];
            ElectricFx.Sparks(sparkPoint, 3, 1.8f);

            if (Heat > 0.6f)
                ElectricFx.Crackle(sparkPoint, 0.25f);
        }

        // Je heisser, desto roter.
        if (material != null)
        {
            Color heated = Color.Lerp(
                baseColor,
                new Color(1f, 0.15f, 0.05f),
                Heat
            );

            material.color = hover ? Color.Lerp(heated, Color.white, 0.6f) : heated;
        }

        // Voll aufgeheizt: Kabel brennt durch.
        if (Heat >= 1f)
        {
            // Im Mehrspieler entscheidet der Host. Mitspieler warten auf seinen Befehl.
            if (NetSync.Mode == NetMode.Client)
            {
                Heat = 1f;
                return;
            }

            Debug.LogWarning(
                "Kabel durchgebrannt! (" + LoadKW.ToString("F1")
                + " kW bei " + RatingKW.ToString("F0") + " kW)",
                this
            );

            PowerGrid.LogEvent(Loc.T("grid.event.cable",
                LoadKW.ToString("F1"), RatingKW.ToString("F0")), 2);

            // Das Kabel brennt durch: Es bleibt als zwei Reste in den Steckern haengen.
            NetSync.BurnPipe(this);
        }
    }

    // ---------- Durchgebrannt ----------

    // Trennt das Kabel und laesst an jedem Stecker einen angekohlten Rest nach unten haengen.
    // Die Ports bleiben belegt (Port.Stub), bis der Spieler beide Reste einzeln entfernt hat.
    public void Burn()
    {
        if (IsBurnt || PortA == null || PortB == null)
            return;

        IsBurnt = true;
        Heat = 1f;

        Port a = PortA;
        Port b = PortB;

        // Stromkreis trennen (Netz baut sich neu auf), danach beide Ports als "Rest steckt" markieren.
        a.Disconnect();
        a.Stub = this;
        b.Stub = this;

        // Das durchgehende Kabel ausblenden.
        MeshRenderer whole = GetComponent<MeshRenderer>();

        if (whole != null)
            whole.enabled = false;

        if (material != null)
        {
            baseColor = new Color(0.12f, 0.1f, 0.08f);
            material.color = baseColor;
        }

        BuildStub(a);
        BuildStub(b);

        // Funken und Knall an beiden Enden.
        ElectricFx.Sparks(a.transform.position, 14, 3.5f);
        ElectricFx.Sparks(b.transform.position, 14, 3.5f);
        ElectricFx.Bang(Vector3.Lerp(a.transform.position, b.transform.position, 0.5f), 1f);
    }

    // Stellt beim Laden eines Spielstands einen einzelnen Kabelrest wieder her.
    public void InitBurntStub(Port p, float radius, float ratingKW)
    {
        IsBurnt = true;
        Heat = 1f;
        PortA = p;
        TubeRadius = radius;
        RatingKW = ratingKW;

        material = new Material(GetBaseMaterial());
        baseColor = new Color(0.12f, 0.1f, 0.08f);
        material.color = baseColor;

        p.Stub = this;
        BuildStub(p);
    }

    // Ein kurzes Stueck Kabel, das aus dem Port kommt und herunterbaumelt.
    private void BuildStub(Port p)
    {
        Vector3 start = p.transform.position;
        Vector3 forward = p.transform.forward;

        List<Vector3> path = new List<Vector3>();
        const int steps = 8;

        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            path.Add(start + forward * (0.16f * Mathf.Sin(t * 1.3f)) + Vector3.down * (0.32f * t * t));
        }

        Mesh m = BuildTube(path, TubeRadius, TubeRadius < 0.012f ? CableSides : CableSides);

        GameObject g = new GameObject("Kabelrest");
        g.transform.SetParent(transform, false);
        g.AddComponent<MeshFilter>().sharedMesh = m;
        MeshRenderer r = g.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;

        stubObjects.Add(g);
        stubPaths.Add(path.ToArray());
        stubPorts.Add(p);
        stubMeshes.Add(m);
    }

    // Spieler entfernt den Rest an diesem Port. Sind beide weg, verschwindet auch das Kabelobjekt.
    public void RemoveStub(Port p)
    {
        int i = stubPorts.IndexOf(p);

        if (i < 0)
            return;

        Destroy(stubObjects[i]);

        if (stubMeshes[i] != null)
            Destroy(stubMeshes[i]);

        stubObjects.RemoveAt(i);
        stubPaths.RemoveAt(i);
        stubPorts.RemoveAt(i);
        stubMeshes.RemoveAt(i);

        if (p != null && p.Stub == this)
            p.ReleaseStub();

        if (stubPorts.Count == 0)
            Destroy(gameObject);
    }

    // ---------- Verlauf ----------

    // Liefert die Punkte der Mittellinie von Port A nach Port B.
    private static List<Vector3> BuildPath(
        Port a, Port b, float stubLength, float bendStrength,
        float sagPerMeter, float maxSag, float radius)
    {
        Vector3 start = a.CablePoint;
        Vector3 end = b.CablePoint;

        // Richtung, in die jeder Port zeigt (blaue Z-Achse).
        Vector3 dirA = a.transform.forward;
        Vector3 dirB = b.transform.forward;

        // Kurzes gerades Stueck aus jedem Port heraus.
        Vector3 curveStart = start + dirA * stubLength;
        Vector3 curveEnd = end + dirB * stubLength;

        // Die beiden "Griffe" der Kurve: Sie ziehen die Linie aus den Ports
        // heraus in deren Blickrichtung. Je laenger, desto weiter der Bogen.
        float span = Vector3.Distance(curveStart, curveEnd);
        float handle = Mathf.Max(0.05f, span * Mathf.Clamp(bendStrength, 0.1f, 0.8f));
        Vector3 handleA = curveStart + dirA * handle;
        Vector3 handleB = curveEnd + dirB * handle;

        // Je laenger die Kurve, desto mehr Zwischenpunkte.
        int segments = Mathf.Clamp(Mathf.CeilToInt(span * 8f), 8, 48);

        // Wie tief die Leitung in der Mitte durchhaengt: Je weiter die waagerechte
        // Strecke, desto mehr. Senkrechte Leitungen haengen nicht durch.
        Vector3 flat = curveEnd - curveStart;
        flat.y = 0f;
        float sagDepth = Mathf.Min(flat.magnitude * sagPerMeter, maxSag);

        List<Vector3> path = new List<Vector3>();
        AddPoint(path, start);

        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            Vector3 point = Bezier(curveStart, handleA, handleB, curveEnd, t);

            if (sagDepth > 0.001f)
                point = ApplySag(point, t, sagDepth, radius);

            AddPoint(path, point);
        }

        AddPoint(path, end);
        return path;
    }

    // Weg ueber feste Wegpunkte (Kind-Objekte, die du selbst platzierst): weiche Kurve durch Port, Wegpunkte, Port.
    private static List<Vector3> BuildViaPath(Port a, Port b, float stubLength, Transform[] via)
    {
        List<Vector3> ctrl = new List<Vector3>();
        ctrl.Add(a.CablePoint);
        ctrl.Add(a.CablePoint + a.transform.forward * stubLength);

        for (int i = 0; i < via.Length; i++)
        {
            if (via[i] != null)
                ctrl.Add(via[i].position);
        }

        ctrl.Add(b.CablePoint + b.transform.forward * stubLength);
        ctrl.Add(b.CablePoint);

        // Catmull-Rom-Kurve durch alle Punkte.
        List<Vector3> path = new List<Vector3>();
        AddPoint(path, ctrl[0]);

        for (int i = 0; i < ctrl.Count - 1; i++)
        {
            Vector3 p0 = ctrl[Mathf.Max(0, i - 1)];
            Vector3 p1 = ctrl[i];
            Vector3 p2 = ctrl[i + 1];
            Vector3 p3 = ctrl[Mathf.Min(ctrl.Count - 1, i + 2)];

            int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(p1, p2) * 10f), 2, 16);

            for (int k = 1; k <= steps; k++)
            {
                float t = (float)k / steps;
                float t2 = t * t;
                float t3 = t2 * t;

                Vector3 pt = 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
                AddPoint(path, pt);
            }
        }

        return path;
    }

    // Schiebt die Leitung aus festen Hindernissen heraus (Zugkoerper, Maschinen, Boden) und glaettet sie dabei:
    // wie ein Seil, das sich um die Kante legt. Spieler zaehlen nicht. Die ersten und letzten Zentimeter bleiben am Port.
    // Grenzen: Es werden nur Collider beruecksichtigt, die Unity fuer Durchdringung berechnen kann
    // (Box, Kugel, Kapsel, konvexe Mesh-Collider); bei sehr tiefen Hindernissen kann die Leitung auf der falschen Seite landen.
    private static List<Vector3> AvoidObstacles(List<Vector3> original, float radius, Port portA, Port portB)
    {
        if (original.Count < 3)
            return original;

        // Dichter machen (hoechstens 5 cm zwischen den Punkten).
        List<Vector3> p = new List<Vector3>();
        p.Add(original[0]);

        for (int i = 1; i < original.Count; i++)
        {
            Vector3 from = original[i - 1];
            Vector3 to = original[i];
            int n = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / 0.05f));

            for (int k = 1; k <= n; k++)
                p.Add(Vector3.Lerp(from, to, (float)k / n));
        }

        GameObject probeObject = new GameObject("CableProbe");
        probeObject.hideFlags = HideFlags.HideAndDontSave;
        probeObject.transform.position = new Vector3(0f, -10000f, 0f);
        SphereCollider probe = probeObject.AddComponent<SphereCollider>();
        probe.radius = radius + 0.008f;

        Vector3 startPoint = p[0];
        Vector3 endPoint = p[p.Count - 1];
        const float holdNearPort = 0.12f;

        // Die beiden Maschinen, an denen das Kabel steckt, sind keine Hindernisse: Das Kabel liegt ohnehin an ihnen an,
        // und Ausweichen aus der eigenen Maschine (oder dem Halter) ergaebe wilde Schleifen.
        PlacedMachine machineA = portA != null ? portA.GetComponentInParent<PlacedMachine>() : null;
        PlacedMachine machineB = portB != null ? portB.GetComponentInParent<PlacedMachine>() : null;

        // Kein Punkt darf weiter als so viel (Meter) von seiner urspruenglichen Lage weg: Das Kabel soll nur
        // ein Stueck ausweichen, nicht in grossen Bogen um alles herumlaufen.
        const float maxDisplacement = 0.25f;
        Vector3[] origin = p.ToArray();

        for (int iteration = 0; iteration < 14; iteration++)
        {
            // Glaetten (nicht in der letzten Runde, damit das Ergebnis frei von Hindernissen endet).
            if (iteration < 13)
            {
                Vector3[] copy = p.ToArray();

                for (int i = 1; i < p.Count - 1; i++)
                    p[i] = Vector3.Lerp(copy[i], (copy[i - 1] + copy[i + 1]) * 0.5f, 0.35f);
            }

            for (int i = 1; i < p.Count - 1; i++)
            {
                if ((p[i] - startPoint).sqrMagnitude < holdNearPort * holdNearPort ||
                    (p[i] - endPoint).sqrMagnitude < holdNearPort * holdNearPort)
                    continue;

                Collider[] hits = Physics.OverlapSphere(p[i], probe.radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

                for (int h = 0; h < hits.Length; h++)
                {
                    Collider other = hits[h];

                    if (other == null || other == probe || other is CharacterController ||
                        other.GetComponentInParent<FirstPersonController>() != null ||
                        other.GetComponentInParent<RemotePlayer>() != null)
                        continue;

                    PlacedMachine otherMachine = other.GetComponentInParent<PlacedMachine>();

                    if (otherMachine != null && (otherMachine == machineA || otherMachine == machineB))
                        continue;

                    Vector3 direction;
                    float distance;

                    if (Physics.ComputePenetration(
                            probe, p[i], Quaternion.identity,
                            other, other.transform.position, other.transform.rotation,
                            out direction, out distance))
                    {
                        p[i] += direction * (distance + 0.003f);

                        // Auslenkung begrenzen.
                        Vector3 offset = p[i] - origin[i];

                        if (offset.sqrMagnitude > maxDisplacement * maxDisplacement)
                            p[i] = origin[i] + offset.normalized * maxDisplacement;
                    }
                }
            }
        }

        Object.Destroy(probeObject);

        // Auf ungefaehr 3 cm Abstand ausduennen, damit das Rohr nicht unnoetig viele Ringe bekommt.
        List<Vector3> result = new List<Vector3>();
        AddPoint(result, p[0]);

        for (int i = 1; i < p.Count - 1; i++)
        {
            if ((p[i] - result[result.Count - 1]).sqrMagnitude >= 0.03f * 0.03f)
                AddPoint(result, p[i]);
        }

        AddPoint(result, p[p.Count - 1]);
        return result;
    }

    // Senkt einen Punkt der Kurve nach unten ab. In der Mitte (t = 0.5) ist die
    // Absenkung am groessten, an den Enden null, dort sitzt die Leitung am Stecker.
    private static Vector3 ApplySag(Vector3 point, float t, float sagDepth, float radius)
    {
        // Mischung aus Parabel und weichem Sinus-Verlauf: haengt in der Mitte
        // durch und knickt am Stecker nicht sichtbar ab.
        float parabola = 4f * t * (1f - t);
        float s = Mathf.Sin(Mathf.PI * t);
        float weight = Mathf.Lerp(parabola, s * s, 0.5f);

        float drop = sagDepth * weight;

        if (drop <= 0.001f)
            return point;

        // Nicht in den Boden oder in Maschinen hineinhaengen: Die Leitung darf
        // hoechstens bis kurz ueber das Hindernis darunter absinken.
        float margin = radius + 0.03f;
        float free = FreeSpaceBelow(point, drop + margin) - margin;

        point.y -= Mathf.Clamp(free, 0f, drop);
        return point;
    }

    // Wie viel Platz ist unter dem Punkt bis zum naechsten festen Hindernis?
    // Spieler (und Mitspieler) zaehlen nicht, sonst wuerde die Leitung ueber
    // jemandem "haengen bleiben", der gerade darunter steht.
    private static float FreeSpaceBelow(Vector3 point, float maxDistance)
    {
        RaycastHit[] hits = Physics.RaycastAll(
            point, Vector3.down, maxDistance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        float nearest = float.MaxValue;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;

            if (col.GetComponentInParent<CharacterController>() != null ||
                col.GetComponentInParent<RemotePlayer>() != null)
                continue;

            if (hits[i].distance < nearest)
                nearest = hits[i].distance;
        }

        return nearest;
    }

    // Fuegt einen Punkt hinzu, aber nur wenn er nicht (fast) auf dem letzten liegt.
    private static void AddPoint(List<Vector3> path, Vector3 point)
    {
        if (path.Count > 0 &&
            (path[path.Count - 1] - point).sqrMagnitude < 0.000004f)
            return;

        path.Add(point);
    }

    // Punkt auf einer Bezier-Kurve (t = 0 am Anfang, 1 am Ende).
    private static Vector3 Bezier(
        Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float u = 1f - t;

        return u * u * u * p0
            + 3f * u * u * t * p1
            + 3f * u * t * t * p2
            + t * t * t * p3;
    }

    // ---------- Rohr-Mesh ----------

    // Baut ein rundes Rohr entlang der Punkte.
    // Pro Punkt entsteht ein Ring aus "sides" Eckpunkten. Zwischen zwei
    // Ringen werden Dreiecke gespannt.
    private static Mesh BuildTube(List<Vector3> path, float radius, int sides)
    {
        int rings = path.Count;
        int vertsPerRing = sides + 1; // letzte Spalte doppelt, damit die Textur-Naht sauber ist

        Vector3[] vertices = new Vector3[rings * vertsPerRing];
        Vector3[] normals = new Vector3[rings * vertsPerRing];
        Vector2[] uvs = new Vector2[rings * vertsPerRing];

        // Laufrichtung an jedem Punkt (Mittel aus Vorgaenger und Nachfolger).
        Vector3[] tangents = new Vector3[rings];

        for (int i = 0; i < rings; i++)
        {
            Vector3 before = path[Mathf.Max(i - 1, 0)];
            Vector3 after = path[Mathf.Min(i + 1, rings - 1)];
            tangents[i] = (after - before).normalized;
        }

        // Startrichtung fuer den Ring: irgendein Vektor quer zur Laufrichtung.
        Vector3 side = Vector3.Cross(tangents[0], Vector3.up);

        if (side.sqrMagnitude < 0.001f)
            side = Vector3.Cross(tangents[0], Vector3.right);

        side.Normalize();

        float length = 0f;

        for (int i = 0; i < rings; i++)
        {
            if (i > 0)
            {
                // Den Ring mit der Kurve mitdrehen, damit er sich nicht verdreht.
                side = Quaternion.FromToRotation(tangents[i - 1], tangents[i]) * side;
                length += Vector3.Distance(path[i - 1], path[i]);
            }

            Vector3 up = Vector3.Cross(tangents[i], side).normalized;

            for (int j = 0; j <= sides; j++)
            {
                float angle = (float)j / sides * Mathf.PI * 2f;

                // Richtung vom Mittelpunkt zum Rand des Rohrs.
                Vector3 offset = side * Mathf.Cos(angle) + up * Mathf.Sin(angle);

                int index = i * vertsPerRing + j;
                vertices[index] = path[i] + offset * radius;
                normals[index] = offset;
                uvs[index] = new Vector2((float)j / sides, length / (radius * 4f));
            }
        }

        // Dreiecke zwischen je zwei Ringen (zwei pro Viereck).
        int[] triangles = new int[(rings - 1) * sides * 6];
        int t = 0;

        for (int i = 0; i < rings - 1; i++)
        {
            for (int j = 0; j < sides; j++)
            {
                int a = i * vertsPerRing + j;
                int b = a + 1;
                int c = a + vertsPerRing;
                int d = c + 1;

                triangles[t++] = a;
                triangles[t++] = b;
                triangles[t++] = c;

                triangles[t++] = b;
                triangles[t++] = d;
                triangles[t++] = c;
            }
        }

        Mesh result = new Mesh();
        result.name = "PipeMesh";
        result.vertices = vertices;
        result.normals = normals;
        result.uv = uvs;
        result.triangles = triangles;
        result.RecalculateBounds();
        return result;
    }

    // Kleine Streifen-Textur: horizontal um das Rohr herum (u = Umfang), damit man die Drehung sieht.
    private static Texture2D GetShaftTexture()
    {
        if (shaftTexture == null)
        {
            const int width = 16;
            shaftTexture = new Texture2D(width, 1, TextureFormat.RGBA32, false);
            shaftTexture.wrapMode = TextureWrapMode.Repeat;
            shaftTexture.filterMode = FilterMode.Point;

            for (int x = 0; x < width; x++)
            {
                // Zwei dunkle Streifen gegenueber, dazu ein heller Streifen als Markierung.
                float v = 1f;

                if (x < 2 || (x >= 8 && x < 10))
                    v = 0.45f;
                else if (x == 4)
                    v = 1.3f;

                shaftTexture.SetPixel(x, 0, new Color(Mathf.Min(v, 1f), Mathf.Min(v, 1f), Mathf.Min(v, 1f), 1f));
            }

            shaftTexture.Apply();
        }

        return shaftTexture;
    }

    // Leiht sich das Standard-Material (so passt es zu URP und zur normalen Pipeline).
    private static Material GetBaseMaterial()
    {
        if (sharedBaseMaterial == null)
        {
            GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sharedBaseMaterial = temp.GetComponent<Renderer>().sharedMaterial;
            Destroy(temp);
        }

        return sharedBaseMaterial;
    }

    private void OnDestroy()
    {
        // Verbindungen loesen, damit die Ports wieder frei sind.
        // (Durchgebrannt: die Ports koennen laengst ein neues Kabel haben, dann nichts anfassen.)
        if (IsBurnt)
        {
            if (PortA != null && PortA.Stub == this) PortA.ReleaseStub();
            if (PortB != null && PortB.Stub == this) PortB.ReleaseStub();
        }
        else if (PortA != null)
        {
            PortA.Disconnect();

            if (PortA.Stub == this)
                PortA.ReleaseStub();
        }

        if (!IsBurnt && PortB != null)
        {
            PortB.Disconnect();

            if (PortB.Stub == this)
                PortB.ReleaseStub();
        }

        foreach (Mesh sm in stubMeshes)
        {
            if (sm != null)
                Destroy(sm);
        }

        // Selbst erzeugte Objekte aufraeumen.
        if (material != null)
            Destroy(material);

        if (mesh != null)
            Destroy(mesh);

        foreach (Material m in fittingMaterials)
        {
            if (m != null)
                Destroy(m);
        }
    }
}