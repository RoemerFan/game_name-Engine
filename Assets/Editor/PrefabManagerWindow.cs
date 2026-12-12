#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// =====================================================================
//  Prefab-Manager: Uebersicht ueber alle Maschinen, Gegenstaende und Bauteile des Projekts.
//  Menue: Tools > Factocreative > Prefab-Manager
//
//  - Links: Liste mit Vorschaubild, Typ, Kategorie, Baumenue-Eintrag, Sprachen und Problemen.
//  - Rechts: Details zum gewaehlten Prefab. Hier trägst du Kategorie, Namen (je Sprache), Item-Tags ein,
//    setzt Ports (mit Griffen in der Szene) und "malst" Materialien an.
//  - Die 3D-Modelle selbst entstehen weiterhin ausserhalb von Unity.
//
//  Aenderungen an Kategorie, Namen und Item-Tags werden direkt im Prefab gespeichert.
//  Ports und Anmalen funktionieren im Prefab-Modus (Button "Im Prefab-Modus oeffnen"): Dort siehst du das Modell,
//  kannst mit Strg+Z zuruecknehmen und speicherst mit Strg+S.
// =====================================================================
public class PrefabManagerWindow : EditorWindow
{
    private static readonly string[] KindNames = { "Maschine", "Gegenstand", "Bauteil", "Sonstiges" };
    private static readonly string[] FilterNames = { "Alle", "Maschinen", "Gegenstände", "Bauteile" };

    private List<PrefabInfo> infos = new List<PrefabInfo>();
    private PrefabInfo selected;
    private string selectedPath = "";
    private bool needsScan = true;
    private bool includeOther;
    private bool onlyProblems;
    private int filter;
    private string search = "";
    private Vector2 listScroll;
    private Vector2 detailScroll;
    private int selectedPort = -1;
    private readonly Dictionary<string, string> nameEdits = new Dictionary<string, string>();
    private string nameEditsFor = "";
    private Material replaceFrom;
    private Material replaceTo;
    private Color paintColor = new Color(0.6f, 0.2f, 0.2f);
    private UnityEngine.Object newModel;
    private int templateIndex;
    private string newDisplayName = "";
    private bool newAddToMenu = true;
    private string pendingMenuPath = "";
    private readonly HashSet<string> multi = new HashSet<string>();
    private PrefabInfo lastClicked;
    private int sortMode;
    private bool groupByFolder;
    private bool gridView;
    private int bulkCategory;
    private string bulkMetal = "";
    private Dictionary<string, ConnResult> connResults = new Dictionary<string, ConnResult>();
    private static readonly string[] SortNames = { "Sortieren: Typ", "Sortieren: Name", "Sortieren: Kategorie", "Sortieren: Probleme" };
    private GUIStyle richLabel;
    private GUIStyle boldMini;

    [MenuItem("Tools/Factocreative/Prefab-Manager")]
    public static void Open()
    {
        PrefabManagerWindow w = GetWindow<PrefabManagerWindow>("Prefab-Manager");
        w.minSize = new Vector2(820f, 480f);
        w.Show();
    }

    private void OnEnable()
    {
        SceneView.duringSceneGui += OnSceneGui;
        Undo.undoRedoPerformed += OnUndo;
        needsScan = true;
    }

