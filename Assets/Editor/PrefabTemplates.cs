#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

// =====================================================================
//  PrefabTemplates: Vorlagen fuer neue Prefabs im Prefab-Manager.
//
//  Jede Vorlage legt ein Prefab mit den richtigen Skripten, Ports, Collider und Kategorie an.
//  Dein 3D-Modell (optional) wird hineingesetzt; ohne Modell entsteht ein Platzhalter-Wuerfel.
//  Ports werden an die Seiten des Modells gesetzt (Pfeil = Richtung der Leitung) - du schiebst sie danach im Prefab-Modus zurecht.
//  Verweise im Skript (z. B. Schalter, Rotor, Anzeige-Anker) traegst du danach selbst ein; der Manager warnt bei leeren Verweisen.
// =====================================================================
public static class PrefabTemplates
{
    public static readonly string[] Names =
    {
        "Leere Maschine",
        "Wasserpumpe (elektrisch)",
        "Dampfkessel",
        "Dampfgenerator",
        "Diesel-Generator",
        "Lampe",
        "Inline-Gerät (universelle Ports)",
        "Verteiler (universelle Ports)",
        "Förderband",
        "Strommast",
        "Gegenstand: Erz",
        "Gegenstand: Barren",
        "Gegenstand: sonstiges (wie Kohle)",
        "Bauteil: Bodenplatte",
        "Bauteil: Mauer",
        "Bauteil: Etagenboden",
        "Dampfkessel mit Arbeitsplatz",
        "Maschine mit Arbeitsplatz (leer)",
        "Empfang (Stellenbörse)",
        "Träger-Arbeitsplatz",
        "Bergmann-Arbeitsplatz"
    };

    public static readonly string[] Descriptions =
    {
        "Nur Kategorie und Collider. Für alles, was du selbst ausstattest.",
        "ElectricPump mit Wasser-Einlauf (links), Wasser-Auslauf (rechts) und Strom-Anschluss (hinten).",
        "Boiler mit Wasser-Einlauf (links), Dampf-Ausgang (oben) und Ruß-Ausgang (rechts). Ruß-Lager, Schalter und Anzeige-Anker trägst du selbst ein.",
        "SteamGenerator mit Dampf-Eingang (links) und Strom-Anschluss (rechts). Rotor und Schalter selbst eintragen.",
        "DieselGenerator mit Strom-Anschluss (hinten). Schalter, Rotor, Kurbel selbst eintragen.",
        "Lamp mit Punktlicht und dünnem Stromanschluss (hinten).",
        "InlineDevice mit zwei universellen Ports (links/rechts), die Wasser, Dampf, Strom oder Welle annehmen.",
        "UniversalJunction mit drei universellen Ports (links, rechts, oben).",
        "ConveyorBelt mit Stromanschluss (hinten). Der Box-Collider ist die Bandfläche.",
        "PowerPole: Die Ports an den Armen und am Fuß erzeugt das Skript selbst.",
        "Aufhebbarer Gegenstand (Rigidbody, Collider, CollectibleCoal) mit ItemTag Erz.",
        "Aufhebbarer Gegenstand mit ItemTag Barren (10 kg). Metall im Manager auswählen.",
        "Aufhebbarer Gegenstand mit ItemTag Kohle (gilt wie bisher als Kohle). Art im Manager änderbar.",
        "BuildPiece (Bodenplatte), Kategorie „structures“.",
        "BuildPiece (Mauer, nur auf Platten), Kategorie „structures“.",
        "BuildPiece (Etagenboden / Dach), Kategorie „structures“.",
        "Wie der Dampfkessel, plus WorkStation (Maschinenwärter) mit Standpunkt vor dem Kessel. Kohlelager im WorkStation selbst eintragen.",
        "Leere Maschine plus WorkStation mit Standpunkt. Schalter trägst du am WorkStation ein (sonst werden alle MachineSwitch im Prefab bedient).",
        "ReceptionDesk (Stellenbörse) mit Ankunftspunkt 2 m vor dem Tresen. Für Gebäude, in denen NPCs sich bewerben und arbeiten.",
        "WorkStation als Träger: trägt Gegenstände von einem Lager (Abholen) zum anderen (Ablegen). Beide ItemStorage trägst du im WorkStation ein. Mit \"Use Wheelbarrow\" fährt er mehrere Stücke auf einmal mit einer Schubkarre.",
        "WorkStation als Bergmann: baut ein Vorkommen (Kohle/Eisen) in der Nähe ab und legt das Erz in das Ziel-Lager (\"Dropoff\"). Erz-Prefab und Lager trägst du im WorkStation ein. Den Standpunkt setzt du an den Grubenrand."
    };

    // Gegenstands-Vorlagen kommen nicht ins Baumenue.
    public static bool IsItem(int index)
    {
        return index >= 10 && index <= 12;
    }

