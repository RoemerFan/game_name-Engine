using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

// =====================================================================
//  VillageExpansion: Doerfer wachsen UNBEGRENZT. Neue Haeuser (und bei Platzmangel neue Nebenstrassen)
//  werden erst gewaehlt, wenn das Dorf eine Stufe aufsteigt.
//
//  Ablauf:
//   1. Das Dorf steigt auf: Es merkt sich "pendingBuilds" (Stufen-Zuwachs x "Neue Haeuser je Stufe").
//   2. Solange Platz ist, waehlt es einen Bauplatz entlang einer Strasse: nicht auf anderen Gebaeuden, nicht auf
//      Land des Spielers (PlotSystem), nicht auf Maschinen oder Bauteilen des Spielers, nicht an zu steilen Hängen.
//      Ist nichts frei, baut es eine neue Nebenstrasse und sucht dort weiter.
//   3. Der Bauplatz wird eingeebnet und sieht wie eine BAUSTELLE aus: Pfloecke, Schnur und ein Rohbau, der waehrend
//      der Bauzeit nach oben waechst. Danach steht das Haus.
//   4. Faellt das Dorf eine Stufe, werden die zuletzt gebauten Haeuser abgerissen.
//   Alles wird gespeichert (VillageState.grownData). Das urspruengliche Dorf aus dem Seed bleibt unveraendert.
//   Der Dorfradius waechst mit, sodass Dorfgelaende (PlotSystem) und Streckenplanung mitkommen.
// =====================================================================
public partial class VillageSystem
{
    [Header("Wachstum: Bauen (siehe VillageExpansion)")]
    [Tooltip("Hoechste Dorfstufe. Wie viele Haeuser ein Dorf am Ende hat, ist nicht begrenzt (nur durch Platz).")]
    [Min(2)] public int maxVillageLevel = 10;
    [Tooltip("So viele neue Gebaeude entstehen bei jedem Aufstieg (beim Abstieg werden so viele abgerissen).")]
    [Min(0)] public int housesPerLevelUp = 3;
    [Tooltip("So lange (Sekunden Spielzeit) dauert der Bau eines Hauses.")]
    [Min(5f)] public float constructionSeconds = 240f;
    [Tooltip("Hoechstens so viele Baustellen gleichzeitig pro Dorf.")]
    [Min(1)] public int maxActiveSites = 3;
    [Tooltip("Groesster Hoehenunterschied (Meter) auf einem Bauplatz.")]
    [Min(0.5f)] public float siteSlopeLimit = 3.5f;
    [Tooltip("Laenge einer neuen Nebenstrasse in Stuecken zu 8 m.")]
    [Min(2)] public int newStreetSegments = 5;

    public double SimSeconds { get { return simSeconds; } }

    private readonly HashSet<int> appliedGrown = new HashSet<int>();
    private readonly Dictionary<int, float> nextGrowthTry = new Dictionary<int, float>();
    private readonly Dictionary<int, int> growthFails = new Dictionary<int, int>();

    // ---------- Hilfen ----------

    private static Box2 BoxOf(Vector3 pos, Vector2 size, float yawDeg)
    {
        float rad = yawDeg * Mathf.Deg2Rad;
        Box2 b = new Box2();
        b.c = new Vector2(pos.x, pos.z);
        b.half = size * 0.5f;
        b.ax = new Vector2(Mathf.Cos(rad), -Mathf.Sin(rad));
        return b;
    }

    private bool GroundY(float x, float z, float refY, out float y)
    {
        RaycastHit hit;

        if (Physics.Raycast(new Vector3(x, refY + 80f, z), Vector3.down, out hit, 200f, ~0, QueryTriggerInteraction.Ignore))
        {
            y = hit.point.y;
            return true;
        }

        y = refY;
        return false;
    }

