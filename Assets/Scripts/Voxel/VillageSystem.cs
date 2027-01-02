using System.Collections.Generic;
using UnityEngine;

// Ein Gebaeude-Typ, aus dem Doerfer bestehen. Im Inspector aenderbar.
// Ohne Prefab wird ein einfacher Platzhalter (Quader mit Dach) gebaut.
// Grundpreis einer Ware (im Inspector bearbeitbar).
[System.Serializable]
public class VillageGoodPrice
{
    public string good = "Coal";
    [Tooltip("Preis pro Stueck bei mittlerem Lagerbestand.")]
    public float basePrice = 5f;
}

// Wo im Dorf steht ein Gebaeude-Typ?
public enum VillagePlacement
{
    Street,     // entlang der Strassen (normale Haeuser)
    Center,     // an der Hauptstrasse in der Dorfmitte (Rathaus, Brunnen ...)
    StreetEnd   // quer am Ende der Hauptstrasse (Bahnhof ...)
}

[System.Serializable]
public class VillageBuildingType
{
    public string name = "House";

    [Tooltip("Grundflaeche in Metern: X = Breite entlang der Strasse, Y = Tiefe. Die Vorderseite (Tuer) soll in Richtung +Z des Prefabs zeigen.")]
    public Vector2 footprint = new Vector2(7f, 6f);

    [Tooltip("Wie oft dieser Typ vorkommt (relativ zu den anderen). 0 = wird nie zufaellig gewaehlt.")]
    public float weight = 1f;

    [Header("Vorkommen")]
    [Tooltip("Wo im Dorf steht er? Street = entlang der Strassen, Center = in der Mitte, StreetEnd = am Ende der Hauptstrasse. Center und StreetEnd werden nur gebaut, wenn 'Min Per Village' > 0 ist.")]
    public VillagePlacement placement = VillagePlacement.Street;
    [Tooltip("Mindestens so oft kommt er in einem Dorf vor (0 = nur zufaellig). 1 = in jedem passenden Dorf einmal (z. B. Rathaus, Bahnhof).")]
    public int minPerVillage = 0;
    [Tooltip("Hoechstens so oft kommt er in einem Dorf vor (0 = unbegrenzt).")]
    public int maxPerVillage = 0;
    [Range(0f, 1f)]
    [Tooltip("Wahrscheinlichkeit, dass ein Dorf die Pflicht-Gebaeude ('Min Per Village') ueberhaupt bekommt.")]
    public float appearChance = 1f;
    [Tooltip("Erst Doerfer mit mindestens so vielen Gebaeuden bekommen diesen Typ (kleine Doerfer bleiben ohne Rathaus, Bahnhof ...).")]
    public int minVillageBuildings = 0;

    [Tooltip("Prefabs dieses Typs (Ursprung am Boden, Mitte der Grundflaeche). Mehrere = zufaellige Auswahl. Leer = Platzhalter.")]
    public GameObject[] prefabs;

    [Tooltip("Haus-Baupläne aus dem Haus-Editor (werden benutzt, wenn keine Prefabs eingetragen sind). Mehrere = zufaellige Auswahl pro Gebaeude.")]
    public HouseBlueprint[] blueprints;

    [Tooltip("An: 'Footprint' wird automatisch aus dem groessten Bauplan uebernommen.")]
    public bool footprintFromBlueprints = true;

    [Header("Platzhalter (wenn kein Prefab)")]
    public float fallbackHeight = 3.5f;
    public Color fallbackColor = new Color(0.72f, 0.62f, 0.48f);
    [Tooltip("Platzhalter als Zylinder statt Quader (Brunnen, Turm).")]
    public bool fallbackRound = false;
}

// Plan eines einzelnen Teils eines Dorfes (Gebaeude, Strassenstueck oder Schild).
public class VillagePart
{
    public int type;          // Index in buildingTypes, oder PartStreet / PartSign
    public string typeName;   // Name des Typs (z. B. "Station"), "Street" oder "Sign"
    public Vector3 pos;       // Mitte der Grundflaeche (Hoehe = Dorfniveau)
    public float yaw;
    public Vector2 size;      // Grundflaeche
    public int variant;       // Zufallszahl fuer die Prefab-Auswahl
    public string good;       // nur bei Minen (PartMine): welche Ware dort gefoerdert wird
    public bool groundPrepared;   // nur bei Minen: Boden wurde schon eingeebnet
    public Vector3 trackDir;      // nur Bahnsteig: Richtung (Welt) vom Bahnsteig zum Gleis
    public bool ownHeight;        // Teil steht auf eigener Hoehe (pos.y) statt auf dem Dorfniveau (Minen-Haltestelle)

    // Wachstum (siehe VillageExpansion): grown = erst im Spiel entstanden (nicht aus dem Seed). built = steht (sonst
    // Baustelle bis buildEnd). removed = wurde abgerissen.
    public bool grown;
    public bool built = true;
    public bool removed;
    public double buildEnd;
    public float buildDuration;
}

// Haltestelle an einer Dorfmine: ein kurzes Gleis mit Bahnsteig neben der Verladestation.
// Das Gleis verlaeuft von stopA (Grubenseite, Sackgasse) nach stopB (Dorfseite). An stopB schliesst die
// Strecke zum Bahnhof des Dorfes an.
public class MineStop
{
    public string key;            // eindeutig pro Mine (Ware + Vorkommen), nur Buchstaben/Ziffern
    public string good;           // Ware der Mine (Coal, IronOre)
    public Vector3 stopA, stopB;
}

// Der komplette, aus dem Seed berechnete Plan eines Dorfes.
// Wie viele Doerfer entstehen?
public enum VillageMode
{
    Infinite,   // theoretisch unendlich viele Doerfer (Zufall pro Region)
    Limited     // wenige Doerfer in einem Umkreis um das Startdorf
}

public class VillagePlan
{
    public int id;
    public bool isStart;        // Startdorf (hier beginnt der Spieler)
    public bool isOutpost;      // kleine Siedlung (Stadtteil) bei einer weit entfernten Mine
    public bool forceStation;   // bekommt immer einen Bahnhof
    public bool hasLoop;        // Stationsgleis hat ein zweites Gleis als Umgehung (Ausweichgleis)
    public Vector3 loopSide;    // Richtung (waagerecht, Einheitsvektor) vom Stationsgleis zum Ausweichgleis
    public float loopSpacing;   // Abstand der beiden Gleise (Meter)
    public Vector3 playerStart; // Startpunkt des Spielers (nur im Startdorf benutzt), auf der Hauptstrasse
    public string name;
    public Vector3 center;     // Mitte (y = Niveau des Dorfes)
    public float yaw;          // Richtung der Hauptstrasse
    public float level;        // Hoehe, auf die alles eingeebnet wird
    public float streetLength;
    public float radius;       // alles liegt innerhalb dieses Radius um die Mitte
    public List<VillagePart> parts = new List<VillagePart>();
    public string[] produces;   // Namen aus VillageSystem > Goods

    // Zusaetzliche Reichweite fuer Minen weit ausserhalb des Dorfes (Meter ab der Mitte): Solange der Spieler
    // in dieser Naehe ist, werden auch die Minenteile gebaut.
    public float extraRadius;
    public string[] needs;

    // Haltepunkt am Bahnhof (nur wenn das Dorf einen Bahnhof hat): das Stationsgleis laeuft von
    // stopA nach stopB (Hoehe = Bodenhoehe, Richtung stopYaw in Grad). Daran halten spaeter die Zuege.
    public bool hasStop;
    public Vector3 stopA, stopB;
    public float stopYaw;

    // Haltestellen der Dorfminen (entstehen zusammen mit der Verladestation).
    public List<MineStop> mineStops = new List<MineStop>();

    // Erstes Teil mit diesem Typ-Namen (z. B. "Station"); null = gibt es in diesem Dorf nicht.
    public VillagePart FindPart(string typeName)
    {
        foreach (VillagePart p in parts)
        {
            if (p.typeName == typeName)
                return p;
        }

        return null;
    }

    public bool Has(string typeName)
    {
        return FindPart(typeName) != null;
    }
}

// Zufaellige, aber vom Seed abhaengige Doerfer.
//
// So funktioniert es:
//  - Die Welt wird in Regionen eingeteilt (z. B. 220 x 220 m). Aus Seed + Regionsnummer wird ein
//    Zufallswert berechnet: Er entscheidet, OB in der Region ein Dorf liegt und WIE es aussieht.
//    Gleicher Seed = gleiche Doerfer, auf jedem Rechner (auch im Mehrspieler).
//  - Das Gelaende wird als "Generator-Operation" eingeebnet. Das passiert, noch bevor die Spalte
//    des Gelaendes entsteht, und wird nicht extra gespeichert.
//  - Die Gebaeude werden erst gebaut, wenn der Spieler nah genug ist und der Boden fertig ist,
//    und wieder entfernt, wenn er sich entfernt. Aenderungen der Spieler am Gelaende bleiben erhalten.
//
// EINRICHTUNG: Dieses Skript an ein beliebiges Objekt in der Szene haengen (z. B. das der VoxelWorld).
public partial class VillageSystem : MonoBehaviour
{
    public const int PartStreet = -1;
    public const int PartSign = -2;
    public const int PartPlatform = -3;   // Bahnsteig am Bahnhof (Platzhalter)
    public const int PartMine = -5;       // Verladestation einer Mine (Tagebau)
    public const int PartBoard = -6;      // Anzeigetafel mit Uhr am Bahnsteig
    public const int PartRailBed = -4;    // nur Gelaende-Einebnung fuer das Stationsgleis (kein Objekt)

    [Header("Verteilung")]
    [Tooltip("Kantenlaenge einer Region in Metern. In jeder Region liegt hoechstens ein Dorf.")]
    public float regionSizeMeters = 260f;
    [Range(0f, 1f)]
    [Tooltip("Wahrscheinlichkeit, dass eine Region ein Dorf bekommt.")]
    public float villageChance = 0.45f;
    [Tooltip("Mindestabstand zum Startpunkt der Welt in Metern.")]
    public float minDistanceFromSpawn = 30f;
    [Tooltip("Hoechster erlaubter Hoehenunterschied am Dorfplatz (Meter). Zu huegelige Stellen bekommen kein Dorf.")]
    public float maxHeightRange = 4f;
    [Tooltip("Hoechste Abweichung (Meter) zwischen dem Dorfniveau und dem natuerlichen Gelaende unter einem Gebaeude, einer Strasse oder " +
             "dem Stationsgleis. Ist sie groesser, probiert das Dorf andere Ausrichtungen aus und nimmt die mit dem wenigsten Erdarbeiten. " +
             "0 = keine Pruefung.")]
    public float maxPartDeviation = 2f;
    [Tooltip("Das Stationsgleis eines Dorfes zeigt hoechstens so viele Grad (0 = aus) neben der Richtung zum naechsten Nachbardorf vorbei, " +
             "damit die Strecke dorthin sauber abbiegen kann. 90 = beliebige Ausrichtung.")]
    [Range(0f, 90f)] public float stationAlignAngle = 40f;
    [Tooltip("Nachbardoerfer bis zu dieser Entfernung (Meter) werden fuer die Ausrichtung beachtet (etwa die laengste Strecke zwischen Bahnhoefen).")]
    public float neighborAlignDistance = 650f;
    [Tooltip("So viele andere Ausrichtungen werden hoechstens ausprobiert.")]
    [Range(0, 11)] public int layoutYawTries = 8;
    [Tooltip("An: Doerfer entstehen nur in echten Taelern (Talsohle der Gelaende-Taeler), nicht auf irgendeiner flachen Stelle. " +
             "Gibt es in der Welt keine Taeler (Valley Width/Depth = 0), wird das ignoriert.")]
    public bool onlyInValleys = true;
    [Range(0f, 1f)]
    [Tooltip("Wie tief im Tal der Dorfplatz liegen muss (0 = Talrand, 1 = genau Talmitte). Hoeher = nur mitten im Tal, aber seltener.")]
    public float minValleyAmount = 0.55f;
    [Tooltip("An: Doerfer entstehen nur in Taelern bzw. auf Ebenen, nicht auf Plateaus, Kuppen oder Huegeln (sonst muss viel Gelaende abgetragen werden).")]
    public bool onlyInLowlands = true;
    [Tooltip("Bis zu dieser Entfernung (Meter) wird die Umgebung des Dorfplatzes geprueft. Sollte groesser sein als die Hoehenzuege des Gelaendes.")]
    public float lowlandRadius = 450f;
    [Tooltip("Der Dorfplatz darf hoechstens so viele Meter ueber dem MITTLEREN Gelaende der Umgebung (bis 'Lowland Radius') liegen. " +
             "Verhindert Doerfer auf Huegeln und Kuppen, auch wenn dort nicht viel tiefer liegt. Kleiner = strenger.")]
    public float maxAboveSurroundings = 1f;
    [Tooltip("Ein Messpunkt in der Umgebung zaehlt als 'tiefer', wenn er mindestens so viele Meter unter dem Dorfniveau liegt.")]
    public float lowerMargin = 3f;
    [Tooltip("Hoechster Anteil (0-1) tieferer Messpunkte in der Umgebung. Auf einem Plateau liegt fast alles tiefer; im Tal fast nichts. Kleiner = strenger.")]
    [Range(0f, 1f)] public float maxLowerFraction = 0.2f;

    [Header("Zusaetzliche Gebaeude")]
    [Tooltip("An: Baeckerei, Gasthaus, Schmiede, Kapelle, Postamt, Feuerwehrhaus, Saegewerk und Windmuehle werden (falls sie in der Liste " +
             "oben fehlen) automatisch ergaenzt. Eigene Prefabs/Werte: einfach Eintraege mit diesen Namen in die Liste setzen.")]
    public bool extraBuildings = true;

    [Header("Boden (Strassen, Hoefe, Plaetze)")]
    [Tooltip("An: Strassen, Hoefe und Plaetze werden direkt in den Gelaendeboden gemalt (Erde/Schotter) - dort waechst dann kein Gras.")]
    public bool paintGround = true;
    [Tooltip("An: Zusaetzlich liegen die alten Strassenplatten auf den Strassen (normalerweise aus).")]
    public bool streetPlates = false;
    [Tooltip("Material der Strassen (Stein = heller Schotter, hebt sich von der Erde der Hoefe ab). Gespeicherte Szenen behalten ihren alten Wert: dann hier umstellen.")]
    public BlockType streetMaterial = BlockType.Stone;
    [Tooltip("Material der Plaetze (Dorfplatz, Bahnhofsvorplatz, Vorplaetze).")]
    public BlockType plazaMaterial = BlockType.Stone;
    [Tooltip("Material um die Haeuser herum (festgetretener Boden).")]
    public BlockType yardMaterial = BlockType.Dirt;

    [Header("Dekoration")]
    [Tooltip("An: Laternen, Zaeune, Holzstapel, Heuballen, Kisten und Baenke in den Doerfern (Platzhalter).")]
    public bool decorEnabled = true;
    [Range(0f, 1f)]
    [Tooltip("Wie viel Dekoration (0 = wenig, 1 = viel).")]
    public float decorDensity = 0.8f;

    [Tooltip("An: Die Strassenlaternen werfen nachts echtes Licht (Punktlichter). Aus = sie glimmen nur.")]
    public bool lampLights = true;

    [Tooltip("Reichweite des Laternenlichts in Metern.")]
    [Min(2f)] public float lampLightRange = 13f;

    [Tooltip("Helligkeit des Laternenlichts.")]
    [Min(0f)] public float lampLightIntensity = 1.6f;

    [Tooltip("Farbe des Laternenlichts.")]
    public Color lampLightColor = new Color(1f, 0.82f, 0.5f);

    [Tooltip("Nur Laternen in dieser Naehe (Meter) zur Kamera leuchten wirklich (spart Leistung). Weiter weg glimmen sie nur.")]
    [Min(10f)] public float lampLightDistance = 70f;

    [Header("Bewohner")]
    [Tooltip("An: In den Doerfern leben Figuren mit Tagesablauf (aufstehen, arbeiten, Feierabend am Dorfplatz, schlafen).")]
    public bool residentsEnabled = true;
    [Tooltip("So viele Bewohner hat ein Dorf hoechstens (Haeuser bekommen 1-2 Bewohner).")]
    [Min(0)] public int maxResidentsPerVillage = 12;
    [Tooltip("Gehgeschwindigkeit der Bewohner in Metern pro Sekunde (Echtzeit).")]
    [Min(0.3f)] public float residentWalkSpeed = 1.3f;

    [Header("Dorf-Modus")]
    [Tooltip("Infinite: theoretisch unendlich viele Doerfer. Limited: nur wenige Doerfer in einem Umkreis um das Startdorf.")]
    public VillageMode mode = VillageMode.Infinite;
    [Tooltip("Der Spieler beginnt in einem Dorf (das Startdorf liegt in der Mitte des Startpunkts und hat immer einen Bahnhof). " +
             "Achtung: Verschiebt das Dorf-Raster, in alten Spielstaenden liegen die Doerfer dann woanders. Im Modus Limited immer an.")]
    public bool startInVillage = true;

    [Header("Wenige Doerfer (nur Modus Limited)")]
    [Tooltip("Anzahl Doerfer inklusive Startdorf.")]
    [Min(1)] public int limitedVillageCount = 8;
    [Tooltip("Kleinster Abstand zwischen zwei Dorfmitten (Meter). Sollte mindestens so gross sein wie zwei Dorfradien, sonst ueberlappen sie.")]
    public float limitedMinSpacing = 230f;
    [Tooltip("Groesster Abstand eines neuen Dorfes zu seinem Nachbarn (Meter). Die Doerfer reihen sich so lose aneinander, nicht zentral.")]
    public float limitedMaxSpacing = 380f;
    [Tooltip("Kein Dorf liegt weiter als so viele Meter vom Startdorf entfernt.")]
    public float limitedRadius = 900f;

    [Header("Siedlungen (Stadtteile bei weit entfernten Minen)")]
    [Tooltip("An: Bei Kohle-/Erzvorkommen, die weit von jedem Dorf entfernt liegen, entsteht eine kleine Siedlung mit Bahnhof.")]
    public bool enableOutposts = true;
    [Range(0f, 1f)]
    [Tooltip("Modus Infinite: Wahrscheinlichkeit pro passender Region.")]
    public float outpostChance = 0.5f;
    [Tooltip("Ein Vorkommen muss mindestens so weit (Meter) von jedem Dorf weg sein, damit dort eine Siedlung entsteht.")]
    public float outpostMinVillageDistance = 320f;
    [Tooltip("Modus Limited: Hoechstzahl Siedlungen.")]
    [Min(0)] public int limitedOutposts = 2;
    public int outpostMinBuildings = 3;
    public int outpostMaxBuildings = 6;
    [Tooltip("Groesster Radius einer Siedlung um ihre Mitte (Meter).")]
    public float outpostRadius = 55f;

    [Header("Groesse")]
    [Tooltip("Gebaeude pro Dorf (zufaellig dazwischen, Strassen nicht mitgezaehlt).")]
    public int minBuildings = 6;
    public int maxBuildings = 18;
    public float streetWidth = 5f;
    [Tooltip("Hoechstzahl an Seitenstrassen pro Dorf (0 = nur die Hauptstrasse). Seitenstrassen gibt es erst ab 6 Gebaeuden.")]
    public int maxBranches = 3;
    [Tooltip("Groesster Radius eines Dorfes um seine Mitte. Die Regionsgroesse muss mindestens das Doppelte sein.")]
    public float maxVillageRadius = 90f;

    [Header("Gelaende")]
    [Tooltip("Breite des weichen Uebergangs am Rand der eingeebneten Flaechen.")]
    public float flattenBlend = 2.5f;
    [Tooltip("So weit wird um das Dorf herum die Erde an die Umgebung angepasst (Boeschung).")]
    public float backfillReach = 6f;
    public float backfillSlope = 0.9f;

    [Header("Namen und Waren")]
    [Tooltip("Erste Namenshaelften (Stein, Eich ...). Ein Dorfname = zufaellig eine hier + eine aus 'Name Suffixes'.")]
    public List<string> namePrefixes = new List<string>
    {
        "Stein", "Eich", "Kohl", "Berg", "Wald", "Muehl", "Bach", "Eisen", "Linden", "Birken",
        "Hohen", "Nieder", "Ober", "Rot", "Gruen", "Alt", "Neu", "Wolfs", "Fuchs", "Buchen"
    };
    [Tooltip("Zweite Namenshaelften (dorf, heim ...).")]
    public List<string> nameSuffixes = new List<string>
    {
        "dorf", "heim", "hausen", "bach", "hof", "feld", "tal", "berg", "bruck", "stadt", "au", "hagen"
    };
    [Tooltip("Waren, die Doerfer herstellen oder brauchen (Grundlage fuer Auftraege). Mindestens 3 eintragen.")]
    public List<string> goods = new List<string>
    {
        "Coal", "IronOre", "IronIngots", "Wood", "Charcoal", "Food", "Tools"
    };

