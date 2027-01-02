using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  VillageResidents: die Bewohner eines Dorfes mit festem Tagesablauf.
//
//  Wird vom VillageSystem an das Wurzelobjekt jedes Dorfes gehaengt (Einstellungen dort unter "Bewohner").
//
//  Tagesablauf (nach der Spieluhr, SkyController.Hour):
//    Aufstehen -> Weg zur Arbeit -> arbeiten -> Weg zum Dorfplatz -> Feierabend am Dorfplatz -> Weg nach Hause -> schlafen.
//  Jeder Bewohner hat leicht andere Zeiten. Beim Schlafen ist die Figur unsichtbar (sie ist im Haus).
//
//  WICHTIG: Die Position wird jedes Bild aus der Uhrzeit BERECHNET (nicht schrittweise bewegt). Dadurch stimmt der
//  Ablauf auch, wenn das Dorf entladen und spaeter neu aufgebaut wird oder die Zeit springt - es muss nichts gespeichert werden.
//
//  Wege laufen ueber die Strassenstuecke des Dorfes (kuerzester Weg), damit niemand durch Haeuser geht.
//  Arbeitsplaetze: Laden, Scheune, Fabrik, Bahnhof, Rathaus (vor dem Gebaeude). Wer keinen hat, arbeitet vor dem eigenen Haus.
//  Aussehen/Namen: NpcFigure (Platzhalter, spaeter durch eigene Modelle ersetzbar).
// =====================================================================
public class VillageResidents : MonoBehaviour
{
    // Ein Weg als Linienzug mit Laengen.
    private class Path
    {
        public Vector3[] pts;
        public float[] cum;
        public float length;

        public Path(List<Vector3> list)
        {
            // Doppelte Punkte entfernen
            List<Vector3> clean = new List<Vector3>();

            for (int i = 0; i < list.Count; i++)
            {
                if (clean.Count == 0 || (clean[clean.Count - 1] - list[i]).sqrMagnitude > 0.01f)
                    clean.Add(list[i]);
            }

            if (clean.Count < 2)
                clean.Add(clean[0] + Vector3.forward * 0.1f);

            pts = clean.ToArray();
            cum = new float[pts.Length];

            for (int i = 1; i < pts.Length; i++)
                cum[i] = cum[i - 1] + Vector3.Distance(pts[i - 1], pts[i]);

            length = cum[pts.Length - 1];
        }

        // Punkt und Laufrichtung nach s Metern.
        public Vector3 At(float s, out Vector3 dir)
        {
            s = Mathf.Clamp(s, 0f, length);

            for (int i = 1; i < pts.Length; i++)
            {
                if (s <= cum[i] || i == pts.Length - 1)
                {
                    float seg = Mathf.Max(0.0001f, cum[i] - cum[i - 1]);
                    float t = Mathf.Clamp01((s - cum[i - 1]) / seg);

                    dir = pts[i] - pts[i - 1];
                    dir.y = 0f;
                    return Vector3.Lerp(pts[i - 1], pts[i], t);
                }
            }

            dir = Vector3.forward;
            return pts[0];
        }
    }

    private class Resident
    {
        public NpcFigure fig;
        public Path toWork, toLeisure, toHome;
        public Vector3 work, leisure, home;
        public float workYaw, leisureYaw, homeYaw;
        public float wake, workEnd, leisureEnd;
    }

    private readonly List<Resident> residents = new List<Resident>();
    private readonly List<Vector3> nodes = new List<Vector3>();
    private readonly List<List<int>> links = new List<List<int>>();

    private float groundY;
    private float walkSpeed = 1.3f;

    private static readonly Color[] Shirts =
    {
        new Color(0.55f, 0.25f, 0.22f), new Color(0.25f, 0.42f, 0.30f), new Color(0.30f, 0.34f, 0.55f), new Color(0.60f, 0.50f, 0.25f),
        new Color(0.45f, 0.30f, 0.45f), new Color(0.28f, 0.50f, 0.52f), new Color(0.50f, 0.50f, 0.50f), new Color(0.65f, 0.38f, 0.25f)
    };

    private static readonly Color[] Caps =
    {
        new Color(0.20f, 0.17f, 0.14f), new Color(0.35f, 0.25f, 0.15f), new Color(0.15f, 0.20f, 0.25f), new Color(0.50f, 0.45f, 0.35f)
    };

