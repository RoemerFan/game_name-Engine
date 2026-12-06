using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  NpcTrain: der "Lokfuehrer" eines Zuges, den der Computer faehrt.
//
//  Zwei Betriebsarten:
//   - MIT Linie (line gesetzt): Der Zug folgt dem Fahrplan der Linie. Er sucht seinen Weg zur naechsten Haltestelle
//     selbst (TrainRouter), stellt die Weichen passend, haelt am Bahnsteig, wartet bis zur planmaessigen Abfahrt und
//     faehrt weiter. Er richtet seine Geschwindigkeit nach der Uhr, damit er puenktlich ankommt.
//   - OHNE Linie: Er faehrt umher (zufaellige Abzweige, am Gleisende umkehren). Nur noch als Notbehelf, solange es
//     keine Linien gibt.
//
//  In beiden Faellen gilt: Er haelt vor rotem Signal, vor anderen Fahrzeugen und vor dem Gleisende. Auf Einzelgleisen
//  reservieren sich die Zuege ihren Weg: Ein Zug faehrt nicht in ein Stueck ein, das ein Gegenzug beansprucht,
//  sondern wartet vor dem Stueck (mit der ganzen Zuglaenge Abstand, damit er die Weiche nicht blockiert).
//
//  Die Lok braucht keinen Brennstoff und nutzt sich nicht ab.
// =====================================================================
public class NpcTrain : MonoBehaviour
{
    public static readonly List<NpcTrain> All = new List<NpcTrain>();

    [Header("Fahrverhalten")]
    [Tooltip("Hoechste Reisegeschwindigkeit (m/s). Hoechstens 85 % der Hoechstgeschwindigkeit der Lok.")]
    [Min(1f)] public float cruiseSpeed = 8f;

    [Tooltip("Abstand (Meter), den er vor Signalen und anderen Fahrzeugen halten will.")]
    [Min(1f)] public float stopGap = 6f;

    [Tooltip("Angenommene Bremsverzoegerung (m/s^2) fuer die Bremswegrechnung. Kleiner = fruehere, sanftere Bremsung.")]
    [Min(0.2f)] public float planDeceleration = 0.8f;

    [Header("Warten")]
    [Tooltip("Nur ohne Linie: So lange (Sekunden, von bis) wartet er am Gleisende, bevor er umkehrt.")]
    public Vector2 dwellSeconds = new Vector2(10f, 25f);

    [Tooltip("Steht er so lange (Sekunden) vor einem Fahrzeug/Signal, kehrt er um (nur ohne Linie) bzw. plant neu.")]
    [Min(10f)] public float blockedReverseSeconds = 90f;

    [Tooltip("Mindestaufenthalt an einer Haltestelle (Sekunden Echtzeit), auch wenn die Abfahrtszeit schon da ist.")]
    [Min(1f)] public float minDwellSeconds = 8f;

    [Header("Lokfuehrer")]
    [Tooltip("An: Im Fuehrerstand sitzt ein sichtbarer Lokfuehrer (mit Namen).")]
    public bool showDriver = true;

    [Tooltip("Wo der Lokfuehrer sitzt (Meter, relativ zur Lok; +Z = vorn). Je nach Lok-Modell anpassen.")]
    public Vector3 driverOffset = new Vector3(0.45f, 1.0f, 0.6f);

    [Header("Fahrplan (nur mit Linie)")]
    public NpcLine line;

    private enum Hazard { None, Terminus, Car, Signal, Reserved }
    private enum Phase { Running, Dwelling }

    private Locomotive loco;
    private float nextThink;
    private float dwellUntil;
    private float blockedTime;
    private readonly Dictionary<int, int> branchChoice = new Dictionary<int, int>();
    private readonly List<TrainCar> own = new List<TrainCar>();

    // Fahrplanbetrieb
    private Phase phase = Phase.Running;
    private int nextStop;
    private TrainRoute route;
    private int stepIndex;
    private float nextReplan;
    private float lastRemaining = -1f;
    private float noRouteTime;
    private float lastLateTime;
    private bool arrivedHandled;

    public int NextStopIndex { get { return line != null ? nextStop : -1; } }
    public bool IsDwelling { get { return phase == Phase.Dwelling; } }

