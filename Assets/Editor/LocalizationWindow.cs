#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Datenzugriff auf die Textdateien (nur im Editor). Liest und schreibt dieselben Dateien wie das Spiel:
//   Assets/Resources/Localization/<sprache>.txt  (Format: schluessel=Text)
// Beschreibungen ("Notizen") stehen in Assets/Editor/LocalizationNotes.txt und gehen nicht ins Spiel.
public static class LocData
{
    public class Row
    {
        public string key;
        public string notes = "";
        public Dictionary<string, string> values = new Dictionary<string, string>();
    }

    public static readonly List<string> Codes = new List<string>();
    public static readonly List<string> Names = new List<string>();
    public static readonly List<Row> Rows = new List<Row>();
    public static bool Dirty;

    private static readonly Dictionary<string, Row> byKey = new Dictionary<string, Row>();
    private static readonly HashSet<string> removed = new HashSet<string>();
    private static bool loaded;
    private static DateTime lastWrite;

    public static string Folder { get { return Path.Combine(Application.dataPath, "Resources/Localization"); } }
    public static string NotesPath { get { return Path.Combine(Application.dataPath, "Editor/LocalizationNotes.txt"); } }

    private static string FileOf(string code) { return Path.Combine(Folder, code + ".txt"); }

    // Laedt neu, wenn noetig (Dateien wurden ausserhalb geaendert). Ungespeicherte Aenderungen bleiben unberuehrt.
    public static void EnsureFresh()
    {
        if (Dirty)
            return;

        DateTime now = File.Exists(FileOf("de")) ? File.GetLastWriteTime(FileOf("de")) : DateTime.MinValue;

        if (!loaded || now != lastWrite)
            Load();
    }

    public static Row Find(string key)
    {
        EnsureFresh();
        Row r;
        return byKey.TryGetValue(key, out r) ? r : null;
    }

    // Anzeigetext fuer Vorschau: deutsch, sonst die erste vorhandene Sprache.
    public static string Preview(Row r)
    {
        string v;

        if (r.values.TryGetValue("de", out v) && v.Length > 0)
            return v;

        foreach (KeyValuePair<string, string> p in r.values)
        {
            if (p.Value.Length > 0)
                return p.Value;
        }

        return "";
    }

    private static List<KeyValuePair<string, string>> ParseFile(string path)
    {
        List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();

        if (!File.Exists(path))
            return list;

        foreach (string raw in File.ReadAllText(path, Encoding.UTF8).Split('\n'))
        {
            string line = raw.Trim('\r', '﻿');

            if (line.Length == 0 || line.TrimStart()[0] == '#')
                continue;

            int eq = line.IndexOf('=');

            if (eq <= 0)
                continue;

            list.Add(new KeyValuePair<string, string>(line.Substring(0, eq).Trim(), line.Substring(eq + 1)));
        }

        return list;
    }

    public static void Load()
    {
        Codes.Clear();
        Names.Clear();
        Rows.Clear();
        byKey.Clear();
        removed.Clear();
        Dirty = false;

        foreach (KeyValuePair<string, string> p in ParseFile(Path.Combine(Folder, "languages.txt")))
        {
            Codes.Add(p.Key);
            Names.Add(p.Value);
        }

        if (Codes.Count == 0)
        {
            Codes.Add("de");
            Names.Add("Deutsch");
        }

        // Deutsch zuerst (bestimmt die Reihenfolge), dann die anderen.
        foreach (string code in Codes)
        {
            foreach (KeyValuePair<string, string> p in ParseFile(FileOf(code)))
            {
                Row r;

                if (!byKey.TryGetValue(p.Key, out r))
                {
                    r = new Row();
                    r.key = p.Key;
                    byKey[p.Key] = r;
                    Rows.Add(r);
                }

                r.values[code] = p.Value;
            }
        }

        foreach (KeyValuePair<string, string> p in ParseFile(NotesPath))
        {
            Row r;

            if (byKey.TryGetValue(p.Key, out r))
                r.notes = p.Value;
        }

        foreach (Row r in Rows)
        {
            foreach (string code in Codes)
            {
                if (!r.values.ContainsKey(code))
                    r.values[code] = "";
            }
        }

        loaded = true;
        lastWrite = File.Exists(FileOf("de")) ? File.GetLastWriteTime(FileOf("de")) : DateTime.MinValue;
    }