    // Baut die Bewohner des Dorfes. yawOffset = "Prefab Yaw Offset" des VillageSystem (Richtung der Tuer).
    public void Setup(VillagePlan plan, float yawOffset, int maxResidents, float speed)
    {
        walkSpeed = Mathf.Max(0.3f, speed);
        groundY = plan.level - VoxelWorld.FlattenSink;

        System.Random rnd = new System.Random(plan.id * 7919 + 13);

        // ----- Strassen als Wegenetz -----
        foreach (VillagePart p in plan.parts)
        {
            if (p.type == VillageSystem.PartStreet)
                nodes.Add(new Vector3(p.pos.x, groundY, p.pos.z));
        }

        for (int i = 0; i < nodes.Count; i++)
            links.Add(new List<int>());

        for (int i = 0; i < nodes.Count; i++)
        {
            for (int j = i + 1; j < nodes.Count; j++)
            {
                if ((nodes[i] - nodes[j]).sqrMagnitude <= 11f * 11f)
                {
                    links[i].Add(j);
                    links[j].Add(i);
                }
            }
        }

        // ----- Haeuser und Arbeitsplaetze sammeln -----
        List<VillagePart> houses = new List<VillagePart>();
        List<VillagePart> jobs = new List<VillagePart>();

        foreach (VillagePart p in plan.parts)
        {
            if (!p.built || p.removed)
                continue;

            if (p.typeName == "House" || p.typeName == "BigHouse")
                houses.Add(p);
            else if (IsJobType(p.typeName))
                jobs.Add(p);
        }

        // Dorfplatz: Mitte des Dorfes (dort steht meist der Brunnen)
        Vector3 square = new Vector3(plan.center.x, groundY, plan.center.z);

        int index = 0;

        foreach (VillagePart house in houses)
        {
            int count = house.typeName == "BigHouse" ? 2 : (rnd.NextDouble() < 0.4 ? 2 : 1);

            for (int k = 0; k < count && residents.Count < maxResidents; k++)
            {
                AddResident(plan, house, jobs, square, yawOffset, rnd, index++);
            }

            if (residents.Count >= maxResidents)
                break;
        }
    }

    private static bool IsJobType(string n)
    {
        switch (n)
        {
            case "Shop": case "Barn": case "Factory": case "Station": case "TownHall":
            case "Bakery": case "Inn": case "Smithy": case "Chapel": case "PostOffice":
            case "FireStation": case "Sawmill": case "Windmill":
                return true;
        }

        return false;
    }

    private static string RoleOf(string n)
    {
        switch (n)
        {
            case "Shop": return "npc.role.shop";
            case "Barn": return "npc.role.farmer";
            case "Factory": return "npc.role.factory";
            case "Station": return "npc.role.station";
            case "TownHall": return "npc.role.mayor";
            case "Bakery": return "npc.role.baker";
            case "Inn": return "npc.role.innkeeper";
            case "Smithy": return "npc.role.smith";
            case "Chapel": return "npc.role.priest";
            case "PostOffice": return "npc.role.postman";
            case "FireStation": return "npc.role.firefighter";
            case "Sawmill": return "npc.role.sawyer";
            case "Windmill": return "npc.role.miller";
        }

        return "npc.role.villager";
    }

    private Vector3 FrontOf(VillagePart part, float yawOffset, float distance, float sideways)
    {
        Quaternion rot = Quaternion.Euler(0f, part.yaw + yawOffset, 0f);
        Vector3 p = part.pos + rot * Vector3.forward * (part.size.y * 0.5f + distance) + rot * Vector3.right * sideways;
        p.y = groundY;
        return p;
    }

    private void AddResident(VillagePlan plan, VillagePart house, List<VillagePart> jobs, Vector3 square,
                             float yawOffset, System.Random rnd, int index)
    {
        Resident r = new Resident();

        // Zuhause: vor der Haustuer
        r.home = FrontOf(house, yawOffset, 1.0f, 0f);
        r.homeYaw = house.yaw + yawOffset;

        // Arbeit: vor einem Gebaeude oder (ohne Arbeitsplatz) vor dem eigenen Haus
        string roleKey = "npc.role.villager";
        VillagePart job = jobs.Count > 0 ? jobs[index % jobs.Count] : null;

        if (job != null)
        {
            float side = ((float)rnd.NextDouble() - 0.5f) * Mathf.Min(6f, job.size.x * 0.6f);
            r.work = FrontOf(job, yawOffset, 1.6f + (float)rnd.NextDouble() * 1.2f, side);
            r.workYaw = job.yaw + yawOffset;

            roleKey = RoleOf(job.typeName);
        }
        else
        {
            r.work = FrontOf(house, yawOffset, 3.5f, 2.5f);
            r.workYaw = house.yaw + yawOffset + 180f;
        }

        // Feierabend: um den Dorfplatz herum
        float ang = (float)rnd.NextDouble() * Mathf.PI * 2f;
        float rad = 3f + (float)rnd.NextDouble() * 4f;
        r.leisure = square + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * rad;
        Vector3 toCenter = square - r.leisure;
        r.leisureYaw = Mathf.Atan2(toCenter.x, toCenter.z) * Mathf.Rad2Deg;

        // Zeiten (Spielstunden), pro Person leicht verschoben
        r.wake = 5.5f + (float)rnd.NextDouble() * 1.8f;
        r.workEnd = 16.0f + (float)rnd.NextDouble() * 2.0f;
        r.leisureEnd = 19.5f + (float)rnd.NextDouble() * 2.0f;

        r.toWork = MakePath(r.home, r.work);
        r.toLeisure = MakePath(r.work, r.leisure);
        r.toHome = MakePath(r.leisure, r.home);

        int seed = plan.id * 131 + index * 17 + 3;
        string name = NpcFigure.NameFor(seed);

        r.fig = NpcFigure.Create(transform, r.home, r.homeYaw, name, roleKey,
            Shirts[Mathf.Abs(seed) % Shirts.Length], Caps[Mathf.Abs(seed / 7) % Caps.Length], false, false);

        r.fig.SetVisible(false);
        residents.Add(r);
    }

