using System;
using System.Collections.Generic;
using UnityEngine;

public enum HouseRoofType
{
    None,     // kein Dach (z. B. Ruine, oder du setzt ein eigenes)
    Flat,     // Flachdach
    Gable,    // Satteldach
    Hip,      // Walmdach (Pyramide / Dach mit abgeschraegten Enden)
    Shed,     // Pultdach (eine geneigte Flaeche, hohe Seite hinten)
    Mansard   // Mansarddach (unten steil, oben flach)
}

// Ein Objekt auf einer Zelle (Treppe, Schornstein, Gaube, Balkon, Vordach). dir: 0 = Norden (+Z), 1 = Osten (+X), 2 = Sueden, 3 = Westen.
[Serializable]
public class HouseProp
{
    public int floor;
    public int x;
    public int z;
    public HouseModuleKind kind;
    public int dir;
    public int variant;
    public int style;
}

// Raumvorlagen fuer die automatische Moeblierung.
public enum HouseRoomTemplate
{
    Living,    // Wohnraum: Tisch mit Stuehlen, Regal, Truhe, Ofen
    Kitchen,   // Kueche: Ofen, Regal, Tisch mit Stuehlen
    Bedroom    // Schlafzimmer: Betten, Truhe, Regal
}

// Zwischenablage fuer Kopieren/Einfuegen eines Bereichs (Positionen relativ zur linken unteren Ecke).
[Serializable]
public class HouseClip
{
    public int w, d;
    public List<HouseCell> cells = new List<HouseCell>();
    public List<HouseEdge> edges = new List<HouseEdge>();
    public List<HouseProp> props = new List<HouseProp>();
    public bool IsEmpty { get { return cells.Count == 0 && edges.Count == 0 && props.Count == 0; } }
}

// Eine Zelle mit Boden.
[Serializable]
public class HouseCell
{
    public int floor;
    public int x;
    public int z;
    public int style;
}

// Ein Wand-/Tuer-/Fensterstueck auf einer Zellenkante.
// axis 0: Kante entlang der X-Richtung auf der Rasterlinie z (zwischen Zelle (x,z-1) und (x,z)).
// axis 1: Kante entlang der Z-Richtung auf der Rasterlinie x (zwischen Zelle (x-1,z) und (x,z)).
[Serializable]
public class HouseEdge
{
    public int floor;
    public int axis;
    public int x;
    public int z;
    public HouseModuleKind kind;
    public int variant;
    public int style;
}

// =====================================================================
//  HouseBlueprint: Der Bauplan eines Hauses (Raster, Waende, Tueren, Fenster, Dach, Stile).
//  Bearbeiten: Menue Tools > Factocreative > Haus-Editor. Anlegen: im Editor ueber "Neu".
//
//  Koordinaten: Zelle (x, z) mit x nach rechts und z nach hinten (+Z = Vorderseite des Hauses, dort ist die Strasse).
//  Der Ursprung des fertigen Hauses liegt in der Mitte der benutzten Flaeche auf Bodenhoehe.
// =====================================================================
[CreateAssetMenu(menuName = "Factocreative/Haus/Bauplan", fileName = "HausBauplan")]
public class HouseBlueprint : ScriptableObject
{
    public HouseKit kit;

    [Range(1, 30)] public int width = 6;
    [Range(1, 30)] public int depth = 5;
    [Range(1, 6)] public int floors = 1;

    [Header("Zierteile")]
    [Tooltip("Pfosten an den Wandecken.")]
    public bool cornerPosts = true;

    [Tooltip("Sockel unten an den Aussenwaenden des Erdgeschosses.")]
    public bool plinth = true;

    [Range(0.1f, 1.2f)] public float plinthHeight = 0.45f;

    [Header("Licht")]
    [Tooltip("An: Das Haus bekommt Deckenlampen, die nachts abends und morgens brennen (Fenster leuchten nicht selbst).")]
    public bool interiorLights = true;

    [Header("Dach")]
    public HouseRoofType roofType = HouseRoofType.Gable;
    [Range(5f, 70f)] public float roofPitch = 35f;
    [Range(0f, 2f)] public float roofOverhang = 0.4f;
    [Range(0.05f, 0.6f)] public float roofThickness = 0.18f;

