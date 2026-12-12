using UnityEngine;

// =====================================================================
//  HouseTemplates: Fertige Haus-Vorlagen fuer den Haus-Editor (Bibliothek).
//
//  Eine Vorlage ueberschreibt Raster, Waende, Tueren, Fenster, Objekte und Dach des Bauplans.
//  Kit und Stile (Materialien) bleiben erhalten. Der Editor legt vorher einen Undo-Schritt an.
//  Du kannst danach alles frei weiterbearbeiten.
// =====================================================================
public static class HouseTemplates
{
    public static readonly string[] Names = { "Häuschen", "Bauernhaus", "Werkstatt", "Scheune", "Stadthaus" };

    public static void Apply(HouseBlueprint bp, int index)
    {
        bp.cells.Clear();
        bp.edges.Clear();
        bp.props.Clear();

        switch (index)
        {
            case 0: SmallHouse(bp); break;
            case 1: Farmhouse(bp); break;
            case 2: Workshop(bp); break;
            case 3: Barn(bp); break;
            default: TownHouse(bp); break;
        }
    }

    // Grundform: Groesse, Etagen, Boden und Aussenwaende aller Etagen, Tuer vorn (Mitte), Fenster ringsum.
    private static void Shell(HouseBlueprint bp, int w, int d, int floors, HouseRoofType roof, float pitch, int windowEvery)
    {
        bp.width = w;
        bp.depth = d;
        bp.floors = floors;
        bp.roofType = roof;
        bp.roofPitch = pitch;

        for (int f = 0; f < floors; f++)
        {
            bp.FillFloor(f);
            bp.AutoWalls(f, 0);
        }

        // Fenster: jede "windowEvery"-te Aussenwand
        if (windowEvery > 0)
        {
            int n = 0;

            foreach (HouseEdge e in bp.edges)
            {
                if (e.kind == HouseModuleKind.Wall && bp.IsExterior(e) && (n++ % windowEvery) == 0)
                    e.kind = HouseModuleKind.Window;
            }
        }

        // Haustuer vorn (+Z-Seite, Rasterlinie z = d), Vordach davor
        int dx = w / 2;
        bp.SetEdge(0, 0, dx, d, HouseModuleKind.Door, 0, 0);
        bp.SetProp(0, dx, d - 1, HouseModuleKind.Canopy, 0, 0, 0);
    }

    private static void Chimney(HouseBlueprint bp, int x, int z)
    {
        bp.SetProp(bp.floors - 1, x, z, HouseModuleKind.Chimney, 0, 0, 0);
    }

    // Treppe im Erdgeschoss ab (x, z) in Richtung dir; die Zellen darueber bleiben vorhanden (Deckenoeffnung entsteht automatisch).
    private static void Stairs(HouseBlueprint bp, int x, int z, int dir)
    {
        bp.SetProp(0, x, z, HouseModuleKind.Stairs, dir, 0, 0);
    }

    // Innenwand entlang einer Z-Linie (x) ueber die ganze Tiefe, mit Tuer bei doorZ.
    private static void DividerX(HouseBlueprint bp, int floor, int x, int doorZ)
    {
        for (int z = 0; z < bp.depth; z++)
            bp.SetEdge(floor, 1, x, z, z == doorZ ? HouseModuleKind.Door : HouseModuleKind.Wall, 0, 0);
    }

    private static void SmallHouse(HouseBlueprint bp)
    {
        Shell(bp, 4, 4, 1, HouseRoofType.Gable, 35f, 2);
        Chimney(bp, 3, 0);
        bp.Furnish(0, 0, 0, 3, 3, HouseRoomTemplate.Living);
        bp.Furnish(0, 0, 0, 1, 1, HouseRoomTemplate.Bedroom);
    }

    private static void Farmhouse(HouseBlueprint bp)
    {
        Shell(bp, 8, 5, 2, HouseRoofType.Gable, 38f, 2);
        DividerX(bp, 0, 4, 3);
        Stairs(bp, 5, 0, 1);
        Chimney(bp, 3, 1);
        bp.Furnish(0, 0, 0, 3, 4, HouseRoomTemplate.Kitchen);
        bp.Furnish(0, 4, 0, 7, 4, HouseRoomTemplate.Living);
        bp.Furnish(1, 0, 0, 7, 4, HouseRoomTemplate.Bedroom);
    }

    private static void Workshop(HouseBlueprint bp)
    {
        Shell(bp, 6, 4, 1, HouseRoofType.Shed, 15f, 3);
        bp.SetEdge(0, 0, 4, 4, HouseModuleKind.Door, 0, 0);
        Chimney(bp, 0, 0);
        bp.Furnish(0, 0, 0, 5, 3, HouseRoomTemplate.Kitchen);
    }

    private static void Barn(HouseBlueprint bp)
    {
        Shell(bp, 8, 6, 1, HouseRoofType.Gable, 30f, 0);
        bp.SetEdge(0, 0, 3, 6, HouseModuleKind.Door, 0, 0);
        bp.SetEdge(0, 0, 4, 6, HouseModuleKind.Door, 0, 0);
        bp.RemoveProp(0, 4, 5);
        bp.plinth = true;
        bp.interiorLights = false;
    }

    private static void TownHouse(HouseBlueprint bp)
    {
        Shell(bp, 5, 6, 3, HouseRoofType.Mansard, 35f, 2);
        Stairs(bp, 0, 1, 0);
        bp.SetProp(1, 0, 3, HouseModuleKind.Stairs, 0, 0, 0);   // Treppe von Etage 1 nach 2 (hinter dem Austritt der ersten)
        Chimney(bp, 4, 0);
        bp.Furnish(0, 0, 0, 4, 5, HouseRoomTemplate.Living);
        bp.Furnish(1, 0, 0, 4, 5, HouseRoomTemplate.Kitchen);
        bp.Furnish(2, 0, 0, 4, 5, HouseRoomTemplate.Bedroom);
    }
}