using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// =====================================================================
//  HouseEditorWindow: Der Haus-Editor (Menue: Tools > Factocreative > Haus-Editor).
//  Diese Datei gehoert nach Assets/Editor (Ordner "Editor" anlegen, falls es ihn nicht gibt).
//
//  So arbeitest du:
//   1. "Neu": legt einen Bauplan samt Kit und Material-Set mit Start-Materialien an (oder ziehe einen vorhandenen hinein).
//   2. Waehle oben die Etage und links das Werkzeug:
//        Boden   = Zellen anklicken/ziehen: Boden an/aus
//        Wand / Tuer / Fenster = Zellenkanten anklicken/ziehen (gleiches Stueck nochmal = entfernen)
//        Malen   = Stil (Materialsatz) auf Kanten oder Boeden anwenden
//        Radierer = entfernt Kanten oder Zellen
//        Objekt  = Treppe, Schornstein, Gaube, Balkon, Vordach auf eine Zelle setzen (Richtung waehlbar)
//      Hilfen: "Rechteck fuellen", "Aussenwaende", "Etage kopieren".
//      3D-Bearbeitung: Haken "In der Szene bearbeiten": Dann klickst du direkt in der Scene-Ansicht auf Zellen und
//      Kanten der gewaehlten Etage (Werkzeuge wie oben). Mit Alt + Maus drehst du die Ansicht wie gewohnt.
//   3. Unten: Materialien der Stile bearbeiten oder aus Texturen (Albedo + Normal Map + Shader) neu erzeugen.
//   4. "Vorschau" zeigt das Haus bei (0,0,0) in der Szene (wird nicht gespeichert).
//   5. "Als Prefab speichern" baut das fertige Haus als normales Prefab (mit Meshes).
//  Oben im Raster ist Norden (+Z) = Vorderseite des Hauses (dort die Strasse).
// =====================================================================
public class HouseEditorWindow : EditorWindow
{
    private enum Tool { Boden, Wand, Tuer, Fenster, Objekt, Malen, Radierer, Auswahl }

    private static readonly string[] ToolNames = { "Boden", "Wand", "Tür", "Fenster", "Objekt", "Malen", "Radierer", "Auswahl" };
    private static readonly string[] PropNames = { "Treppe", "Schornstein", "Gaube", "Balkon", "Vordach", "Bett", "Tisch", "Stuhl", "Ofen", "Regal", "Truhe" };
    private static readonly HouseModuleKind[] PropKinds =
    {
        HouseModuleKind.Stairs, HouseModuleKind.Chimney, HouseModuleKind.Dormer, HouseModuleKind.Balcony, HouseModuleKind.Canopy,
        HouseModuleKind.Bed, HouseModuleKind.Table, HouseModuleKind.Chair, HouseModuleKind.Stove, HouseModuleKind.Shelf, HouseModuleKind.Chest
    };
    private static readonly string[] RoomNames = { "Wohnraum", "Küche", "Schlafzimmer" };
    private static readonly string[] DirNames = { "Norden (+Z, vorn)", "Osten (+X)", "Süden (-Z)", "Westen (-X)" };

    private HouseBlueprint bp;
    private Tool tool = Tool.Wand;
    private int floor;
    private int variant;
    private int paintStyle;
    private Vector2 scroll;
    private bool livePreview = true;
    private bool needsRebuild;
    private GameObject preview;
    private int dragMode;   // 0 keiner, 1 hinzufuegen, 2 entfernen
    private int propIndex;
    private int propDir;
    private bool sceneEditing;

    // Auswahl (Bereich), Zwischenablage, Vorlagen
    private bool selActive;
    private int selAx, selAz, selBx, selBz;
    private HouseClip clip;
    private int roomIndex;
    private int templateIndex;
    private bool showLamps;
    private bool hoverValid;
    private Hit hover;

    // Was die Maus gerade trifft: eine Kante und/oder eine Zelle.
    private struct Hit
    {
        public bool edge;
        public int axis, x, z;
        public bool cell;
        public int cx, cz;
    }

    // Material aus Texturen
    private Texture2D texAlbedo;
    private Texture2D texNormal;
    private string shaderName = "Standard";
    private float smoothness = 0.2f;
    private Vector2 tiling = Vector2.one;
    private HouseSurface newSurface = HouseSurface.Wall;

    [MenuItem("Tools/Factocreative/Haus-Editor")]
    public static void Open()
    {
        GetWindow<HouseEditorWindow>("Haus-Editor");
    }

    private int strokeGroup;

    private void OnEnable()
    {
        Undo.undoRedoPerformed += AfterUndoRedo;
        SceneView.duringSceneGui += OnSceneGui;
    }

    private void OnDisable()
    {
        Undo.undoRedoPerformed -= AfterUndoRedo;
        SceneView.duringSceneGui -= OnSceneGui;
        ClearPreview();
    }