    public static Row AddRow(string key)
    {
        Row r;

        if (byKey.TryGetValue(key, out r))
            return r;

        r = new Row();
        r.key = key;

        foreach (string code in Codes)
            r.values[code] = "";

        Rows.Add(r);
        byKey[key] = r;
        Dirty = true;
        return r;
    }

    public static void RemoveRow(Row r)
    {
        Rows.Remove(r);
        byKey.Remove(r.key);
        removed.Add(r.key);
        Dirty = true;
    }

    // Schreibt die Dateien. Bestehende Zeilen (und Kommentare) bleiben, geaenderte Werte werden ersetzt,
    // neue Schluessel kommen unten in den Abschnitt "Eigene Texte". Leere Uebersetzungen werden nicht
    // geschrieben (das Spiel nimmt dann den deutschen Text).
    public static void Save()
    {
        foreach (string code in Codes)
        {
            string path = FileOf(code);
            List<string> output = new List<string>();
            HashSet<string> seen = new HashSet<string>();

            if (File.Exists(path))
            {
                foreach (string raw in File.ReadAllText(path, Encoding.UTF8).Split('\n'))
                {
                    string line = raw.Trim('\r', '﻿');
                    string trimmed = line.TrimStart();
                    int eq = line.IndexOf('=');

                    if (line.Length == 0 || trimmed[0] == '#' || eq <= 0)
                    {
                        output.Add(line);
                        continue;
                    }

                    string key = line.Substring(0, eq).Trim();

                    if (removed.Contains(key))
                        continue;

                    Row r;

                    if (byKey.TryGetValue(key, out r))
                    {
                        seen.Add(key);
                        string v = r.values.ContainsKey(code) ? r.values[code] : "";

                        if (v.Length == 0)
                            continue;   // Uebersetzung wurde geleert: Zeile weg, Fallback greift

                        output.Add(key + "=" + v);
                    }
                    else
                    {
                        output.Add(line);
                    }
                }
            }

            // Ende der Datei von Leerzeilen befreien, dann neue Schluessel anhaengen.
            while (output.Count > 0 && output[output.Count - 1].Length == 0)
                output.RemoveAt(output.Count - 1);

            bool header = false;

            foreach (Row r in Rows)
            {
                if (seen.Contains(r.key))
                    continue;

                string v = r.values.ContainsKey(code) ? r.values[code] : "";

                if (v.Length == 0)
                    continue;

                if (!header)
                {
                    output.Add("");
                    output.Add("# ---------- Custom texts (Tools > Edit Texts) ----------");
                    header = true;
                }

                output.Add(r.key + "=" + v);
            }

            File.WriteAllText(path, string.Join("\n", output.ToArray()) + "\n", new UTF8Encoding(false));
        }

        // Notizen (nur Eintraege mit Text).
        List<string> notes = new List<string>();
        notes.Add("# Descriptions of the texts (editor only, not shipped with the game). Format: key=description");

        foreach (Row r in Rows)
        {
            if (r.notes.Length > 0)
                notes.Add(r.key + "=" + r.notes);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(NotesPath));
        File.WriteAllText(NotesPath, string.Join("\n", notes.ToArray()) + "\n", new UTF8Encoding(false));

        Dirty = false;
        removed.Clear();
        AssetDatabase.Refresh();
        lastWrite = File.Exists(FileOf("de")) ? File.GetLastWriteTime(FileOf("de")) : DateTime.MinValue;
    }
}

// Das Fenster: Tools > Texte bearbeiten. Eine Tabelle: Schluessel | Beschreibung | eine Spalte pro Sprache.
public class LocalizationWindow : EditorWindow
{
    private const int MaxRowsShown = 120;

    private string search = "";
    private string newKey = "";
    private bool onlyMissing;
    private Vector2 scroll;

    [MenuItem("Tools/Edit Texts (Localization)")]
    public static void Open()
    {
        LocalizationWindow w = GetWindow<LocalizationWindow>("Texts");
        w.minSize = new Vector2(640f, 300f);
        w.Show();
    }

