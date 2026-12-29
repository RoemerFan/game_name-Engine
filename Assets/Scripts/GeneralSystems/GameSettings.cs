using System;
using UnityEngine;

// Zentrale Spiel-Einstellungen (gespeichert, bleiben nach dem Neustart erhalten)
// plus Hilfsfunktionen, mit denen alle Info-Texte im Spiel gezeichnet werden.
// Alle Skripte, die Texte anzeigen, benutzen diese Funktionen. Dadurch wirkt
// die Einstellung "Textgroesse" ueberall gleichzeitig.
public static class GameSettings
{
    // ---------- Textgroesse ----------

    public const float MinTextScale = 0.75f;
    public const float MaxTextScale = 3f;
    public const float DefaultTextScale = 1.5f;

    const string TextScaleKey = "Settings.TextScale";

    static float textScale = -1f;

    // Wird ausgeloest, wenn eine Einstellung geaendert wurde.
    public static event Action Changed;

    // Faktor fuer alle Texte: 1 = Normalgroesse, 2 = doppelt so gross.
    public static float TextScale
    {
        get
        {
            if (textScale < 0f)
                textScale = Mathf.Clamp(
                    PlayerPrefs.GetFloat(TextScaleKey, DefaultTextScale),
                    MinTextScale, MaxTextScale);

            return textScale;
        }
        set
        {
            value = Mathf.Clamp(value, MinTextScale, MaxTextScale);

            if (Mathf.Approximately(value, textScale))
                return;

            textScale = value;
            PlayerPrefs.SetFloat(TextScaleKey, value);

            if (Changed != null)
                Changed();
        }
    }

    // ---------- Sprache ----------

    const string LanguageKey = "Settings.Language";

    static string language;

    // Im Inspector des Hauptmenues einstellbar (MainMenu > Standardsprache). Leer = automatisch nach der Sprache des Computers.
    static string configuredDefaultLanguage = "";

    // Sprache, die beim ersten Start gilt und auf die "Zuruecksetzen" zurueckstellt.
    public static string DefaultLanguage
    {
        get
        {
            if (!string.IsNullOrEmpty(configuredDefaultLanguage))
                return configuredDefaultLanguage;

            switch (Application.systemLanguage)
            {
                case SystemLanguage.German: return "de";
                case SystemLanguage.Spanish: return "es";
                default: return "en";   // alle anderen: Englisch ist fuer die meisten verstaendlich
            }
        }
    }

    // Vom Hauptmenue beim Start aufgerufen. Hat der Spieler noch keine Sprache gewaehlt, gilt sofort die neue Standardsprache.
    public static void SetConfiguredDefaultLanguage(string code)
    {
        configuredDefaultLanguage = code == null ? "" : code.Trim().ToLowerInvariant();

        if (string.IsNullOrEmpty(PlayerPrefs.GetString(LanguageKey, "")))
        {
            language = null;

            if (Changed != null)
                Changed();
        }
    }

    // Code der gewaehlten Sprache, z. B. "de" oder "en" (siehe Loc.cs).
    public static string Language
    {
        get
        {
            if (language == null)
            {
                string stored = PlayerPrefs.GetString(LanguageKey, "");

                // Erster Start (noch nichts gespeichert): Standardsprache.
                if (string.IsNullOrEmpty(stored))
                    stored = DefaultLanguage;

                language = stored;
            }

            return language;
        }
        set
        {
            if (value == language)
                return;

            language = value;
            PlayerPrefs.SetString(LanguageKey, value);

            if (Changed != null)
                Changed();
        }
    }

    // ---------- FPS-Anzeige ----------

    // 0 = aus, 1 = nur FPS, 2 = FPS und Bildzeit in Millisekunden.
    public const int FpsOff = 0;
    public const int FpsSimple = 1;
    public const int FpsDetailed = 2;
    public const int DefaultFpsMode = FpsSimple;

    public const bool DefaultAutoSaveOnMenu = true;

