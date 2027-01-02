using UnityEngine;

// =====================================================================
//  VillageGrowth: Dorftyp, Eigenheit, Stufe, Zufriedenheit, Wachstum und Abstieg.
//
//  Grundidee:
//   - Jedes Dorf hat einen TYP (Bergbau, Forst, Landwirtschaft, Handwerk, Handel) und eine EIGENHEIT
//     (genuegsam, anspruchsvoll, fortschrittlich, zaeh). Beides folgt stabil aus dem Seed (gleich auf allen Rechnern).
//   - Die ZUFRIEDENHEIT (0 bis 100) naehert sich langsam einem Zielwert. Der Zielwert ergibt sich aus:
//       Waren (sind die benoetigten Waren im Lager?), Strom (Anteil der Haeuser am Netz, ab Stufe 2),
//       Ressourcen (sind die Vorkommen der Dorfmine noch da?) und Ansehen beim Spieler.
//   - Ist die Zufriedenheit hoch, sammelt das Dorf FORTSCHRITT. Hat es genug Fortschritt UND ist der Meilenstein der
//     naechsten Stufe erfuellt, steigt es auf (Stufe 1 bis 5).
//   - Ist die Zufriedenheit lange niedrig, waechst eine ABWANDERUNG an, und das Dorf steigt langsam eine Stufe ab
//     (Leute ziehen weg, z. B. wenn alle Vorkommen erschoepft sind).
//   - Siedlungen bei Minen (Aussenposten) und Doerfer ohne Bahnhof bleiben auf Stufe 2.
//
//  Alle Zahlen stehen am VillageSystem im Abschnitt "Wachstum" und sind im Inspector einstellbar.
//  Sichtbar: Beim Aufstieg entstehen neue Haeuser (Baustelle, dann Haus), beim Abstieg werden die zuletzt gebauten
//  abgerissen (siehe VillageExpansion). Die Zahl der Haeuser ist nicht gedeckelt.
// =====================================================================
public enum VillageType
{
    Mining = 0,
    Forestry = 1,
    Farming = 2,
    Crafts = 3,
    Trade = 4
}

public enum VillageTrait
{
    Modest = 0,       // genuegsam: kommt mit weniger Vorrat zurecht
    Demanding = 1,    // anspruchsvoll: wird schneller unzufrieden
    Progressive = 2,  // fortschrittlich: waechst schneller
    Resilient = 3     // zaeh: Abwanderung geht langsamer
}

// Ergebnis der Bewertung eines Dorfes (fuer die Anzeige).
public class VillageEval
{
    public float goods = 1f;       // 0..1
    public float power = 1f;       // 0..1 (im Verhaeltnis zum Ziel der Stufe)
    public float powerFraction;    // Anteil der Haeuser am Stromnetz
    public int housesTotal;
    public int housesPowered;
    public float resources = 1f;   // 0..1 (Rest der Vorkommen)
    public bool resourcesDepleted;
    public bool hasMined;
    public float reputation;
    public float target;           // Zielwert der Zufriedenheit 0..100
    public bool milestoneMet;
    public int maxLevel;
}

// Markiert ein Bauplatz-Objekt (siehe VillageSystem.BuildLot).
public class LotMarker : MonoBehaviour
{
    private VillageSystem sys;
    private VillagePart part;
    private Transform shell;
    private float fullHeight;
    private float footX, footZ;

    public void Setup(VillageSystem system, VillagePart p, Transform shellObject, float height)
    {
        sys = system;
        part = p;
        shell = shellObject;
        fullHeight = height;
        footX = p.size.x * 0.7f;
        footZ = p.size.y * 0.7f;
        Apply();
    }

    private void Update()
    {
        Apply();
    }

    // Der Rohbau waechst mit dem Baufortschritt von 0 bis zur Hausgroesse.
    private void Apply()
    {
        if (sys == null || part == null || shell == null)
            return;

        float duration = Mathf.Max(1f, part.buildDuration);
        float progress = Mathf.Clamp01(1f - (float)(part.buildEnd - sys.SimSeconds) / duration);
        float h = Mathf.Max(0.05f, fullHeight * progress);
        shell.localScale = new Vector3(footX, h, footZ);
        shell.localPosition = new Vector3(0f, 0.16f + h * 0.5f, 0f);
    }
}

public static class VillageGrowth
{
    // Wird ausgeloest, wenn ein Dorf auf- oder absteigt (Anzeige kann einen Hinweis zeigen).
    public static event System.Action<VillagePlan, int, bool> LevelChanged;

