using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  NpcTrainSpawner: verwaltet die Linien der Computer-Zuege und laesst die Zuege in der Naehe des Spielers erscheinen.
//  Wird vom TrackManager automatisch angelegt. Nur der Host (bzw. Einzelspieler) arbeitet; die Zuege werden nicht gespeichert.
//
//  Ablauf:
//   1. Haltestellen sammeln: Bahnhoefe der Doerfer/Siedlungen und Minen-Haltestellen, deren Stationsgleis steht.
//   2. Linien anlegen: zwei verbundene Haltestellen (der Weg wird mit dem TrainRouter geprueft). Eine Mine faehrt zu "ihrem"
//      Dorf (Fracht), zwei Doerfer bekommen Fracht (wenn das eine herstellt, was das andere braucht) oder Personenverkehr.
//      Aus der Weglaenge entsteht der Fahrplan (siehe NpcLines): Umlaufzeit, Ankunfts- und Abfahrtszeiten.
//   3. Zuege "erscheinen lassen": Jede Linie hat einen Zug, der nach Spieluhr genau dort ist, wo der Fahrplan ihn hinstellt.
//      Er wird nur gespielt, solange der Spieler in der Naehe ist; sonst wird er abgebaut und kommt spaeter wieder, wo er sein soll.
//   4. Ohne Linien (z. B. noch kein Bahnhof gebaut): optional einzelne Zuege, die umherfahren.
// =====================================================================
public class NpcTrainSpawner : MonoBehaviour
{
    [Header("Allgemein")]
    [Tooltip("Hauptschalter fuer Computer-Zuege.")]
    public bool enabledNpcTrains = true;

    [Tooltip("Wie viele Computer-Zuege gleichzeitig gespielt werden duerfen.")]
    [Min(0)] public int maxNpcTrains = 4;

    [Header("Linien")]
    [Tooltip("Zuege fahren nach Fahrplan auf Linien zwischen Bahnhoefen.")]
    public bool useLines = true;

    [Tooltip("Hoechstzahl Linien.")]
    [Min(0)] public int maxLines = 6;

    [Tooltip("Kuerzester und laengster Weg (Meter) zwischen zwei Haltestellen einer Linie.")]
    public Vector2 lineLengthRange = new Vector2(120f, 1500f);

    [Range(0f, 1f)]
    [Tooltip("Wahrscheinlichkeit, dass eine Linie zwischen zwei Doerfern Personen statt Fracht faehrt (Vorbereitung: Fahrgaeste warten am Bahnhof).")]
    public float passengerLineChance = 0.3f;

    [Tooltip("Angenommene Durchschnittsgeschwindigkeit (m/s) fuer die Fahrzeiten im Fahrplan. Mit Anfahren, Bremsen und Weichen ist sie niedriger als die Reisegeschwindigkeit.")]
    [Min(1f)] public float planSpeed = 5f;

    [Tooltip("Aufenthalt an jeder Haltestelle laut Fahrplan (Sekunden Echtzeit).")]
    [Min(2f)] public float dwellRealSeconds = 20f;

    [Header("Erscheinen")]
    [Tooltip("Ein Zug erscheint, wenn er laut Fahrplan naeher als dieser Abstand (Meter) am Spieler ist ...")]
    public float materializeRadius = 170f;

    [Tooltip("... aber nicht naeher als dieser Abstand (damit er nicht vor der Nase auftaucht).")]
    public float minMaterializeDistance = 50f;

    [Tooltip("Weiter als so viele Meter vom Spieler weg wird ein Zug abgebaut.")]
    [Min(50f)] public float despawnDistance = 240f;

    [Tooltip("So viel Platz (Meter) muss um die Startstelle frei von anderen Fahrzeugen sein.")]
    [Min(5f)] public float freeRadius = 25f;

    [Header("Zugaufbau")]
    [Tooltip("Hoechstzahl Wagen hinter der Lok einer Fracht-Linie (zufaellig 1 bis zu diesem Wert).")]
    [Range(0, 6)] public int maxWagons = 3;

