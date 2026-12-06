using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  VillageDecor: Dekoration eines Dorfes (Platzhalter aus einfachen Formen).
//
//  Wird vom VillageSystem an das Wurzelobjekt jedes Dorfes gehaengt (Einstellungen dort unter "Dekoration").
//  Alles entsteht aus dem Dorfplan und dem Seed: gleiches Dorf = gleiche Dekoration.
//
//  Was es gibt:
//   - Strassenlaternen an der Hauptstrasse (leuchten nachts).
//   - Gartenzaeune um manche Haeuser (vorn offen), Holzstapel hinter Haeusern.
//   - Heuballen an Scheunen, Kisten und Faesser an Laeden und Fabriken.
//   - Baenke auf dem Dorfplatz.
//  Alles wird nicht auf Gebaeude gesetzt (Pruefung gegen alle Grundflaechen).
//  Spaeter kannst du jedes Teil durch eigene Prefabs ersetzen: die Methoden unten (Lamp, Fence, Bench ...) sind klein und getrennt.
// =====================================================================
public class VillageDecor : MonoBehaviour
{
    private VillagePlan plan;
    private float groundY;
    private float yawOffset;
    private System.Random rnd;

    private readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
    private readonly List<Material> lampMaterials = new List<Material>();
    private readonly List<Light> lampLightList = new List<Light>();
    private float nextLampCheck;

    // Einstellungen des Laternenlichts (kommen vom VillageSystem, vor Setup aufrufen)
    private bool lightsOn = true;
    private float lightRange = 13f;
    private float lightIntensity = 1.6f;
    private Color lightColor = new Color(1f, 0.82f, 0.5f);
    private float lightDistance = 70f;

    private float lampLevel;       // 0 = aus, 1 = voll an (blendet langsam ueber die Daemmerung)
    private float lampTarget;
    private float lastAppliedLevel = -1f;

    public void SetLampLights(bool enabled, float range, float intensity, Color color, float distance)
    {
        lightsOn = enabled;
        lightRange = range;
        lightIntensity = intensity;
        lightColor = color;
        lightDistance = distance;
    }

    // Baut die Dekoration. yawOffset = "Prefab Yaw Offset" des VillageSystem, streetWidth = Breite der Hauptstrasse.
    public void Setup(VillagePlan village, float prefabYawOffset, float streetWidth, float density)
    {
        plan = village;
        yawOffset = prefabYawOffset;
        groundY = plan.level - VoxelWorld.FlattenSink;
        rnd = new System.Random(plan.id * 4099 + 71);

        density = Mathf.Clamp01(density);

        BuildLamps(streetWidth);

        foreach (VillagePart part in plan.parts)
        {
            if (part.type < 0)
                continue;

            switch (part.typeName)
            {
                case "House":
                case "BigHouse":
                    if (rnd.NextDouble() < 0.6 * density) BuildFence(part);
                    if (rnd.NextDouble() < 0.4 * density) BuildWoodpile(part);
                    break;

                case "Barn":
                    BuildHay(part, density);
                    break;

                case "Shop":
                case "Factory":
                    BuildCrates(part, density);
                    break;
            }
        }

        if (plan.parts.Count >= 10)
        {
            BuildBenches();
            BuildMarketStalls(density);
        }
    }

    // ---------- Hilfen ----------

    private Material Mat(Color c)
    {
        Material m;

        if (!materials.TryGetValue(c, out m))
        {
            m = TrackManager.MakeMaterial(c, 0f);
            materials[c] = m;
        }

        return m;
    }

    // Ein Stueck (Quader/Zylinder ...) an Weltposition. center = Mitte des Stuecks.
    private GameObject Piece(string name, PrimitiveType type, Vector3 center, Vector3 scale, float yaw, Color color, bool collider)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = name;
        g.transform.SetParent(transform, false);
        g.transform.position = center;
        g.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = Mat(color);

        if (!collider)
            Destroy(g.GetComponent<Collider>());

