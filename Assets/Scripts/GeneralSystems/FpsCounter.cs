using UnityEngine;

// =====================================================================
//  FpsCounter: zeigt die Bildrate (FPS) oben rechts an.
//
//  Du musst NICHTS in die Szene legen: Das Skript erzeugt sich beim Spielstart selbst (ein unsichtbares Objekt,
//  das zwischen Szenen erhalten bleibt). Ein-/Ausschalten und Art der Anzeige stellst du im Einstellungsmenue ein
//  ("FPS-Anzeige": Aus / FPS / FPS + ms); die Wahl wird gespeichert (GameSettings.FpsMode).
//
//  Beim Start wird hier auch die gespeicherte MAXIMALE BILDRATE angewendet (GameSettings.MaxFps: VSync,
//  Grenze von 30 bis 240 FPS oder unbegrenzt; Einstellung im Menue unter "Maximale Bildrate").
//
//  Die Anzeige wird alle "updateInterval" Sekunden aktualisiert, damit die Zahl lesbar bleibt. Sie zeigt den
//  Durchschnitt dieses Zeitraums. Bei "FPS + ms" kommt die durchschnittliche Bildzeit und die schlechteste
//  Bildzeit des Zeitraums dazu (die verraet Ruckler, die der Durchschnitt versteckt).
// =====================================================================
public class FpsCounter : MonoBehaviour
{
    [Tooltip("Wie oft (Sekunden) die Anzeige aktualisiert wird.")]
    [SerializeField] private float updateInterval = 0.5f;

    [Tooltip("Abstand der Anzeige zum Bildschirmrand (Pixel). Wird sie oben abgeschnitten, hier erhoehen.")]
    [SerializeField] private float margin = 14f;

    private static FpsCounter instance;

    private float timeSum;
    private int frames;
    private float worstFrame;

    private float shownFps;
    private float shownMs;
    private float shownWorstMs;
    private string text = "";
    private bool dirty;
    private int builtMode = -1;
    private bool builtVsync;

    // Legt das Objekt beim Spielstart automatisch an.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        if (instance != null)
            return;

        // Gespeicherte maximale Bildrate gleich beim Start anwenden.
        GameSettings.ApplyFrameRate();

        GameObject go = new GameObject("FpsCounter");
        DontDestroyOnLoad(go);
        go.AddComponent<FpsCounter>();
    }

    private void Awake()
    {
        // Gibt es schon einen (z. B. von Hand in der Szene), bleibt nur der erste.
        if (instance != null && instance != this)
        {
            Destroy(this);
            return;
        }

        instance = this;
    }

    private void Update()
    {
        // Unscaled: auch bei Zeitlupe/Pause die echte Bildrate.
        float dt = Time.unscaledDeltaTime;

        timeSum += dt;
        frames++;
        worstFrame = Mathf.Max(worstFrame, dt);

        if (timeSum < Mathf.Max(0.1f, updateInterval))
            return;

        shownFps = frames / timeSum;
        shownMs = timeSum / frames * 1000f;
        shownWorstMs = worstFrame * 1000f;

        timeSum = 0f;
        frames = 0;
        worstFrame = 0f;

        dirty = true;
    }

    // Text zusammenbauen: FPS (und Millisekunden), dazu der VSync-Zustand.
    private string BuildText()
    {
        bool vsync = GameSettings.VsyncActive;
        string vs = Loc.T(vsync ? "fps.vsync.on" : "fps.vsync.off");

        if (GameSettings.FpsMode == GameSettings.FpsDetailed)
            return Loc.T("fps.detailed", Mathf.RoundToInt(shownFps), shownMs.ToString("0.0"), shownWorstMs.ToString("0"), vs);

        return Loc.T("fps.simple", Mathf.RoundToInt(shownFps), vs);
    }

    private void OnGUI()
    {
        if (GameSettings.FpsMode == GameSettings.FpsOff || shownFps <= 0f)
            return;

        // Text nur neu bauen, wenn sich etwas geaendert hat (neue Messung, Modus oder VSync-Zustand).
        int mode = GameSettings.FpsMode;
        bool vsync = GameSettings.VsyncActive;

        if (dirty || mode != builtMode || vsync != builtVsync)
        {
            text = BuildText();
            builtMode = mode;
            builtVsync = vsync;
            dirty = false;
        }

        GameSettings.DrawBoxTopRight(text, margin);
    }
}