    [Header("Ohne Linien")]
    [Tooltip("Solange es keine Linie gibt: einzelne Zuege fahren umher.")]
    public bool wanderWithoutLines = true;
    [Min(0)] public int maxWanderingTrains = 2;
    [Min(1f)] public float wanderSpawnInterval = 20f;
    public Vector2 wanderRing = new Vector2(90f, 170f);
    [Min(10f)] public float minEdgeLength = 40f;

    private float nextCheck;
    private float nextLine;
    private float nextWander;
    private int nextLineId = 1;

    private readonly List<TrainCar> tmp = new List<TrainCar>();

    // Fahrtstrecken je Linie und Richtung (fuer die Position beim Erscheinen).
    private readonly Dictionary<long, TrainRoute> legCache = new Dictionary<long, TrainRoute>();

    private void OnDestroy()
    {
        NpcLines.Clear();
    }

    private void Update()
    {
        if (NetSync.IsClient || Time.time < nextCheck)
            return;

        nextCheck = Time.time + 2f;

        TrackManager m = TrackManager.Instance;

        if (m == null || m.Network == null || m.PlayerCamera == null)
            return;

        Vector3 player = m.PlayerCamera.transform.position;

        Despawn(player);

        if (!enabledNpcTrains)
            return;

        if (useLines)
        {
            RefreshStations(m.Network);
            DropBrokenLines(m.Network);

            if (NpcLines.All.Count < maxLines && Time.time >= nextLine)
            {
                nextLine = Time.time + 4f;
                TryCreateLine(m.Network);
            }

            Materialize(m, player);
        }

        if (wanderWithoutLines && NpcLines.All.Count == 0)
            WanderSpawn(m, player);
    }

    // =====================================================================
    //  Haltestellen
    // =====================================================================

    private void RefreshStations(TrackNetwork net)
    {
        VillageSystem vs = VillageSystem.Instance;

        if (vs == null)
            return;

        foreach (VillagePlan p in new List<VillagePlan>(vs.KnownVillages))
        {
            if (p == null)
                continue;

            if (p.hasStop && !NpcLines.Stations.ContainsKey(p.id))
            {
                NpcStation s = new NpcStation();
                s.id = p.id;
                s.name = p.name;
                s.plan = p;
                s.stopA = p.stopA;
                s.stopB = p.stopB;
                s.platformLength = Mathf.Clamp(vs.platformLength, 8f, Vector3.Distance(p.stopA, p.stopB) - 6f);
                NpcLines.Stations[s.id] = s;
            }

            foreach (MineStop ms in p.mineStops)
            {
                int id = unchecked(p.id * 31 + NpcLines.StableHash(ms.key));

                if (NpcLines.Stations.ContainsKey(id))
                    continue;

                NpcStation s = new NpcStation();
                s.id = id;
                s.name = p.name + " Mine";
                s.isMine = true;
                s.plan = p;
                s.good = ms.good;
                s.stopA = ms.stopA;
                s.stopB = ms.stopB;
                s.platformLength = Mathf.Clamp(vs.platformLength, 8f, Vector3.Distance(ms.stopA, ms.stopB) - 6f);
                NpcLines.Stations[s.id] = s;
            }
        }
    }

    // Linien, deren Gleise verschwunden sind, werden entfernt.
    private void DropBrokenLines(TrackNetwork net)
    {
        for (int i = NpcLines.All.Count - 1; i >= 0; i--)
        {
            NpcLine l = NpcLines.All[i];
            bool ok = true;

            foreach (NpcStation s in l.stops)
            {
                if (!s.IsBuilt(net))
                    ok = false;
            }

            if (ok)
                continue;

            if (l.live != null)
                l.live.DestroyTrain();

            NpcLines.All.RemoveAt(i);
        }
    }

    // =====================================================================
    //  Linien anlegen
    // =====================================================================

    private bool HasLine(NpcStation a, NpcStation b)
    {
        foreach (NpcLine l in NpcLines.All)
        {
            if (l.Count == 2 && ((l.stops[0] == a && l.stops[1] == b) || (l.stops[0] == b && l.stops[1] == a)))
                return true;
        }

        return false;
    }