        return g;
    }

    private Vector3 Ground(float x, float z)
    {
        return new Vector3(x, groundY, z);
    }

    // Liegt der Punkt in (oder nahe) der Grundflaeche eines Gebaeudes/Bahnsteigs?
    private bool Blocked(Vector3 p, float margin, VillagePart except)
    {
        foreach (VillagePart part in plan.parts)
        {
            if (part == except || part.type == VillageSystem.PartStreet || part.type == VillageSystem.PartSign ||
                part.type == VillageSystem.PartBoard || part.type == VillageSystem.PartRailBed)
                continue;

            Vector3 local = Quaternion.Euler(0f, -part.yaw, 0f) * (p - part.pos);

            if (Mathf.Abs(local.x) < part.size.x * 0.5f + margin && Mathf.Abs(local.z) < part.size.y * 0.5f + margin)
                return true;
        }

        return false;
    }

    // Liegt der Punkt auf einer Strasse?
    private bool OnStreet(Vector3 p, float margin)
    {
        foreach (VillagePart part in plan.parts)
        {
            if (part.type != VillageSystem.PartStreet)
                continue;

            Vector3 local = Quaternion.Euler(0f, -part.yaw, 0f) * (p - part.pos);

            if (Mathf.Abs(local.x) < part.size.x * 0.5f + margin && Mathf.Abs(local.z) < part.size.y * 0.5f + margin)
                return true;
        }

        return false;
    }

    private float PartYaw(VillagePart part)
    {
        return part.yaw + yawOffset;
    }

    // ---------- Laternen ----------

    private void BuildLamps(float streetWidth)
    {
        Quaternion rot = Quaternion.Euler(0f, plan.yaw, 0f);
        Vector3 along = rot * Vector3.right;
        Vector3 side = rot * Vector3.forward;

        float half = plan.streetLength * 0.5f;
        float offset = streetWidth * 0.5f + 0.4f;
        int i = 0;

        for (float t = -half + 6f; t <= half - 4f; t += 13f)
        {
            float s = (i++ % 2 == 0) ? 1f : -1f;
            Vector3 p = plan.center + along * t + side * offset * s;
            p.y = groundY;

            if (Blocked(p, 0.6f, null))
                continue;

            BuildLamp(p, plan.yaw);
        }
    }

    private void BuildLamp(Vector3 pos, float yaw)
    {
        Color iron = new Color(0.18f, 0.18f, 0.20f);

        Piece("LampPole", PrimitiveType.Cylinder, pos + Vector3.up * 1.4f, new Vector3(0.12f, 1.4f, 0.12f), yaw, iron, true);

        // Lampenkopf: leuchtet nachts (eigenes Material, damit nur die Lampen glimmen)
        GameObject head = Piece("LampHead", PrimitiveType.Cube, pos + Vector3.up * 2.9f, new Vector3(0.38f, 0.3f, 0.38f), yaw,
                                new Color(0.95f, 0.88f, 0.6f), false);

        Material m = new Material(head.GetComponent<Renderer>().sharedMaterial);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", Color.black);
        head.GetComponent<Renderer>().sharedMaterial = m;
        lampMaterials.Add(m);

        // Echtes Licht unter dem Lampenkopf (Punktlicht, ohne Schatten; geht erst an, wenn man in der Naehe ist).
        if (lightsOn)
        {
            GameObject lg = new GameObject("LampLight");
            lg.transform.SetParent(transform, false);
            lg.transform.position = pos + Vector3.up * 2.75f;

            Light l = lg.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = lightColor;
            l.range = lightRange;
            l.intensity = 0f;
            l.shadows = LightShadows.None;
            l.enabled = false;
            lampLightList.Add(l);
        }

        Piece("LampCap", PrimitiveType.Cube, pos + Vector3.up * 3.1f, new Vector3(0.5f, 0.08f, 0.5f), yaw, iron, false);
    }

    private void Update()
    {
        if (lampMaterials.Count == 0)
            return;

        // Dammerung: Zielhelligkeit aus dem Sonnenstand (0.12 = noch hell, 0.04 = voll dunkel), Aenderung weich.
        lampTarget = Mathf.Clamp01((0.12f - SkyController.SunHeight) / 0.08f);
        lampLevel = Mathf.MoveTowards(lampLevel, lampTarget, Time.deltaTime * 0.5f);

        if (!Mathf.Approximately(lampLevel, lastAppliedLevel))
        {
            lastAppliedLevel = lampLevel;

            Color glow = new Color(1.6f, 1.3f, 0.7f) * lampLevel;

            foreach (Material m in lampMaterials)
            {
                if (m != null)
                    m.SetColor("_EmissionColor", glow);
            }

            foreach (Light l in lampLightList)
            {
                if (l != null)
                    l.intensity = lightIntensity * lampLevel;
            }
        }

        // Nur nahe Laternen wirklich leuchten lassen (Lichter kosten Leistung).
        if (Time.time < nextLampCheck)
            return;

        nextLampCheck = Time.time + 0.5f;

        Camera cam = Camera.main;
        float maxSq = lightDistance * lightDistance;

        foreach (Light l in lampLightList)
        {
            if (l == null)
                continue;

            bool near = cam != null && (l.transform.position - cam.transform.position).sqrMagnitude < maxSq;
            l.enabled = lampLevel > 0.01f && near;
        }
    }

    // ---------- Zaeune ----------

    // Zaun um drei Seiten des Hauses (vorn offen). Stuecke, die in Nachbargebaeuden oder auf Strassen laegen, entfallen.
    private void BuildFence(VillagePart house)
    {
        float yaw = PartYaw(house);
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
        Vector3 right = rot * Vector3.right;
        Vector3 forward = rot * Vector3.forward;

        float hx = house.size.x * 0.5f + 2.2f;
        float hz = house.size.y * 0.5f + 2.2f;

        Color wood = new Color(0.50f, 0.38f, 0.25f);

        // hinten
        FenceRun(house, house.pos - forward * hz, right, hx * 2f, yaw, wood);

        // links und rechts (vom Heck bis kurz vor die Hausvorderkante)
        float sideLength = hz + house.size.y * 0.5f - 0.5f;
        Vector3 sideMid = house.pos - forward * (hz - sideLength * 0.5f);

        FenceRun(house, sideMid - right * hx, forward, sideLength, yaw + 90f, wood);
        FenceRun(house, sideMid + right * hx, forward, sideLength, yaw + 90f, wood);
    }

    // Eine Zaunreihe aus Stuecken von hoechstens 2,5 m, mittig bei "mid", Richtung "dir", Gesamtlaenge "length".
    private void FenceRun(VillagePart owner, Vector3 mid, Vector3 dir, float length, float yaw, Color color)
    {
        int count = Mathf.Max(1, Mathf.CeilToInt(length / 2.5f));
        float seg = length / count;

        for (int i = 0; i < count; i++)
        {
            Vector3 p = mid + dir * (-length * 0.5f + seg * (i + 0.5f));
            p.y = groundY;

            if (Blocked(p, 0.3f, owner) || OnStreet(p, 0.5f))
                continue;

            // Latten (Wand) und zwei Pfosten
            Piece("Fence", PrimitiveType.Cube, p + Vector3.up * 0.45f, new Vector3(seg * 0.96f, 0.7f, 0.05f), yaw, color, true);
            Piece("Post", PrimitiveType.Cube, p + dir * (seg * 0.5f) + Vector3.up * 0.5f, new Vector3(0.1f, 1.0f, 0.1f), yaw,
                  color * 0.8f, false);
        }
    }

    // ---------- Holzstapel, Heu, Kisten ----------

    private void BuildWoodpile(VillagePart house)
    {
        float yaw = PartYaw(house);
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);

        float sideSign = rnd.NextDouble() < 0.5 ? 1f : -1f;
        Vector3 p = house.pos + rot * new Vector3(sideSign * (house.size.x * 0.5f + 1.0f), 0f, -house.size.y * 0.25f);
        p.y = groundY;

        if (Blocked(p, 0.9f, house) || OnStreet(p, 0.5f))
            return;

        Piece("Woodpile", PrimitiveType.Cube, p + Vector3.up * 0.4f, new Vector3(0.7f, 0.8f, 1.8f), yaw, new Color(0.45f, 0.30f, 0.18f), true);

        // Stirnseiten der Scheite (helle Ringe) als zwei Zylinder
        Piece("Logs", PrimitiveType.Cylinder, p + Vector3.up * 0.9f + rot * Vector3.right * 0.05f, new Vector3(0.3f, 0.45f, 0.3f),
              yaw + 90f, new Color(0.55f, 0.38f, 0.22f), false).transform.rotation = Quaternion.Euler(90f, yaw, 0f);
    }

    private void BuildHay(VillagePart barn, float density)
    {
        float yaw = PartYaw(barn);
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
        int count = 1 + (int)(rnd.NextDouble() * 3 * density);

        for (int i = 0; i < count; i++)
        {
            float sx = ((float)rnd.NextDouble() - 0.5f) * barn.size.x * 0.8f;
            Vector3 p = barn.pos + rot * new Vector3(sx, 0f, barn.size.y * 0.5f + 1.6f + (float)rnd.NextDouble() * 1.2f);
            p.y = groundY;

            if (Blocked(p, 0.8f, barn) || OnStreet(p, 0.7f))
                continue;

            GameObject bale = Piece("HayBale", PrimitiveType.Cylinder, p + Vector3.up * 0.55f, new Vector3(1.1f, 0.6f, 1.1f), yaw,
                                    new Color(0.82f, 0.70f, 0.30f), true);
            bale.transform.rotation = Quaternion.Euler(0f, yaw, 90f);
        }
    }

    private void BuildCrates(VillagePart shop, float density)
    {
        float yaw = PartYaw(shop);
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
        int count = 1 + (int)(rnd.NextDouble() * 3 * density);

        for (int i = 0; i < count; i++)
        {
            float sx = ((float)rnd.NextDouble() - 0.5f) * shop.size.x * 0.8f;
            Vector3 p = shop.pos + rot * new Vector3(sx, 0f, shop.size.y * 0.5f + 1.0f + (float)rnd.NextDouble() * 0.6f);
            p.y = groundY;

            if (Blocked(p, 0.7f, shop) || OnStreet(p, 0.7f))
                continue;

            if (rnd.NextDouble() < 0.7)
            {
                float size = 0.6f + (float)rnd.NextDouble() * 0.3f;
                Piece("Crate", PrimitiveType.Cube, p + Vector3.up * size * 0.5f, new Vector3(size, size, size), yaw + (float)rnd.NextDouble() * 40f,
                      new Color(0.55f, 0.42f, 0.25f), true);

                if (rnd.NextDouble() < 0.4)
                    Piece("Crate", PrimitiveType.Cube, p + Vector3.up * (size * 1.5f), new Vector3(size * 0.8f, size * 0.8f, size * 0.8f), yaw + 20f,
                          new Color(0.50f, 0.38f, 0.22f), true);
            }
            else
            {
                Piece("Barrel", PrimitiveType.Cylinder, p + Vector3.up * 0.45f, new Vector3(0.6f, 0.45f, 0.6f), yaw,
                      new Color(0.40f, 0.28f, 0.18f), true);
            }
        }
    }

    // ---------- Baenke ----------

    private void BuildBenches()
    {
        Quaternion rot = Quaternion.Euler(0f, plan.yaw, 0f);
        Vector3 side = rot * Vector3.forward;

        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 p = plan.center + side * (5.2f * s);
            p.y = groundY;

            if (Blocked(p, 0.5f, null))
                continue;

            // Bank schaut zur Mitte: die Sitzflaeche ist ein Quader, dahinter die Lehne
            float yaw = plan.yaw + (s > 0 ? 180f : 0f);
            Quaternion br = Quaternion.Euler(0f, yaw, 0f);

            Color wood = new Color(0.45f, 0.32f, 0.20f);

            Piece("BenchSeat", PrimitiveType.Cube, p + Vector3.up * 0.45f, new Vector3(1.8f, 0.08f, 0.5f), yaw, wood, true);
            Piece("BenchBack", PrimitiveType.Cube, p + br * new Vector3(0f, 0.8f, -0.22f), new Vector3(1.8f, 0.4f, 0.06f), yaw, wood, false);
            Piece("BenchLegL", PrimitiveType.Cube, p + br * new Vector3(-0.75f, 0.22f, 0f), new Vector3(0.08f, 0.44f, 0.45f), yaw, wood * 0.8f, false);
            Piece("BenchLegR", PrimitiveType.Cube, p + br * new Vector3(0.75f, 0.22f, 0f), new Vector3(0.08f, 0.44f, 0.45f), yaw, wood * 0.8f, false);
        }
    }

    // ---------- Marktstaende ----------

    // Zwei bis vier Staende in den Ecken des Dorfplatzes (neben der Strasse), mit buntem Dach und Ware auf dem Tisch.
    private void BuildMarketStalls(float density)
    {
        Quaternion rot = Quaternion.Euler(0f, plan.yaw, 0f);
        Vector3 along = rot * Vector3.right;
        Vector3 side = rot * Vector3.forward;

        Color[] awnings =
        {
            new Color(0.80f, 0.25f, 0.22f), new Color(0.22f, 0.45f, 0.75f), new Color(0.88f, 0.70f, 0.22f), new Color(0.30f, 0.60f, 0.30f)
        };
        Color[] goods =
        {
            new Color(0.80f, 0.20f, 0.15f), new Color(0.90f, 0.75f, 0.20f), new Color(0.35f, 0.65f, 0.25f), new Color(0.85f, 0.55f, 0.20f)
        };

        int index = 0;

        for (int sa = -1; sa <= 1; sa += 2)
        {
            for (int ss = -1; ss <= 1; ss += 2)
            {
                if (rnd.NextDouble() > 0.45 + 0.55 * density)
                    continue;

                Vector3 p = plan.center + along * (4.8f * sa) + side * (3.8f * ss);
                p.y = groundY;

                if (Blocked(p, 0.8f, null) || OnStreet(p, 0.3f))
                    continue;

                // Der Stand schaut zur Strassenachse
                float yaw = plan.yaw + (ss > 0 ? 180f : 0f);
                Quaternion sr = Quaternion.Euler(0f, yaw, 0f);
                Color awning = awnings[index % awnings.Length];
                Color good = goods[index % goods.Length];
                index++;

                Piece("StallTable", PrimitiveType.Cube, p + Vector3.up * 0.45f, new Vector3(1.9f, 0.9f, 0.8f), yaw, new Color(0.50f, 0.37f, 0.24f), true);
                Piece("StallPostL", PrimitiveType.Cube, p + sr * new Vector3(-0.9f, 1.1f, -0.35f), new Vector3(0.08f, 2.2f, 0.08f), yaw, new Color(0.40f, 0.30f, 0.20f), false);
                Piece("StallPostR", PrimitiveType.Cube, p + sr * new Vector3(0.9f, 1.1f, -0.35f), new Vector3(0.08f, 2.2f, 0.08f), yaw, new Color(0.40f, 0.30f, 0.20f), false);

                GameObject roof = Piece("StallAwning", PrimitiveType.Cube, p + sr * new Vector3(0f, 2.25f, 0.05f), new Vector3(2.3f, 0.08f, 1.5f), yaw, awning, false);
                roof.transform.rotation = Quaternion.Euler(12f, yaw, 0f);

                // Ware: ein paar bunte Kisten/Haufen auf dem Tisch
                for (int k = -1; k <= 1; k++)
                    Piece("Goods", PrimitiveType.Cube, p + sr * new Vector3(k * 0.55f, 1.0f, 0.05f), new Vector3(0.4f, 0.2f, 0.4f), yaw, good, false);
            }
        }
    }

    private void OnDestroy()
    {
        foreach (Material m in materials.Values)
        {
            if (m != null)
                Destroy(m);
        }

        foreach (Material m in lampMaterials)
        {
            if (m != null)
                Destroy(m);
        }
    }
}