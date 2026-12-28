using UnityEngine;

// =====================================================================
//  ControlHints: kleine Hinweise unten links im Spiel:
//    "Menü: Esc   Tutorial: T"        (oder die Controller-Knoepfe, wenn zuletzt der Controller benutzt wurde)
//    "Controller verbunden: ..."      (solange ein Controller angeschlossen ist)
//  Abschaltbar unter Einstellungen > "Steuerungshinweise anzeigen". Die Taste fuer das Tutorial stellst du im Reiter
//  "Tasten" um. Das Skript legt sich beim Start selbst an, in der Szene ist nichts einzurichten.
// =====================================================================
public class ControlHints : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (FindObjectOfType<ControlHints>() == null)
            new GameObject("ControlHints").AddComponent<ControlHints>();
    }

    private GUIStyle style;
    private float builtForScale = -1f;

    private void OnGUI()
    {
        if (!GameSettings.ShowControlHints || GameSettings.HideHud || SettingsMenu.IsOpen || BuildingSystem.IsMenuOpen)
            return;

        // Nur im Spiel mit gesperrter Maus (nicht in Menues).
        if (Cursor.lockState != CursorLockMode.Locked)
            return;

        float scale = Mathf.Max(1f, GameSettings.TextScale);

        if (style == null || !Mathf.Approximately(scale, builtForScale))
        {
            builtForScale = scale;
            style = new GUIStyle(GUI.skin.label);
            style.fontSize = Mathf.RoundToInt(14f * scale);
            style.normal.textColor = new Color(1f, 1f, 1f, 0.75f);
        }

        string text = Loc.T("hint.menu", GameInput.Hint(GameAction.Pause, KeyCode.Escape)) + "     " +
                      Loc.T("hint.tutorial", GameInput.Hint(GameAction.Tutorial, KeyCode.T));

        if (GameInput.GamepadConnected)
            text += "\n" + Loc.T("hint.controller", GameInput.GamepadName);

        Vector2 size = style.CalcSize(new GUIContent(text));
        Rect safe = Screen.safeArea;
        float x = safe.xMin + 12f;
        float y = Screen.height - safe.yMin - size.y - 10f;

        GUI.Label(new Rect(x, y, size.x + 10f, size.y), text, style);
    }
}