    private void TryCreateLine(TrackNetwork net)
    {
        List<NpcStation> built = new List<NpcStation>();

        foreach (NpcStation s in NpcLines.Stations.Values)
        {
            if (s.IsBuilt(net))
                built.Add(s);
        }

        if (built.Count < 2)
            return;

        // Zufaellig, aber deterministisch durchmischt (stabil bei gleichem Stand).
        System.Random rnd = new System.Random(NpcLines.All.Count * 7919 + built.Count);

        for (int attempt = 0; attempt < 8; attempt++)
        {
            NpcStation a = built[rnd.Next(built.Count)];
            NpcStation b = null;

            if (a.isMine)
            {
                // Eine Mine faehrt zu ihrem Dorf.
                NpcLines.Stations.TryGetValue(a.plan.id, out b);
            }
            else
            {
                NpcStation c = built[rnd.Next(built.Count)];

                if (!c.isMine)
                    b = c;
            }

            if (b == null || b == a || !b.IsBuilt(net) || HasLine(a, b))
                continue;

            List<RouteStart> sa = new List<RouteStart>();
            List<RouteStart> sb = new List<RouteStart>();
            List<RouteGoal> ga = new List<RouteGoal>();
            List<RouteGoal> gb = new List<RouteGoal>();

            a.Starts(net, sa);
            b.Starts(net, sb);
            a.Goals(net, ga);
            b.Goals(net, gb);

            TrainRoute ab = TrainRouter.Find(net, sa, gb, null, true, lineLengthRange.y + 200f);
            TrainRoute ba = TrainRouter.Find(net, sb, ga, null, true, lineLengthRange.y + 200f);

            if (ab == null || ba == null || ab.length < lineLengthRange.x || ab.length > lineLengthRange.y)
                continue;

            CreateLine(a, b, ab, ba, rnd);
            return;
        }
    }

    private void CreateLine(NpcStation a, NpcStation b, TrainRoute ab, TrainRoute ba, System.Random rnd)
    {
        NpcLine line = new NpcLine();
        line.id = nextLineId++;
        line.stops.Add(a);
        line.stops.Add(b);

        // Art und Ware.
        if (a.isMine)
        {
            line.kind = LineKind.Freight;
            line.cargo = a.good;
        }
        else
        {
            string common = null;

            if (a.plan.produces != null && b.plan.needs != null)
            {
                foreach (string g in a.plan.produces)
                {
                    if (System.Array.IndexOf(b.plan.needs, g) >= 0)
                    {
                        common = g;
                        break;
                    }
                }
            }

            bool passenger = rnd.NextDouble() < passengerLineChance || common == null;
            line.kind = passenger ? LineKind.Passenger : LineKind.Freight;
            line.cargo = passenger ? null : common;
        }

        line.wagons = line.kind == LineKind.Passenger ? 2 : Mathf.Max(1, rnd.Next(1, maxWagons + 1));

        // Fahrplan aus den Weglaengen.
        float hps = NpcLines.HoursPerSecond;
        float[] lengths = { ab.length, ba.length };
        float[] hours = new float[2];
        TrainRoute[] routes = { ab, ba };

        for (int i = 0; i < 2; i++)
        {
            float seconds = routes[i].length / planSpeed + routes[i].reversals * 8f + 12f;
            hours[i] = seconds * hps;
        }

        int pairHash = unchecked(a.id * 73856093 ^ b.id * 19349663);
        float phase = Mathf.Repeat((Mathf.Abs(pairHash) % 96) * 0.25f, 24f);

        line.BuildSchedule(hours, lengths, dwellRealSeconds * hps, phase);
        line.name = "L" + (Mathf.Abs(pairHash) % 90 + 10);

        NpcLines.All.Add(line);

        Debug.Log("[Fahrplan] " + line.name + ": " + a.name + " <-> " + b.name + " (" + (line.kind == LineKind.Passenger ? "Personen" : "Fracht " + line.cargo) +
                  "), Umlauf " + line.cycle + " h, Weg " + Mathf.RoundToInt(ab.length) + " m.");
    }

    // =====================================================================
    //  Zuege erscheinen lassen
    // =====================================================================

