using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  HouseBuilder: Baut aus einem HouseBlueprint ein Haus (Boden, Waende, Tueren, Fenster, Zierteile, Objekte, Dach).
//  Wird vom Haus-Editor (Vorschau und "Als Prefab speichern") und von HouseInstance benutzt.
//
//  Gibt es im Kit keinen Baustein einer Art, entsteht ein einfacher Platzhalter aus Wuerfeln.
//  Das Dach wird immer berechnet: Flach-, Sattel-, Walm-, Pult- oder Mansarddach. Hat das Haus keine rechteckige
//  Grundflaeche (L, T ...), wird die oberste Etage in Rechtecke zerlegt, jedes Rechteck bekommt sein Dach.
//  Alle Texturkoordinaten sind in Metern (eine Kachel pro Meter), du stellst die Kachelung am Material ein.
// =====================================================================
public static class HouseBuilder
{
    // Ein Dachrechteck (lokale Koordinaten, mit Ueberstand).
    private struct RoofRect
    {
        public float x0, x1, z0, z1;
    }

    // Baut ein neues Haus als eigenes Objekt.
    public static GameObject Build(HouseBlueprint bp, Transform parent, string name)
    {
        GameObject root = new GameObject(name);

        if (parent != null)
            root.transform.SetParent(parent, false);

        Fill(bp, root.transform);
        return root;
    }

    // Baut das Haus unter ein bestehendes Objekt.
    public static void Fill(HouseBlueprint bp, Transform root)
    {
        if (bp == null)
            return;

        activeBp = bp;

        float cell = bp.CellSize;
        float fh = bp.FloorHeight;
        HouseKit kit = bp.kit;

        List<RoofRect> rects = RoofRects(bp);
        int top = TopFloor(bp);

        // ---- Boeden ----
        foreach (HouseCell c in bp.cells)
        {
            if (!bp.InRange(c))
                continue;

            // Ueber dem Ende einer Treppe bleibt die Decke offen.
            if (bp.IsStairOpening(c.floor, c.x, c.z))
                continue;

            Vector3 pos = bp.GridToLocal(c.x + 0.5f, c.z + 0.5f) + Vector3.up * (c.floor * fh);
            HouseMaterialSet set = bp.GetSet(c.style);
            HouseModule m = kit != null ? kit.Get(HouseModuleKind.Floor, 0) : null;

            if (m != null)
                Spawn(m, root, "Boden", pos, Quaternion.identity, set);
            else
                Box(root, "Boden", pos + Vector3.down * 0.1f, new Vector3(cell, 0.2f, cell), HouseSurface.Floor, set, true);
        }

        // ---- Waende, Tueren, Fenster, Sockel ----
        foreach (HouseEdge e in bp.edges)
        {
            if (!bp.InRange(e))
                continue;

            Vector3 pos = EdgePos(bp, e);
            Quaternion rot = Quaternion.Euler(0f, bp.EdgeYaw(e), 0f);
            HouseMaterialSet set = bp.GetSet(e.style);
            HouseModule m = kit != null ? kit.Get(e.kind, e.variant) : null;

            if (m != null)
            {
                Spawn(m, root, e.kind.ToString(), pos, rot, set);
            }
            else
            {
                GameObject piece = new GameObject(e.kind.ToString());
                piece.transform.SetParent(root, false);
                piece.transform.localPosition = pos;
                piece.transform.localRotation = rot;
                PlaceholderEdge(piece.transform, e.kind, cell, fh, bp.WallThickness, set);
            }

            // Sockel unten an Aussenwaenden des Erdgeschosses (nicht an Tueren)
            if (bp.plinth && e.floor == 0 && e.kind != HouseModuleKind.Door && bp.IsExterior(e))
            {
                HouseModule pm = kit != null ? kit.Get(HouseModuleKind.Plinth, 0) : null;

                if (pm != null)
                {
                    Spawn(pm, root, "Sockel", pos, rot, set);
                }
                else
                {
                    GameObject p = new GameObject("Sockel");
                    p.transform.SetParent(root, false);
                    p.transform.localPosition = pos;
                    p.transform.localRotation = rot;
                    float h = bp.plinthHeight;
                    Box(p.transform, "Sockel", new Vector3(0f, h * 0.5f, 0.04f), new Vector3(cell, h, bp.WallThickness + 0.08f), HouseSurface.Stone, set, true);
                }
            }
        }

        // ---- Eckpfosten ----
        if (bp.cornerPosts)
            BuildCorners(bp, root);

        // ---- Objekte ----
        float peak = RoofPeakY(bp, rects, top);

        foreach (HouseProp p in bp.props)
        {
            if (bp.InRange(p))
                BuildProp(bp, root, p, rects, top, peak);
        }

        BuildRoof(bp, root, rects, top);

        if (bp.interiorLights)
            AddLights(bp, root);
    }