    [Header("Stile (Materialsaetze). Stil 0 ist der Standard, weitere zum Bemalen einzelner Waende.")]
    public List<HouseMaterialSet> styles = new List<HouseMaterialSet>();

    public List<HouseCell> cells = new List<HouseCell>();
    public List<HouseEdge> edges = new List<HouseEdge>();
    public List<HouseProp> props = new List<HouseProp>();

    public float CellSize { get { return kit != null ? kit.cellSize : 2f; } }
    public float FloorHeight { get { return kit != null ? kit.floorHeight : 3f; } }
    public float WallThickness { get { return kit != null ? kit.wallThickness : 0.25f; } }

    // Materialsatz eines Stils (faellt auf Stil 0 und dann auf den Satz des Kits zurueck).
    public HouseMaterialSet GetSet(int style)
    {
        if (styles != null && styles.Count > 0)
        {
            HouseMaterialSet s = styles[Mathf.Clamp(style, 0, styles.Count - 1)];
            return s != null ? s : styles[0];
        }

        return null;
    }

    // ---------- Zellen ----------

    public HouseCell FindCell(int floor, int x, int z)
    {
        foreach (HouseCell c in cells)
        {
            if (c.floor == floor && c.x == x && c.z == z)
                return c;
        }

        return null;
    }

    public bool HasCell(int floor, int x, int z)
    {
        HouseCell c = FindCell(floor, x, z);
        return c != null && InRange(c);
    }

    // Liegt die Zelle / Kante innerhalb des aktuellen Rasters und der Etagen?
    // Teile ausserhalb werden NICHT geloescht, nur ausgeblendet: Vergroessert man das Raster wieder, sind sie zurueck.
    public bool InRange(HouseCell c)
    {
        return c.floor >= 0 && c.floor < floors && c.x >= 0 && c.x < width && c.z >= 0 && c.z < depth;
    }

    public bool InRange(HouseEdge e)
    {
        if (e.floor < 0 || e.floor >= floors)
            return false;

        if (e.axis == 0)
            return e.x >= 0 && e.x < width && e.z >= 0 && e.z <= depth;

        return e.x >= 0 && e.x <= width && e.z >= 0 && e.z < depth;
    }

    public bool InRange(HouseProp p)
    {
        return p.floor >= 0 && p.floor < floors && p.x >= 0 && p.x < width && p.z >= 0 && p.z < depth;
    }

    // Wie viele Zellen/Kanten liegen gerade ausserhalb (ausgeblendet)?
    public int CountOutside()
    {
        int n = 0;

        foreach (HouseCell c in cells)
        {
            if (!InRange(c))
                n++;
        }

        foreach (HouseEdge e in edges)
        {
            if (!InRange(e))
                n++;
        }

        foreach (HouseProp p in props)
        {
            if (!InRange(p))
                n++;
        }

        return n;
    }

    public void SetCell(int floor, int x, int z, bool on, int style = 0)
    {
        HouseCell c = FindCell(floor, x, z);

        if (on)
        {
            if (c == null)
            {
                c = new HouseCell();
                c.floor = floor;
                c.x = x;
                c.z = z;
                cells.Add(c);
            }

            c.style = style;
        }
        else if (c != null)
        {
            cells.Remove(c);
        }
    }

    // ---------- Kanten ----------

    public HouseEdge FindEdge(int floor, int axis, int x, int z)
    {
        foreach (HouseEdge e in edges)
        {
            if (e.floor == floor && e.axis == axis && e.x == x && e.z == z)
                return e;
        }

        return null;
    }

    public void SetEdge(int floor, int axis, int x, int z, HouseModuleKind kind, int variant, int style)
    {
        HouseEdge e = FindEdge(floor, axis, x, z);

        if (e == null)
        {
            e = new HouseEdge();
            e.floor = floor;
            e.axis = axis;
            e.x = x;
            e.z = z;
            edges.Add(e);
        }

        e.kind = kind;
        e.variant = variant;
        e.style = style;
    }

    public void RemoveEdge(int floor, int axis, int x, int z)
    {
        HouseEdge e = FindEdge(floor, axis, x, z);

        if (e != null)
            edges.Remove(e);
    }

