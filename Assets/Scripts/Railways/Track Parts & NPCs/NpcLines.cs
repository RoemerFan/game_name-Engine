using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  NpcLines: Linien und Fahrplaene der Computer-Zuege.
//
//  Eine Linie verbindet zwei oder drei Haltestellen (Bahnhoefe von Doerfern und Siedlungen, Minen-Haltestellen)
//  im Kreis: A -> B -> (C ->) A ... Es faehrt genau ein Zug pro Linie.
//
//  Der Fahrplan haengt an der SPIELUHR (SkyController.Hour), nicht an der Spielzeit des Zuges:
//   - Ein Umlauf dauert 1, 2, 3, 4, 6, 8, 12 oder 24 Spielstunden (teilt den Tag ohne Rest). Danach beginnt er von vorn.
//   - Aus der Uhrzeit folgt immer, wo der Zug "eigentlich" gerade ist. Ist der Spieler weit weg, wird er nicht
//     gespielt; kommt man naeher, erscheint er genau dort, wo er laut Fahrplan sein muss.
//   - Die Anzeigetafeln im Bahnhof lesen die Ankunftszeiten direkt aus diesem Fahrplan.
// =====================================================================

public enum LineKind
{
    Freight,     // Fracht (Waren zwischen Mine und Dorf bzw. Dorf und Dorf)
    Passenger    // Personenverkehr (Vorbereitung: Fahrgaeste warten am Bahnhof, ein Personenzug nimmt sie mit)
}

// Eine Haltestelle: Stationsgleis mit Bahnsteig.
public class NpcStation
{
    public int id;
    public string name;
    public bool isMine;
    public VillagePlan plan;       // das Dorf, zu dem sie gehoert
    public Vector3 stopA, stopB;   // Anfang und Ende des Stationsgleises
    public float platformLength = 26f;
    public string good;            // nur Minen: Ware

    public Vector3 Mid { get { return (stopA + stopB) * 0.5f; } }

    public Vector3 Axis
    {
        get
        {
            Vector3 d = stopB - stopA;
            d.y = 0f;
            return d.sqrMagnitude > 0.01f ? d.normalized : Vector3.forward;
        }
    }

    // Steht das Stationsgleis (beide Enden im Netz)?
    public bool IsBuilt(TrackNetwork net)
    {
        return net != null && net.FindNode(stopA, 1f, false) != null && net.FindNode(stopB, 1f, false) != null;
    }

    // Haltepunkte am Bahnsteig. Faehrt der Zug in Richtung +Achse (A -> B), haelt er am hinteren Ende des Bahnsteigs
    // (mit der Lok vorn), in Gegenrichtung am anderen Ende.
    public void Goals(TrackNetwork net, List<RouteGoal> goals)
    {
        for (int sgn = -1; sgn <= 1; sgn += 2)
        {
            Vector3 p = Mid + Axis * (sgn * (platformLength * 0.5f - 1.5f));
            RouteGoal g;

            if (Locate(net, p, sgn, out g.edge, out g.dist, out g.dir))
                goals.Add(g);
        }
    }

    // Startzustaende "auf dem Bahnsteig": in beide Richtungen.
    public void Starts(TrackNetwork net, List<RouteStart> starts)
    {
        for (int sgn = -1; sgn <= 1; sgn += 2)
        {
            RouteStart s;

            if (Locate(net, Mid, sgn, out s.edge, out s.dist, out s.dir))
                starts.Add(s);
        }
    }

    // Gleisstueck, Abstand und Fahrtrichtung fuer einen Punkt am Stationsgleis (Richtung sgn * Achse).
    bool Locate(TrackNetwork net, Vector3 p, int sgn, out int edge, out float dist, out int dir)
    {
        float distance;
        dir = 1;

        if (!net.Project(p, out edge, out dist, out distance) || distance > 3f)
            return false;

        TrackEdge e = net.edges[edge];
        Vector3 pos, tan;
        e.Evaluate(dist, out pos, out tan);

        dir = Vector3.Dot(tan, Axis * sgn) >= 0f ? 1 : -1;
        return true;
    }
}