    // Deckenlampen: je Etage etwa eine pro 3 x 3 Zellen (an der Zelle, die dem Schwerpunkt des Blocks am naechsten liegt).
    private static void AddLights(HouseBlueprint bp, Transform root)
    {
        Dictionary<int, List<HouseCell>> blocks = new Dictionary<int, List<HouseCell>>();

        foreach (HouseCell c in bp.cells)
        {
            if (!bp.InRange(c) || bp.IsStairOpening(c.floor, c.x, c.z))
                continue;

            int key = (c.floor * 100 + c.x / 3) * 100 + c.z / 3;
            List<HouseCell> list;

            if (!blocks.TryGetValue(key, out list))
            {
                list = new List<HouseCell>();
                blocks[key] = list;
            }

            list.Add(c);
        }

        List<Vector3> pos = new List<Vector3>();

        foreach (KeyValuePair<int, List<HouseCell>> kv in blocks)
        {
            float cx = 0f, cz = 0f;

            foreach (HouseCell c in kv.Value)
            {
                cx += c.x + 0.5f;
                cz += c.z + 0.5f;
            }

            cx /= kv.Value.Count;
            cz /= kv.Value.Count;

            HouseCell best = kv.Value[0];
            float bestD = float.MaxValue;

            foreach (HouseCell c in kv.Value)
            {
                float d = (c.x + 0.5f - cx) * (c.x + 0.5f - cx) + (c.z + 0.5f - cz) * (c.z + 0.5f - cz);

                if (d < bestD)
                {
                    bestD = d;
                    best = c;
                }
            }

            Vector3 p = bp.GridToLocal(best.x + 0.5f, best.z + 0.5f);
            p.y = best.floor * bp.FloorHeight + bp.FloorHeight - 0.4f;
            pos.Add(p);
        }

        if (pos.Count == 0)
            return;

        HouseLights hl = root.GetComponent<HouseLights>();

        if (hl == null)
            hl = root.gameObject.AddComponent<HouseLights>();

        hl.lampPositions = pos.ToArray();
        hl.lightRange = Mathf.Max(5f, bp.CellSize * 3.5f);
    }

    private static Vector3 EdgePos(HouseBlueprint bp, HouseEdge e)
    {
        Vector3 pos = e.axis == 0 ? bp.GridToLocal(e.x + 0.5f, e.z) : bp.GridToLocal(e.x, e.z + 0.5f);
        return pos + Vector3.up * (e.floor * bp.FloorHeight);
    }

    private static int TopFloor(HouseBlueprint bp)
    {
        int top = -1;

        foreach (HouseCell c in bp.cells)
        {
            if (bp.InRange(c))
                top = Mathf.Max(top, c.floor);
        }

        return top;
    }

    // ---------- Bausteine ----------

    // Das Haus, das gerade gebaut wird (fuer Kit-Einstellungen beim Anpassen eigener Modelle).
    private static HouseBlueprint activeBp;

    private static GameObject Spawn(HouseModule module, Transform parent, string name, Vector3 pos, Quaternion rot, HouseMaterialSet set)
    {
        GameObject go = Object.Instantiate(module.gameObject);
        go.name = name;

        HouseModule m = go.GetComponent<HouseModule>();

        if (m != null)
            m.Apply(set);

        HouseKit kit = activeBp != null ? activeBp.kit : null;
        ModuleFit fit = module.fit == ModuleFit.Inherit ? (kit != null ? kit.defaultFit : ModuleFit.None) : module.fit;
        bool center = module.autoCenter == ModuleOption.Inherit ? (kit != null && kit.defaultAutoCenter) : module.autoCenter == ModuleOption.On;
        bool extra = module.extraScale != Vector3.one || module.extraOffset != Vector3.zero;

        if (fit == ModuleFit.None && !center && !extra)
        {
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            return go;
        }

        // Anpassen: das Modell wandert in einen Halter, der an der richtigen Stelle steht. Skalierung und Mitte werden am Modell gemacht.
        float cell = activeBp != null ? activeBp.CellSize : 2f;
        float fh = activeBp != null ? activeBp.FloorHeight : 3f;
        float ph = activeBp != null ? activeBp.plinthHeight : 0.45f;

        go.transform.SetParent(null, false);
        go.transform.position = Vector3.zero;
        go.transform.rotation = Quaternion.identity;

        Bounds b;
        Vector3 offset = Vector3.zero;

        if (HouseModule.MeasureBounds(go, out b))
        {
            Vector3 f = HouseModule.FitFactors(module.kind, fit, b.size, cell, fh, ph);
            Vector3 s = go.transform.localScale;
            go.transform.localScale = new Vector3(s.x * f.x * module.extraScale.x, s.y * f.y * module.extraScale.y, s.z * f.z * module.extraScale.z);

            if (HouseModule.MeasureBounds(go, out b) && center)
            {
                offset.x = -b.center.x;
                offset.z = -b.center.z;

                // Hoehe: Unterkante auf den Boden (Boden-Bausteine: Oberkante auf 0)
                offset.y = module.kind == HouseModuleKind.Floor ? -b.max.y : -b.min.y;

                // Balkon/Vordach ragen nach aussen (+Z): Rueckseite an die Wand
                if (module.kind == HouseModuleKind.Balcony || module.kind == HouseModuleKind.Canopy)
                    offset.z = -b.min.z;

                // Treppe: Start in der Mitte der ersten Zelle
                if (module.kind == HouseModuleKind.Stairs)
                    offset.z = -cell * 0.5f - b.min.z;
            }
        }
        else
        {
            go.transform.localScale = Vector3.Scale(go.transform.localScale, module.extraScale);
        }

        GameObject holder = Holder(parent, name, pos, rot);
        go.transform.SetParent(holder.transform, false);
        go.transform.localRotation = Quaternion.identity;
        go.transform.localPosition = offset + module.extraOffset;
        return holder;
    }