    public static VillageType TypeOf(VillagePlan plan)
    {
        if (plan.mineStops != null && plan.mineStops.Count > 0)
            return VillageType.Mining;

        if (plan.produces != null)
        {
            foreach (string g in plan.produces)
            {
                if (g == "Coal" || g == "IronOre")
                    return VillageType.Mining;
            }

            foreach (string g in plan.produces)
            {
                if (g == "Wood" || g == "Charcoal")
                    return VillageType.Forestry;
            }

            foreach (string g in plan.produces)
            {
                if (g == "Food")
                    return VillageType.Farming;
            }

            foreach (string g in plan.produces)
            {
                if (g == "Tools" || g == "IronIngots")
                    return VillageType.Crafts;
            }
        }

        return VillageType.Trade;
    }

    public static VillageTrait TraitOf(VillagePlan plan)
    {
        System.Random r = new System.Random(plan.id ^ 0x5A17);
        return (VillageTrait)r.Next(4);
    }

    public static int HouseCount(VillagePlan plan)
    {
        int n = 0;

        foreach (VillagePart part in plan.parts)
        {
            if (part.type >= 0)
                n++;
        }

        return n;
    }

    // Startstufe eines Dorfes (aus seiner Groesse).
    public static int InitialLevel(VillagePlan plan)
    {
        int h = HouseCount(plan);
        int level = h < 7 ? 1 : (h < 13 ? 2 : 3);
        if (plan.isStart)
            level = Mathf.Max(level, 3);

        return Mathf.Min(level, MaxLevel(plan));
    }

    // Zahl der Haeuser, die wirklich stehen (Baustellen und abgerissene zaehlen nicht).
    public static int BuiltHouseCount(VillagePlan plan)
    {
        int n = 0;

        foreach (VillagePart part in plan.parts)
        {
            if (part.type >= 0 && part.built && !part.removed)
                n++;
        }

        return n;
    }

    public static int MaxLevel(VillagePlan plan)
    {
        if (plan.isOutpost || !plan.hasStop)
            return 2;

        VillageSystem sys = VillageSystem.Instance;
        return sys != null ? Mathf.Max(3, sys.maxVillageLevel) : 5;
    }

    // Anteil der Haeuser am Stromnetz, den die Stufe "braucht".
    static float PowerTarget(int level)
    {
        switch (level)
        {
            case 2: return 0.2f;
            case 3: return 0.5f;
            case 4: return 0.75f;
            default: return level >= 5 ? 0.9f : 0f;
        }
    }

    // ---------- Bewertung ----------

    public static VillageEval Evaluate(VillageSystem sys, VillagePlan plan, VillageState st)
    {
        VillageEval e = new VillageEval();
        VillageTrait trait = TraitOf(plan);
        int level = Mathf.Max(1, st.level);

        e.maxLevel = MaxLevel(plan);
        e.reputation = st.reputation;

        // Waren: Sind die benoetigten Waren im Lager? (genuegsam: weniger noetig, anspruchsvoll: mehr)
        float need = trait == VillageTrait.Modest ? 0.2f : (trait == VillageTrait.Demanding ? 0.4f : 0.3f);

        if (plan.needs != null && plan.needs.Length > 0)
        {
            float sum = 0f;

            foreach (string g in plan.needs)
            {
                float v;
                st.stock.TryGetValue(g, out v);
                sum += Mathf.Clamp01(v / Mathf.Max(1f, sys.stockCapacity * need));
            }

            e.goods = sum / plan.needs.Length;
        }

        // Strom.
        e.housesTotal = BuiltHouseCount(plan);
        e.housesPowered = VillagePowerSystem.ConnectedCount(plan.id);
        e.powerFraction = e.housesTotal > 0 ? Mathf.Clamp01((float)e.housesPowered / e.housesTotal) : 0f;

        float powerTarget = PowerTarget(level);
        e.power = powerTarget > 0f ? Mathf.Clamp01(e.powerFraction / powerTarget) : 1f;

        // Ressourcen der Dorfmine(n).
        float resSum = 0f;
        int resCount = 0;

        if (plan.produces != null)
        {
            foreach (string g in plan.produces)
            {
                float remaining, total, depth;

                if ((g == "Coal" || g == "IronOre") && sys.DescribeMine(plan, g, out remaining, out total, out depth) && total > 0f)
                {
                    resSum += Mathf.Clamp01(remaining / total);
                    resCount++;
                }
            }
        }

        if (resCount > 0)
        {
            e.hasMined = true;
            e.resources = resSum / resCount;
            e.resourcesDepleted = e.resources < 0.1f;
        }

        // Zielwert der Zufriedenheit.
        float repScore = Mathf.Clamp01(st.reputation / (15f * level));
        float t;

        if (level >= 2)
            t = 0.3f * e.goods + 0.3f * e.power + 0.2f * e.resources + 0.2f * repScore;
        else
            t = 0.5f * e.goods + 0.3f * e.resources + 0.2f * repScore;

        // Wer von Anfang an gar nichts bekommt (Ansehen 0), ist trotzdem nicht ganz unzufrieden.
        t = 0.1f + 0.9f * t;

        if (trait == VillageTrait.Demanding)
            t *= 0.9f;

        e.target = Mathf.Clamp01(t) * 100f;
        e.milestoneMet = MilestoneMet(plan, st, e, level + 1);
        return e;
    }