    [Header("Wachstum der Doerfer (siehe VillageGrowth)")]
    [Tooltip("Wie schnell Doerfer Fortschritt sammeln (1 = Standard).")]
    [Min(0f)] public float growthSpeed = 1f;
    [Tooltip("Fortschritt (in Minuten bei voller Zufriedenheit), den ein Dorf von Stufe 1, 2, 3, 4 zur naechsten braucht.")]
    public float[] levelProgressNeeded = { 15f, 30f, 50f, 80f };
    [Tooltip("Wie schnell die Abwanderung bei Unzufriedenheit waechst (1 = Standard).")]
    [Min(0f)] public float declineSpeed = 1f;
    [Tooltip("So viel Abwanderung (Minuten bei voller Unzufriedenheit) bis das Dorf eine Stufe absteigt.")]
    [Min(1f)] public float declineNeeded = 45f;
    [Tooltip("Hoechstens so viele Minuten werden beim Nachrechnen eines weit entfernten Dorfes auf einmal gerechnet.")]
    [Min(1f)] public float growthMaxCatchUpMinutes = 10f;

    // Fortschritt, den ein Dorf der Stufe "level" zum Aufstieg braucht.
    public float LevelProgressNeeded(int level)
    {
        if (levelProgressNeeded == null || levelProgressNeeded.Length == 0)
            return 30f;

        return levelProgressNeeded[Mathf.Clamp(level - 1, 0, levelProgressNeeded.Length - 1)];
    }

    [Header("Wirtschaft")]
    [Tooltip("So viel passt von jeder Ware ins Lager eines Dorfes.")]
    public float stockCapacity = 100f;
    [Tooltip("So viele Stueck pro Minute (Spielzeit) stellt ein Dorf von jeder seiner Waren her.")]
    public float productionPerMinute = 2f;
    [Tooltip("So viele Stueck pro Minute (Spielzeit) verbraucht ein Dorf von jeder Ware, die es braucht.")]
    public float consumptionPerMinute = 1.5f;
    [Tooltip("Vorbereitung Personenverkehr: So viele Fahrgaeste pro Minute (Spielzeit) kommen in einem Dorf mit 10 Gebaeuden und Bahnhof am Bahnsteig an.")]
    public float passengersPerMinute = 2f;
    [Tooltip("So viele Fahrgaeste warten hoechstens am Bahnhof.")]
    public float passengerCapacity = 60f;
    [Tooltip("Grundpreise. Waren ohne Eintrag kosten den Standardpreis.")]
    public List<VillageGoodPrice> goodPrices = new List<VillageGoodPrice>
    {
        new VillageGoodPrice { good = "Coal",       basePrice = 5f },
        new VillageGoodPrice { good = "IronOre",    basePrice = 8f },
        new VillageGoodPrice { good = "IronIngots", basePrice = 40f },
        new VillageGoodPrice { good = "Wood",       basePrice = 6f },
        new VillageGoodPrice { good = "Charcoal",   basePrice = 9f },
        new VillageGoodPrice { good = "Food",       basePrice = 10f },
        new VillageGoodPrice { good = "Tools",      basePrice = 60f }
    };
    public float defaultPrice = 10f;
    [Tooltip("Zeigt in der Naehe eines Dorfes Lager, Ansehen und Geld als Text an (zum Testen).")]
    public bool showHud = true;

    [Header("Gebaeude")]
    [Tooltip("Alle Gebaeude-Typen. Normale Haeuser: Gewicht > 0. Sondergebaeude (Rathaus, Bahnhof, Fabrik ...): 'Min Per Village' und 'Max Per Village' einstellen, Reihenfolge egal.")]
    public List<VillageBuildingType> buildingTypes = new List<VillageBuildingType>
    {
        new VillageBuildingType { name = "House",    footprint = new Vector2(7f, 6f),   weight = 5f, fallbackHeight = 3.5f, fallbackColor = new Color(0.78f, 0.68f, 0.52f) },
        new VillageBuildingType { name = "BigHouse", footprint = new Vector2(9f, 7f),   weight = 2f, fallbackHeight = 5f,   fallbackColor = new Color(0.70f, 0.55f, 0.45f) },
        new VillageBuildingType { name = "Shop",     footprint = new Vector2(8f, 6f),   weight = 1f, maxPerVillage = 2, fallbackHeight = 3.5f, fallbackColor = new Color(0.60f, 0.66f, 0.72f) },
        new VillageBuildingType { name = "Barn",     footprint = new Vector2(11f, 8f),  weight = 1f, maxPerVillage = 2, fallbackHeight = 5f,   fallbackColor = new Color(0.55f, 0.30f, 0.25f) },
        new VillageBuildingType { name = "Well",     footprint = new Vector2(2.6f, 2.6f), weight = 0f, placement = VillagePlacement.Center, minPerVillage = 1, maxPerVillage = 1, fallbackHeight = 1.2f, fallbackColor = new Color(0.55f, 0.55f, 0.55f), fallbackRound = true },
        new VillageBuildingType { name = "TownHall", footprint = new Vector2(12f, 9f),  weight = 0f, placement = VillagePlacement.Center, minPerVillage = 1, maxPerVillage = 1, appearChance = 0.8f, minVillageBuildings = 10, fallbackHeight = 6.5f, fallbackColor = new Color(0.82f, 0.78f, 0.68f) },
        new VillageBuildingType { name = "Station",  footprint = new Vector2(14f, 8f),  weight = 0f, placement = VillagePlacement.StreetEnd, minPerVillage = 1, maxPerVillage = 1, appearChance = 0.6f, minVillageBuildings = 8, fallbackHeight = 4.5f, fallbackColor = new Color(0.50f, 0.36f, 0.30f) },
        new VillageBuildingType { name = "Factory",  footprint = new Vector2(16f, 12f), weight = 0.6f, maxPerVillage = 1, minVillageBuildings = 9, fallbackHeight = 7f, fallbackColor = new Color(0.45f, 0.45f, 0.48f) }
    };
    [Tooltip("Zusaetzliche Drehung der Prefabs (Grad), falls ihre Vorderseite nicht nach +Z zeigt.")]
    public float prefabYawOffset = 0f;
    [Tooltip("Material fuer Platzhalter. Leer = einfaches Standard-Material.")]
    public Material fallbackMaterial;
    public Color streetColor = new Color(0.38f, 0.35f, 0.31f);

    [Header("Bahnhof")]
    [Range(0f, 1f)]
    [Tooltip("Wahrscheinlichkeit, dass ein ausreichend grosses Dorf einen Bahnhof bekommt (0 = nie, 1 = immer). " +
             "Gilt unabhaengig von der Liste 'Building Types': Fehlt dort der Typ 'Station', wird er automatisch ergaenzt.")]
    public float stationChance = 0.6f;
    [Tooltip("Ab so vielen Gebaeuden bekommt ein Dorf einen Bahnhof.")]
    public int stationMinBuildings = 6;
    [Tooltip("Laenge des Stationsgleises hinter dem Bahnhof (Meter, hoechstens 56). Es wird beim Annaehern gebaut.")]
    public float stationTrackLength = 44f;
    [Tooltip("Laenge des Bahnsteigs (Meter, Platzhalter).")]
    public float platformLength = 26f;
    [Tooltip("An: Neben dem Stationsgleis liegt ein zweites Gleis als Umgehung/Ausweichgleis (zwei Weichen), damit sich Zuege begegnen koennen. " +
             "Das Stationsgleis wird dafuer automatisch verlaengert (abhaengig vom Kurvenradius).")]
    public bool stationLoop = true;
    [Tooltip("Abstand zwischen Stationsgleis und Ausweichgleis (Meter).")]
    [Range(3.5f, 8f)] public float stationLoopSpacing = 4.5f;
    [Tooltip("Zusaetzlicher Platz hinter dem Bahnhof fuer Bahnsteig und Gleis (Meter). Verkuerzt die Hauptstrasse entsprechend.")]
    public float stationDepthExtra = 9f;
    [Tooltip("Abstand des Stationsgleises zur Rueckseite des Bahnhofsgebaeudes (Meter). Der Bahnsteig liegt 3 m davor. " +
             "Groesser = mehr Platz zwischen Gebaeude und Gleis. Gilt nur fuer noch nicht gebaute Doerfer.")]
    [Range(4f, 14f)] public float stationTrackDistance = 5.2f;

    [Header("Minen (Tagebau)")]
    [Tooltip("Dorf-Waren Coal / IronOre werden im Tagebau aus einem Vorkommen in dieser Entfernung (Meter) gefoerdert. " +
             "Gibt es keines, stellt das Dorf die Ware nicht her.")]
    public float mineSearchRadius = 250f;
    [Tooltip("So viel Kubikmeter muessen mindestens erreichbar sein, damit sich eine Mine lohnt.")]
    public float mineMinReachableM3 = 15f;
    [Tooltip("Kubikmeter Vorkommen, die ein Stueck Kohle bzw. Erz verbrauchen (passend zum VoxelDigger).")]
    public float coalVolumePerUnit = 0.05f;
    public float ironVolumePerUnit = 0.08f;
    [Tooltip("Zum Testen: Pro Stueck wird so viel mehr aus dem Vorkommen entnommen (50 = die Grube waechst sichtbar schnell).")]
    public float mineVolumeScale = 1f;
    [Tooltip("Optional: eigene Verladestation. Leer = Platzhalter. Das Skript MineStation wird bei Bedarf ergaenzt. " +
             "Der Ursprung liegt am Boden, die Vorderseite (+Z) zeigt zur Grube.")]
    public GameObject mineStationPrefab;
    public Vector2 mineStationFootprint = new Vector2(10f, 8f);

    [Header("Minen-Haltestelle")]
    [Tooltip("Baut neben jeder Verladestation ein kurzes Gleis mit Bahnsteig, das mit dem Bahnhof des Dorfes verbunden wird.")]
    public bool buildMineStops = true;
    [Tooltip("Erst Minen, die mindestens so weit (Meter) vom Dorfrand entfernt sind, bekommen eine Haltestelle. " +
             "Liegt die Mine naeher am Dorf, geht man zu Fuss (ein Bahnhof direkt neben dem Dorf waere sinnlos).")]
    public float mineStopMinDistance = 90f;
    [Tooltip("Laenge des Haltestellen-Gleises (Meter).")]
    [Range(20f, 56f)] public float mineStopTrackLength = 32f;

    [Header("Pfade (in den Boden eingearbeitet)")]
    [Tooltip("An: Zwischen benachbarten Doerfern und von Doerfern zu ihren Minen entstehen Pfade. Sie sind Teil des Gelaendes " +
             "(Gras wird zu Erde, der Boden sinkt leicht ein), keine aufgesetzten Platten. Sie entstehen aus dem Seed und " +
             "sind bei allen Spielern gleich. Aenderungen gelten nur fuer noch nicht erzeugtes Gelaende.")]
    public bool enablePaths = true;

    [Tooltip("Wahrscheinlichkeit, dass zwei benachbarte Doerfer verbunden sind (0 bis 1).")]
    [Range(0f, 1f)] public float pathLinkChance = 0.9f;

    [Tooltip("Doerfer, deren Mitten weiter auseinander liegen (Meter), bekommen keinen Pfad.")]
    public float pathMaxLinkDistance = 520f;

    [Tooltip("Breite des Pfads zwischen Doerfern in Metern (der Kern; dazu kommt der weiche Rand).")]
    public float pathWidth = 1.8f;

    [Tooltip("Breite des Pfads zu einer Mine in Metern (meist etwas breiter, wegen Karren).")]
    public float minePathWidth = 2.6f;

    [Tooltip("Wie tief der Pfad einsinkt (Meter). 0 = nur die Farbe aendert sich, der Boden bleibt eben.")]
    public float pathGroove = 0.07f;

    [Tooltip("Breite des weichen Uebergangs am Pfadrand (Meter).")]
    public float pathSoftEdge = 0.7f;

    [Tooltip("Wie stark der Pfad auf der Strecke schlaengelt (Meter seitlich, hoechstens). 0 = gerade.")]
    public float pathMeander = 8f;

    [Tooltip("Laenge eines Pfad-Abschnitts in Metern (kleiner = glatter, aber mehr Rechenarbeit).")]
    public float pathSegmentLength = 4f;

    [Tooltip("Der Pfad beginnt am naechsten Strassenstueck des Dorfes, wenn es innerhalb dieses Abstands (Meter) vom " +
             "Dorfrand in Richtung des Ziels liegt. Sonst beginnt er am Dorfrand.")]
    public float pathSnapToStreet = 40f;

    [Header("Aufbau im Spiel")]
    [Tooltip("Gebaeude im Umkreis von so vielen Metern um den Spieler werden aufgebaut.")]
    public float spawnRadius = 130f;
    [Tooltip("So viele Dorfteile (Haus, Strasse, Schild ...) werden hoechstens pro Durchlauf (alle 0,4 s) gebaut. " +
             "Weniger = gleichmaessiger, ein Dorf erscheint dafuer etwas langsamer.")]
    [Min(1)] public int maxPartsPerTick = 3;
    [Tooltip("Zeitbudget (Millisekunden) fuers Bauen pro Durchlauf. Nach jedem Teil geprueft, mindestens ein Teil wird fertig.")]
    public float maxSpawnMillisecondsPerTick = 6f;
    [Tooltip("Gebaeude weiter weg als spawnRadius + dieser Wert werden wieder entfernt.")]
    public float despawnMargin = 40f;

    public static VillageSystem Instance { get; private set; }

    VoxelWorld world;

    // Regionen, die schon geplant sind (Wert null = kein Dorf).
    readonly Dictionary<long, VillagePlan> plans = new Dictionary<long, VillagePlan>();
    readonly List<VillagePlan> known = new List<VillagePlan>();

    // Aufgebaute Teile je Dorf (gleicher Index wie VillagePlan.parts).
    readonly Dictionary<int, GameObject[]> spawnedParts = new Dictionary<int, GameObject[]>();
    readonly Dictionary<int, GameObject> roots = new Dictionary<int, GameObject>();

    readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
    Material textMaterial;

    // Wirtschaft: Zustand der Doerfer und die Spielzeit, nach der sich ihr Lager richtet.
    readonly Dictionary<int, VillageState> states = new Dictionary<int, VillageState>();
    double simSeconds;

    // Geladene Wirtschaftsdaten, falls das Laden vor dem Start dieses Skripts passiert.
    static StateBag pendingEconomy;

    float nextTick;

    // Alle bisher bekannten (geplanten) Doerfer.
    public IList<VillagePlan> KnownVillages { get { return known; } }

    void Awake()
    {
        Instance = this;
        EnsureStationType();

        if (extraBuildings)
            EnsureExtraTypes();

        SyncBlueprintFootprints();
    }

    // Uebernimmt die Grundflaeche der Haus-Baupläne in den Gebaeudetyp (der Dorfplan rechnet mit "footprint").
    void SyncBlueprintFootprints()
    {
        foreach (VillageBuildingType t in buildingTypes)
        {
            if (t == null || !t.footprintFromBlueprints || t.blueprints == null || t.blueprints.Length == 0)
                continue;

            if (t.prefabs != null && t.prefabs.Length > 0)
                continue;

            Vector2 max = Vector2.zero;

            foreach (HouseBlueprint bp in t.blueprints)
            {
                if (bp == null)
                    continue;

                Vector2 f = bp.FootprintMeters();
                max = new Vector2(Mathf.Max(max.x, f.x), Mathf.Max(max.y, f.y));
            }

            if (max.x > 0f && max.y > 0f)
                t.footprint = max;
        }
    }

    // Fertige Haeuser aus Bauplänen: einmal gebaut (unsichtbar abgelegt), danach nur noch kopiert (spart Rechenzeit und Speicher).
    readonly Dictionary<HouseBlueprint, GameObject> houseProtos = new Dictionary<HouseBlueprint, GameObject>();

    GameObject BuildFromBlueprint(VillageBuildingType type, VillagePart part)
    {
        if (type.blueprints == null || type.blueprints.Length == 0)
            return null;

        HouseBlueprint bp = type.blueprints[Mathf.Abs(part.variant) % type.blueprints.Length];

        if (bp == null)
            return null;

        GameObject proto;

        if (!houseProtos.TryGetValue(bp, out proto) || proto == null)
        {
            proto = HouseBuilder.Build(bp, transform, "HausVorlage_" + bp.name);
            proto.SetActive(false);
            houseProtos[bp] = proto;
        }

        GameObject instance = Instantiate(proto);
        instance.transform.SetParent(null, false);
        instance.name = type.name;
        instance.SetActive(true);
        TintHouse(instance, part.variant);
        return instance;
    }

    // Leichte Farbunterschiede pro Haus, damit nicht alle gleich aussehen (nur Teile mit einem einzigen, nicht durchsichtigen Material).
    static void TintHouse(GameObject house, int seed)
    {
        System.Random rnd = new System.Random(seed * 7919 + 13);
        float v = 0.9f + (float)rnd.NextDouble() * 0.18f;
        float warm = ((float)rnd.NextDouble() - 0.5f) * 0.08f;
        MaterialPropertyBlock mpb = new MaterialPropertyBlock();

        foreach (Renderer r in house.GetComponentsInChildren<Renderer>(true))
        {
            Material[] mats = r.sharedMaterials;

            if (mats.Length != 1 || mats[0] == null || !mats[0].HasProperty("_Color"))
                continue;

            Color c = mats[0].color;

            if (c.a < 0.99f)
                continue;

            r.GetPropertyBlock(mpb);
            mpb.SetColor("_Color", new Color(c.r * v * (1f + warm), c.g * v, c.b * v * (1f - warm), c.a));
            r.SetPropertyBlock(mpb);
        }
    }

    // Haengt fehlende Zusatz-Gebaeude an die Liste an (hinten, damit sich die Nummern der bisherigen Typen nicht aendern).
    void EnsureExtraTypes()
    {
        AddExtra("Bakery",     new Vector2(7f, 6f),   0.8f, 1, 7,  3.8f, new Color(0.86f, 0.72f, 0.55f), VillagePlacement.Street, 1f);
        AddExtra("Smithy",     new Vector2(8f, 7f),   0.7f, 1, 8,  3.6f, new Color(0.40f, 0.36f, 0.34f), VillagePlacement.Street, 1f);
        AddExtra("PostOffice", new Vector2(7f, 5.5f), 0.6f, 1, 9,  3.5f, new Color(0.88f, 0.78f, 0.35f), VillagePlacement.Street, 1f);
        AddExtra("Sawmill",    new Vector2(14f, 9f),  0.5f, 1, 9,  4.0f, new Color(0.55f, 0.42f, 0.28f), VillagePlacement.Street, 1f);
        AddExtra("Windmill",   new Vector2(7f, 7f),   0.4f, 1, 9,  9.0f, new Color(0.85f, 0.82f, 0.75f), VillagePlacement.Street, 1f);
        AddExtra("FireStation",new Vector2(9f, 8f),   0.5f, 1, 11, 4.5f, new Color(0.72f, 0.22f, 0.18f), VillagePlacement.Street, 1f);
        AddExtra("Chapel",     new Vector2(8f, 12f),  0.5f, 1, 12, 6.0f, new Color(0.86f, 0.84f, 0.78f), VillagePlacement.Street, 1f);

        // Das Gasthaus steht in der Dorfmitte (wie Rathaus und Brunnen), nur in groesseren Doerfern.
        AddExtra("Inn",        new Vector2(11f, 8f),  0f,   1, 11, 5.5f, new Color(0.70f, 0.52f, 0.38f), VillagePlacement.Center, 0.75f);
    }

    void AddExtra(string typeName, Vector2 footprint, float weight, int max, int minBuildings, float height, Color color,
                  VillagePlacement placement, float chance)
    {
        foreach (VillageBuildingType t in buildingTypes)
        {
            if (t != null && t.name == typeName)
                return;
        }

        VillageBuildingType n = new VillageBuildingType();
        n.name = typeName;
        n.footprint = footprint;
        n.weight = weight;
        n.maxPerVillage = max;
        n.minVillageBuildings = minBuildings;
        n.fallbackHeight = height;
        n.fallbackColor = color;
        n.placement = placement;

        if (placement == VillagePlacement.Center)
        {
            n.minPerVillage = 1;
            n.appearChance = chance;
        }

        buildingTypes.Add(n);
    }