    private void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGui;
        Undo.undoRedoPerformed -= OnUndo;
    }

    private void OnUndo()
    {
        Repaint();
        SceneView.RepaintAll();
    }

    private void OnFocus()
    {
        needsScan = true;
    }

    private void OnProjectChange()
    {
        needsScan = true;
    }

    // ---------- Scannen ----------

    private void Rescan()
    {
        needsScan = false;
        infos = PrefabScanner.Scan(includeOther);
        selected = null;

        foreach (PrefabInfo i in infos)
        {
            if (i.path == selectedPath)
                selected = i;
        }

        if (selected == null)
            selectedPath = "";

        // Frisch aus einer Vorlage erstellt: gleich ins Baumenue eintragen
        if (!string.IsNullOrEmpty(pendingMenuPath))
        {
            foreach (PrefabInfo i in infos)
            {
                if (i.path == pendingMenuPath)
                    SetInMenu(i, true);
            }

            pendingMenuPath = "";
        }
    }

    private void Select(PrefabInfo info)
    {
        if (info != null && multi.Count == 0)
            multi.Add(info.path);

        selected = info;
        selectedPath = info != null ? info.path : "";
        selectedPort = -1;
        nameEdits.Clear();
        nameEditsFor = "";
    }

    // ---------- Prefab-Modus ----------

    // Der Inhalt des geoeffneten Prefab-Modus, wenn er zum gewaehlten Prefab gehoert; sonst null.
    private GameObject StageRoot()
    {
        PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();

        if (stage == null || selected == null)
            return null;

        return stage.assetPath == selected.path ? stage.prefabContentsRoot : null;
    }

    // Aendert ein Prefab: im Prefab-Modus direkt dort (mit Undo), sonst direkt in der Datei (vorher mit Sicherungskopie).
    private void ModifyInfo(PrefabInfo info, string undoName, Action<GameObject> change)
    {
        if (info == null)
            return;

        PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();

        if (stage != null && stage.assetPath == info.path)
        {
            Undo.IncrementCurrentGroup();
            change(stage.prefabContentsRoot);
            Undo.SetCurrentGroupName(undoName);
            EditorSceneManager.MarkSceneDirty(stage.scene);
        }
        else
        {
            PrefabBackup.Create(info.path);
            GameObject root = PrefabUtility.LoadPrefabContents(info.path);

            try
            {
                change(root);
                PrefabUtility.SaveAsPrefabAsset(root, info.path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        needsScan = true;
        Repaint();
    }

    // ---------- Oberflaeche ----------

    private void OnGUI()
    {
        if (richLabel == null)
        {
            richLabel = new GUIStyle(EditorStyles.label);
            richLabel.richText = true;
            boldMini = new GUIStyle(EditorStyles.miniBoldLabel);
            boldMini.richText = true;
        }

        if (needsScan && Event.current.type == EventType.Layout)
            Rescan();

        DrawToolbar();

        EditorGUILayout.BeginHorizontal();

        EditorGUILayout.BeginVertical(GUILayout.Width(position.width * 0.42f));
        DrawList();
        EditorGUILayout.EndVertical();

        EditorGUILayout.BeginVertical();
        DrawDetails();
        EditorGUILayout.EndVertical();

        EditorGUILayout.EndHorizontal();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        if (GUILayout.Button("Neu scannen", EditorStyles.toolbarButton, GUILayout.Width(90)))
            needsScan = true;

        filter = EditorGUILayout.Popup(filter, FilterNames, EditorStyles.toolbarPopup, GUILayout.Width(100));
        onlyProblems = GUILayout.Toggle(onlyProblems, "Nur mit Problemen", EditorStyles.toolbarButton, GUILayout.Width(130));

        bool oldOther = includeOther;
        includeOther = GUILayout.Toggle(includeOther, "Auch sonstige Prefabs", EditorStyles.toolbarButton, GUILayout.Width(140));

        if (oldOther != includeOther)
            needsScan = true;

        search = GUILayout.TextField(search, EditorStyles.toolbarSearchField, GUILayout.MinWidth(120));
        GUILayout.FlexibleSpace();

        int errors = 0, warnings = 0;

        foreach (PrefabInfo i in infos)
        {
            errors += i.Errors;
            warnings += i.Warnings;
        }

        GUILayout.Label("<color=#e66>" + errors + " Fehler</color>   <color=#eb4>" + warnings + " Hinweise</color>", richLabel);
        EditorGUILayout.EndHorizontal();

        // zweite Zeile: Ansicht und Werkzeuge
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        sortMode = EditorGUILayout.Popup(sortMode, SortNames, EditorStyles.toolbarPopup, GUILayout.Width(150));
        groupByFolder = GUILayout.Toggle(groupByFolder, "Nach Ordner", EditorStyles.toolbarButton, GUILayout.Width(90));
        gridView = GUILayout.Toggle(gridView, "Raster", EditorStyles.toolbarButton, GUILayout.Width(60));
        GUILayout.FlexibleSpace();

        if (GUILayout.Button("Alle Verbindungen testen", EditorStyles.toolbarButton, GUILayout.Width(160)))
        {
            RunConnectionTests(null);
            GUIUtility.ExitGUI();
        }

        if (GUILayout.Button("Regeln", EditorStyles.toolbarButton, GUILayout.Width(60)))
        {
            PrefabRuleSet set = PrefabRuleSet.FindOrCreate();
            Selection.activeObject = set;
            EditorGUIUtility.PingObject(set);
            needsScan = true;
        }

        if (GUILayout.Button("CSV…", EditorStyles.toolbarButton, GUILayout.Width(50)))
        {
            ExportCsv();
            GUIUtility.ExitGUI();
        }

        EditorGUILayout.EndHorizontal();

        foreach (string note in PrefabScanner.GlobalNotes)
            EditorGUILayout.HelpBox(note, MessageType.Warning);
    }

    private bool Passes(PrefabInfo i)
    {
        if (filter == 1 && i.kind != PrefabKind.Machine) return false;
        if (filter == 2 && i.kind != PrefabKind.Item) return false;
        if (filter == 3 && i.kind != PrefabKind.Piece) return false;
        if (onlyProblems && i.problems.Count == 0) return false;

        if (!string.IsNullOrEmpty(search) && i.name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
            return false;

        return true;
    }

    private static string Dot(bool ok, string label)
    {
        return "<color=" + (ok ? "#6c6" : "#e66") + ">" + label + "</color>";
    }

    private static string FolderOf(PrefabInfo i)
    {
        return Path.GetDirectoryName(i.path).Replace('\\', '/');
    }

    // Sichtbare Prefabs in der gewaehlten Sortierung.
    private List<PrefabInfo> Visible()
    {
        List<PrefabInfo> v = new List<PrefabInfo>();

        foreach (PrefabInfo i in infos)
        {
            if (Passes(i))
                v.Add(i);
        }

        v.Sort((a, b) =>
        {
            if (groupByFolder)
            {
                int f = string.Compare(FolderOf(a), FolderOf(b), StringComparison.OrdinalIgnoreCase);

                if (f != 0)
                    return f;
            }

            int c = 0;

            switch (sortMode)
            {
                case 0: c = a.kind.CompareTo(b.kind); break;
                case 2: c = string.Compare(a.category, b.category, StringComparison.OrdinalIgnoreCase); break;
                case 3: c = (b.Errors * 100 + b.Warnings).CompareTo(a.Errors * 100 + a.Warnings); break;
            }

            return c != 0 ? c : string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase);
        });

        return v;
    }

    // Klick auf einen Eintrag: einfach = nur dieser, Strg/Cmd = hinzufuegen/entfernen, Umschalt = Bereich.
    private void HandleClick(Rect r, PrefabInfo i, List<PrefabInfo> vis)
    {
        Event e = Event.current;

        if (e.type != EventType.MouseDown || e.button != 0 || !r.Contains(e.mousePosition))
            return;

        bool ctrl = e.control || e.command;

        if (e.shift && lastClicked != null)
        {
            int a = vis.IndexOf(lastClicked);
            int b = vis.IndexOf(i);

            if (a >= 0 && b >= 0)
            {
                if (!ctrl)
                    multi.Clear();

                for (int k = Mathf.Min(a, b); k <= Mathf.Max(a, b); k++)
                    multi.Add(vis[k].path);
            }
        }
        else if (ctrl)
        {
            if (!multi.Remove(i.path))
                multi.Add(i.path);

            lastClicked = i;
        }
        else
        {
            multi.Clear();
            multi.Add(i.path);
            lastClicked = i;
        }

        Select(i);
        e.Use();
        Repaint();
    }

    private Texture2D IconOf(PrefabInfo i, ref bool loading)
    {
        Texture2D icon = AssetPreview.GetAssetPreview(i.asset);

        if (icon == null)
        {
            if (AssetPreview.IsLoadingAssetPreview(i.asset.GetInstanceID()))
                loading = true;

            icon = AssetPreview.GetMiniThumbnail(i.asset);
        }

        return icon;
    }

    private string Badge(PrefabInfo i)
    {
        int e = i.Errors, w = i.Warnings;

        if (e + w == 0)
            return "<color=#6c6>✔</color>";

        return (e > 0 ? "<color=#e66>" + e + "✖</color> " : "") + (w > 0 ? "<color=#eb4>" + w + "⚠</color>" : "");
    }

    private bool ConnIssue(PrefabInfo i)
    {
        ConnResult c;
        return connResults.TryGetValue(i.path, out c) && c.issues > 0;
    }

    private void DrawList()
    {
        listScroll = EditorGUILayout.BeginScrollView(listScroll);
        bool loading = false;
        List<PrefabInfo> vis = Visible();
        string lastFolder = null;
        float listWidth = position.width * 0.42f - 24f;
        int cols = Mathf.Max(1, Mathf.FloorToInt(listWidth / 112f));
        float cellW = listWidth / cols;
        int col = 0;
        Rect rowRect = new Rect();

        foreach (PrefabInfo i in vis)
        {
            if (groupByFolder)
            {
                string f = FolderOf(i);

                if (f != lastFolder)
                {
                    lastFolder = f;
                    col = 0;
                    GUILayout.Label("📁 " + f, EditorStyles.miniBoldLabel);
                }
            }

            bool isSel = multi.Contains(i.path);
            Rect r;

            if (!gridView)
            {
                r = GUILayoutUtility.GetRect(0f, 46f, GUILayout.ExpandWidth(true));
            }
            else
            {
                if (col == 0)
                    rowRect = GUILayoutUtility.GetRect(0f, 122f, GUILayout.ExpandWidth(true));

                r = new Rect(rowRect.x + col * cellW, rowRect.y, cellW - 4f, 118f);
                col = (col + 1) % cols;
            }

            if (Event.current.type == EventType.Repaint)
            {
                Color bg = isSel ? new Color(0.24f, 0.37f, 0.58f, 0.8f) : new Color(0f, 0f, 0f, 0.12f);
                EditorGUI.DrawRect(new Rect(r.x, r.y + 1f, r.width, r.height - 2f), bg);
            }

            Texture2D icon = IconOf(i, ref loading);

            if (!gridView)
            {
                GUI.DrawTexture(new Rect(r.x + 4f, r.y + 4f, 38f, 38f), icon, ScaleMode.ScaleToFit);
                GUI.Label(new Rect(r.x + 48f, r.y + 2f, r.width - 100f, 18f), i.name, EditorStyles.boldLabel);

                string line2 = KindNames[(int)i.kind] + "  ·  " + i.category + "  ·  " + (i.portCount > 0 ? i.portCount + " Ports" : "keine Ports");
                GUI.Label(new Rect(r.x + 48f, r.y + 18f, r.width - 52f, 16f), line2, EditorStyles.miniLabel);

                string line3 = "";

                if (i.kind == PrefabKind.Machine || i.kind == PrefabKind.Piece)
                {
                    line3 = Dot(i.inMenu, "Menü") + "  ";

                    foreach (string code in LocData.Codes)
                        line3 += Dot(!i.missingLangs.Contains(code), code) + " ";
                }
                else if (i.kind == PrefabKind.Item)
                {
                    line3 = Dot(i.hasItemTag, "Tag") + " " + Dot(i.hasCollectible, "aufhebbar");
                }

                GUI.Label(new Rect(r.x + 48f, r.y + 30f, r.width - 52f, 16f), line3, boldMini);
                GUI.Label(new Rect(r.xMax - 64f, r.y + 2f, 60f, 18f), Badge(i), boldMini);

                if (ConnIssue(i))
                    GUI.Label(new Rect(r.xMax - 64f, r.y + 20f, 60f, 18f), "<color=#e66>⛓✖</color>", boldMini);
            }
            else
            {
                GUI.DrawTexture(new Rect(r.x + (r.width - 72f) * 0.5f, r.y + 4f, 72f, 72f), icon, ScaleMode.ScaleToFit);
                GUI.Label(new Rect(r.x + 2f, r.y + 78f, r.width - 4f, 16f), i.name, EditorStyles.miniBoldLabel);
                GUI.Label(new Rect(r.x + 2f, r.y + 94f, r.width - 4f, 16f), (i.inMenu ? "Menü · " : "") + i.category, EditorStyles.miniLabel);
                GUI.Label(new Rect(r.xMax - 52f, r.y + 2f, 50f, 16f), Badge(i) + (ConnIssue(i) ? " <color=#e66>⛓</color>" : ""), boldMini);
            }

            HandleClick(r, i, vis);
        }

        EditorGUILayout.EndScrollView();

        if (loading)
            Repaint();
    }

    // ---------- Details ----------

    private void DrawDetails()
    {
        detailScroll = EditorGUILayout.BeginScrollView(detailScroll);

        if (multi.Count > 1)
        {
            DrawBulk();
            EditorGUILayout.EndScrollView();
            return;
        }

        if (selected == null)
        {
            EditorGUILayout.HelpBox("Wähle links ein Prefab (Strg/Umschalt für mehrere). Mit „Auch sonstige Prefabs“ siehst du auch Prefabs, die noch nicht als Maschine eingerichtet sind.", MessageType.Info);
            DrawNewFromModel();
            EditorGUILayout.EndScrollView();
            return;
        }

        PrefabInfo info = selected;
        GameObject stage = StageRoot();

        EditorGUILayout.Space();
        EditorGUILayout.LabelField(info.name, EditorStyles.boldLabel);
        EditorGUILayout.LabelField(info.path, EditorStyles.miniLabel);

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Im Projekt zeigen"))
            EditorGUIUtility.PingObject(info.asset);

        if (GUILayout.Button(stage != null ? "Prefab-Modus ist offen" : "Im Prefab-Modus öffnen (Ports, Anmalen)"))
        {
            if (stage == null)
            {
                PrefabBackup.Create(info.path);
                AssetDatabase.OpenAsset(info.asset);
            }
        }

        EditorGUILayout.EndHorizontal();

        if (stage != null)
            EditorGUILayout.HelpBox("Prefab-Modus: Änderungen mit Strg+S speichern, mit Strg+Z zurücknehmen.", MessageType.None);

        DrawProblems(info);
        DrawSetup(info);

        if (info.kind == PrefabKind.Machine || info.kind == PrefabKind.Piece)
            DrawNames(info);

        if (info.kind == PrefabKind.Item || info.hasItemTag)
            DrawItem(info);

        DrawMeasure(info);
        DrawPorts(info, stage);
        DrawConnection(info, stage);
        DrawPaint(info, stage);

        if (info.kind == PrefabKind.Machine)
            DrawSettings(info, stage);

        DrawBackups(info, stage);

        EditorGUILayout.Space();
        DrawNewFromModel();

        EditorGUILayout.EndScrollView();
    }

    private void DrawProblems(PrefabInfo info)
    {
        EditorGUILayout.Space();

        if (info.problems.Count == 0)
        {
            EditorGUILayout.HelpBox("Keine Probleme gefunden.", MessageType.None);
            return;
        }

        foreach (PrefabProblem p in info.problems)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.HelpBox(p.text, p.error ? MessageType.Error : MessageType.Warning);

            if (!string.IsNullOrEmpty(p.fix) && GUILayout.Button("Beheben", GUILayout.Width(70), GUILayout.Height(38)))
            {
                Fix(info, p.fix);
                GUIUtility.ExitGUI();
            }

            EditorGUILayout.EndHorizontal();
        }
    }

    private void Fix(PrefabInfo info, string fix)
    {
        switch (fix)
        {
            case "menu":
                SetInMenu(info, true);
                break;

            case "names":
                string key = PrefabScanner.NameKey(info.name);
                LocData.Row row = LocData.AddRow(key);
                string custom = BuildCategory.DisplayNameOf(info.asset);

                if (!row.values.ContainsKey("de") || string.IsNullOrEmpty(row.values["de"]))
                    row.values["de"] = string.IsNullOrEmpty(custom) ? info.name : custom;

                LocData.Dirty = true;
                LocData.Save();
                AssetDatabase.Refresh();
                needsScan = true;
                break;

            case "pivot":
            case "pivotxz":
                bool onlyY = fix == "pivot";

                ModifyInfo(info, "Pivot setzen", root =>
                {
                    Bounds b;

                    if (!PrefabScanner.RootBounds(root, out b))
                        return;

                    Vector3 delta = onlyY ? new Vector3(0f, -b.min.y, 0f) : new Vector3(-b.center.x, 0f, -b.center.z);

                    // Alle direkten Kinder verschieben (Ports, Collider und Modell wandern mit, der Ursprung bleibt)
                    foreach (Transform child in root.transform)
                    {
                        Undo.RecordObject(child, "Pivot setzen");
                        child.localPosition += delta;
                    }
                });
                break;

            case "boxcollider":
                ModifyInfo(info, "Box-Collider ergänzen", root =>
                {
                    Bounds b;

                    if (!PrefabScanner.RootBounds(root, out b))
                        return;

                    BoxCollider bc = Undo.AddComponent<BoxCollider>(root);
                    bc.center = b.center;
                    bc.size = b.size;
                });
                break;

            case "itemtag":
                ModifyInfo(info, "ItemTag hinzufügen", root =>
                {
                    if (root.GetComponent<ItemTag>() == null)
                        Undo.AddComponent<ItemTag>(root);
                });
                break;
        }
    }

    // ---------- Kategorie und Baumenue ----------

    private void SetInMenu(PrefabInfo info, bool on)
    {
        BuildMenuController c = PrefabScanner.Controller;

        if (c == null)
        {
            EditorUtility.DisplayDialog("Baumenü", "Es gibt keinen BuildMenuController. Öffne die Spielszene und versuche es noch einmal.", "OK");
            return;
        }

        Undo.RecordObject(c, on ? "Zum Baumenü hinzufügen" : "Aus dem Baumenü entfernen");
        List<GameObject> list = new List<GameObject>(c.machinePrefabs ?? new GameObject[0]);

        if (on && !list.Contains(info.asset))
            list.Add(info.asset);

        if (!on)
            list.RemoveAll(g => g == info.asset);

        c.machinePrefabs = list.ToArray();
        EditorUtility.SetDirty(c);

        if (c.gameObject.scene.IsValid() && !EditorApplication.isPlaying)
            EditorSceneManager.MarkSceneDirty(c.gameObject.scene);
        else
            AssetDatabase.SaveAssets();

        needsScan = true;
    }

    private void DrawSetup(PrefabInfo info)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Baumenü und Kategorie", EditorStyles.boldLabel);

        if (info.kind == PrefabKind.Item)
        {
            EditorGUILayout.HelpBox("Gegenstände stehen nicht im Baumenü.", MessageType.None);
            return;
        }

        bool inMenu = EditorGUILayout.Toggle("Im Baumenü", info.inMenu);

        if (inMenu != info.inMenu)
        {
            SetInMenu(info, inMenu);
            GUIUtility.ExitGUI();
        }

        // Kategorie
        List<string> ids = new List<string>(PrefabScanner.CategoryIds);

        if (!ids.Contains(info.category))
            ids.Add(info.category);

        int idx = Mathf.Max(0, ids.IndexOf(info.category));
        int ni = EditorGUILayout.Popup("Kategorie", idx, ids.ToArray());

        if (ni != idx)
        {
            string id = ids[ni];

            ModifyInfo(info, "Kategorie ändern", root =>
            {
                BuildCategory bc = root.GetComponent<BuildCategory>();

                if (bc == null)
                    bc = Undo.AddComponent<BuildCategory>(root);

                Undo.RecordObject(bc, "Kategorie");
                bc.categoryId = id;
            });
        }

        string display = BuildCategory.DisplayNameOf(info.asset);
        EditorGUI.BeginChangeCheck();
        string newDisplay = EditorGUILayout.DelayedTextField(new GUIContent("Anzeigename (Notlösung)", "Wird benutzt, wenn es keinen Sprachschlüssel gibt."), display);

        if (EditorGUI.EndChangeCheck())
        {
            ModifyInfo(info, "Anzeigename ändern", root =>
            {
                BuildCategory bc = root.GetComponent<BuildCategory>();

                if (bc == null)
                    bc = Undo.AddComponent<BuildCategory>(root);

                Undo.RecordObject(bc, "Anzeigename");
                bc.displayName = newDisplay;
            });
        }

        // Nicht als Maschine eingerichtete Prefabs
        if (info.kind == PrefabKind.Other && GUILayout.Button("Als Maschine einrichten (BuildCategory anlegen)"))
        {
            ModifyInfo(info, "Als Maschine einrichten", root =>
            {
                if (root.GetComponent<BuildCategory>() == null)
                {
                    BuildCategory bc = Undo.AddComponent<BuildCategory>(root);
                    bc.categoryId = "other";
                }
            });
        }
    }

    // ---------- Groesse und Pivot ----------

    private void DrawMeasure(PrefabInfo info)
    {
        if (!info.hasBounds)
            return;

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Maße und Pivot", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Größe (B × H × T)", info.size.x.ToString("0.00") + " × " + info.size.y.ToString("0.00") + " × " + info.size.z.ToString("0.00") + " m");
        EditorGUILayout.LabelField("Unterkante über dem Ursprung", info.minY.ToString("0.00") + " m" + (Mathf.Abs(info.minY) <= 0.05f ? "   ✔" : "   (soll 0 sein)"));
        EditorGUILayout.LabelField("Modellmitte (X / Z)", info.center.x.ToString("0.00") + " / " + info.center.z.ToString("0.00") + " m");

        if (info.colliderCover >= 0f)
            EditorGUILayout.LabelField("Collider deckt", Mathf.RoundToInt(info.colliderCover * 100f) + " % des Modellvolumens");

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Unterkante auf den Boden"))
        {
            Fix(info, "pivot");
            GUIUtility.ExitGUI();
        }

        if (GUILayout.Button("Modell in die Mitte (X/Z)"))
        {
            Fix(info, "pivotxz");
            GUIUtility.ExitGUI();
        }

        EditorGUILayout.EndHorizontal();
    }

    // ---------- Einstellungen der Maschinen-Skripte ----------

    private readonly HashSet<int> openComponents = new HashSet<int>();

    // Zeigt die Zahlen aller Skripte der Maschine (wie der Inspector, aber gesammelt an einer Stelle).
    private void DrawSettings(PrefabInfo info, GameObject stage)
    {
        GameObject target = stage != null ? stage : info.asset;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Einstellungen der Skripte", EditorStyles.boldLabel);

        bool anyShown = false;

        foreach (MonoBehaviour mb in target.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (mb == null || mb is Port || mb is BuildCategory || mb is ItemTag || mb is BuildPiece || mb is PlacedMachine)
                continue;

            anyShown = true;
            int id = mb.GetInstanceID();
            bool open = openComponents.Contains(id);
            string title = mb.GetType().Name + (mb.gameObject == target ? "" : "   (" + mb.gameObject.name + ")");
            bool now = EditorGUILayout.Foldout(open, title, true);

            if (now != open)
            {
                if (now) openComponents.Add(id); else openComponents.Remove(id);
            }

            if (!now)
                continue;

            SerializedObject so = new SerializedObject(mb);
            so.Update();
            SerializedProperty it = so.GetIterator();
            bool enter = true;
            EditorGUI.indentLevel++;

            while (it.NextVisible(enter))
            {
                enter = false;

                if (it.propertyPath == "m_Script")
                    continue;

                EditorGUILayout.PropertyField(it, true);
            }

            EditorGUI.indentLevel--;

            if (so.ApplyModifiedProperties())
            {
                EditorUtility.SetDirty(mb);

                if (stage == null)
                    AssetDatabase.SaveAssets();
                else
                    EditorSceneManager.MarkSceneDirty(PrefabStageUtility.GetCurrentPrefabStage().scene);

                needsScan = true;
            }
        }

        if (!anyShown)
            EditorGUILayout.HelpBox("Dieses Prefab hat keine Skripte mit Einstellungen.", MessageType.None);
    }

    // ---------- Sicherungen ----------

    private void DrawBackups(PrefabInfo info, GameObject stage)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Sicherungen", EditorStyles.boldLabel);
        List<string> files = PrefabBackup.List(info.path);

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Jetzt sichern"))
            PrefabBackup.Create(info.path);

        GUI.enabled = files.Count > 0;

        if (GUILayout.Button("Alle Sicherungen löschen") && EditorUtility.DisplayDialog("Sicherungen", "Alle " + files.Count + " Sicherungen von „" + info.name + "“ löschen?", "Löschen", "Abbrechen"))
        {
            PrefabBackup.DeleteAll(info.path);
            GUIUtility.ExitGUI();
        }

        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();

        if (files.Count == 0)
        {
            EditorGUILayout.HelpBox("Noch keine Sicherung. Sie entsteht automatisch vor Änderungen des Managers und beim Öffnen des Prefab-Modus.", MessageType.None);
            return;
        }

        for (int i = 0; i < files.Count && i < 6; i++)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(PrefabBackup.Label(files[i]));

            if (GUILayout.Button("Wiederherstellen", GUILayout.Width(120)))
            {
                if (stage != null)
                {
                    EditorUtility.DisplayDialog("Sicherung", "Schließe zuerst den Prefab-Modus dieses Prefabs.", "OK");
                }
                else if (EditorUtility.DisplayDialog("Sicherung wiederherstellen", "Der Stand vom " + PrefabBackup.Label(files[i]) + " ersetzt das Prefab. Der jetzige Stand wird vorher selbst gesichert.", "Wiederherstellen", "Abbrechen"))
                {
                    PrefabBackup.Restore(info.path, files[i]);
                    needsScan = true;
                    GUIUtility.ExitGUI();
                }
            }

            EditorGUILayout.EndHorizontal();
        }

        if (files.Count > 6)
            EditorGUILayout.LabelField("… und " + (files.Count - 6) + " ältere", EditorStyles.miniLabel);
    }

    // ---------- Verbindungstest und Testaufbau ----------

    private void RunConnectionTests(PrefabInfo only)
    {
        List<PrefabInfo> targets = new List<PrefabInfo>();

        if (only != null)
        {
            targets.Add(only);
        }
        else
        {
            foreach (PrefabInfo i in infos)
            {
                if (i.portCount > 0 && i.kind != PrefabKind.Item)
                    targets.Add(i);
            }
        }

        Dictionary<string, ConnResult> res = PrefabConnectionTest.Run(targets, infos);

        foreach (KeyValuePair<string, ConnResult> kv in res)
            connResults[kv.Key] = kv.Value;

        if (only == null)
        {
            int prefabs = 0, ports = 0;

            foreach (ConnResult c in res.Values)
            {
                if (c.issues > 0)
                {
                    prefabs++;
                    ports += c.issues;
                }
            }

            EditorUtility.DisplayDialog("Verbindungstest", targets.Count + " Prefabs getestet.\n" + (ports == 0 ? "Jeder Port hat mindestens einen passenden Partner." : ports + " Port(s) in " + prefabs + " Prefab(s) haben keinen passenden Partner (in der Liste mit ⛓✖ markiert)."), "OK");
        }

        Repaint();
    }

    private void DrawConnection(PrefabInfo info, GameObject stage)
    {
        if (info.kind == PrefabKind.Item)
            return;

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Test", EditorStyles.boldLabel);

        EditorGUILayout.BeginHorizontal();

        GUI.enabled = info.portCount > 0;

        if (GUILayout.Button("Verbindungstest (Ports)"))
        {
            RunConnectionTests(info);
            GUIUtility.ExitGUI();
        }

        GUI.enabled = stage == null;

        if (GUILayout.Button("In der Szene aufstellen (Test)"))
        {
            PlaceTestObject(info);
            GUIUtility.ExitGUI();
        }

        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();

        ConnResult cr;

        if (connResults.TryGetValue(info.path, out cr))
        {
            foreach (string line in cr.lines)
                EditorGUILayout.HelpBox(line.Substring(2), line.StartsWith("✖") ? MessageType.Warning : MessageType.None);

            if (cr.lines.Count == 0)
                EditorGUILayout.HelpBox("Dieses Prefab hat keine Ports zum Testen.", MessageType.None);
        }
        else
        {
            EditorGUILayout.HelpBox("„Verbindungstest“ prüft mit der echten Spielregel (Port.CanConnect), womit sich jeder Port dieses Prefabs im Projekt verbinden lässt. „Aufstellen“ setzt eine Kopie an die Mitte der Szene-Ansicht (Strg+Z entfernt sie). Wie die Maschine im Spiel läuft, zeigt erst der Play-Modus.", MessageType.None);
        }
    }

    private void PlaceTestObject(PrefabInfo info)
    {
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(info.asset);
        Vector3 pos = Vector3.zero;
        SceneView sv = SceneView.lastActiveSceneView;

        if (sv != null)
        {
            pos = sv.pivot;
            RaycastHit hit;

            if (Physics.Raycast(pos + Vector3.up * 100f, Vector3.down, out hit, 300f))
                pos = hit.point;
        }

        go.transform.position = pos;
        go.name = "TEST_" + info.name;
        Undo.RegisterCreatedObjectUndo(go, "Test-Objekt aufstellen");
        Selection.activeGameObject = go;
    }

    // ---------- Sammelbearbeitung ----------

    private void DrawBulk()
    {
        List<PrefabInfo> sel = new List<PrefabInfo>();

        foreach (PrefabInfo i in infos)
        {
            if (multi.Contains(i.path))
                sel.Add(i);
        }

        int placeable = 0, items = 0;

        foreach (PrefabInfo i in sel)
        {
            if (i.kind == PrefabKind.Item) items++; else placeable++;
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField(sel.Count + " Prefabs gewählt  (" + placeable + " Maschinen/Bauteile, " + items + " Gegenstände)", EditorStyles.boldLabel);

        if (GUILayout.Button("Auswahl aufheben"))
        {
            multi.Clear();

            if (selected != null)
                multi.Add(selected.path);
        }

        // Kategorie
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Kategorie und Baumenü", EditorStyles.boldLabel);
        string[] ids = PrefabScanner.CategoryIds.ToArray();
        bulkCategory = Mathf.Clamp(bulkCategory, 0, ids.Length - 1);
        EditorGUILayout.BeginHorizontal();
        bulkCategory = EditorGUILayout.Popup("Kategorie", bulkCategory, ids);

        if (GUILayout.Button("Setzen", GUILayout.Width(70)) && Confirm("Kategorie „" + ids[bulkCategory] + "“ für " + placeable + " Prefabs setzen?"))
        {
            string id = ids[bulkCategory];

            foreach (PrefabInfo i in sel)
            {
                if (i.kind == PrefabKind.Item)
                    continue;

                ModifyInfo(i, "Kategorie ändern", root =>
                {
                    BuildCategory bc = root.GetComponent<BuildCategory>();

                    if (bc == null)
                        bc = Undo.AddComponent<BuildCategory>(root);

                    bc.categoryId = id;
                });
            }

            GUIUtility.ExitGUI();
        }

        EditorGUILayout.EndHorizontal();
        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Ins Baumenü eintragen") && Confirm(placeable + " Prefabs ins Baumenü eintragen?"))
        {
            foreach (PrefabInfo i in sel)
            {
                if (i.kind != PrefabKind.Item)
                    SetInMenu(i, true);
            }

            GUIUtility.ExitGUI();
        }

        if (GUILayout.Button("Aus dem Baumenü entfernen") && Confirm(placeable + " Prefabs aus dem Baumenü entfernen?"))
        {
            foreach (PrefabInfo i in sel)
            {
                if (i.kind != PrefabKind.Item)
                    SetInMenu(i, false);
            }

            GUIUtility.ExitGUI();
        }

        EditorGUILayout.EndHorizontal();

        // Namen
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Namen", EditorStyles.boldLabel);

        if (GUILayout.Button("Fehlende deutsche Namen anlegen (Prefab-Name bzw. Anzeigename)") && Confirm("Für alle gewählten Maschinen/Bauteile ohne deutschen Namen einen Eintrag anlegen?"))
        {
            foreach (PrefabInfo i in sel)
            {
                if (i.kind == PrefabKind.Item || !i.missingLangs.Contains("de"))
                    continue;

                LocData.Row row = LocData.AddRow(PrefabScanner.NameKey(i.name));
                string custom = BuildCategory.DisplayNameOf(i.asset);
                row.values["de"] = string.IsNullOrEmpty(custom) ? i.name : custom;
            }

            LocData.Dirty = true;
            LocData.Save();
            AssetDatabase.Refresh();
            needsScan = true;
            GUIUtility.ExitGUI();
        }

        // Metall
        if (items > 0)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Gegenstände", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            bulkMetal = DrawMetalField(bulkMetal);

            if (GUILayout.Button("Metall setzen", GUILayout.Width(100)) && Confirm("Metall „" + bulkMetal + "“ für alle gewählten Gegenstände mit ItemTag setzen?"))
            {
                string metal = bulkMetal;

                foreach (PrefabInfo i in sel)
                {
                    if (i.kind != PrefabKind.Item || !i.hasItemTag)
                        continue;

                    ModifyInfo(i, "Metall setzen", root =>
                    {
                        ItemTag t = root.GetComponentInChildren<ItemTag>(true);

                        if (t != null)
                            t.metal = metal;
                    });
                }

                GUIUtility.ExitGUI();
            }

            EditorGUILayout.EndHorizontal();
        }

        // Alle Schnellreparaturen
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Probleme", EditorStyles.boldLabel);
        int fixable = 0;

        foreach (PrefabInfo i in sel)
        {
            foreach (PrefabProblem p in i.problems)
            {
                if (BulkFixes.Contains(p.fix))
                    fixable++;
            }
        }

        GUI.enabled = fixable > 0;

        if (GUILayout.Button("Alle Schnellreparaturen ausführen (" + fixable + ")") && Confirm(fixable + " Probleme automatisch beheben (Baumenü, Namen, ItemTag, Pivot am Boden, Box-Collider)? Vorher wird jedes Prefab gesichert."))
        {
            foreach (PrefabInfo i in sel)
            {
                HashSet<string> done = new HashSet<string>();

                foreach (PrefabProblem p in new List<PrefabProblem>(i.problems))
                {
                    if (BulkFixes.Contains(p.fix) && done.Add(p.fix))
                        Fix(i, p.fix);
                }
            }

            GUIUtility.ExitGUI();
        }

        GUI.enabled = true;
        EditorGUILayout.HelpBox("Alle Änderungen sichern das Prefab vorher (siehe „Sicherungen“ beim einzelnen Prefab).", MessageType.None);
    }

    // Schnellreparaturen, die ohne Rueckfrage fuer viele Prefabs gleichzeitig laufen duerfen.
    private static readonly HashSet<string> BulkFixes = new HashSet<string> { "menu", "names", "itemtag", "pivot", "boxcollider" };

    private static bool Confirm(string text)
    {
        return EditorUtility.DisplayDialog("Sammelbearbeitung", text, "Ja", "Abbrechen");
    }

    // ---------- CSV ----------

    private static string Csv(string v)
    {
        v = v ?? "";
        return "\"" + v.Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\"";
    }

    private void ExportCsv()
    {
        string path = EditorUtility.SaveFilePanel("Liste exportieren", "", "prefabs.csv", "csv");

        if (string.IsNullOrEmpty(path))
            return;

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("Name;Typ;Kategorie;Baumenue;Ports;Fehlende Sprachen;Groesse (m);Fehler;Hinweise;Probleme;Pfad");

        foreach (PrefabInfo i in Visible())
        {
            List<string> texts = new List<string>();

            foreach (PrefabProblem p in i.problems)
                texts.Add((p.error ? "FEHLER: " : "") + p.text);

            string size = i.hasBounds ? i.size.x.ToString("0.00") + " x " + i.size.y.ToString("0.00") + " x " + i.size.z.ToString("0.00") : "";

            sb.AppendLine(string.Join(";", new[]
            {
                Csv(i.name), Csv(KindNames[(int)i.kind]), Csv(i.category), Csv(i.inMenu ? "ja" : "nein"), Csv(i.portText),
                Csv(string.Join(",", i.missingLangs.ToArray())), Csv(size), i.Errors.ToString(), i.Warnings.ToString(),
                Csv(string.Join(" | ", texts.ToArray())), Csv(i.path)
            }));
        }

        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        EditorUtility.RevealInFinder(path);
    }

    // ---------- Namen in den Sprachdateien ----------

    private void DrawNames(PrefabInfo info)
    {
        EditorGUILayout.Space();
        string key = PrefabScanner.NameKey(info.name);
        EditorGUILayout.LabelField("Name in den Sprachen   (" + key + ")", EditorStyles.boldLabel);

        if (nameEditsFor != info.path)
        {
            nameEdits.Clear();
            nameEditsFor = info.path;
            LocData.Row r = LocData.Find(key);

            foreach (string code in LocData.Codes)
            {
                string v = "";

                if (r != null)
                    r.values.TryGetValue(code, out v);

                nameEdits[code] = v ?? "";
            }
        }

        for (int i = 0; i < LocData.Codes.Count; i++)
        {
            string code = LocData.Codes[i];
            string label = code + (i < LocData.Names.Count ? " (" + LocData.Names[i] + ")" : "");
            string cur = nameEdits.ContainsKey(code) ? nameEdits[code] : "";
            string val = EditorGUILayout.TextField(label, cur);
            nameEdits[code] = val;
        }

        if (GUILayout.Button("Namen speichern"))
        {
            LocData.Row r = LocData.AddRow(key);

            foreach (KeyValuePair<string, string> kv in nameEdits)
                r.values[kv.Key] = kv.Value;

            LocData.Dirty = true;
            LocData.Save();
            AssetDatabase.Refresh();
            needsScan = true;
        }
    }

    // ---------- Gegenstand ----------

    private void DrawItem(PrefabInfo info)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Gegenstand (ItemTag)", EditorStyles.boldLabel);

        ItemTag tag = info.asset.GetComponentInChildren<ItemTag>(true);

        if (tag == null)
        {
            if (GUILayout.Button("ItemTag hinzufügen"))
                Fix(info, "itemtag");

            return;
        }

        EditorGUI.BeginChangeCheck();
        ItemKind kind = (ItemKind)EditorGUILayout.EnumPopup("Art", tag.kind);
        string metal = DrawMetalField(tag.metal);
        float mass = EditorGUILayout.DelayedFloatField("Masse (kg)", tag.massKg);

        if (EditorGUI.EndChangeCheck())
        {
            ModifyInfo(info, "ItemTag ändern", root =>
            {
                ItemTag t = root.GetComponentInChildren<ItemTag>(true);

                if (t == null)
                    return;

                Undo.RecordObject(t, "ItemTag");
                t.kind = kind;
                t.metal = metal;
                t.massKg = mass;
            });
        }

        if (!info.hasCollectible)
            EditorGUILayout.HelpBox("Zum Aufheben braucht der Gegenstand zusätzlich das Skript „CollectibleCoal“ (am besten eine Kopie des CoalChunk-Prefabs mit anderem Modell).", MessageType.None);
    }

    // Metall: Auswahlliste aus der MetalRegistry (Kennwort wie "Iron"); ohne Registry ein Textfeld.
    private static string DrawMetalField(string current)
    {
        GUIContent label = new GUIContent("Metall", "Kennwort aus der MetalRegistry (z. B. Iron). Gilt für Erz, Barren, Blech und Stab. Leer = Eisen (bei Erz).");

        if (PrefabScanner.MetalIds.Count == 0)
            return EditorGUILayout.DelayedTextField(label, current);

        List<string> labels = new List<string>();
        List<string> values = new List<string>();
        labels.Add("(keins / Standard)");
        values.Add("");

        for (int i = 0; i < PrefabScanner.MetalIds.Count; i++)
        {
            labels.Add(PrefabScanner.MetalNames[i]);
            values.Add(PrefabScanner.MetalIds[i]);
        }

        if (!string.IsNullOrEmpty(current) && !values.Contains(current))
        {
            labels.Add(current + "  (unbekannt!)");
            values.Add(current);
        }

        int idx = Mathf.Max(0, values.IndexOf(current ?? ""));
        int ni = EditorGUILayout.Popup(label, idx, labels.ToArray());
        return values[ni];
    }

    // ---------- Ports ----------

    private void DrawPorts(PrefabInfo info, GameObject stage)
    {
        if (info.kind == PrefabKind.Item)
            return;

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Ports (Anschlüsse)", EditorStyles.boldLabel);

        if (stage == null)
        {
            EditorGUILayout.HelpBox(info.portCount == 0 ? "Keine Ports." : info.portCount + " Ports: " + info.portText + ".\nZum Bearbeiten und Setzen mit Griffen: „Im Prefab-Modus öffnen“.", MessageType.None);
            return;
        }

        Port[] ports = stage.GetComponentsInChildren<Port>(true);

        if (ports.Length == 0)
            EditorGUILayout.HelpBox("Noch keine Ports. Mit „Port hinzufügen“ setzt du einen in die Mitte; ziehe ihn dann in der Szene an die richtige Stelle. Die blaue Z-Achse zeigt in die Richtung, in die die Leitung abgeht.", MessageType.None);

        for (int i = 0; i < ports.Length; i++)
        {
            Port p = ports[i];
            bool sel = i == selectedPort;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();

            Color old = GUI.color;
            GUI.color = PrefabScanner.MediumColor(p.RawMedium);
            GUILayout.Label("●", GUILayout.Width(16));
            GUI.color = old;

            EditorGUI.BeginChangeCheck();
            string newName = EditorGUILayout.DelayedTextField(p.name);

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(p.gameObject, "Port umbenennen");
                p.gameObject.name = newName;
            }

            if (GUILayout.Button(sel ? "▼ gewählt" : "Wählen", GUILayout.Width(80)))
            {
                selectedPort = sel ? -1 : i;
                Selection.activeGameObject = selectedPort >= 0 ? p.gameObject : null;
                SceneView.RepaintAll();
            }

            if (GUILayout.Button("Kopie", GUILayout.Width(50)))
            {
                GameObject copy = (GameObject)Instantiate(p.gameObject, p.transform.parent);
                copy.name = p.name + "_2";
                Undo.RegisterCreatedObjectUndo(copy, "Port kopieren");
                copy.transform.localPosition += Vector3.up * 0.2f;
                selectedPort = ports.Length;
                GUIUtility.ExitGUI();
            }

            if (GUILayout.Button("✖", GUILayout.Width(28)))
            {
                Undo.DestroyObjectImmediate(p.gameObject);
                selectedPort = -1;
                GUIUtility.ExitGUI();
            }

            EditorGUILayout.EndHorizontal();

            SerializedObject so = new SerializedObject(p);
            so.Update();
            SerializedProperty medium = so.FindProperty("medium");
            EditorGUILayout.PropertyField(medium, new GUIContent("Stoff"));

            if (p.RawMedium != PortMedium.Power)
                EditorGUILayout.PropertyField(so.FindProperty("direction"), new GUIContent("Richtung"));
            else
                EditorGUILayout.PropertyField(so.FindProperty("cableSize"), new GUIContent("Kabelstärke"));

            if (sel)
            {
                EditorGUILayout.PropertyField(so.FindProperty("maxFlowPerSecond"), new GUIContent("Max. Durchfluss / s"));

                if (p.RawMedium == PortMedium.Power)
                {
                    EditorGUILayout.PropertyField(so.FindProperty("plugScale"), new GUIContent("Steckergröße"));
                    EditorGUILayout.PropertyField(so.FindProperty("plugOffset"), new GUIContent("Stecker verschieben"));
                    EditorGUILayout.PropertyField(so.FindProperty("hidePlugVisual"), new GUIContent("Stecker ausblenden"));
                }

                EditorGUI.BeginChangeCheck();
                Vector3 pos = EditorGUILayout.Vector3Field("Position (lokal)", p.transform.localPosition);
                Vector3 rot = EditorGUILayout.Vector3Field("Drehung (lokal)", p.transform.localEulerAngles);

                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(p.transform, "Port bewegen");
                    p.transform.localPosition = pos;
                    p.transform.localEulerAngles = rot;
                }
            }

            if (so.ApplyModifiedProperties())
                SceneView.RepaintAll();

            EditorGUILayout.EndVertical();
        }

        if (GUILayout.Button("Port hinzufügen"))
        {
            GameObject go = new GameObject("Port_" + (ports.Length + 1));
            Undo.RegisterCreatedObjectUndo(go, "Port hinzufügen");
            go.transform.SetParent(stage.transform, false);
            go.transform.localPosition = new Vector3(0f, 1f, 0f);
            Undo.AddComponent<Port>(go);
            selectedPort = ports.Length;
            Selection.activeGameObject = go;
            EditorSceneManager.MarkSceneDirty(PrefabStageUtility.GetCurrentPrefabStage().scene);
            GUIUtility.ExitGUI();
        }
    }

    // Griffe in der Szene: Pfeile fuer alle Ports, Verschieben/Drehen fuer den gewaehlten.
    private void OnSceneGui(SceneView view)
    {
        GameObject stage = StageRoot();

        if (stage == null)
            return;

        Port[] ports = stage.GetComponentsInChildren<Port>(true);

        for (int i = 0; i < ports.Length; i++)
        {
            Port p = ports[i];
            Transform t = p.transform;
            Handles.color = PrefabScanner.MediumColor(p.RawMedium);
            float size = HandleUtility.GetHandleSize(t.position);

            Handles.ArrowHandleCap(0, t.position, Quaternion.LookRotation(t.forward, t.up), size * 0.5f, EventType.Repaint);
            Handles.Label(t.position + Vector3.up * size * 0.15f, p.name + " (" + PrefabScanner.MediumName(p.RawMedium) + ")");

            if (i != selectedPort && Handles.Button(t.position, Quaternion.identity, size * 0.08f, size * 0.12f, Handles.SphereHandleCap))
            {
                selectedPort = i;
                Selection.activeGameObject = p.gameObject;
                Repaint();
            }
        }

        if (selectedPort >= 0 && selectedPort < ports.Length)
        {
            Transform t = ports[selectedPort].transform;
            Vector3 pos = t.position;
            Quaternion rot = t.rotation;

            EditorGUI.BeginChangeCheck();
            Handles.TransformHandle(ref pos, ref rot);

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(t, "Port bewegen");
                t.SetPositionAndRotation(pos, rot);
                Repaint();
            }
        }
    }

    // ---------- Anmalen (Materialien) ----------

    private void DrawPaint(PrefabInfo info, GameObject stage)
    {
        if (info.kind == PrefabKind.Item && stage == null)
            return;

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Anmalen (Materialien)", EditorStyles.boldLabel);

        if (stage == null)
        {
            EditorGUILayout.HelpBox("Zum Anmalen: „Im Prefab-Modus öffnen“.", MessageType.None);
            return;
        }

        Renderer[] renderers = stage.GetComponentsInChildren<Renderer>(true);

        foreach (Renderer r in renderers)
        {
            if (r is ParticleSystemRenderer)
                continue;

            Material[] mats = r.sharedMaterials;
            EditorGUILayout.LabelField(r.name, EditorStyles.miniBoldLabel);

            for (int s = 0; s < mats.Length; s++)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUI.BeginChangeCheck();
                Material nm = (Material)EditorGUILayout.ObjectField("   Platz " + s, mats[s], typeof(Material), false);

                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(r, "Material ändern");
                    Material[] copy = r.sharedMaterials;
                    copy[s] = nm;
                    r.sharedMaterials = copy;
                }

                GUI.enabled = mats[s] != null;

                if (GUILayout.Button("Eigene Farbe", GUILayout.Width(90)))
                {
                    Material made = MakeColoredCopy(mats[s], info);

                    if (made != null)
                    {
                        Undo.RecordObject(r, "Material ändern");
                        Material[] copy = r.sharedMaterials;
                        copy[s] = made;
                        r.sharedMaterials = copy;
                    }
                }

                GUI.enabled = true;
                EditorGUILayout.EndHorizontal();
            }
        }

        EditorGUILayout.Space();
        paintColor = EditorGUILayout.ColorField(new GUIContent("Farbe für „Eigene Farbe“", "Legt eine Kopie des Materials mit dieser Farbe an und setzt sie auf den Platz."), paintColor);

        EditorGUILayout.LabelField("Material überall ersetzen", EditorStyles.miniBoldLabel);
        EditorGUILayout.BeginHorizontal();
        replaceFrom = (Material)EditorGUILayout.ObjectField(replaceFrom, typeof(Material), false);
        GUILayout.Label("→", GUILayout.Width(18));
        replaceTo = (Material)EditorGUILayout.ObjectField(replaceTo, typeof(Material), false);

        GUI.enabled = replaceFrom != null && replaceTo != null;

        if (GUILayout.Button("Ersetzen", GUILayout.Width(70)))
        {
            foreach (Renderer r in renderers)
            {
                Material[] copy = r.sharedMaterials;
                bool changed = false;

                for (int s = 0; s < copy.Length; s++)
                {
                    if (copy[s] == replaceFrom)
                    {
                        copy[s] = replaceTo;
                        changed = true;
                    }
                }

                if (changed)
                {
                    Undo.RecordObject(r, "Material ersetzen");
                    r.sharedMaterials = copy;
                }
            }
        }

        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();
    }

    // Kopie des Materials mit der gewaehlten Farbe als Datei neben dem Prefab (Ordner "Materialien").
    private Material MakeColoredCopy(Material source, PrefabInfo info)
    {
        string dir = Path.Combine(Path.GetDirectoryName(info.path), "Materialien").Replace('\\', '/');

        if (!AssetDatabase.IsValidFolder(dir))
            AssetDatabase.CreateFolder(Path.GetDirectoryName(info.path).Replace('\\', '/'), "Materialien");

        string colorName = ColorUtility.ToHtmlStringRGB(paintColor);
        string path = AssetDatabase.GenerateUniqueAssetPath(dir + "/" + info.name + "_" + colorName + ".mat");

        Material copy = new Material(source);
        copy.name = Path.GetFileNameWithoutExtension(path);

        if (copy.HasProperty("_BaseColor"))
            copy.SetColor("_BaseColor", paintColor);

        if (copy.HasProperty("_Color"))
            copy.SetColor("_Color", paintColor);

        AssetDatabase.CreateAsset(copy, path);
        AssetDatabase.SaveAssets();
        return copy;
    }

    // ---------- Neues Prefab aus einer Vorlage ----------

    private void DrawNewFromModel()
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Neues Prefab aus Vorlage", EditorStyles.boldLabel);
        templateIndex = EditorGUILayout.Popup("Vorlage", templateIndex, PrefabTemplates.Names);
        EditorGUILayout.HelpBox(PrefabTemplates.Descriptions[templateIndex], MessageType.None);
        newModel = EditorGUILayout.ObjectField("Modell (z. B. .fbx, leer = Platzhalter)", newModel, typeof(GameObject), false);

        bool item = PrefabTemplates.IsItem(templateIndex);

        if (!item)
        {
            newDisplayName = EditorGUILayout.TextField(new GUIContent("Anzeigename (Deutsch)", "Legt den Sprachschlüssel machine.<Name> mit diesem Text an."), newDisplayName);
            newAddToMenu = EditorGUILayout.Toggle("Gleich ins Baumenü eintragen", newAddToMenu);
        }

        if (GUILayout.Button("Prefab erstellen"))
        {
            string defaultName = newModel != null ? newModel.name : PrefabTemplates.Names[templateIndex].Replace(" ", "").Replace(":", "").Replace("(", "").Replace(")", "");
            string path = EditorUtility.SaveFilePanelInProject("Neues Prefab", defaultName, "prefab", "Wohin?");

            if (!string.IsNullOrEmpty(path))
                CreateFromTemplate(path, item);
        }
    }

    private void CreateFromTemplate(string path, bool item)
    {
        string pname = Path.GetFileNameWithoutExtension(path);

        // Kategorien kennen (fuer die Vorlage), auch wenn noch nicht gescannt wurde
        if (PrefabScanner.CategoryIds.Count == 0)
            Rescan();

        GameObject root = PrefabTemplates.Build(templateIndex, (GameObject)newModel, pname);
        PrefabUtility.SaveAsPrefabAsset(root, path);
        DestroyImmediate(root);

        if (!item && !string.IsNullOrEmpty(newDisplayName))
        {
            LocData.Row row = LocData.AddRow(PrefabScanner.NameKey(pname));
            row.values["de"] = newDisplayName;
            LocData.Dirty = true;
            LocData.Save();
        }

        AssetDatabase.Refresh();

        if (!item && newAddToMenu)
            pendingMenuPath = path;

        includeOther = true;
        selectedPath = path;
        needsScan = true;
        EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<GameObject>(path));
    }
}
#endif