    // Schluessel fuer die Anzeige: was verlangt die naechste Stufe? (Loc: vg.ms.<stufe>)
    public static bool MilestoneMet(VillagePlan plan, VillageState st, VillageEval e, int nextLevel)
    {
        switch (nextLevel)
        {
            case 2: return st.reputation >= 5f;
            case 3: return plan.hasStop && e.powerFraction >= 0.3f;
            case 4: return e.powerFraction >= 0.6f && st.reputation >= 30f;
            default: return nextLevel >= 5 && e.powerFraction >= 0.85f && st.reputation >= 60f;
        }
    }

    // ---------- Zeitschritt ----------

    // Rechnet dtSeconds weiter (vom VillageSystem aus Advance aufgerufen).
    public static void Tick(VillageSystem sys, VillagePlan plan, VillageState st, float dtSeconds)
    {
        if (st.level <= 0)
        {
            st.level = InitialLevel(plan);
            st.satisfaction = 55f;
        }

        // Nicht ueber lange Pausen hochrechnen (z. B. wenn man lange weit weg war).
        float dtMin = Mathf.Min(dtSeconds / 60f, sys.growthMaxCatchUpMinutes);

        if (dtMin <= 0f)
            return;

        VillageTrait trait = TraitOf(plan);
        VillageEval e = Evaluate(sys, plan, st);
        st.eval = e;

        // Zufriedenheit naehert sich dem Zielwert (hoechstens 3 Punkte pro Minute).
        float diff = e.target - st.satisfaction;
        st.satisfaction = Mathf.Clamp(st.satisfaction + Mathf.Clamp(diff, -3f, 3f) * dtMin, 0f, 100f);
        st.trend = Mathf.Abs(diff) < 2f ? 0 : (diff > 0f ? 1 : -1);

        int max = e.maxLevel;
        float speed = sys.growthSpeed * (trait == VillageTrait.Progressive ? 1.3f : 1f);

        // Fortschritt.
        if (st.level < max && st.satisfaction >= 60f)
            st.progress += (st.satisfaction - 55f) / 45f * speed * dtMin;
        else if (st.satisfaction < 50f)
            st.progress = Mathf.Max(0f, st.progress - 0.3f * dtMin);

        float need = sys.LevelProgressNeeded(st.level);

        if (st.level < max && st.progress >= need && e.milestoneMet)
        {
            st.level++;
            st.pendingBuilds += sys.housesPerLevelUp;
            st.progress = 0f;
            st.decline = 0f;
            st.satisfaction = Mathf.Max(0f, st.satisfaction - 10f);   // neue Ansprueche
            Announce(plan, st.level, true);
        }
        else if (st.progress > need)
        {
            st.progress = need;   // wartet auf den Meilenstein
        }

        // Abwanderung.
        float low = 35f;

        if (st.satisfaction < low)
        {
            float rate = (low - st.satisfaction) / low;

            if (trait == VillageTrait.Resilient)
                rate *= 0.5f;

            st.decline += rate * sys.declineSpeed * dtMin;
        }

        // Erschoepfte Vorkommen: Die Arbeit fehlt, die Leute ziehen langsam weg.
        if (e.hasMined && e.resourcesDepleted)
            st.decline += 0.4f * sys.declineSpeed * (trait == VillageTrait.Resilient ? 0.5f : 1f) * dtMin;

        if (st.satisfaction > 50f && !(e.hasMined && e.resourcesDepleted))
            st.decline = Mathf.Max(0f, st.decline - 0.5f * dtMin);

        if (st.decline >= sys.declineNeeded && st.level > 1)
        {
            st.level--;
            st.pendingDemolish += sys.housesPerLevelUp;
            st.decline = 0f;
            st.progress = 0f;
            st.satisfaction = Mathf.Max(st.satisfaction, 40f);
            Announce(plan, st.level, false);
        }
        else if (st.decline > sys.declineNeeded)
        {
            st.decline = sys.declineNeeded;
        }
    }

    static void Announce(VillagePlan plan, int level, bool up)
    {
        Debug.Log("Dorf " + plan.name + (up ? " steigt auf Stufe " : " faellt auf Stufe ") + level);

        if (LevelChanged != null)
            LevelChanged(plan, level, up);
    }
}