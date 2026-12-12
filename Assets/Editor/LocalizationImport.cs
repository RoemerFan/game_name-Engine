#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// =====================================================================
//  Sprach-Update-Import: Fuehrt neue Sprachdateien (z. B. von Claude) mit deinen eigenen Texten zusammen,
//  statt sie zu ueberschreiben.
//  Menue: Tools > Factocreative > Sprach-Update importieren
//
//  So geht's:
//   1. Neue Dateien (de.txt, en.txt, es.txt, ggf. languages.txt und neue Sprachen) in EINEN Ordner legen (beliebig, auch ausserhalb des Projekts).
//   2. Ordner waehlen, "Analysieren", Bericht ansehen, "Import ausfuehren".
//
//  Regeln je Schluessel (Drei-Wege-Vergleich mit dem Stand des letzten Imports, Datei Assets/Editor/LocalizationShipped.txt):
//   - neu in der Lieferung            -> wird hinzugefuegt
//   - du hast ihn nicht geaendert     -> wird durch die neue Version ersetzt
//   - du hast ihn geaendert           -> deine Version bleibt; hat auch die Lieferung ihn geaendert, steht er in der Konfliktliste
//                                        (dort kannst du "Lieferung uebernehmen" ankreuzen)
//   - Schluessel, die nur du hast     -> bleiben unberuehrt (z. B. Maschinennamen aus dem Prefab-Manager)
//  Vor dem Schreiben wird eine Sicherung unter Library/FactocreativeLocBackups/<Zeit> angelegt.
//
//  Beim allerersten Import gibt es noch keinen "Stand des letzten Imports": Dann gilt jeder abweichende Text als von dir
//  (er bleibt, steht aber in der Konfliktliste). Danach laeuft alles automatisch.
// =====================================================================
public class LocalizationImport : EditorWindow
{
    private class Conflict
    {
        public string key, mine, theirs;
        public bool takeTheirs;
    }

    private class Update
    {
        public string key, oldValue, newValue;
    }

    private class LangReport
    {
        public string code;
        public bool newLanguage;
        public string incomingPath;
        public readonly List<KeyValuePair<string, string>> added = new List<KeyValuePair<string, string>>();
        public readonly List<Update> updated = new List<Update>();
        public readonly List<Conflict> conflicts = new List<Conflict>();
        public int unchanged;
        public int keptMine;
        public Dictionary<string, string> incoming;
        public bool foldout = true;
    }

    private string folder = "";
    private List<LangReport> reports;
    private readonly List<KeyValuePair<string, string>> newLanguageNames = new List<KeyValuePair<string, string>>();
    private Vector2 scroll;
    private string message = "";

    [MenuItem("Tools/Factocreative/Sprach-Update importieren")]
    public static void Open()
    {
        LocalizationImport w = GetWindow<LocalizationImport>("Sprach-Update");
        w.minSize = new Vector2(560f, 420f);
        w.Show();
    }

    // ---------- Pfade und Dateien ----------

    private static string ProjectFolder { get { return Path.Combine(Application.dataPath, "Resources/Localization"); } }
    private static string SnapshotPath { get { return Path.Combine(Application.dataPath, "Editor/LocalizationShipped.txt"); } }

    private static List<KeyValuePair<string, string>> Parse(string path)
    {
        List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();

        if (!File.Exists(path))
            return list;

        foreach (string raw in File.ReadAllText(path, Encoding.UTF8).Split('\n'))
        {
            string line = raw.Trim('\r', '﻿');
            int eq = line.IndexOf('=');

            if (line.Length == 0 || line.TrimStart()[0] == '#' || eq <= 0)
                continue;

            list.Add(new KeyValuePair<string, string>(line.Substring(0, eq).Trim(), line.Substring(eq + 1)));
        }

        return list;
    }

    private static Dictionary<string, string> ToDict(List<KeyValuePair<string, string>> list)
    {
        Dictionary<string, string> d = new Dictionary<string, string>();

        foreach (KeyValuePair<string, string> p in list)
            d[p.Key] = p.Value;

        return d;
    }

    // Stand des letzten Imports: Sprache -> Schluessel -> Text. null = es gibt noch keinen.
    private static Dictionary<string, Dictionary<string, string>> LoadSnapshot()
    {
        if (!File.Exists(SnapshotPath))
            return null;

        Dictionary<string, Dictionary<string, string>> snap = new Dictionary<string, Dictionary<string, string>>();

        foreach (string raw in File.ReadAllText(SnapshotPath, Encoding.UTF8).Split('\n'))
        {
            string line = raw.Trim('\r', '﻿');
            int colon = line.IndexOf(':');
            int eq = line.IndexOf('=');

            if (line.Length == 0 || line[0] == '#' || colon <= 0 || eq <= colon)
                continue;

            string code = line.Substring(0, colon);
            Dictionary<string, string> table;

            if (!snap.TryGetValue(code, out table))
            {
                table = new Dictionary<string, string>();
                snap[code] = table;
            }

            table[line.Substring(colon + 1, eq - colon - 1).Trim()] = line.Substring(eq + 1);
        }

        return snap;
    }