    const string AutoSaveOnMenuKey = "Settings.AutoSaveOnMenu";

    // Beim Zurueckkehren ins Hauptmenue automatisch speichern (Autospeicher-Platz). Wird gespeichert.
    public static bool AutoSaveOnMenu
    {
        get { return PlayerPrefs.GetInt(AutoSaveOnMenuKey, DefaultAutoSaveOnMenu ? 1 : 0) != 0; }
        set { PlayerPrefs.SetInt(AutoSaveOnMenuKey, value ? 1 : 0); }
    }

    // Hinweise zur Steuerung unten links im Spiel ("Menue: Esc, Tutorial: T", Controller).
    public const bool DefaultShowControlHints = true;
    const string ControlHintsKey = "Settings.ShowControlHints";

    public static bool ShowControlHints
    {
        get { return PlayerPrefs.GetInt(ControlHintsKey, DefaultShowControlHints ? 1 : 0) != 0; }
        set { PlayerPrefs.SetInt(ControlHintsKey, value ? 1 : 0); }
    }

    // Fadenkreuz in der Bildschirmmitte.
    public const bool DefaultShowCrosshair = true;
    const string CrosshairKey = "Settings.ShowCrosshair";

    public static bool ShowCrosshair
    {
        get { return PlayerPrefs.GetInt(CrosshairKey, DefaultShowCrosshair ? 1 : 0) != 0; }
        set { PlayerPrefs.SetInt(CrosshairKey, value ? 1 : 0); }
    }

    // Linkshaender: Gegenstaende werden in der linken Hand (links im Bild) gehalten, die zweite Hand ist rechts.
    public const bool DefaultLeftHanded = false;
    const string LeftHandedKey = "Settings.LeftHanded";

    public static bool LeftHanded
    {
        get { return PlayerPrefs.GetInt(LeftHandedKey, DefaultLeftHanded ? 1 : 0) != 0; }
        set { PlayerPrefs.SetInt(LeftHandedKey, value ? 1 : 0); }
    }

    // Kugel, die beim Abbauen die Grabstelle zeigt.
    public const bool DefaultShowDigSphere = true;
    const string DigSphereKey = "Settings.ShowDigSphere";

    public static bool ShowDigSphere
    {
        get { return PlayerPrefs.GetInt(DigSphereKey, DefaultShowDigSphere ? 1 : 0) != 0; }
        set { PlayerPrefs.SetInt(DigSphereKey, value ? 1 : 0); }
    }

    // Ganze Bedienoberflaeche ausblenden (z. B. fuer Bilder und Videos). Menues bleiben sichtbar.
    public const bool DefaultHideHud = false;
    const string HideHudKey = "Settings.HideHud";

    public static bool HideHud
    {
        get { return PlayerPrefs.GetInt(HideHudKey, DefaultHideHud ? 1 : 0) != 0; }
        set { PlayerPrefs.SetInt(HideHudKey, value ? 1 : 0); }
    }

    // Infotexte ueber Maschinen (Kessel, Batterie, Pumpe ...), wenn man sie ansieht.
    public const bool DefaultShowMachineInfo = true;
    const string MachineInfoKey = "Settings.ShowMachineInfo";

    public static bool ShowMachineInfo
    {
        get { return PlayerPrefs.GetInt(MachineInfoKey, DefaultShowMachineInfo ? 1 : 0) != 0; }
        set { PlayerPrefs.SetInt(MachineInfoKey, value ? 1 : 0); }
    }

    const string FpsModeKey = "Settings.FpsMode";

    static int fpsMode = -1;

    // Wie die FPS-Anzeige oben rechts aussieht (wird gespeichert).
    public static int FpsMode
    {
        get
        {
            if (fpsMode < 0)
                fpsMode = Mathf.Clamp(PlayerPrefs.GetInt(FpsModeKey, DefaultFpsMode), FpsOff, FpsDetailed);

            return fpsMode;
        }
        set
        {
            value = Mathf.Clamp(value, FpsOff, FpsDetailed);

            if (value == fpsMode)
                return;

            fpsMode = value;
            PlayerPrefs.SetInt(FpsModeKey, value);

            if (Changed != null)
                Changed();
        }
    }