public class NpcLine
{
    public int id;
    public string name;
    public LineKind kind;
    public string cargo;                 // nur Fracht: Ware
    public List<NpcStation> stops = new List<NpcStation>();
    public int wagons = 2;               // Wagen pro Zug

    // ---- Fahrplan (Spielstunden) ----
    public float cycle;                  // Dauer eines Umlaufs
    public float phase;                  // Verschiebung gegen Mitternacht
    public float[] arrive;               // Ankunft an Haltestelle i (ab Umlaufbeginn)
    public float[] depart;               // Abfahrt von Haltestelle i
    public float[] legHours;             // Fahrzeit der Fahrt i -> i+1
    public float[] legLength;            // Laenge in Metern
    public float dwellHours;

    public NpcTrain live;                // der gerade gespielte Zug (oder null)

    public int Count { get { return stops.Count; } }

    // Baut den Fahrplan aus den Fahrzeiten der einzelnen Fahrten.
    public void BuildSchedule(float[] legTimesHours, float[] lengths, float dwell, float phaseHours)
    {
        int n = stops.Count;
        legHours = legTimesHours;
        legLength = lengths;
        dwellHours = dwell;
        phase = phaseHours;

        float total = 0f;

        for (int i = 0; i < n; i++)
            total += legTimesHours[i] + (i > 0 ? dwell : 0f);

        total += dwell;   // Aufenthalt an Haltestelle 0 am Ende

        float[] options = { 1f, 2f, 3f, 4f, 6f, 8f, 12f, 24f };
        cycle = 24f;

        foreach (float o in options)
        {
            if (o >= total * 1.12f)
            {
                cycle = o;
                break;
            }
        }

        arrive = new float[n];
        depart = new float[n];

        float t = 0f;
        depart[0] = 0f;

        for (int i = 0; i < n; i++)
        {
            int next = (i + 1) % n;
            t += legTimesHours[i];
            arrive[next] = t;

            if (next != 0)
            {
                t += dwell;
                depart[next] = t;
            }
        }

        // Der Rest des Umlaufs wartet der Zug an Haltestelle 0.
        depart[0] = cycle;
    }

    // Position im Umlauf (0 .. cycle) zu einer Uhrzeit.
    public float CyclePos(float hour)
    {
        return Mathf.Repeat(hour - phase, cycle);
    }

    // Wo "sollte" der Zug jetzt sein? stopIndex = Haltestelle (wartend) oder Fahrt i (unterwegs von i nach i+1).
    // progress: bei Fahrt 0..1 Anteil der Strecke.
    public bool TheoreticalState(float hour, out bool moving, out int index, out float progress)
    {
        moving = false;
        index = 0;
        progress = 0f;

        if (arrive == null || cycle <= 0f)
            return false;

        float c = CyclePos(hour);
        int n = stops.Count;

        for (int i = 0; i < n; i++)
        {
            int next = (i + 1) % n;
            float from = i == 0 ? 0f : depart[i];
            float to = next == 0 ? arrive[0] : arrive[next];

            if (c >= from && c < to)
            {
                moving = true;
                index = i;
                progress = legHours[i] > 0.0001f ? Mathf.Clamp01((c - from) / (to - from)) : 0f;
                return true;
            }
        }

        // Sonst wartet er an einer Haltestelle.
        for (int j = 0; j < n; j++)
        {
            float a = arrive[j];
            float d = j == 0 ? cycle : depart[j];

            if (c >= a && c < d)
            {
                index = j;
                return true;
            }
        }

        index = 0;
        return true;
    }

    // In wie vielen Spielstunden kommt der Zug planmaessig an Haltestelle j an?
    // late: wahr, wenn die Ankunftszeit schon vorbei ist (der Zug ist verspaetet): dann 0.
    public float HoursUntilArrival(int j, float hour)
    {
        float delta = Mathf.Repeat(arrive[j] - CyclePos(hour), cycle);
        return delta > cycle * 0.75f ? 0f : delta;
    }