    private static string CategoryOf(int index)
    {
        switch (index)
        {
            case 1: case 2: case 6: case 7: case 16: return "fluids";
            case 3: case 4: case 5: case 9: return "power";
            case 8: return "transport";
            case 13: case 14: case 15: return "structures";
            default: return "other";
        }
    }

    private enum Side { Left, Right, Back, Front, Top }

    // Baut das Vorlagen-Objekt (noch ohne Datei). Der Aufrufer speichert es als Prefab und zerstoert es danach.
    public static GameObject Build(int index, GameObject model, string name)
    {
        GameObject root = new GameObject(name);
        Bounds b = new Bounds(new Vector3(0f, 0.5f, 0f), Vector3.one);

        if (model != null)
        {
            GameObject vis = (GameObject)PrefabUtility.InstantiatePrefab(model);
            vis.transform.SetParent(root.transform, false);
            Bounds mb;

            if (PrefabScanner.RootBounds(root, out mb))
                b = mb;
        }
        else
        {
            // Platzhalter, damit man etwas sieht (Groesse je nach Art)
            Vector3 size = Vector3.one;

            if (IsItem(index)) size = new Vector3(0.25f, 0.2f, 0.25f);
            else if (index == 13) size = new Vector3(4f, 0.3f, 4f);
            else if (index == 14) size = new Vector3(4f, 3f, 0.3f);
            else if (index == 15) size = new Vector3(4f, 0.2f, 4f);
            else if (index == 5) size = new Vector3(0.3f, 0.3f, 0.3f);
            else if (index == 8) size = new Vector3(0.8f, 0.3f, 3f);
            else if (index == 18) size = new Vector3(2f, 1f, 0.8f);
            else if (index == 2 || index == 16) size = new Vector3(2f, 2f, 2f);
            else if (index == 9) size = new Vector3(0.3f, 6f, 0.3f);
            else size = new Vector3(1.5f, 1f, 1f);

            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Platzhalter";
            Object.DestroyImmediate(cube.GetComponent<Collider>());
            cube.transform.SetParent(root.transform, false);
            cube.transform.localScale = size;
            cube.transform.localPosition = new Vector3(0f, size.y * 0.5f, 0f);
            b = new Bounds(cube.transform.localPosition, size);
        }

        // Collider (Gegenstaende und Lampen: kleiner Box-Collider; sonst um das ganze Modell)
        BoxCollider col = root.AddComponent<BoxCollider>();
        col.center = b.center;
        col.size = b.size;

        string category = CategoryOf(index);

        if (!PrefabScanner.CategoryIds.Contains(category))
            category = "other";

        if (!IsItem(index))
            root.AddComponent<BuildCategory>().categoryId = category;

        switch (index)
        {
            case 1:
                root.AddComponent<ElectricPump>();
                AddPort(root, b, "Einlauf", PortMedium.Water, PortDirection.Input, Side.Left, 0.3f, 0f);
                AddPort(root, b, "Auslauf", PortMedium.Water, PortDirection.Output, Side.Right, 0.3f, 0f);
                AddPort(root, b, "Strom", PortMedium.Power, PortDirection.Both, Side.Back, 0.5f, 0f);
                break;

            case 2:
            case 16:
                root.AddComponent<Boiler>();
                AddPort(root, b, "Wasser", PortMedium.Water, PortDirection.Input, Side.Left, 0.2f, 0f);
                AddPort(root, b, "Dampf", PortMedium.Steam, PortDirection.Output, Side.Top, 1f, 0f);
                AddPort(root, b, "Russ", PortMedium.Soot, PortDirection.Output, Side.Right, 0.2f, 0f);
                break;

            case 3:
                root.AddComponent<SteamGenerator>();
                AddPort(root, b, "Dampf", PortMedium.Steam, PortDirection.Input, Side.Left, 0.4f, 0f);
                AddPort(root, b, "Strom", PortMedium.Power, PortDirection.Both, Side.Right, 0.5f, 0f);
                break;

            case 4:
                root.AddComponent<DieselGenerator>();
                AddPort(root, b, "Strom", PortMedium.Power, PortDirection.Both, Side.Back, 0.5f, 0f);
                break;

            case 5:
            {
                Lamp lamp = root.AddComponent<Lamp>();
                GameObject lightGo = new GameObject("Licht");
                lightGo.transform.SetParent(root.transform, false);
                lightGo.transform.localPosition = b.center;
                Light l = lightGo.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = 10f;
                l.intensity = 1.2f;
                l.color = new Color(1f, 0.92f, 0.75f);

                SerializedObject so = new SerializedObject(lamp);
                so.FindProperty("lampLight").objectReferenceValue = l;
                Renderer r = root.GetComponentInChildren<Renderer>();

                if (r != null)
                    so.FindProperty("lampRenderer").objectReferenceValue = r;

                so.ApplyModifiedPropertiesWithoutUndo();
                AddPort(root, b, "Strom", PortMedium.Power, PortDirection.Both, Side.Back, 0.5f, 0f, PortCableSize.Small);
                break;
            }

            case 6:
                root.AddComponent<InlineDevice>();
                AddPort(root, b, "Port_A", PortMedium.Any, PortDirection.Input, Side.Left, 0.5f, 0f);
                AddPort(root, b, "Port_B", PortMedium.Any, PortDirection.Output, Side.Right, 0.5f, 0f);
                break;

            case 7:
                root.AddComponent<UniversalJunction>();
                AddPort(root, b, "Port_1", PortMedium.Any, PortDirection.Input, Side.Left, 0.5f, 0f);
                AddPort(root, b, "Port_2", PortMedium.Any, PortDirection.Output, Side.Right, 0.5f, 0f);
                AddPort(root, b, "Port_3", PortMedium.Any, PortDirection.Output, Side.Top, 1f, 0f);
                break;

            case 8:
                root.AddComponent<ConveyorBelt>();
                AddPort(root, b, "Strom", PortMedium.Power, PortDirection.Both, Side.Back, 0.5f, 0f);
                break;

            case 9:
                root.AddComponent<PowerPole>();
                break;

            case 10:
            case 11:
            case 12:
            {
                Rigidbody rb = root.AddComponent<Rigidbody>();
                rb.mass = index == 11 ? 10f : 1f;
                root.AddComponent<CollectibleCoal>();
                ItemTag tag = root.AddComponent<ItemTag>();
                tag.kind = index == 10 ? ItemKind.Ore : (index == 11 ? ItemKind.Ingot : ItemKind.Coal);

                if (index == 11)
                    tag.massKg = 10f;

                break;
            }

            case 13:
            case 14:
            case 15:
            {
                BuildPiece piece = root.AddComponent<BuildPiece>();
                piece.kind = index == 13 ? BuildPieceKind.Slab : (index == 14 ? BuildPieceKind.Wall : BuildPieceKind.Floor);
                piece.needsSlab = index == 14;
                break;
            }
        }

        // Arbeitsplatz / Empfang (Standpunkt bzw. Ankunftspunkt als Kind-Objekt, 1,5 m bzw. 2 m vor der Vorderseite)
        if (index == 16 || index == 17 || index == 19 || index == 20)
        {
            WorkStation ws = root.AddComponent<WorkStation>();

            if (index == 19)
            {
                ws.job = StationJob.Hauler;
                ws.stationName = "Traeger";
            }
            else if (index == 20)
            {
                ws.job = StationJob.Miner;
                ws.stationName = "Bergmann";
            }

            GameObject stand = new GameObject("Standpunkt");
            stand.transform.SetParent(root.transform, false);
            stand.transform.localPosition = new Vector3(0f, 0f, b.max.z + 1.2f);
            stand.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            ws.standPoint = stand.transform;
            ws.boiler = root.GetComponent<Boiler>();
        }
        else if (index == 18)
        {
            ReceptionDesk desk = root.AddComponent<ReceptionDesk>();
            GameObject arrive = new GameObject("Ankunftspunkt");
            arrive.transform.SetParent(root.transform, false);
            arrive.transform.localPosition = new Vector3(0f, 0f, b.max.z + 1.5f);
            arrive.transform.localRotation = Quaternion.identity;
            desk.arrivePoint = arrive.transform;
        }

        return root;
    }

