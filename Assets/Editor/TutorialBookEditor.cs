#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

// =====================================================================
//  Editor-Ansicht fuer das TutorialBook (gehoert nach Assets/Editor).
//
//   - Seitenliste mit Vorschaubildern; per Ziehen am Griff links verschiebst du Seiten.
//   - Bilder aus dem Project-Fenster (mehrere auf einmal) in das graue Feld ziehen: werden hinten angehaengt,
//     nach Dateinamen sortiert.
//   - Unter der Liste: grosse Vorschau der gewaehlten Seite mit Vor/Zurueck.
//   - Knoepfe: nach Dateinamen sortieren, Bilder aus einem Ordner einlesen, Import-Einstellungen fuer Lesbarkeit.
// =====================================================================
[CustomEditor(typeof(TutorialBook))]
public class TutorialBookEditor : Editor
{
    private ReorderableList list;
    private SerializedProperty pagesProp;
    private int previewIndex;

    void OnEnable()
    {
        pagesProp = serializedObject.FindProperty("pages");

        list = new ReorderableList(serializedObject, pagesProp, true, true, true, true);
        list.elementHeight = 66f;

        list.drawHeaderCallback = r => EditorGUI.LabelField(r, "Seiten (ziehen zum Verschieben)");

        list.drawElementCallback = (rect, i, active, focused) =>
        {
            SerializedProperty el = pagesProp.GetArrayElementAtIndex(i);
            SerializedProperty img = el.FindPropertyRelative("image");
            SerializedProperty note = el.FindPropertyRelative("note");

            rect.y += 2f;

            Rect num = new Rect(rect.x, rect.y, 26f, 18f);
            EditorGUI.LabelField(num, (i + 1).ToString());

            Rect thumb = new Rect(rect.x + 26f, rect.y, 96f, 60f);
            Texture2D tex = img.objectReferenceValue as Texture2D;

            EditorGUI.DrawRect(thumb, new Color(0.15f, 0.15f, 0.15f));

            if (tex != null)
                GUI.DrawTexture(thumb, tex, ScaleMode.ScaleToFit);

            float x = thumb.xMax + 8f;
            float w = rect.xMax - x;

            EditorGUI.PropertyField(new Rect(x, rect.y, w, 18f), img, GUIContent.none);
            EditorGUI.PropertyField(new Rect(x, rect.y + 22f, w, 18f), note, GUIContent.none);
        };

        list.onSelectCallback = l => previewIndex = l.index;
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        EditorGUILayout.PropertyField(serializedObject.FindProperty("languageCode"));
        EditorGUILayout.Space();

        list.DoLayoutList();

        DrawDropArea();
        EditorGUILayout.Space();

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Nach Dateinamen sortieren"))
            SortByName();

        if (GUILayout.Button("Bilder aus Ordner einlesen"))
            ImportFolder();

        if (GUILayout.Button("Import-Einstellungen optimieren"))
            OptimizeImports();

        EditorGUILayout.EndHorizontal();

        serializedObject.ApplyModifiedProperties();

        DrawPreview();
    }

    // ---------- Ablegen von Bildern ----------

    private void DrawDropArea()
    {
        Rect r = GUILayoutUtility.GetRect(0f, 44f, GUILayout.ExpandWidth(true));
        GUI.Box(r, "Bilder hierher ziehen (werden hinten angehaengt)");

        Event e = Event.current;

        if (!r.Contains(e.mousePosition))
            return;

        if (e.type == EventType.DragUpdated)
        {
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            e.Use();
        }
        else if (e.type == EventType.DragPerform)
        {
            DragAndDrop.AcceptDrag();

            List<Texture2D> dropped = new List<Texture2D>();

            foreach (Object o in DragAndDrop.objectReferences)
            {
                Texture2D t = o as Texture2D;

                if (t != null)
                    dropped.Add(t);
            }

            dropped.Sort((a, b) => EditorUtility.NaturalCompare(a.name, b.name));
            AddTextures(dropped);
            e.Use();
        }
    }

