using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

public class Boiler : MonoBehaviour, IPortOwner, ISaveable
{
    [Header("Kohle")]
    [SerializeField] private int maxCoalStock = 20;
    [SerializeField] private float burnSecondsPerCoal = 10f;

    [Header("Kohlestuecke im Feuerraum (brennen gleichzeitig)")]
    [Tooltip("So viele Stuecke koennen hoechstens gleichzeitig brennen - bei voller Luftzufuhr (Klappe offen). " +
             "Bei weniger Luft (Feuerregler) brennen weniger Stuecke, dafuer qualmt es mehr. " +
             "Der Gesamtverbrauch bleibt gleich: 'Burn Seconds Per Coal' = so lange haelt EIN Stueck bei voller Luft, wenn es allein brennt.")]
    [Range(1, 8)]
    [SerializeField] private int maxBurningPieces = 4;

    [Tooltip("Sekunden, bis ein Stueck bei heissem Feuerbett durchgezuendet ist.")]
    [SerializeField] private float igniteSeconds = 6f;

    [Tooltip("Zuendtempo bei kaltem Feuerbett (1 = wie heiss). Klein = ein kalter Kessel braucht laenger zum Anfeuern.")]
    [Range(0.05f, 1f)]
    [SerializeField] private float coldIgniteFactor = 0.3f;

    [Tooltip("Je brennendem Nachbarstueck zuendet ein Stueck um diesen Anteil schneller (1 = +100 %). Ein Haufen brennt so gemeinsam durch.")]
    [SerializeField] private float neighbourIgniteBoost = 1f;

    [Tooltip("Bis zu diesem Abstand (Meter) zaehlen Stuecke als Nachbarn.")]
    [SerializeField] private float neighbourDistance = 0.25f;

    [Tooltip("Brenntempo bei ganz kaltem Feuerbett (1 = wie heiss). Das Bett heizt sich mit brennenden Stuecken langsam auf.")]
    [Range(0.05f, 1f)]
    [SerializeField] private float coldBurnFactor = 0.4f;

    [Tooltip("Sekunden, bis sich das Feuerbett aufgeheizt hat / wieder abkuehlt.")]
    [SerializeField] private float bedHeatUpSeconds = 20f;
    [SerializeField] private float bedCoolDownSeconds = 45f;

    [Tooltip("Zusaetzlicher Russ bei zugedrehter Luft: 0.5 = bei geschlossener Klappe 50 % mehr Schlacke/Qualm.")]
    [SerializeField] private float lowAirSootBonus = 0.5f;

    [Header("Kohlequalitaet")]
    [Tooltip("Heizwert: Wie lange haelt ein Stueck im Vergleich zu normaler Kohle (1 = gleich, 1.3 = 30 % laenger).")]
    [SerializeField] private float coalHeatValue = 1f;
    [Tooltip("Ascheanteil: Wie viel Schlacke ein Stueck hinterlaesst (1 = ein ganzes Stueck, 0.3 = nur jedes dritte Stueck).")]
    [Range(0f, 2f)]
    [SerializeField] private float coalAshShare = 1f;
    [SerializeField] private float charcoalHeatValue = 1.3f;
    [Range(0f, 2f)]
    [SerializeField] private float charcoalAshShare = 0.3f;
    [Tooltip("Holz: Eine Einheit sind mehrere Staemme (siehe Einwurf), daher hier Werte pro Einheit.")]
    [SerializeField] private float woodHeatValue = 0.9f;
    [Range(0f, 2f)]
    [SerializeField] private float woodAshShare = 0.15f;

    [Header("Feuerraum: sichtbare Stuecke")]
    [Tooltip("Mitte des Feuerraums (leeres Objekt, Y = Boden des Feuerraums, nicht skaliert). Eingeworfene Kohle bleibt dort sichtbar liegen, " +
             "waermt sich auf, wird gluehend und aendert die Farbe von Kohle zu Schlacke. Am Ende wird sie zu einem echten Schlackestueck. " +
             "Leer = nur Rechnung, keine Stuecke.")]
    [SerializeField] private Transform fireBed;

    [Tooltip("Ausdehnung des Feuerraums (Meter, X = Breite, Z = Tiefe), in der die Stuecke liegen. Es passen 2 Lagen a 12 Stuecke.")]
    [SerializeField] private Vector2 fireBedSize = new Vector2(0.5f, 0.4f);

    [Tooltip("Modell der Kohle (das Kohle-Prefab). Nur dessen Aussehen wird benutzt. Leer = keine sichtbaren Stuecke.")]
    [SerializeField] private GameObject burnPiecePrefab;