    // ---------- Maximale Bildrate ----------

    public const int MaxFpsVsync = -1;       // an die Bildschirmfrequenz gekoppelt (VSync)
    public const int MaxFpsUnlimited = 0;    // keine Grenze
    public const int MinFpsCap = 30;
    public const int MaxFpsCap = 240;
    public const int DefaultMaxFps = MaxFpsVsync;

    const string MaxFpsKey = "Settings.MaxFps";

    static int maxFps = int.MinValue;

    // -1 = VSync, 0 = unbegrenzt, sonst die Obergrenze in FPS (30 bis 240). Wird gespeichert und sofort angewendet.
    public static int MaxFps
    {
        get
        {
            if (maxFps == int.MinValue)
                maxFps = ClampFps(PlayerPrefs.GetInt(MaxFpsKey, DefaultMaxFps));

            return maxFps;
        }
        set
        {
            value = ClampFps(value);

            if (value == maxFps)
                return;

            maxFps = value;
            PlayerPrefs.SetInt(MaxFpsKey, value);
            ApplyFrameRate();

            if (Changed != null)
                Changed();
        }
    }

    static int ClampFps(int v)
    {
        if (v <= MaxFpsVsync)
            return MaxFpsVsync;

        if (v == MaxFpsUnlimited)
            return MaxFpsUnlimited;

        return Mathf.Clamp(v, MinFpsCap, MaxFpsCap);
    }

    // Ist VSync gerade wirklich aktiv? (Liest den tatsaechlichen Wert von Unity.)
    public static bool VsyncActive
    {
        get { return QualitySettings.vSyncCount > 0; }
    }

