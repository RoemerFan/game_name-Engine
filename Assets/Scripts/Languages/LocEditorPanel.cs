using System.Collections.Generic;
using UnityEngine;

// Der Reiter "Texte" im Einstellungsmenue: Uebersetzungen direkt im Spiel ansehen und aendern.
//  - Zwei Sprachen nebeneinander: links die Referenz (nur lesen), rechts die Sprache, die bearbeitet wird.
//  - Suche (Schluessel oder Text), Filter "nur fehlende", Seitenweise Blaettern.
//  - Beim Darueberfahren mit der Maus erscheint der ganze Text in einer Blase (die Felder sind schmal).
//  - "Speichern": im Editor werden die Projektdateien (Assets/Resources/Localization) geaendert, im fertigen
//    Spiel entstehen Dateien im Benutzerordner (persistentDataPath/Localization), die die mitgelieferten Texte
//    ueberschreiben. Diese Dateien kann man weitergeben. Die Aenderung gilt sofort im laufenden Spiel.
// Neue Schluessel legt man im Editor an (Tools > Edit Texts); hier werden vorhandene Texte uebersetzt/geaendert.
public static class LocEditorPanel
{
    private const int RowsPerPage = 8;

    private static string refCode;
    private static string editCode;
    private static string search = "";
    private static bool onlyMissing;
    private static int pageIndex;
    private static string status = "";

    private static readonly Dictionary<string, Dictionary<string, string>> tables = new Dictionary<string, Dictionary<string, string>>();
    private static readonly Dictionary<string, Dictionary<string, string>> changes = new Dictionary<string, Dictionary<string, string>>();
    private static List<string> keys;
    private static List<string> filtered = new List<string>();
    private static string lastFilterKey = "";

    private static GUIStyle fieldStyle;
    private static GUIStyle tipStyle;
    private static float styleScale;

    public static bool HasUnsaved
    {
        get
        {
            foreach (KeyValuePair<string, Dictionary<string, string>> p in changes)
            {
                if (p.Value.Count > 0)
                    return true;
            }

            return false;
        }
    }

    // Beim Oeffnen des Reiters: Tabellen frisch einlesen (ungespeicherte Aenderungen bleiben erhalten).
    public static void Open()
    {
        if (HasUnsaved && keys != null)
            return;

        Reload();
    }

    private static void Reload()
    {
        tables.Clear();
        changes.Clear();

        foreach (Loc.LanguageInfo info in Loc.Languages)
        {
            tables[info.code] = Loc.LoadTable(info.code);
            changes[info.code] = new Dictionary<string, string>();
        }

        HashSet<string> all = new HashSet<string>();

        foreach (KeyValuePair<string, Dictionary<string, string>> p in tables)
        {
            foreach (string k in p.Value.Keys)
                all.Add(k);
        }

        keys = new List<string>(all);
        keys.Sort(System.StringComparer.Ordinal);

        if (refCode == null || !tables.ContainsKey(refCode))
            refCode = tables.ContainsKey("de") ? "de" : FirstCode();

        if (editCode == null || !tables.ContainsKey(editCode))
            editCode = GameSettings.Language != refCode && tables.ContainsKey(GameSettings.Language) ? GameSettings.Language : OtherCode(refCode);

        pageIndex = 0;
        lastFilterKey = "";
        status = "";
    }

    private static string FirstCode()
    {
        foreach (Loc.LanguageInfo info in Loc.Languages)
            return info.code;

        return "de";
    }

    private static string OtherCode(string not)
    {
        foreach (Loc.LanguageInfo info in Loc.Languages)
        {
            if (info.code != not)
                return info.code;
        }

        return not;
    }

    private static string Get(string code, string key)
    {
        string v;
        return tables.ContainsKey(code) && tables[code].TryGetValue(key, out v) ? v : "";
    }

