using System;
using System.Collections.Generic;
using UnityEngine;

public enum HouseRoofType
{
    None,     // kein Dach (z. B. Ruine, oder du setzt ein eigenes)
    Flat,     // Flachdach
    Gable     // Satteldach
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

    [Header("Dach")]
    public HouseRoofType roofType = HouseRoofType.Gable;
    [Range(5f, 70f)] public float roofPitch = 35f;
    [Range(0f, 2f)] public float roofOverhang = 0.4f;
    [Range(0.05f, 0.6f)] public float roofThickness = 0.18f;

    [Header("Stile (Materialsaetze). Stil 0 ist der Standard, weitere zum Bemalen einzelner Waende.")]
    public List<HouseMaterialSet> styles = new List<HouseMaterialSet>();

    public List<HouseCell> cells = new List<HouseCell>();
    public List<HouseEdge> edges = new List<HouseEdge>();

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
        return FindCell(floor, x, z) != null;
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
    }

    // Nach dem Verkleinern: alles ausserhalb des Rasters oder oberhalb der Etagen entfernen.
    public void ClampToSize()
    {
        cells.RemoveAll(c => c.floor < 0 || c.floor >= floors || c.x < 0 || c.x >= width || c.z < 0 || c.z >= depth);

        edges.RemoveAll(e =>
            e.floor < 0 || e.floor >= floors ||
            (e.axis == 0 && (e.x < 0 || e.x >= width || e.z < 0 || e.z > depth)) ||
            (e.axis == 1 && (e.x < 0 || e.x > width || e.z < 0 || e.z >= depth)));
    }

    // Benutzter Bereich (Zellen aller Etagen). Gibt false zurueck, wenn es keine Zellen gibt.
    public bool GetBounds(out int minX, out int maxX, out int minZ, out int maxZ)
    {
        minX = int.MaxValue; minZ = int.MaxValue; maxX = int.MinValue; maxZ = int.MinValue;

        foreach (HouseCell c in cells)
        {
            minX = Mathf.Min(minX, c.x);
            minZ = Mathf.Min(minZ, c.z);
            maxX = Mathf.Max(maxX, c.x + 1);
            maxZ = Mathf.Max(maxZ, c.z + 1);
        }

        return cells.Count > 0;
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