    // Prueft ein Rechteck auf freien, ebenen Platz. Liefert die Hoehe, auf die eingeebnet wird.
    private bool SiteFree(VillagePlan plan, Vector2 center, Vector2 size, float yaw, float margin, VillagePart ignore, out float height)
    {
        height = plan.level;
        Box2 box = BoxOf(new Vector3(center.x, 0f, center.y), size, yaw);

        // 1) Nicht auf anderen Teilen des Dorfes.
        foreach (VillagePart part in plan.parts)
        {
            if (part == ignore || part.removed || part.type == PartSign || part.type == PartBoard)
                continue;

            if (Overlap(box, BoxOf(part.pos, part.size, part.yaw), margin))
                return false;
        }

        // 2) Nicht auf Land des Spielers.
        if (PlotSystem.IsPlayerLand(new Vector3(center.x, plan.level, center.y), Mathf.Max(size.x, size.y) * 0.5f + 2f))
            return false;

        // 3) Boden geladen, nicht zu steil.
        if (!world.IsMeshedAround(new Vector3(center.x, plan.level, center.y), 1.5f))
            return false;

        float min = float.MaxValue, max = float.MinValue, sum = 0f;
        int n = 0;
        Vector2 ax = box.ax;
        Vector2 pz = new Vector2(-ax.y, ax.x);

        for (int ix = -1; ix <= 1; ix++)
        {
            for (int iz = -1; iz <= 1; iz++)
            {
                Vector2 p = center + ax * (ix * box.half.x) + pz * (iz * box.half.y);
                float y;

                if (!GroundY(p.x, p.y, plan.level, out y))
                    return false;

                min = Mathf.Min(min, y);
                max = Mathf.Max(max, y);
                sum += y;
                n++;
            }
        }

        if (max - min > siteSlopeLimit)
            return false;

        height = sum / n;

        if (Mathf.Abs(height - plan.level) > 8f)
            return false;

        // 4) Keine Maschinen/Bauteile des Spielers (oder Baeume, Felsen ...) ueber dem Boden.
        if (Physics.CheckBox(new Vector3(center.x, height + 3.5f, center.y),
                new Vector3(size.x * 0.5f + 0.5f, 2.5f, size.y * 0.5f + 0.5f),
                Quaternion.Euler(0f, yaw, 0f), ~0, QueryTriggerInteraction.Ignore))
            return false;

        foreach (BuildPiece piece in FindObjectsOfType<BuildPiece>())
        {
            Vector3 q = piece.transform.position;

            if (Overlap(box, BoxOf(q, new Vector2(1f, 1f), 0f), margin))
                return false;
        }

        return true;
    }

    // ---------- Neue Gebaeude ----------

    private int PickGrowthType(VillagePlan plan, System.Random r)
    {
        int[] counts = new int[buildingTypes.Count];

        foreach (VillagePart part in plan.parts)
        {
            if (part.type >= 0 && part.type < counts.Length && !part.removed)
                counts[part.type]++;
        }

        float total = 0f;

        for (int i = 0; i < buildingTypes.Count; i++)
            total += GrowthWeight(i, counts);

        if (total <= 0f)
            return -1;

        float roll = (float)r.NextDouble() * total;

        for (int i = 0; i < buildingTypes.Count; i++)
        {
            float w = GrowthWeight(i, counts);

            if (w <= 0f)
                continue;

            roll -= w;

            if (roll <= 0f)
                return i;
        }

        return -1;
    }

    private float GrowthWeight(int i, int[] counts)
    {
        VillageBuildingType t = buildingTypes[i];

        if (t.weight <= 0f || t.placement != VillagePlacement.Street || IsLegacyWell(t))
            return 0f;

        if (t.maxPerVillage > 0 && counts[i] >= t.maxPerVillage)
            return 0f;

        return t.weight;
    }

    private bool TryAddSite(VillagePlan plan, VillageState st, int attempt)
    {
        System.Random r = new System.Random(plan.id * 31 + st.grownCount * 7919 + attempt * 101 + 17);
        int type = PickGrowthType(plan, r);

        if (type < 0)
            return false;

        Vector2 fp = buildingTypes[type].footprint;
        Vector2 c0 = new Vector2(plan.center.x, plan.center.z);

        List<KeyValuePair<float, Vector3>> cands = new List<KeyValuePair<float, Vector3>>();   // x,z = Mitte; y = Drehung

        foreach (VillagePart seg in plan.parts)
        {
            if (seg.type != PartStreet || seg.removed)
                continue;

            float rad = seg.yaw * Mathf.Deg2Rad;
            Vector2 d = new Vector2(Mathf.Cos(rad), -Mathf.Sin(rad));
            Vector2 s0 = new Vector2(seg.pos.x, seg.pos.z);

            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 n = new Vector2(-d.y, d.x) * side;

                for (int off = -3; off <= 3; off += 3)
                {
                    Vector2 c = s0 + d * off + n * (seg.size.y * 0.5f + 2.5f + fp.y * 0.5f);
                    Vector2 front = -n;
                    float yaw = Mathf.Atan2(front.x, front.y) * Mathf.Rad2Deg;
                    float score = (c - c0).magnitude + (float)r.NextDouble() * 20f;
                    cands.Add(new KeyValuePair<float, Vector3>(score, new Vector3(c.x, yaw, c.y)));
                }
            }
        }

        cands.Sort((a, b) => a.Key.CompareTo(b.Key));

