using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// =====================================================================
//  PassengerCoach: macht aus einem Wagen einen Passagierwaggon.
//
//  So benutzt du es:
//   1. Das Skript auf den Wagen legen (selbes Objekt wie "Wagon" oder ein Kind davon).
//      Es findet alle CoachSeat (Sitze) und CoachDoor (Tueren) darunter selbst.
//   2. Sitze: pro Sitzplatz ein CoachSeat (siehe CoachSeat.cs).  Tueren: pro Tuer ein CoachDoor.
//   3. Einstieg: Waggon-Plattform per Leiter (Ladder) oder mit der CoachStairs (kurze Treppe) erreichbar machen.
//
//  Was es tut:
//   - Tueren: Bei fahrendem Zug (ueber "Max Door Speed") sind sie verriegelt; beim Losfahren (ueber
//     "Auto Close Speed") schliessen sie sich von selbst (der Host schickt das Kommando an alle).
//   - NPC-Fahrgaeste: Sie sitzen sichtbar auf den Sitzen, wiegen mit (Tonnen pro Fahrgast) und werden mit dem Waggon
//     gespeichert und an Mitspieler uebertragen (ueber den regelmaessigen Wagen-Abgleich).
//     Einsteigen/Aussteigen lassen: Board(seed) / Alight(n) / ClearPassengers() (nur Host/Einzelspieler).
// =====================================================================
public class PassengerCoach : MonoBehaviour
{
    [Header("Tueren")]
    [Tooltip("Ab dieser Geschwindigkeit (m/s) sind die Tueren verriegelt (nicht oeffenbar).")]
    public float maxDoorSpeed = 0.5f;

    [Tooltip("Faehrt der Zug schneller (m/s), schliessen sich offene Tueren von selbst. Mindestens 'Max Door Speed'.")]
    public float autoCloseSpeed = 1.5f;

    [Header("Fahrgaeste")]
    [Tooltip("Gewicht pro NPC-Fahrgast (Tonnen).")]
    public float tonsPerPassenger = 0.08f;

    [Tooltip("Optional: Sitze/Tueren von Hand eintragen. Leer = automatisch gefunden.")]
    public CoachSeat[] seats;
    public CoachDoor[] doors;

    private Wagon wagon;
    private readonly List<int> passengers = new List<int>();   // Zufallszahl je Fahrgast (Name, Farbe)
    private int shownCount = -1;
    private bool passengersChanged = true;
    private int pendingDoorMask = -1;
    private float closeTimer;

    private static readonly Color[] Shirts =
    {
        new Color(0.55f, 0.25f, 0.25f), new Color(0.25f, 0.4f, 0.6f), new Color(0.3f, 0.5f, 0.35f),
        new Color(0.6f, 0.5f, 0.25f), new Color(0.45f, 0.3f, 0.55f), new Color(0.5f, 0.5f, 0.5f)
    };

    // Alle Personenwagen der Szene (fuer Bahnsteige).
    public static readonly List<PassengerCoach> All = new List<PassengerCoach>();

    public Wagon Car { get { return wagon; } }

    void OnEnable()
    {
        if (!All.Contains(this))
            All.Add(this);
    }

    void OnDisable()
    {
        All.Remove(this);
    }

    public int PassengerCount { get { return passengers.Count; } }
    public int SeatCount { get { return seats != null ? seats.Length : 0; } }
    public float PassengerMassTons { get { return passengers.Count * tonsPerPassenger; } }

    // Tueren gesperrt (Zug faehrt)?
    public bool DoorsLocked
    {
        get { return wagon != null && Mathf.Abs(wagon.speed) > maxDoorSpeed; }
    }

    void Awake()
    {
        wagon = GetComponentInParent<Wagon>();

        if (seats == null || seats.Length == 0)
            seats = GetComponentsInChildren<CoachSeat>(true);

        if (doors == null || doors.Length == 0)
            doors = GetComponentsInChildren<CoachDoor>(true);

        for (int i = 0; i < doors.Length; i++)
        {
            if (doors[i] == null)
                continue;

            doors[i].coach = this;
            doors[i].index = i;
        }
    }

    void Update()
    {
        if (passengersChanged || shownCount != passengers.Count)
            RefreshFigures();

        if (pendingDoorMask >= 0)
        {
            ApplyDoorMask(pendingDoorMask);
            pendingDoorMask = -1;
        }

        // Host: Tueren schliessen, sobald der Zug losfaehrt (sonst vergisst es jemand).
        if (NetSync.IsClient || wagon == null || doors == null)
            return;

        closeTimer -= Time.deltaTime;

        if (closeTimer <= 0f && Mathf.Abs(wagon.speed) > Mathf.Max(autoCloseSpeed, maxDoorSpeed))
        {
            closeTimer = 0.5f;

            for (int i = 0; i < doors.Length; i++)
            {
                if (doors[i] != null && doors[i].IsOpen)
                    SubmitDoor(i);
            }
        }
    }

    // ---------- Tueren ----------