    [Tooltip("An: Start- und Endfarbe werden aus den Modellen (Kohle-Prefab und Schlacke-Prefab) gelesen. Aus: gelten die Farben darunter.")]
    [SerializeField] private bool useModelColors = true;
    [SerializeField] private Color coalColor = new Color(0.06f, 0.06f, 0.07f);
    [SerializeField] private Color slagColor = new Color(0.42f, 0.4f, 0.38f);
    [SerializeField] private Color emberColor = new Color(1f, 0.38f, 0.08f);
    [Tooltip("Helligkeit des Gluehens.")]
    [SerializeField] private float emberIntensity = 2.2f;

    [Tooltip("So viele Schlackestuecke duerfen im Feuerraum liegen (zaehlt fuer die Abnutzung des Antriebs). Mehr faellt als Asche durch den Rost.")]
    [SerializeField] private int maxSlagInFirebox = 10;

    [Header("Ruß")]
    [SerializeField] private float sootPerCoal = 1f;
    [SerializeField] private float maxSoot = 50f;

    [Header("Schlacke / Russ")]
    [Tooltip("Optional. Ein Lager (ItemStorage) im Feuerraum / Aschekasten. Ist es eingetragen UND ein Russ-Prefab gesetzt, " +
             "wird der Russ nicht mehr unsichtbar gezaehlt, sondern liegt als echte, sichtbare Stuecke im Lager und " +
             "kann dort mit E herausgenommen werden (auch waehrend der Fahrt). Leer = altes Verhalten (unsichtbar, abpumpen).")]
    [SerializeField] private ItemStorage sootStorage;

    [Tooltip("Das Prefab eines Schlacke-Stuecks. Ist zusaetzlich ein Feuerraum und das Kohle-Modell eingetragen (und KEIN Russ-Lager), " +
             "wird aus jedem verbrannten Stueck dieses Stueck als echter Gegenstand im Feuerraum. Es muss in der Liste 'Item Prefabs' am SaveSystem stehen " +
             "(Name ohne '|'). Es braucht Rigidbody und CollectibleCoal, damit man es aufheben kann.")]
    [SerializeField] private GameObject sootPrefab;

    [Tooltip("Art des Russ-Stuecks (z. B. Slag = Schlacke). Wichtig fuer Einwuerfe und Lager, die nur bestimmte Arten annehmen.")]
    [SerializeField] private ItemKind sootKind = ItemKind.Slag;

    [Tooltip("Gewicht eines Russ-Stuecks in kg (0 = unbekannt).")]
    [SerializeField] private float sootPieceMassKg = 0f;

    [Header("Wasser")]
    [SerializeField] private float waterCapacity = 100f;
    [SerializeField] private float startingWater = 0f;

    [Header("Dampf")]
    [SerializeField] private float steamCapacity = 100f;
    [Tooltip("Wasser, das pro Sekunde verdampft, solange der Kessel brennt.")]
    [SerializeField] private float evaporationPerSecond = 2f;
    [SerializeField] private float steamPerWater = 1f;

    [Header("Feuerregelung")]
    [Tooltip("An: Der Kessel drosselt sein Feuer selbst, wenn der Druck steigt. " +
             "Aus: Es gilt 'Manual Fire' (z. B. per Feuerregler am Kessel).")]
    [SerializeField] private bool autoRegulation = true;

    [Tooltip("Feuerstaerke im Handbetrieb (0 = Klappe zu, 1 = voll).")]
    [Range(0f, 1f)]
    [SerializeField] private float manualFire = 1f;

    [Tooltip("Automatik: Ab diesem Druck (0-1) wird das Feuer schwaecher ...")]
    [Range(0f, 1f)]
    [SerializeField] private float throttleStartPressure = 0.6f;

    [Tooltip("... und ab diesem Druck ist es ganz heruntergeregelt.")]
    [Range(0f, 1f)]
    [SerializeField] private float throttleEndPressure = 0.9f;

    [Tooltip("Wie schnell das Feuer auf Aenderungen reagiert (pro Sekunde, 1 = sofort).")]
    [SerializeField] private float fireChangePerSecond = 0.4f;

    [Header("Schalter (optional)")]
    [SerializeField] private MachineSwitch machineSwitch;

    [Header("Debug-Anzeige")]
    [SerializeField] private bool showDebugInfo = true;
    [SerializeField] private float debugDistance = 8f;
    [Tooltip("Optional: Leeres Objekt, an dessen Position der Info-Text erscheint. " +
             "Leer = Hoehe ueber dem Nullpunkt der Maschine (siehe 'Debug Height').")]
    [SerializeField] private Transform infoAnchor;
    [SerializeField] private float debugHeight = 3f;

