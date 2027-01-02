using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// Ein Eintrag pro Gebaeude, das Strom bekommen kann (Schluessel siehe HouseConnection.MakeKey).
public class PowerRecord
{
    public int level;            // aktuell versorgte Ausbaustufe (0 = noch nicht am Netz)
    public bool offered;         // es liegt ein offener Auftrag vor
    public int offerLevel;       // Stufe, die der Auftrag bringt
    public float dueHour;        // Zeitpunkt (absolute Spielstunden), ab dem das Haus versorgt sein soll
    public float reward;         // Praemie bei Erfolg
    public float nextOfferHour;  // fruehestens dann gibt es einen neuen Auftrag
    public bool hasCable;        // an der Steckdose des Hauses haengt ein Kabel
    public Vector3 cablePos;     // dort sitzt das andere Ende (zum Wiederherstellen nach dem Laden)
    public bool inited;
}

// Die Strom-Auftraege der Doerfer: Haushalte (und Fabriken usw.) melden mit wachsendem Wohlstand Bedarf an
// elektrischen Geraeten an. Der Spieler soll das Gebaeude bis zu einem abgemachten Zeitpunkt ans Stromnetz
// anschliessen und bekommt dann eine Praemie und laufende Einnahmen pro verbrauchter kWh. Faellt das Netz
// danach aus, sinkt das Ansehen des Dorfes.
//
// Dieses Skript legt sich selbst in der Szene an. Alle Zahlen lassen sich im Inspector einstellen.
// Die Gebaeude selbst (Steckdose, Anzeige) macht HouseConnection.
public class VillagePowerSystem : MonoBehaviour
{
    [Header("Allgemein")]
    public bool enableOrders = true;

    [Tooltip("Wohlstand = Ansehen im Dorf + dieser Grundwert. Hoehere Stufen brauchen mehr Wohlstand (siehe HouseConnection).")]
    [Min(0f)] public float baseWealth = 15f;

    [Header("Auftraege")]
    [Tooltip("Durchschnittlicher Abstand (Spielstunden) zwischen zwei Auftraegen pro Gebaeude.")]
    [Min(1f)] public float offerIntervalHours = 8f;
    [Tooltip("Hoechstens so viele offene Auftraege pro Dorf gleichzeitig.")]
    [Min(1)] public int maxOpenOffersPerVillage = 2;
    [Tooltip("Vorlauf bis zum abgemachten Zeitpunkt in Spielstunden (von ... bis).")]
    public Vector2 leadHours = new Vector2(10f, 30f);
    [Tooltip("So lange nach dem abgemachten Zeitpunkt darf der Anschluss noch gelingen (Spielstunden).")]
    [Min(0.1f)] public float graceHours = 2f;
    [Tooltip("Wartezeit (Spielstunden) nach einem gescheiterten Auftrag.")]
    [Min(1f)] public float failCooldownHours = 24f;

    [Header("Bezahlung")]
    [Min(0f)] public float rewardBase = 15f;
    [Min(0f)] public float rewardPerKW = 40f;
    [Tooltip("Zusaetzliche Praemie fuer den allerersten Anschluss eines Gebaeudes.")]
    [Min(0f)] public float firstConnectionBonus = 10f;
    [Tooltip("Einnahmen pro verbrauchter Kilowattstunde (in Spielzeit gerechnet).")]
    [Min(0f)] public float tariffPerKWh = 2f;

    [Header("Ansehen")]
    public float successReputation = 3f;
    public float failReputation = 2f;
    [Tooltip("Ansehen, das pro Spielstunde verloren geht, solange ein angeschlossenes Gebaeude ohne Strom ist.")]
    public float blackoutReputationPerHour = 0.4f;

    // ---------- Zustand ----------

    private static VillagePowerSystem instance;
    private static readonly Dictionary<string, PowerRecord> records = new Dictionary<string, PowerRecord>();
    private static int dayIndex;
    private static float lastHour = -1f;

    private float pendingIncome;
    private float payoutTimer;

    public static VillagePowerSystem Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindObjectOfType<VillagePowerSystem>();