        for (int i = 0; i < cands.Count && i < 80; i++)
        {
            Vector3 cv = cands[i].Value;
            Vector2 c = new Vector2(cv.x, cv.z);
            float h;

            if (!SiteFree(plan, c, fp, cv.y, 1.5f, null, out h))
                continue;

            VillageBuildingType t = buildingTypes[type];

            VillagePart b = new VillagePart();
            b.type = type;
            b.typeName = t.name;
            b.size = fp;
            b.yaw = cv.y;
            b.pos = new Vector3(c.x, h, c.y);
            b.variant = r.Next();
            b.ownHeight = true;
            b.grown = true;
            b.built = false;
            b.buildDuration = constructionSeconds;
            b.buildEnd = simSeconds + constructionSeconds;

            plan.parts.Add(b);
            GrowRadius(plan, b);
            st.grownCount++;
            RefreshGrownData(plan, st);
            return true;
        }

        return false;
    }

    private void GrowRadius(VillagePlan plan, VillagePart part)
    {
        Vector3 d = part.pos - plan.center;
        d.y = 0f;
        float need = d.magnitude + part.size.magnitude * 0.5f + 6f;

        if (need > plan.radius)
            plan.radius = need;
    }

    // Neue Nebenstrasse, wenn an den vorhandenen Strassen nichts mehr frei ist.
    private bool TryAddStreet(VillagePlan plan, VillageState st, int attempt)
    {
        System.Random r = new System.Random(plan.id * 57 + st.grownCount * 104729 + attempt * 13 + 5);
        List<VillagePart> segs = new List<VillagePart>();

        foreach (VillagePart p in plan.parts)
        {
            if (p.type == PartStreet && !p.removed)
                segs.Add(p);
        }

        if (segs.Count == 0)
            return false;

        float width = streetWidth * 0.8f;
        float segLen = 8f;
        int count = Mathf.Max(2, newStreetSegments);

        for (int tries = 0; tries < 30; tries++)
        {
            VillagePart origin = segs[r.Next(segs.Count)];
            float rad = origin.yaw * Mathf.Deg2Rad;
            Vector2 d = new Vector2(Mathf.Cos(rad), -Mathf.Sin(rad));
            Vector2 n = new Vector2(-d.y, d.x) * (r.Next(2) == 0 ? 1 : -1);
            Vector2 start = new Vector2(origin.pos.x, origin.pos.z) + n * (origin.size.y * 0.5f);
            float total = segLen * count;
            float yaw = Mathf.Atan2(-n.y, n.x) * Mathf.Rad2Deg;

            float h0;

            if (!SiteFree(plan, start + n * (total * 0.5f), new Vector2(total, width), yaw, 3f, origin, out h0))
                continue;

            List<VillagePart> created = new List<VillagePart>();
            bool ok = true;
            float lastY = h0;

            for (int k = 0; k < count && ok; k++)
            {
                Vector2 c = start + n * (segLen * (k + 0.5f));
                float y;

                if (!GroundY(c.x, c.y, plan.level, out y) || Mathf.Abs(y - lastY) > 1.8f)
                {
                    ok = false;
                    break;
                }

                lastY = y;

                VillagePart seg = new VillagePart();
                seg.type = PartStreet;
                seg.typeName = "Street";
                seg.size = new Vector2(segLen, width);
                seg.yaw = yaw;
                seg.pos = new Vector3(c.x, y, c.y);
                seg.ownHeight = true;
                seg.grown = true;
                seg.built = true;
                created.Add(seg);
            }

            if (!ok)
                continue;

            foreach (VillagePart seg in created)
            {
                plan.parts.Add(seg);
                GrowRadius(plan, seg);
            }

            st.grownCount++;
            RefreshGrownData(plan, st);
            return true;
        }

        return false;
    }

    // Reisst das zuletzt gebaute (gewachsene) Haus ab.
    private bool RemoveNewestBuilding(VillagePlan plan, VillageState st)
    {
        for (int i = plan.parts.Count - 1; i >= 0; i--)
        {
            VillagePart p = plan.parts[i];

            if (p.grown && p.type >= 0 && !p.removed)
            {
                p.removed = true;
                RefreshGrownData(plan, st);
                return true;
            }
        }

        return false;
    }

    // Wird fuer jedes Dorf in der Naehe regelmaessig aufgerufen (aus UpdateVillage).
    private void ProcessGrowth(VillagePlan plan)
    {
        VillageState st = GetState(plan);

        if (st.pendingDemolish > 0)
        {
            RemoveNewestBuilding(plan, st);
            st.pendingDemolish--;
        }

        if (st.pendingBuilds <= 0)
            return;

        float next;

        if (nextGrowthTry.TryGetValue(plan.id, out next) && Time.time < next)
            return;

        int active = 0;

        foreach (VillagePart p in plan.parts)
        {
            if (p.grown && !p.built && !p.removed)
                active++;
        }

        if (active >= maxActiveSites)
            return;

        nextGrowthTry[plan.id] = Time.time + 2f;

        int fails;
        growthFails.TryGetValue(plan.id, out fails);

        if (TryAddSite(plan, st, fails))
        {
            st.pendingBuilds--;
            growthFails[plan.id] = 0;
            return;
        }

        // Kein Platz: erst eine neue Nebenstrasse versuchen, nach vielen Fehlschlaegen aufgeben.
        if (TryAddStreet(plan, st, fails))
        {
            growthFails[plan.id] = 0;
            return;
        }

        fails++;

        if (fails >= 12)
        {
            st.pendingBuilds--;
            fails = 0;
        }

        growthFails[plan.id] = fails;
    }

    // ---------- Speichern ----------

    // Alle gewachsenen Teile als Text (im VillageState), damit sie mit dem Spielstand gespeichert werden.
    private void RefreshGrownData(VillagePlan plan, VillageState st)
    {
        StringBuilder sb = new StringBuilder();
        CultureInfo ci = CultureInfo.InvariantCulture;

        foreach (VillagePart p in plan.parts)
        {
            if (!p.grown || p.removed)
                continue;

            if (sb.Length > 0)
                sb.Append(';');

            sb.Append(p.type == PartStreet ? "S" : "B").Append('|');
            sb.Append(p.typeName).Append('|');
            sb.Append(p.pos.x.ToString("R", ci)).Append('|').Append(p.pos.y.ToString("R", ci)).Append('|').Append(p.pos.z.ToString("R", ci)).Append('|');
            sb.Append(p.yaw.ToString("R", ci)).Append('|');
            sb.Append(p.size.x.ToString("R", ci)).Append('|').Append(p.size.y.ToString("R", ci)).Append('|');
            sb.Append(p.variant.ToString(ci)).Append('|');
            sb.Append(p.buildEnd.ToString("R", ci)).Append('|');
            sb.Append(p.buildDuration.ToString("R", ci));
        }

        st.grownData = sb.ToString();
    }

    // Stellt die gewachsenen Teile aus dem Spielstand wieder her (einmal pro Dorf).
    private void ApplyGrown(VillagePlan plan)
    {
        if (!appliedGrown.Add(plan.id))
            return;

        VillageState st = GetState(plan);

        if (string.IsNullOrEmpty(st.grownData))
            return;

        CultureInfo ci = CultureInfo.InvariantCulture;

        foreach (string entry in st.grownData.Split(';'))
        {
            string[] t = entry.Split('|');

            if (t.Length < 11)
                continue;

            VillagePart p = new VillagePart();
            bool street = t[0] == "S";
            p.typeName = t[1];

            if (street)
            {
                p.type = PartStreet;
            }
            else
            {
                p.type = buildingTypes.FindIndex(b => b.name == t[1]);

                if (p.type < 0)
                    continue;
            }

            float x, y, z, yaw, sx, sy;
            int variant;
            double end;
            float dur;

            if (!float.TryParse(t[2], NumberStyles.Float, ci, out x) || !float.TryParse(t[3], NumberStyles.Float, ci, out y) ||
                !float.TryParse(t[4], NumberStyles.Float, ci, out z) || !float.TryParse(t[5], NumberStyles.Float, ci, out yaw) ||
                !float.TryParse(t[6], NumberStyles.Float, ci, out sx) || !float.TryParse(t[7], NumberStyles.Float, ci, out sy) ||
                !int.TryParse(t[8], NumberStyles.Integer, ci, out variant) || !double.TryParse(t[9], NumberStyles.Float, ci, out end) ||
                !float.TryParse(t[10], NumberStyles.Float, ci, out dur))
                continue;

            p.pos = new Vector3(x, y, z);
            p.yaw = yaw;
            p.size = new Vector2(sx, sy);
            p.variant = variant;
            p.ownHeight = true;
            p.grown = true;
            p.buildEnd = end;
            p.buildDuration = dur;
            p.built = street || simSeconds >= end;
            plan.parts.Add(p);
            GrowRadius(plan, p);
        }
    }

    // Vor dem Laden eines Spielstands: gewachsene Teile entfernen, damit sie neu eingelesen werden.
    private void ResetGrownParts()
    {
        appliedGrown.Clear();
        growthFails.Clear();
        nextGrowthTry.Clear();

        foreach (VillagePlan plan in KnownVillages)
        {
            if (plan.parts.RemoveAll(p => p.grown) > 0)
                DespawnAll(plan);
        }
    }
}