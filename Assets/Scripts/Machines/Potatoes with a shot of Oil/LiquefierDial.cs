using UnityEngine;

// Drehregler der Kohleverfluessigung (CoalLiquefier): Mit E schaltet man die Betriebstemperatur eine Stufe weiter.
// Auf ein Kind-Objekt der Raffinerie setzen, das einen Collider hat (zum Anvisieren), z. B. den Knopf am Modell.
// Die Maschine wird automatisch im uebergeordneten Objekt gefunden.
public class LiquefierDial : MonoBehaviour, IInteractable
{
    [SerializeField] private CoalLiquefier machine;

    [Tooltip("Optional: Dieses Objekt dreht sich pro Stufe um diesen Winkel (um seine lokale Z-Achse).")]
    [SerializeField] private Transform knob;
    [SerializeField] private float degreesPerStep = 36f;

    private int turns;

    private void Awake()
    {
        if (machine == null)
            machine = GetComponentInParent<CoalLiquefier>();
    }

    public string GetPrompt()
    {
        return machine != null ? machine.DialPrompt() : "";
    }

    public void Interact()
    {
        if (machine == null)
            return;

        machine.CycleSetting();
        turns++;

        if (knob != null)
            knob.localRotation *= Quaternion.Euler(0f, 0f, degreesPerStep);
    }
}