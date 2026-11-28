using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  TrainRouter: sucht einen Weg fuer einen Zug durch das Gleisnetz.
//
//  Ein "Zustand" ist ein Gleisstueck plus Fahrtrichtung (+1 = von Punkt a nach Punkt b).
//  An jedem Punkt gelten die Regeln des Netzes:
//   - Verbindung (2 Stuecke): es geht auf das andere Stueck.
//   - Weiche (3 Stuecke): vom Einzelgleis auf einen der beiden Abzweige, aus einem Abzweig nur aufs Einzelgleis.
//   - Gleisende (1 Stueck): der Zug kann dort umkehren (kostet etwas), sofern erlaubt.
//  Gesucht wird der kuerzeste Weg (Dijkstra). Mit "extra" lassen sich Stuecke teurer machen
//  (z. B. besetzte oder von einem Gegenzug reservierte Gleise), damit Ausweichgleise bevorzugt werden.
// =====================================================================

// Ein Abschnitt des Weges: auf diesem Gleisstueck von "from" nach "to" (Meter ab Punkt a).
public struct RouteStep
{
    public int edge;
    public int dir;       // +1: von a nach b, -1: von b nach a
    public float from;
    public float to;

    public float Length { get { return Mathf.Abs(to - from); } }
}

public class TrainRoute
{
    public List<RouteStep> steps = new List<RouteStep>();
    public float length;        // Gesamtlaenge in Metern
    public int reversals;       // wie oft der Zug am Gleisende umkehren muss
    public float cost;          // Kosten inklusive Zuschlaegen
}

// Ein Ziel: Stelle auf einem Gleisstueck, an der der Zug halten soll. dir = 0: beide Fahrtrichtungen sind erlaubt.
public struct RouteGoal
{
    public int edge;
    public float dist;
    public int dir;
}

// Ein Startzustand: Position und Fahrtrichtung.
public struct RouteStart
{
    public int edge;
    public float dist;
    public int dir;
}

public static class TrainRouter
{
    // Zuschlag (Meter-Aequivalent) fuer das Umkehren am Gleisende.
    public const float ReverseCost = 40f;

    // Zusatzkosten fuer ein Gleisstueck in einer Richtung (0 = keine, >= BlockedCost = praktisch gesperrt).
    public delegate float EdgeCost(int edgeId, int dir);

    public const float BlockedCost = 5000f;

    static int Key(int edge, int dir)
    {
        return edge * 2 + (dir > 0 ? 1 : 0);
    }

    // Kleine Prioritaetsschlange (Binaerhalde) fuer Dijkstra.
    class Heap
    {
        readonly List<float> prio = new List<float>();
        readonly List<int> item = new List<int>();

        public int Count { get { return item.Count; } }

        public void Push(float p, int v)
        {
            prio.Add(p);
            item.Add(v);

            int i = item.Count - 1;

            while (i > 0)
            {
                int parent = (i - 1) / 2;

                if (prio[parent] <= prio[i])
                    break;

                Swap(i, parent);
                i = parent;
            }
        }

        public int Pop(out float p)
        {
            p = prio[0];
            int v = item[0];

            int last = item.Count - 1;
            prio[0] = prio[last];
            item[0] = item[last];
            prio.RemoveAt(last);
            item.RemoveAt(last);

            int i = 0;

            while (true)
            {
                int l = i * 2 + 1, r = l + 1, m = i;

                if (l < item.Count && prio[l] < prio[m]) m = l;
                if (r < item.Count && prio[r] < prio[m]) m = r;
                if (m == i) break;

                Swap(i, m);
                i = m;
            }

            return v;
        }

        void Swap(int a, int b)
        {
            float tp = prio[a]; prio[a] = prio[b]; prio[b] = tp;
            int ti = item[a]; item[a] = item[b]; item[b] = ti;
        }
    }

