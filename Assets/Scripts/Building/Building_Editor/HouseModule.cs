using System;
using System.Collections.Generic;
using UnityEngine;

// Art eines Bausteins.
public enum HouseModuleKind
{
    Wall,     // Wand (steht auf einer Zellenkante)
    Door,     // Wand mit Tuer
    Window,   // Wand mit Fenster
    Floor,    // Boden-/Deckenplatte (liegt in einer Zelle)

    // --- Neu: Objekte (stehen auf einer Zelle, mit Richtung) ---
    Stairs,   // Treppe ueber zwei Zellen
    Chimney,  // Schornstein
    Dormer,   // Gaube (auf dem Dach)
    Balcony,  // Balkon (aussen an einer Zelle)
    Canopy,   // Vordach (aussen an einer Zelle)

    // --- Neu: automatische Zierteile ---
    Corner,   // Eckpfosten (an Wandecken)
    Plinth,   // Sockel (unten an Aussenwaenden)

    // --- Neu: Moebel (stehen auf einer Zelle, "Richtung" = Blickrichtung/Vorderseite) ---
    Bed,      // Bett
    Table,    // Tisch
    Chair,    // Stuhl
    Stove,    // Ofen / Herd
    Shelf,    // Regal (steht an der Wand)
    Chest     // Truhe
}

// Wie ein Baustein auf das Raster des Kits skaliert wird.
public enum ModuleFit
{
    Inherit,      // Einstellung des Kits benutzen
    None,         // nicht skalieren
    Width,        // nur die Breite an die Zellgroesse anpassen (Wand/Tuer/Fenster: X; Boden: X und Z)
    WidthHeight,  // Breite UND Hoehe anpassen (Hoehe = Etagenhoehe); Dicke bleibt
    Uniform       // gleichmaessig skalieren, sodass die Breite passt (Proportionen bleiben)
}

public enum ModuleOption
{
    Inherit,
    Off,
    On
}