    // Ein Kohlestueck im Feuerraum. Es liegt im Kessel, zuendet sich an, brennt (burn 0..1) und wird am Ende zur Schlacke.
    private class Piece
    {
        public float burn;      // 0 = frisch, 1 = ganz verbrannt
        public float ignite;    // 0 = kalt, 1 = durchgezuendet
        public int slot;
        public int kind;        // 0 Kohle, 1 Holzkohle, 2 Holz
        public float heat;      // Heizwert
        public float ash;       // Ascheanteil
        public GameObject go;
        public Material[] mats;
        public Vector3 localPos;
        public Quaternion localRot;
    }

    private const int SlotsPerLayer = 12;
    private const int SlotCount = 24;

    private readonly List<Piece> pieces = new List<Piece>();
    private readonly Queue<int> pendingKinds = new Queue<int>();
    private readonly List<GameObject> slagItems = new List<GameObject>();
    private float bedHeat;
    private float ashCarry;
    private Color modelCoal, modelSlag;
    private bool modelColorsRead;
    private float soot;
    private float waterLevel;
    private float steam;
    private bool isVenting;

    // Aktuelle Feuerstaerke (0..1): bestimmt Brenntempo, Hitze und Dampfmenge.
    private float fire = 1f;

    // Anzahl der Stuecke im Feuerraum (wartende und brennende).
    public int CoalStock => pieces.Count;

    // Liegt der Russ als sichtbare Stuecke in einem Russ-Lager? (Lager und Prefab sind eingetragen.)
    public bool SootAsItems => sootStorage != null && sootPrefab != null;

    // Kohle liegt sichtbar im Feuerraum und wird zu echter Schlacke.
    private bool ShowPieces => fireBed != null && burnPiecePrefab != null;
    private bool PhysicalSlag => ShowPieces && sootPrefab != null && sootStorage == null;

    public int SootCount => SootAsItems ? sootStorage.Count : PhysicalSlag ? AliveSlag() + Mathf.FloorToInt(soot) : Mathf.FloorToInt(soot);
    private float SootLimit => SootAsItems ? sootStorage.maxItems : PhysicalSlag ? Mathf.Max(1, maxSlagInFirebox) : maxSoot;
    // Wie voll ist der Russ-Speicher (0..1)? Viel Russ nutzt den Antrieb staerker ab (siehe SteamEngine).
    public float Soot01 => SootLimit > 0f ? Mathf.Clamp01(SootCount / SootLimit) : 0f;
    public float WaterLevel => waterLevel;
    public float Steam => steam;
    public float Pressure01 => steamCapacity > 0f ? steam / steamCapacity : 0f;
    public bool IsBurning => ActivePieces > 0;

    // Anzahl der Stuecke, die gerade durchgezuendet sind und brennen.
    public int ActivePieces
    {
        get
        {
            int n = 0;

            foreach (Piece p in pieces)
            {
                if (p.ignite >= 0.5f)
                    n++;
            }

            return n;
        }
    }

    // Hitze des Feuerbetts (0..1). Waechst mit brennenden Stuecken, sinkt langsam ohne Feuer.
    public float BedHeat => bedHeat;

    // Qualm (0..1): viel bei zugedrehter Luft und kaltem Feuerbett. Fuer Rauch-Effekte nutzbar.
    public float Smoke01 => IsBurning ? Mathf.Clamp01((1f - fire) * 0.7f + (1f - bedHeat) * 0.3f) : 0f;

    // Feuerregelung
    public float FireRate => fire;
    public bool AutoRegulation => autoRegulation;
    public float ManualFire => manualFire;

    public void SetAutoRegulation(bool on)
    {
        autoRegulation = on;
    }

    public void SetManualFire(float value)
    {
        manualFire = Mathf.Clamp01(value);
    }

    // Fuer die Optik (BoilerVisuals).
    public float WaterLevel01 =>
        waterCapacity > 0f ? waterLevel / waterCapacity : 0f;
    public float CoalStock01 =>
        maxCoalStock > 0 ? (float)pieces.Count / maxCoalStock : 0f;
    public bool IsVenting => isVenting;

    // Vorrat plus das Stueck, das gerade brennt (fuer die Optik).
    public int CoalTotal => pieces.Count;
    public float CoalTotal01 =>
        maxCoalStock > 0
            ? Mathf.Clamp01((float)CoalTotal / maxCoalStock)
            : 0f;
    public bool IsRunning => machineSwitch == null || machineSwitch.IsOn;
    public bool IsFireLit => IsRunning && IsBurning;
    public bool IsDry => IsBurning && waterLevel <= 0f;

    private void Awake()
    {
        waterLevel = Mathf.Clamp(startingWater, 0f, waterCapacity);

        if (machineSwitch == null)
            machineSwitch = GetComponentInChildren<MachineSwitch>();
    }

