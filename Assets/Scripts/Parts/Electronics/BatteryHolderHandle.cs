using UnityEngine;

// Kleiner Helfer, den die BatteryHolder-Halterung selbst an ihre Klick-Boxen haengt (nichts von Hand einrichten).
// Er sorgt dafuer, dass F je nach Ziel etwas anderes tut:
//  - Klappe anvisiert: Klappe oeffnen / schliessen (auch wenn eine Batterie drin ist)
//  - Batterie-Platz anvisiert: Batterie herausnehmen
public class BatteryHolderHandle : MonoBehaviour, IInteractable, IInteractPriority
{
    public BatteryHolder holder;
    public bool isHatch;

    // Die grosse Platz-Box verliert gegen Knoepfe und die Klappe, die dort anliegen.
    public int InteractPriority { get { return isHatch ? 0 : -1; } }

    public string GetPrompt()
    {
        return holder != null ? holder.HandlePrompt(isHatch) : "";
    }

    public void Interact()
    {
        if (holder != null)
            holder.HandleInteract(isHatch);
    }
}