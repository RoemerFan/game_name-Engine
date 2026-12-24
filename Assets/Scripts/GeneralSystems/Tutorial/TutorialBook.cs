using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  TutorialBook: das Tutorial als Folge von Bildseiten (z. B. exportierte PowerPoint-Folien).
//
//  Anlegen: Im Project-Fenster Rechtsklick -> Create -> Factocreative -> Tutorial-Buch.
//  Die Datei muss in einem Ordner namens "Resources" liegen (z. B. Assets/Resources/Tutorial/Tutorial.asset),
//  damit das Spiel sie findet. Bilder einfach in die Liste ziehen; Reihenfolge per Ziehen aendern
//  (siehe Editor-Ansicht in Assets/Editor/TutorialBookEditor.cs).
//
//  Mehrere Sprachen: lege je Sprache ein eigenes Buch an und trage den Sprachcode ein (de, en, es).
//  Ein Buch ohne Sprachcode gilt fuer alle Sprachen, fuer die es kein eigenes gibt.
//  Im Spiel erscheinen die Seiten im Settings-Menue im Reiter "Tutorial".
// =====================================================================
[CreateAssetMenu(fileName = "Tutorial", menuName = "Factocreative/Tutorial-Buch")]
public class TutorialBook : ScriptableObject
{
    [System.Serializable]
    public class Page
    {
        [Tooltip("Das Bild der Seite (z. B. PNG einer PowerPoint-Folie).")]
        public Texture2D image;

        [Tooltip("Nur zur Orientierung im Editor (wird im Spiel nicht angezeigt).")]
        public string note;
    }

    [Tooltip("Sprachcode (de, en, es ...). Leer = gilt fuer alle Sprachen ohne eigenes Buch.")]
    public string languageCode = "";

    [Tooltip("Die Seiten in der Reihenfolge, in der sie im Spiel erscheinen.")]
    public List<Page> pages = new List<Page>();

    // Sucht das Buch fuer die aktuelle Sprache (null = keins vorhanden).
    public static TutorialBook Find(string language)
    {
        TutorialBook[] books = Resources.LoadAll<TutorialBook>("");
        TutorialBook generic = null;

        for (int i = 0; i < books.Length; i++)
        {
            string code = books[i].languageCode == null ? "" : books[i].languageCode.Trim().ToLowerInvariant();

            if (code == language)
                return books[i];

            if (code.Length == 0 && generic == null)
                generic = books[i];
        }

        return generic;
    }
}