    // Blickrichtung der Aussenseite eines Kantenstuecks (Grad um die Hochachse; 0 = +Z).
    public float EdgeYaw(HouseEdge e)
    {
        if (e.axis == 0)
        {
            bool north = HasCell(e.floor, e.x, e.z);       // Zelle auf der +Z-Seite
            bool south = HasCell(e.floor, e.x, e.z - 1);   // Zelle auf der -Z-Seite
            return (south && !north) ? 0f : (north && !south ? 180f : 0f);
        }

        bool east = HasCell(e.floor, e.x, e.z);            // Zelle auf der +X-Seite
        bool west = HasCell(e.floor, e.x - 1, e.z);        // Zelle auf der -X-Seite
        return (west && !east) ? 90f : (east && !west ? 270f : 90f);
    }

    // ---------- Hilfen fuer den Editor ----------

    // Alle Zellen der Etage (Rechteck width x depth).
    public void FillFloor(int floor)
    {
        for (int z = 0; z < depth; z++)
        {
            for (int x = 0; x < width; x++)
                SetCell(floor, x, z, true, 0);
        }
    }

    public void ClearFloor(int floor)
    {
        cells.RemoveAll(c => c.floor == floor);
        edges.RemoveAll(e => e.floor == floor);
        props.RemoveAll(p => p.floor == floor);
    }

    // Waende rundherum um alle Zellen der Etage (vorhandene Kanten bleiben).
    public void AutoWalls(int floor, int variant)
    {
        foreach (HouseCell c in new List<HouseCell>(cells))
        {
            if (c.floor != floor)
                continue;

            AddWallIfOpen(floor, 0, c.x, c.z + 1, HasCell(floor, c.x, c.z + 1), variant);
            AddWallIfOpen(floor, 0, c.x, c.z, HasCell(floor, c.x, c.z - 1), variant);
            AddWallIfOpen(floor, 1, c.x + 1, c.z, HasCell(floor, c.x + 1, c.z), variant);
            AddWallIfOpen(floor, 1, c.x, c.z, HasCell(floor, c.x - 1, c.z), variant);
        }
    }

    private void AddWallIfOpen(int floor, int axis, int x, int z, bool neighbor, int variant)
    {
        if (neighbor || FindEdge(floor, axis, x, z) != null)
            return;

        SetEdge(floor, axis, x, z, HouseModuleKind.Wall, variant, 0);
    }

    // Kopiert Zellen und Kanten einer Etage auf eine andere.
    public void CopyFloor(int from, int to)
    {
        ClearFloor(to);

        foreach (HouseCell c in new List<HouseCell>(cells))
        {
            if (c.floor == from)
                SetCell(to, c.x, c.z, true, c.style);
        }

        foreach (HouseEdge e in new List<HouseEdge>(edges))
        {
            if (e.floor == from)
                SetEdge(to, e.axis, e.x, e.z, e.kind, e.variant, e.style);
        }

        foreach (HouseProp p in new List<HouseProp>(props))
        {
            // Treppen werden nicht mitkopiert (sie verbinden zwei Etagen).
            if (p.floor == from && p.kind != HouseModuleKind.Stairs)
                SetProp(to, p.x, p.z, p.kind, p.dir, p.variant, p.style);
        }
    }

    // ---------- Bereiche kopieren / einfuegen ----------

    // Kopiert alle Zellen, Kanten und Objekte im Rechteck (x0..x1, z0..z1, einschliesslich) einer Etage.
    public HouseClip CopyRegion(int floor, int x0, int z0, int x1, int z1)
    {
        HouseClip clip = new HouseClip();
        clip.w = x1 - x0 + 1;
        clip.d = z1 - z0 + 1;

        foreach (HouseCell c in cells)
        {
            if (c.floor == floor && InRange(c) && c.x >= x0 && c.x <= x1 && c.z >= z0 && c.z <= z1)
                clip.cells.Add(new HouseCell { floor = 0, x = c.x - x0, z = c.z - z0, style = c.style });
        }

        foreach (HouseEdge e in edges)
        {
            if (e.floor != floor || !InRange(e))
                continue;

            bool inside = e.axis == 0
                ? (e.x >= x0 && e.x <= x1 && e.z >= z0 && e.z <= z1 + 1)
                : (e.x >= x0 && e.x <= x1 + 1 && e.z >= z0 && e.z <= z1);

            if (inside)
                clip.edges.Add(new HouseEdge { floor = 0, axis = e.axis, x = e.x - x0, z = e.z - z0, kind = e.kind, variant = e.variant, style = e.style });
        }

        foreach (HouseProp p in props)
        {
            if (p.floor == floor && InRange(p) && p.x >= x0 && p.x <= x1 && p.z >= z0 && p.z <= z1)
                clip.props.Add(new HouseProp { floor = 0, x = p.x - x0, z = p.z - z0, kind = p.kind, dir = p.dir, variant = p.variant, style = p.style });
        }

        return clip;
    }