    // Setzt einen Port an eine Seite des Modells. h = Hoehe (0 = unten, 1 = oben), lateral = seitliche Verschiebung (-0.5 bis 0.5 der Breite).
    private static void AddPort(GameObject root, Bounds b, string name, PortMedium medium, PortDirection dir, Side side, float h, float lateral, PortCableSize cable = PortCableSize.Normal)
    {
        float y = Mathf.Lerp(b.min.y, b.max.y, h);
        Vector3 pos;
        Vector3 euler;

        switch (side)
        {
            case Side.Left:
                pos = new Vector3(b.min.x, y, b.center.z + lateral * b.size.z);
                euler = new Vector3(0f, -90f, 0f);
                break;
            case Side.Right:
                pos = new Vector3(b.max.x, y, b.center.z + lateral * b.size.z);
                euler = new Vector3(0f, 90f, 0f);
                break;
            case Side.Back:
                pos = new Vector3(b.center.x + lateral * b.size.x, y, b.min.z);
                euler = new Vector3(0f, 180f, 0f);
                break;
            case Side.Front:
                pos = new Vector3(b.center.x + lateral * b.size.x, y, b.max.z);
                euler = Vector3.zero;
                break;
            default:
                pos = new Vector3(b.center.x + lateral * b.size.x, b.max.y, b.center.z);
                euler = new Vector3(-90f, 0f, 0f);
                break;
        }

        GameObject go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        go.transform.localPosition = pos;
        go.transform.localEulerAngles = euler;

        Port port = go.AddComponent<Port>();
        SerializedObject so = new SerializedObject(port);
        so.FindProperty("medium").enumValueIndex = (int)medium;
        so.FindProperty("direction").enumValueIndex = (int)dir;
        so.FindProperty("cableSize").enumValueIndex = (int)cable;
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
#endif