    private static void EnsureStyles(float scale)
    {
        if (fieldStyle != null && Mathf.Approximately(styleScale, scale))
            return;

        styleScale = scale;

        fieldStyle = new GUIStyle(GUI.skin.textField);
        fieldStyle.fontSize = Mathf.RoundToInt(15f * scale);
        fieldStyle.wordWrap = false;

        tipStyle = new GUIStyle(GUI.skin.box);
        tipStyle.fontSize = Mathf.RoundToInt(16f * scale);
        tipStyle.wordWrap = true;
        tipStyle.alignment = TextAnchor.UpperLeft;
        tipStyle.normal.textColor = Color.white;
        tipStyle.padding = new RectOffset(10, 10, 8, 8);
    }

    // Zeichnet den Inhalt des Reiters. Die Stile kommen vom Einstellungsmenue (damit alles zur Textgroesse passt).
    public static void Draw(float scale, GUIStyle labelStyle, GUIStyle smallStyle, GUIStyle headStyle, GUIStyle buttonStyle, GUIStyle cellStyle, float width)
    {
        EnsureStyles(scale);

        if (keys == null)
            Reload();

        // ---- Sprachen waehlen ----
        GUILayout.BeginHorizontal();
        GUILayout.Label(Loc.T("loc.ref"), smallStyle, GUILayout.Width(width * 0.16f));

        foreach (Loc.LanguageInfo info in Loc.Languages)
        {
            if (MenuNav.Toggle(refCode == info.code, info.code, cellStyle))
                refCode = info.code;
        }

        GUILayout.Space(12f);
        GUILayout.Label(Loc.T("loc.edit"), smallStyle, GUILayout.Width(width * 0.16f));

        foreach (Loc.LanguageInfo info in Loc.Languages)
        {
            if (MenuNav.Toggle(editCode == info.code, info.code, cellStyle))
                editCode = info.code;
        }

        GUILayout.EndHorizontal();

        // ---- Suche ----
        GUILayout.BeginHorizontal();
        GUILayout.Label(Loc.T("loc.search"), smallStyle, GUILayout.Width(width * 0.16f));
        search = GUILayout.TextField(search, fieldStyle, GUILayout.Width(width * 0.4f));

        onlyMissing = MenuNav.Toggle(onlyMissing, Loc.T("loc.onlymissing"), cellStyle);

        GUILayout.EndHorizontal();

        // ---- Filter anwenden (nur wenn sich etwas geaendert hat) ----
        string filterKey = search + "|" + onlyMissing + "|" + refCode + "|" + editCode;

        if (filterKey != lastFilterKey)
        {
            lastFilterKey = filterKey;
            pageIndex = 0;
            Refilter();
        }

        int pages = Mathf.Max(1, (filtered.Count + RowsPerPage - 1) / RowsPerPage);
        pageIndex = Mathf.Clamp(pageIndex, 0, pages - 1);

        // ---- Blaettern ----
        GUILayout.BeginHorizontal();

        if (MenuNav.Button("<", buttonStyle, GUILayout.Width(60f * scale)))
            pageIndex = Mathf.Max(0, pageIndex - 1);

        int from = filtered.Count == 0 ? 0 : pageIndex * RowsPerPage + 1;
        int to = Mathf.Min(filtered.Count, (pageIndex + 1) * RowsPerPage);
        GUILayout.Label(Loc.T("loc.paging", from, to, filtered.Count), smallStyle);

        if (MenuNav.Button(">", buttonStyle, GUILayout.Width(60f * scale)))
            pageIndex = Mathf.Min(pages - 1, pageIndex + 1);

        GUILayout.EndHorizontal();

        // ---- Spaltenkoepfe ----
        GUILayout.BeginHorizontal();
        GUILayout.Label("Key", headStyle, GUILayout.Width(width * 0.22f));
        GUILayout.Label(refCode, headStyle, GUILayout.Width(width * 0.34f));
        GUILayout.Label(editCode, headStyle);
        GUILayout.EndHorizontal();

        // ---- Zeilen ----
        Color old = GUI.backgroundColor;

        for (int i = pageIndex * RowsPerPage; i < to; i++)
        {
            string key = filtered[i];
            string reference = Get(refCode, key);
            string value = Get(editCode, key);

            GUILayout.BeginHorizontal();

            GUILayout.Label(key, smallStyle, GUILayout.Width(width * 0.22f));
            Hover(key);

            GUILayout.Label(reference, smallStyle, GUILayout.Width(width * 0.34f), GUILayout.Height(fieldStyle.lineHeight + 8f));
            Hover(reference);

            if (value.Length == 0)
                GUI.backgroundColor = new Color(1f, 0.65f, 0.65f);

            string edited = GUILayout.TextField(value, fieldStyle);
            GUI.backgroundColor = old;
            Hover(edited);

            if (edited != value)
            {
                tables[editCode][key] = edited;
                changes[editCode][key] = edited;
            }

            GUILayout.EndHorizontal();
        }

        GUILayout.FlexibleSpace();

        if (!string.IsNullOrEmpty(status))
            GUILayout.Label(status, smallStyle);
        else
            GUILayout.Label(Loc.T("loc.hint"), smallStyle);

        // ---- Knoepfe ----
        GUILayout.BeginHorizontal();

        GUI.enabled = HasUnsaved;

        if (MenuNav.Button(Loc.T("loc.save"), buttonStyle))
            Save();

        if (MenuNav.Button(Loc.T("loc.discard"), buttonStyle))
            Reload();

        GUI.enabled = true;

        if (MenuNav.Button(Loc.T("loc.openfolder"), buttonStyle))
            OpenFolder();

        GUILayout.EndHorizontal();
    }