    // Reihenfolge bei Vorfahrtfragen: kleinere Nummer gewinnt.
    public int Priority { get { return loco != null ? loco.NetId : int.MaxValue; } }

    // Wird vom Spawner gesetzt: Zug steht an Haltestelle j (wartend) oder ist unterwegs zu Haltestelle j.
    public void StartOnLine(NpcLine l, int stop, bool dwelling)
    {
        line = l;
        nextStop = stop;
        phase = dwelling ? Phase.Dwelling : Phase.Running;
        dwellUntil = 0f;
        arrivedHandled = dwelling;
        route = null;

        if (line != null)
            line.live = this;
    }

    private void Awake()
    {
        loco = GetComponent<Locomotive>();
        All.Add(this);
    }

    private void OnDestroy()
    {
        All.Remove(this);

        if (line != null && line.live == this)
            line.live = null;
    }

    private NpcFigure driver;

    // Setzt (einmal) den Lokfuehrer in die Lok. Der Name ergibt sich aus der Linie, damit eine Linie immer denselben Fahrer hat.
    private void EnsureDriver()
    {
        if (!showDriver || driver != null)
            return;

        int seed = line != null ? NpcLines.All.IndexOf(line) * 31 + 17 : All.Count * 13 + 5;

        driver = NpcFigure.Create(transform, driverOffset, 0f, NpcFigure.NameFor(seed), "npc.role.driver",
            new Color(0.18f, 0.28f, 0.50f), new Color(0.12f, 0.12f, 0.14f), true, false);
    }

    private void Start()
    {
        EnsureDriver();

        if (loco != null)
            loco.npcControlled = true;
    }

    // Entfernt den ganzen Zug (alle Wagen).
    public void DestroyTrain()
    {
        List<TrainCar> cars = new List<TrainCar>();

        if (loco != null)
            loco.CollectConsist(cars);

        if (cars.Count == 0)
        {
            Destroy(gameObject);
            return;
        }

        for (int i = 0; i < cars.Count; i++)
        {
            if (cars[i] != null)
                Destroy(cars[i].gameObject);
        }
    }

    // Wie viele Spielstunden ist der Zug (voraussichtlich) hinter dem Fahrplan zurueck?
    public float DelayHours()
    {
        if (line == null || phase == Phase.Dwelling || lastRemaining < 0f)
            return 0f;

        float remainingHours = lastRemaining / 5f * NpcLines.HoursPerSecond;
        float left = line.HoursUntilArrival(nextStop, SkyController.Hour);

        return Mathf.Max(0f, remainingHours - left);
    }

    private void Update()
    {
        if (loco == null || NetSync.IsClient || TrackManager.Instance == null)
            return;

        if (Time.time < nextThink)
            return;

        nextThink = Time.time + 0.1f;

        if (line != null)
            ThinkLine();
        else
            ThinkWander();
    }

    // =====================================================================
    //  Fahrplanbetrieb
    // =====================================================================

