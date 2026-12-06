using System;
using System.Collections.Generic;
using UnityEngine;

// Art eines Bausteins.
public enum HouseModuleKind
{
    Wall,     // Wand (steht auf einer Zellenkante)
    Door,     // Wand mit Tuer
    Window,   // Wand mit Fenster
    Floor     // Boden-/Deckenplatte (liegt in einer Zelle)
}

// =====================================================================
//  HouseModule: Dieses Skript kommt auf das Prefab eines Bausteins (Wand, Tuer, Fenster, Boden).
//
//  Regeln fuer deine Modelle (damit sie im Haus-Editor passen):
//   - Ursprung (Pivot) unten in der Mitte des Bausteins.
//   - Wand/Tuer/Fenster: Breite = "Cell Size" des Kits (Standard 2 m) entlang der X-Achse, Hoehe = "Floor Height"
//     (Standard 3 m), Dicke entlang Z. Die AUSSENSEITE zeigt nach +Z (blaue Achse).
//   - Boden: Kantenlaenge = Cell Size in X und Z, Oberseite bei Y = 0, die Platte liegt also unter dem Ursprung.
//   - Die Teile, die je nach Haus-Stil anders aussehen sollen, tragst du unter "Slots" ein:
//     Flaeche (Wand, Dach, Holz ...), Renderer und welches Material des Renderers (Index, meist 0).
//     Tipp: Rechtsklick auf den Titel des Skripts > "Slots aus Renderern erzeugen".
// =====================================================================
public class HouseModule : MonoBehaviour
{
    [Serializable]
    public class Slot
    {
        public HouseSurface surface = HouseSurface.Wall;
        public Renderer renderer;
        [Tooltip("Welches Material des Renderers ersetzt wird (0 = das erste).")]
        public int materialIndex = 0;
    }

    public HouseModuleKind kind = HouseModuleKind.Wall;
    public List<Slot> slots = new List<Slot>();

    // Setzt die Materialien aus dem Set ein.
    public void Apply(HouseMaterialSet set)
    {
        if (set == null)
            return;

        foreach (Slot s in slots)
        {
            if (s == null || s.renderer == null)
                continue;

            Material m = set.Get(s.surface);

            if (m == null)
                continue;

            Material[] arr = s.renderer.sharedMaterials;

            if (s.materialIndex < 0 || s.materialIndex >= arr.Length)
                continue;

            arr[s.materialIndex] = m;
            s.renderer.sharedMaterials = arr;
        }
    }

    // Hilfe im Editor: Legt fuer jedes Material jedes Renderers einen Slot an (alles als "Wand"; danach anpassen).
    [ContextMenu("Slots aus Renderern erzeugen")]
    private void CreateSlots()
    {
        slots.Clear();

        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            int n = r.sharedMaterials.Length;

            for (int i = 0; i < n; i++)
            {
                Slot s = new Slot();
                s.renderer = r;
                s.materialIndex = i;
                slots.Add(s);
            }
        }
    }
}