    // Nach Rueckgaengig / Wiederholen: Raster und Vorschau neu zeichnen.
    private void AfterUndoRedo()
    {
        if (bp != null)
        {
            floor = Mathf.Clamp(floor, 0, bp.floors - 1);
            paintStyle = Mathf.Clamp(paintStyle, 0, Mathf.Max(0, bp.styles.Count - 1));
            EditorUtility.SetDirty(bp);
        }

        needsRebuild = true;
        Repaint();
    }

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);

        DrawHeader();

        if (bp != null)
        {
            DrawSettings();
            DrawTools();
            DrawGrid();
            DrawActions();
            DrawMaterials();
            DrawOutput();
        }

        EditorGUILayout.EndScrollView();

        RebuildIfNeeded();
    }

    private void RebuildIfNeeded()
    {
        if (needsRebuild && livePreview)
        {
            needsRebuild = false;
            RebuildPreview();
        }
    }

    // ---------- Kopf ----------

    private void DrawHeader()
    {
        EditorGUILayout.Space();
        EditorGUILayout.BeginHorizontal();

        HouseBlueprint chosen = (HouseBlueprint)EditorGUILayout.ObjectField("Bauplan", bp, typeof(HouseBlueprint), false);

        if (chosen != bp)
        {
            bp = chosen;
            floor = 0;
            paintStyle = 0;
            needsRebuild = true;
        }

        if (GUILayout.Button("Neu", GUILayout.Width(50)))
            CreateNew();

        EditorGUILayout.EndHorizontal();

        if (bp == null)
            EditorGUILayout.HelpBox("Wähle einen Bauplan oder lege mit „Neu“ einen an.", MessageType.Info);
    }

    // Legt Bauplan, Kit, Material-Set und Start-Materialien an.
    private void CreateNew()
    {
        string path = EditorUtility.SaveFilePanelInProject("Neues Haus", "NeuesHaus", "asset", "Wohin soll der Bauplan?");

        if (string.IsNullOrEmpty(path))
            return;

        string dir = Path.GetDirectoryName(path);
        string baseName = Path.GetFileNameWithoutExtension(path);

        HouseKit kit = CreateInstance<HouseKit>();
        AssetDatabase.CreateAsset(kit, dir + "/" + baseName + "_Kit.asset");

        HouseMaterialSet set = CreateInstance<HouseMaterialSet>();
        AssetDatabase.CreateAsset(set, dir + "/" + baseName + "_Material.asset");

        MakeStartMaterial(set, HouseSurface.Wall, dir, baseName, new Color(0.85f, 0.80f, 0.70f));
        MakeStartMaterial(set, HouseSurface.Trim, dir, baseName, new Color(0.92f, 0.90f, 0.86f));
        MakeStartMaterial(set, HouseSurface.Roof, dir, baseName, new Color(0.55f, 0.25f, 0.18f));
        MakeStartMaterial(set, HouseSurface.Floor, dir, baseName, new Color(0.50f, 0.38f, 0.26f));
        MakeStartMaterial(set, HouseSurface.Wood, dir, baseName, new Color(0.42f, 0.30f, 0.20f));
        MakeStartMaterial(set, HouseSurface.Glass, dir, baseName, new Color(0.55f, 0.75f, 0.85f));
        MakeStartMaterial(set, HouseSurface.Door, dir, baseName, new Color(0.40f, 0.26f, 0.16f));
        MakeStartMaterial(set, HouseSurface.Stone, dir, baseName, new Color(0.52f, 0.52f, 0.54f));
        EditorUtility.SetDirty(set);

        HouseBlueprint n = CreateInstance<HouseBlueprint>();
        n.kit = kit;
        n.styles.Add(set);
        n.FillFloor(0);
        n.AutoWalls(0, 0);

        // Eine Tuer vorn (mittig) und je ein Fenster an den Seiten.
        int mid = n.width / 2;
        n.SetEdge(0, 0, mid, n.depth, HouseModuleKind.Door, 0, 0);
        n.SetEdge(0, 0, 1, n.depth, HouseModuleKind.Window, 0, 0);
        n.SetEdge(0, 0, n.width - 2, n.depth, HouseModuleKind.Window, 0, 0);

        AssetDatabase.CreateAsset(n, path);
        AssetDatabase.SaveAssets();

        bp = n;
        floor = 0;
        needsRebuild = true;
    }

    private static void MakeStartMaterial(HouseMaterialSet set, HouseSurface surface, string dir, string baseName, Color color)
    {
        Shader sh = Shader.Find("Standard");
        Material m = new Material(sh);
        m.color = color;
        m.SetFloat("_Glossiness", surface == HouseSurface.Glass ? 0.9f : 0.15f);

        // Glas: durchsichtig (Standard-Shader im Modus "Transparent"), leuchtet nicht selbst.
        if (surface == HouseSurface.Glass)
        {
            color.a = 0.25f;
            m.color = color;
            m.SetFloat("_Mode", 3f);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.DisableKeyword("_ALPHATEST_ON");
            m.DisableKeyword("_ALPHABLEND_ON");
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = 3000;
        }

        AssetDatabase.CreateAsset(m, dir + "/" + baseName + "_" + surface + ".mat");
        set.Set(surface, m);
    }

    // ---------- Einstellungen ----------

    private void DrawSettings()
    {
        EditorGUILayout.Space();
        SerializedObject so = new SerializedObject(bp);
        so.Update();

        EditorGUILayout.PropertyField(so.FindProperty("kit"));
        EditorGUILayout.PropertyField(so.FindProperty("width"), new GUIContent("Breite (Zellen)"));
        EditorGUILayout.PropertyField(so.FindProperty("depth"), new GUIContent("Tiefe (Zellen)"));
        EditorGUILayout.PropertyField(so.FindProperty("floors"), new GUIContent("Etagen"));
        EditorGUILayout.PropertyField(so.FindProperty("cornerPosts"), new GUIContent("Eckpfosten"));
        EditorGUILayout.PropertyField(so.FindProperty("plinth"), new GUIContent("Sockel"));

        if (bp.plinth)
            EditorGUILayout.PropertyField(so.FindProperty("plinthHeight"), new GUIContent("Sockelhöhe (m)"));

        EditorGUILayout.PropertyField(so.FindProperty("roofType"), new GUIContent("Dach"));

        if (bp.roofType != HouseRoofType.None && bp.roofType != HouseRoofType.Flat)
            EditorGUILayout.PropertyField(so.FindProperty("roofPitch"), new GUIContent("Dachneigung (°)"));

        if (bp.roofType != HouseRoofType.None)
        {
            EditorGUILayout.PropertyField(so.FindProperty("roofOverhang"), new GUIContent("Dachüberstand (m)"));
            EditorGUILayout.PropertyField(so.FindProperty("roofThickness"), new GUIContent("Dachdicke (m)"));
        }

        EditorGUILayout.PropertyField(so.FindProperty("styles"), new GUIContent("Stile (Materialsätze)"), true);

        if (so.ApplyModifiedProperties())
        {
            floor = Mathf.Clamp(floor, 0, bp.floors - 1);
            paintStyle = Mathf.Clamp(paintStyle, 0, Mathf.Max(0, bp.styles.Count - 1));
            Touch(false);
        }
    }

    // ---------- Werkzeuge ----------

    private void DrawTools()
    {
        // Teile ausserhalb des Rasters bleiben erhalten (nur unsichtbar), bis man sie ausdruecklich entfernt.
        int outside = bp.CountOutside();

        if (outside > 0)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.HelpBox(outside + " Teile liegen außerhalb des Rasters (ausgeblendet). Vergrößerst du das Raster wieder, sind sie zurück.", MessageType.None);

            if (GUILayout.Button("Endgültig entfernen", GUILayout.Width(130)))
            {
                Undo.RecordObject(bp, "Außenliegendes entfernen");
                bp.RemoveOutside();
                Touch(true);
            }

            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.Space();

        string[] floorNames = new string[bp.floors];

        for (int i = 0; i < floorNames.Length; i++)
            floorNames[i] = i == 0 ? "Erdgeschoss" : "Etage " + i;

        floor = Mathf.Clamp(floor, 0, bp.floors - 1);
        floor = GUILayout.Toolbar(floor, floorNames);
        tool = (Tool)GUILayout.Toolbar((int)tool, ToolNames);

        if (tool == Tool.Wand || tool == Tool.Tuer || tool == Tool.Fenster)
        {
            HouseModuleKind kind = tool == Tool.Wand ? HouseModuleKind.Wall : (tool == Tool.Tuer ? HouseModuleKind.Door : HouseModuleKind.Window);
            int count = bp.kit != null ? bp.kit.Of(kind).Count : 0;
            variant = EditorGUILayout.IntField(count > 0 ? "Variante (0 bis " + (count - 1) + ")" : "Variante (Platzhalter, keine Bausteine im Kit)", Mathf.Max(0, variant));
            variant = Mathf.Max(0, variant);
        }

        if (tool == Tool.Objekt)
        {
            propIndex = EditorGUILayout.Popup("Objekt", propIndex, PropNames);
            propDir = EditorGUILayout.Popup("Richtung", propDir, DirNames);

            if (PropKinds[propIndex] == HouseModuleKind.Stairs)
                EditorGUILayout.HelpBox("Die Treppe belegt zwei Zellen in Richtung (Start + nächste Zelle). Über der zweiten Zelle bleibt die Decke offen.", MessageType.None);
            else if (PropKinds[propIndex] == HouseModuleKind.Dormer || PropKinds[propIndex] == HouseModuleKind.Chimney)
                EditorGUILayout.HelpBox("Gaube und Schornstein setzt du auf eine Zelle der obersten Etage; sie wachsen durch das Dach.", MessageType.None);
            else if (HouseBlueprint.IsFurniture(PropKinds[propIndex]))
                EditorGUILayout.HelpBox("Möbel: „Richtung“ ist die Vorderseite. Bett, Regal, Ofen und Truhe stehen mit dem Rücken zur Wand, also zeigt die Richtung von der Wand weg in den Raum.", MessageType.None);
        }

        if (tool == Tool.Auswahl)
            EditorGUILayout.HelpBox("Ziehe mit der Maus (Raster oder 3D) einen Bereich auf. Unten kannst du ihn kopieren, ausschneiden, löschen, einfügen oder möblieren.", MessageType.None);

        sceneEditing = EditorGUILayout.Toggle("In der Szene bearbeiten (3D)", sceneEditing);

        if (tool != Tool.Radierer)
        {
            string[] styleNames = new string[Mathf.Max(1, bp.styles.Count)];

            for (int i = 0; i < styleNames.Length; i++)
                styleNames[i] = "Stil " + i + (i < bp.styles.Count && bp.styles[i] != null ? " (" + bp.styles[i].name + ")" : "");

            paintStyle = Mathf.Clamp(paintStyle, 0, styleNames.Length - 1);
            paintStyle = EditorGUILayout.Popup("Stil beim Setzen / Malen", paintStyle, styleNames);
        }
    }

    // ---------- Raster ----------

    private static Color StyleColor(int style)
    {
        return Color.HSVToRGB((style * 0.17f) % 1f, 0.45f, 0.9f);
    }

    private static readonly string[] DirArrows = { "↑", "→", "↓", "←" };

    private void DrawGrid()
    {
        EditorGUILayout.Space();
        const float cs = 40f;
        const float edgeThick = 8f;
        const float pad = 5f;
        const float margin = 16f;

        Rect area = GUILayoutUtility.GetRect(bp.width * cs + margin * 2f, bp.depth * cs + margin * 2f);
        Vector2 o = new Vector2(area.x + margin, area.y + margin);
        Event e = Event.current;

        // Hintergrund
        EditorGUI.DrawRect(new Rect(area.x, area.y, bp.width * cs + margin * 2f, bp.depth * cs + margin * 2f), new Color(0.17f, 0.17f, 0.18f));

        // Zellen
        GUIStyle centered = new GUIStyle(EditorStyles.boldLabel);
        centered.alignment = TextAnchor.MiddleCenter;
        centered.normal.textColor = Color.black;

        for (int z = 0; z < bp.depth; z++)
        {
            for (int x = 0; x < bp.width; x++)
            {
                Rect r = CellRect(o, cs, x, z);
                Rect inner = new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f);
                HouseCell c = bp.FindCell(floor, x, z);
                Color col = new Color(0.24f, 0.24f, 0.26f);

                if (floor > 0 && bp.HasCell(floor - 1, x, z))
                    col = new Color(0.30f, 0.30f, 0.34f);

                if (c != null)
                    col = Color.Lerp(new Color(0.62f, 0.60f, 0.55f), StyleColor(c.style), c.style == 0 ? 0f : 0.55f);

                // Treppe von unten: Oeffnung in dieser Zelle
                if (bp.IsStairOpening(floor, x, z))
                    col = new Color(0.30f, 0.45f, 0.30f);

                EditorGUI.DrawRect(inner, col);

                HouseProp pr = bp.FindProp(floor, x, z);

                if (pr != null && bp.InRange(pr) && e.type == EventType.Repaint)
                    GUI.Label(inner, PropLetter(pr.kind) + DirArrows[pr.dir], centered);
            }
        }

        // Auswahl
        int sx0, sz0, sx1, sz1;

        if (GetSelection(out sx0, out sz0, out sx1, out sz1))
        {
            Rect a = CellRect(o, cs, sx0, sz0);
            Rect b = CellRect(o, cs, sx1, sz1);
            Rect sel = Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));
            EditorGUI.DrawRect(sel, new Color(1f, 0.85f, 0.2f, 0.22f));
            EditorGUI.DrawRect(new Rect(sel.xMin, sel.yMin, sel.width, 2f), new Color(1f, 0.85f, 0.2f));
            EditorGUI.DrawRect(new Rect(sel.xMin, sel.yMax - 2f, sel.width, 2f), new Color(1f, 0.85f, 0.2f));
            EditorGUI.DrawRect(new Rect(sel.xMin, sel.yMin, 2f, sel.height), new Color(1f, 0.85f, 0.2f));
            EditorGUI.DrawRect(new Rect(sel.xMax - 2f, sel.yMin, 2f, sel.height), new Color(1f, 0.85f, 0.2f));
        }

        // Kanten
        for (int axis = 0; axis < 2; axis++)
        {
            int maxX = axis == 0 ? bp.width - 1 : bp.width;
            int maxZ = axis == 0 ? bp.depth : bp.depth - 1;

            for (int z = 0; z <= maxZ; z++)
            {
                for (int x = 0; x <= maxX; x++)
                {
                    Rect r = EdgeRect(o, cs, edgeThick, pad, axis, x, z);
                    HouseEdge ed = bp.FindEdge(floor, axis, x, z);

                    if (ed == null)
                    {
                        Rect thin = axis == 0
                            ? new Rect(r.x, r.center.y - 1f, r.width, 2f)
                            : new Rect(r.center.x - 1f, r.y, 2f, r.height);
                        EditorGUI.DrawRect(thin, new Color(0.35f, 0.35f, 0.38f));
                        continue;
                    }

                    Color k = ed.kind == HouseModuleKind.Door ? new Color(0.70f, 0.45f, 0.20f)
                            : ed.kind == HouseModuleKind.Window ? new Color(0.45f, 0.75f, 0.95f)
                            : new Color(0.88f, 0.88f, 0.90f);

                    EditorGUI.DrawRect(r, k);

                    if (ed.style != 0)
                    {
                        Rect tag = axis == 0
                            ? new Rect(r.x, r.y + r.height * 0.5f - 1f, r.width, 2f)
                            : new Rect(r.x + r.width * 0.5f - 1f, r.y, 2f, r.height);
                        EditorGUI.DrawRect(tag, StyleColor(ed.style));
                    }
                }
            }
        }

        // Bedienung
        if (e.button == 0 && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && area.Contains(e.mousePosition))
        {
            // Ein Strich (Klick bis Loslassen) ist ein einziger Schritt fuer Rueckgaengig.
            if (e.type == EventType.MouseDown)
            {
                Undo.IncrementCurrentGroup();
                strokeGroup = Undo.GetCurrentGroup();
            }

            Hit h = HitFromGrid(o, cs, edgeThick, pad, e.mousePosition);
            ApplyHit(h, e.type == EventType.MouseDown);
            e.Use();
        }
        else if (e.type == EventType.MouseUp)
        {
            EndStroke();
        }
    }

    private void EndStroke()
    {
        if (strokeGroup > 0)
            Undo.CollapseUndoOperations(strokeGroup);

        strokeGroup = 0;
        dragMode = 0;
    }

    private static string PropLetter(HouseModuleKind k)
    {
        switch (k)
        {
            case HouseModuleKind.Stairs: return "T";
            case HouseModuleKind.Chimney: return "S";
            case HouseModuleKind.Dormer: return "G";
            case HouseModuleKind.Balcony: return "B";
            case HouseModuleKind.Canopy: return "V";
            case HouseModuleKind.Bed: return "Bt";
            case HouseModuleKind.Table: return "Ti";
            case HouseModuleKind.Chair: return "St";
            case HouseModuleKind.Stove: return "Of";
            case HouseModuleKind.Shelf: return "Rg";
            case HouseModuleKind.Chest: return "Tr";
            default: return "?";
        }
    }

    private Rect CellRect(Vector2 o, float cs, int x, int z)
    {
        return new Rect(o.x + x * cs, o.y + (bp.depth - 1 - z) * cs, cs, cs);
    }

    private Rect EdgeRect(Vector2 o, float cs, float t, float pad, int axis, int x, int z)
    {
        if (axis == 0)
            return new Rect(o.x + x * cs + pad, o.y + (bp.depth - z) * cs - t * 0.5f, cs - pad * 2f, t);

        return new Rect(o.x + x * cs - t * 0.5f, o.y + (bp.depth - 1 - z) * cs + pad, t, cs - pad * 2f);
    }

    // Was trifft die Maus im 2D-Raster? Zuerst Kanten (etwas groesser getestet), dazu immer die Zelle darunter.
    private Hit HitFromGrid(Vector2 o, float cs, float t, float pad, Vector2 mouse)
    {
        Hit h = new Hit();

        for (int axis = 0; axis < 2 && !h.edge; axis++)
        {
            int maxX = axis == 0 ? bp.width - 1 : bp.width;
            int maxZ = axis == 0 ? bp.depth : bp.depth - 1;

            for (int z = 0; z <= maxZ && !h.edge; z++)
            {
                for (int x = 0; x <= maxX; x++)
                {
                    Rect r = EdgeRect(o, cs, t, pad, axis, x, z);
                    r.xMin -= 3f; r.xMax += 3f; r.yMin -= 3f; r.yMax += 3f;

                    if (r.Contains(mouse))
                    {
                        h.edge = true; h.axis = axis; h.x = x; h.z = z;
                        break;
                    }
                }
            }
        }

        for (int z = 0; z < bp.depth && !h.cell; z++)
        {
            for (int x = 0; x < bp.width; x++)
            {
                if (CellRect(o, cs, x, z).Contains(mouse))
                {
                    h.cell = true; h.cx = x; h.cz = z;
                    break;
                }
            }
        }

        return h;
    }

    // Was trifft der Mausstrahl in der Scene-Ansicht (Ebene der gewaehlten Etage)?
    private Hit HitFromWorld(Vector3 p)
    {
        Hit h = new Hit();
        Vector3 origin = bp.GridToLocal(0f, 0f);
        float cell = bp.CellSize;
        float gx = (p.x - origin.x) / cell;
        float gz = (p.z - origin.z) / cell;

        // Ausserhalb des Rasters (mit etwas Rand): nichts getroffen
        if (gx < -0.3f || gx > bp.width + 0.3f || gz < -0.3f || gz > bp.depth + 0.3f)
            return h;

        const float tol = 0.2f;
        float rx = Mathf.Round(gx), rz = Mathf.Round(gz);
        float dx = Mathf.Abs(gx - rx), dz = Mathf.Abs(gz - rz);
        int fx = Mathf.FloorToInt(gx), fz = Mathf.FloorToInt(gz);

        // Naeher an einer senkrechten (axis 1) oder waagerechten (axis 0) Rasterlinie?
        if (dx < tol && dx <= dz && fz >= 0 && fz < bp.depth && rx >= 0 && rx <= bp.width)
        {
            h.edge = true; h.axis = 1; h.x = (int)rx; h.z = fz;
        }
        else if (dz < tol && fx >= 0 && fx < bp.width && rz >= 0 && rz <= bp.depth)
        {
            h.edge = true; h.axis = 0; h.x = fx; h.z = (int)rz;
        }

        if (fx >= 0 && fx < bp.width && fz >= 0 && fz < bp.depth)
        {
            h.cell = true; h.cx = fx; h.cz = fz;
        }

        return h;
    }

    // Wendet das gewaehlte Werkzeug auf den Treffer an.
    // Der aufgezogene Auswahlbereich (an das Raster angepasst). false, wenn es keinen gibt.
    private bool GetSelection(out int x0, out int z0, out int x1, out int z1)
    {
        x0 = z0 = x1 = z1 = 0;

        if (!selActive || bp == null)
            return false;

        x0 = Mathf.Clamp(Mathf.Min(selAx, selBx), 0, bp.width - 1);
        x1 = Mathf.Clamp(Mathf.Max(selAx, selBx), 0, bp.width - 1);
        z0 = Mathf.Clamp(Mathf.Min(selAz, selBz), 0, bp.depth - 1);
        z1 = Mathf.Clamp(Mathf.Max(selAz, selBz), 0, bp.depth - 1);
        return true;
    }

    private void ApplyHit(Hit h, bool first)
    {
        if (tool == Tool.Auswahl)
        {
            if (h.cell)
            {
                if (first)
                {
                    selActive = true;
                    selAx = h.cx;
                    selAz = h.cz;
                }

                selBx = h.cx;
                selBz = h.cz;
                Repaint();
                SceneView.RepaintAll();
            }

            return;
        }

        bool edgeTool = tool == Tool.Wand || tool == Tool.Tuer || tool == Tool.Fenster;
        Undo.RecordObject(bp, "Haus bearbeiten");

        if (h.edge && (edgeTool || tool == Tool.Malen || tool == Tool.Radierer))
        {
            HouseEdge ex = bp.FindEdge(floor, h.axis, h.x, h.z);

            if (edgeTool)
            {
                HouseModuleKind kind = tool == Tool.Wand ? HouseModuleKind.Wall : (tool == Tool.Tuer ? HouseModuleKind.Door : HouseModuleKind.Window);

                if (first)
                    dragMode = (ex != null && ex.kind == kind) ? 2 : 1;

                if (dragMode == 2)
                    bp.RemoveEdge(floor, h.axis, h.x, h.z);
                else
                    bp.SetEdge(floor, h.axis, h.x, h.z, kind, variant, paintStyle);
            }
            else if (tool == Tool.Malen)
            {
                if (ex != null)
                    ex.style = paintStyle;
            }
            else
            {
                bp.RemoveEdge(floor, h.axis, h.x, h.z);
            }

            Touch(true);
            return;
        }

        if (!h.cell)
            return;

        HouseCell c = bp.FindCell(floor, h.cx, h.cz);
        HouseProp pr = bp.FindProp(floor, h.cx, h.cz);

        if (tool == Tool.Boden)
        {
            if (first)
                dragMode = (c != null && bp.InRange(c)) ? 2 : 1;

            bp.SetCell(floor, h.cx, h.cz, dragMode == 1, paintStyle);
        }
        else if (tool == Tool.Objekt)
        {
            HouseModuleKind kind = PropKinds[propIndex];

            if (first)
                dragMode = (pr != null && pr.kind == kind && pr.dir == propDir) ? 2 : 1;

            if (dragMode == 2)
                bp.RemoveProp(floor, h.cx, h.cz);
            else
                bp.SetProp(floor, h.cx, h.cz, kind, propDir, variant, paintStyle);
        }
        else if (tool == Tool.Malen)
        {
            if (c != null)
                c.style = paintStyle;

            if (pr != null)
                pr.style = paintStyle;
        }
        else if (tool == Tool.Radierer)
        {
            if (pr != null)
                bp.RemoveProp(floor, h.cx, h.cz);
            else
                bp.SetCell(floor, h.cx, h.cz, false);
        }

        Touch(true);
    }

    // ---------- Bearbeiten in der Scene-Ansicht (3D) ----------

    // Zeigt die Lampenpositionen und ihre Reichweite der Vorschau (gelbe Punkte und Kreise).
    private void DrawLampPreview()
    {
        if (preview == null)
            return;

        HouseLights hl = preview.GetComponent<HouseLights>();

        if (hl == null || hl.lampPositions == null)
            return;

        foreach (Vector3 lp in hl.lampPositions)
        {
            Vector3 w = preview.transform.TransformPoint(lp);
            Handles.color = new Color(1f, 0.85f, 0.3f, 0.9f);
            Handles.DrawSolidDisc(w, Vector3.up, 0.12f);
            Handles.color = new Color(1f, 0.85f, 0.3f, 0.35f);
            Handles.DrawWireDisc(w, Vector3.up, hl.lightRange);
            Handles.DrawWireDisc(w, Vector3.right, hl.lightRange);
        }
    }

    private void OnSceneGui(SceneView sceneView)
    {
        if (bp != null && showLamps && Event.current.type == EventType.Repaint)
            DrawLampPreview();

        if (bp == null || !sceneEditing)
            return;

        Event e = Event.current;
        float y = floor * bp.FloorHeight + 0.03f;

        // Hilfsraster der gewaehlten Etage
        if (e.type == EventType.Repaint)
            DrawSceneGrid(y);

        if (e.type == EventType.Layout)
            HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));

        // Maus auf die Ebene der Etage projizieren
        Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
        Plane plane = new Plane(Vector3.up, new Vector3(0f, y, 0f));
        float dist;
        hoverValid = false;

        if (plane.Raycast(ray, out dist))
        {
            hover = HitFromWorld(ray.GetPoint(dist));
            hoverValid = hover.edge || hover.cell;
        }

        if (e.type == EventType.Repaint && hoverValid)
            DrawSceneHover(y);

        if (e.alt || e.button != 0)
        {
            if (e.type == EventType.MouseMove)
                sceneView.Repaint();

            return;
        }

        if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && hoverValid)
        {
            if (e.type == EventType.MouseDown)
            {
                Undo.IncrementCurrentGroup();
                strokeGroup = Undo.GetCurrentGroup();
            }

            ApplyHit(hover, e.type == EventType.MouseDown);
            e.Use();
            RebuildIfNeeded();
            sceneView.Repaint();
        }
        else if (e.type == EventType.MouseUp)
        {
            EndStroke();
        }
        else if (e.type == EventType.MouseMove)
        {
            sceneView.Repaint();
        }
    }

    private Vector3 GridPoint(float gx, float gz, float y)
    {
        Vector3 p = bp.GridToLocal(gx, gz);
        p.y = y;
        return p;
    }

    private void DrawSceneGrid(float y)
    {
        // Zellen
        for (int z = 0; z < bp.depth; z++)
        {
            for (int x = 0; x < bp.width; x++)
            {
                HouseCell c = bp.FindCell(floor, x, z);
                Color fill = c != null ? new Color(0.9f, 0.85f, 0.7f, 0.22f) : new Color(1f, 1f, 1f, 0.04f);
                Vector3[] quad =
                {
                    GridPoint(x, z, y), GridPoint(x + 1, z, y), GridPoint(x + 1, z + 1, y), GridPoint(x, z + 1, y)
                };

                Handles.DrawSolidRectangleWithOutline(quad, fill, new Color(1f, 1f, 1f, 0.15f));

                HouseProp pr = bp.FindProp(floor, x, z);

                if (pr != null && bp.InRange(pr))
                    Handles.Label(GridPoint(x + 0.5f, z + 0.5f, y + 0.3f), PropLetter(pr.kind) + DirArrows[pr.dir]);
            }
        }

        // Kanten dicker einfaerben
        foreach (HouseEdge ed in bp.edges)
        {
            if (ed.floor != floor || !bp.InRange(ed))
                continue;

            Vector3 a = ed.axis == 0 ? GridPoint(ed.x, ed.z, y) : GridPoint(ed.x, ed.z, y);
            Vector3 b = ed.axis == 0 ? GridPoint(ed.x + 1, ed.z, y) : GridPoint(ed.x, ed.z + 1, y);

            Handles.color = ed.kind == HouseModuleKind.Door ? new Color(0.9f, 0.55f, 0.2f)
                          : ed.kind == HouseModuleKind.Window ? new Color(0.45f, 0.8f, 1f)
                          : new Color(1f, 1f, 1f);
            Handles.DrawAAPolyLine(5f, a, b);
        }

        Handles.color = Color.white;
    }

    private void DrawSceneHover(float y)
    {
        bool edgeTool = tool == Tool.Wand || tool == Tool.Tuer || tool == Tool.Fenster;
        Handles.color = new Color(1f, 0.9f, 0.2f);

        if (hover.edge && (edgeTool || tool == Tool.Malen || tool == Tool.Radierer))
        {
            Vector3 a = GridPoint(hover.x, hover.z, y + 0.02f);
            Vector3 b = hover.axis == 0 ? GridPoint(hover.x + 1, hover.z, y + 0.02f) : GridPoint(hover.x, hover.z + 1, y + 0.02f);
            Handles.DrawAAPolyLine(9f, a, b);
        }
        else if (hover.cell)
        {
            Vector3[] quad =
            {
                GridPoint(hover.cx, hover.cz, y + 0.02f), GridPoint(hover.cx + 1, hover.cz, y + 0.02f),
                GridPoint(hover.cx + 1, hover.cz + 1, y + 0.02f), GridPoint(hover.cx, hover.cz + 1, y + 0.02f)
            };
            Handles.DrawSolidRectangleWithOutline(quad, new Color(1f, 0.9f, 0.2f, 0.25f), new Color(1f, 0.9f, 0.2f));
        }

        Handles.color = Color.white;
    }

    // ---------- Aktionen ----------

    // Bereich zum Arbeiten: die Auswahl, sonst die ganze Etage.
    private void WorkRect(out int x0, out int z0, out int x1, out int z1)
    {
        if (!GetSelection(out x0, out z0, out x1, out z1))
        {
            x0 = 0;
            z0 = 0;
            x1 = bp.width - 1;
            z1 = bp.depth - 1;
        }
    }

    // Kopieren, Einfuegen, Moebel, Spiegeln/Drehen, Vorlagen
    private void DrawEditTools()
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Bereich (Werkzeug „Auswahl“)", EditorStyles.boldLabel);

        int x0, z0, x1, z1;
        bool has = GetSelection(out x0, out z0, out x1, out z1);

        EditorGUILayout.LabelField(has
            ? "Auswahl: " + (x1 - x0 + 1) + " × " + (z1 - z0 + 1) + " Zellen" + (clip != null && !clip.IsEmpty ? "   |   Zwischenablage: " + clip.w + " × " + clip.d : "")
            : "Keine Auswahl (Möblieren gilt dann für die ganze Etage)");

        EditorGUILayout.BeginHorizontal();
        GUI.enabled = has;

        if (GUILayout.Button("Kopieren"))
            clip = bp.CopyRegion(floor, x0, z0, x1, z1);

        if (GUILayout.Button("Ausschneiden"))
        {
            clip = bp.CopyRegion(floor, x0, z0, x1, z1);
            Undo.RecordObject(bp, "Bereich ausschneiden");
            bp.ClearRegion(floor, x0, z0, x1, z1);
            Touch(true);
        }

        if (GUILayout.Button("Löschen"))
        {
            Undo.RecordObject(bp, "Bereich löschen");
            bp.ClearRegion(floor, x0, z0, x1, z1);
            Touch(true);
        }

        if (GUILayout.Button("Auswahl aufheben"))
            selActive = false;

        GUI.enabled = clip != null && !clip.IsEmpty && has;

        if (GUILayout.Button("Einfügen (an Ecke der Auswahl)"))
        {
            Undo.RecordObject(bp, "Bereich einfügen");
            bp.PasteRegion(clip, floor, x0, z0);
            Touch(true);
        }

        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();

        if (clip != null && !clip.IsEmpty)
            EditorGUILayout.HelpBox("Tipp: Wechsle die Etage und füge dort ein, um einen Bereich auf eine andere Etage zu übertragen. Der eingefügte Bereich überschreibt, was dort war.", MessageType.None);

        // Moebel
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Möblieren", EditorStyles.boldLabel);
        EditorGUILayout.BeginHorizontal();
        roomIndex = EditorGUILayout.Popup(roomIndex, RoomNames);

        if (GUILayout.Button("Raum möblieren"))
        {
            int a, b, c, d;
            WorkRect(out a, out b, out c, out d);
            Undo.RecordObject(bp, "Möblieren");
            int n = bp.Furnish(floor, a, b, c, d, (HouseRoomTemplate)roomIndex);
            Touch(true);

            if (n == 0)
                EditorUtility.DisplayDialog("Möblieren", "Es war kein passender Platz frei (Boden und Wände zuerst setzen, Türen bleiben frei).", "OK");
        }

        if (GUILayout.Button("Möbel entfernen"))
        {
            int a, b, c, d;
            WorkRect(out a, out b, out c, out d);
            Undo.RecordObject(bp, "Möbel entfernen");
            bp.RemoveFurniture(floor, a, b, c, d);
            Touch(true);
        }

        EditorGUILayout.EndHorizontal();

        // Spiegeln und Drehen
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Ganzes Haus", EditorStyles.boldLabel);
        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Spiegeln links/rechts"))
        {
            Undo.RecordObject(bp, "Haus spiegeln");
            bp.MirrorX();
            Touch(true);
        }

        if (GUILayout.Button("Spiegeln vorn/hinten"))
        {
            Undo.RecordObject(bp, "Haus spiegeln");
            bp.MirrorZ();
            selActive = false;
            Touch(true);
        }

        if (GUILayout.Button("Drehen 90° ↻"))
        {
            Undo.RecordObject(bp, "Haus drehen");
            bp.RotateRight();
            selActive = false;
            Touch(true);
        }

        EditorGUILayout.EndHorizontal();

        // Vorlagen
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Vorlagen", EditorStyles.boldLabel);
        EditorGUILayout.BeginHorizontal();
        templateIndex = EditorGUILayout.Popup(templateIndex, HouseTemplates.Names);

        if (GUILayout.Button("Vorlage anwenden"))
        {
            if (EditorUtility.DisplayDialog("Vorlage anwenden", "Der aktuelle Plan (Raster, Wände, Objekte, Dach) wird durch die Vorlage „" + HouseTemplates.Names[templateIndex] + "“ ersetzt. Mit Strg+Z kannst du es zurücknehmen.", "Ersetzen", "Abbrechen"))
            {
                Undo.RecordObject(bp, "Vorlage anwenden");
                HouseTemplates.Apply(bp, templateIndex);
                floor = 0;
                selActive = false;
                Touch(true);
            }
        }

        EditorGUILayout.EndHorizontal();

        showLamps = EditorGUILayout.Toggle("Lampen in der Szene anzeigen", showLamps);
        SceneView.RepaintAll();
    }

    private void DrawActions()
    {
        DrawEditTools();
        EditorGUILayout.Space();
        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Rechteck füllen"))
        {
            Undo.RecordObject(bp, "Haus bearbeiten");
            bp.FillFloor(floor);
            Touch(true);
        }

        if (GUILayout.Button("Außenwände"))
        {
            Undo.RecordObject(bp, "Haus bearbeiten");
            bp.AutoWalls(floor, variant);
            Touch(true);
        }

        if (GUILayout.Button("Etage leeren"))
        {
            Undo.RecordObject(bp, "Haus bearbeiten");
            bp.ClearFloor(floor);
            Touch(true);
        }

        GUI.enabled = floor > 0;

        if (GUILayout.Button("Von unten kopieren"))
        {
            Undo.RecordObject(bp, "Haus bearbeiten");
            bp.CopyFloor(floor - 1, floor);
            Touch(true);
        }

        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("↶ Rückgängig (Strg+Z)"))
            Undo.PerformUndo();

        if (GUILayout.Button("↷ Wiederholen (Strg+Y)"))
            Undo.PerformRedo();

        EditorGUILayout.EndHorizontal();
    }

    // ---------- Materialien ----------

    private void DrawMaterials()
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Materialien des gewählten Stils", EditorStyles.boldLabel);

        HouseMaterialSet set = bp.GetSet(paintStyle);

        if (set == null)
        {
            EditorGUILayout.HelpBox("Dieser Bauplan hat noch keinen Stil. Trage oben unter „Stile“ ein Material-Set ein.", MessageType.Warning);
            return;
        }

        foreach (HouseSurface s in System.Enum.GetValues(typeof(HouseSurface)))
        {
            Material cur = set.Get(s);
            Material chosen = (Material)EditorGUILayout.ObjectField(s.ToString(), cur, typeof(Material), false);

            if (chosen != cur)
            {
                Undo.RecordObject(set, "Material ändern");
                set.Set(s, chosen);
                EditorUtility.SetDirty(set);
                Touch(true);
            }
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Material aus Texturen erzeugen", EditorStyles.boldLabel);
        texAlbedo = (Texture2D)EditorGUILayout.ObjectField("Albedo (Farbe)", texAlbedo, typeof(Texture2D), false);
        texNormal = (Texture2D)EditorGUILayout.ObjectField("Normal Map", texNormal, typeof(Texture2D), false);
        shaderName = EditorGUILayout.TextField("Shader", shaderName);
        smoothness = EditorGUILayout.Slider("Glätte", smoothness, 0f, 1f);
        tiling = EditorGUILayout.Vector2Field("Kachelung (pro Meter)", tiling);
        newSurface = (HouseSurface)EditorGUILayout.EnumPopup("Fläche zuweisen", newSurface);

        if (GUILayout.Button("Material erstellen und dem Stil zuweisen"))
            CreateMaterial(set);
    }

    private void CreateMaterial(HouseMaterialSet set)
    {
        Shader sh = Shader.Find(shaderName);

        if (sh == null)
        {
            EditorUtility.DisplayDialog("Shader nicht gefunden", "Der Shader „" + shaderName + "“ existiert nicht. Standard: „Standard“.", "OK");
            return;
        }

        string path = EditorUtility.SaveFilePanelInProject("Neues Material", bp.name + "_" + newSurface + "_Neu", "mat", "Wohin?");

        if (string.IsNullOrEmpty(path))
            return;

        Material m = new Material(sh);

        if (texAlbedo != null)
            m.mainTexture = texAlbedo;

        m.mainTextureScale = tiling;

        if (m.HasProperty("_Glossiness"))
            m.SetFloat("_Glossiness", smoothness);

        if (texNormal != null && m.HasProperty("_BumpMap"))
        {
            // Die Textur muss als Normal Map importiert sein.
            string tp = AssetDatabase.GetAssetPath(texNormal);
            TextureImporter imp = AssetImporter.GetAtPath(tp) as TextureImporter;

            if (imp != null && imp.textureType != TextureImporterType.NormalMap)
            {
                imp.textureType = TextureImporterType.NormalMap;
                imp.SaveAndReimport();
            }

            m.SetTexture("_BumpMap", texNormal);
            m.EnableKeyword("_NORMALMAP");
        }

        AssetDatabase.CreateAsset(m, path);
        Undo.RecordObject(set, "Material zuweisen");
        set.Set(newSurface, m);
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
        Touch(true);
    }

    // ---------- Ausgabe ----------

    private void DrawOutput()
    {
        EditorGUILayout.Space();
        Vector2 fp = bp.FootprintMeters();
        EditorGUILayout.LabelField("Grundfläche: " + fp.x.ToString("0.#") + " x " + fp.y.ToString("0.#") + " m (für den „Footprint“ eines Dorf-Gebäudetyps)");

        livePreview = EditorGUILayout.Toggle("Vorschau live aktualisieren", livePreview);

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Vorschau erneuern"))
            RebuildPreview();

        if (GUILayout.Button("Vorschau entfernen"))
            ClearPreview();

        if (GUILayout.Button("Als Prefab speichern"))
            SavePrefab();

        EditorGUILayout.EndHorizontal();
    }

    // Markiert den Bauplan als geaendert und loest ggf. die Vorschau aus.
    private void Touch(bool rebuild)
    {
        if (bp != null)
            EditorUtility.SetDirty(bp);

        if (rebuild || livePreview)
            needsRebuild = true;

        Repaint();
    }

    private void RebuildPreview()
    {
        ClearPreview();

        if (bp == null)
            return;

        preview = HouseBuilder.Build(bp, null, "HausVorschau");

        foreach (Transform t in preview.GetComponentsInChildren<Transform>(true))
            t.gameObject.hideFlags = HideFlags.DontSave;

        SceneView.RepaintAll();
    }

    private void ClearPreview()
    {
        if (preview == null)
            return;

        // Selbst erzeugte Meshes (Dach) freigeben.
        foreach (MeshFilter mf in preview.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh != null && string.IsNullOrEmpty(AssetDatabase.GetAssetPath(mf.sharedMesh)))
                DestroyImmediate(mf.sharedMesh);
        }

        DestroyImmediate(preview);
        preview = null;
    }

    private void SavePrefab()
    {
        string path = EditorUtility.SaveFilePanelInProject("Haus als Prefab speichern", bp.name, "prefab", "Wohin?");

        if (string.IsNullOrEmpty(path))
            return;

        GameObject root = HouseBuilder.Build(bp, null, Path.GetFileNameWithoutExtension(path));
        HouseInstance info = root.AddComponent<HouseInstance>();
        info.blueprint = bp;
        info.buildAtStart = false;

        // Selbst berechnete Meshes (Dach) als Dateien neben das Prefab legen.
        string basePath = path.Substring(0, path.Length - ".prefab".Length);
        int i = 0;

        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            Mesh m = mf.sharedMesh;

            if (m == null || !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(m)))
                continue;

            AssetDatabase.CreateAsset(m, basePath + "_Mesh" + (i++) + ".asset");

            MeshCollider mc = mf.GetComponent<MeshCollider>();

            if (mc != null)
                mc.sharedMesh = m;
        }

        PrefabUtility.SaveAsPrefabAsset(root, path);
        DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        EditorUtility.DisplayDialog("Gespeichert", "Das Haus wurde als Prefab gespeichert:\n" + path, "OK");
    }
}