    private void ThinkLine()
    {
        loco.npcControlled = true;

        TrackManager m = TrackManager.Instance;
        TrackNetwork net = m.Network;

        float v = Mathf.Abs(loco.speed);
        float typeTop = loco.engine != null ? loco.engine.TopSpeedFactor : 1f;
        float cruiseMax = Mathf.Min(cruiseSpeed, loco.maxSpeed * typeTop * 0.85f);

        loco.CollectConsist(own);

        // ---- Aufenthalt an der Haltestelle ----
        if (phase == Phase.Dwelling)
        {
            Drive(0f, v);

            if (!arrivedHandled)
            {
                arrivedHandled = true;
                dwellUntil = Time.time + minDwellSeconds;
                BoardPassengers();
            }

            bool timeToGo = line.HoursUntilDeparture(nextStop, SkyController.Hour) <= 0.0005f;

            if (Time.time >= dwellUntil && timeToGo)
            {
                nextStop = (nextStop + 1) % line.Count;
                phase = Phase.Running;
                route = null;
                nextReplan = 0f;
                blockedTime = 0f;
            }

            return;
        }

        // ---- Unterwegs ----
        if (Time.time < dwellUntil)
        {
            Drive(0f, v);
            return;
        }

        if (route == null || Time.time >= nextReplan || !RouteStillValid(net))
            PlanRoute(net, v < 0.2f);

        if (route == null)
        {
            // Kein Weg (Gleis entfernt oder gesperrt): stehen bleiben; nach langer Zeit den Zug abbauen.
            Drive(0f, v);
            noRouteTime += 0.1f;

            if (noRouteTime > 40f)
                DestroyTrain();

            return;
        }

        noRouteTime = 0f;

        int sign = loco.reverser >= 0 ? 1 : -1;
        TrackPos front;
        FrontOf(net, sign, out front);

        int newStep;
        float rem = TrainRouter.Remaining(route, front.edge, front.dist, front.dir, stepIndex, out newStep);

        if (rem >= 0f)
        {
            stepIndex = newStep;
            lastRemaining = rem;
        }
        else
        {
            // Nicht auf dem geplanten Weg (z. B. Weiche anders gelaufen): neu planen.
            nextReplan = 0f;
            rem = lastRemaining >= 0f ? lastRemaining : 100f;
        }

        // Geschwindigkeit nach der Uhr: so, dass er etwas vor der Ankunftszeit da ist.
        float timeLeft = line.HoursUntilArrival(nextStop, SkyController.Hour) / NpcLines.HoursPerSecond;
        float cruise = cruiseMax;

        if (timeLeft > 1f)
            cruise = Mathf.Clamp(rem / timeLeft * 1.25f, Mathf.Min(3f, cruiseMax), cruiseMax);

        float look = v * v / (2f * planDeceleration) + stopGap + 25f;
        float hazardDist;
        Hazard hazard = Scan(net, look, true, out hazardDist);

        float allowed = cruise;

        if (hazard != Hazard.None)
        {
            float margin = MarginFor(hazard);
            float room = Mathf.Max(0f, hazardDist - margin);
            allowed = Mathf.Min(allowed, Mathf.Sqrt(2f * planDeceleration * room));
        }

        // Halt am Bahnsteig: Bremsprofil bis zur Haltemarke, zuletzt im Schleichgang.
        if (rem >= 0f)
        {
            float stopAllowed = rem > 1.2f
                ? Mathf.Max(0.9f, Mathf.Sqrt(2f * planDeceleration * Mathf.Max(0f, rem - 0.5f)))
                : 0f;

            allowed = Mathf.Min(allowed, stopAllowed);

            if (rem < 1.5f && v < 0.25f)
            {
                phase = Phase.Dwelling;
                arrivedHandled = false;
                Drive(0f, v);
                return;
            }
        }

        Drive(allowed, v);

        // Steht er vor dem Gleisende (Umkehrpunkt) oder wartet auf Freigabe?
        if (v < 0.15f && hazard != Hazard.None && hazardDist < MarginFor(hazard) + 2.5f)
        {
            if (hazard == Hazard.Terminus)
            {
                loco.reverser = -loco.reverser;
                dwellUntil = Time.time + 4f;
                route = null;
                blockedTime = 0f;
                branchChoice.Clear();
            }
            else
            {
                blockedTime += 0.1f;

                // Lange blockiert: neuen Weg suchen (vielleicht gibt es einen anderen).
                if (blockedTime > blockedReverseSeconds * 0.5f)
                {
                    blockedTime = 0f;
                    nextReplan = 0f;
                }
            }
        }
        else if (v > 0.5f)
        {
            blockedTime = 0f;
        }
    }

    // Fahrgaeste am Bahnhof einsteigen lassen (Vorbereitung fuer Personenverkehr).
    private void BoardPassengers()
    {
        if (line == null || line.kind != LineKind.Passenger || VillageSystem.Instance == null)
            return;

        NpcStation st = line.stops[nextStop];

        if (st == null || st.plan == null || st.isMine)
            return;

        VillageState state = VillageSystem.Instance.GetState(st.plan);
        float take = Mathf.Min(state.passengers, line.wagons * 12f);
        state.passengers -= take;
    }

    // Sind alle Gleisstuecke des Weges noch da?
    private bool RouteStillValid(TrackNetwork net)
    {
        if (route == null)
            return false;

        int last = Mathf.Min(route.steps.Count - 1, stepIndex + 4);

        for (int i = Mathf.Max(0, stepIndex); i <= last; i++)
        {
            if (!net.edges.ContainsKey(route.steps[i].edge))
                return false;
        }

        return true;
    }