    private void AddTextures(List<Texture2D> textures)
    {
        for (int i = 0; i < textures.Count; i++)
        {
            int n = pagesProp.arraySize;
            pagesProp.InsertArrayElementAtIndex(n);

            SerializedProperty el = pagesProp.GetArrayElementAtIndex(n);
            el.FindPropertyRelative("image").objectReferenceValue = textures[i];
            el.FindPropertyRelative("note").stringValue = textures[i].name;
        }
    }

    // ---------- Knoepfe ----------

    private void SortByName()
    {
        TutorialBook book = (TutorialBook)target;
        Undo.RecordObject(book, "Tutorial sortieren");

        serializedObject.ApplyModifiedProperties();

        book.pages.Sort((a, b) =>
        {
            string na = a.image != null ? a.image.name : "";
            string nb = b.image != null ? b.image.name : "";
            return EditorUtility.NaturalCompare(na, nb);
        });

        EditorUtility.SetDirty(book);
        serializedObject.Update();
    }

    private void ImportFolder()
    {
        string abs = EditorUtility.OpenFolderPanel("Ordner mit Bildern waehlen (innerhalb von Assets)", Application.dataPath, "");

        if (string.IsNullOrEmpty(abs))
            return;

        if (!abs.StartsWith(Application.dataPath))
        {
            EditorUtility.DisplayDialog("Tutorial", "Der Ordner muss innerhalb des Assets-Ordners liegen.", "OK");
            return;
        }

        string rel = "Assets" + abs.Substring(Application.dataPath.Length);
        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { rel });
        List<Texture2D> found = new List<Texture2D>();

        for (int i = 0; i < guids.Length; i++)
        {
            Texture2D t = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guids[i]));

            if (t != null)
                found.Add(t);
        }

        found.Sort((a, b) => EditorUtility.NaturalCompare(a.name, b.name));
        AddTextures(found);
    }

    // Maximale Groesse 4096, keine Mip-Maps, keine Skalierung auf Zweierpotenzen: Folien bleiben scharf lesbar.
    private void OptimizeImports()
    {
        TutorialBook book = (TutorialBook)target;
        int changed = 0;

        for (int i = 0; i < book.pages.Count; i++)
        {
            Texture2D t = book.pages[i].image;

            if (t == null)
                continue;

            TextureImporter imp = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) as TextureImporter;

            if (imp == null)
                continue;

            imp.maxTextureSize = 4096;
            imp.mipmapEnabled = false;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            changed++;
        }

        Debug.Log("[Tutorial] Import-Einstellungen von " + changed + " Bildern angepasst.");
    }

    // ---------- Grosse Vorschau ----------

    private void DrawPreview()
    {
        TutorialBook book = (TutorialBook)target;

        if (book.pages == null || book.pages.Count == 0)
            return;

        previewIndex = Mathf.Clamp(previewIndex, 0, book.pages.Count - 1);

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("<", GUILayout.Width(40f)) && previewIndex > 0)
            previewIndex--;

        GUILayout.Label("Vorschau: Seite " + (previewIndex + 1) + " / " + book.pages.Count, EditorStyles.centeredGreyMiniLabel);

        if (GUILayout.Button(">", GUILayout.Width(40f)) && previewIndex < book.pages.Count - 1)
            previewIndex++;

        EditorGUILayout.EndHorizontal();

        Texture2D tex = book.pages[previewIndex].image;
        float w = EditorGUIUtility.currentViewWidth - 30f;
        float aspect = tex != null && tex.height > 0 ? (float)tex.width / tex.height : 16f / 9f;
        Rect r = GUILayoutUtility.GetRect(w, w / aspect);

        EditorGUI.DrawRect(r, new Color(0.12f, 0.12f, 0.12f));

        if (tex != null)
            GUI.DrawTexture(r, tex, ScaleMode.ScaleToFit);
    }
}
#endif