// =====================================================================
//  HouseModule: Dieses Skript kommt auf das Prefab eines Bausteins (Wand, Tuer, Fenster, Boden).
//
//  Regeln fuer deine Modelle (damit sie im Haus-Editor passen):
//   - Ursprung (Pivot) unten in der Mitte des Bausteins.
//   - Wand/Tuer/Fenster: Breite = "Cell Size" des Kits (Standard 2 m) entlang der X-Achse, Hoehe = "Floor Height"
//     (Standard 3 m), Dicke entlang Z. Die AUSSENSEITE zeigt nach +Z (blaue Achse).
//   - Treppe: Ursprung in der Mitte der START-Zelle am Boden; die Treppe steigt nach +Z ueber zwei Zellen
//     (Laenge 2 x Cell Size) bis auf Floor Height.
//   - Schornstein: Ursprung unten in der Mitte; wird in Deckenhoehe der obersten Etage aufgesetzt.
//   - Gaube: Ursprung unten in der Mitte, steht auf der Dachflaeche, Vorderseite +Z.
//   - Balkon / Vordach: Ursprung in der Mitte der Zellenkante (Aussenwand), Bodenhoehe; es ragt nach +Z nach aussen.
//   - Eckpfosten: Ursprung am Rasterpunkt (Wandecke) auf Bodenhoehe, Hoehe = Floor Height.
//   - Sockel: wie eine Wand (X entlang der Kante, Aussenseite +Z), Ursprung auf Bodenhoehe.
//   - Moebel (Bett, Tisch, Stuhl, Ofen, Regal, Truhe): Ursprung in der Mitte der Zelle am Boden, Vorderseite +Z.
//     Bett und Regal stehen mit dem Ruecken an der Wand (Ruecken = -Z).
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

    [Header("Groesse und Lage (fuer Modelle, die nicht genau ins Raster passen)")]
    [Tooltip("Inherit = Einstellung des Kits. Skaliert das Modell auf die Zellgroesse bzw. Etagenhoehe des Kits.")]
    public ModuleFit fit = ModuleFit.Inherit;

    [Tooltip("Inherit = Einstellung des Kits. On = Modell wird zentriert (Mitte in X/Z, Unterkante auf dem Boden), egal wo sein Pivot ist.")]
    public ModuleOption autoCenter = ModuleOption.Inherit;

    [Tooltip("Zusaetzlicher Faktor nach dem Anpassen (z. B. 1.1 in Z fuer dickere Waende). Standard: 1, 1, 1.")]
    public Vector3 extraScale = Vector3.one;

    [Tooltip("Zusaetzliche Verschiebung in Metern (x = seitlich, y = hoch, z = nach aussen).")]
    public Vector3 extraOffset = Vector3.zero;

    public List<Slot> slots = new List<Slot>();

    // Gesamtgroesse aller Renderer des Objekts (in Metern, in Weltausrichtung bei Nullrotation).
    public static bool MeasureBounds(GameObject go, out Bounds bounds)
    {
        bounds = new Bounds(Vector3.zero, Vector3.zero);
        bool any = false;

        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer)
                continue;

            if (!any)
            {
                bounds = r.bounds;
                any = true;
            }
            else
            {
                bounds.Encapsulate(r.bounds);
            }
        }

        return any;
    }

    // Skalierungsfaktoren (je Achse), damit das Modell zum Raster passt. size = gemessene Groesse.
    public static Vector3 FitFactors(HouseModuleKind kind, ModuleFit mode, Vector3 size, float cell, float floorHeight, float plinthHeight)
    {
        Vector3 f = Vector3.one;

        if (mode == ModuleFit.None || mode == ModuleFit.Inherit || size.x < 0.001f)
            return f;

        float fx = cell / size.x;

        if (mode == ModuleFit.Uniform)
        {
            // Floor/Treppe: Breite entscheidet ebenfalls
            return new Vector3(fx, fx, fx);
        }

        bool full = mode == ModuleFit.WidthHeight;

        switch (kind)
        {
            case HouseModuleKind.Wall:
            case HouseModuleKind.Door:
            case HouseModuleKind.Window:
                f.x = fx;
                if (full && size.y > 0.001f) f.y = floorHeight / size.y;
                break;

            case HouseModuleKind.Plinth:
                f.x = fx;
                if (full && size.y > 0.001f) f.y = plinthHeight / size.y;
                break;

            case HouseModuleKind.Floor:
                f.x = fx;
                if (size.z > 0.001f) f.z = cell / size.z;
                break;

            case HouseModuleKind.Corner:
                if (full && size.y > 0.001f) f.y = floorHeight / size.y;
                break;

            case HouseModuleKind.Stairs:
                f.x = fx;
                if (size.z > 0.001f) f.z = 2f * cell / size.z;
                if (full && size.y > 0.001f) f.y = floorHeight / size.y;
                break;

            case HouseModuleKind.Balcony:
            case HouseModuleKind.Canopy:
                f.x = fx;
                break;
        }

        return f;
    }

    // Gibt im Console-Fenster die Groesse des Modells aus und sagt, ob es zum Raster des Kits passt.
    [ContextMenu("Groesse messen")]
    private void LogSize()
    {
        GameObject tmp = Instantiate(gameObject);
        tmp.transform.position = Vector3.zero;
        tmp.transform.rotation = Quaternion.identity;
        Bounds b;
        bool ok = MeasureBounds(tmp, out b);
        DestroyImmediate(tmp);

        if (!ok)
        {
            Debug.Log(name + ": keine Renderer gefunden.");
            return;
        }

        Debug.Log(name + ": Groesse " + b.size.x.ToString("0.00") + " x " + b.size.y.ToString("0.00") + " x " + b.size.z.ToString("0.00")
            + " m (Breite x Hoehe x Tiefe). Mitte bei x=" + b.center.x.ToString("0.00") + ", z=" + b.center.z.ToString("0.00") + ", Unterkante y=" + b.min.y.ToString("0.00")
            + ". Passt es nicht zum Raster, stelle 'Fit' auf Width oder WidthHeight und ggf. 'Auto Center' auf On.");
    }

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