    // ---------- Wegesuche ueber die Strassenstuecke ----------

    private int NearestNode(Vector3 p)
    {
        int best = -1;
        float bestSq = float.MaxValue;

        for (int i = 0; i < nodes.Count; i++)
        {
            float sq = (nodes[i] - p).sqrMagnitude;

            if (sq < bestSq)
            {
                bestSq = sq;
                best = i;
            }
        }

        return best;
    }

    private Path MakePath(Vector3 a, Vector3 b)
    {
        List<Vector3> pts = new List<Vector3>();
        pts.Add(a);

        int na = NearestNode(a);
        int nb = NearestNode(b);

        if (na >= 0 && nb >= 0)
        {
            // Dijkstra auf dem kleinen Netz
            int n = nodes.Count;
            float[] dist = new float[n];
            int[] prev = new int[n];
            bool[] done = new bool[n];

            for (int i = 0; i < n; i++)
            {
                dist[i] = float.MaxValue;
                prev[i] = -1;
            }

            dist[na] = 0f;

            for (int step = 0; step < n; step++)
            {
                int u = -1;
                float best = float.MaxValue;

                for (int i = 0; i < n; i++)
                {
                    if (!done[i] && dist[i] < best)
                    {
                        best = dist[i];
                        u = i;
                    }
                }

                if (u < 0 || u == nb)
                    break;

                done[u] = true;

                foreach (int v in links[u])
                {
                    float nd = dist[u] + Vector3.Distance(nodes[u], nodes[v]);

                    if (nd < dist[v])
                    {
                        dist[v] = nd;
                        prev[v] = u;
                    }
                }
            }

            if (dist[nb] < float.MaxValue)
            {
                List<int> chain = new List<int>();

                for (int c = nb; c >= 0; c = prev[c])
                    chain.Add(c);

                for (int i = chain.Count - 1; i >= 0; i--)
                    pts.Add(nodes[chain[i]]);
            }
        }

        pts.Add(b);
        return new Path(pts);
    }

    // ---------- Tagesablauf ----------

    // Dauer eines Weges in Spielstunden (der Weg dauert immer gleich lang in Echtzeit, egal wie schnell die Uhr laeuft).
    private float Duration(Path p, float hoursPerSecond)
    {
        return Mathf.Min(1.5f, p.length / walkSpeed * hoursPerSecond);
    }

    private void Update()
    {
        float hps = Mathf.Max(SkyController.HoursPerSecond, 0.0001f);
        float hour = SkyController.Hour;

        // Ohne Himmel-Uhr (steht auf 0 und laeuft nicht) ist es Mittag.
        if (SkyController.HoursPerSecond <= 0f && hour <= 0.001f)
            hour = 12f;

        for (int i = 0; i < residents.Count; i++)
            Evaluate(residents[i], hour, hps);
    }

    private void Evaluate(Resident r, float hour, float hps)
    {
        float d1 = Duration(r.toWork, hps);
        float d2 = Duration(r.toLeisure, hps);
        float d3 = Duration(r.toHome, hps);

        float w = r.wake;
        float e = Mathf.Max(r.workEnd, w + d1 + 1.5f);
        float l = Mathf.Max(r.leisureEnd, e + d2 + 0.75f);

        float h = hour;

        if (h < w)
            h += 24f;

        Path walk = null;
        float s = 0f;
        Vector3 idlePos = r.home;
        float idleYaw = r.homeYaw;
        bool sleeping = false;

        if (h < w + d1)         { walk = r.toWork;    s = (h - w) / d1 * walkLength(r.toWork); }
        else if (h < e)         { idlePos = r.work;    idleYaw = r.workYaw; }
        else if (h < e + d2)    { walk = r.toLeisure; s = (h - e) / d2 * walkLength(r.toLeisure); }
        else if (h < l)         { idlePos = r.leisure; idleYaw = r.leisureYaw; }
        else if (h < l + d3)    { walk = r.toHome;    s = (h - l) / d3 * walkLength(r.toHome); }
        else                    { sleeping = true; }

        if (sleeping)
        {
            r.fig.SetVisible(false);
            return;
        }

        r.fig.SetVisible(true);

        if (walk != null)
        {
            Vector3 dir;
            Vector3 pos = walk.At(s, out dir);

            r.fig.transform.position = pos;

            if (dir.sqrMagnitude > 0.0001f)
            {
                Quaternion target = Quaternion.LookRotation(dir.normalized, Vector3.up);
                r.fig.transform.rotation = Quaternion.Slerp(r.fig.transform.rotation, target, 1f - Mathf.Exp(-8f * Time.deltaTime));
            }

            r.fig.walking = true;
            r.fig.faceGuests = false;
        }
        else
        {
            r.fig.transform.position = idlePos;
            r.fig.walking = false;
            r.fig.faceGuests = true;
            r.fig.SetRestYaw(idleYaw);
        }
    }

    private static float walkLength(Path p)
    {
        return p.length;
    }
}