    private static void SaveSnapshot(Dictionary<string, Dictionary<string, string>> snap)
    {
        List<string> lines = new List<string>();
        lines.Add("# Stand der zuletzt importierten Sprachdateien (vom Sprach-Update-Import benutzt). Nicht von Hand aendern.");

        List<string> codes = new List<string>(snap.Keys);
        codes.Sort(StringComparer.Ordinal);

        foreach (string code in codes)
        {
            List<string> keys = new List<string>(snap[code].Keys);
            keys.Sort(StringComparer.Ordinal);

            foreach (string k in keys)
                lines.Add(code + ":" + k + "=" + snap[code][k]);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(SnapshotPath));
        File.WriteAllText(SnapshotPath, string.Join("\n", lines.ToArray()) + "\n", new UTF8Encoding(false));
    }

    // ---------- Analyse ----------

    private void Analyze()
    {
        reports = new List<LangReport>();
        newLanguageNames.Clear();
        message = "";

        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            message = "Bitte zuerst einen Ordner mit den neuen Sprachdateien wählen.";
            return;
        }

        Dictionary<string, Dictionary<string, string>> snap = LoadSnapshot();

        foreach (string file in Directory.GetFiles(folder, "*.txt"))
        {
            string code = Path.GetFileNameWithoutExtension(file);

            if (code.Equals("languages", StringComparison.OrdinalIgnoreCase) || code.StartsWith("."))
                continue;

            LangReport rep = new LangReport();
            rep.code = code;
            rep.incomingPath = file;
            rep.incoming = ToDict(Parse(file));

            string projectFile = Path.Combine(ProjectFolder, code + ".txt");
            rep.newLanguage = !File.Exists(projectFile);

            Dictionary<string, string> mine = ToDict(Parse(projectFile));
            Dictionary<string, string> shipped = null;

            if (snap != null)
                snap.TryGetValue(code, out shipped);

            foreach (KeyValuePair<string, string> kv in Parse(file))
            {
                string key = kv.Key, theirs = kv.Value, own;

                if (!mine.TryGetValue(key, out own))
                {
                    rep.added.Add(kv);
                    continue;
                }

                if (own == theirs)
                {
                    rep.unchanged++;
                    continue;
                }

                string was = null;
                bool hasWas = shipped != null && shipped.TryGetValue(key, out was);

                if (hasWas && was == own)
                {
                    // von dir nicht angefasst: neue Version uebernehmen
                    Update u = new Update();
                    u.key = key;
                    u.oldValue = own;
                    u.newValue = theirs;
                    rep.updated.Add(u);
                }
                else if (hasWas && was == theirs)
                {
                    // nur du hast geaendert: bleibt, kein Konflikt
                    rep.keptMine++;
                }
                else
                {
                    Conflict c = new Conflict();
                    c.key = key;
                    c.mine = own;
                    c.theirs = theirs;
                    rep.conflicts.Add(c);
                }
            }

            reports.Add(rep);
        }

        // Neue Sprachen in languages.txt
        string listFile = Path.Combine(folder, "languages.txt");
        Dictionary<string, string> known = ToDict(Parse(Path.Combine(ProjectFolder, "languages.txt")));

        foreach (KeyValuePair<string, string> kv in Parse(listFile))
        {
            if (!known.ContainsKey(kv.Key))
                newLanguageNames.Add(kv);
        }

        foreach (LangReport r in reports)
        {
            if (r.newLanguage && !known.ContainsKey(r.code) && !newLanguageNames.Exists(x => x.Key == r.code))
                newLanguageNames.Add(new KeyValuePair<string, string>(r.code, r.code));
        }

