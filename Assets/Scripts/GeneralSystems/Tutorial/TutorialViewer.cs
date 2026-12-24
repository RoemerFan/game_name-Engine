using UnityEngine;

// =====================================================================
//  TutorialViewer: zeigt das TutorialBook im Settings-Menue (Reiter "Tutorial").
//  Wird von SettingsMenu aufgerufen (IMGUI). Blaettern mit den Knoepfen, Klick aufs Bild = naechste Seite.
// =====================================================================
public static class TutorialViewer
{
    private static TutorialBook book;
    private static string bookLanguage;
    private static int index;

    // Beim Oeffnen des Reiters aufrufen: laedt das Buch neu (Sprache kann sich geaendert haben).
    public static void Open()
    {
        bookLanguage = GameSettings.Language;
        book = TutorialBook.Find(bookLanguage);
        index = 0;
    }

    public static void Draw(GUIStyle label, GUIStyle button)
    {
        if (book == null || bookLanguage != GameSettings.Language)
            Open();

        if (book == null || book.pages == null || book.pages.Count == 0)
        {
            GUILayout.Label(Loc.T("tutorial.empty"), label);
            GUILayout.FlexibleSpace();
            return;
        }

        index = Mathf.Clamp(index, 0, book.pages.Count - 1);

        // Bildflaeche: nimmt allen freien Platz.
        Rect r = GUILayoutUtility.GetRect(10f, 10f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        Texture2D tex = book.pages[index].image;

        GUI.Box(r, GUIContent.none);

        if (tex != null)
            GUI.DrawTexture(r, tex, ScaleMode.ScaleToFit);

        // Klick aufs Bild: naechste Seite (am Ende wieder an den Anfang).
        if (Event.current.type == EventType.MouseDown && r.Contains(Event.current.mousePosition))
        {
            index = (index + 1) % book.pages.Count;
            Event.current.Use();
        }

        GUILayout.BeginHorizontal();

        if (MenuNav.Button(Loc.T("tutorial.prev"), button) && index > 0)
            index--;

        GUILayout.Label(Loc.T("tutorial.counter", index + 1, book.pages.Count), label, GUILayout.Width(150f));

        if (MenuNav.Button(Loc.T("tutorial.next"), button) && index < book.pages.Count - 1)
            index++;

        GUILayout.EndHorizontal();
    }
}