    // Plant den Weg zur naechsten Haltestelle (vom aktuellen Standort aus).
    private void PlanRoute(TrackNetwork net, bool standing)
    {
        nextReplan = Time.time + 2.5f;

        NpcStation st = line.stops[nextStop];

        List<RouteGoal> goals = new List<RouteGoal>();
        st.Goals(net, goals);

        List<RouteStart> starts = new List<RouteStart>();
        int sign = loco.reverser >= 0 ? 1 : -1;

        TrackPos f0;
        FrontOf(net, sign, out f0);
        starts.Add(new RouteStart { edge = f0.edge, dist = f0.dist, dir = f0.dir });

        // Steht der Zug, darf er die Fahrtrichtung wechseln (Lok schiebt dann).
        bool hasOpposite = false;

        if (standing)
        {
            TrackPos f1;
            FrontOf(net, -sign, out f1);
            starts.Add(new RouteStart { edge = f1.edge, dist = f1.dist, dir = f1.dir });
            hasOpposite = true;
        }

        // Besetzte Gleise (fremde Fahrzeuge) und Gleise, die ein Gegenzug beansprucht, werden teurer.
        HashSet<int> occupied = new HashSet<int>();

        foreach (TrainCar c in TrainCar.All)
        {
            if (c != null && !own.Contains(c))
                occupied.Add(c.pos.edge);
        }

        TrainRouter.EdgeCost extra = (edge, dir) =>
        {
            float cost = 0f;

            if (occupied.Contains(edge))
                cost += 150f;

            if (ClaimedByOther(edge, dir))
                cost += 800f;

            return cost;
        };

        TrainRoute r = TrainRouter.Find(net, starts, goals, extra, true, 2500f);

        route = r;
        stepIndex = 0;
        branchChoice.Clear();

        if (r == null || r.steps.Count == 0)
        {
            route = null;
            return;
        }

        // Hat der Weg den Gegenstart gewaehlt? Dann die Richtung der Lok wechseln.
        if (hasOpposite)
        {
            RouteStep first = r.steps[0];

            if (first.edge == starts[1].edge && first.dir == starts[1].dir && Mathf.Abs(first.from - starts[1].dist) < 0.05f &&
                !(first.edge == starts[0].edge && first.dir == starts[0].dir && Mathf.Abs(first.from - starts[0].dist) < 0.05f))
            {
                loco.reverser = -loco.reverser;
            }
        }

        // Weichenstellungen: an jeder Weiche, die der Weg vom Einzelgleis aus durchfaehrt, soll der naechste Abschnitt gelten.
        for (int i = 0; i + 1 < r.steps.Count; i++)
        {
            RouteStep a = r.steps[i];
            RouteStep b = r.steps[i + 1];

            if (a.edge == b.edge)
                continue;

            TrackEdge ea;

            if (!net.edges.TryGetValue(a.edge, out ea))
                continue;

            int nodeId = a.dir > 0 ? ea.b : ea.a;
            TrackNode n;

            if (net.nodes.TryGetValue(nodeId, out n) && n.IsSwitch && net.StemOf(n) == a.edge && !branchChoice.ContainsKey(nodeId))
                branchChoice[nodeId] = b.edge;
        }
    }

    // Beansprucht ein anderer Zug (mit hoeherer Rangfolge oder schon dort) dieses Gleisstueck in Gegenrichtung?
    private bool ClaimedByOther(int edge, int dir)
    {
        foreach (NpcTrain t in All)
        {
            if (t == null || t == this || t.line == null || t.route == null || t.loco == null)
                continue;

            bool physicallyThere = false;

            TrainCar[] cars = t.own.ToArray();

            for (int i = 0; i < cars.Length; i++)
            {
                if (cars[i] != null && cars[i].pos.edge == edge)
                {
                    physicallyThere = true;
                    break;
                }
            }

            int last = Mathf.Min(t.route.steps.Count - 1, t.stepIndex + 3);

            for (int i = Mathf.Max(0, t.stepIndex); i <= last; i++)
            {
                RouteStep s = t.route.steps[i];

                if (s.edge != edge || s.dir != -dir)
                    continue;

                if (physicallyThere || t.Priority < Priority)
                    return true;
            }
        }

        return false;
    }

    // =====================================================================
    //  Ohne Linie: umherfahren (wie bisher)
    // =====================================================================