    // Stellt Unity passend ein. Targetframerate wirkt nur, wenn VSync aus ist.
    // Wird beim Spielstart (FpsCounter) und bei jeder Aenderung aufgerufen.
    public static void ApplyFrameRate()
    {
        int v = MaxFps;

        if (v == MaxFpsVsync)
        {
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = -1;
        }
        else
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = v == MaxFpsUnlimited ? -1 : v;
        }
    }

    // Alles zuruecksetzen (alle Reiter, die Werte speichern).
    public static void ResetAll()
    {
        ResetGeneral();
        GraphicsSettings.ResetToDefault();
    }

    // Nur die Werte des Reiters "Einstellungen" (Sprache, Textgroesse, Bildrate, FPS-Anzeige, Autospeichern).
    public static void ResetGeneral()
    {
        MaxFps = DefaultMaxFps;
        FpsMode = DefaultFpsMode;
        AutoSaveOnMenu = DefaultAutoSaveOnMenu;
        ShowControlHints = DefaultShowControlHints;
        ShowMachineInfo = DefaultShowMachineInfo;
        LeftHanded = DefaultLeftHanded;
        ShowCrosshair = DefaultShowCrosshair;
        ShowDigSphere = DefaultShowDigSphere;
        HideHud = DefaultHideHud;
        TextScale = DefaultTextScale;
        Language = DefaultLanguage;
    }

    // Schriftgroesse fuer eine Basisgroesse (z. B. 15) mit Einstellung.
    public static int FontSize(int baseSize)
    {
        return Mathf.Max(8, Mathf.RoundToInt(baseSize * TextScale));
    }

    // ---------- Stile (werden bei Aenderung automatisch neu erstellt) ----------
    // Hinweis: Muss innerhalb von OnGUI aufgerufen werden.

    static GUIStyle leftBox;
    static GUIStyle centerBox;
    static float stylesBuiltForScale = -1f;

    static void EnsureStyles()
    {
        if (leftBox != null &&
            Mathf.Approximately(stylesBuiltForScale, TextScale))
            return;

        stylesBuiltForScale = TextScale;

        leftBox = MakeBox(TextAnchor.MiddleLeft);
        centerBox = MakeBox(TextAnchor.MiddleCenter);
    }

    static GUIStyle MakeBox(TextAnchor alignment)
    {
        GUIStyle style = new GUIStyle(GUI.skin.box);

        style.fontSize = FontSize(15);
        style.alignment = alignment;
        style.wordWrap = false;
        style.richText = false;
        style.normal.textColor = Color.white;

        // Innenabstand waechst mit der Schrift.
        int px = Mathf.RoundToInt(10f * TextScale);
        int py = Mathf.RoundToInt(6f * TextScale);
        style.padding = new RectOffset(px, px, py, py);

        return style;
    }

    // Stil fuer einfache Texte in Menues (z. B. Ueberschriften): wird von
    // anderen Skripten bei Bedarf benutzt.
    public static GUIStyle Box(bool centered)
    {
        EnsureStyles();
        return centered ? centerBox : leftBox;
    }

    // ---------- Zeichnen ----------

    // Zeichnet eine Textbox so gross, wie der Text es braucht, und haelt
    // sie innerhalb des Bildschirms.
    static void DrawBox(string text, GUIStyle style, float anchorX, float anchorY,
                        float pivotX, float pivotY)
    {
        Vector2 size = style.CalcSize(new GUIContent(text));

        float x = anchorX - size.x * pivotX;
        float y = anchorY - size.y * pivotY;

        x = Mathf.Clamp(x, 0f, Mathf.Max(0f, Screen.width - size.x));
        y = Mathf.Clamp(y, 0f, Mathf.Max(0f, Screen.height - size.y));

        GUI.Box(new Rect(x, y, size.x, size.y), text, style);
    }

    // Box ueber einem Punkt im Raum ("screen" = Ergebnis von WorldToScreenPoint).
    public static void DrawBoxAbove(Vector3 screen, string text)
    {
        // Im Menue abschaltbar (Einstellungen > Infotexte bei Maschinen).
        if (!ShowMachineInfo || HideHud)
            return;

        EnsureStyles();
        DrawBox(text, leftBox, screen.x, Screen.height - screen.y, 0.5f, 1f);
    }

    // Box oben links (z. B. Stromnetz-Anzeige).
    // Box oben rechts (FPS-Anzeige).
    // Beruecksichtigt den sicheren Bereich des Bildschirms (Notch, Fensterrand) und haelt etwas mehr Abstand
    // nach oben, damit nichts abgeschnitten wird.
    public static void DrawBoxTopRight(string text, float margin = 14f)
    {
        if (HideHud)
            return;

        EnsureStyles();

        Rect safe = Screen.safeArea;
        float right = safe.xMax - margin;
        float top = Screen.height - safe.yMax + margin;

        DrawBox(text, leftBox, right, top, 1f, 0f);
    }

    public static void DrawBoxTopLeft(string text, float margin = 10f)
    {
        if (HideHud)
            return;

        EnsureStyles();
        DrawBox(text, leftBox, margin, margin, 0f, 0f);
    }

    // Box unten in der Mitte (Hinweise zu Bau-, Abriss- und Leitungsmodus).
    public static void DrawBoxBottomCenter(string text, float bottomMargin = 20f)
    {
        if (HideHud)
            return;

        EnsureStyles();
        DrawBox(text, centerBox, Screen.width * 0.5f, Screen.height - bottomMargin, 0.5f, 1f);
    }

    // Box mittig, "offsetY" Pixel unter der Bildschirmmitte (Interaktions-Hinweis).
    public static void DrawBoxBelowCenter(string text, float offsetY = 40f)
    {
        if (HideHud)
            return;

        EnsureStyles();
        DrawBox(text, centerBox, Screen.width * 0.5f,
                Screen.height * 0.5f + offsetY * TextScale, 0.5f, 0f);
    }
}