    // Spieler will Tuer i bedienen (nicht oeffnen, solange der Zug faehrt).
    public void RequestDoor(int i)
    {
        if (i < 0 || doors == null || i >= doors.Length || doors[i] == null)
            return;

        if (!doors[i].IsOpen && DoorsLocked)
            return;

        SubmitDoor(i);
    }

    // Fuer Bahnsteige (Host): Tuer i auf offen/zu stellen, falls sie nicht schon so steht. Beim Oeffnen gilt die Tempo-Sperre.
    public void SetDoorOpen(int i, bool open)
    {
        if (i < 0 || doors == null || i >= doors.Length || doors[i] == null || doors[i].IsOpen == open)
            return;

        if (open && DoorsLocked)
            return;

        SubmitDoor(i);
    }

    private void SubmitDoor(int i)
    {
        if (wagon != null && wagon.NetId > 0)
            NetSync.Submit(NetCommand.CarFunction(wagon.NetId, 10 + i));
        else
            ToggleDoor(i);
    }

    // Wird vom Kommando (TrackManager.ExecuteCarFunction) bei allen aufgerufen.
    public void ToggleDoor(int i)
    {
        if (i >= 0 && doors != null && i < doors.Length && doors[i] != null)
            doors[i].SetOpen(!doors[i].IsOpen);
    }

    private int DoorMask()
    {
        int mask = 0;

        for (int i = 0; doors != null && i < doors.Length && i < 30; i++)
        {
            if (doors[i] != null && doors[i].IsOpen)
                mask |= 1 << i;
        }

        return mask;
    }

    private void ApplyDoorMask(int mask)
    {
        for (int i = 0; doors != null && i < doors.Length && i < 30; i++)
        {
            if (doors[i] != null)
                doors[i].SetOpen((mask & (1 << i)) != 0);
        }
    }

    // ---------- NPC-Fahrgaeste ----------

    // Fahrgast steigt ein (nur Host/Einzelspieler). false = alle Sitze belegt.
    public bool Board(int seed)
    {
        if (NetSync.IsClient || passengers.Count >= SeatCount)
            return false;

        passengers.Add(seed);
        passengersChanged = true;
        return true;
    }

    // Die letzten n Fahrgaeste steigen aus.
    public void Alight(int n)
    {
        if (NetSync.IsClient)
            return;

        for (int i = 0; i < n && passengers.Count > 0; i++)
            passengers.RemoveAt(passengers.Count - 1);

        passengersChanged = true;
    }

    public void ClearPassengers()
    {
        Alight(passengers.Count);
    }

    private void RefreshFigures()
    {
        passengersChanged = false;
        shownCount = passengers.Count;

        for (int i = 0; seats != null && i < seats.Length; i++)
        {
            CoachSeat seat = seats[i];

            if (seat == null)
                continue;

            if (i < passengers.Count)
            {
                if (seat.npcPassenger == null)
                {
                    int seed = passengers[i];
                    Transform anchor = seat.sitPoint != null ? seat.sitPoint : seat.transform;
                    seat.npcPassenger = NpcFigure.Create(anchor, Vector3.zero, 0f, NpcFigure.NameFor(seed), "npc.role.passenger",
                        Shirts[Mathf.Abs(seed) % Shirts.Length], new Color(0.25f, 0.2f, 0.2f), true, false);
                }
            }
            else if (seat.npcPassenger != null)
            {
                Destroy(seat.npcPassenger.gameObject);
                seat.npcPassenger = null;
            }
        }
    }

    // ---------- Speichern / Mehrspieler (ueber Wagon.SaveState/LoadState) ----------

    public void SaveState(StateBag bag)
    {
        bag.SetInt("doors", DoorMask());

        System.Text.StringBuilder sb = new System.Text.StringBuilder();

        for (int i = 0; i < passengers.Count; i++)
        {
            if (i > 0)
                sb.Append(',');

            sb.Append(passengers[i].ToString(CultureInfo.InvariantCulture));
        }

        bag.SetString("pax", sb.ToString());
    }

    public void LoadState(StateBag bag)
    {
        // Tueren werden beim naechsten Bild angewendet (der Waggon ist beim Laden evtl. noch nicht fertig).
        pendingDoorMask = bag.GetInt("doors", 0);

        string text = bag.GetString("pax", "");
        List<int> loaded = new List<int>();

        if (!string.IsNullOrEmpty(text))
        {
            foreach (string part in text.Split(','))
            {
                int v;

                if (int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                    loaded.Add(v);
            }
        }

        bool same = loaded.Count == passengers.Count;

        for (int i = 0; same && i < loaded.Count; i++)
            same = loaded[i] == passengers[i];

        if (!same)
        {
            passengers.Clear();
            passengers.AddRange(loaded);

            // Geaenderte Fahrgaeste: Figuren neu aufbauen.
            for (int i = 0; seats != null && i < seats.Length; i++)
            {
                if (seats[i] != null && seats[i].npcPassenger != null)
                {
                    Destroy(seats[i].npcPassenger.gameObject);
                    seats[i].npcPassenger = null;
                }
            }

            passengersChanged = true;
        }
    }
}