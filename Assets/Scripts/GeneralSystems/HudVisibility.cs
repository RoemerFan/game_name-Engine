using System.Collections.Generic;
using UnityEngine;

// Blendet auf Wunsch (Einstellungen) das Fadenkreuz oder die ganze Bedienoberflaeche aus.
// Legt sich beim Spielstart selbst an, es muss nichts in die Szene gezogen werden.
//
// Fadenkreuz: Gefunden werden Objekte (in einem Canvas), deren Name "crosshair", "fadenkreuz" oder "reticle" enthaelt
// (Gross-/Kleinschreibung egal). Heisst dein Fadenkreuz anders, benenne es entsprechend um.
// Ganze Oberflaeche: Alle Canvas-Objekte der Szene werden abgeschaltet; die IMGUI-Anzeigen (Infotexte, Hinweise)
// pruefen GameSettings.HideHud selbst.
public class HudVisibility : MonoBehaviour
{
    // Wie oft nach neuen Objekten gesucht wird (Sekunden).
    const float ScanInterval = 0.5f;

    float timer;
    bool lastHud = true;
    bool lastCrosshair = true;

    // Canvas-Objekte, die wir selbst abgeschaltet haben (nur diese schalten wir wieder ein).
    readonly List<Canvas> hiddenCanvases = new List<Canvas>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindObjectOfType<HudVisibility>() != null)
            return;

        GameObject go = new GameObject("HudVisibility");
        go.AddComponent<HudVisibility>();

        // Bleibt beim Neuladen der Szene (neue Welt erstellen) bestehen.
        DontDestroyOnLoad(go);
    }

    void Update()
    {
        timer -= Time.unscaledDeltaTime;

        bool hud = !GameSettings.HideHud;
        bool crosshair = GameSettings.ShowCrosshair;

        bool changed = hud != lastHud || crosshair != lastCrosshair;

        // Beim Verstecken immer wieder pruefen (neue Objekte), beim Zeigen nur nach einer Aenderung.
        if (!changed && (timer > 0f || (hud && crosshair)))
            return;

        timer = ScanInterval;
        lastHud = hud;
        lastCrosshair = crosshair;

        Apply(hud, crosshair);
    }

    void Apply(bool hud, bool crosshair)
    {
        Canvas[] canvases = FindObjectsOfType<Canvas>(true);

        if (!hud)
        {
            foreach (Canvas c in canvases)
            {
                if (c.enabled && c.isRootCanvas)
                {
                    c.enabled = false;
                    hiddenCanvases.Add(c);
                }
            }
        }
        else
        {
            foreach (Canvas c in hiddenCanvases)
            {
                if (c != null)
                    c.enabled = true;
            }

            hiddenCanvases.Clear();
        }

        // Fadenkreuz einzeln.
        foreach (Canvas c in canvases)
        {
            foreach (Transform t in c.GetComponentsInChildren<Transform>(true))
            {
                if (!IsCrosshair(t.name))
                    continue;

                if (t.gameObject.activeSelf != crosshair)
                    t.gameObject.SetActive(crosshair);
            }
        }
    }

    static bool IsCrosshair(string objectName)
    {
        string n = objectName.ToLowerInvariant();
        return n.Contains("crosshair") || n.Contains("fadenkreuz") || n.Contains("reticle");
    }
}