    // Fuegt die Zwischenablage mit der linken unteren Ecke bei (ox, oz) auf der Etage ein (ueberschreibt, was dort ist).
    // Was ueber den Rand des Rasters hinausragt, wird nicht eingefuegt. Treppen werden nur eingefuegt, wenn die Endzelle im Raster liegt.
    public void PasteRegion(HouseClip clip, int floor, int ox, int oz)
    {
        if (clip == null)
            return;

        foreach (HouseCell c in clip.cells)
        {
            int x = c.x + ox, z = c.z + oz;

            if (x >= 0 && x < width && z >= 0 && z < depth)
                SetCell(floor, x, z, true, c.style);
        }

        foreach (HouseEdge e in clip.edges)
        {
            HouseEdge moved = new HouseEdge { axis = e.axis, x = e.x + ox, z = e.z + oz };

            if (moved.axis == 0 ? (moved.x < 0 || moved.x >= width || moved.z < 0 || moved.z > depth)
                                : (moved.x < 0 || moved.x > width || moved.z < 0 || moved.z >= depth))
                continue;

            SetEdge(floor, moved.axis, moved.x, moved.z, e.kind, e.variant, e.style);
        }

        foreach (HouseProp p in clip.props)
        {
            int x = p.x + ox, z = p.z + oz;

            if (x < 0 || x >= width || z < 0 || z >= depth)
                continue;

            if (p.kind == HouseModuleKind.Stairs)
            {
                int dx, dz;
                DirStep(p.dir, out dx, out dz);

                if (x + dx < 0 || x + dx >= width || z + dz < 0 || z + dz >= depth)
                    continue;
            }

            SetProp(floor, x, z, p.kind, p.dir, p.variant, p.style);
        }
    }

    // Loescht alles im Rechteck (Zellen, Objekte und die Kanten dazwischen und am Rand).
    public void ClearRegion(int floor, int x0, int z0, int x1, int z1)
    {
        cells.RemoveAll(c => c.floor == floor && c.x >= x0 && c.x <= x1 && c.z >= z0 && c.z <= z1);
        props.RemoveAll(p => p.floor == floor && p.x >= x0 && p.x <= x1 && p.z >= z0 && p.z <= z1);
        edges.RemoveAll(e => e.floor == floor && (e.axis == 0
            ? (e.x >= x0 && e.x <= x1 && e.z >= z0 && e.z <= z1 + 1)
            : (e.x >= x0 && e.x <= x1 + 1 && e.z >= z0 && e.z <= z1)));
    }

    // ---------- Spiegeln und Drehen (ganzes Haus, alle Etagen) ----------

    // Spiegelt links/rechts (X). Vorne bleibt vorne.
    public void MirrorX()
    {
        foreach (HouseCell c in cells)
            c.x = width - 1 - c.x;

        foreach (HouseEdge e in edges)
            e.x = e.axis == 0 ? width - 1 - e.x : width - e.x;

        foreach (HouseProp p in props)
        {
            p.x = width - 1 - p.x;

            if (p.dir == 1) p.dir = 3;
            else if (p.dir == 3) p.dir = 1;
        }
    }

    // Spiegelt vorne/hinten (Z). Danach ist die Vorderseite hinten.
    public void MirrorZ()
    {
        foreach (HouseCell c in cells)
            c.z = depth - 1 - c.z;

        foreach (HouseEdge e in edges)
            e.z = e.axis == 1 ? depth - 1 - e.z : depth - e.z;

        foreach (HouseProp p in props)
        {
            p.z = depth - 1 - p.z;

            if (p.dir == 0) p.dir = 2;
            else if (p.dir == 2) p.dir = 0;
        }
    }