    // Unsichtbares Label mit Tooltip ueber dem zuletzt gezeichneten Element.
    private static void Hover(string fullText)
    {
        if (string.IsNullOrEmpty(fullText) || Event.current.type != EventType.Repaint)
            return;

        GUI.Label(GUILayoutUtility.GetLastRect(), new GUIContent("", fullText.Replace("\\n", "\n")), GUIStyle.none);
    }

    // Am Ende von OnGUI aufrufen (ausserhalb des Menue-Bereichs): zeichnet die Hover-Blase an der Maus.
    public static void DrawTooltip()
    {
        if (Event.current.type != EventType.Repaint || tipStyle == null)
            return;

        string tip = GUI.tooltip;

        if (string.IsNullOrEmpty(tip))
            return;

        float w = Mathf.Min(Screen.width - 20f, 460f * styleScale);
        float h = tipStyle.CalcHeight(new GUIContent(tip), w);
        Vector2 m = Event.current.mousePosition;

        float x = Mathf.Clamp(m.x + 16f, 10f, Screen.width - w - 10f);
        float y = m.y + 22f;

        if (y + h > Screen.height - 10f)
            y = m.y - h - 8f;

        GUI.Box(new Rect(x, Mathf.Max(10f, y), w, h), tip, tipStyle);
    }

    private static void Refilter()
    {
        filtered = new List<string>();
        string needle = search.Trim().ToLowerInvariant();

        foreach (string key in keys)
        {
            if (onlyMissing && Get(editCode, key).Length > 0)
                continue;

            if (needle.Length > 0 &&
                !key.ToLowerInvariant().Contains(needle) &&
                !Get(refCode, key).ToLowerInvariant().Contains(needle) &&
                !Get(editCode, key).ToLowerInvariant().Contains(needle))
                continue;

            filtered.Add(key);
        }
    }

    private static void Save()
    {
        try
        {
            string lastPath = "";

            foreach (KeyValuePair<string, Dictionary<string, string>> p in changes)
            {
                if (p.Value.Count == 0)
                    continue;

                lastPath = Loc.SaveChanges(p.Key, p.Value);

                foreach (KeyValuePair<string, string> c in p.Value)
                    Loc.Patch(p.Key, c.Key, c.Value);

                p.Value.Clear();
            }

#if UNITY_EDITOR
            UnityEditor.AssetDatabase.Refresh();
#endif

            status = Loc.T("loc.saved", lastPath);
            lastFilterKey = "";
        }
        catch (System.Exception e)
        {
            status = Loc.T("loc.error", e.Message);
        }
    }

    private static void OpenFolder()
    {
        string folder = Loc.SaveFolder;

        try
        {
            System.IO.Directory.CreateDirectory(folder);
            Application.OpenURL("file://" + folder);
        }
        catch (System.Exception e)
        {
            status = Loc.T("loc.error", e.Message);
        }
    }
}