    private void Update()
    {
        // Ausgeschaltet: Feuer und Verdampfung ruhen.
        if (machineSwitch != null && !machineSwitch.IsOn)
        {
            isVenting = false;
            UpdatePieceVisuals();
            return;
        }

        UpdateFire();
        UpdateBurning();
        UpdateSteam();
        UpdatePieceVisuals();
    }

    // Feuerstaerke: Im Automatikbetrieb sinkt sie mit steigendem Druck
    // (voll bis "Throttle Start", aus ab "Throttle End"). Im Handbetrieb
    // gilt der Wert des Reglers. Das Feuer folgt nur langsam (Traegheit).
    private void UpdateFire()
    {
        float target = autoRegulation
            ? Mathf.InverseLerp(throttleEndPressure, throttleStartPressure, Pressure01)
            : manualFire;

        fire = Mathf.MoveTowards(
            fire, target, fireChangePerSecond * Time.deltaTime);
    }

    // Kohlestuecke im Feuerraum: Sie zuenden sich an (langsam bei kaltem Bett, schneller mit brennenden Nachbarn),
    // brennen dann GLEICHZEITIG (die Luft verteilt sich auf alle brennenden Stuecke) und werden zu Schlacke.
    // Der Gesamtverbrauch bleibt wie vorher: Luft / burnSecondsPerCoal Stuecke pro Sekunde.
    private void UpdateBurning()
    {
        float dt = Time.deltaTime;
        float air = fire;   // Luftzufuhr: Feuerregler bzw. Automatik

        // Ist der Russspeicher voll, wird nichts Neues angezuendet.
        bool sootHasRoom = SootAsItems ? !sootStorage.IsFull : soot < maxSoot;

        // Wie viele Stuecke duerfen gleichzeitig brennen? Wenig Luft = wenig Stuecke.
        int allowed = (air > 0.05f && sootHasRoom)
            ? Mathf.Clamp(Mathf.CeilToInt(air * maxBurningPieces), 1, maxBurningPieces)
            : 0;

        int started = 0;
        int burning = 0;

        foreach (Piece p in pieces)
        {
            if (p.ignite > 0f)
                started++;

            if (p.ignite >= 0.5f)
                burning++;
        }

        // 1) Feuerbett heizt sich mit brennenden Stuecken auf und kuehlt sonst langsam ab.
        float heatTarget = Mathf.Clamp01(burning * 0.5f);
        float heatSeconds = heatTarget > bedHeat ? bedHeatUpSeconds : bedCoolDownSeconds;
        bedHeat = Mathf.MoveTowards(bedHeat, heatTarget, dt / Mathf.Max(0.1f, heatSeconds));

        // 2) Anzuenden: Ein neues Stueck faengt nur an, wenn die Luft fuer noch eines reicht.
        //    Tempo: kaltes Bett = langsam, heisses Bett = schnell, jedes brennende Nachbarstueck macht es schneller.
        if (air > 0.05f)
        {
            float baseRate = 1f / Mathf.Max(0.1f, igniteSeconds) * Mathf.Lerp(coldIgniteFactor, 1f, bedHeat) * Mathf.Clamp01(air * 2f);

            foreach (Piece p in pieces)
            {
                if (p.ignite >= 1f)
                    continue;

                if (p.ignite <= 0f)
                {
                    if (started >= allowed)
                        continue;

                    started++;
                }

                int neighbours = 0;

                foreach (Piece q in pieces)
                {
                    if (q != p && q.ignite >= 0.5f && (q.localPos - p.localPos).sqrMagnitude < neighbourDistance * neighbourDistance)
                        neighbours++;
                }

                p.ignite = Mathf.Min(1f, p.ignite + baseRate * (1f + neighbourIgniteBoost * neighbours) * dt);
            }
        }

        // 3) Brennen: Die Luft verteilt sich auf alle durchgezuendeten Stuecke.
        burning = 0;

        foreach (Piece p in pieces)
        {
            if (p.ignite >= 0.5f)
                burning++;
        }

        if (burning > 0 && air > 0f)
        {
            float perPiece = air / Mathf.Max(0.1f, burnSecondsPerCoal) / burning
                           * Mathf.Lerp(coldBurnFactor, 1f, bedHeat) * dt;

            foreach (Piece p in pieces)
            {
                if (p.ignite >= 0.5f)
                    p.burn = Mathf.Min(1f, p.burn + perPiece / Mathf.Max(0.1f, p.heat));
            }
        }

        // 4) Ganz verbrannte Stuecke werden zu Schlacke.
        for (int i = pieces.Count - 1; i >= 0; i--)
        {
            if (pieces[i].burn >= 1f)
            {
                FinishPiece(pieces[i], air);
                RemovePiece(i);
            }
        }
    }