    // Dreht das ganze Haus um 90 Grad im Uhrzeigersinn (von oben gesehen). Breite und Tiefe tauschen.
    public void RotateRight()
    {
        int w = width;

        foreach (HouseCell c in cells)
        {
            int x = c.x, z = c.z;
            c.x = z;
            c.z = w - 1 - x;
        }

        foreach (HouseEdge e in edges)
        {
            int x = e.x, z = e.z;

            if (e.axis == 0)
            {
                e.axis = 1;
                e.x = z;
                e.z = w - 1 - x;
            }
            else
            {
                e.axis = 0;
                e.x = z;
                e.z = w - x;
            }
        }

        foreach (HouseProp p in props)
        {
            int x = p.x, z = p.z;
            p.x = z;
            p.z = w - 1 - x;
            p.dir = (p.dir + 1) % 4;
        }

        int oldDepth = depth;
        depth = Mathf.Clamp(w, 1, 30);
        width = Mathf.Clamp(oldDepth, 1, 30);
    }

    // ---------- Automatisch moeblieren ----------

    // Hat die Zelle in Richtung dir (0 = +Z, 1 = +X, 2 = -Z, 3 = -X) eine Wand/ein Fenster (blockiert) bzw. eine Tuer?
    private void SideInfo(int floor, int x, int z, int dir, out bool wall, out bool door)
    {
        HouseEdge e;

        switch (dir)
        {
            case 0: e = FindEdge(floor, 0, x, z + 1); break;
            case 1: e = FindEdge(floor, 1, x + 1, z); break;
            case 2: e = FindEdge(floor, 0, x, z); break;
            default: e = FindEdge(floor, 1, x, z); break;
        }

        wall = e != null && e.kind != HouseModuleKind.Door;
        door = e != null && e.kind == HouseModuleKind.Door;
    }

    private bool StairCell(int floor, int x, int z)
    {
        foreach (HouseProp p in props)
        {
            if (p.kind != HouseModuleKind.Stairs || !InRange(p))
                continue;

            int ex, ez;
            StairEnd(p, out ex, out ez);

            if (p.floor == floor && ((p.x == x && p.z == z) || (ex == x && ez == z)))
                return true;
        }

        return IsStairOpening(floor, x, z);
    }

    // Ist die Zelle frei fuer ein Moebel (Boden da, kein Objekt, keine Treppe)?
    private bool FreeForFurniture(int floor, int x, int z)
    {
        return HasCell(floor, x, z) && FindProp(floor, x, z) == null && !StairCell(floor, x, z);
    }