    private void ThinkWander()
    {
        loco.npcControlled = true;

        TrackNetwork net = TrackManager.Instance.Network;

        float v = Mathf.Abs(loco.speed);
        float typeTop = loco.engine != null ? loco.engine.TopSpeedFactor : 1f;
        float cruise = Mathf.Min(cruiseSpeed, loco.maxSpeed * typeTop * 0.85f);

        if (Time.time < dwellUntil)
        {
            Drive(0f, v);
            return;
        }

        loco.CollectConsist(own);

        float look = v * v / (2f * planDeceleration) + stopGap + 25f;
        float hazardDist;
        Hazard hazard = Scan(net, look, false, out hazardDist);

        float allowed = cruise;
        float margin = MarginFor(hazard);

        if (hazard != Hazard.None)
        {
            float room = Mathf.Max(0f, hazardDist - margin);
            allowed = Mathf.Min(cruise, Mathf.Sqrt(2f * planDeceleration * room));
        }

        Drive(allowed, v);

        if (v < 0.15f && hazard != Hazard.None && hazardDist < margin + 2.5f)
        {
            if (hazard == Hazard.Terminus)
            {
                dwellUntil = Time.time + Random.Range(dwellSeconds.x, dwellSeconds.y);
                loco.reverser = -loco.reverser;
                blockedTime = 0f;
                branchChoice.Clear();
            }
            else
            {
                blockedTime += 0.1f;

                if (blockedTime > blockedReverseSeconds)
                {
                    loco.reverser = -loco.reverser;
                    blockedTime = 0f;
                    dwellUntil = Time.time + 2f;
                    branchChoice.Clear();
                }
            }
        }
        else if (v > 0.5f)
        {
            blockedTime = 0f;
        }
    }

    // =====================================================================
    //  Gemeinsames
    // =====================================================================

    // Abstand, den der Zug vor dem Hindernis anhalten soll.
    private float MarginFor(Hazard h)
    {
        if (h == Hazard.Terminus)
            return 1.5f;

        // Vor einem reservierten Stueck so weit zurueck, dass der ganze Zug die Weiche nicht blockiert.
        if (h == Hazard.Reserved)
            return stopGap + TrainLength();

        return stopGap;
    }

    private float TrainLength()
    {
        float len = 0f;

        for (int i = 0; i < own.Count; i++)
        {
            if (own[i] != null)
                len += own[i].EndDist(0) + own[i].EndDist(1) + TrainCar.CouplerGap;
        }

        return len;
    }

    // Regler und Bremse nach Sollgeschwindigkeit.
    private void Drive(float allowed, float v)
    {
        float typeTop = loco.engine != null ? loco.engine.TopSpeedFactor : 1f;
        float full = Mathf.Max(0.1f, loco.maxSpeed * typeTop);

        if (allowed < 0.1f)
        {
            loco.throttle = 0f;
            loco.braking = true;
            return;
        }

        if (v > allowed + 0.4f)
        {
            loco.throttle = 0f;
            loco.braking = true;
            return;
        }

        loco.braking = false;
        loco.throttle = v < allowed - 0.2f ? Mathf.Clamp01(allowed / full + 0.05f) : Mathf.Clamp01(allowed / full);
    }

    // Das Zugende in Fahrtrichtung (Lok vorn oder, beim Rueckwaertsfahren, der letzte Wagen).
    private TrainCar HeadCar(int sign)
    {
        if (sign > 0)
            return loco;

        TrainCar car = loco;
        int guard = 0;

        while (car.rearLink != null && guard++ < 32)
            car = car.rearLink;

        return car;
    }

    // Vorderste Stelle des Zuges in Fahrtrichtung "sign" (Gleisstueck, Abstand, Richtung). false = Gleis endet dort.
    private bool FrontOf(TrackNetwork net, int sign, out TrackPos p)
    {
        TrainCar head = HeadCar(sign);

        p = head.pos;
        p.dir = head.pos.dir * sign;

        float headEnd = head.EndDist(sign > 0 ? 0 : 1);
        return net.Move(ref p, headEnd);
    }

