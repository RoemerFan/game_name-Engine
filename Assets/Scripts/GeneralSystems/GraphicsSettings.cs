using System;
using UnityEngine;

// Grafik-Einstellungen mit Voreinstellungen (Minimal / Standard / Maximal / Benutzerdefiniert).
// Die Werte werden gespeichert (PlayerPrefs) und beim Spielstart automatisch angewendet - dieses Skript
// muss nirgends in der Szene haengen. Das Einstellungsmenue (Reiter "Grafik") aendert sie.
//
// Wirkt auf:
//   - Schatten (Qualitaet, Entfernung, Kaskaden) ueber QualitySettings
//   - Vegetation (an/aus, Reichweite, Graswuchs-Dichte, Baumschatten) ueber das VegetationSystem
public static class GraphicsSettings
{
    public const int PresetMin = 0;
    public const int PresetStandard = 1;
    public const int PresetMax = 2;
    public const int PresetCustom = 3;
    public const int DefaultPreset = PresetStandard;

    // 0 = aus, 1 = harte Schatten, 2 = weiche Schatten
    public const int ShadowOff = 0;
    public const int ShadowHard = 1;
    public const int ShadowSoft = 2;

    // Wird nach jeder Aenderung ausgeloest (das VegetationSystem uebernimmt dann die Werte).
    public static event Action Changed;

    private struct Values
    {
        public int shadowMode;
        public float shadowDistance;
        public int cascades;          // 1, 2 oder 4
        public bool vegetation;
        public float vegRange;        // Faktor auf alle Reichweiten (1 = wie im Inspector)
        public float grassDensity;    // Faktor auf die Graswuchs-Dichte
        public bool treeShadows;
        public int viewRadius;        // Sichtweite des Gelaendes in Chunks
        public bool farTerrain;       // Fernsicht-Gelaende (grobes Netz bis zum Horizont)
        public float farDistance;     // dessen Reichweite in Metern
    }

    // Sichtweite des Gelaendes in Chunks (ein Chunk = 16 Zellen, bei 0,5 m also 8 m). Obergrenze nur zur Sicherheit.
    public const int MinViewRadius = 4;
    public const int MaxViewRadius = 200;

    private const string Prefix = "Gfx.";

    private static bool loaded;
    private static int preset = DefaultPreset;
    private static Values cur;

    // ---------- Voreinstellungen ----------

    private static Values PresetValues(int p)
    {
        Values v = new Values();

        if (p == PresetMin)
        {
            v.shadowMode = ShadowOff; v.shadowDistance = 30f; v.cascades = 1;
            v.vegetation = true; v.vegRange = 0.5f; v.grassDensity = 0.4f; v.treeShadows = false; v.viewRadius = 6; v.farTerrain = false; v.farDistance = 1500f;
        }
        else if (p == PresetMax)
        {
            v.shadowMode = ShadowSoft; v.shadowDistance = 120f; v.cascades = 4;
            v.vegetation = true; v.vegRange = 1.3f; v.grassDensity = 1.3f; v.treeShadows = true; v.viewRadius = 20; v.farTerrain = true; v.farDistance = 8000f;
        }
        else
        {
            v.shadowMode = ShadowHard; v.shadowDistance = 60f; v.cascades = 2;
            v.vegetation = true; v.vegRange = 1f; v.grassDensity = 1f; v.treeShadows = true; v.viewRadius = 10; v.farTerrain = true; v.farDistance = 4000f;
        }

        return v;
    }

    // ---------- Laden / Speichern ----------

