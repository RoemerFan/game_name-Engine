using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  WagonTankTap: Ablasshahn eines Diesel-Tankwagens (WagonTank, Liquid = Diesel).
//
//  Einrichten: Kind-Objekt am Tankwagen mit Box Collider (Is Trigger) als FUELL-ZONE unter dem Hahn und diesem Skript.
//  Bedienen: Hahn anvisieren, Bedientaste = auf/zu (bei allen Spielern). Solange er offen ist, werden Dieselkanister,
//  die in der Zone liegen, gefuellt (bis "Canister Capacity"), und der Tank wird leerer.
//  Im Mehrspieler fuellt nur der Besitzer des Kanisters; die Tankmenge wird per Kommando bei allen abgezogen.
// =====================================================================
[RequireComponent(typeof(Collider))]
public class WagonTankTap : MonoBehaviour, IInteractable
{
    [SerializeField] private WagonTank tank;

    [Tooltip("So viele Liter passen in einen Kanister (wie beim FuelCanister-Prefab).")]
    public float canisterCapacity = 10f;

    [Tooltip("Liter pro Sekunde, die in einen Kanister fliessen.")]
    public float litersPerSecond = 4f;

    [Tooltip("Optional: Hahngriff, der sich dreht, wenn der Hahn offen ist.")]
    public Transform handle;

    [Tooltip("Drehung des Griffs (Grad um die lokale Y-Achse) bei offenem Hahn.")]
    public float handleAngle = 90f;

    private readonly List<FuelCanister> inside = new List<FuelCanister>();
    private float pending;
    private float flushTimer;
    private Quaternion handleBase = Quaternion.identity;

    private void Reset()
    {
        GetComponent<Collider>().isTrigger = true;
        tank = GetComponentInParent<WagonTank>();
    }

    private void Awake()
    {
        if (tank == null)
            tank = GetComponentInParent<WagonTank>();

        if (handle != null)
            handleBase = handle.localRotation;
    }

    public string GetPrompt()
    {
        return Loc.T(tank != null && tank.tapOpen ? "tank.tap.close" : "tank.tap.open");
    }

    public void Interact()
    {
        TrainCar car = tank != null ? tank.GetComponentInParent<TrainCar>() : null;

        if (car != null && car.NetId > 0)
            NetSync.Submit(NetCommand.CarFunction(car.NetId, 40));
        else if (tank != null)
            tank.tapOpen = !tank.tapOpen;
    }

    private void OnTriggerEnter(Collider other)
    {
        FuelCanister c = other.GetComponentInParent<FuelCanister>();

        if (c != null && !inside.Contains(c))
            inside.Add(c);
    }

    private void OnTriggerExit(Collider other)
    {
        FuelCanister c = other.GetComponentInParent<FuelCanister>();

        if (c != null)
            inside.Remove(c);
    }

    private void Update()
    {
        if (handle != null && tank != null)
        {
            Quaternion target = handleBase * Quaternion.Euler(0f, tank.tapOpen ? handleAngle : 0f, 0f);
            handle.localRotation = Quaternion.RotateTowards(handle.localRotation, target, 400f * Time.deltaTime);
        }

        if (tank == null || !tank.tapOpen || tank.liquid != WagonLiquid.Diesel)
            return;

        inside.RemoveAll(x => x == null);

        float available = tank.Amount - pending;

        foreach (FuelCanister c in inside)
        {
            if (available <= 0.001f)
                break;

            // Nur der Besitzer des Kanisters fuellt ihn.
            if (!NetItems.CanAct(c.gameObject))
                continue;

            float add = Mathf.Min(litersPerSecond * Time.deltaTime, canisterCapacity - c.Liters, available);

            if (add <= 0f)
                continue;

            c.Liters += add;
            pending += add;
            available -= add;
        }

        // Tankmenge gebuendelt abziehen (nicht jedes Bild ein Kommando).
        flushTimer -= Time.deltaTime;

        if (pending > 0f && (flushTimer <= 0f || pending >= 2f))
        {
            flushTimer = 0.5f;
            TrainCar car = tank.GetComponentInParent<TrainCar>();

            if (NetSync.IsOnline && car != null && car.NetId > 0)
                NetSync.Submit(NetCommand.LocoFuel(car.NetId, -pending));
            else
                tank.Add(-pending);

            pending = 0f;
        }
    }
}