    // Vom Inspector aus: Fenster oeffnen, neuen Schluessel vorschlagen.
    public static void OpenNew(string suggestion)
    {
        LocalizationWindow w = GetWindow<LocalizationWindow>("Texts");
        w.minSize = new Vector2(640f, 300f);
        w.newKey = suggestion ?? "";
        w.Show();
    }

    private void OnEnable()
    {
        LocData.EnsureFresh();
    }

    private void OnDestroy()
    {
        if (LocData.Dirty && EditorUtility.DisplayDialog("Texts", "There are unsaved changes. Save?", "Save", "Discard"))
            LocData.Save();
    }

    private void OnGUI()
    {
        LocData.EnsureFresh();

        // ---- Kopfleiste ----
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label("Search", GUILayout.Width(48f));
        search = EditorGUILayout.TextField(search, EditorStyles.toolbarTextField, GUILayout.MinWidth(120f));
        onlyMissing = GUILayout.Toggle(onlyMissing, "only missing translations", EditorStyles.toolbarButton, GUILayout.Width(190f));

        if (GUILayout.Button("Reload", EditorStyles.toolbarButton, GUILayout.Width(70f)))
        {
            if (!LocData.Dirty || EditorUtility.DisplayDialog("Texts", "Discard unsaved changes?", "Discard", "Cancel"))
                LocData.Load();
        }

        GUI.enabled = LocData.Dirty;

        if (GUILayout.Button(LocData.Dirty ? "Save *" : "Save", EditorStyles.toolbarButton, GUILayout.Width(90f)))
            LocData.Save();

        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();

        // ---- Neuer Schluessel ----
        EditorGUILayout.BeginHorizontal();
        GUILayout.Label("New text, key:", GUILayout.Width(140f));
        newKey = EditorGUILayout.TextField(newKey, GUILayout.Width(220f));

        if (GUILayout.Button("Add", GUILayout.Width(100f)))
        {
            string k = newKey.Trim();

            if (k.Length == 0 || k.Contains("=") || k.Contains(" ") || k.StartsWith("#") || k.StartsWith("@"))
            {
                EditorUtility.DisplayDialog("Texts", "The key must not be empty, contain spaces or '=', or start with '@' or '#'.", "OK");
            }
            else
            {
                LocData.AddRow(k);
                search = k;
                newKey = "";
            }
        }

        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.HelpBox(
            "In the Inspector, text fields marked with [LocKey] have a '...' button. By hand, enter '@key'. Hover over a field to see its full text.", MessageType.None);

        // ---- Spaltenkoepfe ----
        EditorGUILayout.BeginHorizontal();
        GUILayout.Label("Key", EditorStyles.boldLabel, GUILayout.Width(210f));
        GUILayout.Label("Description", EditorStyles.boldLabel, GUILayout.Width(170f));

        for (int i = 0; i < LocData.Codes.Count; i++)
            GUILayout.Label(LocData.Names[i] + " (" + LocData.Codes[i] + ")", EditorStyles.boldLabel, GUILayout.MinWidth(120f));

        GUILayout.Space(48f);
        EditorGUILayout.EndHorizontal();

        // ---- Zeilen ----
        string needle = search.Trim().ToLowerInvariant();
        int shown = 0, matches = 0;
        LocData.Row toDelete = null;

        scroll = EditorGUILayout.BeginScrollView(scroll);

        foreach (LocData.Row r in LocData.Rows)
        {
            if (!Matches(r, needle))
                continue;

            matches++;

            if (shown >= MaxRowsShown)
                continue;

            shown++;
            Color old = GUI.backgroundColor;

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.SelectableLabel(r.key, GUILayout.Width(210f), GUILayout.Height(EditorGUIUtility.singleLineHeight));
            Hover(r.key);

            string notes = EditorGUILayout.TextField(r.notes, GUILayout.Width(170f));
            Hover(r.notes);

            if (notes != r.notes)
            {
                r.notes = notes;
                LocData.Dirty = true;
            }

            foreach (string code in LocData.Codes)
            {
                string value = r.values[code];

                if (value.Length == 0)
                    GUI.backgroundColor = new Color(1f, 0.65f, 0.65f);

                string nv = EditorGUILayout.TextField(value, GUILayout.MinWidth(120f));
                Hover(nv);
                GUI.backgroundColor = old;

                if (nv != value)
                {
                    r.values[code] = nv;
                    LocData.Dirty = true;
                }
            }

            if (GUILayout.Button(new GUIContent("@", "Copy '@" + r.key + "' to the clipboard"), GUILayout.Width(22f)))
                EditorGUIUtility.systemCopyBuffer = "@" + r.key;

            if (GUILayout.Button(new GUIContent("x", "Delete this text"), GUILayout.Width(22f)) &&
                EditorUtility.DisplayDialog("Texts", "Delete '" + r.key + "' in all languages?", "Delete", "Cancel"))
                toDelete = r;

            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.EndScrollView();

        if (toDelete != null)
            LocData.RemoveRow(toDelete);

        if (matches > shown)
            EditorGUILayout.HelpBox(matches + " matches, showing the first " + shown + ". Please narrow the search.", MessageType.Info);
        else
            GUILayout.Label(matches + " entries", EditorStyles.miniLabel);
    }

    // Legt ueber das zuletzt gezeichnete Feld ein unsichtbares Label mit Tooltip: Beim Darueberfahren zeigt
    // Unity den ganzen Text in einer Hover-Blase (die Felder selbst sind ja recht schmal).
    private static void Hover(string fullText)
    {
        if (string.IsNullOrEmpty(fullText))
            return;

        GUI.Label(GUILayoutUtility.GetLastRect(), new GUIContent("", fullText.Replace("\\n", "\n")));
    }

    private bool Matches(LocData.Row r, string needle)
    {
        if (onlyMissing)
        {
            bool missing = false;

            foreach (string code in LocData.Codes)
            {
                if (r.values[code].Length == 0)
                    missing = true;
            }

            if (!missing)
                return false;
        }

        if (needle.Length == 0)
            return true;

        if (r.key.ToLowerInvariant().Contains(needle) || r.notes.ToLowerInvariant().Contains(needle))
            return true;

        foreach (string code in LocData.Codes)
        {
            if (r.values[code].ToLowerInvariant().Contains(needle))
                return true;
        }

        return false;
    }
}

// Durchsuchbare Liste aller Texte (Popup neben dem Inspector-Feld).
public class LocKeyPopup : PopupWindowContent
{
    private readonly Action<string> onPick;
    private string search = "";
    private Vector2 scroll;
    private bool focused;