    // Zellen im Rechteck, die frei sind und an keiner Seite eine Tuer haben (damit Tueren frei bleiben).
    private List<int[]> FurnitureCandidates(int floor, int x0, int z0, int x1, int z1)
    {
        List<int[]> list = new List<int[]>();

        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                if (!FreeForFurniture(floor, x, z))
                    continue;

                bool anyDoor = false;
                int walls = 0, wallDir = -1;

                for (int d = 0; d < 4; d++)
                {
                    bool w, dr;
                    SideInfo(floor, x, z, d, out w, out dr);

                    if (dr) anyDoor = true;

                    if (w)
                    {
                        walls++;
                        wallDir = d;
                    }

                    // Auch Tueren der Nachbarzelle direkt davor freihalten
                    int dx, dz;
                    DirStep(d, out dx, out dz);

                    if (HasCell(floor, x + dx, z + dz))
                    {
                        bool w2, d2;
                        SideInfo(floor, x + dx, z + dz, (d + 2) % 4, out w2, out d2);
                        if (d2) anyDoor = true;
                    }
                }

                if (!anyDoor)
                    list.Add(new[] { x, z, walls, wallDir });
            }
        }

        return list;
    }

    // Stellt Moebel in das Rechteck. Deterministisch (gleiches Ergebnis bei gleichem Plan). Gibt die Zahl der gesetzten Moebel zurueck.
    // Bestehende Objekte werden nicht ueberschrieben. Moebel an der Wand blicken in den Raum, Tische stehen frei im Raum.
    public int Furnish(int floor, int x0, int z0, int x1, int z1, HouseRoomTemplate template)
    {
        int placed = 0;
        int n = 0;

        // Wandmoebel zuerst (Reihenfolge je Vorlage)
        HouseModuleKind[] wallKinds;
        bool table;

        switch (template)
        {
            case HouseRoomTemplate.Kitchen:
                wallKinds = new[] { HouseModuleKind.Stove, HouseModuleKind.Shelf, HouseModuleKind.Chest };
                table = true;
                break;
            case HouseRoomTemplate.Bedroom:
                wallKinds = new[] { HouseModuleKind.Bed, HouseModuleKind.Bed, HouseModuleKind.Chest, HouseModuleKind.Shelf };
                table = false;
                break;
            default:
                wallKinds = new[] { HouseModuleKind.Stove, HouseModuleKind.Shelf, HouseModuleKind.Chest };
                table = true;
                break;
        }

        foreach (HouseModuleKind kind in wallKinds)
        {
            List<int[]> cand = FurnitureCandidates(floor, x0, z0, x1, z1);
            cand.RemoveAll(c => c[2] != 1);               // genau eine Wandseite
            cand.Sort((a, b) => (a[0] * 31 + a[1] * 17 + n).CompareTo(b[0] * 31 + b[1] * 17 + n));

            if (cand.Count == 0)
                break;

            int[] pick = cand[(n * 7 + 3) % cand.Count];
            n++;

            // Vorderseite zeigt von der Wand weg in den Raum
            SetProp(floor, pick[0], pick[1], kind, (pick[3] + 2) % 4, 0, 0);
            placed++;
        }

        if (!table)
            return placed;

        // Tisch: Zelle ohne Wand, sonst die mit den wenigsten Waenden; Stuehle in freien Nachbarzellen
        List<int[]> tc = FurnitureCandidates(floor, x0, z0, x1, z1);

        if (tc.Count == 0)
            return placed;

        tc.Sort((a, b) =>
        {
            int c = a[2].CompareTo(b[2]);
            return c != 0 ? c : (a[0] * 13 + a[1]).CompareTo(b[0] * 13 + b[1]);
        });

        int[] t = tc[tc.Count > 4 ? tc.Count / 4 : 0];
        SetProp(floor, t[0], t[1], HouseModuleKind.Table, 0, 0, 0);
        placed++;
        int chairs = 0;

        for (int d = 0; d < 4 && chairs < 2; d++)
        {
            int dx, dz;
            DirStep(d, out dx, out dz);
            int cx = t[0] + dx, cz = t[1] + dz;
            bool inRect = cx >= x0 && cx <= x1 && cz >= z0 && cz <= z1;
            bool w, dr;
            SideInfo(floor, t[0], t[1], d, out w, out dr);

            if (!inRect || w || dr || !FreeForFurniture(floor, cx, cz))
                continue;

            // Der Stuhl blickt zum Tisch
            SetProp(floor, cx, cz, HouseModuleKind.Chair, (d + 2) % 4, 0, 0);
            chairs++;
            placed++;
        }

        return placed;
    }

    // Entfernt alle Moebel im Rechteck (Bett, Tisch, Stuhl, Ofen, Regal, Truhe).
    public void RemoveFurniture(int floor, int x0, int z0, int x1, int z1)
    {
        props.RemoveAll(p => p.floor == floor && p.x >= x0 && p.x <= x1 && p.z >= z0 && p.z <= z1 && IsFurniture(p.kind));
    }

    public static bool IsFurniture(HouseModuleKind k)
    {
        return k == HouseModuleKind.Bed || k == HouseModuleKind.Table || k == HouseModuleKind.Chair
            || k == HouseModuleKind.Stove || k == HouseModuleKind.Shelf || k == HouseModuleKind.Chest;
    }

    // Entfernt endgueltig alles ausserhalb des Rasters und oberhalb der Etagen (nur auf ausdruecklichen Wunsch).
    public void RemoveOutside()
    {
        cells.RemoveAll(c => !InRange(c));
        edges.RemoveAll(e => !InRange(e));
        props.RemoveAll(p => !InRange(p));
    }

    // ---------- Objekte ----------

    public HouseProp FindProp(int floor, int x, int z)
    {
        foreach (HouseProp p in props)
        {
            if (p.floor == floor && p.x == x && p.z == z)
                return p;
        }

        return null;
    }

    // Pro Zelle und Etage hoechstens ein Objekt (ein neues ersetzt das alte).
    public void SetProp(int floor, int x, int z, HouseModuleKind kind, int dir, int variant, int style)
    {
        HouseProp p = FindProp(floor, x, z);

        if (p == null)
        {
            p = new HouseProp();
            p.floor = floor;
            p.x = x;
            p.z = z;
            props.Add(p);
        }

        p.kind = kind;
        p.dir = ((dir % 4) + 4) % 4;
        p.variant = variant;
        p.style = style;
    }

    public void RemoveProp(int floor, int x, int z)
    {
        HouseProp p = FindProp(floor, x, z);

        if (p != null)
            props.Remove(p);
    }

    // Richtung (0..3) als Schritt in Zellen.
    public static void DirStep(int dir, out int dx, out int dz)
    {
        switch (((dir % 4) + 4) % 4)
        {
            case 0: dx = 0; dz = 1; break;
            case 1: dx = 1; dz = 0; break;
            case 2: dx = 0; dz = -1; break;
            default: dx = -1; dz = 0; break;
        }
    }

    // Die Endzelle einer Treppe (die zweite Zelle in Laufrichtung).
    public void StairEnd(HouseProp p, out int ex, out int ez)
    {
        int dx, dz;
        DirStep(p.dir, out dx, out dz);
        ex = p.x + dx;
        ez = p.z + dz;
    }

    // Liegt in dieser Zelle der Etage die Oeffnung einer Treppe von unten (dann gibt es dort keine Deckenplatte)?
    public bool IsStairOpening(int floor, int x, int z)
    {
        foreach (HouseProp p in props)
        {
            if (p.kind != HouseModuleKind.Stairs || p.floor != floor - 1 || !InRange(p))
                continue;

            int ex, ez;
            StairEnd(p, out ex, out ez);

            if (ex == x && ez == z)
                return true;
        }

        return false;
    }

    // Aussenwand? (genau eine der beiden angrenzenden Zellen hat Boden)
    public bool IsExterior(HouseEdge e)
    {
        bool a, b;

        if (e.axis == 0)
        {
            a = HasCell(e.floor, e.x, e.z);
            b = HasCell(e.floor, e.x, e.z - 1);
        }
        else
        {
            a = HasCell(e.floor, e.x, e.z);
            b = HasCell(e.floor, e.x - 1, e.z);
        }

        return a != b;
    }

    // Benutzter Bereich (Zellen aller Etagen). Gibt false zurueck, wenn es keine Zellen gibt.
    public bool GetBounds(out int minX, out int maxX, out int minZ, out int maxZ)
    {
        minX = int.MaxValue; minZ = int.MaxValue; maxX = int.MinValue; maxZ = int.MinValue;

        bool any = false;

        foreach (HouseCell c in cells)
        {
            if (!InRange(c))
                continue;

            any = true;
            minX = Mathf.Min(minX, c.x);
            minZ = Mathf.Min(minZ, c.z);
            maxX = Mathf.Max(maxX, c.x + 1);
            maxZ = Mathf.Max(maxZ, c.z + 1);
        }

        return any;
    }

    // Grundflaeche in Metern (Breite x Tiefe) - fuer die "Footprint" eines Dorf-Gebaeudetyps.
    public Vector2 FootprintMeters()
    {
        int a, b, c, d;

        if (!GetBounds(out a, out b, out c, out d))
            return Vector2.zero;

        return new Vector2((b - a) * CellSize, (d - c) * CellSize);
    }

    // Rasterpunkt (in Zellen, auch Bruchteile) -> Position im Haus (Ursprung = Mitte der benutzten Flaeche).
    public Vector3 GridToLocal(float gx, float gz)
    {
        int a, b, c, d;
        float cx = width * 0.5f, cz = depth * 0.5f;

        if (GetBounds(out a, out b, out c, out d))
        {
            cx = (a + b) * 0.5f;
            cz = (c + d) * 0.5f;
        }

        return new Vector3((gx - cx) * CellSize, 0f, (gz - cz) * CellSize);
    }
}