    // Der Bahnhof muss nicht in der Inspector-Liste stehen (alte Szenen haben nur die Liste von damals):
    // Fehlt der Typ "Station", wird er mit Standardwerten hinten angehaengt. Wahrscheinlichkeit und
    // Mindestgroesse kommen immer aus den Feldern "Station Chance" und "Station Min Buildings".
    void EnsureStationType()
    {
        VillageBuildingType station = null;

        foreach (VillageBuildingType t in buildingTypes)
        {
            if (t != null && t.name == "Station")
            {
                station = t;
                break;
            }
        }

        if (station == null)
        {
            station = new VillageBuildingType
            {
                name = "Station",
                footprint = new Vector2(14f, 8f),
                weight = 0f,
                placement = VillagePlacement.StreetEnd,
                minPerVillage = 1,
                maxPerVillage = 1,
                fallbackHeight = 4.5f,
                fallbackColor = new Color(0.50f, 0.36f, 0.30f)
            };

            buildingTypes.Add(station);
        }

        // Ein Bahnhof gehoert an das Strassenende und kommt hoechstens einmal vor.
        station.placement = VillagePlacement.StreetEnd;
        station.minPerVillage = Mathf.Max(1, station.minPerVillage);
        station.maxPerVillage = 1;
        station.weight = 0f;
        station.appearChance = stationChance;
        station.minVillageBuildings = stationMinBuildings;
    }

    void Start()
    {
        world = VoxelWorld.Instance;

        if (world == null)
        {
            Debug.LogWarning("VillageSystem: keine VoxelWorld gefunden.");
            enabled = false;
            return;
        }

        // Bevor eine Spalte des Gelaendes entsteht, werden die Doerfer in ihrer Naehe geplant.
        world.ColumnGenerating += OnColumnGenerating;

        if (pendingEconomy != null)
        {
            ReadEconomy(pendingEconomy);
            pendingEconomy = null;
        }
    }

    void OnDestroy()
    {
        if (world != null)
            world.ColumnGenerating -= OnColumnGenerating;

        if (Instance == this)
            Instance = null;
    }

    // =====================================================================
    //  Planung (rein aus dem Seed)
    // =====================================================================

    static int Hash(int seed, int a, int b)
    {
        unchecked
        {
            int h = seed;
            h = h * 73856093 ^ a * 19349663 ^ b * 83492791;
            h ^= h >> 13;
            h *= 1274126177;
            h ^= h >> 16;
            return h;
        }
    }

    static long RegionKey(int rx, int rz)
    {
        return ((long)rx << 32) | (uint)rz;
    }

    // Wird kurz vor dem Erzeugen einer Gelaende-Spalte aufgerufen.
    void OnColumnGenerating(Vector3 min, Vector3 max)
    {
        // Der Rand muss auch Boeschung und Uebergang abdecken, die ueber den Dorfradius hinausreichen.
        float reachMargin = world != null ? Mathf.Max(backfillReach, world.backfillMaxReach) : backfillReach;
        EnsureRegionsIn(min, max, maxVillageRadius + reachMargin + flattenBlend + 5f);
    }

    // Plant alle Regionen, die einen Bereich (plus Rand) beruehren.
    void EnsureRegionsIn(Vector3 min, Vector3 max, float expand)
    {
        Vector3 o = GridOrigin();

        int rx0 = Mathf.FloorToInt((min.x - expand - o.x) / regionSizeMeters);
        int rx1 = Mathf.FloorToInt((max.x + expand - o.x) / regionSizeMeters);
        int rz0 = Mathf.FloorToInt((min.z - expand - o.z) / regionSizeMeters);
        int rz1 = Mathf.FloorToInt((max.z + expand - o.z) / regionSizeMeters);

        for (int rz = rz0; rz <= rz1; rz++)
            for (int rx = rx0; rx <= rx1; rx++)
                EnsureRegion(rx, rz);
    }

    void EnsureRegion(int rx, int rz)
    {
        PlanRegion(rx, rz);

        if (enablePaths)
            LinkRegion(rx, rz);
    }

    // Ursprung des Regionsrasters. Mit Startdorf liegt der Startpunkt genau in der Mitte der Region (0, 0).
    Vector3 GridOrigin()
    {
        Vector3 o = world.transform.position;

        if (!startInVillage && mode != VillageMode.Limited)
            return o;

        Vector3 sp = world.SpawnPoint();
        return new Vector3(sp.x - regionSizeMeters * 0.5f, o.y, sp.z - regionSizeMeters * 0.5f);
    }

    void RegionOf(Vector3 p, out int rx, out int rz)
    {
        Vector3 o = GridOrigin();
        rx = Mathf.FloorToInt((p.x - o.x) / regionSizeMeters);
        rz = Mathf.FloorToInt((p.z - o.z) / regionSizeMeters);
    }

    long RegionKeyOf(Vector3 p)
    {
        int rx, rz;
        RegionOf(p, out rx, out rz);
        return RegionKey(rx, rz);
    }

    public bool IsLimited { get { return mode == VillageMode.Limited; } }

    // Wie weit (Meter) der Streckenbauer nach Nachbardoerfern sucht: Im Modus Limited das ganze Gebiet.
    public float RailLinkRange(float normalRange)
    {
        if (mode != VillageMode.Limited)
            return normalRange;

        return Mathf.Max(normalRange, 2f * limitedRadius + 2f * outpostMinVillageDistance);
    }

    // Startpunkt des Spielers: auf der Hauptstrasse des Startdorfes. false = es gibt kein Startdorf.
    public bool TryGetStartPoint(out Vector3 pos)
    {
        pos = Vector3.zero;

        if (world == null || !(startInVillage || mode == VillageMode.Limited))
            return false;

        int rx, rz;
        RegionOf(world.SpawnPoint(), out rx, out rz);

        VillagePlan p = PlanRegion(rx, rz);

        if (p == null || !p.isStart)
            return false;

        pos = p.playerStart;
        return true;
    }

    // Regionen mit ihrem "normalen" Dorf (null = keines). Wird gemerkt.
    readonly Dictionary<long, VillagePlan> regularPlans = new Dictionary<long, VillagePlan>();

    VillagePlan RegularPlan(int rx, int rz)
    {
        long key = RegionKey(rx, rz);
        VillagePlan p;

        if (regularPlans.TryGetValue(key, out p))
            return p;

        p = BuildPlan(rx, rz);
        regularPlans[key] = p;
        return p;
    }

    // Plant das Dorf (oder die Siedlung) dieser Region (einmal) und meldet sein Gelaende an.
    VillagePlan PlanRegion(int rx, int rz)
    {
        long key = RegionKey(rx, rz);
        VillagePlan existing;

        if (plans.TryGetValue(key, out existing))
            return existing;

        VillagePlan plan = RegularPlan(rx, rz);

        // Keine Dorf in dieser Region: vielleicht eine Siedlung bei einer weit entfernten Mine.
        if (plan == null && enableOutposts)
            plan = mode == VillageMode.Limited ? LimitedOutpost(rx, rz) : FindOutpost(rx, rz);

        plans[key] = plan;

        if (plan == null)
            return null;

        known.Add(plan);
        RegisterTerrain(plan);
        return plan;
    }

    // =====================================================================
    //  Pfade
    // =====================================================================

    // Regionen, deren Pfade zu den vier Nachbarn schon angemeldet sind.
    readonly HashSet<long> linkedRegions = new HashSet<long>();

    // Verbundene Paare (damit ein Pfad nur einmal entsteht, egal von welcher Seite er gefunden wird).
    readonly HashSet<string> linkedPairs = new HashSet<string>();

    // Verbindet das Dorf dieser Region mit den Doerfern der vier Nachbarregionen.
    // Ein Pfad kann nur durch Spalten fuehren, die zu einer der beiden Regionen gehoeren. Weil vor jeder neuen Spalte
    // ihre Region hierher kommt, ist der Pfad angemeldet, bevor die Spalte entsteht.
    void LinkRegion(int rx, int rz)
    {
        long key = RegionKey(rx, rz);

        if (!linkedRegions.Add(key))
            return;

        VillagePlan self = PlanRegion(rx, rz);

        if (self == null)
            return;

        LinkPair(self, rx, rz, rx + 1, rz, 0);
        LinkPair(self, rx, rz, rx - 1, rz, 0);
        LinkPair(self, rx, rz, rx, rz + 1, 1);
        LinkPair(self, rx, rz, rx, rz - 1, 1);
    }

    void LinkPair(VillagePlan self, int rx, int rz, int nx, int nz, int axis)
    {
        // Eindeutiger Name des Paars: die "kleinere" Region plus die Achse.
        int lx = Mathf.Min(rx, nx);
        int lz = Mathf.Min(rz, nz);
        string pair = lx + "|" + lz + "|" + axis;

        if (linkedPairs.Contains(pair))
            return;

        VillagePlan other = PlanRegion(nx, nz);

        if (other == null)
            return;

        linkedPairs.Add(pair);

        // Zufall aus Seed und Paar: gleich auf jedem Rechner.
        System.Random rnd = new System.Random(Hash(world.seed + 991, lx * 2 + axis, lz));

        if (rnd.NextDouble() > pathLinkChance)
            return;

        Vector3 d = other.center - self.center;
        d.y = 0f;

        if (d.magnitude > pathMaxLinkDistance)
            return;

        // Immer von dem Dorf mit der kleineren Region zum anderen (stabile Richtung).
        VillagePlan a = (rx < nx || (rx == nx && rz < nz)) ? self : other;
        VillagePlan b = a == self ? other : self;

        Vector3 from = PathStart(a, b.center);
        Vector3 to = PathStart(b, a.center);

        AddPathLine(from, to, pathWidth, Hash(world.seed, a.id, b.id));
    }

    // Anfang eines Pfads am Dorf "plan" in Richtung "target": am Dorfrand, oder am naechsten Strassenstueck.
    Vector3 PathStart(VillagePlan plan, Vector3 target)
    {
        Vector3 dir = target - plan.center;
        dir.y = 0f;

        if (dir.sqrMagnitude < 1f)
            return plan.center;

        dir.Normalize();
        Vector3 edge = plan.center + dir * plan.radius * 0.9f;

        // Nahes Strassenstueck als Anschluss nehmen.
        VillagePart best = null;
        float bestDist = pathSnapToStreet;

        foreach (VillagePart part in plan.parts)
        {
            if (part.type != PartStreet)
                continue;

            Vector3 q = part.pos - edge;
            q.y = 0f;

            if (q.magnitude < bestDist)
            {
                bestDist = q.magnitude;
                best = part;
            }
        }

        return best != null ? best.pos : edge;
    }

    // Legt einen schlaengelnden Pfad von "from" nach "to" an (Abschnitt fuer Abschnitt).
    void AddPathLine(Vector3 from, Vector3 to, float width, int seed)
    {
        if (world == null)
            return;

        Vector3 d = to - from;
        d.y = 0f;
        float len = d.magnitude;

        if (len < 2f)
            return;

        Vector3 dir = d / len;
        Vector3 side = new Vector3(-dir.z, 0f, dir.x);

        float segment = Mathf.Max(1.5f, pathSegmentLength);
        int count = Mathf.Max(1, Mathf.CeilToInt(len / segment));
        float amplitude = Mathf.Min(pathMeander, len * 0.15f);
        float noiseOffset = (seed & 0xFFFF) * 0.37f;

        Vector3 prev = from;

        for (int i = 1; i <= count; i++)
        {
            float t = i / (float)count;

            // Seitlicher Versatz: weiches Rauschen, an beiden Enden null.
            float wobble = (Mathf.PerlinNoise(noiseOffset + t * len * 0.012f, noiseOffset * 0.5f) - 0.5f) * 2f *
                           amplitude * Mathf.Sin(Mathf.PI * t);

            Vector3 p = Vector3.Lerp(from, to, t) + side * wobble;

            world.AddGeneratorPath(prev, p, width, pathGroove, pathSoftEdge);
            prev = p;
        }
    }

    // Pfad vom Dorf zur Verladestation einer Mine (nur wenn sie ausserhalb des Dorfes liegt).
    void AddMinePath(VillagePlan plan, Vector3 stationPos, float stationDepth, int seed)
    {
        if (!enablePaths)
            return;

        Vector3 toStation = stationPos - plan.center;
        toStation.y = 0f;

        if (toStation.magnitude < plan.radius + 6f)
            return;

        // Das Pfadende liegt kurz vor der Station (nicht mitten in der eingeebneten Flaeche).
        Vector3 dir = toStation.normalized;
        Vector3 end = stationPos - dir * (stationDepth * 0.5f + 1f);

        AddPathLine(PathStart(plan, stationPos), end, minePathWidth, seed);
    }

    // Alle Doerfer im Umkreis (auch noch nicht besuchte). Fuer Auftraege, Karte, Eisenbahn ...
    public List<VillagePlan> FindVillagesAround(Vector3 pos, float radius)
    {
        List<VillagePlan> result = new List<VillagePlan>();

        if (world == null)
            return result;

        EnsureRegionsIn(pos - new Vector3(radius, 0f, radius), pos + new Vector3(radius, 0f, radius), 0f);

        foreach (VillagePlan p in known)
        {
            Vector3 d = p.center - pos;
            d.y = 0f;

            if (d.magnitude <= radius)
                result.Add(p);
        }

        result.Sort((a, b) =>
            (a.center - pos).sqrMagnitude.CompareTo((b.center - pos).sqrMagnitude));

        return result;
    }

    // Misst das Gelaende um einen Punkt (9 x 9 Raster): Hoehenunterschied und mittlere Hoehe (Median, auf 5 cm gerundet).
    void MeasureTerrain(float x, float z, float radius, out float range, out float level)
    {
        float step = radius * 0.12f;
        List<float> heights = new List<float>();
        float min = float.MaxValue, max = float.MinValue;

        for (int i = -4; i <= 4; i++)
        {
            for (int j = -4; j <= 4; j++)
            {
                float h = world.GetNaturalHeight(x + i * step, z + j * step);
                heights.Add(h);

                if (h < min) min = h;
                if (h > max) max = h;
            }
        }

        heights.Sort();
        range = max - min;
        level = Mathf.Round(heights[heights.Count / 2] / 0.05f) * 0.05f;
    }

    // Liegt der Dorfplatz im Tal / auf einer Ebene? Prueft 3 Ringe mit je 12 Punkten um die Mitte:
    // Liegen zu viele davon deutlich tiefer als das Dorfniveau, steht der Platz auf einer Erhebung (Plateau, Kuppe).
    bool IsLowland(float x, float z, float level)
    {
        if (!onlyInLowlands)
            return true;

        int lower = 0, total = 0;
        float sum = 0f;

        for (int ring = 1; ring <= 3; ring++)
        {
            float r = lowlandRadius * ring / 3f;

            for (int k = 0; k < 12; k++)
            {
                float a = k * Mathf.PI * 2f / 12f + ring * 0.26f;   // Ringe leicht gegeneinander verdreht
                float h = world.GetNaturalHeight(x + Mathf.Cos(a) * r, z + Mathf.Sin(a) * r);
                total++;
                sum += h;

                if (h < level - lowerMargin)
                    lower++;
            }
        }

        // Nicht auf einem Huegel: das Dorfniveau darf nicht deutlich ueber dem Durchschnitt der Umgebung liegen.
        if (level > sum / Mathf.Max(1, total) + maxAboveSurroundings)
            return false;

        return lower <= maxLowerFraction * total;
    }

    // Liegt der Platz mitten in einem Tal? Prueft die Mitte und vier Punkte rundherum (halber Dorfradius).
    bool InValley(float x, float z)
    {
        if (!onlyInValleys)
            return true;

        if (world.ValleyAmount(x, z) < minValleyAmount)
            return false;

        float r = maxVillageRadius * 0.5f;
        float sum = world.ValleyAmount(x + r, z) + world.ValleyAmount(x - r, z) +
                    world.ValleyAmount(x, z + r) + world.ValleyAmount(x, z - r);

        return sum * 0.25f >= minValleyAmount * 0.8f;
    }

    // Das "normale" Dorf dieser Region (null = keines).
    VillagePlan BuildPlan(int rx, int rz)
    {
        int regionHash = Hash(world.seed, rx, rz);
        System.Random rnd = new System.Random(regionHash);

        Vector3 c;
        bool start;

        if (!TryPickCenter(rx, rz, rnd, out c, out start))
            return null;

        return MakePlan(c, regionHash, rnd, false, start, null);
    }

    // Wo liegt das Dorf dieser Region (falls es eins gibt)? "rnd" muss frisch mit dem Regions-Hash angelegt sein; danach
    // laeuft MakePlan mit demselben Zufallsstrom weiter.
    bool TryPickCenter(int rx, int rz, System.Random rnd, out Vector3 center, out bool start)
    {
        center = Vector3.zero;
        start = false;
        Vector3 spawn = world.SpawnPoint();

        // Modus Limited: Die Dorfmitten stehen vorher fest.
        if (mode == VillageMode.Limited)
        {
            EnsureLimitedSites();

            LimitedSite site;

            if (!limitedSites.TryGetValue(RegionKey(rx, rz), out site) || site.outpost)
                return false;

            center = site.center;
            start = site.start;
            return true;
        }

        // Startdorf: genau auf dem Startpunkt.
        if (startInVillage && rx == 0 && rz == 0)
        {
            center = new Vector3(spawn.x, 0f, spawn.z);
            start = true;
            return true;
        }

        if (rnd.NextDouble() > villageChance)
            return false;

        Vector3 origin = GridOrigin();

        // Der Mittelpunkt liegt so weit vom Regionsrand weg, dass sich zwei Doerfer nie beruehren.
        float margin = Mathf.Min(maxVillageRadius, regionSizeMeters * 0.45f);
        float span = regionSizeMeters - 2f * margin;

        // Mehrere Kandidaten ausprobieren und den ebensten nehmen.
        Vector3 bestCenter = Vector3.zero;
        float bestRange = float.MaxValue;

        for (int attempt = 0; attempt < 40; attempt++)
        {
            float x = origin.x + rx * regionSizeMeters + margin + (float)rnd.NextDouble() * span;
            float z = origin.z + rz * regionSizeMeters + margin + (float)rnd.NextDouble() * span;

            Vector3 c = new Vector3(x, 0f, z);

            if (!world.IsInsideWorld(c, maxVillageRadius + 10f))
                continue;

            Vector3 toSpawn = c - spawn;
            toSpawn.y = 0f;

            if (toSpawn.magnitude < minDistanceFromSpawn + maxVillageRadius * 0.5f)
                continue;

            // Zuerst die billige Talpruefung, dann erst die aufwendigere Messung.
            if (!InValley(x, z))
                continue;

            float range, level;
            MeasureTerrain(x, z, maxVillageRadius, out range, out level);

            if (!IsLowland(x, z, level))
                continue;

            if (range < bestRange)
            {
                bestRange = range;
                bestCenter = c;
            }
        }

        if (bestRange > maxHeightRange)
            return false;

        center = bestCenter;
        return true;
    }

    // Plant alle Regionen, die ein Rechteck beruehren (fuer die Hoehenkarte, damit dort auch noch nicht besuchte Doerfer erscheinen).
    public void EnsureArea(Vector3 min, Vector3 max)
    {
        if (world != null)
            EnsureRegionsIn(min, max, 0f);
    }

    // Dorfmitten der Nachbarregionen (nur die Mitte, ohne das Dorf zu planen). Gemerkt, weil die Suche etwas kostet.
    readonly Dictionary<long, Vector3> centerCache = new Dictionary<long, Vector3>();
    readonly HashSet<long> noCenterCache = new HashSet<long>();

    bool NeighborCenter(int rx, int rz, out Vector3 center)
    {
        long key = RegionKey(rx, rz);

        if (centerCache.TryGetValue(key, out center))
            return true;

        if (noCenterCache.Contains(key))
            return false;

        bool start;
        System.Random rnd = new System.Random(Hash(world.seed, rx, rz));

        if (TryPickCenter(rx, rz, rnd, out center, out start))
        {
            centerCache[key] = center;
            return true;
        }

        noCenterCache.Add(key);
        return false;
    }

    // Richtung (waagerecht, Einheitsvektor) zum naechsten Nachbardorf innerhalb von "maxDist" Metern.
    bool NearestNeighborDir(Vector3 center, float maxDist, out Vector2 dir)
    {
        dir = Vector2.zero;
        int rx, rz;
        RegionOf(center, out rx, out rz);
        float best = maxDist;
        bool found = false;

        for (int dz = -2; dz <= 2; dz++)
        {
            for (int dx = -2; dx <= 2; dx++)
            {
                if (dx == 0 && dz == 0)
                    continue;

                Vector3 c;

                if (!NeighborCenter(rx + dx, rz + dz, out c))
                    continue;

                Vector2 d = new Vector2(c.x - center.x, c.z - center.z);
                float len = d.magnitude;

                if (len < 1f || len >= best)
                    continue;

                best = len;
                dir = d / len;
                found = true;
            }
        }

        return found;
    }


    VillagePlan NewPlan(Vector3 center, float level, int regionHash, float yaw, string villageName, bool outpost, bool start)
    {
        VillagePlan plan = new VillagePlan();
        plan.id = regionHash;
        plan.center = new Vector3(center.x, level, center.z);
        plan.level = level;
        plan.yaw = yaw;
        plan.name = villageName;
        plan.isOutpost = outpost;
        plan.isStart = start;
        plan.forceStation = outpost || start;
        return plan;
    }