        if (reports.Count == 0)
            message = "Im Ordner liegen keine Sprachdateien (<code>.txt).";
    }

    // ---------- Import ----------

    private void Apply()
    {
        if (LocData.Dirty)
        {
            EditorUtility.DisplayDialog("Sprach-Editor", "Im Sprach-Editor gibt es ungespeicherte Änderungen. Speichere sie zuerst (oder schließe den Sprach-Editor), dann den Import erneut ausführen.", "OK");
            return;
        }

        // Sicherung
        string backup = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Library/FactocreativeLocBackups/" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        Directory.CreateDirectory(backup);

        foreach (string f in Directory.GetFiles(ProjectFolder, "*.txt"))
            File.Copy(f, Path.Combine(backup, Path.GetFileName(f)), true);

        if (File.Exists(SnapshotPath))
            File.Copy(SnapshotPath, Path.Combine(backup, "LocalizationShipped.snapshot"), true);

        Dictionary<string, Dictionary<string, string>> snap = LoadSnapshot() ?? new Dictionary<string, Dictionary<string, string>>();
        int added = 0, updated = 0, taken = 0;

        foreach (LangReport r in reports)
        {
            string projectFile = Path.Combine(ProjectFolder, r.code + ".txt");

            // Aenderungen sammeln: Schluessel -> neuer Text
            Dictionary<string, string> replace = new Dictionary<string, string>();

            foreach (Update u in r.updated)
                replace[u.key] = u.newValue;

            foreach (Conflict c in r.conflicts)
            {
                if (c.takeTheirs)
                {
                    replace[c.key] = c.theirs;
                    taken++;
                }
            }

            if (r.newLanguage)
            {
                File.Copy(r.incomingPath, projectFile, true);
                added += r.incoming.Count;
            }
            else
            {
                List<string> output = new List<string>();
                HashSet<string> done = new HashSet<string>();

                foreach (string raw in File.ReadAllText(projectFile, Encoding.UTF8).Split('\n'))
                {
                    string line = raw.Trim('\r', '﻿');
                    int eq = line.IndexOf('=');

                    if (line.Length > 0 && line.TrimStart()[0] != '#' && eq > 0)
                    {
                        string key = line.Substring(0, eq).Trim();
                        string value;

                        if (replace.TryGetValue(key, out value))
                        {
                            output.Add(key + "=" + value);
                            done.Add(key);
                            continue;
                        }
                    }

                    output.Add(line);
                }

                // trailing leere Zeile der Datei nicht verdoppeln
                while (output.Count > 0 && output[output.Count - 1].Length == 0)
                    output.RemoveAt(output.Count - 1);

                if (r.added.Count > 0)
                {
                    output.Add("");
                    output.Add("# ---------- Neu importiert (" + DateTime.Now.ToString("yyyy-MM-dd") + ") ----------");

                    foreach (KeyValuePair<string, string> kv in r.added)
                        output.Add(kv.Key + "=" + kv.Value);
                }

                File.WriteAllText(projectFile, string.Join("\n", output.ToArray()) + "\n", new UTF8Encoding(false));
                added += r.added.Count;
            }

            updated += r.updated.Count;

            // Stand des Imports merken (alle Schluessel der Lieferung)
            Dictionary<string, string> table;

            if (!snap.TryGetValue(r.code, out table))
            {
                table = new Dictionary<string, string>();
                snap[r.code] = table;
            }

            foreach (KeyValuePair<string, string> kv in r.incoming)
                table[kv.Key] = kv.Value;
        }

        // languages.txt: neue Sprachen anhaengen
        if (newLanguageNames.Count > 0)
        {
            string listPath = Path.Combine(ProjectFolder, "languages.txt");
            string text = File.Exists(listPath) ? File.ReadAllText(listPath, Encoding.UTF8).TrimEnd('\r', '\n') : "";

            foreach (KeyValuePair<string, string> kv in newLanguageNames)
                text += "\n" + kv.Key + "=" + kv.Value;

            File.WriteAllText(listPath, text + "\n", new UTF8Encoding(false));
        }

        SaveSnapshot(snap);
        AssetDatabase.Refresh();
        LocData.Load();

        message = "Fertig: " + added + " neue Texte, " + updated + " aktualisiert, " + taken + " Konflikte zugunsten der Lieferung. Sicherung: " + backup;
        reports = null;
    }

    // Aktuelle Projektdateien als "mitgeliefert" merken (nur sinnvoll, wenn du seit der letzten Lieferung nichts selbst geaendert hast).
    private void MarkCurrentAsShipped()
    {
        Dictionary<string, Dictionary<string, string>> snap = new Dictionary<string, Dictionary<string, string>>();

        foreach (string f in Directory.GetFiles(ProjectFolder, "*.txt"))
        {
            string code = Path.GetFileNameWithoutExtension(f);

            if (code.Equals("languages", StringComparison.OrdinalIgnoreCase))
                continue;

            snap[code] = ToDict(Parse(f));
        }

        SaveSnapshot(snap);
        AssetDatabase.Refresh();
        message = "Der aktuelle Stand der Projektdateien gilt jetzt als „mitgeliefert“.";
    }

    // ---------- Oberflaeche ----------

    private void OnGUI()
    {
        EditorGUILayout.Space();
        EditorGUILayout.HelpBox("Neue Sprachdateien werden mit deinen Texten zusammengeführt, nicht überschrieben. Eigene Änderungen bleiben erhalten.", MessageType.Info);

        EditorGUILayout.BeginHorizontal();
        folder = EditorGUILayout.TextField("Ordner mit neuen Dateien", folder);

        if (GUILayout.Button("Wählen…", GUILayout.Width(80)))
        {
            string chosen = EditorUtility.OpenFolderPanel("Ordner mit den neuen Sprachdateien", string.IsNullOrEmpty(folder) ? "" : folder, "");

            if (!string.IsNullOrEmpty(chosen))
            {
                folder = chosen;
                reports = null;
            }

            GUIUtility.ExitGUI();
        }

        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Analysieren", GUILayout.Height(26)))
            Analyze();

        GUI.enabled = reports != null && reports.Count > 0;

        if (GUILayout.Button("Import ausführen", GUILayout.Height(26)))
        {
            Apply();
            GUIUtility.ExitGUI();
        }

        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();

        if (!string.IsNullOrEmpty(message))
            EditorGUILayout.HelpBox(message, MessageType.None);

        if (reports == null)
        {
            if (GUILayout.Button("Projektdateien als „mitgeliefert“ markieren"))
            {
                if (EditorUtility.DisplayDialog("Als mitgeliefert markieren", "Nur sinnvoll, wenn du seit meiner letzten Lieferung keine Texte selbst geändert hast. Sonst gelten deine Änderungen später als „unverändert“ und werden überschrieben. Fortfahren?", "Ja", "Abbrechen"))
                    MarkCurrentAsShipped();
            }

            return;
        }

        scroll = EditorGUILayout.BeginScrollView(scroll);

        foreach (KeyValuePair<string, string> kv in newLanguageNames)
            EditorGUILayout.LabelField("Neue Sprache: " + kv.Key + " (" + kv.Value + ")", EditorStyles.boldLabel);

        foreach (LangReport r in reports)
        {
            string head = r.code + (r.newLanguage ? "  (neue Sprache)" : "") + "   –   " + r.added.Count + " neu, " + r.updated.Count + " aktualisiert, " + r.conflicts.Count + " Konflikte, " + r.keptMine + " deine behalten, " + r.unchanged + " gleich";
            r.foldout = EditorGUILayout.Foldout(r.foldout, head, true);

            if (!r.foldout)
                continue;

            EditorGUI.indentLevel++;

            if (r.conflicts.Count > 0)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("Konflikte (dein Text bleibt, außer du kreuzt „Lieferung“ an):", EditorStyles.miniBoldLabel);

                if (GUILayout.Button("alle Lieferung", GUILayout.Width(100)))
                    r.conflicts.ForEach(c => c.takeTheirs = true);

                if (GUILayout.Button("alle behalten", GUILayout.Width(100)))
                    r.conflicts.ForEach(c => c.takeTheirs = false);

                EditorGUILayout.EndHorizontal();

                foreach (Conflict c in r.conflicts)
                {
                    EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                    c.takeTheirs = EditorGUILayout.ToggleLeft(c.key + "   → Lieferung übernehmen", c.takeTheirs);
                    EditorGUILayout.LabelField("Deine Version:", c.mine, EditorStyles.wordWrappedMiniLabel);
                    EditorGUILayout.LabelField("Lieferung:", c.theirs, EditorStyles.wordWrappedMiniLabel);
                    EditorGUILayout.EndVertical();
                }
            }

            if (r.added.Count > 0)
            {
                EditorGUILayout.LabelField("Neue Schlüssel (" + r.added.Count + "):", EditorStyles.miniBoldLabel);
                EditorGUILayout.LabelField(Summary(r.added), EditorStyles.wordWrappedMiniLabel);
            }

            if (r.updated.Count > 0)
            {
                EditorGUILayout.LabelField("Aktualisiert (" + r.updated.Count + "):", EditorStyles.miniBoldLabel);
                List<string> keys = new List<string>();
                r.updated.ForEach(u => keys.Add(u.key));
                EditorGUILayout.LabelField(string.Join(", ", keys.GetRange(0, Math.Min(keys.Count, 25)).ToArray()) + (keys.Count > 25 ? " …" : ""), EditorStyles.wordWrappedMiniLabel);
            }

            EditorGUI.indentLevel--;
        }

        EditorGUILayout.EndScrollView();
    }

    private static string Summary(List<KeyValuePair<string, string>> list)
    {
        List<string> keys = new List<string>();

        foreach (KeyValuePair<string, string> kv in list)
            keys.Add(kv.Key);

        return string.Join(", ", keys.GetRange(0, Math.Min(keys.Count, 25)).ToArray()) + (keys.Count > 25 ? " …" : "");
    }
}
#endif