    // Aus einem verbrannten Stueck wird Schlacke: Je nach Ascheanteil ein ganzes Stueck oder (bei wenig Asche) erst nach mehreren.
    private void FinishPiece(Piece p, float air)
    {
        // Bei zugedrehter Luft verbrennt die Kohle unvollstaendig: mehr Schlacke und Russ.
        ashCarry += p.ash * sootPerCoal * (1f + (1f - Mathf.Clamp01(air)) * lowAirSootBonus);

        Vector3 pos = p.go != null ? p.go.transform.position : (fireBed != null ? fireBed.position : transform.position);
        Quaternion rot = p.go != null ? p.go.transform.rotation : Quaternion.identity;

        while (ashCarry >= 1f)
        {
            ashCarry -= 1f;
            AddAsh(pos, rot);
        }
    }

    private void AddAsh(Vector3 pos, Quaternion rot)
    {
        // Russ-Lager (alte Einrichtung): Schlacke kommt als Stueck ins Lager.
        if (SootAsItems)
        {
            if (!NetSync.IsClient && !sootStorage.IsFull)
                sootStorage.AddFromMachine(sootPrefab.name, sootKind, "", sootPieceMassKg);

            return;
        }

        // Neu: Das verbrannte Stueck bleibt als echtes Schlackestueck genau dort liegen (nur der Host erzeugt es, alle sehen es).
        if (PhysicalSlag)
        {
            if (AliveSlag() < maxSlagInFirebox)
            {
                if (!NetSync.IsClient)
                {
                    GameObject go = NetItems.Spawn(sootPrefab, pos + Vector3.up * 0.01f, rot, Vector3.zero, sootKind, "", sootPieceMassKg, true);

                    if (go != null)
                        slagItems.Add(go);
                }
            }
            else
            {
                // Feuerraum voll von Schlacke: der Rest faellt als Asche durch den Rost.
                soot = Mathf.Min(maxSoot, soot + 1f);
            }

            return;
        }

        // Ohne Modelle: nur eine Zahl (abpumpen wie frueher).
        soot = Mathf.Min(maxSoot, soot + 1f);
    }

    // Wie viele der erzeugten Schlackestuecke liegen noch im Feuerraum (nicht herausgenommen)?
    private int AliveSlag()
    {
        if (fireBed == null)
            return 0;

        float r = Mathf.Max(fireBedSize.x, fireBedSize.y) * 0.5f + 0.4f;
        int n = 0;

        for (int i = slagItems.Count - 1; i >= 0; i--)
        {
            GameObject g = slagItems[i];

            if (g == null || (g.transform.position - fireBed.position).sqrMagnitude > r * r)
                slagItems.RemoveAt(i);
            else
                n++;
        }

        return n;
    }

    // ---------- Stuecke: Verwaltung und Optik ----------

    private void AddPiece(int kind, float burn, float ignite)
    {
        Piece p = new Piece();
        p.kind = kind;
        p.burn = burn;
        p.ignite = ignite;

        switch (kind)
        {
            case 1: p.heat = Mathf.Max(0.1f, charcoalHeatValue); p.ash = charcoalAshShare; break;
            case 2: p.heat = Mathf.Max(0.1f, woodHeatValue); p.ash = woodAshShare; break;
            default: p.heat = Mathf.Max(0.1f, coalHeatValue); p.ash = coalAshShare; break;
        }

        // Ersten freien Platz im Feuerraum nehmen.
        bool[] used = new bool[SlotCount];

        foreach (Piece q in pieces)
        {
            if (q.slot >= 0 && q.slot < SlotCount)
                used[q.slot] = true;
        }

        p.slot = 0;

        while (p.slot < SlotCount - 1 && used[p.slot])
            p.slot++;

        // Lage: Gitter 4 x 3 je Lage mit kleiner Zufallsabweichung, zweite Lage darueber.
        int layer = p.slot / SlotsPerLayer;
        int r = p.slot % SlotsPerLayer;
        int col = r % 4;
        int row = r / 4;
        System.Random rnd = new System.Random(p.slot * 7919 + 13);
        float jx = ((float)rnd.NextDouble() - 0.5f) * 0.05f;
        float jz = ((float)rnd.NextDouble() - 0.5f) * 0.05f;
        p.localPos = new Vector3((col / 3f - 0.5f) * fireBedSize.x + jx, layer * 0.07f, (row / 2f - 0.5f) * fireBedSize.y + jz);
        p.localRot = Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f);

