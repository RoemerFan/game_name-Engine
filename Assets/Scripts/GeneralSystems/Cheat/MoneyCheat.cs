using UnityEngine;

// Geld-Einstellungen und Cheatcode: Strg + Umschalt + M gibt Geld (Strg + Umschalt + Alt + M: das Grosse).
// Fuer das Startgeld: dieses Skript auf ein Objekt in der Szene ziehen (z. B. auf den Spieler oder ein leeres Objekt)
// und "Start Money" einstellen. Ohne Objekt legt sich das Skript selbst an (Startgeld dann 100, Cheat funktioniert trotzdem).
public class MoneyCheat : MonoBehaviour
{
    [Tooltip("Geld in einem neuen Spiel. Ein geladener Spielstand behaelt sein eigenes Geld.")]
    [SerializeField, Min(0f)] private float startMoney = 100f;

    [Tooltip("Betrag bei Strg + Umschalt + M (auch negativ: zieht Geld ab, der Kontostand sinkt aber nicht unter 0).")]
    [SerializeField] private float cheatAmount = 1000f;

    [Tooltip("Betrag bei Strg + Umschalt + Alt + M (auch negativ moeglich).")]
    [SerializeField] private float bigCheatAmount = 100000f;

    private void Awake()
    {
        // Selbst angelegte Objekte (ohne Inspector-Werte) aendern das Startgeld nicht.
        if (!autoCreating)
            PlayerWallet.ApplyStartMoney(startMoney);
    }

    // Zum Abschalten (z. B. fuer die fertige Version) hier false setzen.
    private const bool Enabled = true;

    private static bool autoCreating;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (!Enabled || FindObjectOfType<MoneyCheat>() != null)
            return;

        GameObject go = new GameObject("MoneyCheat");
        autoCreating = true;
        go.AddComponent<MoneyCheat>();
        autoCreating = false;
        DontDestroyOnLoad(go);
    }

    private void Update()
    {
        bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

        if (ctrl && shift && Input.GetKeyDown(KeyCode.M))
            {
            float amount = alt ? bigCheatAmount : cheatAmount;

            // Abziehen nie weiter als bis 0.
            PlayerWallet.Add(Mathf.Max(amount, -PlayerWallet.Money));
        }
    }
}