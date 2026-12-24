using UnityEngine;

public enum WagonLiquid { Water, Diesel }

// =====================================================================
//  WagonTank: macht einen Wagon zum Tankwagen fuer Fluessigkeiten.
//
//  Fluessigkeit ("Liquid"):
//    Water  - ueber Wasser-Ports: Einfuell-Port (Eingang) nimmt Wasser aus Leitung/Schlauch/Pumpe auf,
//             Auslass-Port (Ausgang) gibt es ab (wie der Wassertank des Tenders).
//    Diesel - befuellt per Kanister (WagonTankInlet: Kanister hineinwerfen) und abgefuellt per Ablasshahn
//             (WagonTankTap: leere Kanister in die Zone legen, Hahn oeffnen).
//
//  Einrichten: Skript auf den Wagen (oder ein Kind), "Liquid", "Capacity" und "Start Amount" einstellen.
//   Wasser: Ports von Hand setzen (Kind-Objekte mit Port: Wasser, Eingang bzw. Ausgang) und eintragen,
//           sonst legt das Skript zwei Platzhalter-Ports an den Wagenenden an.
//   Diesel: WagonTankInlet (Trigger ueber der Einfuelloeffnung) und WagonTankTap (Hahn + Zone) als Kinder setzen.
//  Mehrspieler: Der Host rechnet, der Stand kommt ueber den Wagen-Abgleich (Wagon.SaveState/LoadState). Gewicht:
//  Menge x "Tons Per Unit" zaehlt zum Wagengewicht.
// =====================================================================
public class WagonTank : MonoBehaviour, IPortOwner
{
    [Header("Fluessigkeit")]
    public WagonLiquid liquid = WagonLiquid.Water;

    [Tooltip("Fassungsvermoegen: Wasser in Wassereinheiten (1 Einheit = 10 Liter, wie beim Kessel), Diesel in Litern.")]
    public float capacity = 500f;

    [Tooltip("Fuellung beim Aufstellen (gleiche Einheit wie Capacity).")]
    public float startAmount = 0f;

    [Tooltip("Gewicht pro Einheit in Tonnen. Wasser: 0.01 (1 Einheit = 10 l). Diesel: 0.00085 pro Liter.")]
    public float tonsPerUnit = 0.01f;

    [Header("Wasser-Ports (nur Water)")]
    [Tooltip("Einfuell-Port (Wasser, Eingang). Leer = wird gesucht oder als Platzhalter angelegt.")]
    public Port inPort;

    [Tooltip("Auslass-Port (Wasser, Ausgang). Leer = wird gesucht oder als Platzhalter angelegt.")]
    public Port outPort;

    // Ablasshahn (Diesel): offen = Kanister in der Zone werden gefuellt. Wird ueber Kommando bei allen umgeschaltet.
    [HideInInspector] public bool tapOpen;

    private float amount;
    private bool restored;

    public float Amount { get { return amount; } }
    public float Fraction { get { return capacity > 0f ? Mathf.Clamp01(amount / capacity) : 0f; } }
    public float MassTons { get { return amount * tonsPerUnit; } }

    void Start()
    {
        if (!restored)
            amount = Mathf.Clamp(startAmount, 0f, capacity);

        if (liquid == WagonLiquid.Water)
            EnsurePorts();
    }

    // Fuellt (positiv) oder entnimmt (negativ). Gibt die tatsaechlich bewegte Menge zurueck (mit Vorzeichen).
    public float Add(float value)
    {
        float before = amount;
        amount = Mathf.Clamp(amount + value, 0f, capacity);
        return amount - before;
    }

    // ---------- Ports ----------

    private void EnsurePorts()
    {
        if (inPort == null || outPort == null)
        {
            foreach (Port p in GetComponentsInChildren<Port>(true))
            {
                if (p.RawMedium != PortMedium.Water)
                    continue;

                if (inPort == null && p.Direction == PortDirection.Input)
                    inPort = p;
                else if (outPort == null && p.Direction == PortDirection.Output)
                    outPort = p;
            }
        }

        if (inPort == null)
            inPort = CreatePort("WasserPort", new Vector3(1.2f, 0.9f, 0f), Vector3.right, PortDirection.Input);

        if (outPort == null)
            outPort = CreatePort("WasserAuslassPort", new Vector3(-1.2f, 0.9f, 0f), Vector3.left, PortDirection.Output);
    }

    private Port CreatePort(string portName, Vector3 localPos, Vector3 dir, PortDirection direction)
    {
        GameObject go = new GameObject(portName);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.LookRotation(dir);

        SphereCollider col = go.AddComponent<SphereCollider>();
        col.isTrigger = true;
        col.radius = 0.22f;

        Port port = go.AddComponent<Port>();
        port.Configure(PortMedium.Water, direction, 5f);
        return port;
    }

    // ---------- IPortOwner (nur Wasser) ----------

    private bool IsOutlet(Port port)
    {
        return port.Medium == PortMedium.Water && port.Direction == PortDirection.Output;
    }

    public float GetAvailable(Port port)
    {
        return liquid == WagonLiquid.Water && IsOutlet(port) ? amount : 0f;
    }

    public float GetFreeSpace(Port port)
    {
        if (liquid != WagonLiquid.Water || port.Medium != PortMedium.Water || IsOutlet(port))
            return 0f;

        return Mathf.Max(0f, capacity - amount);
    }

    public float TakeFrom(Port port, float wanted)
    {
        if (liquid != WagonLiquid.Water || !IsOutlet(port))
            return 0f;

        return -Add(-Mathf.Clamp(wanted, 0f, amount));
    }

    public float GiveTo(Port port, float given)
    {
        if (liquid != WagonLiquid.Water || port.Medium != PortMedium.Water || IsOutlet(port))
            return 0f;

        return Add(Mathf.Max(0f, given));
    }

    // ---------- Speichern (ueber Wagon.SaveState/LoadState) ----------

    public void SaveState(StateBag bag)
    {
        bag.SetFloat("tank", amount);
        bag.SetBool("tap", tapOpen);
    }

    public void LoadState(StateBag bag)
    {
        float saved = bag.GetFloat("tank", -1f);

        if (saved >= 0f)
        {
            amount = Mathf.Clamp(saved, 0f, capacity);
            restored = true;
        }

        tapOpen = bag.GetBool("tap", tapOpen);
    }
}