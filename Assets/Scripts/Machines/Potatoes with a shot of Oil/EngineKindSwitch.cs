using UnityEngine;

// Umbau-Schalter am Generator: Mit E wechselt der Motor zwischen DIESEL und BENZIN.
// Das geht nur bei stehendem Motor und leerem Tank (sonst kaeme falscher Treibstoff in den Motor).
// Beim Umbau gilt wieder der Standard-Treibstoff der neuen Art im (leeren) Tank.
// Wird vom DieselGenerator automatisch als kleines Kind-Objekt angelegt, wenn keines da ist. Eigene Stelle:
// leeres Kind-Objekt mit Collider und diesem Skript an die gewuenschte Position des Modells setzen.
public class EngineKindSwitch : MonoBehaviour, IInteractable, IInteractPriority
{
    public int InteractPriority { get { return 1; } }

    [SerializeField] private DieselGenerator generator;

    private float messageUntil;
    private string message = "";

    public static EngineKindSwitch Create(DieselGenerator generator, Vector3 localPosition)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = "EngineKindSwitch";
        g.transform.SetParent(generator.transform, false);
        g.transform.localPosition = localPosition;
        g.transform.localScale = new Vector3(0.12f, 0.12f, 0.12f);

        Renderer r = g.GetComponent<Renderer>();
        r.material = new Material(Shader.Find("Standard")) { color = new Color(0.9f, 0.75f, 0.1f) };

        // Als Trigger: zaehlt nicht zur Groesse der Maschine beim Bauen (sonst verschiebt der Wuerfel die Mitte),
        // laesst sich aber trotzdem anvisieren.
        Collider col = g.GetComponent<Collider>();

        if (col != null)
            col.isTrigger = true;

        EngineKindSwitch sw = g.AddComponent<EngineKindSwitch>();
        sw.generator = generator;
        return sw;
    }

    private void Awake()
    {
        if (generator == null)
            generator = GetComponentInParent<DieselGenerator>();
    }

    public string GetPrompt()
    {
        if (generator == null)
            return "";

        string current = Loc.T(generator.EngineKind == FuelEngineKind.Diesel ? "diesel.kind.diesel" : "diesel.kind.petrol");
        string other = Loc.T(generator.EngineKind == FuelEngineKind.Diesel ? "diesel.kind.petrol" : "diesel.kind.diesel");

        if (Time.unscaledTime < messageUntil)
            return message;

        return Loc.T("diesel.swap.prompt", current, other);
    }

    public void Interact()
    {
        if (generator == null)
            return;

        string reason = generator.TrySwapEngine();

        if (reason.Length > 0)
        {
            message = Loc.T(reason);
            messageUntil = Time.unscaledTime + 2.5f;
        }
    }
}