        pieces.Add(p);
        CreatePieceVisual(p);
    }

    private void RemovePiece(int index)
    {
        Piece p = pieces[index];

        if (p.go != null)
            Destroy(p.go);

        if (p.mats != null)
        {
            foreach (Material m in p.mats)
            {
                if (m != null)
                    Destroy(m);
            }
        }

        pieces.RemoveAt(index);
    }

    private static bool TryGetMainColor(GameObject prefab, out Color color)
    {
        color = Color.white;

        if (prefab == null)
            return false;

        foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
        {
            Material m = r.sharedMaterial;

            if (m == null)
                continue;

            if (m.HasProperty("_Color"))
            {
                color = m.GetColor("_Color");
                return true;
            }

            if (m.HasProperty("_BaseColor"))
            {
                color = m.GetColor("_BaseColor");
                return true;
            }
        }

        return false;
    }

    private void ReadModelColors()
    {
        if (modelColorsRead)
            return;

        modelColorsRead = true;
        modelCoal = coalColor;
        modelSlag = slagColor;

        if (!useModelColors)
            return;

        Color c;

        if (TryGetMainColor(burnPiecePrefab, out c))
            modelCoal = c;

        if (TryGetMainColor(sootPrefab, out c))
            modelSlag = c;
    }

    // Baut die Optik eines Stuecks aus den Meshes des Kohle-Prefabs nach (ohne Skripte, Collider oder Rigidbody).
    private void CreatePieceVisual(Piece p)
    {
        if (!ShowPieces)
            return;

        GameObject src = burnPiecePrefab;
        ReadModelColors();

        GameObject root = new GameObject("Kohlestueck");
        root.transform.SetParent(fireBed, false);
        root.transform.localPosition = p.localPos;
        root.transform.localRotation = p.localRot;

        // Ist der Feuerraum skaliert, gleichen wir das aus, damit das Stueck seine echte Groesse hat.
        Vector3 ls = fireBed.lossyScale;
        root.transform.localScale = new Vector3(
            Mathf.Abs(ls.x) > 0.0001f ? 1f / ls.x : 1f,
            Mathf.Abs(ls.y) > 0.0001f ? 1f / ls.y : 1f,
            Mathf.Abs(ls.z) > 0.0001f ? 1f / ls.z : 1f);

        List<Material> mats = new List<Material>();

        foreach (MeshFilter mf in src.GetComponentsInChildren<MeshFilter>(true))
        {
            MeshRenderer mr = mf.GetComponent<MeshRenderer>();

            if (mr == null || mf.sharedMesh == null)
                continue;

            GameObject part = new GameObject("Teil");
            part.transform.SetParent(root.transform, false);

            Matrix4x4 m = src.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            part.transform.localPosition = m.GetColumn(3);
            part.transform.localRotation = m.rotation;
            part.transform.localScale = m.lossyScale;

            part.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            MeshRenderer nr = part.AddComponent<MeshRenderer>();

            Material[] shared = mr.sharedMaterials;
            Material[] inst = new Material[shared.Length];

            for (int i = 0; i < shared.Length; i++)
            {
                inst[i] = shared[i] != null ? new Material(shared[i]) : new Material(Shader.Find("Standard"));
                inst[i].EnableKeyword("_EMISSION");
                mats.Add(inst[i]);
            }

            nr.sharedMaterials = inst;
        }

        p.go = root;
        p.mats = mats.ToArray();
        ApplyPieceVisual(p, 0f);
    }

    // Farbe (Kohle -> Schlacke nach Abbrand) und Gluehen (nach Zuendung, am staerksten mitten im Abbrand).
    private void ApplyPieceVisual(Piece p, float flicker)
    {
        if (p.go == null)
            return;

        Color baseColor = Color.Lerp(modelCoal, modelSlag, Mathf.SmoothStep(0f, 1f, p.burn));

        float glow = 0f;

        if (IsFireLit)
            glow = Mathf.Clamp01(p.ignite * 2f - 0.2f) * Mathf.Lerp(1f, 0.25f, p.burn)
                 * Mathf.Clamp01(0.3f + fire) * (0.85f + 0.3f * flicker);

        Color emission = emberColor * (glow * emberIntensity);

        foreach (Material m in p.mats)
        {
            if (m == null)
                continue;

            if (m.HasProperty("_Color"))
                m.SetColor("_Color", baseColor);

            if (m.HasProperty("_BaseColor"))
                m.SetColor("_BaseColor", baseColor);

            if (m.HasProperty("_EmissionColor"))
                m.SetColor("_EmissionColor", emission);
        }
    }

    private void UpdatePieceVisuals()
    {
        foreach (Piece p in pieces)
        {
            if (p.go == null && ShowPieces)
                CreatePieceVisual(p);

            ApplyPieceVisual(p, Mathf.PerlinNoise(Time.time * 3f + p.slot * 7.3f, 0.5f));
        }
    }

    private void OnDestroy()
    {
        foreach (Piece p in pieces)
        {
            if (p.mats == null)
                continue;

            foreach (Material m in p.mats)
            {
                if (m != null)
                    Destroy(m);
            }
        }
    }

    private void UpdateSteam()
    {
        isVenting = false;

        // Dampf entsteht nur bei Feuer und vorhandenem Wasser.
        if (!IsBurning || waterLevel <= 0f)
            return;

        float water = Mathf.Min(
            waterLevel,
            evaporationPerSecond * fire * Time.deltaTime
        );

        waterLevel -= water;
        steam += water * steamPerWater;

        // Sicherheitsventil: Überschüssiger Dampf geht verloren.
        if (steam > steamCapacity)
        {
            steam = steamCapacity;
            isVenting = true;
        }
    }

    // Ist im Kessel noch Platz fuer Kohle?
    public bool HasCoalSpace => pieces.Count < Mathf.Min(maxCoalStock, SlotCount);

    // Der Einwurf meldet vor dem Kommando, was geworfen wurde (Kohle / Holzkohle / Holz), damit Heizwert und Asche stimmen.
    // Mitspieler ohne diese Meldung rechnen mit normaler Kohle.
    public void NoteThrown(ItemKind kind)
    {
        pendingKinds.Enqueue(kind == ItemKind.Charcoal ? 1 : kind == ItemKind.Wood ? 2 : 0);
    }

    // Wird vom Einwurf (per Kommando) aufgerufen. true = Stueck wurde angenommen.
    public bool TryAddCoal()
    {
        int kind = pendingKinds.Count > 0 ? pendingKinds.Dequeue() : 0;

        if (!HasCoalSpace)
            return false;

        AddPiece(kind, 0f, 0f);
        return true;
    }

    // Entnimmt Dampf (z. B. fuer eine Lokomotive). Gibt zurueck, wie viel wirklich da war.
    public float ConsumeSteam(float amount)
    {
        float taken = Mathf.Clamp(amount, 0f, steam);
        steam -= taken;
        return taken;
    }

    // Fuellt Wasser nach (z. B. aus dem Tender). Gibt die aufgenommene Menge zurueck.
    public float AddWater(float amount)
    {
        float accepted = Mathf.Clamp(amount, 0f, waterCapacity - waterLevel);
        waterLevel += accepted;
        return accepted;
    }

    // Manuelle Entnahme von Ruß (ganze Stücke).
    public int TakeSoot(int amount)
    {
        // Im Stueck-Modus nimmt man den Russ mit E aus dem Feuerraum, nicht ueber diese Funktion.
        if (SootAsItems)
            return 0;

        int taken = Mathf.Clamp(amount, 0, SootCount);
        soot -= taken;
        return taken;
    }

    // ---------- IPortOwner ----------

    public float GetAvailable(Port port)
    {
        switch (port.Medium)
        {
            case PortMedium.Steam: return steam;
            case PortMedium.Soot: return SootAsItems ? 0f : soot;
            default: return 0f;
        }
    }

    public float GetFreeSpace(Port port)
    {
        if (port.Medium == PortMedium.Water)
            return waterCapacity - waterLevel;

        return 0f;
    }

    public float TakeFrom(Port port, float amount)
    {
        float taken;

        switch (port.Medium)
        {
            case PortMedium.Steam:
                taken = Mathf.Clamp(amount, 0f, steam);
                steam -= taken;
                return taken;

            case PortMedium.Soot:
                if (SootAsItems)
                    return 0f;

                taken = Mathf.Clamp(amount, 0f, soot);
                soot -= taken;
                return taken;

            default:
                return 0f;
        }
    }

    public float GiveTo(Port port, float amount)
    {
        if (port.Medium != PortMedium.Water)
            return 0f;

        float accepted = Mathf.Clamp(
            amount, 0f, waterCapacity - waterLevel
        );

        waterLevel += accepted;
        return accepted;
    }

    // ---------- Testhilfen (Rechtsklick auf die Komponente) ----------

    [ContextMenu("Debug: Wasser +50")]
    private void DebugAddWater()
    {
        waterLevel = Mathf.Min(waterCapacity, waterLevel + 50f);
    }

    [ContextMenu("Debug: Kohle +5")]
    private void DebugAddCoal()
    {
        for (int i = 0; i < 5 && HasCoalSpace; i++)
            AddPiece(0, 0f, 0f);
    }

    private void OnGUI()
    {
        if (!showDebugInfo)
            return;

        Camera cam = Camera.main;

        if (cam == null && Camera.allCamerasCount > 0)
            cam = Camera.allCameras[0];

        if (cam == null)
            return;

        // Position des Info-Textes: am Anker, sonst ueber der Maschine.
        Vector3 world = infoAnchor != null
            ? infoAnchor.position
            : transform.position + Vector3.up * debugHeight;

        if ((world - cam.transform.position).sqrMagnitude
            > debugDistance * debugDistance)
            return;

        Vector3 screen = cam.WorldToScreenPoint(world);

        if (screen.z <= 0f)
            return;

        string status = Loc.T(
            (machineSwitch != null && !machineSwitch.IsOn) ? "boiler.status.off"
            : IsDry ? "boiler.status.dry"
            : isVenting ? "boiler.status.venting"
            : IsBurning ? "boiler.status.burning"
            : "boiler.status.idle");

        string text = Loc.T(
            "boiler.info",
            status,
            pieces.Count, maxCoalStock,
            waterLevel.ToString("F1"), waterCapacity,
            steam.ToString("F1"), steamCapacity,
            (Pressure01 * 100f).ToString("F0"),
            SootCount, SootLimit,
            Mathf.RoundToInt(fire * 100f),
            Loc.T(autoRegulation ? "boiler.fire.auto" : "boiler.fire.manual"));

        GameSettings.DrawBoxAbove(screen, text);
    }

    // ---------- Speichern ----------

    public void SaveState(StateBag bag)
    {
        bag.SetString("pieces", SerializePieces());
        bag.SetFloat("bedheat", bedHeat);
        bag.SetFloat("soot", soot);
        bag.SetFloat("sootcarry", ashCarry);
        bag.SetFloat("water", waterLevel);
        bag.SetFloat("steam", steam);
        bag.SetFloat("fire", fire);
        bag.SetBool("auto", autoRegulation);
        bag.SetFloat("manual", manualFire);
    }

    public void LoadState(StateBag bag)
    {
        LoadPieces(bag);
        bedHeat = Mathf.Clamp01(bag.GetFloat("bedheat", bedHeat));
        soot = Mathf.Clamp(bag.GetFloat("soot", soot), 0f, maxSoot);
        ashCarry = Mathf.Clamp(bag.GetFloat("sootcarry", ashCarry), 0f, 1f);
        waterLevel = Mathf.Clamp(bag.GetFloat("water", waterLevel), 0f, waterCapacity);
        steam = Mathf.Clamp(bag.GetFloat("steam", steam), 0f, steamCapacity);
        fire = Mathf.Clamp01(bag.GetFloat("fire", fire));
        autoRegulation = bag.GetBool("auto", autoRegulation);
        manualFire = Mathf.Clamp01(bag.GetFloat("manual", manualFire));
    }

    // Stuecke als Text: "burn:ignite:kind;burn:ignite:kind".
    private string SerializePieces()
    {
        StringBuilder sb = new StringBuilder();

        foreach (Piece p in pieces)
        {
            if (sb.Length > 0)
                sb.Append(';');

            sb.Append(p.burn.ToString("0.###", CultureInfo.InvariantCulture)).Append(':')
              .Append(p.ignite.ToString("0.###", CultureInfo.InvariantCulture)).Append(':')
              .Append(p.kind);
        }

        return sb.ToString();
    }

    private void LoadPieces(StateBag bag)
    {
        for (int i = pieces.Count - 1; i >= 0; i--)
            RemovePiece(i);

        string text = bag.GetString("pieces", "");

        if (!string.IsNullOrEmpty(text))
        {
            foreach (string entry in text.Split(';'))
            {
                string[] t = entry.Split(':');
                float burn, ign;
                int kind;

                if (t.Length == 3
                    && float.TryParse(t[0], NumberStyles.Float, CultureInfo.InvariantCulture, out burn)
                    && float.TryParse(t[1], NumberStyles.Float, CultureInfo.InvariantCulture, out ign)
                    && int.TryParse(t[2], out kind))
                    AddPiece(Mathf.Clamp(kind, 0, 2), Mathf.Clamp01(burn), Mathf.Clamp01(ign));
            }

            return;
        }

        // Alter Spielstand (erste Fassungen): Vorrat als Zahl, brennende Stuecke als "burn:spent".
        int oldStock = Mathf.Clamp(bag.GetInt("coal", 0), 0, Mathf.Min(maxCoalStock, SlotCount));

        string oldBed = bag.GetString("bed", "");

        if (!string.IsNullOrEmpty(oldBed))
        {
            foreach (string entry in oldBed.Split(';'))
            {
                string[] t = entry.Split(':');
                float burn;

                if (t.Length == 2 && float.TryParse(t[0], NumberStyles.Float, CultureInfo.InvariantCulture, out burn) && t[1] != "1")
                    AddPiece(0, Mathf.Clamp01(burn), 1f);
            }
        }
        else
        {
            float oldTimer = bag.GetFloat("burn", 0f);

            if (oldTimer > 0f)
                AddPiece(0, Mathf.Clamp01(1f - oldTimer / Mathf.Max(0.1f, burnSecondsPerCoal)), 1f);
        }

        for (int i = 0; i < oldStock && HasCoalSpace; i++)
            AddPiece(0, 0f, 0f);
    }
}