    // Die Folgezustaende hinter einem Zustand (Gleisstueck e in Richtung dir).
    static void Next(TrackNetwork net, TrackEdge e, int dir, bool allowReverse, List<int[]> result)
    {
        result.Clear();

        int nodeId = dir > 0 ? e.b : e.a;
        TrackNode n;

        if (!net.nodes.TryGetValue(nodeId, out n))
            return;

        int deg = n.Degree;

        if (deg <= 1)
        {
            // Gleisende: Umkehren (selbes Stueck, andere Richtung).
            if (allowReverse)
                result.Add(new int[] { e.id, -dir, 1 });

            return;
        }

        if (deg == 2)
        {
            AddNext(net, n, net.OtherEdge(nodeId, e.id), result);
            return;
        }

        // Weiche
        int stem = net.StemOf(n);

        if (e.id == stem)
        {
            int b0, b1;
            net.Branches(n, out b0, out b1);
            AddNext(net, n, b0, result);
            AddNext(net, n, b1, result);
        }
        else
        {
            AddNext(net, n, stem, result);
        }
    }

    static void AddNext(TrackNetwork net, TrackNode n, int edgeId, List<int[]> result)
    {
        TrackEdge ne;

        if (edgeId < 0 || net.bridgeEdges.Contains(edgeId) || !net.edges.TryGetValue(edgeId, out ne))
            return;

        // Wir verlassen den Punkt n ueber ne: Richtung + wenn n der Anfang ist.
        result.Add(new int[] { edgeId, ne.a == n.id ? 1 : -1, 0 });
    }

    // Sucht den guenstigsten Weg von einem der Startzustaende zu einem der Ziele.
    // maxCost begrenzt die Suche (Meter). null = nichts gefunden.
    public static TrainRoute Find(TrackNetwork net, IList<RouteStart> starts, IList<RouteGoal> goals,
                                  EdgeCost extra = null, bool allowReverse = true, float maxCost = 3000f)
    {
        if (net == null || starts == null || goals == null || starts.Count == 0 || goals.Count == 0)
            return null;

        Dictionary<int, float> cost = new Dictionary<int, float>();
        Dictionary<int, int> prev = new Dictionary<int, int>();
        Dictionary<int, RouteStart> startOf = new Dictionary<int, RouteStart>();
        Heap heap = new Heap();

        // Startzustaende: Kosten = Restlaenge des Stuecks in Fahrtrichtung.
        foreach (RouteStart s in starts)
        {
            TrackEdge e;

            if (!net.edges.TryGetValue(s.edge, out e))
                continue;

            int k = Key(s.edge, s.dir);

            if (cost.ContainsKey(k))
                continue;

            // Kosten = Weg bis zum EINSTIEG in diesen Zustand (am Start: 0).
            cost[k] = 0f;
            startOf[k] = s;
            heap.Push(0f, k);
        }

        float bestTotal = float.MaxValue;
        int bestState = -1;
        int bestGoal = -1;

        List<int[]> next = new List<int[]>();
        HashSet<int> closed = new HashSet<int>();

        while (heap.Count > 0)
        {
            float c;
            int k = heap.Pop(out c);

            if (!closed.Add(k))
                continue;

            if (c > maxCost || c >= bestTotal)
                break;

            int edgeId = k >> 1;
            int dir = (k & 1) == 1 ? 1 : -1;
            TrackEdge e = net.edges[edgeId];

            RouteStart st0;
            bool isStart = startOf.TryGetValue(k, out st0);

            // Stelle, an der der Zug in dieses Stueck kommt, und die Laenge, die er darin zuruecklegt.
            float entry = isStart ? st0.dist : (dir > 0 ? 0f : e.length);
            float stepLen = dir > 0 ? e.length - entry : entry;

            // Ziel auf diesem Stueck? (Es muss in Fahrtrichtung vor dem Einstieg liegen.)
            for (int gi = 0; gi < goals.Count; gi++)
            {
                RouteGoal g = goals[gi];

                if (g.edge != edgeId || (g.dir != 0 && g.dir != dir))
                    continue;

                if ((g.dist - entry) * dir < -0.01f)
                    continue;

                float total = c + Mathf.Abs(g.dist - entry);

                if (total < bestTotal)
                {
                    bestTotal = total;
                    bestState = k;
                    bestGoal = gi;
                }
            }

            Next(net, e, dir, allowReverse, next);

            foreach (int[] nx in next)
            {
                int nk = Key(nx[0], nx[1]);

                float nc = c + stepLen;

                if (nx[2] == 1)
                    nc += ReverseCost;

                if (extra != null)
                    nc += extra(nx[0], nx[1]);

                float old;

                if (cost.TryGetValue(nk, out old) && old <= nc)
                    continue;

                cost[nk] = nc;
                prev[nk] = k;
                heap.Push(nc, nk);
            }
        }

        if (bestState < 0)
            return null;

        // Weg zurueckverfolgen.
        List<int> chain = new List<int>();
        int cur = bestState;

        while (true)
        {
            chain.Add(cur);

            int p;

            if (!prev.TryGetValue(cur, out p))
                break;

            cur = p;
        }

        chain.Reverse();

        TrainRoute route = new TrainRoute();
        RouteGoal goal = goals[bestGoal];
        route.cost = bestTotal;

        for (int i = 0; i < chain.Count; i++)
        {
            int k = chain[i];
            int edgeId = k >> 1;
            int dir = (k & 1) == 1 ? 1 : -1;
            TrackEdge e = net.edges[edgeId];

            RouteStep step = new RouteStep();
            step.edge = edgeId;
            step.dir = dir;

            RouteStart st;
            float entry = i == 0 && startOf.TryGetValue(k, out st) ? st.dist : (dir > 0 ? 0f : e.length);

            step.from = entry;
            step.to = i == chain.Count - 1 ? goal.dist : (dir > 0 ? e.length : 0f);

            if (i > 0 && chain[i - 1] >> 1 == edgeId)
                route.reversals++;

            route.steps.Add(step);
            route.length += step.Length;
        }

        return route;
    }