    // Schaut die Strecke voraus ab und meldet das erste Hindernis.
    private Hazard Scan(TrackNetwork net, float look, bool lineMode, out float distance)
    {
        distance = float.MaxValue;

        int sign = loco.reverser >= 0 ? 1 : -1;
        TrackPos p;

        if (!FrontOf(net, sign, out p))
        {
            distance = 0f;
            return Hazard.Terminus;
        }

        const float step = 2f;

        for (float d = 0f; d < look; d += step)
        {
            TrackEdge te;

            if (!net.edges.TryGetValue(p.edge, out te))
            {
                distance = d;
                return Hazard.Terminus;
            }

            Vector3 pos, tan;
            te.Evaluate(p.dist, out pos, out tan);

            // Andere Fahrzeuge (nicht der eigene Zug).
            for (int i = 0; i < TrainCar.All.Count; i++)
            {
                TrainCar car = TrainCar.All[i];

                if (car == null || own.Contains(car))
                    continue;

                Vector3 delta = car.transform.position - pos;

                if (Mathf.Abs(delta.y) > 2f)
                    continue;

                delta.y = 0f;

                if (delta.magnitude < Mathf.Max(car.EndDist(0), car.EndDist(1)) + 0.8f)
                {
                    distance = d;
                    return Hazard.Car;
                }
            }

            // Rotes Signal.
            for (int i = 0; i < RailSignal.All.Count; i++)
            {
                RailSignal s = RailSignal.All[i];

                if (s != null && s.IsStop && s.Controls(p.edge, p.dir, p.dist, step + 0.1f))
                {
                    distance = d;
                    return Hazard.Signal;
                }
            }

            int prevEdge = p.edge;
            int prevDir = p.dir;

            if (!net.Move(ref p, step))
            {
                distance = d + step * 0.5f;
                return Hazard.Terminus;
            }

            if (p.edge != prevEdge)
            {
                // Neues Gleisstueck: reserviert ein Gegenzug es?
                if (lineMode && ClaimedByOther(p.edge, p.dir))
                {
                    distance = d;
                    return Hazard.Reserved;
                }

                TrackEdge pe;

                if (net.edges.TryGetValue(prevEdge, out pe))
                {
                    int nodeId = prevDir > 0 ? pe.b : pe.a;
                    TrackNode n;

                    if (net.nodes.TryGetValue(nodeId, out n) && n.IsSwitch)
                    {
                        Hazard h = HandleSwitch(net, n, prevEdge, d, lineMode);

                        if (h != Hazard.None)
                        {
                            distance = d;
                            return h;
                        }
                    }
                }
            }
        }

        return Hazard.None;
    }

    // Weiche auf dem Weg: kommt man vom Einzelgleis, den gewuenschten Abzweig einstellen.
    // Liefert ein Hindernis, wenn die Weiche gerade nicht umgestellt werden darf (jemand ist dran).
    private Hazard HandleSwitch(TrackNetwork net, TrackNode n, int fromEdge, float distanceAhead, bool lineMode)
    {
        if (net.StemOf(n) != fromEdge)
            return Hazard.None;   // Aus einem Abzweig geht es immer aufs Einzelgleis.

        int want;

        if (lineMode)
        {
            // Mit Fahrplan: so, wie es der geplante Weg verlangt (kein Eintrag = Weiche in Ruhe lassen).
            if (!branchChoice.TryGetValue(n.id, out want))
                return Hazard.None;
        }
        else
        {
            int b0, b1;
            net.Branches(n, out b0, out b1);

            if (!branchChoice.TryGetValue(n.id, out want))
            {
                want = Random.value < 0.5f ? b0 : b1;

                if (want < 0)
                    want = b0 >= 0 ? b0 : b1;

                branchChoice[n.id] = want;
            }
        }

        if (net.ActiveBranch(n) == want)
            return Hazard.None;

        // Nicht umstellen, wenn andere Fahrzeuge an der Weiche stehen oder wir schon zu nah sind.
        if (distanceAhead < 6f)
            return Hazard.Car;

        for (int i = 0; i < TrainCar.All.Count; i++)
        {
            TrainCar car = TrainCar.All[i];

            if (car == null || own.Contains(car))
                continue;

            if ((car.transform.position - n.pos).sqrMagnitude < 144f)
                return Hazard.Car;
        }

        NetSync.Submit(NetCommand.SwitchSet(n.id, want));
        return Hazard.None;
    }
}