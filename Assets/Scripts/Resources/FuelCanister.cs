using UnityEngine;

// Dieselkanister. Funktioniert wie ein Kohlestueck: mit E aufheben und
// ablegen (leitet sich von CollectibleCoal ab, damit CoalPickup ihn kennt).
// Prefab wie CoalChunk aufbauen: Wurzel mit Rigidbody und FuelCanister,
// Modell mit Collider als Kind.
public class FuelCanister : CollectibleCoal
{
    [SerializeField] private float liters = 10f;

    [Tooltip("So viele Liter passen in den Kanister (die Raffinerie fuellt bis hierhin).")]
    [SerializeField] private float capacity = 10f;

    [Tooltip("Zusammensetzung des Treibstoffs (Text, siehe FuelMix.cs). Leer = Standard-Diesel.")]
    [SerializeField] private string composition = "";

    // Zusammensetzung als Zahlen (Prozent): D, B, W, T, S, H.
    public float[] Mix
    {
        get { return FuelMix.Parse(composition); }
        set { composition = value != null ? FuelMix.Pack(value) : ""; }
    }

    // Zusammensetzung als Text (Speichern, Mehrspieler).
    public string CompositionText
    {
        get { return composition ?? ""; }
        set { composition = value ?? ""; }
    }

    public float Capacity
    {
        get { return capacity; }
    }

    public float Liters
    {
        get { return liters; }
        set { liters = Mathf.Max(0f, value); }
    }

    // Info ueber dem Kanister, wenn man ihn ansieht: Fuellstand und Zusammensetzung.
    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || CoalPickup.LocalHeldItem == this)
            return;

        Camera cam = Camera.main;

        if (cam == null)
            return;

        Vector3 to = transform.position - cam.transform.position;

        if (to.sqrMagnitude > 9f || Vector3.Dot(cam.transform.forward, to.normalized) < 0.985f)
            return;

        Vector3 screen = cam.WorldToScreenPoint(transform.position + Vector3.up * 0.3f);

        if (screen.z <= 0f)
            return;

        GameSettings.DrawBoxAbove(screen,
            Loc.T("fuel.canister", liters.ToString("F1"), capacity.ToString("F0")) + "\n" + FuelMix.Describe(Mix));
    }
}