    private void Materialize(TrackManager m, Vector3 player)
    {
        TrackNetwork net = m.Network;

        foreach (NpcLine line in NpcLines.All)
        {
            if (line.live != null || NpcTrain.All.Count >= maxNpcTrains)
                continue;

            bool moving;
            int index;
            float progress;

            if (!line.TheoreticalState(SkyController.Hour, out moving, out index, out progress))
                continue;

            int edge, dir;
            float dist;
            int nextStop;

            if (moving)
            {
                TrainRoute leg = GetLeg(net, line, index);

                if (leg == null || !TrainRouter.Locate(leg, progress * leg.length, out edge, out dist, out dir))
                    continue;

                nextStop = (index + 1) % line.Count;
            }
            else
            {
                List<RouteGoal> goals = new List<RouteGoal>();
                line.stops[index].Goals(net, goals);

                if (goals.Count == 0)
                    continue;

                edge = goals[0].edge;
                dist = goals[0].dist;
                dir = goals[0].dir;
                nextStop = index;
            }

            // Ist die Stelle nah genug, aber nicht zu nah?
            TrackPos tp = new TrackPos();
            tp.edge = edge;
            tp.dist = dist;
            tp.dir = dir;

            Vector3 pos, fwd;

            if (!net.Pose(tp, out pos, out fwd))
                continue;

            float d = Vector3.Distance(pos, player);

            if (d > materializeRadius || d < minMaterializeDistance)
                continue;

            if (!AreaFree(pos))
                continue;

            Locomotive loco = SpawnConsist(m, net, edge, dist, dir, line.wagons, line.kind == LineKind.Passenger);

            if (loco == null)
                continue;

            NpcTrain train = loco.gameObject.AddComponent<NpcTrain>();
            train.cruiseSpeed = Random.Range(7f, 9f);
            train.StartOnLine(line, nextStop, !moving);

            if (moving)
                loco.speed = Mathf.Min(4f, loco.maxSpeed * 0.5f);
        }
    }

    // Weg einer Fahrt der Linie (von Haltestelle i zur naechsten), gemerkt, solange die Gleise unveraendert sind.
    private TrainRoute GetLeg(TrackNetwork net, NpcLine line, int i)
    {
        long key = (long)line.id * 16 + i;
        TrainRoute r;

        if (legCache.TryGetValue(key, out r) && r != null)
        {
            bool ok = true;

            foreach (RouteStep st in r.steps)
            {
                if (!net.edges.ContainsKey(st.edge))
                {
                    ok = false;
                    break;
                }
            }

            if (ok)
                return r;
        }

        List<RouteStart> starts = new List<RouteStart>();
        List<RouteGoal> goals = new List<RouteGoal>();
        line.stops[i].Starts(net, starts);
        line.stops[(i + 1) % line.Count].Goals(net, goals);

        r = TrainRouter.Find(net, starts, goals, null, true, lineLengthRange.y + 400f);
        legCache[key] = r;
        return r;
    }

    private bool AreaFree(Vector3 pos)
    {
        float sq = freeRadius * freeRadius;

        foreach (TrainCar c in TrainCar.All)
        {
            if (c != null && (c.transform.position - pos).sqrMagnitude < sq)
                return false;
        }

        return true;
    }

    // Index des ersten Personenwagen-Typs in der Wagenliste (-1 = es gibt keinen).
    private static int FindPassengerRecipe(TrackManager m)
    {
        for (int i = 0; m.wagons != null && i < m.wagons.Length; i++)
        {
            WagonRecipe r = m.wagons[i];

            if (r.bodyPrefab == null ? r.placeholder == WagonKind.Passenger : r.bodyPrefab.GetComponentInChildren<PassengerCoach>(true) != null)
                return i;
        }

        return -1;
    }

