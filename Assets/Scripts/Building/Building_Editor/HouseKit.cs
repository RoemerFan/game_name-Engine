using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  HouseKit: Die Bausteinkiste fuer den Haus-Editor.
//  Anlegen: Project > Create > Factocreative > Haus > Kit.
//
//  - "Cell Size": Rastermass (Breite eines Wandstuecks) in Metern.
//  - "Floor Height": Hoehe einer Etage in Metern.
//  - "Modules": deine Baustein-Prefabs (mit HouseModule-Skript). Gibt es zu einer Art keinen Baustein, nimmt der Editor
//    einen einfachen Platzhalter aus Wuerfeln. So kannst du sofort loslegen und Modelle nach und nach ersetzen.
//  - Mehrere Bausteine derselben Art sind "Varianten" (im Editor waehlbar, z. B. verschiedene Fenster).
// =====================================================================
[CreateAssetMenu(menuName = "Factocreative/Haus/Kit", fileName = "HausKit")]
public class HouseKit : ScriptableObject
{
    [Min(0.5f)] public float cellSize = 2f;
    [Min(1f)] public float floorHeight = 3f;

    [Tooltip("Dicke der Platzhalter-Waende (Meter).")]
    [Min(0.05f)] public float wallThickness = 0.25f;

    [Header("Eigene Modelle anpassen (gilt fuer Bausteine, die bei 'Fit' / 'Auto Center' auf 'Inherit' stehen)")]
    [Tooltip("Wie eigene Modelle auf das Raster skaliert werden. None = so lassen, wie sie sind.")]
    public ModuleFit defaultFit = ModuleFit.None;

    [Tooltip("An: Modelle werden automatisch zentriert (Mitte in X/Z, Unterkante auf Bodenhoehe), egal wo ihr Pivot liegt.")]
    public bool defaultAutoCenter = false;

    public List<HouseModule> modules = new List<HouseModule>();

    // Alle Bausteine einer Art.
    public List<HouseModule> Of(HouseModuleKind kind)
    {
        List<HouseModule> list = new List<HouseModule>();

        foreach (HouseModule m in modules)
        {
            if (m != null && m.kind == kind)
                list.Add(m);
        }

        return list;
    }

    // Baustein der Art und Variante (zyklisch); null, wenn es keinen gibt.
    public HouseModule Get(HouseModuleKind kind, int variant)
    {
        List<HouseModule> list = Of(kind);

        if (list.Count == 0)
            return null;

        return list[Mathf.Abs(variant) % list.Count];
    }
}