    private static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, HouseSurface surface, HouseMaterialSet set, bool collider)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = center;
        g.transform.localScale = size;

        if (!collider)
        {
            Collider c = g.GetComponent<Collider>();

            if (c != null)
                Object.DestroyImmediate(c);
        }

        Material mat = set != null ? set.Get(surface) : null;

        if (mat != null)
            g.GetComponent<Renderer>().sharedMaterial = mat;

        return g;
    }

    private static GameObject Holder(Transform parent, string name, Vector3 pos, Quaternion rot)
    {
        GameObject g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localRotation = rot;
        return g;
    }

    // Platzhalter einer Wand / Tuer / eines Fensters (lokal: X entlang der Kante, Y nach oben, Z = Dicke).
    private static void PlaceholderEdge(Transform p, HouseModuleKind kind, float cell, float fh, float th, HouseMaterialSet set)
    {
        switch (kind)
        {
            case HouseModuleKind.Window:
            {
                float ow = Mathf.Min(1.2f, cell * 0.6f);
                float y0 = 0.9f;
                float y1 = Mathf.Min(2.1f, fh - 0.3f);
                float side = (cell - ow) * 0.5f;

                Box(p, "Bruestung", new Vector3(0f, y0 * 0.5f, 0f), new Vector3(cell, y0, th), HouseSurface.Wall, set, true);
                Box(p, "Sturz", new Vector3(0f, (y1 + fh) * 0.5f, 0f), new Vector3(cell, fh - y1, th), HouseSurface.Wall, set, true);
                Box(p, "PfeilerL", new Vector3(-(ow + side) * 0.5f, (y0 + y1) * 0.5f, 0f), new Vector3(side, y1 - y0, th), HouseSurface.Wall, set, true);
                Box(p, "PfeilerR", new Vector3((ow + side) * 0.5f, (y0 + y1) * 0.5f, 0f), new Vector3(side, y1 - y0, th), HouseSurface.Wall, set, true);
                Box(p, "Glas", new Vector3(0f, (y0 + y1) * 0.5f, 0f), new Vector3(ow, y1 - y0, 0.04f), HouseSurface.Glass, set, false);
                break;
            }

            case HouseModuleKind.Door:
            {
                float ow = Mathf.Min(1.1f, cell * 0.6f);
                float y1 = Mathf.Min(2.2f, fh - 0.3f);
                float side = (cell - ow) * 0.5f;

                Box(p, "Sturz", new Vector3(0f, (y1 + fh) * 0.5f, 0f), new Vector3(cell, fh - y1, th), HouseSurface.Wall, set, true);
                Box(p, "PfeilerL", new Vector3(-(ow + side) * 0.5f, y1 * 0.5f, 0f), new Vector3(side, y1, th), HouseSurface.Wall, set, true);
                Box(p, "PfeilerR", new Vector3((ow + side) * 0.5f, y1 * 0.5f, 0f), new Vector3(side, y1, th), HouseSurface.Wall, set, true);
                Box(p, "Tuer", new Vector3(0f, y1 * 0.5f, 0f), new Vector3(ow, y1, 0.06f), HouseSurface.Door, set, false);
                break;
            }

            default:
                Box(p, "Wand", new Vector3(0f, fh * 0.5f, 0f), new Vector3(cell, fh, th), HouseSurface.Wall, set, true);
                break;
        }
    }

    // ---------- Eckpfosten ----------

    private static void BuildCorners(HouseBlueprint bp, Transform root)
    {
        // Pro Rasterpunkt und Etage: Bit 1 = waagerechte Wand beruehrt, Bit 2 = senkrechte Wand beruehrt.
        Dictionary<int, int> bits = new Dictionary<int, int>();

        foreach (HouseEdge e in bp.edges)
        {
            if (!bp.InRange(e))
                continue;

            int bit = e.axis == 0 ? 1 : 2;
            int x1 = e.axis == 0 ? e.x + 1 : e.x;
            int z1 = e.axis == 0 ? e.z : e.z + 1;

            Mark(bits, e.floor, e.x, e.z, bit);
            Mark(bits, e.floor, x1, z1, bit);
        }

        float fh = bp.FloorHeight;
        HouseMaterialSet set = bp.GetSet(0);
        HouseModule m = bp.kit != null ? bp.kit.Get(HouseModuleKind.Corner, 0) : null;
        float size = Mathf.Max(0.3f, bp.WallThickness + 0.1f);

        foreach (KeyValuePair<int, int> kv in bits)
        {
            if (kv.Value != 3)
                continue;

            int key = kv.Key;
            int z = key % 100;
            int x = (key / 100) % 100;
            int f = key / 10000;
            Vector3 pos = bp.GridToLocal(x, z) + Vector3.up * (f * fh);

            if (m != null)
                Spawn(m, root, "Eckpfosten", pos, Quaternion.identity, set);
            else
                Box(root, "Eckpfosten", pos + Vector3.up * (fh * 0.5f), new Vector3(size, fh, size), HouseSurface.Trim, set, true);
        }
    }

    private static void Mark(Dictionary<int, int> bits, int f, int x, int z, int bit)
    {
        int key = (f * 100 + x) * 100 + z;
        int v;
        bits.TryGetValue(key, out v);
        bits[key] = v | bit;
    }

    // ---------- Objekte ----------

    private static void BuildProp(HouseBlueprint bp, Transform root, HouseProp p, List<RoofRect> rects, int top, float peak)
    {
        float cell = bp.CellSize;
        float fh = bp.FloorHeight;
        HouseMaterialSet set = bp.GetSet(p.style);
        HouseModule m = bp.kit != null ? bp.kit.Get(p.kind, p.variant) : null;
        Quaternion rot = Quaternion.Euler(0f, p.dir * 90f, 0f);
        Vector3 center = bp.GridToLocal(p.x + 0.5f, p.z + 0.5f);
        float floorY = p.floor * fh;
        int dx, dz;
        HouseBlueprint.DirStep(p.dir, out dx, out dz);
        Vector3 dirVec = new Vector3(dx, 0f, dz);

        switch (p.kind)
        {
            case HouseModuleKind.Stairs:
            {
                Vector3 pos = center + Vector3.up * floorY;

                if (m != null)
                {
                    Spawn(m, root, "Treppe", pos, rot, set);
                    break;
                }

                // Platzhalter: massive Stufen ueber zwei Zellen (Laufrichtung = lokal +Z).
                GameObject g = Holder(root, "Treppe", pos, rot);
                int n = Mathf.Max(3, Mathf.RoundToInt(fh / 0.2f));
                float rise = fh / n;
                float run = cell * 2f;
                float tread = run / n;
                float width = Mathf.Min(1.2f, cell * 0.7f);

                for (int i = 1; i <= n; i++)
                {
                    float h = rise * i;
                    Box(g.transform, "Stufe" + i, new Vector3(0f, h * 0.5f, -cell * 0.5f + tread * (i - 0.5f)), new Vector3(width, h, tread), HouseSurface.Wood, set, true);
                }

                break;
            }

            case HouseModuleKind.Chimney:
            {
                float baseY = floorY;
                float topY = Mathf.Max(peak, (top + 1) * fh) + 0.8f;

                if (m != null)
                {
                    GameObject mod = Spawn(m, root, "Schornstein", center + Vector3.up * ((top + 1) * fh), rot, set);

                    // Rauchanker oberhalb des Daches
                    GameObject anchor = Holder(root, "RauchAnker", new Vector3(center.x, topY + 0.15f, center.z), Quaternion.identity);
                    anchor.AddComponent<ChimneySmoke>();
                    break;
                }

                GameObject g = Holder(root, "Schornstein", center, Quaternion.identity);
                Box(g.transform, "Schaft", new Vector3(0f, (baseY + topY) * 0.5f, 0f), new Vector3(0.7f, topY - baseY, 0.7f), HouseSurface.Stone, set, true);
                Box(g.transform, "Kappe", new Vector3(0f, topY + 0.06f, 0f), new Vector3(0.88f, 0.12f, 0.88f), HouseSurface.Stone, set, false);

                // Rauchanker (der Rauch entsteht im Spiel und treibt mit dem Wind)
                GameObject smoke = Holder(g.transform, "RauchAnker", new Vector3(0f, topY + 0.15f, 0f), Quaternion.identity);
                smoke.AddComponent<ChimneySmoke>();
                break;
            }

            case HouseModuleKind.Bed:
            case HouseModuleKind.Table:
            case HouseModuleKind.Chair:
            case HouseModuleKind.Stove:
            case HouseModuleKind.Shelf:
            case HouseModuleKind.Chest:
            {
                BuildFurniture(bp, root, p, m, set, center + Vector3.up * floorY, rot, p.dir * 90f);
                break;
            }

            case HouseModuleKind.Dormer:
            {
                float y = (top + 1) * fh + RoofHeightAt(rects, bp.roofType, bp.roofPitch, center.x, center.z) - 0.25f;
                Vector3 pos = new Vector3(center.x, y, center.z);

                if (m != null)
                {
                    Spawn(m, root, "Gaube", pos, rot, set);
                    break;
                }

                GameObject g = Holder(root, "Gaube", pos, rot);
                Box(g.transform, "Koerper", new Vector3(0f, 0.65f, 0f), new Vector3(1.3f, 1.3f, 1.0f), HouseSurface.Wall, set, true);
                Box(g.transform, "Fenster", new Vector3(0f, 0.75f, 0.51f), new Vector3(0.8f, 0.7f, 0.04f), HouseSurface.Glass, set, false);
                Box(g.transform, "Dach", new Vector3(0f, 1.35f, 0.05f), new Vector3(1.6f, 0.12f, 1.3f), HouseSurface.Roof, set, true);
                break;
            }

            case HouseModuleKind.Balcony:
            {
                Vector3 pos = center + dirVec * (cell * 0.5f) + Vector3.up * floorY;

                if (m != null)
                {
                    Spawn(m, root, "Balkon", pos, rot, set);
                    break;
                }

                GameObject g = Holder(root, "Balkon", pos, rot);
                float depth = 1.2f;
                Box(g.transform, "Platte", new Vector3(0f, -0.08f, depth * 0.5f), new Vector3(cell, 0.16f, depth), HouseSurface.Floor, set, true);
                Box(g.transform, "GelaenderVorn", new Vector3(0f, 0.5f, depth - 0.03f), new Vector3(cell, 1.0f, 0.06f), HouseSurface.Wood, set, true);
                Box(g.transform, "GelaenderL", new Vector3(-(cell * 0.5f - 0.03f), 0.5f, depth * 0.5f), new Vector3(0.06f, 1.0f, depth), HouseSurface.Wood, set, true);
                Box(g.transform, "GelaenderR", new Vector3(cell * 0.5f - 0.03f, 0.5f, depth * 0.5f), new Vector3(0.06f, 1.0f, depth), HouseSurface.Wood, set, true);
                break;
            }

            case HouseModuleKind.Canopy:
            {
                Vector3 pos = center + dirVec * (cell * 0.5f) + Vector3.up * floorY;

                if (m != null)
                {
                    Spawn(m, root, "Vordach", pos, rot, set);
                    break;
                }

                GameObject g = Holder(root, "Vordach", pos, rot);
                float depth = 1.3f;
                float roofY = Mathf.Min(fh - 0.4f, 2.6f);
                Box(g.transform, "Dach", new Vector3(0f, roofY, depth * 0.5f), new Vector3(cell * 1.1f, 0.1f, depth), HouseSurface.Roof, set, true);
                Box(g.transform, "StuetzeL", new Vector3(-(cell * 0.5f - 0.1f), roofY * 0.5f, depth - 0.1f), new Vector3(0.1f, roofY, 0.1f), HouseSurface.Wood, set, true);
                Box(g.transform, "StuetzeR", new Vector3(cell * 0.5f - 0.1f, roofY * 0.5f, depth - 0.1f), new Vector3(0.1f, roofY, 0.1f), HouseSurface.Wood, set, true);
                break;
            }
        }
    }

    // ---------- Moebel ----------

    // Baut ein Moebelstueck (aus dem Kit oder als Platzhalter) und merkt sich den Aufenthaltsplatz im HouseInterior.
    // Alles ist auf die Zelle bezogen: Mitte der Zelle, Vorderseite = lokal +Z (die Richtung des Objekts).
    private static void BuildFurniture(HouseBlueprint bp, Transform root, HouseProp p, HouseModule m, HouseMaterialSet set, Vector3 pos, Quaternion rot, float yaw)
    {
        float cell = bp.CellSize;
        float back = -cell * 0.5f;                 // Wandseite der Zelle (lokal -Z)
        string name = p.kind.ToString();

        if (m != null)
        {
            Spawn(m, root, name, pos, rot, set);
        }
        else
        {
            GameObject g = Holder(root, name, pos, rot);
            Transform t = g.transform;

            switch (p.kind)
            {
                case HouseModuleKind.Bed:
                {
                    // Rahmen, Matratze, Kopfteil (Kopf an der Wand)
                    Box(t, "Rahmen", new Vector3(0f, 0.25f, back + 1.0f), new Vector3(1.0f, 0.3f, 1.9f), HouseSurface.Wood, set, true);
                    Box(t, "Matratze", new Vector3(0f, 0.48f, back + 1.0f), new Vector3(0.92f, 0.16f, 1.8f), HouseSurface.Floor, set, false);
                    Box(t, "Kopfteil", new Vector3(0f, 0.6f, back + 0.06f), new Vector3(1.0f, 0.7f, 0.08f), HouseSurface.Wood, set, true);
                    break;
                }

                case HouseModuleKind.Table:
                {
                    Box(t, "Platte", new Vector3(0f, 0.74f, 0f), new Vector3(1.1f, 0.06f, 0.8f), HouseSurface.Wood, set, true);

                    for (int i = 0; i < 4; i++)
                    {
                        float sx = (i % 2 == 0 ? -1f : 1f) * 0.48f;
                        float sz = (i < 2 ? -1f : 1f) * 0.33f;
                        Box(t, "Bein" + i, new Vector3(sx, 0.36f, sz), new Vector3(0.07f, 0.72f, 0.07f), HouseSurface.Wood, set, false);
                    }

                    break;
                }

                case HouseModuleKind.Chair:
                {
                    Box(t, "Sitz", new Vector3(0f, 0.45f, 0f), new Vector3(0.45f, 0.05f, 0.45f), HouseSurface.Wood, set, true);
                    Box(t, "Lehne", new Vector3(0f, 0.75f, -0.21f), new Vector3(0.45f, 0.6f, 0.05f), HouseSurface.Wood, set, false);

                    for (int i = 0; i < 4; i++)
                    {
                        float sx = (i % 2 == 0 ? -1f : 1f) * 0.19f;
                        float sz = (i < 2 ? -1f : 1f) * 0.19f;
                        Box(t, "Bein" + i, new Vector3(sx, 0.21f, sz), new Vector3(0.05f, 0.42f, 0.05f), HouseSurface.Wood, set, false);
                    }

                    break;
                }

                case HouseModuleKind.Stove:
                {
                    Box(t, "Koerper", new Vector3(0f, 0.5f, back + 0.4f), new Vector3(0.8f, 1.0f, 0.7f), HouseSurface.Stone, set, true);
                    Box(t, "Platte", new Vector3(0f, 1.02f, back + 0.4f), new Vector3(0.86f, 0.05f, 0.76f), HouseSurface.Stone, set, false);
                    Box(t, "Rohr", new Vector3(0f, 1.7f, back + 0.15f), new Vector3(0.14f, 1.4f, 0.14f), HouseSurface.Stone, set, false);
                    break;
                }

                case HouseModuleKind.Shelf:
                {
                    float h = Mathf.Min(1.9f, bp.FloorHeight - 0.8f);
                    Box(t, "Rahmen", new Vector3(0f, h * 0.5f, back + 0.2f), new Vector3(1.2f, h, 0.36f), HouseSurface.Wood, set, true);

                    for (int i = 1; i <= 3; i++)
                        Box(t, "Brett" + i, new Vector3(0f, h * i / 4f, back + 0.2f + 0.02f), new Vector3(1.14f, 0.04f, 0.38f), HouseSurface.Floor, set, false);

                    break;
                }

                default:
                {
                    Box(t, "Truhe", new Vector3(0f, 0.25f, back + 0.4f), new Vector3(0.9f, 0.5f, 0.55f), HouseSurface.Wood, set, true);
                    Box(t, "Deckel", new Vector3(0f, 0.53f, back + 0.4f), new Vector3(0.94f, 0.08f, 0.6f), HouseSurface.Wood, set, false);
                    break;
                }
            }
        }

        // Aufenthaltsplatz fuer Bewohner: Bett = auf dem Bett, Ofen/Regal/Truhe = davor, Tisch/Stuhl = an der Stelle.
        Vector3 spot = pos;
        Vector3 fwd = rot * Vector3.forward;

        switch (p.kind)
        {
            case HouseModuleKind.Bed: spot = pos + fwd * (back + 1.0f) + Vector3.up * 0.5f; break;
            case HouseModuleKind.Stove:
            case HouseModuleKind.Shelf:
            case HouseModuleKind.Chest: spot = pos + fwd * (back + 1.1f); break;
            case HouseModuleKind.Table: spot = pos + fwd * 0.8f; break;
        }

        HouseInterior hi = root.GetComponent<HouseInterior>();

        if (hi == null)
            hi = root.gameObject.AddComponent<HouseInterior>();

        hi.Add(p.kind, spot, yaw);
    }

    // ---------- Dach ----------

    // Zerlegt die oberste Etage in Rechtecke (je eines pro "Block"); jedes bekommt sein eigenes Dach.
    private static List<RoofRect> RoofRects(HouseBlueprint bp)
    {
        List<RoofRect> list = new List<RoofRect>();
        int top = TopFloor(bp);

        if (top < 0 || bp.roofType == HouseRoofType.None)
            return list;

        HashSet<int> free = new HashSet<int>();

        foreach (HouseCell c in bp.cells)
        {
            if (c.floor == top && bp.InRange(c))
                free.Add(c.x * 1000 + c.z);
        }

        float ov = bp.roofOverhang;

        for (int z = 0; z < bp.depth; z++)
        {
            for (int x = 0; x < bp.width; x++)
            {
                if (!free.Contains(x * 1000 + z))
                    continue;

                // So weit nach rechts, dann so weit nach hinten, wie es voll ist.
                int w = 1;

                while (free.Contains((x + w) * 1000 + z))
                    w++;

                int d = 1;

                while (true)
                {
                    bool full = true;

                    for (int i = 0; i < w; i++)
                    {
                        if (!free.Contains((x + i) * 1000 + z + d))
                        {
                            full = false;
                            break;
                        }
                    }

                    if (!full)
                        break;

                    d++;
                }

                for (int j = 0; j < d; j++)
                {
                    for (int i = 0; i < w; i++)
                        free.Remove((x + i) * 1000 + z + j);
                }

                Vector3 lo = bp.GridToLocal(x, z);
                Vector3 hi = bp.GridToLocal(x + w, z + d);
                RoofRect r = new RoofRect();
                r.x0 = lo.x - ov;
                r.x1 = hi.x + ov;
                r.z0 = lo.z - ov;
                r.z1 = hi.z + ov;
                list.Add(r);
            }
        }

        return list;
    }

    // Hoehe des Daches ueber der Traufe an einem Punkt (0, wenn dort kein Dach ist).
    private static float RoofHeightAt(List<RoofRect> rects, HouseRoofType type, float pitchDeg, float x, float z)
    {
        float best = 0f;

        foreach (RoofRect r in rects)
        {
            if (x < r.x0 || x > r.x1 || z < r.z0 || z > r.z1)
                continue;

            best = Mathf.Max(best, RectHeight(r, type, pitchDeg, x, z));
        }

        return best;
    }

    private static float RectHeight(RoofRect r, HouseRoofType type, float pitchDeg, float x, float z)
    {
        float t = Mathf.Tan(pitchDeg * Mathf.Deg2Rad);
        float sx = r.x1 - r.x0, sz = r.z1 - r.z0;
        bool alongX = sx >= sz;
        float len = alongX ? sx : sz;
        float span = alongX ? sz : sx;
        float l = alongX ? x - r.x0 : z - r.z0;
        float s = alongX ? z - r.z0 : x - r.x0;
        float edge = Mathf.Min(s, span - s);

        switch (type)
        {
            case HouseRoofType.Gable:
                return edge * t;

            case HouseRoofType.Hip:
                return Mathf.Min(edge, Mathf.Min(l, len - l)) * t;

            case HouseRoofType.Shed:
                return (span - s) * t;

            case HouseRoofType.Mansard:
            {
                float a = span * 0.18f;
                float h1 = a * 2.7f;
                return edge < a ? edge * 2.7f : h1 + (edge - a) * t;
            }

            default:
                return 0f;
        }
    }

    private static float RectRise(RoofRect r, HouseRoofType type, float pitchDeg)
    {
        float t = Mathf.Tan(pitchDeg * Mathf.Deg2Rad);
        float span = Mathf.Min(r.x1 - r.x0, r.z1 - r.z0);

        switch (type)
        {
            case HouseRoofType.Gable:
            case HouseRoofType.Hip:
                return span * 0.5f * t;

            case HouseRoofType.Shed:
                return span * t;

            case HouseRoofType.Mansard:
            {
                float a = span * 0.18f;
                return a * 2.7f + (span * 0.5f - a) * t;
            }

            default:
                return 0f;
        }
    }

    // Hoechster Punkt des Daches (Meter ueber dem Haus-Ursprung).
    private static float RoofPeakY(HouseBlueprint bp, List<RoofRect> rects, int top)
    {
        float eave = (top + 1) * bp.FloorHeight;
        float rise = 0f;

        foreach (RoofRect r in rects)
            rise = Mathf.Max(rise, RectRise(r, bp.roofType, bp.roofPitch));

        return eave + rise;
    }

    private static void BuildRoof(HouseBlueprint bp, Transform root, List<RoofRect> rects, int top)
    {
        if (rects.Count == 0)
            return;

        float eaveY = (top + 1) * bp.FloorHeight;
        HouseMaterialSet set = bp.GetSet(0);

        if (bp.roofType == HouseRoofType.Flat)
        {
            GameObject flat = Holder(root, "Dach", Vector3.zero, Quaternion.identity);

            foreach (RoofRect r in rects)
            {
                Vector3 center = new Vector3((r.x0 + r.x1) * 0.5f, eaveY + bp.roofThickness * 0.5f, (r.z0 + r.z1) * 0.5f);
                Vector3 size = new Vector3(r.x1 - r.x0, bp.roofThickness, r.z1 - r.z0);
                Box(flat.transform, "Dachplatte", center, size, HouseSurface.Roof, set, true);
            }

            return;
        }

        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> roofTris = new List<int>();
        List<int> wallTris = new List<int>();

        foreach (RoofRect r in rects)
            AddRoof(verts, uvs, roofTris, wallTris, r, bp.roofType, bp.roofPitch, bp.roofThickness, eaveY);

        Mesh mesh = new Mesh();
        mesh.name = "Dach";
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(roofTris, 0);
        mesh.SetTriangles(wallTris, 1);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();

        GameObject go = new GameObject("Dach");
        go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;

        Material roofMat = set != null ? set.Get(HouseSurface.Roof) : null;
        Material wallMat = set != null ? set.Get(HouseSurface.Wall) : null;
        go.AddComponent<MeshRenderer>().sharedMaterials = new Material[] { roofMat, wallMat };
        go.AddComponent<MeshCollider>().sharedMesh = mesh;
    }

    // Fuegt das Dach eines Rechtecks hinzu. Teilmesh 0 = Dachflaechen (oben und unten), Teilmesh 1 = Giebel (Wandmaterial).
    private static void AddRoof(List<Vector3> v, List<Vector2> uv, List<int> roofTris, List<int> wallTris,
        RoofRect r, HouseRoofType type, float pitchDeg, float thick, float eaveY)
    {
        float sx = r.x1 - r.x0, sz = r.z1 - r.z0;
        bool alongX = sx >= sz;
        float len = alongX ? sx : sz;      // Laenge des Firsts / der Laengsrichtung
        float span = alongX ? sz : sx;     // Breite quer dazu
        float t = Mathf.Tan(pitchDeg * Mathf.Deg2Rad);

        System.Func<float, float, float, Vector3> P = (l, s, h) =>
            alongX ? new Vector3(r.x0 + l, eaveY + h, r.z0 + s) : new Vector3(r.x0 + s, eaveY + h, r.z0 + l);

        if (type == HouseRoofType.Hip)
        {
            float half = span * 0.5f;
            float rise = half * t;
            Vector3 A = P(0f, 0f, 0f), B = P(len, 0f, 0f), C = P(len, span, 0f), D = P(0f, span, 0f);
            Vector3 R1 = P(half, half, rise), R2 = P(len - half, half, rise);

            AddSurface(v, uv, roofTris, A, B, R2, R1, thick);
            AddSurface(v, uv, roofTris, D, C, R2, R1, thick);
            AddSurfaceTri(v, uv, roofTris, A, D, R1, thick);
            AddSurfaceTri(v, uv, roofTris, B, C, R2, thick);
            return;
        }

        // Profil quer zum First: (Abstand von der Kante, Hoehe)
        List<Vector2> surf = new List<Vector2>();
        List<Vector2> end = new List<Vector2>();

        if (type == HouseRoofType.Shed)
        {
            float H = span * t;
            surf.Add(new Vector2(0f, H));
            surf.Add(new Vector2(span, 0f));
            end.Add(new Vector2(0f, 0f));
            end.Add(new Vector2(span, 0f));
            end.Add(new Vector2(0f, H));
        }
        else if (type == HouseRoofType.Mansard)
        {
            float a = span * 0.18f;
            float h1 = a * 2.7f;
            float h2 = h1 + (span * 0.5f - a) * t;
            surf.Add(new Vector2(0f, 0f));
            surf.Add(new Vector2(a, h1));
            surf.Add(new Vector2(span * 0.5f, h2));
            surf.Add(new Vector2(span - a, h1));
            surf.Add(new Vector2(span, 0f));
            end.AddRange(surf);
        }
        else
        {
            surf.Add(new Vector2(0f, 0f));
            surf.Add(new Vector2(span * 0.5f, span * 0.5f * t));
            surf.Add(new Vector2(span, 0f));
            end.AddRange(surf);
        }

        for (int i = 0; i < surf.Count - 1; i++)
        {
            Vector3 a = P(0f, surf[i].x, surf[i].y);
            Vector3 b = P(len, surf[i].x, surf[i].y);
            Vector3 c = P(len, surf[i + 1].x, surf[i + 1].y);
            Vector3 d = P(0f, surf[i + 1].x, surf[i + 1].y);
            AddSurface(v, uv, roofTris, a, b, c, d, thick);
        }

        // Giebelflaechen an beiden Enden (Faecher aus Dreiecken)
        Vector3 dirEnd = alongX ? Vector3.right : Vector3.forward;

        for (int side = 0; side < 2; side++)
        {
            float l = side == 0 ? 0f : len;
            Vector3 hint = side == 0 ? -dirEnd : dirEnd;

            for (int i = 1; i < end.Count - 1; i++)
                AddTri(v, uv, wallTris, P(l, end[0].x, end[0].y), P(l, end[i].x, end[i].y), P(l, end[i + 1].x, end[i + 1].y), hint);
        }
    }

    // Dachflaeche (Viereck a-b-c-d) mit Unterseite im Abstand "thick" (beide nach oben/unten ausgerichtet).
    private static void AddSurface(List<Vector3> v, List<Vector2> uv, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float thick)
    {
        Vector3 n = Vector3.Cross(b - a, d - a).normalized;

        if (n.y < 0f)
            n = -n;

        AddQuad(v, uv, tris, a, b, c, d, n);

        Vector3 off = -n * thick;
        AddQuad(v, uv, tris, a + off, b + off, c + off, d + off, -n);
    }

    // Dreieckige Dachflaeche (Walmdach) mit Unterseite.
    private static void AddSurfaceTri(List<Vector3> v, List<Vector2> uv, List<int> tris, Vector3 a, Vector3 b, Vector3 c, float thick)
    {
        Vector3 n = Vector3.Cross(b - a, c - a).normalized;

        if (n.y < 0f)
            n = -n;

        AddPlanarTri(v, uv, tris, a, b, c, n);

        Vector3 off = -n * thick;
        AddPlanarTri(v, uv, tris, a + off, b + off, c + off, -n);
    }

    // Dreieck mit Texturkoordinaten in der eigenen Ebene (Meter).
    private static void AddPlanarTri(List<Vector3> v, List<Vector2> uv, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 hint)
    {
        bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), hint) < 0f;
        Vector3[] p = flip ? new Vector3[] { a, c, b } : new Vector3[] { a, b, c };

        Vector3 e1 = (b - a).normalized;
        Vector3 e2 = Vector3.Cross(hint.normalized, e1);
        int start = v.Count;

        foreach (Vector3 q in p)
        {
            v.Add(q);
            uv.Add(new Vector2(Vector3.Dot(q - a, e1), Vector3.Dot(q - a, e2)));
        }

        tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
    }

    // Viereck a-b-c-d. "hint" = gewuenschte Blickrichtung der Vorderseite (die Reihenfolge wird passend gedreht).
    // Texturkoordinaten in Metern.
    private static void AddQuad(List<Vector3> v, List<Vector2> uv, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 hint)
    {
        float w = (b - a).magnitude;
        float h = (c - b).magnitude;

        Vector3[] p = { a, b, c, d };
        Vector2[] t = { new Vector2(0f, 0f), new Vector2(w, 0f), new Vector2(w, h), new Vector2(0f, h) };

        bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), hint) < 0f;
        int[] order = flip ? new int[] { 0, 3, 2, 1 } : new int[] { 0, 1, 2, 3 };
        int start = v.Count;

        for (int i = 0; i < 4; i++)
        {
            v.Add(p[order[i]]);
            uv.Add(t[order[i]]);
        }

        tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
        tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
    }

    // Senkrechtes Dreieck (Giebel).
    private static void AddTri(List<Vector3> v, List<Vector2> uv, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 hint)
    {
        bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), hint) < 0f;
        Vector3[] p = flip ? new Vector3[] { a, c, b } : new Vector3[] { a, b, c };
        int start = v.Count;

        foreach (Vector3 q in p)
        {
            v.Add(q);

            // Waagerechte Lage entlang des Dreiecks und Hoehe in Metern
            float u = Mathf.Abs(hint.x) > 0.5f ? q.z : q.x;
            uv.Add(new Vector2(u, q.y));
        }

        tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
    }
}