    // Wie weit weicht das natuerliche Gelaende unter den Teilen des Dorfes (Gebaeude, Strassen, Bahnsteig, Gleisbett) vom
    // Dorfniveau ab? Je kleiner, desto weniger muss abgetragen oder aufgeschuettet werden. Das Gleisbett zaehlt staerker.
    float LayoutTerrainCost(VillagePlan plan)
    {
        float worst = 0f;

        foreach (VillagePart part in plan.parts)
        {
            if (part.type == PartSign || part.type == PartBoard)
                continue;

            float r = part.yaw * Mathf.Deg2Rad;
            float c = Mathf.Cos(r), sn = Mathf.Sin(r);
            // Laengsachse (size.x): (cos, -sin); Querachse (size.y): (sin, cos)  (wie in InsideParts der Wegsuche)
            Vector2 ax = new Vector2(c, -sn) * (part.size.x * 0.5f);
            Vector2 az = new Vector2(sn, c) * (part.size.y * 0.5f);

            float partWorst = 0f;

            for (int i = 0; i < 5; i++)
            {
                float u = i == 0 ? 0f : ((i & 1) == 1 ? 1f : -1f);
                float v = i == 0 ? 0f : (i <= 2 ? 1f : -1f);
                float x = part.pos.x + ax.x * u + az.x * v;
                float z = part.pos.z + ax.y * u + az.y * v;
                partWorst = Mathf.Max(partWorst, Mathf.Abs(world.GetNaturalHeight(x, z) - plan.level));
            }

            // Lange Teile (Gleisbett, Bahnsteig, Strassen) zusaetzlich in der Mitte der Laengsseiten pruefen.
            for (int i = -1; i <= 1; i += 2)
            {
                float x = part.pos.x + ax.x * 0.5f * i;
                float z = part.pos.z + ax.y * 0.5f * i;
                partWorst = Mathf.Max(partWorst, Mathf.Abs(world.GetNaturalHeight(x, z) - plan.level));
            }

            if (part.type == PartRailBed || part.type == PartPlatform)
                partWorst *= 1.4f;

            worst = Mathf.Max(worst, partWorst);
        }

        // Freiraum vor den Enden des Stationsgleises: Dort muss die Strecke weiterfuehren koennen. Steigt das Gelaende
        // dahinter steil an (Berg) oder faellt steil ab, zaehlt der Ueberschuss ueber ein Gefaelle von 10 % (+1 m).
        if (plan.stopA != Vector3.zero || plan.stopB != Vector3.zero)
        {
            Vector3 along = plan.stopB - plan.stopA;
            along.y = 0f;

            if (along.sqrMagnitude > 1f)
            {
                along.Normalize();
                float endA = EndBlocked(plan.stopA, -along, plan.level);
                float endB = EndBlocked(plan.stopB, along, plan.level);

                // Beide Enden sollen frei sein, das schlechtere zaehlt etwas mehr.
                float endCost = Mathf.Max(endA, endB) * 0.6f + Mathf.Min(endA, endB) * 0.4f;
                worst = Mathf.Max(worst, endCost);
            }
        }

        return worst;
    }

    // Wie stark steigt oder faellt das Gelaende hinter einem Gleisende ueber ein 10-%-Gefaelle hinaus? (Meter, 0 = frei)
    float EndBlocked(Vector3 end, Vector3 outDir, float level)
    {
        float worst = 0f;

        for (int i = 0; i < 5; i++)
        {
            float d = 15f + i * 22f;
            float h = world.GetNaturalHeight(end.x + outDir.x * d, end.z + outDir.z * d);
            worst = Mathf.Max(worst, Mathf.Abs(h - level) - (0.1f * d + 1f));
        }

        return worst;
    }

    // Baut den Plan eines Dorfes oder einer Siedlung an dieser Stelle.
    VillagePlan MakePlan(Vector3 center, int regionHash, System.Random rnd, bool outpost, bool start, string forcedGood)
    {
        float range, level;
        MeasureTerrain(center.x, center.z, outpost ? outpostRadius : maxVillageRadius, out range, out level);

        int baseYaw = rnd.Next(0, 24);
        string villageName = MakeName(rnd) + (outpost ? "-Siedlung" : "");

        // Das Stationsgleis soll in Richtung des naechsten Nachbardorfs zeigen, sonst kann die Strecke dorthin nicht
        // sauber abbiegen (v. a. bei nahen Doerfern). Zulaessig sind alle Ausrichtungen, bei denen die Gleisachse
        // hoechstens "stationAlignAngle" Grad von der Richtung zum Nachbarn abweicht (egal an welchem Ende).
        List<int> yawOrder = new List<int>();
        Vector2 toNeighbor = Vector2.zero;
        bool align = !outpost && stationAlignAngle > 0f && stationAlignAngle < 90f &&
                     NearestNeighborDir(center, neighborAlignDistance, out toNeighbor);

        float cosLimit = Mathf.Cos(stationAlignAngle * Mathf.Deg2Rad);

        for (int i = 0; i < 24; i++)
        {
            int idx = (baseYaw + i) % 24;
            float yr = idx * 15f * Mathf.Deg2Rad;
            Vector2 axis = new Vector2(Mathf.Sin(yr), Mathf.Cos(yr));   // Richtung des Stationsgleises (Dorf-Querrichtung)

            if (!align || Mathf.Abs(Vector2.Dot(axis, toNeighbor)) >= cosLimit)
                yawOrder.Add(idx);
        }

        if (yawOrder.Count == 0)
            yawOrder.Add(baseYaw);

        // Kandidaten nach Naehe zur zufaelligen Grund-Ausrichtung sortiert (stabil), die erste ist der Grundwert bzw. der naechste zulaessige.
        yawOrder.Sort((p1, p2) =>
        {
            int d1 = Mathf.Min((p1 - baseYaw + 24) % 24, (baseYaw - p1 + 24) % 24);
            int d2 = Mathf.Min((p2 - baseYaw + 24) % 24, (baseYaw - p2 + 24) % 24);
            return d1 != d2 ? d1.CompareTo(d2) : p1.CompareTo(p2);
        });

        VillagePlan plan = NewPlan(center, level, regionHash, yawOrder[0] * 15f, villageName, outpost, start);
        LayoutVillage(plan, rnd);

        // Passt das Layout zum Gelaende? Sonst andere (zulaessige) Ausrichtungen ausprobieren (wenig Erdarbeiten = natuerlicher).
        if (maxPartDeviation > 0f && layoutYawTries > 0 && yawOrder.Count > 1)
        {
            float bestCost = LayoutTerrainCost(plan);
            int tries = 0;

            for (int k = 1; k < yawOrder.Count && tries < layoutYawTries && bestCost > maxPartDeviation; k++, tries++)
            {
                VillagePlan cand = NewPlan(center, level, regionHash, yawOrder[k] * 15f, villageName, outpost, start);
                LayoutVillage(cand, new System.Random(regionHash ^ ((k + 1) * 7919)));
                float c = LayoutTerrainCost(cand);

                if (c < bestCost)
                {
                    bestCost = c;
                    plan = cand;
                }
            }
        }

        PickGoods(plan, rnd);

        // Eine Siedlung bei einer Mine stellt deren Ware her.
        if (!string.IsNullOrEmpty(forcedGood) && plan.produces != null && plan.needs != null)
        {
            List<string> prod = new List<string>(plan.produces);

            if (!prod.Contains(forcedGood))
            {
                if (prod.Count > 0) prod[0] = forcedGood;
                else prod.Add(forcedGood);
            }

            List<string> need = new List<string>(plan.needs);
            need.Remove(forcedGood);

            if (need.Count == 0)
            {
                foreach (string g in goods)
                {
                    if (!prod.Contains(g))
                    {
                        need.Add(g);
                        break;
                    }
                }
            }

            plan.produces = prod.ToArray();
            plan.needs = need.ToArray();
        }

        // Startpunkt des Spielers: auf der Hauptstrasse, ein Stueck neben dem Brunnen in der Mitte.
        plan.playerStart = ToWorld(plan, new Vector2(Mathf.Clamp(plan.streetLength * 0.25f, 6f, 14f), 0f));

        return plan;
    }

    // =====================================================================
    //  Modus Limited und Siedlungen
    // =====================================================================

    class LimitedSite
    {
        public Vector3 center;
        public bool start;
        public bool outpost;
        public string good;   // nur Siedlungen: Ware der Mine
    }

    readonly Dictionary<long, LimitedSite> limitedSites = new Dictionary<long, LimitedSite>();
    bool limitedBuilt;

