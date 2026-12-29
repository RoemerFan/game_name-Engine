using UnityEngine;

// =====================================================================
//  TutorialViewer: zeigt das TutorialBook im Settings-Menue (Reiter "Tutorial").
//  Wird von SettingsMenu aufgerufen (IMGUI). Blaettern mit den Knoepfen, Blaettern nur mit den Knoepfen, Mausrad = zoomen, Ziehen = verschieben, Rechtsklick = Zoom zurueck.
// =====================================================================
public static class TutorialViewer
{
    private static TutorialBook book;
    private static string bookLanguage;
    private static int index;

    // Zoom und Verschiebung des Bildes (Mausrad, Ziehen).
    private const float ZoomStep = 1.25f;
    private const float MaxZoom = 6f;
    private static float zoom = 1f;
    private static Vector2 pan;
    private static int shownIndex = -1;
    private static bool dragging;

    // Beim Oeffnen des Reiters aufrufen: laedt das Buch neu (Sprache kann sich geaendert haben).
    public static void Open()
    {
        bookLanguage = GameSettings.Language;
        book = TutorialBook.Find(bookLanguage);
        index = 0;
        shownIndex = -1;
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

        if (index != shownIndex)
        {
            // Neue Seite: Zoom zuruecksetzen.
            shownIndex = index;
            zoom = 1f;
            pan = Vector2.zero;
        }

        GUI.Box(r, GUIContent.none);

        if (tex != null)
        {
            // Rechteck, in das das Bild bei Zoom 1 passt (Seitenverhaeltnis bleibt).
            float aspect = (float)tex.width / Mathf.Max(1, tex.height);
            float w = r.width;
            float h = w / aspect;

            if (h > r.height)
            {
                h = r.height;
                w = h * aspect;
            }

            Vector2 fitCenter = r.center;
            Event e = Event.current;

            // Mausrad: zoomen, und zwar auf die Stelle unter dem Mauszeiger.
            if (e.type == EventType.ScrollWheel && r.Contains(e.mousePosition))
            {
                float oldZoom = zoom;
                zoom = Mathf.Clamp(zoom * (e.delta.y < 0f ? ZoomStep : 1f / ZoomStep), 1f, MaxZoom);

                Vector2 center = fitCenter + pan;
                center = e.mousePosition + (center - e.mousePosition) * (zoom / oldZoom);
                pan = center - fitCenter;
                e.Use();
            }

            // Ziehen mit gedrueckter Maustaste: Bild verschieben. Rechtsklick: Zoom zuruecksetzen.
            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition))
            {
                if (e.button == 1)
                {
                    zoom = 1f;
                    pan = Vector2.zero;
                }
                else
                {
                    dragging = true;
                }

                e.Use();
            }
            else if (e.type == EventType.MouseDrag && dragging)
            {
                pan += e.delta;
                e.Use();
            }
            else if (e.type == EventType.MouseUp && dragging)
            {
                dragging = false;
                e.Use();
            }

            // Verschiebung begrenzen: Das Bild fuellt die Flaeche, solange es groesser ist.
            float zw = w * zoom;
            float zh = h * zoom;
            float maxX = Mathf.Max(0f, (zw - r.width) * 0.5f);
            float maxY = Mathf.Max(0f, (zh - r.height) * 0.5f);
            pan.x = Mathf.Clamp(pan.x, -maxX, maxX);
            pan.y = Mathf.Clamp(pan.y, -maxY, maxY);

            if (zoom <= 1.001f)
                pan = Vector2.zero;

            Rect image = new Rect(fitCenter.x + pan.x - zw * 0.5f, fitCenter.y + pan.y - zh * 0.5f, zw, zh);

            // Alles ausserhalb der Flaeche abschneiden.
            GUI.BeginClip(r);
            GUI.DrawTexture(new Rect(image.x - r.x, image.y - r.y, image.width, image.height), tex, ScaleMode.StretchToFill);
            GUI.EndClip();

            if (e.type == EventType.Repaint)
                GUI.Label(new Rect(r.x + 8f, r.yMax - 26f, r.width - 16f, 22f),
                    Loc.T("tutorial.zoomhint", Mathf.RoundToInt(zoom * 100f)), label);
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