    // Baut Lok und Wagen an dieser Stelle auf und koppelt sie. Alle Fahrzeuge gelten als Computer-Zug.
    private Locomotive SpawnConsist(TrackManager m, TrackNetwork net, int edgeId, float dist, int dir, int wagonCount, bool passengerLine = false)
    {
        if (m.locomotives == null || m.locomotives.Length == 0)
            return null;

        Locomotive loco = m.SpawnLocomotive(edgeId, dist, dir, Random.Range(0, m.locomotives.Length));

        if (loco == null)
            return null;

        List<TrainCar> consist = new List<TrainCar>();
        consist.Add(loco);

        TrainCar last = loco;

        for (int i = 0; i < wagonCount && m.wagons != null && m.wagons.Length > 0; i++)
        {
            int wr = Random.Range(0, m.wagons.Length);

            if (passengerLine)
            {
                // Personenlinie: Personenwagen nehmen (Platzhalter-Art Passenger oder Prefab mit PassengerCoach).
                int pw = FindPassengerRecipe(m);

                if (pw >= 0)
                    wr = pw;
            }
            // Keine Tender und keine Personenwagen als Ladewagen.
            else if (m.wagons[wr].bodyPrefab == null && m.wagons[wr].placeholder != WagonKind.Hopper)
                wr = 0;
            else if (m.wagons[wr].bodyPrefab != null && m.wagons[wr].bodyPrefab.GetComponentInChildren<PassengerCoach>(true) != null)
                wr = 0;

            Wagon w = m.SpawnWagon(edgeId, dist, dir, wr);

            if (w == null)
                break;

            // Hinter das letzte Fahrzeug schieben (das Gleis darf dabei auch ueber Punkte hinweg weiterlaufen).
            float back = -(last.EndDist(1) + w.EndDist(0) + TrainCar.CouplerGap);
            TrackPos np = last.pos;

            if (!net.Move(ref np, back))
            {
                Destroy(w.gameObject);
                break;
            }

            w.pos = np;
            w.pos.dir = last.pos.dir;
            TrainCar.Couple(last, 1, w, 0);
            consist.Add(w);
            last = w;
        }

        loco.SnapConsist();

        for (int i = 0; i < consist.Count; i++)
        {
            consist[i].IsNpc = true;
            consist[i].noCoupleUntil = float.MaxValue;
            VoxelWorld.RemoveAnchor(consist[i].transform);
        }

        return loco;
    }

    // Zuege entfernen, die zu weit vom Spieler weg sind (oder bei ausgeschaltetem Schalter).
    private void Despawn(Vector3 player)
    {
        for (int i = NpcTrain.All.Count - 1; i >= 0; i--)
        {
            NpcTrain t = NpcTrain.All[i];

            if (t == null)
                continue;

            bool far = (t.transform.position - player).sqrMagnitude > despawnDistance * despawnDistance;

            if (far || !enabledNpcTrains)
                t.DestroyTrain();
        }
    }

    // =====================================================================
    //  Ohne Linien: umherfahrende Zuege (wie bisher)
    // =====================================================================

    private void WanderSpawn(TrackManager m, Vector3 player)
    {
        if (NpcTrain.All.Count >= maxWanderingTrains || Time.time < nextWander || m.locomotives == null || m.locomotives.Length == 0)
            return;

        TrackNetwork net = m.Network;
        List<TrackEdge> candidates = new List<TrackEdge>();

        foreach (KeyValuePair<int, TrackEdge> kv in net.edges)
        {
            TrackEdge e = kv.Value;

            if (e.length < minEdgeLength || net.bridgeEdges.Contains(e.id))
                continue;

            Vector3 mid, tan;
            e.Evaluate(e.length * 0.5f, out mid, out tan);

            float d = Vector3.Distance(mid, player);

            if (d >= wanderRing.x && d <= wanderRing.y)
                candidates.Add(e);
        }

        if (candidates.Count == 0)
            return;

        TrackEdge edge = candidates[Random.Range(0, candidates.Count)];
        float dist = edge.length * 0.5f;
        Vector3 pos, t2;
        edge.Evaluate(dist, out pos, out t2);

        if (!AreaFree(pos))
            return;

        Locomotive loco = SpawnConsist(m, net, edge.id, dist, Random.value < 0.5f ? 1 : -1, Random.Range(0, maxWagons + 1));

        if (loco == null)
            return;

        NpcTrain npc = loco.gameObject.AddComponent<NpcTrain>();
        npc.cruiseSpeed = Random.Range(6f, 9f);
        nextWander = Time.time + wanderSpawnInterval;
    }
}