    static float Flat2(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    static string GoodOfBlock(BlockType b)
    {
        return b == BlockType.Coal ? "Coal" : "IronOre";
    }

    // Legt (einmal, aus dem Seed) fest, wo die wenigen Doerfer und Siedlungen liegen.
    // Jedes neue Dorf entsteht in "limitedMinSpacing" bis "limitedMaxSpacing" Abstand von einem schon vorhandenen:
    // So bildet sich eine lose Gruppe um das Startdorf, nicht unbedingt zentral.
    void EnsureLimitedSites()
    {
        if (limitedBuilt)
            return;

        limitedBuilt = true;

        System.Random rnd = new System.Random(Hash(world.seed, 7919, 104729));
        Vector3 spawn = world.SpawnPoint();
        spawn.y = 0f;

        List<Vector3> centers = new List<Vector3>();
        HashSet<long> used = new HashSet<long>();

        LimitedSite first = new LimitedSite();
        first.center = spawn;
        first.start = true;
        limitedSites[RegionKeyOf(spawn)] = first;
        used.Add(RegionKeyOf(spawn));
        centers.Add(spawn);

        float minS = Mathf.Max(60f, limitedMinSpacing);
        float maxS = Mathf.Max(minS + 10f, limitedMaxSpacing);

        for (int n = 1; n < limitedVillageCount; n++)
        {
            for (int attempt = 0; attempt < 60; attempt++)
            {
                Vector3 anchor = centers[rnd.Next(centers.Count)];
                float ang = (float)rnd.NextDouble() * Mathf.PI * 2f;
                float dist = Mathf.Lerp(minS, maxS, (float)rnd.NextDouble());
                Vector3 c = new Vector3(anchor.x + Mathf.Sin(ang) * dist, 0f, anchor.z + Mathf.Cos(ang) * dist);

                if (Flat2(c, spawn) > limitedRadius || !world.IsInsideWorld(c, maxVillageRadius + 10f))
                    continue;

                bool ok = true;

                foreach (Vector3 e in centers)
                {
                    if (Flat2(c, e) < minS)
                    {
                        ok = false;
                        break;
                    }
                }

                long rk = RegionKeyOf(c);

                if (!ok || used.Contains(rk))
                    continue;

                // Moeglichst ebene Stellen; in den letzten Versuchen nimmt man auch huegeligere.
                float range, level;
                MeasureTerrain(c.x, c.z, maxVillageRadius, out range, out level);

                if (range > maxHeightRange * 1.5f && attempt < 45)
                    continue;

                // Nur Taeler/Ebenen; erst in den allerletzten Versuchen wird das aufgegeben, damit immer genug Doerfer entstehen.
                if (attempt < 55 && (!IsLowland(c.x, c.z, level) || !InValley(c.x, c.z)))
                    continue;

                LimitedSite site = new LimitedSite();
                site.center = c;
                limitedSites[rk] = site;
                used.Add(rk);
                centers.Add(c);
                break;
            }
        }

        // Siedlungen bei Vorkommen, die weit von allen Doerfern liegen.
        if (!enableOutposts || limitedOutposts <= 0)
            return;

        List<Deposit> cands = new List<Deposit>();
        float searchR = limitedRadius + outpostMinVillageDistance + 200f;
        cands.AddRange(world.FindDeposits(spawn, searchR, BlockType.Coal));
        cands.AddRange(world.FindDeposits(spawn, searchR, BlockType.Iron));

        for (int i = cands.Count - 1; i > 0; i--)
        {
            int j = rnd.Next(i + 1);
            Deposit tmp = cands[i];
            cands[i] = cands[j];
            cands[j] = tmp;
        }

        int made = 0;

        foreach (Deposit d in cands)
        {
            if (made >= limitedOutposts)
                break;

            if (d.reachableM3 < mineMinReachableM3)
                continue;

            Vector3 nearest = centers[0];
            float nd = float.MaxValue;

            foreach (Vector3 c in centers)
            {
                float dd = Flat2(d.center, c);

                if (dd < nd)
                {
                    nd = dd;
                    nearest = c;
                }
            }

            if (nd < outpostMinVillageDistance)
                continue;

            Vector3 c2 = OutpostCenter(d, nearest);

            if (!world.IsInsideWorld(c2, outpostRadius + 10f))
                continue;

            bool ok = true;

            foreach (Vector3 c in centers)
            {
                if (Flat2(c2, c) < maxVillageRadius + outpostRadius + 15f)
                    ok = false;
            }

            long rk = RegionKeyOf(c2);

            if (!ok || used.Contains(rk))
                continue;

            LimitedSite site = new LimitedSite();
            site.center = c2;
            site.outpost = true;
            site.good = GoodOfBlock(d.block);
            limitedSites[rk] = site;
            used.Add(rk);
            centers.Add(c2);
            made++;
        }
    }

    // Mitte einer Siedlung: hinter der Verladestation der Mine (zum naechsten Dorf hin), ausserhalb der Grube.
    Vector3 OutpostCenter(Deposit d, Vector3 towardVillage)
    {
        Vector3 toV = towardVillage - d.center;
        toV.y = 0f;
        toV = toV.sqrMagnitude > 0.01f ? toV.normalized : Vector3.forward;

        float reach = Mathf.Max(d.radiusMajor, d.radiusMinor) * 1.3f + 14f;
        Vector3 c = d.center + toV * (reach + outpostRadius + 20f);
        c.y = 0f;
        return c;
    }

    // Modus Limited: Die Siedlung dieser Region (falls dort eine festgelegt wurde).
    VillagePlan LimitedOutpost(int rx, int rz)
    {
        EnsureLimitedSites();

        LimitedSite site;

        if (!limitedSites.TryGetValue(RegionKey(rx, rz), out site) || !site.outpost)
            return null;

        int h = Hash(world.seed, rx, rz);
        return MakePlan(site.center, h, new System.Random(h ^ 0x2545F491), true, false, site.good);
    }

    // Modus Infinite: Liegt in dieser (dorflosen) Region die Mitte einer Siedlung zu einem weit entfernten Vorkommen?
    // Die Mitte muss in dieser Region liegen (so wird sie rechtzeitig mit dem Gelaende angemeldet) und haelt Abstand zum Rand,
    // damit sich Siedlungen benachbarter Regionen nicht beruehren.
    VillagePlan FindOutpost(int rx, int rz)
    {
        int h = Hash(world.seed, rx, rz);
        System.Random rnd = new System.Random(h ^ 0x2545F491);

        if (rnd.NextDouble() > outpostChance)
            return null;

        float rs = regionSizeMeters;
        Vector3 o = GridOrigin();
        float x0 = o.x + rx * rs, z0 = o.z + rz * rs;
        Vector3 rc = new Vector3(x0 + rs * 0.5f, 0f, z0 + rs * 0.5f);

        List<Deposit> cands = new List<Deposit>();
        float searchR = rs * 0.75f + 160f;
        cands.AddRange(world.FindDeposits(rc, searchR, BlockType.Coal));
        cands.AddRange(world.FindDeposits(rc, searchR, BlockType.Iron));

        if (cands.Count == 0)
            return null;

        // Doerfer in der Naehe (nur "normale" Dorfplaene, damit es keine Endlosschleife gibt).
        int ring = Mathf.Max(1, Mathf.CeilToInt((outpostMinVillageDistance + maxVillageRadius) / rs));
        List<Vector3> villageCenters = new List<Vector3>();

        for (int dz = -ring; dz <= ring; dz++)
        {
            for (int dx = -ring; dx <= ring; dx++)
            {
                VillagePlan p = RegularPlan(rx + dx, rz + dz);

                if (p != null)
                    villageCenters.Add(p.center);
            }
        }

        float inner = outpostRadius + 6f;

        foreach (Deposit d in cands)
        {
            if (d.reachableM3 < mineMinReachableM3)
                continue;

            Vector3 nearest = world.SpawnPoint();
            float nd = float.MaxValue;

            foreach (Vector3 c in villageCenters)
            {
                float dd = Flat2(d.center, c);

                if (dd < nd)
                {
                    nd = dd;
                    nearest = c;
                }
            }

            if (nd < outpostMinVillageDistance)
                continue;

            Vector3 c2 = OutpostCenter(d, nearest);

            // Nur die Region, in der die Mitte liegt, ist zustaendig.
            if (c2.x < x0 || c2.x >= x0 + rs || c2.z < z0 || c2.z >= z0 + rs)
                continue;

            c2.x = Mathf.Clamp(c2.x, x0 + inner, x0 + rs - inner);
            c2.z = Mathf.Clamp(c2.z, z0 + inner, z0 + rs - inner);

            if (Flat2(c2, d.center) > mineSearchRadius * 0.8f || !world.IsInsideWorld(c2, outpostRadius + 10f))
                continue;

            return MakePlan(c2, h, rnd, true, false, GoodOfBlock(d.block));
        }

        return null;
    }

    // =====================================================================
    //  Layout: Strassennetz und Gebaeude
    // =====================================================================

    // Ein gedrehtes Rechteck in der Dorf-Ebene. Koordinaten: x = entlang der Hauptstrasse,
    // y = quer dazu (jeweils relativ zur Dorfmitte, noch nicht gedreht).
    class Box2
    {
        public Vector2 c;       // Mitte
        public Vector2 half;    // halbe Groesse
        public Vector2 ax;      // Richtung der Breite (Einheitsvektor); quer dazu: (-ax.y, ax.x)
    }

    class StreetInfo
    {
        public Vector2 start;   // Anfang (Mitte der Strassenbreite)
        public Vector2 dir;     // Richtung (Einheitsvektor)
        public float length;
        public float width;
        public Box2 box;
    }

    // Hilfsdaten waehrend der Planung eines Dorfes.
    class Layout
    {
        public VillagePlan plan;
        public System.Random rnd;
        public List<StreetInfo> streets = new List<StreetInfo>();
        public List<Box2> buildingBoxes = new List<Box2>();
        public List<VillagePart> buildings = new List<VillagePart>();
        public List<VillagePart> extras = new List<VillagePart>();   // Bahnsteig, Gleisbett
        public int[] counts;
    }

    // Ein Platz entlang einer Strassenseite.
    class SideCursor
    {
        public int street;
        public int side;        // +1 oder -1
        public float t;         // bis hierhin ist die Seite belegt (Meter ab Strassenanfang)
        public bool full;
    }

    static Vector2 Perp(Vector2 v)
    {
        return new Vector2(-v.y, v.x);
    }

    // Ueberlappen sich zwei gedrehte Rechtecke (mit etwas Abstand)? (Trennachsen-Test)
    static bool Overlap(Box2 a, Box2 b, float margin)
    {
        Vector2 pa = Perp(a.ax);
        Vector2 pb = Perp(b.ax);
        Vector2 d = b.c - a.c;

        for (int i = 0; i < 4; i++)
        {
            Vector2 u = i == 0 ? a.ax : (i == 1 ? pa : (i == 2 ? b.ax : pb));

            float ra = a.half.x * Mathf.Abs(Vector2.Dot(a.ax, u)) + a.half.y * Mathf.Abs(Vector2.Dot(pa, u));
            float rb = b.half.x * Mathf.Abs(Vector2.Dot(b.ax, u)) + b.half.y * Mathf.Abs(Vector2.Dot(pb, u));

            if (Mathf.Abs(Vector2.Dot(d, u)) > ra + rb + margin)
                return false;
        }

        return true;
    }

    // Eine Dorf-Koordinate in die Welt umrechnen.
    Vector3 ToWorld(VillagePlan plan, Vector2 p)
    {
        Quaternion rot = Quaternion.Euler(0f, plan.yaw, 0f);

        Vector3 pos = plan.center + (rot * Vector3.right) * p.x + (rot * Vector3.forward) * p.y;
        pos.y = plan.level;

        return pos;
    }

    // Ein Strassenstueck anlegen.
    StreetInfo MakeStreet(Vector2 start, Vector2 dir, float length, float width)
    {
        StreetInfo s = new StreetInfo();
        s.start = start;
        s.dir = dir;
        s.length = length;
        s.width = width;

        s.box = new Box2();
        s.box.c = start + dir * (length * 0.5f);
        s.box.half = new Vector2(length * 0.5f, width * 0.5f);
        s.box.ax = dir;

        return s;
    }

    // Haengt eine Seitenstrasse an eine Strasse an (rechtwinklig). null = passt nicht.
    StreetInfo AddBranch(Layout lay, int parentIndex, float tParent, int side, float length, float width)
    {
        StreetInfo parent = lay.streets[parentIndex];

        Vector2 normal = Perp(parent.dir) * side;
        Vector2 start = parent.start + parent.dir * tParent + normal * (parent.width * 0.5f);

        // Nicht ueber den Dorfrand hinaus.
        while (length >= 12f && (start + normal * length).magnitude > layoutRadius - 14f)
            length -= 2f;

        if (length < 12f)
            return null;

        StreetInfo s = MakeStreet(start, normal, length, width);

        // Nicht in andere Strassen hineinlaufen (die eigene Elternstrasse ausgenommen).
        for (int i = 0; i < lay.streets.Count; i++)
        {
            if (i != parentIndex && Overlap(s.box, lay.streets[i].box, 3f))
                return null;
        }

        lay.streets.Add(s);
        return s;
    }

    // Das Rechteck eines Gebaeudes an einer Strassenseite. "yawLocal" = Drehung im Dorf-System,
    // die Vorderseite (+Z des Gebaeudes) zeigt zur Strasse.
    Box2 BuildingBox(StreetInfo street, float t, int side, Vector2 footprint, out float yawLocal)
    {
        Vector2 normal = Perp(street.dir) * side;
        Vector2 onStreet = street.start + street.dir * t;

        Vector2 center = onStreet + normal * (street.width * 0.5f + 2.5f + footprint.y * 0.5f);

        Vector2 front = -normal;
        yawLocal = Mathf.Atan2(front.x, front.y) * Mathf.Rad2Deg;

        float rad = yawLocal * Mathf.Deg2Rad;

        Box2 box = new Box2();
        box.c = center;
        box.half = footprint * 0.5f;
        box.ax = new Vector2(Mathf.Cos(rad), -Mathf.Sin(rad));

        return box;
    }

    // Passt das Rechteck? (innerhalb des Dorfradius, nicht auf Strassen oder anderen Gebaeuden)
    bool CanPlace(Layout lay, Box2 box, int ownStreet)
    {
        if (box.c.magnitude + box.half.magnitude > layoutRadius - 6f)
            return false;

        for (int i = 0; i < lay.streets.Count; i++)
        {
            if (i != ownStreet && Overlap(box, lay.streets[i].box, 1.2f))
                return false;
        }

        for (int i = 0; i < lay.buildingBoxes.Count; i++)
        {
            if (Overlap(box, lay.buildingBoxes[i], 1.5f))
                return false;
        }

        return true;
    }

    void AddBuilding(Layout lay, int type, Box2 box, float yawLocal)
    {
        VillageBuildingType t = buildingTypes[type];

        VillagePart b = new VillagePart();
        b.type = type;
        b.typeName = t.name;
        b.size = t.footprint;
        b.yaw = lay.plan.yaw + yawLocal;
        b.pos = ToWorld(lay.plan, box.c);
        b.variant = lay.rnd.Next();

        lay.buildings.Add(b);
        lay.buildingBoxes.Add(box);
        lay.counts[type]++;
    }

    // Ist dieser Eintrag ein altes "Gewicht 0"-Brunnen-Muster (aus Szenen vor den neuen Feldern)?
    static bool IsLegacyWell(VillageBuildingType t)
    {
        return t.weight <= 0f && t.minPerVillage <= 0 && t.maxPerVillage <= 0;
    }

    // Wie oft MUSS dieser Typ im Dorf vorkommen (vor dem Wuerfeln der Wahrscheinlichkeit)?
    static int MandatoryCount(VillageBuildingType t)
    {
        if (t.minPerVillage > 0)
            return t.minPerVillage;

        return IsLegacyWell(t) ? 1 : 0;
    }

    // Waehlt zufaellig einen Typ fuer die Strassenreihen: nur Typen mit Gewicht > 0, die ihr Maximum
    // noch nicht erreicht haben und fuer diese Dorfgroesse erlaubt sind. -1 = keiner uebrig.
    int PickRandomType(Layout lay, int target)
    {
        float total = 0f;

        for (int i = 0; i < buildingTypes.Count; i++)
            total += RandomWeight(lay, i, target);

        if (total <= 0f)
            return -1;

        float roll = (float)lay.rnd.NextDouble() * total;

        for (int i = 0; i < buildingTypes.Count; i++)
        {
            float w = RandomWeight(lay, i, target);

            if (w <= 0f)
                continue;

            roll -= w;

            if (roll <= 0f)
                return i;
        }

        for (int i = buildingTypes.Count - 1; i >= 0; i--)
        {
            if (RandomWeight(lay, i, target) > 0f)
                return i;
        }

        return -1;
    }

    float RandomWeight(Layout lay, int i, int target)
    {
        VillageBuildingType t = buildingTypes[i];

        if (t.weight <= 0f || t.placement != VillagePlacement.Street)
            return 0f;

        if (target < t.minVillageBuildings)
            return 0f;

        if (t.maxPerVillage > 0 && lay.counts[i] >= t.maxPerVillage)
            return 0f;

        return t.weight;
    }

    // Verteilt Strassen, Gebaeude und Schild.
    // Groesster Radius des Dorfes, das gerade geplant wird (Siedlungen sind kleiner).
    float layoutRadius;

    void LayoutVillage(VillagePlan plan, System.Random rnd)
    {
        layoutRadius = plan.isOutpost ? outpostRadius : maxVillageRadius;

        Layout lay = new Layout();
        lay.plan = plan;
        lay.rnd = rnd;
        lay.counts = new int[buildingTypes.Count];

        int target = plan.isOutpost ? rnd.Next(outpostMinBuildings, outpostMaxBuildings + 1)
                                    : rnd.Next(minBuildings, maxBuildings + 1);

        // 1) Welche Sondergebaeude hat dieses Dorf? (Mindestanzahl, Dorfgroesse, Wahrscheinlichkeit)
        List<int> mandatoryStreet = new List<int>();
        List<int> mandatoryCenter = new List<int>();
        List<int> mandatoryEnd = new List<int>();
        float endReserve = 0f;

        for (int i = 0; i < buildingTypes.Count; i++)
        {
            VillageBuildingType t = buildingTypes[i];
            int must = MandatoryCount(t);

            if (must <= 0)
                continue;

            bool legacy = IsLegacyWell(t);
            double roll = rnd.NextDouble();

            // Startdorf und Siedlungen bekommen immer einen Bahnhof.
            bool forced = plan.forceStation && t.name == "Station";

            if (!forced && (target < t.minVillageBuildings || roll > t.appearChance))
                continue;

            VillagePlacement place = legacy ? VillagePlacement.Center : t.placement;

            for (int k = 0; k < must; k++)
            {
                if (place == VillagePlacement.Center) mandatoryCenter.Add(i);
                else if (place == VillagePlacement.StreetEnd) mandatoryEnd.Add(i);
                else mandatoryStreet.Add(i);
            }

            if (place == VillagePlacement.StreetEnd)
                endReserve = Mathf.Max(endReserve, t.footprint.y + 4f + (t.name == "Station" ? stationDepthExtra + Mathf.Max(0f, stationTrackDistance - 5.2f) + (stationLoop ? stationLoopSpacing : 0f) : 0f));
        }

        // 2) Hauptstrasse
        float maxMain = 2f * (layoutRadius - 16f - endReserve);
        float length = Mathf.Lerp(Mathf.Min(30f, maxMain), maxMain, (float)rnd.NextDouble());
        length = Mathf.Max(length, 24f);

        lay.streets.Add(MakeStreet(new Vector2(-length * 0.5f, 0f), new Vector2(1f, 0f), length, streetWidth));
        plan.streetLength = length;

        // 3) Seitenstrassen (und selten Seitenstrassen von Seitenstrassen)
        int maxB = target >= 9 ? maxBranches : (target >= 6 ? Mathf.Min(1, maxBranches) : 0);
        int branchCount = maxB > 0 ? rnd.Next(1, maxB + 1) : 0;

        List<float> usedT = new List<float>();

        for (int b = 0; b < branchCount; b++)
        {
            if (length < 34f)
                break;

            float t = Mathf.Lerp(12f, length - 12f, (float)rnd.NextDouble());

            bool tooClose = false;

            foreach (float u in usedT)
            {
                if (Mathf.Abs(u - t) < 16f)
                    tooClose = true;
            }

            if (tooClose)
                continue;

            usedT.Add(t);

            // Eine Seite oder beide (Kreuzung).
            int mode = rnd.Next(3);
            float branchLength = 16f + (float)rnd.NextDouble() * 28f;

            for (int s = 0; s < 2; s++)
            {
                if (mode != 2 && mode != s)
                    continue;

                int side = s == 0 ? 1 : -1;
                float len = mode == 2 ? branchLength * (0.7f + (float)rnd.NextDouble() * 0.5f) : branchLength;

                StreetInfo branch = AddBranch(lay, 0, t, side, len, streetWidth * 0.8f);

                // Lange Seitenstrassen bekommen manchmal noch eine Abzweigung.
                if (branch != null && branch.length >= 28f && rnd.NextDouble() < 0.4)
                {
                    int sub = lay.streets.Count - 1;
                    float subT = branch.length * (0.5f + (float)rnd.NextDouble() * 0.3f);
                    int subSide = rnd.Next(2) == 0 ? 1 : -1;

                    AddBranch(lay, sub, subT, subSide, 12f + (float)rnd.NextDouble() * 12f, streetWidth * 0.8f);
                }
            }
        }

        // 4) Sondergebaeude in der Mitte (Rathaus, Brunnen ...): an der Hauptstrasse nahe der Mitte
        foreach (int type in mandatoryCenter)
        {
            Vector2 fp = buildingTypes[type].footprint;
            bool done = false;

            for (int k = 0; k < 10 && !done; k++)
            {
                float off = k == 0 ? 0f : ((k + 1) / 2) * (fp.x + 3f) * (k % 2 == 1 ? 1f : -1f);
                float t = length * 0.5f + off;

                if (t - fp.x * 0.5f < 1f || t + fp.x * 0.5f > length - 1f)
                    continue;

                int firstSide = rnd.Next(2) == 0 ? 1 : -1;

                for (int s = 0; s < 2 && !done; s++)
                {
                    float yaw;
                    Box2 box = BuildingBox(lay.streets[0], t, s == 0 ? firstSide : -firstSide, fp, out yaw);

                    if (CanPlace(lay, box, 0))
                    {
                        AddBuilding(lay, type, box, yaw);
                        done = true;
                    }
                }
            }
        }

        // 5) Sondergebaeude am Ende der Hauptstrasse (Bahnhof ...): quer davor, Vorderseite zur Strasse
        foreach (int type in mandatoryEnd)
        {
            Vector2 fp = buildingTypes[type].footprint;

            Box2 box = new Box2();
            box.c = new Vector2(length * 0.5f + 1.5f + fp.y * 0.5f, 0f);
            box.half = fp * 0.5f;

            // Vorderseite zeigt nach -X (zur Strasse): Drehung 270 Grad.
            box.ax = new Vector2(Mathf.Cos(270f * Mathf.Deg2Rad), -Mathf.Sin(270f * Mathf.Deg2Rad));

            if (CanPlace(lay, box, 0))
            {
                AddBuilding(lay, type, box, 270f);

                if (buildingTypes[type].name == "Station")
                    AddStationTrack(lay, box.c.x + fp.y * 0.5f);
            }
        }

        // 6) Die Reihen entlang der Strassen fuellen
        List<SideCursor> cursors = new List<SideCursor>();

        for (int i = 0; i < lay.streets.Count; i++)
        {
            for (int s = 0; s < 2; s++)
            {
                SideCursor c = new SideCursor();
                c.street = i;
                c.side = s == 0 ? 1 : -1;
                c.t = 3f;

                cursors.Add(c);
            }
        }

        // Zuerst die Pflichtgebaeude an Strassen, dann zufaellige.
        List<int> queue = new List<int>(mandatoryStreet);

        for (int guard = 0; guard < 600 && lay.buildings.Count < target; guard++)
        {
            int type = queue.Count > 0 ? queue[0] : PickRandomType(lay, target);

            if (type < 0)
                break;

            // Die Seite waehlen, die (im Verhaeltnis zur Laenge) am leersten ist.
            SideCursor best = null;
            float bestFill = float.MaxValue;

            foreach (SideCursor c in cursors)
            {
                if (c.full)
                    continue;

                float fill = c.t / lay.streets[c.street].length;

                if (fill < bestFill)
                {
                    bestFill = fill;
                    best = c;
                }
            }

            if (best == null)
                break;

            StreetInfo street = lay.streets[best.street];
            Vector2 fp = buildingTypes[type].footprint;

            bool placed = false;

            for (int tries = 0; tries < 8 && !placed; tries++)
            {
                float t = best.t + fp.x * 0.5f;

                if (t + fp.x * 0.5f > street.length - 1f)
                {
                    best.full = true;
                    break;
                }

                float yaw;
                Box2 box = BuildingBox(street, t, best.side, fp, out yaw);

                if (CanPlace(lay, box, best.street))
                {
                    AddBuilding(lay, type, box, yaw);
                    best.t += fp.x + 2f + (float)rnd.NextDouble() * 3f;
                    placed = true;
                }
                else
                {
                    best.t += 3f;
                }
            }

            if (placed && queue.Count > 0)
                queue.RemoveAt(0);
        }

        // 7) Strassen in Stuecke von etwa 8 m teilen (so werden sie einzeln aufgebaut)
        for (int i = 0; i < lay.streets.Count; i++)
        {
            StreetInfo st = lay.streets[i];

            int segments = Mathf.Max(1, Mathf.CeilToInt(st.length / 8f));
            float segLength = st.length / segments;

            // Drehung so, dass die lokale X-Achse in Strassenrichtung zeigt.
            float yawLocal = Mathf.Atan2(-st.dir.y, st.dir.x) * Mathf.Rad2Deg;

            for (int k = 0; k < segments; k++)
            {
                VillagePart seg = new VillagePart();
                seg.type = PartStreet;
                seg.typeName = "Street";
                seg.size = new Vector2(segLength, st.width);
                seg.yaw = plan.yaw + yawLocal;
                seg.pos = ToWorld(plan, st.start + st.dir * (segLength * (k + 0.5f)));

                plan.parts.Add(seg);
            }
        }

        plan.parts.AddRange(lay.buildings);
        plan.parts.AddRange(lay.extras);

        // 8) Schild am Anfang der Hauptstrasse
        VillagePart sign = new VillagePart();
        sign.type = PartSign;
        sign.typeName = "Sign";
        sign.size = new Vector2(1.5f, 1.5f);
        sign.yaw = plan.yaw;
        sign.pos = ToWorld(plan, new Vector2(-length * 0.5f - 2f, streetWidth * 0.5f + 1.2f));

        plan.parts.Add(sign);

        // Alles liegt innerhalb dieses Radius um die Mitte.
        float radius = 0f;

        foreach (VillagePart part in plan.parts)
        {
            Vector3 d = part.pos - plan.center;
            d.y = 0f;

            radius = Mathf.Max(radius, d.magnitude + part.size.magnitude * 0.5f);
        }

        plan.radius = radius + 4f;
    }

    // Bahnsteig und Stationsgleis hinter dem Bahnhof. backX = Rueckseite des Gebaeudes (Dorf-Koordinate x).
    // Das Gleis verlaeuft quer zur Hauptstrasse (parallel zur Vorderseite des Bahnhofs).
    // Abstand (Meter) der Weichen des Ausweichgleises von den Enden des Stationsgleises.
    public const float LoopJoinDist = 10f;

    // Form der S-Kurve, mit der das Ausweichgleis um "spacing" Meter zur Seite geht (Bogen mit 1,2 x Mindestradius):
    // theta = Kurswinkel (Bogenmass), chord = Sehne eines Bogenstuecks, alongX = Laenge der S-Kurve entlang des Hauptgleises.
    public static void LoopShape(float spacing, out float theta, out float chord, out float alongX)
    {
        float r = TrackSpec.MinRadius * 1.2f;
        spacing = Mathf.Min(spacing, r);
        theta = Mathf.Acos(Mathf.Clamp(1f - spacing / (2f * r), -1f, 1f));
        chord = 2f * r * Mathf.Sin(theta * 0.5f);
        alongX = 2f * r * Mathf.Sin(theta);
    }

    // So lang muss das Stationsgleis mindestens sein, damit zwei S-Kurven und ein Stueck Parallelgleis hineinpassen.
    float LoopRequiredLength()
    {
        float theta, chord, x;
        LoopShape(stationLoopSpacing, out theta, out chord, out x);
        return 2f * LoopJoinDist + 2f * x + 5f;
    }

    // Laenge des Stationsgleises (mit Ausweichgleis laenger).
    float StationLength()
    {
        if (!stationLoop)
            return Mathf.Clamp(stationTrackLength, 20f, 56f);

        return Mathf.Clamp(Mathf.Max(stationTrackLength, LoopRequiredLength()), 20f, 120f);
    }

    void AddStationTrack(Layout lay, float backX)
    {
        VillagePlan plan = lay.plan;

        float len = StationLength();
        float platLen = Mathf.Clamp(platformLength, 8f, len - 6f);

        float trackX = backX + stationTrackDistance;
        float platX = trackX - 3f;

        // Die Laengsachse dieser Teile ist die Dorf-Querrichtung (+y): Drehung = Dorfdrehung - 90 Grad.
        float alongYaw = plan.yaw - 90f;

        VillagePart platform = new VillagePart();
        platform.type = PartPlatform;
        platform.typeName = "Platform";
        platform.size = new Vector2(platLen, 3.4f);
        platform.yaw = alongYaw;
        platform.pos = ToWorld(plan, new Vector2(platX, 0f));
        platform.trackDir = ToWorld(plan, new Vector2(trackX, 0f)) - platform.pos;   // Gleis liegt bei trackX
        platform.trackDir.y = 0f;
        lay.extras.Add(platform);

        VillagePart bed = new VillagePart();
        bed.type = PartRailBed;
        bed.typeName = "RailBed";
        bed.size = new Vector2(len + 2f, 7f);
        bed.yaw = alongYaw;
        bed.pos = ToWorld(plan, new Vector2(platX + 1.2f, 0f));

        // Mit Ausweichgleis ist das Gleisbett breiter (die Gleise liegen dann bei trackX und trackX + Abstand).
        if (stationLoop)
        {
            float low = platX - 2.3f;
            float high = trackX + stationLoopSpacing + 1.8f;
            bed.size = new Vector2(len + 2f, high - low);
            bed.pos = ToWorld(plan, new Vector2((low + high) * 0.5f, 0f));
        }

        lay.extras.Add(bed);

        // Anzeigetafel mit Uhr: am Bahnsteigrand auf der Gebaeudeseite, kurz vor dem Ende des Bahnsteigs.
        VillagePart board = new VillagePart();
        board.type = PartBoard;
        board.typeName = "Board";
        board.size = new Vector2(0.5f, 3.2f);
        board.yaw = plan.yaw;   // lokale +X-Achse = Dorf-X = Richtung Gleis
        board.pos = ToWorld(plan, new Vector2(platX - 1.25f, platLen * 0.5f - 2.8f));
        lay.extras.Add(board);

        // Haltepunkt: Anfang (A) und Ende (B) des Stationsgleises auf Bodenhoehe.
        float y = plan.level - VoxelWorld.FlattenSink;

        plan.stopA = ToWorld(plan, new Vector2(trackX, -len * 0.5f));
        plan.stopB = ToWorld(plan, new Vector2(trackX, len * 0.5f));
        plan.stopA.y = y;
        plan.stopB.y = y;
        plan.stopYaw = TrackEdge.DirToYaw(plan.stopB - plan.stopA);
        plan.hasStop = true;

        // Ausweichgleis: auf der Seite, die vom Bahnsteig wegzeigt (Dorf-X-Richtung).
        plan.hasLoop = stationLoop;
        plan.loopSpacing = stationLoopSpacing;
        Vector3 side = ToWorld(plan, new Vector2(1f, 0f)) - ToWorld(plan, new Vector2(0f, 0f));
        side.y = 0f;
        plan.loopSide = side.normalized;
    }

    string MakeName(System.Random rnd)
    {
        if (namePrefixes == null || namePrefixes.Count == 0 || nameSuffixes == null || nameSuffixes.Count == 0)
            return "Dorf" + rnd.Next(100, 999);

        return namePrefixes[rnd.Next(namePrefixes.Count)] + nameSuffixes[rnd.Next(nameSuffixes.Count)];
    }

    // Was das Dorf herstellt und was es braucht (stabil pro Seed; Grundlage fuer Auftraege).
    void PickGoods(VillagePlan plan, System.Random rnd)
    {
        // Ohne (genug) Waren im Inspector gibt es keine Wirtschaftsdaten.
        if (goods == null || goods.Count < 2)
        {
            plan.produces = new string[0];
            plan.needs = new string[0];
            return;
        }

        List<int> pool = new List<int>();

        for (int i = 0; i < goods.Count; i++)
            pool.Add(i);

        // Mischen
        for (int i = pool.Count - 1; i > 0; i--)
        {
            int j = rnd.Next(i + 1);
            int tmp = pool[i];
            pool[i] = pool[j];
            pool[j] = tmp;
        }

        // Bei wenigen Waren: so viele nehmen, wie es gibt (mindestens eine pro Seite).
        int p = Mathf.Min(rnd.Next(1, 3), pool.Count - 1);
        int n = Mathf.Min(rnd.Next(1, 3), pool.Count - p);

        plan.produces = new string[p];
        plan.needs = new string[n];

        for (int i = 0; i < p; i++)
            plan.produces[i] = goods[pool[i]];

        for (int i = 0; i < n; i++)
            plan.needs[i] = goods[pool[p + i]];
    }

    // Meldet das Einebnen bei der Welt an: erst alle Flaechen, danach die Boeschungen
    // (damit die Boeschungen nicht in eingeebnete Nachbarflaechen hineinarbeiten).
    void RegisterTerrain(VillagePlan plan)
    {
        List<VillagePart> flat = new List<VillagePart>();

        foreach (VillagePart part in plan.parts)
        {
            if (part.type != PartSign && part.type != PartBoard)
                flat.Add(part);
        }

        foreach (VillagePart part in flat)
        {
            // Etwas grosszuegiger als das Gebaeude (Vorplatz).
            Vector2 half = part.size * 0.5f + new Vector2(1f, 1f);

            if (part.type == PartStreet)
                half = new Vector2(part.size.x * 0.5f + 0.5f, part.size.y * 0.5f + 1f);

            world.AddGeneratorFlatten(part.pos, half, part.yaw, plan.level, flattenBlend);
        }

        foreach (VillagePart part in flat)
        {
            Vector2 half = part.size * 0.5f + new Vector2(1f, 1f);

            if (part.type == PartStreet)
                half = new Vector2(part.size.x * 0.5f + 0.5f, part.size.y * 0.5f + 1f);

            world.AddGeneratorBackfill(part.pos, half, part.yaw, plan.level, backfillReach, backfillSlope);
        }

        if (paintGround)
            PaintVillage(plan);
    }

    // Malt Strassen, Hoefe und Plaetze in den Boden (nach dem Einebnen, damit die Reihenfolge beim Laden stimmt).
    void PaintVillage(VillagePlan plan)
    {
        // 1) Strassen (leicht ueberlappend, damit keine Fugen entstehen)
        foreach (VillagePart part in plan.parts)
        {
            if (part.type != PartStreet)
                continue;

            world.AddGeneratorPaint(part.pos, new Vector2(part.size.x * 0.5f + 0.6f, part.size.y * 0.5f + 0.4f),
                part.yaw, streetMaterial, 0.9f, 0.8f);
        }

        // 2) Hoefe und Vorplaetze der Gebaeude
        foreach (VillagePart part in plan.parts)
        {
            if (part.type < 0 && part.type != PartMine)
                continue;

            Quaternion rot = Quaternion.Euler(0f, part.yaw + (part.type >= 0 ? prefabYawOffset : 0f), 0f);
            Vector3 front = rot * Vector3.forward;
            string n = part.typeName;

            if (part.type == PartMine)
            {
                // Verladestation: festgetretene Erde rundherum
                world.AddGeneratorPaint(part.pos, part.size * 0.5f + new Vector2(2.5f, 2.5f), part.yaw, yardMaterial, 1.4f, 0.8f);
                continue;
            }

            bool hard = n == "Station" || n == "Shop" || n == "Factory" || n == "TownHall";

            // Festgetretener Boden rund ums Haus (schmal, damit die Strasse erkennbar bleibt)
            world.AddGeneratorPaint(part.pos, part.size * 0.5f + new Vector2(0.9f, 0.9f), part.yaw,
                hard ? plazaMaterial : yardMaterial, 0.8f, 0.8f);

            // Vorplatz vor der Tuer (groesser bei oeffentlichen Gebaeuden)
            float depth = hard ? 3.0f : 1.4f;
            Vector3 c = part.pos + front * (part.size.y * 0.5f + depth);

            world.AddGeneratorPaint(c, new Vector2(part.size.x * (hard ? 0.5f : 0.3f), depth), part.yaw,
                hard ? plazaMaterial : yardMaterial, 1.4f, 0.8f);

            // Scheunen und Hoefe: groesserer Wirtschaftshof
            if (n == "Barn" || n == "Factory")
            {
                world.AddGeneratorPaint(part.pos - front * 1f, part.size * 0.5f + new Vector2(3f, 3f), part.yaw,
                    n == "Barn" ? yardMaterial : plazaMaterial, 2.2f, 0.7f);
            }
        }

        // 3) Dorfplatz in der Mitte (Schotter) - nur in groesseren Doerfern
        if (plan.parts.Count >= 10)
        {
            world.AddGeneratorPaint(plan.center, new Vector2(6f, 6f), plan.yaw, plazaMaterial, 2.0f, 0.8f);
        }
    }

    // =====================================================================
    //  Wirtschaft: Lager, Preise, Ansehen
    // =====================================================================

    // Stabile Zahl aus einem Text (string.GetHashCode ist nicht auf jedem Rechner gleich).
    static int StableHash(string text)
    {
        unchecked
        {
            int h = 17;

            foreach (char c in text)
                h = h * 31 + c;

            return h;
        }
    }

    // Aktuelle Dorfstufe, ohne das Lager nachzurechnen (0 = noch kein Zustand).
    public int LevelOf(VillagePlan plan)
    {
        VillageState st;
        return states.TryGetValue(plan.id, out st) ? st.level : 0;
    }

    // Zustand eines Dorfes (wird beim ersten Zugriff angelegt und auf den neuesten Stand gerechnet).
    public VillageState GetState(VillagePlan plan)
    {
        VillageState state;

        if (!states.TryGetValue(plan.id, out state))
        {
            state = new VillageState();
            state.id = plan.id;
            state.lastSim = simSeconds;

            // Anfangsbestand: Gestern hergestellte Waren sind eher voll, benoetigte eher leer.
            foreach (string good in plan.produces)
            {
                System.Random r = new System.Random(plan.id ^ StableHash(good));
                state.stock[good] = stockCapacity * (0.45f + 0.35f * (float)r.NextDouble());
            }

            foreach (string good in plan.needs)
            {
                System.Random r = new System.Random(plan.id ^ StableHash(good) ^ 77);
                state.stock[good] = stockCapacity * (0.1f + 0.3f * (float)r.NextDouble());
            }

            state.level = VillageGrowth.InitialLevel(plan);
            states[plan.id] = state;
            return state;
        }

        Advance(plan, state);
        return state;
    }

    // Rechnet das Lager bis jetzt nach: Hergestelltes waechst, Benoetigtes wird verbraucht.
    void Advance(VillagePlan plan, VillageState state)
    {
        double dt = simSeconds - state.lastSim;

        // Nicht bei jeder Abfrage rechnen (das Minen-Gelaende ist nicht billig): erst nach ein paar Sekunden.
        if (dt < 3.0)
            return;

        state.lastSim = simSeconds;

        foreach (string good in plan.produces)
        {
            float v;
            state.stock.TryGetValue(good, out v);

            float units = productionPerMinute * (float)dt / 60f;

            // Kohle und Erz kommen aus einem Vorkommen (Tagebau): nur so viel, wie noch da ist.
            BlockType block;

            if (MinedBlock(good, out block))
                units = MineUnits(plan, good, block, Mathf.Min(units, Mathf.Max(0f, stockCapacity - v)));

            state.stock[good] = Mathf.Min(stockCapacity, v + units);
        }

        foreach (string good in plan.needs)
        {
            float v;
            state.stock.TryGetValue(good, out v);
            state.stock[good] = Mathf.Max(0f, v - consumptionPerMinute * (float)dt / 60f);
        }

        // Entwicklung: Zufriedenheit, Aufstieg, Abwanderung.
        VillageGrowth.Tick(this, plan, state, (float)dt);

        // Wartende Fahrgaeste am Bahnhof: mehr in groesseren Doerfern.
        if (plan.hasStop)
        {
            int houses = 0;

            foreach (VillagePart part in plan.parts)
            {
                if (part.type >= 0)
                    houses++;
            }

            state.passengers = Mathf.Min(passengerCapacity, state.passengers + passengersPerMinute * houses / 10f * (float)dt / 60f);
        }
    }

    // ---------- Minen (Tagebau) ----------

    // Welche Waren aus dem Boden kommen (und aus welchem Erz).
    static bool MinedBlock(string good, out BlockType block)
    {
        if (good == "Coal")
        {
            block = BlockType.Coal;
            return true;
        }

        if (good == "IronOre")
        {
            block = BlockType.Iron;
            return true;
        }

        block = BlockType.Stone;
        return false;
    }

    class MineAssign
    {
        public long depositId;
        public Vector3 center;      // Mitte des Vorkommens (Welt)
        public BlockType block;
    }

    // Welches Vorkommen foerdert ein Dorf fuer eine Ware?
    readonly Dictionary<string, MineAssign> mines = new Dictionary<string, MineAssign>();

    static string MineKey(VillagePlan plan, string good)
    {
        return plan.id + "|" + good;
    }

    // Foerdert bis zu "units" Stueck aus dem Vorkommen des Dorfes; gibt zurueck, wie viele wirklich kamen.
    float MineUnits(VillagePlan plan, string good, BlockType block, float units)
    {
        if (units <= 0f || world == null || !world.IsReady || world.Ore == null)
            return 0f;

        Deposit dep;

        if (!TryGetMineDeposit(plan, good, block, out dep))
            return 0f;

        float volPerUnit = Mathf.Max(0.0001f, (block == BlockType.Coal ? coalVolumePerUnit : ironVolumePerUnit) * mineVolumeScale);
        // Die Rampe liegt seitlich der Grube: 90 Grad zur Seite, auf der die Verladestation steht (Richtung zum Dorf).
        Vector3 toVillage = plan.center - dep.center;
        toVillage.y = 0f;

        if (toVillage.sqrMagnitude < 1f)
            toVillage = Vector3.right;

        toVillage.Normalize();
        Vector3 side = new Vector3(-toVillage.z, 0f, toVillage.x);
        float rampYaw = Mathf.Atan2(-side.z, side.x) * Mathf.Rad2Deg;

        float taken = world.MineDeposit(dep, units * volPerUnit, rampYaw);

        return taken / volPerUnit;
    }

    // Das Vorkommen der Mine (neu suchen, wenn es noch keines gibt oder es erschoepft ist).
    bool TryGetMineDeposit(VillagePlan plan, string good, BlockType block, out Deposit dep)
    {
        string key = MineKey(plan, good);
        MineAssign assign;

        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (mines.TryGetValue(key, out assign) && assign != null)
            {
                List<Deposit> found = world.FindDeposits(assign.center, 3f, block);
                int index = found.FindIndex(q => q.id == assign.depositId);

                if (index >= 0 && found[index].reachableM3 - world.Ore.MinedByVillages(assign.depositId) > 0.01f)
                {
                    dep = found[index];
                    return true;
                }

                // Erschoepft: naechstes suchen.
                mines.Remove(key);
            }

            if (attempt == 0 && !AssignMine(plan, good, block))
                break;
        }

        dep = new Deposit();
        return false;
    }