                if (instance == null)
                {
                    GameObject go = new GameObject("VillagePowerSystem");
                    instance = go.AddComponent<VillagePowerSystem>();
                }
            }

            return instance;
        }
    }

    // Absolute Spielzeit in Stunden (Tage * 24 + Uhrzeit).
    public static float AbsHour { get { return dayIndex * 24f + SkyController.Hour; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnStart()
    {
        instance = null;
        Reset();
    }

    public static void Reset()
    {
        records.Clear();
        dayIndex = 0;
        lastHour = -1f;
    }

    public static PowerRecord Get(string key)
    {
        PowerRecord r;

        if (!records.TryGetValue(key, out r))
        {
            r = new PowerRecord();
            records[key] = r;
        }

        return r;
    }

    // Wie viele offene Auftraege hat dieses Dorf? (Schluessel beginnen mit der Dorf-Nummer.)
    public static int OpenOffers(int villageId)
    {
        string prefix = villageId.ToString(CultureInfo.InvariantCulture) + "_";
        int n = 0;

        foreach (KeyValuePair<string, PowerRecord> pair in records)
        {
            if (pair.Value.offered && pair.Key.StartsWith(prefix))
                n++;
        }

        return n;
    }

    // Wie viele Gebaeude dieses Dorfes sind schon am Stromnetz (Ausbaustufe > 0)?
    public static int ConnectedCount(int villageId)
    {
        string prefix = villageId.ToString(CultureInfo.InvariantCulture) + "_";
        int n = 0;

        foreach (KeyValuePair<string, PowerRecord> pair in records)
        {
            if (pair.Value.level > 0 && pair.Key.StartsWith(prefix))
                n++;
        }

        return n;
    }

    // Einnahmen sammeln; sie werden alle paar Sekunden gebucht.
    public void AddIncome(float amount)
    {
        pendingIncome += amount;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
    }

    private void Update()
    {
        // Tageswechsel erkennen (die Uhr springt von ~24 auf ~0).
        float h = SkyController.Hour;

        if (lastHour >= 0f && h < lastHour - 12f)
            dayIndex++;

        lastHour = h;

        payoutTimer += Time.deltaTime;

        if (payoutTimer >= 5f)
        {
            payoutTimer = 0f;

            if (pendingIncome >= 1f)
            {
                float whole = Mathf.Floor(pendingIncome);
                pendingIncome -= whole;
                PlayerWallet.Add(whole);
            }
        }
    }

    // ---------- Speichern ----------

    private static string F(float v)
    {
        return v.ToString("R", CultureInfo.InvariantCulture);
    }

    private static float P(string s)
    {
        float v;
        return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0f;
    }

    public static void Save(StateBag bag)
    {
        bag.SetInt("vp.day", dayIndex);
        bag.SetInt("vp.n", records.Count);

        int i = 0;

        foreach (KeyValuePair<string, PowerRecord> pair in records)
        {
            PowerRecord r = pair.Value;

            bag.SetString("vp." + i, pair.Key + "|" + r.level + "|" + (r.offered ? 1 : 0) + "|" + r.offerLevel + "|" +
                F(r.dueHour) + "|" + F(r.reward) + "|" + F(r.nextOfferHour) + "|" + (r.hasCable ? 1 : 0) + "|" +
                F(r.cablePos.x) + "|" + F(r.cablePos.y) + "|" + F(r.cablePos.z) + "|" + (r.inited ? 1 : 0));
            i++;
        }
    }

    public static void Load(StateBag bag)
    {
        Reset();

        if (bag == null)
            return;

        dayIndex = bag.GetInt("vp.day", 0);
        int n = bag.GetInt("vp.n", 0);

        for (int i = 0; i < n; i++)
        {
            string line = bag.GetString("vp." + i, "");
            string[] t = line.Split('|');

            if (t.Length < 12)
                continue;

            PowerRecord r = new PowerRecord();
            int v;

            int.TryParse(t[1], out v); r.level = v;
            r.offered = t[2] == "1";
            int.TryParse(t[3], out v); r.offerLevel = v;
            r.dueHour = P(t[4]);
            r.reward = P(t[5]);
            r.nextOfferHour = P(t[6]);
            r.hasCable = t[7] == "1";
            r.cablePos = new Vector3(P(t[8]), P(t[9]), P(t[10]));
            r.inited = t[11] == "1";
            records[t[0]] = r;
        }
    }
}