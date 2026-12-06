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
//      Hilfen: "Rechteck fuellen", "Aussenwaende", "Etage kopieren".
//   3. Unten: Materialien der Stile bearbeiten oder aus Texturen (Albedo + Normal Map + Shader) neu erzeugen.
//   4. "Vorschau" zeigt das Haus bei (0,0,0) in der Szene (wird nicht gespeichert).
//   5. "Als Prefab speichern" baut das fertige Haus als normales Prefab (mit Meshes).
//  Oben im Raster ist Norden (+Z) = Vorderseite des Hauses (dort die Strasse).
// =====================================================================
public class HouseEditorWindow : EditorWindow
{
    private enum Tool { Boden, Wand, Tuer, Fenster, Malen, Radierer }

    private static readonly string[] ToolNames = { "Boden", "Wand", "Tür", "Fenster", "Malen", "Radierer" };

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

    private void OnDisable()
    {
        ClearPreview();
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
        m.SetFloat("_Glossiness", 0.15f);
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
        EditorGUILayout.PropertyField(so.FindProperty("roofType"), new GUIContent("Dach"));

        if (bp.roofType == HouseRoofType.Gable)
            EditorGUILayout.PropertyField(so.FindProperty("roofPitch"), new GUIContent("Dachneigung (°)"));

        if (bp.roofType != HouseRoofType.None)
        {
            EditorGUILayout.PropertyField(so.FindProperty("roofOverhang"), new GUIContent("Dachüberstand (m)"));
            EditorGUILayout.PropertyField(so.FindProperty("roofThickness"), new GUIContent("Dachdicke (m)"));
        }

        EditorGUILayout.PropertyField(so.FindProperty("styles"), new GUIContent("Stile (Materialsätze)"), true);

        if (so.ApplyModifiedProperties())
        {
            bp.ClampToSize();
            floor = Mathf.Clamp(floor, 0, bp.floors - 1);
            paintStyle = Mathf.Clamp(paintStyle, 0, Mathf.Max(0, bp.styles.Count - 1));
            Touch(false);
        }
    }

    // ---------- Werkzeuge ----------

    private void DrawTools()
    {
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

                EditorGUI.DrawRect(inner, col);
            }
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
            ApplyAt(o, cs, edgeThick, pad, e.mousePosition, e.type == EventType.MouseDown);
            e.Use();
        }
        else if (e.type == EventType.MouseUp)
        {
            dragMode = 0;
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

    // Klick oder Ziehen im Raster: zuerst Kanten (etwas groesser getestet), dann Zellen.
    private void ApplyAt(Vector2 o, float cs, float t, float pad, Vector2 mouse, bool first)
    {
        int hitAxis = -1, hx = 0, hz = 0;

        for (int axis = 0; axis < 2 && hitAxis < 0; axis++)
        {
            int maxX = axis == 0 ? bp.width - 1 : bp.width;
            int maxZ = axis == 0 ? bp.depth : bp.depth - 1;

            for (int z = 0; z <= maxZ && hitAxis < 0; z++)
            {
                for (int x = 0; x <= maxX; x++)
                {
                    Rect r = EdgeRect(o, cs, t, pad, axis, x, z);
                    r.xMin -= 3f; r.xMax += 3f; r.yMin -= 3f; r.yMax += 3f;

                    if (r.Contains(mouse))
                    {
                        hitAxis = axis; hx = x; hz = z;
                        break;
                    }
                }
            }
        }

        bool edgeTool = tool == Tool.Wand || tool == Tool.Tuer || tool == Tool.Fenster;

        Undo.RecordObject(bp, "Haus bearbeiten");

        if (hitAxis >= 0 && (edgeTool || tool == Tool.Malen || tool == Tool.Radierer))
        {
            HouseEdge ex = bp.FindEdge(floor, hitAxis, hx, hz);

            if (edgeTool)
            {
                HouseModuleKind kind = tool == Tool.Wand ? HouseModuleKind.Wall : (tool == Tool.Tuer ? HouseModuleKind.Door : HouseModuleKind.Window);

                if (first)
                    dragMode = (ex != null && ex.kind == kind) ? 2 : 1;

                if (dragMode == 2)
                    bp.RemoveEdge(floor, hitAxis, hx, hz);
                else
                    bp.SetEdge(floor, hitAxis, hx, hz, kind, variant, paintStyle);
            }
            else if (tool == Tool.Malen)
            {
                if (ex != null)
                    ex.style = paintStyle;
            }
            else
            {
                bp.RemoveEdge(floor, hitAxis, hx, hz);
            }

            Touch(true);
            return;
        }

        // Zellen
        for (int z = 0; z < bp.depth; z++)
        {
            for (int x = 0; x < bp.width; x++)
            {
                if (!CellRect(o, cs, x, z).Contains(mouse))
                    continue;

                HouseCell c = bp.FindCell(floor, x, z);

                if (tool == Tool.Boden)
                {
                    if (first)
                        dragMode = c != null ? 2 : 1;

                    bp.SetCell(floor, x, z, dragMode == 1, paintStyle);
                }
                else if (tool == Tool.Malen)
                {
                    if (c != null)
                        c.style = paintStyle;
                }
                else if (tool == Tool.Radierer)
                {
                    bp.SetCell(floor, x, z, false);
                }

                Touch(true);
                return;
            }
        }
    }

    // ---------- Aktionen ----------

    private void DrawActions()
    {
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