    // Sucht das naechste Vorkommen in Reichweite, das genug hergibt, und baut dort eine Verladestation ein.
    bool AssignMine(VillagePlan plan, string good, BlockType block)
    {
        List<Deposit> near = world.FindDeposits(plan.center, mineSearchRadius, block);

        foreach (Deposit d in near)
        {
            float left = d.reachableM3 - world.Ore.MinedByVillages(d.id);

            if (left < mineMinReachableM3)
                continue;

            MineAssign a = new MineAssign();
            a.depositId = d.id;
            a.center = d.center;
            a.block = block;
            mines[MineKey(plan, good)] = a;

            AddMineStation(plan, good, d);
            return true;
        }

        return false;
    }

    // Verladestation am Grubenrand, auf der dem Dorf zugewandten Seite.
    void AddMineStation(VillagePlan plan, string good, Deposit d)
    {
        // Schon eine Station fuer diese Ware an diesem Vorkommen?
        foreach (VillagePart existing in plan.parts)
        {
            if (existing.type == PartMine && existing.good == good &&
                Vector2.Distance(new Vector2(existing.pos.x, existing.pos.z), new Vector2(d.center.x, d.center.z)) < Mathf.Max(d.radiusMajor, 5f) * 2f + 40f)
                return;
        }

        Vector3 toVillage = plan.center - d.center;
        toVillage.y = 0f;

        if (toVillage.sqrMagnitude < 1f)
            toVillage = Vector3.right;

        toVillage.Normalize();

        float reach = Mathf.Max(d.radiusMajor, d.radiusMinor) * 1.3f + 14f;
        Vector3 sp = d.center + toVillage * reach;
        sp.y = world.GetNaturalHeight(sp.x, sp.z);

        // Vorderseite (+Z) zeigt zur Grube.
        Vector3 toPit = -toVillage;

        VillagePart part = new VillagePart();
        part.type = PartMine;
        part.typeName = "Mine";
        part.good = good;
        part.pos = sp;
        part.yaw = Mathf.Atan2(toPit.x, toPit.z) * Mathf.Rad2Deg;
        part.size = mineStationFootprint;
        part.variant = (int)(d.id & 0xFFFF);

        plan.parts.Add(part);

        // Pfad vom Dorf zur Mine.
        AddMinePath(plan, sp, mineStationFootprint.y, Hash(world.seed, plan.id, (int)(d.id & 0x7FFFFFFF)));

        // Die Teile werden nur gebaut, wenn der Spieler im Umkreis des Dorfes ist: bis zur Station erweitern.
        Vector3 dc = sp - plan.center;
        dc.y = 0f;
        plan.extraRadius = Mathf.Max(plan.extraRadius, dc.magnitude + mineStationFootprint.magnitude);

        // Haltestelle nur, wenn die Mine weit genug vom Dorfrand liegt.
        if (buildMineStops && dc.magnitude - plan.radius >= mineStopMinDistance)
            AddMineStop(plan, part, good, d, toVillage);
    }

    // Haltestelle neben der Verladestation: Gleis parallel zum Weg zum Dorf, davor ein Bahnsteig.
    // Die Seite (links/rechts der Station) mit dem ebeneren Gelaende wird gewaehlt.
    void AddMineStop(VillagePlan plan, VillagePart station, string good, Deposit d, Vector3 toVillage)
    {
        string key = good + (d.id & 0x7FFFFFFF).ToString(System.Globalization.CultureInfo.InvariantCulture);

        foreach (MineStop existing in plan.mineStops)
        {
            if (existing.key == key)
                return;
        }

        float len = Mathf.Clamp(mineStopTrackLength, 20f, 56f);
        float platLen = Mathf.Clamp(platformLength, 8f, len - 6f);

        Vector3 along = toVillage;
        Vector3 side0 = new Vector3(along.z, 0f, -along.x);

        float platOff = mineStationFootprint.x * 0.5f + 2.6f;   // Mitte des Bahnsteigs seitlich der Stationsmitte
        float trackOff = platOff + 3f;                          // Gleis 3 m neben der Bahnsteigmitte
        float shift = 4f;                                       // etwas zum Dorf hin versetzt

        float bestSpread = float.MaxValue;
        Vector3 side = side0;

        for (int sgn = -1; sgn <= 1; sgn += 2)
        {
            float lo = float.MaxValue, hi = float.MinValue;

            for (int k = -2; k <= 2; k++)
            {
                Vector3 p = station.pos + side0 * sgn * trackOff + along * (shift + k * len * 0.25f);
                float h = world.GetNaturalHeight(p.x, p.z);
                lo = Mathf.Min(lo, h);
                hi = Mathf.Max(hi, h);
            }

            if (hi - lo < bestSpread)
            {
                bestSpread = hi - lo;
                side = side0 * sgn;
            }
        }

        Vector3 trackC = station.pos + side * trackOff + along * shift;
        Vector3 platC = station.pos + side * platOff + along * shift;
        float y = station.pos.y;
        float yaw = Mathf.Atan2(-along.z, along.x) * Mathf.Rad2Deg;   // Laengsachse der Teile = (cos, -sin)

        VillagePart platform = new VillagePart();
        platform.type = PartPlatform;
        platform.typeName = "Platform";
        platform.size = new Vector2(platLen, 3.4f);
        platform.yaw = yaw;
        platform.pos = new Vector3(platC.x, y, platC.z);
        platform.ownHeight = true;
        platform.trackDir = side;   // Gleis liegt auf dieser Seite des Bahnsteigs
        plan.parts.Add(platform);

        VillagePart bed = new VillagePart();
        bed.type = PartRailBed;
        bed.typeName = "RailBed";
        bed.size = new Vector2(len + 2f, 8f);
        bed.yaw = yaw;
        Vector3 bc = platC + side * 1.5f;
        bed.pos = new Vector3(bc.x, y, bc.z);
        bed.ownHeight = true;
        plan.parts.Add(bed);

        MineStop stop = new MineStop();
        stop.key = key;
        stop.good = good;
        stop.stopA = trackC - along * (len * 0.5f);
        stop.stopB = trackC + along * (len * 0.5f);
        stop.stopA.y = y - VoxelWorld.FlattenSink;
        stop.stopB.y = y - VoxelWorld.FlattenSink;
        plan.mineStops.Add(stop);

        // Solange der Spieler in der Naehe ist, sollen auch diese Teile gebaut werden.
        Vector3[] pts = { stop.stopA, stop.stopB, platC };

        for (int i = 0; i < pts.Length; i++)
        {
            Vector3 dc = pts[i] - plan.center;
            dc.y = 0f;
            plan.extraRadius = Mathf.Max(plan.extraRadius, dc.magnitude + 8f);
        }
    }

    // Fuer die Anzeige an der Verladestation.
    public bool DescribeMine(VillagePlan plan, string good, out float remainingM3, out float totalM3, out float depthM)
    {
        remainingM3 = totalM3 = depthM = 0f;

        BlockType block;

        if (world == null || world.Ore == null || !MinedBlock(good, out block))
            return false;

        MineAssign a;

        if (!mines.TryGetValue(MineKey(plan, good), out a))
            return false;

        List<Deposit> found = world.FindDeposits(a.center, 3f, block);
        int index = found.FindIndex(q => q.id == a.depositId);

        if (index < 0)
            return false;

        Deposit d = found[index];
        remainingM3 = d.remainingM3;
        totalM3 = d.volumeM3;
        depthM = d.cutY == float.MaxValue ? 0f : Mathf.Max(0f, d.surfaceY - d.cutY);
        return true;
    }

    public float Stock(VillagePlan plan, string good)
    {
        float v;
        GetState(plan).stock.TryGetValue(good, out v);
        return v;
    }

    public float Reputation(VillagePlan plan)
    {
        return GetState(plan).reputation;
    }

    public bool Produces(VillagePlan plan, string good)
    {
        return System.Array.IndexOf(plan.produces, good) >= 0;
    }

    public bool Needs(VillagePlan plan, string good)
    {
        return System.Array.IndexOf(plan.needs, good) >= 0;
    }

    float BasePrice(string good)
    {
        foreach (VillageGoodPrice p in goodPrices)
        {
            if (p != null && p.good == good)
                return p.basePrice;
        }

        return defaultPrice;
    }

    // Guter Ruf macht bis zu 20 % bessere Preise.
    float ReputationBonus(VillageState state)
    {
        return 1f + Mathf.Clamp(state.reputation, 0f, 100f) * 0.002f;
    }

    // Das zahlt das Dorf pro Stueck, wenn du eine Ware lieferst, die es braucht.
    // Je leerer das Lager, desto mehr.
    public float PayoutPerUnit(VillagePlan plan, string good)
    {
        VillageState state = GetState(plan);
        float fill = Mathf.Clamp01(Stock(plan, good) / Mathf.Max(1f, stockCapacity));

        return BasePrice(good) * (0.6f + 1.0f * (1f - fill)) * ReputationBonus(state);
    }

    // Das kostet eine Ware pro Stueck, die das Dorf herstellt. Je voller das Lager, desto guenstiger.
    public float PricePerUnit(VillagePlan plan, string good)
    {
        float fill = Mathf.Clamp01(Stock(plan, good) / Mathf.Max(1f, stockCapacity));

        return BasePrice(good) * (1.4f - 0.7f * fill) * 1.2f;
    }

