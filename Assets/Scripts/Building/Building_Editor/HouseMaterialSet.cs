using System;
using System.Collections.Generic;
using UnityEngine;

// Die "Flaechen" eines Hauses: Jedes Modul sagt, welche seiner Teile Wand, Dach, Holz ... sind.
// Ein Material-Set legt fest, welches Material (Textur, Normal Map, Shader) zu welcher Flaeche gehoert.
public enum HouseSurface
{
    Wall,    // Wandflaeche (Putz, Ziegel ...)
    Trim,    // Zierleisten, Fensterrahmen, Ecken
    Roof,    // Dach
    Floor,   // Boden / Decke
    Wood,    // Holz (Balken, Laeden)
    Glass,   // Fensterglas
    Door,    // Tuerblatt
    Stone    // Sockel, Schornstein, Stein
}

// Ein Satz Materialien fuer ein Haus ("Stil"). Mehrere Saetze erlauben unterschiedlich bemalte Waende am selben Haus
// (z. B. Ziegel vorn, Putz hinten). Anlegen: Rechtsklick im Project > Create > Factocreative > Haus > Material-Set.
[CreateAssetMenu(menuName = "Factocreative/Haus/Material-Set", fileName = "HausMaterialSet")]
public class HouseMaterialSet : ScriptableObject
{
    [Serializable]
    public class Entry
    {
        public HouseSurface surface;
        public Material material;
    }

    public List<Entry> entries = new List<Entry>();

    // Material einer Flaeche (null, wenn keines eingetragen ist).
    public Material Get(HouseSurface surface)
    {
        foreach (Entry e in entries)
        {
            if (e != null && e.surface == surface)
                return e.material;
        }

        return null;
    }

    // Setzt das Material einer Flaeche.
    public void Set(HouseSurface surface, Material material)
    {
        foreach (Entry e in entries)
        {
            if (e != null && e.surface == surface)
            {
                e.material = material;
                return;
            }
        }

        Entry n = new Entry();
        n.surface = surface;
        n.material = material;
        entries.Add(n);
    }
}