    // Wo liegt die Stelle "s" Meter vom Anfang des Weges? (Gleisstueck, Abstand, Fahrtrichtung)
    public static bool Locate(TrainRoute route, float s, out int edge, out float dist, out int dir)
    {
        edge = -1;
        dist = 0f;
        dir = 1;

        if (route == null || route.steps.Count == 0)
            return false;

        s = Mathf.Max(0f, s);

        for (int i = 0; i < route.steps.Count; i++)
        {
            RouteStep st = route.steps[i];
            float len = st.Length;

            if (s <= len || i == route.steps.Count - 1)
            {
                edge = st.edge;
                dir = st.dir;
                dist = st.from + st.dir * Mathf.Min(s, len);
                return true;
            }

            s -= len;
        }

        return false;
    }

    // Wie weit (Meter) ist es von einer Position bis zum Ende des Weges? Sucht die Position ab Schritt "fromStep".
    // Gibt -1 zurueck, wenn die Position nicht auf dem Weg liegt.
    public static float Remaining(TrainRoute route, int edge, float dist, int dir, int fromStep, out int stepIndex)
    {
        stepIndex = fromStep;

        if (route == null)
            return -1f;

        int last = Mathf.Min(route.steps.Count - 1, fromStep + 6);

        for (int i = Mathf.Max(0, fromStep); i <= last; i++)
        {
            RouteStep st = route.steps[i];

            if (st.edge != edge || st.dir != dir)
                continue;

            // Liegt die Position innerhalb dieses Abschnitts (mit etwas Toleranz)?
            float ahead = (st.to - dist) * dir;

            if (ahead < -1.5f || (dist - st.from) * dir < -1.5f)
                continue;

            float rest = Mathf.Max(0f, ahead);

            for (int j = i + 1; j < route.steps.Count; j++)
                rest += route.steps[j].Length;

            stepIndex = i;
            return rest;
        }

        return -1f;
    }
}