    // Eine Ware beim Dorf abliefern. Gibt das erhaltene Geld zurueck (-1 = das Dorf braucht die Ware nicht).
    // Das Geld wird dem Spieler gutgeschrieben, das Ansehen steigt.
    public float Deliver(VillagePlan plan, string good, float amount)
    {
        if (amount <= 0f || !Needs(plan, good))
            return -1f;

        VillageState state = GetState(plan);

        float payout = PayoutPerUnit(plan, good) * amount;

        float v;
        state.stock.TryGetValue(good, out v);
        state.stock[good] = Mathf.Min(stockCapacity, v + amount);

        state.reputation = Mathf.Min(100f, state.reputation + amount * BasePrice(good) * 0.01f);

        PlayerWallet.Add(payout);

        return payout;
    }

    // Eine Ware beim Dorf kaufen (nur Waren, die es herstellt). false = nicht genug Lager oder Geld.
    // Das Ausgeben der Ware als Gegenstand uebernimmt der Aufrufer.
    public bool Buy(VillagePlan plan, string good, float amount)
    {
        if (amount <= 0f || !Produces(plan, good))
            return false;

        VillageState state = GetState(plan);

        float v;
        state.stock.TryGetValue(good, out v);

        if (v < amount)
            return false;

        if (!PlayerWallet.TrySpend(PricePerUnit(plan, good) * amount))
            return false;

        state.stock[good] = v - amount;
        return true;
    }

    // ---------- Speichern und Laden ----------

    // Schreibt Geld und Doerfer in den Beutel (vom SaveSystem aufgerufen).
    public static void SaveEconomy(StateBag bag)
    {
        PlayerWallet.Save(bag);
        PlotSystem.Save(bag);
        VillagePowerSystem.Save(bag);
        WorkerManager.Save(bag);

        if (Instance != null)
            Instance.WriteEconomy(bag);
    }

    // Stellt Geld und Doerfer aus dem Beutel wieder her.
    public static void LoadEconomy(StateBag bag)
    {
        PlayerWallet.Load(bag);
        PlotSystem.Load(bag);
        VillagePowerSystem.Load(bag);
        WorkerManager.Load(bag);

        if (Instance != null)
            Instance.ReadEconomy(bag);
        else
            pendingEconomy = bag;
    }

    void WriteEconomy(StateBag bag)
    {
        bag.SetFloat("sim", (float)simSeconds);

        List<string> ids = new List<string>();

        foreach (KeyValuePair<int, VillageState> pair in states)
        {
            VillageState st = pair.Value;
            string id = st.id.ToString();

            ids.Add(id);

            bag.SetFloat("r." + id, st.reputation);
            bag.SetFloat("t." + id, (float)st.lastSim);
            bag.SetInt("lv." + id, st.level);
            bag.SetInt("pb." + id, st.pendingBuilds);
            bag.SetInt("pd." + id, st.pendingDemolish);
            bag.SetInt("gc." + id, st.grownCount);
            bag.SetString("gn." + id, st.grownData ?? "");
            bag.SetFloat("sa." + id, st.satisfaction);
            bag.SetFloat("pg." + id, st.progress);
            bag.SetFloat("dc." + id, st.decline);

            List<string> goodNames = new List<string>();

            foreach (KeyValuePair<string, float> g in st.stock)
            {
                goodNames.Add(g.Key.Replace(",", ""));
                bag.SetFloat("s." + id + "." + g.Key.Replace(",", ""), g.Value);
            }

            bag.SetString("g." + id, string.Join(",", goodNames.ToArray()));
        }

        bag.SetString("ids", string.Join(",", ids.ToArray()));
    }

    void ReadEconomy(StateBag bag)
    {
        states.Clear();
        ResetGrownParts();

        if (bag == null)
        {
            simSeconds = 0.0;
            return;
        }

        simSeconds = bag.GetFloat("sim", 0f);

        string idList = bag.GetString("ids", "");

        if (string.IsNullOrEmpty(idList))
            return;

        foreach (string id in idList.Split(','))
        {
            int parsed;

            if (!int.TryParse(id, out parsed))
                continue;

            VillageState st = new VillageState();
            st.id = parsed;
            st.reputation = bag.GetFloat("r." + id, 0f);
            st.lastSim = bag.GetFloat("t." + id, (float)simSeconds);
            st.level = bag.GetInt("lv." + id, 0);
            st.pendingBuilds = bag.GetInt("pb." + id, 0);
            st.pendingDemolish = bag.GetInt("pd." + id, 0);
            st.grownCount = bag.GetInt("gc." + id, 0);
            st.grownData = bag.GetString("gn." + id, "");
            st.satisfaction = bag.GetFloat("sa." + id, 55f);
            st.progress = bag.GetFloat("pg." + id, 0f);
            st.decline = bag.GetFloat("dc." + id, 0f);

            string goodList = bag.GetString("g." + id, "");

            if (!string.IsNullOrEmpty(goodList))
            {
                foreach (string good in goodList.Split(','))
                    st.stock[good] = bag.GetFloat("s." + id + "." + good, 0f);
            }

            states[parsed] = st;
        }
    }

    // ---------- Anzeige zum Testen ----------

    GUIStyle hudStyle;
    int hudStyleSize;

    void OnGUI()
    {
        if (!showHud || world == null || !world.IsReady || world.player == null)
            return;

        // Das naechste Dorf in Reichweite suchen.
        Vector3 pp = world.player.position;
        VillagePlan near = null;
        float best = float.MaxValue;

        foreach (VillagePlan p in known)
        {
            Vector3 d = p.center - pp;
            d.y = 0f;

            float dist = d.magnitude;

            if (dist < p.radius + 10f && dist < best)
            {
                best = dist;
                near = p;
            }
        }

        // Schriftgroesse folgt der Einstellung (GameSettings.TextScale).
        // Der Stil wird neu gebaut, sobald sich die Skalierung aendert.
        int wantedSize = GameSettings.FontSize(16);

        if (hudStyle == null || hudStyleSize != wantedSize)
        {
            hudStyle = new GUIStyle(GUI.skin.box);
            hudStyle.alignment = TextAnchor.UpperLeft;
            hudStyle.fontSize = wantedSize;
            hudStyle.wordWrap = false;
            hudStyle.richText = false;
            hudStyle.padding = new RectOffset(wantedSize / 2, wantedSize / 2, wantedSize / 3, wantedSize / 3);
            hudStyle.normal.textColor = Color.white;
            hudStyleSize = wantedSize;
        }

        string text = Loc.T("hud.money", PlayerWallet.Money.ToString("0.0"));

        if (near != null)
        {
            VillageState st = GetState(near);

            text = near.name + "   " + Loc.T("hud.reputation", st.reputation.ToString("0")) + "   " + text + "\n";
            text += Loc.T("hud.produces", GoodList(near.produces)) + "\n";
            text += Loc.T("hud.needs", GoodList(near.needs)) + "\n";

            foreach (KeyValuePair<string, float> g in st.stock)
                text += GoodName(g.Key) + ": " + g.Value.ToString("0") + " / " + stockCapacity.ToString("0") + "\n";
        }

        // Boxgroesse passend zum Text berechnen (statt fester 280 x 20 Pixel).
        Vector2 size = hudStyle.CalcSize(new GUIContent(text.TrimEnd('\n')));
        float boxW = Mathf.Min(size.x + 4f, Screen.width - 20f);
        float boxH = Mathf.Min(size.y + 4f, Screen.height - 20f);

        GUI.Box(new Rect(10f, Screen.height - boxH - 10f, boxW, boxH), text.TrimEnd('\n'), hudStyle);
    }

    // Ware in der gewaehlten Sprache ("good.<Name>"), sonst der Name selbst.
    static string GoodName(string good)
    {
        string key = "good." + good;
        return Loc.Has(key) ? Loc.T(key) : good;
    }

    static string GoodList(IEnumerable<string> goods)
    {
        List<string> names = new List<string>();

        foreach (string g in goods)
            names.Add(GoodName(g));

        return string.Join(", ", names.ToArray());
    }

    // =====================================================================
    //  Aufbau im Spiel
    // =====================================================================

    // Dorfteile, die gebaut werden wollen (werden pro Durchlauf nach Entfernung sortiert und gedrosselt gebaut).
    private struct PendingSpawn
    {
        public VillagePlan plan;
        public int index;
        public float dist;
    }

    private readonly List<PendingSpawn> pendingSpawns = new List<PendingSpawn>();

    void Update()
    {
        simSeconds += Time.deltaTime;

        if (world == null || !world.IsReady || Time.unscaledTime < nextTick)
            return;

        nextTick = Time.unscaledTime + 0.4f;

        if (world.player == null || !world.player.gameObject.activeInHierarchy)
            return;

        Vector3 pp = world.player.position;

        // Nur Doerfer in der Naehe beachten.
        for (int i = 0; i < known.Count; i++)
        {
            VillagePlan plan = known[i];

            Vector3 dc = plan.center - pp;
            dc.y = 0f;

            // Doerfer, deren Mine in Reichweite liegen koennte, rechnen ihre Wirtschaft (und finden ihr Vorkommen).
            if (dc.magnitude <= spawnRadius + plan.radius + mineSearchRadius)
                GetState(plan);

            if (dc.magnitude > spawnRadius + plan.radius + plan.extraRadius + despawnMargin + 20f)
            {
                if (spawnedParts.ContainsKey(plan.id))
                    DespawnAll(plan);

                continue;
            }

            UpdateVillage(plan, pp);
        }

        // Neue Dorfteile gedrosselt bauen: die naechsten zuerst. Alles auf einmal zu bauen (Haeuser, Strassen,
        // Prefabs) ergibt beim Erreichen eines Dorfes einen dicken Ruckler.
        if (pendingSpawns.Count > 0)
        {
            pendingSpawns.Sort((a, b) => a.dist.CompareTo(b.dist));

            System.Diagnostics.Stopwatch spawnWatch = System.Diagnostics.Stopwatch.StartNew();
            int built = 0;

            for (int i = 0; i < pendingSpawns.Count; i++)
            {
                PendingSpawn p = pendingSpawns[i];
                GameObject[] arr;

                if (!spawnedParts.TryGetValue(p.plan.id, out arr) || p.index >= arr.Length || arr[p.index] != null)
                    continue;

                arr[p.index] = SpawnPart(p.plan, p.plan.parts[p.index]);
                built++;

                if (built >= maxPartsPerTick || spawnWatch.Elapsed.TotalMilliseconds > maxSpawnMillisecondsPerTick)
                    break;
            }

            pendingSpawns.Clear();
        }

        // Doerfer in Reichweite planen (falls die Gegend noch nicht geladen wurde).
        EnsureRegionsIn(pp, pp, spawnRadius + maxVillageRadius + mineSearchRadius);
    }

    void UpdateVillage(VillagePlan plan, Vector3 playerPos)
    {
        ApplyGrown(plan);

        GameObject[] spawned;

        if (!spawnedParts.TryGetValue(plan.id, out spawned))
        {
            spawned = new GameObject[plan.parts.Count];
            spawnedParts[plan.id] = spawned;
        }
        else if (spawned.Length < plan.parts.Count)
        {
            // Neue Teile (Minen) sind dazugekommen.
            System.Array.Resize(ref spawned, plan.parts.Count);
            spawnedParts[plan.id] = spawned;
        }

        for (int i = 0; i < plan.parts.Count; i++)
        {
            VillagePart part = plan.parts[i];

            Vector3 d = part.pos - playerPos;
            d.y = 0f;
            float dist = d.magnitude;

            // Abgerissen: Darstellung entfernen.
            if (part.removed)
            {
                if (spawned[i] != null)
                {
                    Destroy(spawned[i]);
                    spawned[i] = null;
                }

                continue;
            }

            // Gewachsene Haeuser: Baustelle -> fertig, wenn die Bauzeit um ist.
            if (part.grown)
            {
                if (!part.built && simSeconds >= part.buildEnd)
                    part.built = true;

                // Falsche Darstellung (Haus <-> Baustelle) abreissen; sie wird gleich neu gebaut.
                if (spawned[i] != null && (spawned[i].GetComponent<LotMarker>() != null) == part.built)
                {
                    Destroy(spawned[i]);
                    spawned[i] = null;
                }
            }

            if (spawned[i] == null)
            {
                // Erst bauen, wenn der Boden darunter fertig ist.
                if (dist < spawnRadius && world.IsMeshedAround(part.pos, 1.5f))
                {
                    PendingSpawn ps;
                    ps.plan = plan;
                    ps.index = i;
                    ps.dist = dist;
                    pendingSpawns.Add(ps);
                }
            }
            else if (dist > spawnRadius + despawnMargin)
            {
                Destroy(spawned[i]);
                spawned[i] = null;
            }
        }

        ProcessGrowth(plan);
    }

    void DespawnAll(VillagePlan plan)
    {
        GameObject[] spawned;

        if (spawnedParts.TryGetValue(plan.id, out spawned))
        {
            for (int i = 0; i < spawned.Length; i++)
            {
                if (spawned[i] != null)
                    Destroy(spawned[i]);
            }
        }

        spawnedParts.Remove(plan.id);

        GameObject root;

        if (roots.TryGetValue(plan.id, out root))
        {
            if (root != null)
                Destroy(root);

            roots.Remove(plan.id);
        }
    }

    // Wurzelobjekt des Dorfes (mit VillageInfo) - entsteht beim ersten gebauten Teil.
    GameObject GetRoot(VillagePlan plan)
    {
        GameObject root;

        if (roots.TryGetValue(plan.id, out root) && root != null)
            return root;

        root = new GameObject("Village_" + plan.name);
        root.transform.SetParent(transform, false);
        root.transform.position = plan.center;

        VillageInfo info = root.AddComponent<VillageInfo>();
        info.plan = plan;

        // Dekoration (Laternen, Zaeune ...)
        if (decorEnabled)
        {
            VillageDecor decor = root.AddComponent<VillageDecor>();
            decor.SetLampLights(lampLights, lampLightRange, lampLightIntensity, lampLightColor, lampLightDistance);
            decor.Setup(plan, prefabYawOffset, streetWidth, decorDensity);
        }

        // Bewohner mit Tagesablauf (leben nur, solange das Dorf aufgebaut ist).
        if (residentsEnabled && maxResidentsPerVillage > 0)
        {
            VillageResidents residents = root.AddComponent<VillageResidents>();
            residents.Setup(plan, prefabYawOffset, maxResidentsPerVillage, residentWalkSpeed);
        }

        roots[plan.id] = root;

        return root;
    }

    GameObject SpawnPart(VillagePlan plan, VillagePart part)
    {
        GameObject root = GetRoot(plan);

        // Der Boden wurde auf "level - FlattenSink" eingeebnet; ein paar cm tiefer stehen,
        // damit zwischen Gebaeude und Boden kein Spalt bleibt.
        Vector3 pos = new Vector3(part.pos.x, plan.level - VoxelWorld.FlattenSink - 0.03f, part.pos.z);

        // Minen stehen irgendwo draussen: eigene Hoehe, Boden darunter wird eingeebnet.
        if (part.type == PartMine || part.ownHeight)
        {
            pos.y = part.pos.y - VoxelWorld.FlattenSink - 0.03f;

            // Einmal einebnen (die Operation bleibt im Gelaende gespeichert). Der Bahnsteig liegt auf dem Gleisbett.
            if (!part.groundPrepared && part.type != PartPlatform)
            {
                part.groundPrepared = true;
                world.FlattenArea(new Vector3(part.pos.x, part.pos.y, part.pos.z), part.size * 0.5f, part.yaw, part.pos.y, 2f);
            }
        }

        GameObject go;

        if (part.type == PartStreet)
            go = BuildStreet(part);
        else if (part.type == PartSign)
            go = BuildSign(plan);
        else if (part.type == PartBoard)
            go = StationBoard.Create(plan.id, plan.name);
        else if (part.type == PartPlatform)
            go = BuildPlatform(part, plan);
        else if (part.type == PartRailBed)
            go = new GameObject("RailBed");
        else if (part.type == PartMine)
            go = BuildMine(plan, part);
        else if (part.grown && !part.built)
            go = BuildLot(part);
        else
            go = BuildBuilding(part);

        bool isLot = go.GetComponent<LotMarker>() != null;

        go.transform.SetParent(root.transform, true);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, part.yaw + (part.type >= 0 && !isLot ? prefabYawOffset : 0f), 0f);

        // Haelt den Boden unter dem Objekt geladen, solange es steht.
        VoxelWorld.AddAnchor(go.transform, 1);

        // Stromanschluss (Anschlusskasten + Auftraege), nur an passenden Gebaeuden.
        if (part.type >= 0 && !isLot)
            HouseConnection.Attach(go, plan, part);