    private static void Load()
    {
        if (loaded)
            return;

        loaded = true;
        preset = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Preset", DefaultPreset), PresetMin, PresetCustom);

        Values d = PresetValues(preset == PresetCustom ? PresetStandard : preset);
        cur.shadowMode = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "ShadowMode", d.shadowMode), 0, 2);
        cur.shadowDistance = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "ShadowDistance", d.shadowDistance), 10f, 200f);
        cur.cascades = Normalize(PlayerPrefs.GetInt(Prefix + "Cascades", d.cascades));
        cur.vegetation = PlayerPrefs.GetInt(Prefix + "Vegetation", d.vegetation ? 1 : 0) != 0;
        cur.vegRange = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "VegRange", d.vegRange), 0.3f, 4f);
        cur.grassDensity = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "GrassDensity", d.grassDensity), 0.2f, 1.5f);
        cur.treeShadows = PlayerPrefs.GetInt(Prefix + "TreeShadows", d.treeShadows ? 1 : 0) != 0;
        cur.viewRadius = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "ViewRadius", d.viewRadius), MinViewRadius, MaxViewRadius);
        cur.farTerrain = PlayerPrefs.GetInt(Prefix + "FarTerrain", d.farTerrain ? 1 : 0) != 0;
        cur.farDistance = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "FarDistance", d.farDistance), 500f, 30000f);
    }

    private static void Save()
    {
        PlayerPrefs.SetInt(Prefix + "Preset", preset);
        PlayerPrefs.SetInt(Prefix + "ShadowMode", cur.shadowMode);
        PlayerPrefs.SetFloat(Prefix + "ShadowDistance", cur.shadowDistance);
        PlayerPrefs.SetInt(Prefix + "Cascades", cur.cascades);
        PlayerPrefs.SetInt(Prefix + "Vegetation", cur.vegetation ? 1 : 0);
        PlayerPrefs.SetFloat(Prefix + "VegRange", cur.vegRange);
        PlayerPrefs.SetFloat(Prefix + "GrassDensity", cur.grassDensity);
        PlayerPrefs.SetInt(Prefix + "TreeShadows", cur.treeShadows ? 1 : 0);
        PlayerPrefs.SetInt(Prefix + "ViewRadius", cur.viewRadius);
        PlayerPrefs.SetInt(Prefix + "FarTerrain", cur.farTerrain ? 1 : 0);
        PlayerPrefs.SetFloat(Prefix + "FarDistance", cur.farDistance);
    }

    private static int Normalize(int c)
    {
        return c >= 4 ? 4 : (c >= 2 ? 2 : 1);
    }

    // Beim Spielstart einmal anwenden (ohne dass ein Objekt in der Szene noetig ist).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        Load();
        Apply();
    }

    private static void Apply()
    {
        QualitySettings.shadows = cur.shadowMode == ShadowOff ? ShadowQuality.Disable
                                : cur.shadowMode == ShadowHard ? ShadowQuality.HardOnly
                                : ShadowQuality.All;
        QualitySettings.shadowDistance = cur.shadowDistance;
        QualitySettings.shadowCascades = cur.cascades == 1 ? 0 : cur.cascades;
    }

    private static void Commit(bool toCustom)
    {
        if (toCustom)
            preset = PresetCustom;

        Save();
        Apply();

        if (Changed != null)
            Changed();
    }

    // ---------- Zugriff ----------

    public static int Preset { get { Load(); return preset; } }

    // Voreinstellung waehlen. "Benutzerdefiniert" behaelt die aktuellen Werte, damit man sie weiter anpassen kann.
    public static void SelectPreset(int p)
    {
        Load();
        p = Mathf.Clamp(p, PresetMin, PresetCustom);

        if (p == PresetCustom)
        {
            preset = PresetCustom;
            Commit(false);
            return;
        }

        cur = PresetValues(p);
        preset = p;
        Commit(false);
    }

    public static void ResetToDefault() { SelectPreset(DefaultPreset); }

    public static int ShadowMode
    {
        get { Load(); return cur.shadowMode; }
        set { Load(); value = Mathf.Clamp(value, 0, 2); if (value == cur.shadowMode) return; cur.shadowMode = value; Commit(true); }
    }

    public static float ShadowDistance
    {
        get { Load(); return cur.shadowDistance; }
        set { Load(); value = Mathf.Clamp(value, 10f, 200f); if (Mathf.Approximately(value, cur.shadowDistance)) return; cur.shadowDistance = value; Commit(true); }
    }

    // 1, 2 oder 4
    public static int Cascades
    {
        get { Load(); return cur.cascades; }
        set { Load(); value = Normalize(value); if (value == cur.cascades) return; cur.cascades = value; Commit(true); }
    }

    public static bool Vegetation
    {
        get { Load(); return cur.vegetation; }
        set { Load(); if (value == cur.vegetation) return; cur.vegetation = value; Commit(true); }
    }

    // Faktor auf alle Vegetations-Reichweiten (0,3 bis 4)
    public static float VegetationRange
    {
        get { Load(); return cur.vegRange; }
        set { Load(); value = Mathf.Clamp(value, 0.3f, 4f); if (Mathf.Approximately(value, cur.vegRange)) return; cur.vegRange = value; Commit(true); }
    }

    // Faktor auf die Graswuchs-Dichte (0,2 bis 1,5)
    public static float GrassDensity
    {
        get { Load(); return cur.grassDensity; }
        set { Load(); value = Mathf.Clamp(value, 0.2f, 1.5f); if (Mathf.Approximately(value, cur.grassDensity)) return; cur.grassDensity = value; Commit(true); }
    }

    // Sichtweite des Gelaendes in Chunks (4 bis 200)
    public static int ViewRadius
    {
        get { Load(); return cur.viewRadius; }
        set { Load(); value = Mathf.Clamp(value, MinViewRadius, MaxViewRadius); if (value == cur.viewRadius) return; cur.viewRadius = value; Commit(true); }
    }

    // Fernsicht-Gelaende (grobes Netz hinter den echten Chunks) an/aus
    public static bool FarTerrain
    {
        get { Load(); return cur.farTerrain; }
        set { Load(); if (value == cur.farTerrain) return; cur.farTerrain = value; Commit(true); }
    }

    // Reichweite des Fernsicht-Gelaendes in Metern (500 bis 30000)
    public static float FarDistance
    {
        get { Load(); return cur.farDistance; }
        set { Load(); value = Mathf.Clamp(value, 500f, 30000f); if (Mathf.Approximately(value, cur.farDistance)) return; cur.farDistance = value; Commit(true); }
    }

    public static bool TreeShadows
    {
        get { Load(); return cur.treeShadows; }
        set { Load(); if (value == cur.treeShadows) return; cur.treeShadows = value; Commit(true); }
    }
}