    // In wie vielen Spielstunden soll der Zug von Haltestelle j abfahren? (0 = sofort, wenn schon Zeit ist)
    public float HoursUntilDeparture(int j, float hour)
    {
        float delta = Mathf.Repeat((j == 0 ? cycle : depart[j]) - CyclePos(hour), cycle);
        return delta > cycle * 0.5f ? 0f : delta;
    }

    public float ArriveHour(int j)
    {
        return Mathf.Repeat(phase + arrive[j], 24f);
    }
}

// Eine Zeile der Anzeigetafel.
public struct BoardEntry
{
    public float hour;        // geplante Ankunft (0 .. 24)
    public float untilHours;  // in wie vielen Spielstunden
    public string text;
    public int delayMinutes;
}

public static class NpcLines
{
    public static readonly List<NpcLine> All = new List<NpcLine>();
    public static readonly Dictionary<int, NpcStation> Stations = new Dictionary<int, NpcStation>();

    // Spielstunden pro Echtzeit-Sekunde (steht die Uhr, wird ein Standardwert genommen, damit nichts durch null teilt).
    public static float HoursPerSecond
    {
        get
        {
            float h = SkyController.HoursPerSecond;
            return h > 0.0001f ? h : 1f / 60f;
        }
    }

    public static void Clear()
    {
        All.Clear();
        Stations.Clear();
    }

    public static string FormatHour(float hour)
    {
        hour = Mathf.Repeat(hour, 24f);
        int h = Mathf.FloorToInt(hour);
        int m = Mathf.FloorToInt((hour - h) * 60f);

        if (m >= 60)
        {
            m = 0;
            h = (h + 1) % 24;
        }

        return h.ToString("00") + ":" + m.ToString("00");
    }

    // Stabiler Zahlenwert aus Text (string.GetHashCode ist nicht ueber Programmstarts stabil).
    public static int StableHash(string s)
    {
        unchecked
        {
            int h = 17;

            for (int i = 0; i < s.Length; i++)
                h = h * 31 + s[i];

            return h;
        }
    }

    public static NpcStation FindStation(int id)
    {
        NpcStation s;
        return Stations.TryGetValue(id, out s) ? s : null;
    }

    // Anzeigetafel: die naechsten Ankuenfte an dieser Haltestelle, nach Uhrzeit sortiert.
    public static void Upcoming(int stationId, int max, List<BoardEntry> result)
    {
        result.Clear();

        float now = SkyController.Hour;

        foreach (NpcLine line in All)
        {
            if (line.arrive == null)
                continue;

            for (int j = 0; j < line.Count; j++)
            {
                if (line.stops[j].id != stationId)
                    continue;

                // Ankunft aus Sicht des Fahrplans (auch wenn gerade kein Zug gespielt wird).
                float until = Mathf.Repeat(line.arrive[j] - line.CyclePos(now), line.cycle);

                BoardEntry e = new BoardEntry();
                e.untilHours = until;
                e.hour = Mathf.Repeat(now + until, 24f);

                NpcStation from = line.stops[(j + line.Count - 1) % line.Count];

                string what = line.kind == LineKind.Passenger
                    ? Loc.T("board.people")
                    : (string.IsNullOrEmpty(line.cargo) ? Loc.T("board.freight")
                        : (Loc.Has("good." + line.cargo) ? Loc.T("good." + line.cargo) : line.cargo));

                e.text = line.name + "  " + from.name + "  " + what;

                // Verspaetung eines gespielten Zuges, der als naechstes hier anhalten will.
                if (line.live != null && line.live.NextStopIndex == j && until < line.cycle * 0.75f)
                    e.delayMinutes = Mathf.RoundToInt(line.live.DelayHours() * 60f);

                result.Add(e);
            }
        }

        result.Sort((a, b) => a.untilHours.CompareTo(b.untilHours));

        if (result.Count > max)
            result.RemoveRange(max, result.Count - max);
    }
}