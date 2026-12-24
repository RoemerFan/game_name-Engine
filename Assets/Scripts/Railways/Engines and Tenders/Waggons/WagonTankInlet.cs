using UnityEngine;

// Einfuelloeffnung eines Diesel-Tankwagens (WagonTank, Liquid = Diesel). Leeres Kind-Objekt mit Box Collider (Is Trigger)
// ueber der Oeffnung. Ein hineingeworfener Kanister wird in den Tank entleert; passt nicht alles hinein, bleibt der Rest
// im Kanister. Im Mehrspieler fuehrt es nur der Besitzer des Kanisters aus und meldet die Menge als Kommando an alle.
[RequireComponent(typeof(Collider))]
public class WagonTankInlet : MonoBehaviour
{
    [SerializeField] private WagonTank tank;

    private void Reset()
    {
        GetComponent<Collider>().isTrigger = true;
        tank = GetComponentInParent<WagonTank>();
    }

    private void Awake()
    {
        if (tank == null)
            tank = GetComponentInParent<WagonTank>();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (tank == null || tank.liquid != WagonLiquid.Diesel)
            return;

        FuelCanister canister = other.GetComponentInParent<FuelCanister>();

        if (canister == null || !NetItems.CanAct(canister.gameObject))
            return;

        float accepted = Mathf.Clamp(canister.Liters, 0f, tank.capacity - tank.Amount);

        if (accepted <= 0.001f)
            return;

        TrainCar car = tank.GetComponentInParent<TrainCar>();

        if (NetSync.IsOnline && car != null && car.NetId > 0)
            NetSync.Submit(NetCommand.LocoFuel(car.NetId, accepted));
        else
            tank.Add(accepted);

        canister.Liters -= accepted;

        if (canister.Liters <= 0.01f)
            NetItems.Consume(canister.gameObject);
    }
}