    public LocKeyPopup(Action<string> onPick)
    {
        this.onPick = onPick;
    }

    public override Vector2 GetWindowSize()
    {
        return new Vector2(460f, 360f);
    }

    public override void OnGUI(Rect rect)
    {
        LocData.EnsureFresh();

        GUI.SetNextControlName("locsearch");
        search = EditorGUILayout.TextField(search);

        if (!focused)
        {
            EditorGUI.FocusTextInControl("locsearch");
            focused = true;
        }

        string needle = search.Trim().ToLowerInvariant();
        int shown = 0;

        scroll = EditorGUILayout.BeginScrollView(scroll);

        foreach (LocData.Row r in LocData.Rows)
        {
            string preview = LocData.Preview(r);

            if (needle.Length > 0 &&
                !r.key.ToLowerInvariant().Contains(needle) &&
                !r.notes.ToLowerInvariant().Contains(needle) &&
                !preview.ToLowerInvariant().Contains(needle))
                continue;

            if (shown++ >= 60)
                break;

            string text = preview.Length > 40 ? preview.Substring(0, 40) + "..." : preview;

            if (GUILayout.Button(r.key + "   -   " + text, EditorStyles.label))
            {
                onPick(r.key);
                editorWindow.Close();
                GUIUtility.ExitGUI();
            }
        }

        EditorGUILayout.EndScrollView();

        if (GUILayout.Button("Create new text..."))
        {
            LocalizationWindow.OpenNew(search.Trim());
            editorWindow.Close();
            GUIUtility.ExitGUI();
        }
    }
}
#endif