        return go;
    }

    // Baustelle: Pfloecke mit Schnur, Fundament und ein Rohbau, der waehrend der Bauzeit nach oben waechst (siehe LotMarker).
    GameObject BuildLot(VillagePart part)
    {
        GameObject root = new GameObject("Baustelle");
        LotMarker marker = root.AddComponent<LotMarker>();

        float hx = part.size.x * 0.5f - 0.4f;
        float hz = part.size.y * 0.5f - 0.4f;
        Color wood = new Color(0.45f, 0.32f, 0.2f);
        Color rope = new Color(0.85f, 0.8f, 0.65f);

        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sz = -1; sz <= 1; sz += 2)
                LotPart(root, "Pfahl", new Vector3(sx * hx, 0.55f, sz * hz), new Vector3(0.12f, 1.1f, 0.12f), wood);
        }

        LotPart(root, "Schnur", new Vector3(0f, 0.9f, hz), new Vector3(hx * 2f, 0.03f, 0.03f), rope);
        LotPart(root, "Schnur", new Vector3(0f, 0.9f, -hz), new Vector3(hx * 2f, 0.03f, 0.03f), rope);
        LotPart(root, "Schnur", new Vector3(hx, 0.9f, 0f), new Vector3(0.03f, 0.03f, hz * 2f), rope);
        LotPart(root, "Schnur", new Vector3(-hx, 0.9f, 0f), new Vector3(0.03f, 0.03f, hz * 2f), rope);
        LotPart(root, "Schild", new Vector3(0f, 1.3f, hz), new Vector3(0.7f, 0.4f, 0.05f), new Color(0.85f, 0.85f, 0.8f));

        // Baumaterial (Bretterstapel) neben dem Rohbau.
        LotPart(root, "Bretter", new Vector3(hx - 0.8f, 0.2f, -hz + 0.8f), new Vector3(1.4f, 0.4f, 0.6f), new Color(0.6f, 0.45f, 0.28f));

        // Fundament und Rohbau (waechst mit dem Baufortschritt).
        LotPart(root, "Fundament", new Vector3(0f, 0.08f, 0f), new Vector3(part.size.x * 0.85f, 0.16f, part.size.y * 0.85f), new Color(0.5f, 0.5f, 0.5f));

        float fullHeight = part.type >= 0 && part.type < buildingTypes.Count ? Mathf.Max(2f, buildingTypes[part.type].fallbackHeight) : 4f;
        GameObject shell = GameObject.CreatePrimitive(PrimitiveType.Cube);
        shell.name = "Rohbau";
        Destroy(shell.GetComponent<Collider>());
        shell.transform.SetParent(root.transform, false);
        SetColor(shell, new Color(0.72f, 0.66f, 0.55f));

        marker.Setup(this, part, shell.transform, fullHeight);
        return root;
    }

    void LotPart(GameObject parent, string partName, Vector3 pos, Vector3 scale, Color color)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = partName;
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(parent.transform, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        SetColor(g, color);
    }

    // Verladestation: eigenes Prefab oder Platzhalter (baut MineStation selbst). Das Skript MineStation wird bei Bedarf ergaenzt.
    GameObject BuildMine(VillagePlan plan, VillagePart part)
    {
        GameObject go;

        if (mineStationPrefab != null)
        {
            go = Instantiate(mineStationPrefab);
            go.name = "MineStation";
        }
        else
        {
            go = new GameObject("MineStation");
        }

        MineStation station = go.GetComponent<MineStation>();

        if (station == null)
            station = go.AddComponent<MineStation>();

        station.Setup(plan, part.good, mineStationPrefab == null, part.size);
        return go;
    }

    GameObject BuildBuilding(VillagePart part)
    {
        VillageBuildingType type = buildingTypes[part.type];

        if (type.prefabs != null && type.prefabs.Length > 0)
        {
            GameObject prefab = type.prefabs[Mathf.Abs(part.variant) % type.prefabs.Length];

            if (prefab != null)
            {
                GameObject instance = Instantiate(prefab);
                instance.name = type.name;
                return instance;
            }
        }

        // Haus aus dem Haus-Editor (Bauplan)
        GameObject fromPlan = BuildFromBlueprint(type, part);

        if (fromPlan != null)
            return fromPlan;

        // Platzhalter: Quader mit etwas ueberstehendem Dach.
        GameObject root = new GameObject(type.name);

        float w = type.footprint.x;
        float d = type.footprint.y;
        float h = type.fallbackHeight;

        if (type.fallbackRound || IsLegacyWell(type))
        {
            GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            shaft.transform.SetParent(root.transform, false);
            shaft.transform.localScale = new Vector3(w * 0.8f, h * 0.5f, d * 0.8f);
            shaft.transform.localPosition = new Vector3(0f, h * 0.5f, 0f);
            SetColor(shaft, type.fallbackColor);
            return root;
        }

        if (BuildSpecial(root, type))
            return root;

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Body";
        body.transform.SetParent(root.transform, false);
        body.transform.localScale = new Vector3(w, h, d);
        body.transform.localPosition = new Vector3(0f, h * 0.5f, 0f);
        SetColor(body, type.fallbackColor);

        GameObject roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
        roof.name = "Roof";
        roof.transform.SetParent(root.transform, false);
        roof.transform.localScale = new Vector3(w + 0.8f, 0.35f, d + 0.8f);
        roof.transform.localPosition = new Vector3(0f, h + 0.17f, 0f);
        SetColor(roof, type.fallbackColor * 0.55f);

        return root;
    }

    // ---------- Platzhalter der Zusatz-Gebaeude (erkennbare Silhouetten aus einfachen Formen) ----------

    GameObject Block(Transform parent, string name, PrimitiveType shape, Vector3 pos, Vector3 scale, Color color)
    {
        GameObject g = GameObject.CreatePrimitive(shape);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        SetColor(g, color);
        return g;
    }

    // Grundform: Koerper mit Dach (wie der normale Platzhalter). Gibt die Hoehe der Dachkante zurueck.
    void BodyAndRoof(Transform root, VillageBuildingType t, Color wall, Color roof, float height)
    {
        float w = t.footprint.x, d = t.footprint.y;

        Block(root, "Body", PrimitiveType.Cube, new Vector3(0f, height * 0.5f, 0f), new Vector3(w, height, d), wall);
        Block(root, "Roof", PrimitiveType.Cube, new Vector3(0f, height + 0.17f, 0f), new Vector3(w + 0.8f, 0.35f, d + 0.8f), roof);
    }

    // Baut ein besonderes Aussehen fuer die Zusatz-Typen. false = normaler Platzhalter.
    bool BuildSpecial(GameObject rootObj, VillageBuildingType t)
    {
        Transform r = rootObj.transform;
        float w = t.footprint.x, d = t.footprint.y, h = t.fallbackHeight;
        Color brick = new Color(0.55f, 0.28f, 0.22f);
        Color dark = new Color(0.22f, 0.20f, 0.20f);
        Color wood = new Color(0.45f, 0.32f, 0.20f);

        switch (t.name)
        {
            case "Bakery":
                BodyAndRoof(r, t, t.fallbackColor, new Color(0.55f, 0.25f, 0.18f), h);
                Block(r, "Chimney", PrimitiveType.Cube, new Vector3(w * 0.28f, h + 1.0f, -d * 0.2f), new Vector3(0.8f, 2.0f, 0.8f), brick);
                Block(r, "Awning", PrimitiveType.Cube, new Vector3(0f, h * 0.62f, d * 0.5f + 0.7f), new Vector3(w * 0.6f, 0.1f, 1.4f), new Color(0.85f, 0.45f, 0.20f));
                Block(r, "Table", PrimitiveType.Cube, new Vector3(w * 0.25f, 0.5f, d * 0.5f + 0.8f), new Vector3(1.4f, 1.0f, 0.6f), wood);
                return true;

            case "Inn":
                BodyAndRoof(r, t, t.fallbackColor, new Color(0.30f, 0.20f, 0.16f), h);
                Block(r, "Upper", PrimitiveType.Cube, new Vector3(0f, h + 1.1f, -d * 0.1f), new Vector3(w * 0.7f, 2.2f, d * 0.6f), t.fallbackColor * 0.95f);
                Block(r, "UpperRoof", PrimitiveType.Cube, new Vector3(0f, h + 2.4f, -d * 0.1f), new Vector3(w * 0.7f + 0.6f, 0.3f, d * 0.6f + 0.6f), new Color(0.30f, 0.20f, 0.16f));
                Block(r, "Chimney", PrimitiveType.Cube, new Vector3(-w * 0.32f, h + 1.4f, -d * 0.25f), new Vector3(0.9f, 2.6f, 0.9f), brick);
                // Wirtshausschild an einem Arm
                Block(r, "SignPost", PrimitiveType.Cube, new Vector3(w * 0.5f + 0.1f, h * 0.7f, d * 0.5f - 0.3f), new Vector3(0.12f, 0.12f, 1.4f), dark);
                Block(r, "SignBoard", PrimitiveType.Cube, new Vector3(w * 0.5f + 0.1f, h * 0.7f - 0.45f, d * 0.5f + 0.2f), new Vector3(0.1f, 0.7f, 0.9f), new Color(0.80f, 0.62f, 0.25f));
                return true;

            case "Smithy":
                // Offene Werkstatt: Rueckwand, zwei Seitenwaende, Dach auf Pfosten
                Block(r, "BackWall", PrimitiveType.Cube, new Vector3(0f, h * 0.5f, -d * 0.5f + 0.2f), new Vector3(w, h, 0.4f), t.fallbackColor);
                Block(r, "SideL", PrimitiveType.Cube, new Vector3(-w * 0.5f + 0.2f, h * 0.5f, 0f), new Vector3(0.4f, h, d), t.fallbackColor);
                Block(r, "SideR", PrimitiveType.Cube, new Vector3(w * 0.5f - 0.2f, h * 0.5f, 0f), new Vector3(0.4f, h, d * 0.5f), t.fallbackColor);
                Block(r, "Roof", PrimitiveType.Cube, new Vector3(0f, h + 0.17f, 0f), new Vector3(w + 0.8f, 0.35f, d + 0.8f), dark);
                Block(r, "Forge", PrimitiveType.Cube, new Vector3(-w * 0.2f, 0.6f, -d * 0.25f), new Vector3(1.8f, 1.2f, 1.4f), brick);
                Block(r, "Chimney", PrimitiveType.Cube, new Vector3(-w * 0.2f, h + 1.2f, -d * 0.35f), new Vector3(0.9f, 3.2f, 0.9f), brick);
                Block(r, "Anvil", PrimitiveType.Cube, new Vector3(w * 0.15f, 0.45f, 0f), new Vector3(0.5f, 0.9f, 0.9f), dark);
                Block(r, "CoalPile", PrimitiveType.Sphere, new Vector3(w * 0.3f, 0.3f, -d * 0.3f), new Vector3(1.4f, 0.8f, 1.2f), new Color(0.08f, 0.08f, 0.09f));
                return true;

            case "Chapel":
                BodyAndRoof(r, t, t.fallbackColor, new Color(0.35f, 0.24f, 0.22f), h);
                // Turm an der Vorderseite mit abgestuftem Dach und Kreuz
                Block(r, "Tower", PrimitiveType.Cube, new Vector3(0f, h * 0.5f + 2.5f, d * 0.5f - 1.6f), new Vector3(3.2f, h + 5f, 3.2f), t.fallbackColor);
                Block(r, "Spire1", PrimitiveType.Cube, new Vector3(0f, h + 5.6f, d * 0.5f - 1.6f), new Vector3(2.6f, 1.4f, 2.6f), new Color(0.35f, 0.24f, 0.22f));
                Block(r, "Spire2", PrimitiveType.Cube, new Vector3(0f, h + 6.9f, d * 0.5f - 1.6f), new Vector3(1.6f, 1.4f, 1.6f), new Color(0.35f, 0.24f, 0.22f));
                Block(r, "Spire3", PrimitiveType.Cube, new Vector3(0f, h + 8.0f, d * 0.5f - 1.6f), new Vector3(0.7f, 1.2f, 0.7f), new Color(0.35f, 0.24f, 0.22f));
                Block(r, "CrossV", PrimitiveType.Cube, new Vector3(0f, h + 9.1f, d * 0.5f - 1.6f), new Vector3(0.12f, 1.1f, 0.12f), dark);
                Block(r, "CrossH", PrimitiveType.Cube, new Vector3(0f, h + 9.3f, d * 0.5f - 1.6f), new Vector3(0.7f, 0.12f, 0.12f), dark);
                Block(r, "Door", PrimitiveType.Cube, new Vector3(0f, 1.2f, d * 0.5f + 0.02f), new Vector3(1.6f, 2.4f, 0.1f), wood);
                return true;

            case "PostOffice":
                BodyAndRoof(r, t, t.fallbackColor, new Color(0.40f, 0.30f, 0.22f), h);
                Block(r, "Mailbox", PrimitiveType.Cube, new Vector3(w * 0.5f + 0.5f, 0.6f, d * 0.5f), new Vector3(0.5f, 1.2f, 0.5f), new Color(0.75f, 0.15f, 0.12f));
                Block(r, "SignBoard", PrimitiveType.Cube, new Vector3(0f, h * 0.8f, d * 0.5f + 0.1f), new Vector3(w * 0.5f, 0.6f, 0.1f), new Color(0.15f, 0.20f, 0.45f));
                return true;

            case "FireStation":
                BodyAndRoof(r, t, t.fallbackColor, dark, h);
                Block(r, "DoorL", PrimitiveType.Cube, new Vector3(-w * 0.2f, h * 0.38f, d * 0.5f + 0.02f), new Vector3(w * 0.34f, h * 0.76f, 0.1f), new Color(0.85f, 0.85f, 0.82f));
                Block(r, "DoorR", PrimitiveType.Cube, new Vector3(w * 0.2f, h * 0.38f, d * 0.5f + 0.02f), new Vector3(w * 0.34f, h * 0.76f, 0.1f), new Color(0.85f, 0.85f, 0.82f));
                Block(r, "HoseTower", PrimitiveType.Cube, new Vector3(w * 0.38f, h * 0.5f + 2.2f, -d * 0.3f), new Vector3(2.0f, h + 4.4f, 2.0f), t.fallbackColor * 0.9f);
                Block(r, "TowerCap", PrimitiveType.Cube, new Vector3(w * 0.38f, h + 4.5f, -d * 0.3f), new Vector3(2.6f, 0.3f, 2.6f), dark);
                return true;

            case "Sawmill":
                // Offene Halle auf Pfosten, Saegetisch und Stammstapel
                Block(r, "Roof", PrimitiveType.Cube, new Vector3(0f, h + 0.17f, 0f), new Vector3(w + 0.8f, 0.35f, d + 0.8f), new Color(0.30f, 0.25f, 0.22f));
                for (int ix = -1; ix <= 1; ix += 2)
                {
                    for (int iz = -1; iz <= 1; iz += 2)
                        Block(r, "Post", PrimitiveType.Cube, new Vector3(ix * (w * 0.5f - 0.3f), h * 0.5f, iz * (d * 0.5f - 0.3f)), new Vector3(0.4f, h, 0.4f), wood);
                }
                Block(r, "BackWall", PrimitiveType.Cube, new Vector3(0f, h * 0.45f, -d * 0.5f + 0.2f), new Vector3(w, h * 0.9f, 0.3f), wood * 1.1f);
                Block(r, "SawTable", PrimitiveType.Cube, new Vector3(0f, 0.6f, 0f), new Vector3(w * 0.6f, 1.2f, 1.2f), new Color(0.50f, 0.50f, 0.50f));
                Block(r, "Blade", PrimitiveType.Cylinder, new Vector3(0f, 1.6f, 0f), new Vector3(1.6f, 0.03f, 1.6f), new Color(0.75f, 0.75f, 0.78f)).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                for (int k = 0; k < 3; k++)
                {
                    GameObject log = Block(r, "Log", PrimitiveType.Cylinder, new Vector3(-w * 0.5f + 1.2f + k * 0.0f, 0.4f + k * 0.7f, d * 0.5f + 0.9f), new Vector3(0.7f, w * 0.35f, 0.7f), new Color(0.50f, 0.36f, 0.22f));
                    log.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                }
                return true;

            case "Windmill":
                // Runder Turm (unten breiter). Oben sitzt ein drehbarer Kopf (Kappe + Welle + Fluegel), der dem Wind folgt (WindmillWind).
                Block(r, "TowerLow", PrimitiveType.Cylinder, new Vector3(0f, h * 0.3f, 0f), new Vector3(w * 0.85f, h * 0.3f, w * 0.85f), t.fallbackColor);
                Block(r, "TowerHigh", PrimitiveType.Cylinder, new Vector3(0f, h * 0.8f, 0f), new Vector3(w * 0.62f, h * 0.2f, w * 0.62f), t.fallbackColor);

                GameObject head = new GameObject("Head");
                head.transform.SetParent(r, false);
                head.transform.localPosition = new Vector3(0f, h, 0f);

                Block(head.transform, "Cap", PrimitiveType.Cube, new Vector3(0f, 0.3f, 0f), new Vector3(w * 0.75f, 0.9f, w * 0.75f), new Color(0.35f, 0.25f, 0.20f));
                Block(head.transform, "Shaft", PrimitiveType.Cube, new Vector3(0f, -0.1f, w * 0.38f), new Vector3(0.35f, 0.35f, w * 0.55f), dark);

                GameObject rotor = new GameObject("Rotor");
                rotor.transform.SetParent(head.transform, false);
                rotor.transform.localPosition = new Vector3(0f, -0.1f, w * 0.66f);

                Block(rotor.transform, "BladeV", PrimitiveType.Cube, Vector3.zero, new Vector3(0.35f, 7.0f, 0.12f), new Color(0.80f, 0.75f, 0.65f));
                Block(rotor.transform, "BladeH", PrimitiveType.Cube, Vector3.zero, new Vector3(7.0f, 0.35f, 0.12f), new Color(0.80f, 0.75f, 0.65f));
                Block(rotor.transform, "Hub", PrimitiveType.Sphere, Vector3.zero, new Vector3(0.6f, 0.6f, 0.6f), dark);

                // Die Fluegel sind nur Optik (kein Hindernis).
                foreach (Collider c in rotor.GetComponentsInChildren<Collider>())
                    Destroy(c);

                // Antrieb fuer das Wellennetz: Wellen-Port am Fuss des Turms (der Spieler kann dort Wellen anschliessen).
                ShaftWindmill drive = rootObj.AddComponent<ShaftWindmill>();

                // Der Port muss VOR der Turmwand liegen, sonst verdeckt die Wand ihn beim Anzielen: Turmradius + 0,7 m.
                drive.PlacePort(new Vector3(0f, 1.1f, w * 0.85f * 0.5f + 0.7f));

                WindmillWind wind = head.AddComponent<WindmillWind>();
                wind.rotor = rotor.transform;
                wind.shaftLink = drive;
                return true;
        }

        return false;
    }

    // Bahnsteig (Platzhalter): niedrige Kante aus hellem Beton, Oberflaeche etwas ueber dem Boden.
    GameObject BuildPlatform(VillagePart part, VillagePlan plan = null)
    {
        GameObject holder = new GameObject("Platform");

        GameObject slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
        slab.name = "Slab";
        slab.transform.SetParent(holder.transform, false);
        slab.transform.localScale = new Vector3(part.size.x, 0.4f, part.size.y);
        slab.transform.localPosition = new Vector3(0f, 0.2f, 0f);
        SetColor(slab, new Color(0.62f, 0.62f, 0.60f));

        // Ein kleines Dach ueber der Mitte, damit man den Bahnsteig von weitem erkennt.
        GameObject roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
        roof.name = "Roof";
        roof.transform.SetParent(holder.transform, false);
        roof.transform.localScale = new Vector3(Mathf.Min(10f, part.size.x * 0.5f), 0.15f, part.size.y - 0.4f);
        roof.transform.localPosition = new Vector3(0f, 2.9f, 0f);
        SetColor(roof, new Color(0.35f, 0.25f, 0.2f));

        for (int i = -1; i <= 1; i += 2)
        {
            GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cube);
            post.name = "Post";
            post.transform.SetParent(holder.transform, false);
            post.transform.localScale = new Vector3(0.15f, 2.5f, 0.15f);
            post.transform.localPosition = new Vector3(i * roof.transform.localScale.x * 0.45f, 1.65f, 0f);
            SetColor(post, new Color(0.25f, 0.25f, 0.27f));
        }

        // Wartende Fahrgaeste und Ein-/Aussteigen: dieser Bahnsteig ist zugleich die Haltestelle fuer Personenwagen.
        PassengerStop stop = holder.AddComponent<PassengerStop>();
        stop.stopName = plan != null ? plan.name : "Haltestelle";
        stop.buildVisual = false;                 // Platte und Dach baut das Dorfsystem selbst
        stop.lengthAlongX = true;
        stop.platformLength = part.size.x;
        stop.platformWidth = part.size.y;
        stop.platformHeight = 0.4f;

        // Richtung zum Gleis (Welt) in den Raum des Bahnsteigs umrechnen (er wird um part.yaw gedreht).
        Vector3 dir = part.trackDir;

        if (dir.sqrMagnitude > 0.0001f)
        {
            Vector3 local = Quaternion.Inverse(Quaternion.Euler(0f, part.yaw, 0f)) * dir;
            local.y = 0f;
            stop.trackLocalDir = local.normalized;
        }

        return holder;
    }

    GameObject BuildStreet(VillagePart part)
    {
        // Mit aufgemalten Strassen (siehe "Boden") gibt es keine Platten mehr; das Teil bleibt als leeres Objekt (fuer den Plan).
        if (paintGround && !streetPlates && !part.grown)
            return new GameObject("StreetPart");

        // Flache Platte knapp ueber dem Boden (begehbar).
        GameObject s = GameObject.CreatePrimitive(PrimitiveType.Cube);
        s.name = "Street";
        s.transform.localScale = new Vector3(part.size.x, 0.3f, part.size.y);

        SetColor(s, streetColor);

        // Die Platte soll mit ihrer Oberkante knapp ueber dem Boden liegen.
        GameObject holder = new GameObject("StreetPart");
        s.transform.SetParent(holder.transform, false);
        s.transform.localPosition = new Vector3(0f, -0.10f, 0f);

        return holder;
    }

    GameObject BuildSign(VillagePlan plan)
    {
        GameObject root = new GameObject("Sign");

        GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pole.transform.SetParent(root.transform, false);
        pole.transform.localScale = new Vector3(0.15f, 2.2f, 0.15f);
        pole.transform.localPosition = new Vector3(0f, 1.1f, 0f);
        SetColor(pole, new Color(0.35f, 0.25f, 0.15f));

        GameObject board = GameObject.CreatePrimitive(PrimitiveType.Cube);
        board.transform.SetParent(root.transform, false);
        board.transform.localScale = new Vector3(0.1f, 0.6f, 2.0f);
        board.transform.localPosition = new Vector3(0f, 1.9f, 0f);
        SetColor(board, new Color(0.5f, 0.38f, 0.22f));

        // Beschriftung auf beiden Seiten.
        // Der Text der Seite +X schaut nach +X (Drehung -90), der der Seite -X nach -X (Drehung +90).
        GameObject front = AddText(root.transform, plan.name, new Vector3(0.07f, 1.9f, 0f), -90f);
        GameObject back = AddText(root.transform, plan.name, new Vector3(-0.07f, 1.9f, 0f), 90f);

        // Zeigt immer nur die Seite, die man gerade sieht (sonst ueberlagern sich beide Texte).
        VillageSign sign = root.AddComponent<VillageSign>();
        sign.front = front;
        sign.back = back;

        return root;
    }

    GameObject AddText(Transform parent, string text, Vector3 localPos, float yaw)
    {
        GameObject t = new GameObject("Text");
        t.transform.SetParent(parent, false);
        t.transform.localPosition = localPos;
        t.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);

        TextMesh tm = t.AddComponent<TextMesh>();
        tm.text = text;
        tm.fontSize = 48;
        tm.characterSize = 0.045f;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = Color.white;
        tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        MeshRenderer mr = t.GetComponent<MeshRenderer>();

        if (mr != null && tm.font != null)
        {
            // Eigene Kopie des Schrift-Materials MIT Tiefentest: Sonst wird der Text immer ueber
            // alles gemalt, und die Rueckseite des Schildes schimmert durch (Spiegelschrift).
            if (textMaterial == null)
            {
                textMaterial = new Material(tm.font.material);
                textMaterial.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
            }

            mr.sharedMaterial = textMaterial;
        }

        return t;
    }

    void SetColor(GameObject go, Color color)
    {
        Renderer r = go.GetComponent<Renderer>();

        if (r == null)
            return;

        color.a = 1f;

        Material m;

        if (!materials.TryGetValue(color, out m))
        {
            if (fallbackMaterial != null)
            {
                m = new Material(fallbackMaterial);
            }
            else
            {
                Shader shader = Shader.Find("Standard");

                if (shader == null)
                    shader = Shader.Find("Sprites/Default");

                m = new Material(shader);
            }

            m.color = color;
            materials[color] = m;
        }

        r.sharedMaterial = m;
    }
}