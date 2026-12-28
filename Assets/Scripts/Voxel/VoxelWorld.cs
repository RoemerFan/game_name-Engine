using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Das glatte Gelaende (Surface Nets) - jetzt als STREAMING-Welt.
//
// So funktioniert es:
//  - Die Welt ist ein 3D-Gitter aus Punkten (Abstand "cellSize", z. B. 0,5 m).
//    Jeder Punkt hat einen DICHTEWERT: positiv = Erde/Stein, negativ = Luft.
//    Die Oberflaeche liegt dort, wo der Wert von positiv auf negativ wechselt.
//  - Aus diesen Werten wird ein glattes Mesh berechnet (Surface Nets).
//  - Jeder Punkt hat ausserdem ein Material (Gras, Erde, Stein, Kohle, Eisen).
//
// NEU (Streaming):
//  - Die Welt wird in SPALTEN (16 x 16 Zellen, volle Hoehe) zerlegt. Nur Spalten in der Naehe
//    des Spielers (und seiner Maschinen) existieren im Speicher. Alles andere wird bei Bedarf
//    aus dem Seed neu berechnet - die Welt kann also (fast) beliebig gross sein.
//  - Jede Spalte entsteht rein aus (Seed, Position): Gleicher Seed = gleiche Welt.
//  - Alles, was der Spieler veraendert (Graben, Einebnen, Boeschung), wird als Liste von
//    OPERATIONEN gemerkt (Op-Log). Wird eine Spalte neu erzeugt, spielt sie die Operationen,
//    die sie betreffen, einfach noch einmal ab. Gespeichert wird nur diese Liste.
//
// WICHTIG: Das Objekt mit diesem Skript NICHT drehen oder skalieren.
// Die Ecke (unten, links, hinten) der Welt liegt an seiner Position.
public class VoxelWorld : MonoBehaviour
{
    // Ein Chunk besteht aus 16 x 16 x 16 Zellen.
    public const int ChunkCells = 16;

    // 16 = 2^4: Damit laesst sich "durch 16 teilen" (auch bei negativen Zahlen) per Bitverschiebung rechnen.
    const int Shift = 4;
    const int Mask = 15;

    // Materialien, die ein eigenes Mesh-Teil (Submesh) bekommen: Gras ... Eisen.
    const int MaterialCount = 5;

    [Header("Groesse")]
    [Tooltip("Abstand der Gitterpunkte in Metern. Kleiner = feiner, aber deutlich teurer.")]
    public float cellSize = 0.5f;
    [Tooltip("Aus: Die Welt ist ein begrenztes Rechteck (Chunks X / Z unten). An: Die Welt ist unendlich gross, die Ecke der Welt ist dann der Startpunkt.")]
    public bool infiniteWorld = false;
    [Tooltip("Groesse der begrenzten Welt in Chunks (ein Chunk ist 16 Zellen gross, bei 0,5 m also 8 m). Mit Streaming sind auch 128 x 128 moeglich.")]
    public int chunksX = 12;
    [Tooltip("Hoehe der Welt in Chunks.")]
    public int chunksY = 4;
    public int chunksZ = 12;

    [Header("Gelaende")]
    public int seed = 12345;
    [Tooltip("Mittlere Hoehe der Oberflaeche ueber dem Weltboden (Meter).")]
    public float baseHeightMeters = 12f;
    [Tooltip("Wie stark die Huegel ausschlagen (Meter).")]
    public float hillHeightMeters = 3f;
    [Tooltip("Groesse der Huegel: kleiner = breitere Huegel.")]
    public float hillScale = 0.03f;
    [Header("Felsiges Gelaende (Stein statt Gras)")]
    [Tooltip("An: In felsigen Gebieten und auf manchen Bergspitzen ist die Oberflaeche aus Stein statt Gras (Gras/Baeume wachsen dort nicht).")]
    public bool rockyTerrain = true;
    [Tooltip("Groesse der Felsgebiete: kleiner = groessere Gebiete (Meter ca. 1 / Wert).")]
    public float rockScale = 0.0025f;
    [Range(0f, 1f)]
    [Tooltip("Wie viel Fels es insgesamt gibt (0 = keiner, 1 = sehr viel).")]
    public float rockAmount = 0.4f;
    [Tooltip("Erst ab dieser Hoehe (Meter ueber der Basishoehe) kann es Fels geben; darunter bleibt es Wiese/Tal.")]
    public float rockStartHeight = 5f;
    [Tooltip("Auf dieser Hoehenspanne (Meter) wird Fels nach oben hin immer wahrscheinlicher: Gipfel sind oefter felsig als Hangfuesse.")]
    public float rockHeightRange = 25f;
    [Range(0f, 0.6f)]
    [Tooltip("Wie stark die Hoehe Fels beguenstigt (0 = nur das Rauschen entscheidet, hoeher = Gipfel sind fast immer felsig).")]
    public float rockHeightInfluence = 0.22f;
    [Tooltip("An: Auch steile Haenge sind felsig (egal wie hoch). Das FarTerrain benutzt dieselbe Regel, Nah und Fern stimmen also ueberein.")]
    public bool rockOnSlopes = true;
    [Range(0.5f, 0.98f)]
    [Tooltip("Ab dieser Steilheit (Normale.y kleiner als der Wert) wird es felsig. 0.86 = ab ca. 30 Grad. Hoeher = schon flachere Haenge felsig.")]
    public float rockSlopeNormalY = 0.86f;
    [Tooltip("Abstand (Meter), ueber den die Steilheit gemessen wird. Kleiner = auch kleine Kanten zaehlen, groesser = nur grosse Haenge.")]
    public float rockSlopeSample = 6f;

    [Header("Gelaende-Abwechslung (Ebenen, Huegel, Taeler)")]
    [Tooltip("Macht ALLE Huegel groesser/breiter, ohne dass sie hoeher werden (1 = wie 'Hill Scale', 5 = fuenfmal so breit). " +
             "Zum Vergroessern der Huegel hier drehen; fuer hoehere Huegel zusaetzlich 'Hill Height Meters' erhoehen.")]
    [Range(0.5f, 20f)] public float hillSizeMultiplier = 1f;
    [Tooltip("Macht die Regionen (Ebene / Huegelland / Hochland) UND die Taeler groesser (1 = wie unten, 5 = fuenfmal so gross). " +
             "Sinnvoll ist: Regionen etwa so gross wie die halbe Welt oder kleiner, sonst sieht man nur eine Sorte Gelaende.")]
    [Range(0.5f, 20f)] public float landscapeSizeMultiplier = 1f;
    [Tooltip("Groesse der Regionen: kleiner = groessere Gebiete, in denen es eben oder huegelig ist (Perlin-Frequenz).")]
    public float regionScale = 0.004f;
    [Tooltip("Hoehe der Huegel in Ebenen-Regionen, als Anteil der normalen Huegelhoehe (0 = spiegelglatt, 1 = wie normal).")]
    [Range(0f, 1f)] public float plainsFactor = 0.15f;
    [Tooltip("Hoehe der Huegel in Berg-Regionen, als Vielfaches der normalen Huegelhoehe (1 = wie normal). Mit Hill Height Meters = 3 ergeben 4 etwa 12 m hohe Huegel. Die Weltenhoehe (Chunks Y) begrenzt das.")]
    [Range(1f, 8f)] public float bigHillFactor = 4f;
    [Tooltip("Wie viel der Welt Ebene ist, bzw. Berg-Region (0 bis 1: kleiner Wert = mehr Ebene, grosser Wert = mehr Berge).")]
    [Range(0.2f, 0.8f)] public float regionBalance = 0.5f;
    [Tooltip("Taeler: Groesse (Perlin-Frequenz). Kleiner = laengere, weiter auseinander liegende Taeler.")]
    public float valleyScale = 0.006f;
    [Tooltip("Breite der Talsohle samt Hang (0 = keine Taeler, 1 = sehr breit).")]
    [Range(0f, 1f)] public float valleyWidth = 0.22f;
    [Tooltip("Wie tief die Taeler einschneiden (Meter).")]
    public float valleyDepthMeters = 6f;
    [Tooltip("Wie eben der Talboden ist (0 = huegelig wie ueberall, 1 = glatt). Flache Talsohlen sind gute Orte fuer Doerfer und Gleise.")]
    [Range(0f, 1f)] public float valleyFloorFlatness = 0.8f;
    [Tooltip("Wie viel der Welt Taeler hat (0 = nirgends, 1 = ueberall).")]
    [Range(0f, 1f)] public float valleyAmount = 0.6f;

    [Tooltip("Hoehe der kleinen Unebenheiten (Meter), unabhaengig von der Huegelhoehe.")]
    public float detailMeters = 0.6f;
    [Tooltip("Groesse der kleinen Unebenheiten: kleiner = breiter.")]
    public float detailScale = 0.08f;

    [Header("Gelaende-Schichten")]
    [Tooltip("Dicke der Grasschicht (Meter).")]
    public float grassDepthMeters = 0.5f;
    [Tooltip("Tiefe, bis zu der Erde liegt, danach Stein (Meter).")]
    public float dirtDepthMeters = 1.5f;

    [Header("Hoehlen")]
    [Tooltip("Aus = keine Hoehlen. Spart beim Erzeugen des Gelaendes Rechenzeit (3 Rauschberechnungen pro " +
             "Punkt unter der Oberflaeche) und Gelaende-Mesh. Bereits gespeicherte Welten bleiben wie sie sind.")]
    public bool generateCaves = true;
    public float caveScale = 0.08f;
    [Tooltip("Hoeher = weniger Hoehlen (ca. 0.55 viele ... 0.7 kaum).")]
    public float caveThreshold = 0.62f;
    [Tooltip("So tief unter der Oberflaeche beginnen Hoehlen (Meter).")]
    public float caveMinDepthMeters = 2.5f;

    [Header("Vorkommen (Kohle, Eisen ...)")]
    [Tooltip("An: Erze entstehen als echte Vorkommen mit Groesse, Region und Floezen (siehe OreDeposits). " +
             "Aus: die alte Erzverteilung mit den Rausch-Werten darunter (Kohle / Eisen).")]
    public bool useDeposits = true;
    public DepositSettings deposits = new DepositSettings();

    [Header("Kohle (alte Verteilung, nur wenn 'Use Deposits' aus ist)")]
    public float coalScale = 0.2f;
    [Tooltip("Hoeher = weniger Kohle im Untergrund.")]
    public float coalThreshold = 0.64f;
    [Tooltip("Kohle an der Oberflaeche (ueber Tage).")]
    public float coalOutcropScale = 0.12f;
    public float coalOutcropThreshold = 0.7f;
    public float coalOutcropDepthMeters = 1.5f;

    [Header("Eisen (tief im Untergrund)")]
    public float ironScale = 0.25f;
    public float ironThreshold = 0.66f;
    public float ironMinDepthMeters = 4f;

    [Header("Darstellung")]
    [Tooltip("Optional: eigenes Material mit dem Shader 'Custom/VoxelTerrain'. Leer = wird automatisch erstellt.")]
    public Material worldMaterial;
    [Tooltip("Hier die Datei VoxelTerrain.shader hineinziehen. Nur so ist sicher, dass der Shader auch in einem fertigen Build (nicht nur im Editor) enthalten ist.")]
    public Shader terrainShader;
    [Tooltip("So viele Meter deckt eine Textur-Wiederholung ab.")]
    public float textureMeters = 1.5f;
    [Tooltip("Die Gras-Textur wird um diesen Faktor groeber aufgetragen (1 = wie die anderen Texturen). Groesser = weniger sichtbare Wiederholung. Wirkt auch im FarTerrain.")]
    [Range(1f, 8f)] public float grassTextureScale = 3f;
    [Tooltip("1 = sehr weiche Materialuebergaenge, hoeher = schaerfer.")]
    [Range(1f, 6f)]
    public float blendSharpness = 1.8f;
    [Tooltip("An: Das Gelaende wirft Schatten (Huegel beschatten Haeuser und Boden). Aus: deutlich schneller, weil die " +
             "vielen Gelaende-Stuecke nicht noch einmal fuer die Schatten gezeichnet werden. Gelaende empfaengt Schatten weiter.")]
    public bool terrainCastsShadows = true;

    [Header("Spieler")]
    [Tooltip("Der Spieler wird erst nach der Erzeugung aktiviert und auf die Oberflaeche gesetzt.")]
    public Transform player;
    public float spawnHeightOffset = 1.5f;
    [Tooltip("An: Der Startpunkt (und damit das Startdorf) liegt auf einem ebenen Platz mitten in einem Tal, in der Naehe des " +
             "Weltmittelpunkts. Aus: genau der Weltmittelpunkt (bzw. die Weltecke).")]
    public bool spawnInValley = true;
    [Tooltip("So weit (Meter) wird nach einem Tal gesucht. Findet sich keins, wird die talaehnlichste Stelle genommen.")]
    public float spawnSearchRadius = 2000f;
    [Range(0f, 1f)]
    [Tooltip("Wie tief im Tal der Startplatz liegen muss (0 = Talrand, 1 = Talmitte).")]
    public float spawnMinValley = 0.7f;
    [Tooltip("Hoechster Hoehenunterschied (Meter) auf dem Startplatz (80 x 80 m), damit das Dorf dort Platz hat.")]
    public float spawnMaxHeightRange = 3f;

    [Header("Streaming")]
    [Tooltip("So viele Chunks (rund um den Spieler) werden angezeigt. 10 Chunks = 80 m bei 0,5 m Zellen. Groesser = weitere Sicht, aber mehr Speicher/Rechenzeit. " +
             "Nach oben nicht begrenzt (sehr hohe Werte brauchen viel Speicher; Kamera 'Far Clipping Plane' muss mithalten). " +
             "Das Menue 'Grafik > Sichtweite' ueberschreibt diesen Wert beim Spielstart.")]
    [Min(2)]
    public int viewRadiusChunks = 10;
    [Tooltip("So viele Chunks rund um den Startpunkt muessen beim Laden der Welt fertig sein, bevor es losgeht.")]
    [Range(2, 10)]
    public int initialRadiusChunks = 4;
    [Tooltip("Um jede Maschine (und jeden Gegenstand) bleibt die Welt in diesem Radius (in Chunks) geladen, auch wenn der Spieler weit weg ist. Sonst wuerden sie durch den Boden fallen.")]
    public int anchorRadiusChunks = 2;

    [Header("Erzeugung")]
    [Tooltip("So viele Millisekunden pro Bild darf das Nachladen im Spiel rechnen.")]
    public float maxMillisecondsPerFrame = 8f;
    [Tooltip("Beim Laden der Welt / eines Spielstands darf es mehr sein.")]
    public float loadMillisecondsPerFrame = 30f;
    [Tooltip("Hoechstens so viele geaenderte Chunks werden pro Bild neu berechnet.")]
    public int rebuildChunksPerFrame = 8;
    [Tooltip("So viele Millisekunden pro Bild darf das Neuberechnen geaenderter Chunks (Graben, Bauen) rechnen. " +
             "Mindestens ein Chunk pro Bild wird immer fertig. Kleiner = gleichmaessigere Bildrate, aber Aenderungen " +
             "erscheinen minimal spaeter.")]
    public float rebuildMillisecondsPerFrame = 3f;

    [Header("Hintergrund-Berechnung (Threads)")]
    [Tooltip("An: Gelaende-Daten und Meshes neuer Spalten werden auf eigenen Prozessor-Kernen berechnet, der Hauptthread " +
             "uebernimmt nur noch die fertigen Ergebnisse (viel weniger Ruckler beim Nachladen). " +
             "Aus: alles wie frueher im Hauptthread. Besteht der Selbsttest beim Start nicht, schaltet sich das automatisch ab.")]
    public bool useWorkerThreads = true;
    [Tooltip("Anzahl Hintergrund-Threads. 0 = automatisch (Kerne minus 2, mindestens 1, hoechstens 6).")]
    public int workerThreads = 0;
    [Tooltip("So viele Millisekunden pro Bild darf der Hauptthread fertige Spalten/Meshes uebernehmen (beim Laden der Welt gilt " +
             "stattdessen 'Load Milliseconds Per Frame'). Mindestens eine Spalte und ein Chunk kommen pro Bild immer dran.")]
    public float applyMillisecondsPerFrame = 3f;

    // ----- Zustand -----
    public bool IsReady { get; private set; }
    public float Progress { get; private set; }
    public event System.Action WorldReady;

    // Anzahl Zellen pro Achse (bei einer unendlichen Welt ohne Bedeutung)
    public int CellsX { get { return chunksX * ChunkCells; } }
    public int CellsY { get { return chunksY * ChunkCells; } }
    public int CellsZ { get { return chunksZ * ChunkCells; } }

    // Anzahl Gitterpunkte in der Hoehe (eins mehr als Zellen)
    int PY { get { return CellsY + 1; } }

    // ---------- Datenstrukturen ----------

    // Ein Chunk: ein 16er-Wuerfel in einer Spalte, mit eigenem Mesh und Collider.
    class Chunk
    {
        public Column column;
        public int cx, cy, cz;
        public GameObject go;
        public Mesh mesh;
        public MeshFilter filter;
        public MeshCollider collider;
    }

    // Eine Spalte: 16 x 16 Punkte in X/Z, ueber die ganze Hoehe.
    // Die Punkte (x, z) = (cx*16 .. cx*16+15, cz*16 .. cz*16+15) gehoeren zu dieser Spalte.
    // Der Punkt am rechten/hinteren Rand gehoert schon zur Nachbarspalte.
    class Column
    {
        public int cx, cz;
        public float[] d;        // Dichte; Index = (lz * PY + y) * 16 + lx
        public byte[] m;         // Material, gleicher Index
        public Chunk[] chunks;   // null = noch kein Mesh
        public bool meshed;
        public int meshProgress; // Wie viele Chunks der Spalte schon ein Mesh haben (Meshen laeuft ueber mehrere Bilder)

        // Fuer die Hintergrund-Berechnung:
        public int gen;           // Zaehlt hoch, wenn die Meshes verworfen werden (alte Ergebnisse sind dann ungueltig)
        public int meshSubmitted; // Wie viele Chunk-Meshes schon in Auftrag gegeben wurden
        public int meshApplied;   // Wie viele davon schon fertig uebernommen wurden
        public int editStamp;     // Nummer der letzten Veraenderung (Graben/Bauen) in dieser Spalte
    }

    // Eine Gitterzelle, die die Oberflaeche schneidet.
    struct Cell
    {
        public bool valid;
        public Vector3 pos;       // Eckpunkt in Metern (relativ zum Chunk)
        public Vector3 normal;    // glatte Richtung der Flaeche
        public Vector4 weights;   // Anteil Gras, Erde, Stein, Kohle (Summe mit Eisen = 1)
        public float iron;        // Anteil Eisen
        public int vertex;        // Nummer im Mesh (-1 = noch nicht eingetragen)
    }

    // Eine Veraenderung der Welt (fuer das Op-Log).
    // Alle Koordinaten sind relativ zur Ecke der Welt (Position dieses Objekts), damit sich
    // gespeicherte Welten auch dann laden lassen, wenn das Objekt verschoben wurde.
    const byte OpDig = 1;        // Kugel graben:    c = Mitte, p0 = Radius
    const byte OpFlatten = 2;    // Einebnen:        c, half (schon vergroessert), yaw, p0 = Hoehe (mit Versenkung), p1 = Ueberblendung
    const byte OpRamp = 5;       // Rampe in die Grube: c = Mitte (x, z), c.y = Abstand vom Rampenanfang zur Mitte, half = (Reichweite von der Mitte, halbe Breite), yaw = Richtung, p0 = Hoehe am Anfang, p1 = Boeschung, p2 = Steigung
    const byte OpPit = 4;        // Tagebau-Grube:  c, half, yaw (Ellipse), p0 = Abbauhoehe (lokales Y), p1 = Boeschungsbreite
    const byte OpBackfill = 3;   // Boeschung:       c, half, yaw, p0 = Niveau, p1 = Reichweite, p2 = Steigung
    const byte OpPaint = 7;      // Oberflaeche bemalen (nur Generator): c = Mitte (c.y = Oberflaechenhoehe), half = Halbmasse, yaw, p0 = Material (BlockType), p1 = weicher Rand, p2 = Tiefe
    const byte OpPath = 6;       // Pfad-Stueck (nur Generator, wird nicht gespeichert): c = Mitte, half = (halbe Laenge, halbe Breite), yaw (lokale X-Achse = Pfadrichtung), p0 = Rillentiefe, p1 = weicher Rand

    struct Op
    {
        public byte type;
        public Vector3 c;
        public Vector2 half;
        public float yaw, p0, p1, p2;
    }

    // Kleinster Quader, der alle geaenderten Punkte enthaelt.
    struct PointBox
    {
        public bool any;
        public int minX, minY, minZ, maxX, maxY, maxZ;

        public void Add(int x, int y, int z)
        {
            if (!any)
            {
                any = true;
                minX = maxX = x;
                minY = maxY = y;
                minZ = maxZ = z;
                return;
            }

            if (x < minX) minX = x;
            if (y < minY) minY = y;
            if (z < minZ) minZ = z;
            if (x > maxX) maxX = x;
            if (y > maxY) maxY = y;
            if (z > maxZ) maxZ = z;
        }
    }

    // Ein Auftrag fuer das Nachladen: Spalte erzeugen oder Mesh bauen.
    struct Work
    {
        public int cx, cz;
        public bool mesh;
        public float prio;
    }

    // Was soll mit einer Spalte passieren? (Ergebnis der Abstandsrechnung)
    struct Wanted
    {
        public int cx, cz;
        public float dist;
        public bool load, mesh, keepData, keepMesh;
    }

    // Ein Punkt, um den die Welt kurzzeitig sicher geladen sein soll (z. B. beim Laden eines Spielstands).
    class Preload
    {
        public Vector3 pos;
        public float radius;
        public float expire;
    }

    // ---------- Speicher ----------

    readonly Dictionary<long, Column> columns = new Dictionary<long, Column>();
    readonly HashSet<Chunk> dirtyChunks = new HashSet<Chunk>();
    readonly List<Chunk> rebuildList = new List<Chunk>();

    // Alle Veraenderungen in der Reihenfolge, in der sie passiert sind.
    List<Op> ops = new List<Op>();

    // Zu jeder Spalte: Nummern der Operationen, die sie betreffen (auch wenn sie gerade nicht geladen ist).
    readonly Dictionary<long, List<int>> columnOps = new Dictionary<long, List<int>>();

    // GENERATOR-Operationen (z. B. eingeebnete Doerfer): Sie gehoeren zur Weltgenerierung, werden
    // NICHT gespeichert (beim Start aus dem Seed neu erzeugt) und vor den Spieler-Aenderungen abgespielt.
    readonly List<Op> genOps = new List<Op>();
    readonly Dictionary<long, List<int>> genColumnOps = new Dictionary<long, List<int>>();

    // Wird kurz VOR dem Erzeugen einer Spalte aufgerufen (Ecken der Spalte in Weltkoordinaten).
    // Hier koennen Generatoren (Doerfer) ihre Gelaende-Operationen anmelden.
    public event System.Action<Vector3, Vector3> ColumnGenerating;

    // Wird ausgeloest, wenn ein schon vorhandener Chunk neu berechnet wurde (Graben, Einebnen ...).
    // Gibt die Ecken (min, max) des Chunks in Weltkoordinaten an. Dient z. B. dazu, Pflanzen neu zu pruefen.
    public event System.Action<Vector3, Vector3> TerrainChanged;

    void NotifyTerrainChanged(Chunk c)
    {
        if (TerrainChanged == null)
            return;

        float size = ChunkCells * cellSize;
        Vector3 min = transform.position + new Vector3(c.cx * size, c.cy * size, c.cz * size);
        TerrainChanged(min, min + new Vector3(size, size, size));
    }

    float[] noiseOffsets = new float[32];

    // Vorkommen (Kohle, Eisen ...). Null = alte Erzverteilung.
    OreDeposits ore;
    readonly List<Deposit> columnDeposits = new List<Deposit>();

    // Die Vorkommen der Welt: fuer Dorf-Produktion, NPC-Fabriken, Karte ...
    public OreDeposits Ore { get { return ore; } }

    // Vorkommen im Umkreis (Meter) um eine Weltposition, nach Entfernung sortiert.
    // block = null: alle Arten. Gibt auch Vorkommen zurueck, deren Gelaende noch nicht geladen ist.
    public List<Deposit> FindDeposits(Vector3 worldPosition, float radius, BlockType? block)
    {
        if (ore == null)
            return new List<Deposit>();

        Vector3 l = worldPosition - transform.position;
        List<Deposit> found = ore.Query(l.x, l.z, radius, block);

        // In Weltkoordinaten umrechnen (die Mitte wird im Gelaende-System gefuehrt).
        for (int i = 0; i < found.Count; i++)
        {
            Deposit d = found[i];
            d.center += transform.position;
            found[i] = d;
        }

        return found;
    }

    // Zusammensetzung des Erzes im naechsten Vorkommen dieser Art (Text "Fe:96,Mn:1.5 ..."), gesucht im Umkreis
    // (Meter) um eine Weltposition. Leer, wenn dort keines liegt (dann gilt die Standard-Zusammensetzung).
    public string OreCompositionAt(Vector3 worldPosition, float radius, BlockType block)
    {
        if (ore == null)
            return "";

        Vector3 l = worldPosition - transform.position;
        List<Deposit> found = ore.Query(l.x, l.z, radius, block);
        return found.Count > 0 ? ore.CompositionOf(found[0]) : "";
    }

    // ---------- Tagebau (Abbau durch Doerfer) ----------

    // Letzte Abbauhoehe, fuer die die Grube ins Gelaende geschnitten wurde (pro Vorkommen).
    readonly Dictionary<long, float> lastPitCut = new Dictionary<long, float>();

    // Ein Dorf foerdert Material aus einem Vorkommen (volumeM3 Kubikmeter). Das Vorkommen muss von FindDeposits
    // stammen. Gibt zurueck, wie viel wirklich gefoerdert wurde (weniger, wenn nur noch wenig bis zur maximalen
    // Grubentiefe da ist). Das Vorkommen wird von oben abgetragen; die Grube im Gelaende wird in Stufen
    // ("Pit Step Meters") tiefer und ist auch in noch nicht geladenen Bereichen gespeichert.
    public float MineDeposit(Deposit deposit, float volumeM3, float rampYawDeg = float.NaN)
    {
        if (ore == null || !IsReady)
            return 0f;

        // Wie viel geht noch? (Alle Rechner kommen auf dieselbe Zahl, weil der Zustand gleich ist.)
        float taken = Mathf.Clamp(volumeM3, 0f, ore.Capacity(deposit.id, deposit.volumeM3, deposit.reachableM3));

        if (taken <= 0f)
            return 0f;

        // Mehrspieler: Nur der Host foerdert wirklich. Mitspieler rechnen mit derselben Menge, aendern aber
        // nichts selbst; die Grube kommt als Kommando vom Host (siehe ApplyMine).
        if (NetSync.IsClient)
            return taken;

        // Im Einzelspiel sofort, als Host fuer alle.
        NetSync.Submit(NetCommand.MineDeposit(deposit.id, deposit.center, (int)deposit.block, taken, rampYawDeg));

        return taken;
    }

    // Wird auf ALLEN Rechnern ausgefuehrt (Kommando MineDeposit): zieht die Menge vom Vorkommen ab und schneidet
    // bei Bedarf eine neue Stufe der Grube samt Rampe. centerWorld = Mitte des Vorkommens (Weltkoordinaten).
    public void ApplyMine(long id, Vector3 centerWorld, BlockType block, float volumeM3, float rampYawDeg)
    {
        if (ore == null || !IsReady)
            return;

        // Das Vorkommen (Anfangsmenge, erreichbare Menge) aus dem Seed holen.
        Vector3 o = transform.position;
        List<Deposit> before = ore.Query(centerWorld.x - o.x, centerWorld.z - o.z, 2f, block);
        int b = before.FindIndex(q => q.id == id);

        if (b < 0)
            return;

        ore.Mine(id, before[b].volumeM3, before[b].reachableM3, volumeM3);

        // Mit dem neuen Abbaustand erneut holen (Gelaende-Koordinaten).
        List<Deposit> found = ore.Query(centerWorld.x - o.x, centerWorld.z - o.z, 2f, block);
        int index = found.FindIndex(q => q.id == id);

        if (index < 0)
            return;

        Deposit cur = found[index];

        float last;

        if (!lastPitCut.TryGetValue(cur.id, out last))
            last = float.MaxValue;

        // Erst eine neue Stufe schneiden, wenn die Abbauhoehe weit genug gesunken ist.
        if (cur.cutY < last - Mathf.Max(0.1f, deposits.pitStepMeters) || (last == float.MaxValue && cur.cutY < cur.surfaceY))
        {
            lastPitCut[cur.id] = cur.cutY;
            CarvePit(cur, rampYawDeg);
        }
    }

    // Schneidet die Grube fuer den aktuellen Abbaustand ins Gelaende (Deposit in Gelaende-Koordinaten).
    void CarvePit(Deposit d, float rampYawDeg)
    {
        Vector2 half;
        float cutY;

        if (!OreDeposits.PitFootprint(d, out half, out cutY))
            return;

        float depth = Mathf.Max(0f, d.surfaceY - cutY);
        float blend = Mathf.Clamp(depth * 1.2f, 1.5f, 8f);

        Op op = new Op();
        op.type = OpPit;
        op.c = new Vector3(d.center.x, cutY, d.center.z);
        op.half = half + new Vector2(blend * 0.4f, blend * 0.4f);
        op.yaw = d.yawDeg;
        op.p0 = cutY;
        op.p1 = blend;

        Commit(op, null);

        // Zufahrtsrampe: wird mit jeder Stufe nachgearbeitet und verlaengert.
        if (deposits.rampMode == PitRampMode.Linear && depth > 0.3f)
        {
            // Standard: quer zur Hauptachse des Vorkommens.
            float rampYaw = float.IsNaN(rampYawDeg) ? d.yawDeg + 90f : rampYawDeg;

            // Abstand von der Mitte bis zum Rand der Grubensohle in Rampenrichtung (Ellipse).
            float phi = (rampYaw - d.yawDeg) * Mathf.Deg2Rad;
            float a = Mathf.Max(0.5f, half.x);
            float b = Mathf.Max(0.5f, half.y);
            float cx = Mathf.Cos(phi) / a;
            float sx = Mathf.Sin(phi) / b;
            float s0 = 1f / Mathf.Sqrt(cx * cx + sx * sx);

            float gradient = Mathf.Max(0.01f, deposits.rampGradientPercent * 0.01f);

            // Bis das Gelaende (mit Huegeln) erreicht ist.
            float length = (d.surfaceY + 4f - cutY) / gradient + blend;

            Op ramp = new Op();
            ramp.type = OpRamp;
            ramp.c = new Vector3(d.center.x, s0, d.center.z);
            ramp.half = new Vector2(s0 + length, Mathf.Max(1.5f, deposits.rampWidthMeters * 0.5f));
            ramp.yaw = rampYaw;
            ramp.p0 = cutY;
            ramp.p1 = blend;
            ramp.p2 = gradient;

            Commit(ramp, null);
        }
    }

    // Hilfsfunktion fuer die Vorkommen: Oberflaechenhoehe an einem Ort (Meter ueber der Weltecke).
    float SurfaceHeightAt(float mx, float mz)
    {
        float h, o;
        HeightAt(mx, mz, out h, out o);
        return h;
    }

    // Zum Testen: Rechtsklick auf die VoxelWorld-Komponente im Inspector (im Spiel) listet die Vorkommen
    // im Umkreis von 400 m um den Spieler in der Konsole auf.
    [ContextMenu("Vorkommen in der Naehe auflisten")]
    void ListNearbyDeposits()
    {
        if (ore == null)
        {
            Debug.Log("Keine Vorkommen aktiv (Use Deposits aus oder Spiel nicht gestartet).");
            return;
        }

        Vector3 here = player != null ? player.position : SpawnPoint();

        foreach (Deposit d in FindDeposits(here, 400f, null))
        {
            Debug.Log(d.typeName + " (" + d.block + "): " + Vector3.Distance(new Vector3(here.x, 0f, here.z),
                      new Vector3(d.center.x, 0f, d.center.z)).ToString("F0") + " m entfernt, Halbmesser " +
                      d.radiusMajor.ToString("F0") + " x " + d.radiusMinor.ToString("F0") + " m, Dicke " +
                      (d.radiusVertical * 2f).ToString("F1") + " m, ca. " + d.remainingM3.ToString("F0") + " von " +
                      d.volumeM3.ToString("F0") + " m3 uebrig" +
                      (d.outcrops ? ", an der Oberflaeche sichtbar" : ""));
        }
    }

    Material terrainMaterial;
    Texture2D[] textures = new Texture2D[MaterialCount];

    // Die erzeugten Gelaende-Texturen (0 = Gras, 1 = Erde, 2 = Stein ...), z. B. fuer das Fernsicht-Gelaende.
    public Texture2D TerrainTexture(int index)
    {
        return index >= 0 && index < textures.Length ? textures[index] : null;
    }

    // ---------- Streaming-Zustand ----------

    readonly List<Work> queue = new List<Work>();
    int queueIndex;
    float nextRefresh;

    readonly Dictionary<long, Wanted> wanted = new Dictionary<long, Wanted>();
    readonly List<long> keyScratch = new List<long>();
    readonly List<Preload> preloads = new List<Preload>();
    readonly Dictionary<long, int> anchorSeen = new Dictionary<long, int>();

    // Maschinen und Gegenstaende halten die Welt um sich herum geladen.
    static readonly Dictionary<Transform, int> anchors = new Dictionary<Transform, int>();

    // Spalten mit Spieler-Naehe, die bei PendingChunks als "dringend" zaehlen.
    const float UrgentRadius = 3f;

    // ---------- Zwischenspeicher fuer den Mesh-Bau ----------

    // Groesse des Zwischenspeichers: 18 x 18 x 18 Punkte, die ein Chunk zum Meshen braucht (eine Reihe Rand rundherum).
    // Jeder Mesh-Bau hat seinen eigenen Zwischenspeicher (siehe MeshBuilder), damit Hintergrund-Threads sich nicht stoeren.
    const int Sc = ChunkCells + 2;

    // Zwischenspeicher fuer die Hoehen einer Spalte (nur fuer das Erzeugen im Hauptthread; Hintergrund-Threads haben eigene)
    static readonly float[] heightScratch = new float[ChunkCells * ChunkCells];
    static readonly float[] outcropScratch = new float[ChunkCells * ChunkCells];
    static readonly float[] rockScratch = new float[ChunkCells * ChunkCells];

    // Die 12 Kanten einer Zelle als Paare von Eckennummern.
    // Eckennummer: x + 2*y + 4*z (je 0 oder 1).
    static readonly int[,] EdgeCorners =
    {
        {0,1},{2,3},{4,5},{6,7},   // Kanten in X-Richtung
        {0,2},{1,3},{4,6},{5,7},   // Kanten in Y-Richtung
        {0,4},{1,5},{2,6},{3,7}    // Kanten in Z-Richtung
    };

    // Die 4 Zellen, die sich eine Gitterkante teilen (in Umlaufreihenfolge),
    // je Achse als Verschiebung (x, y, z) gegenueber dem Startpunkt der Kante.
    static readonly int[,,] QuadCells =
    {
        { {0,-1,-1}, {0,0,-1}, {0,0,0}, {0,-1,0} },   // Kante in X-Richtung
        { {-1,0,-1}, {0,0,-1}, {0,0,0}, {-1,0,0} },   // Kante in Y-Richtung
        { {-1,-1,0}, {0,-1,0}, {0,0,0}, {-1,0,0} }    // Kante in Z-Richtung
    };

    GUIStyle statusStyle;

    // Waehrend die Welt entsteht, ist der Spieler (und seine Kamera) ausgeschaltet. Ohne Kamera
    // zeigt Unity den Hinweis "No cameras rendering". Diese Kamera ersetzt sie nur zum Laden.
    GameObject loadingCamera;

    // Es gibt nur eine Welt: Andere Skripte (z. B. das Bausystem) finden sie hierueber.
    public static VoxelWorld Instance { get; private set; }

    void Awake()
    {
        Instance = this;

        // Neue Welt aus dem Erstellungsmenue: vorgemerkten Seed uebernehmen.
        int pendingSeed;

        if (WorldSetup.TryConsumeSeed(out pendingSeed))
            seed = pendingSeed;

        // Sichtweite aus den Grafik-Einstellungen uebernehmen (Menue "Grafik").
        viewRadiusChunks = GraphicsSettings.ViewRadius;
        GraphicsSettings.Changed += ApplyViewRadius;
    }

    void ApplyViewRadius()
    {
        viewRadiusChunks = GraphicsSettings.ViewRadius;
    }

    // =====================================================================
    //  Start
    // =====================================================================

    void Start()
    {
        // Zufalls-Verschiebungen fuer die Rauschfelder (aus dem Seed).
        EnsureNoise();

        // Vorkommen vorbereiten (inklusive garantierter Startvorkommen).
        if (useDeposits)
        {
            ore = new OreDeposits(deposits, seed, SurfaceHeightAt);

            Vector3 spawnLocal = SpawnPoint() - transform.position;
            ore.AddStartDeposits(spawnLocal.x, spawnLocal.z);
        }

        InitThreads();

        CreateMaterials();

        // Der Spieler wartet, bis der Boden existiert (sonst faellt er durch).
        if (player != null)
            player.gameObject.SetActive(false);

        // Keine Kamera mehr aktiv? Dann eine einfache Ladekamera, damit der Ladebalken
        // statt der Unity-Meldung erscheint.
        if (Camera.allCamerasCount == 0)
        {
            loadingCamera = new GameObject("LoadingCamera");

            Camera cam = loadingCamera.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.04f, 0.05f, 0.07f);
            cam.cullingMask = 0;
            cam.depth = -100f;
        }

        StartCoroutine(InitialLoad());
    }

    // Erstellt die Texturen und das Gelaende-Material.
    void CreateMaterials()
    {
        for (int i = 0; i < MaterialCount; i++)
            textures[i] = BlockInfo.CreateTexture((BlockType)(i + 1), seed);

        // Ein selbst zugewiesenes Material wird nur benutzt, wenn es wirklich
        // den Gelaende-Shader hat (erkennbar an der Eigenschaft _GrassTex).
        // Sonst wuerden alle Texturen fehlen.
        if (worldMaterial != null && worldMaterial.HasProperty("_GrassTex"))
        {
            terrainMaterial = new Material(worldMaterial);
        }
        else
        {
            if (worldMaterial != null)
                Debug.LogWarning("Das 'World Material' hat nicht den Shader 'Custom/VoxelTerrain'. " +
                    "Es wird ignoriert; bitte das Feld leer lassen.");

            // Reihenfolge: 1. im Inspector zugewiesen (im Build sicher enthalten),
            // 2. per Name suchen (geht im Editor), 3. aus einem Resources-Ordner.
            Shader shader = terrainShader;

            if (shader == null)
                shader = Shader.Find("Custom/VoxelTerrain");

            if (shader == null)
                shader = Resources.Load<Shader>("VoxelTerrain");

            if (shader == null)
            {
                Debug.LogError("Shader 'Custom/VoxelTerrain' nicht gefunden! Bitte VoxelTerrain.shader " +
                    "ins Projekt legen und beim VoxelWorld im Feld 'Terrain Shader' eintragen. " +
                    "Ohne ihn gibt es keine Boden-Texturen.");

                shader = Shader.Find("Standard");
            }

            terrainMaterial = new Material(shader);
        }

        terrainMaterial.name = "Terrain";

        // Texturen und Einstellungen an den Shader uebergeben.
        if (terrainMaterial.HasProperty("_GrassTex"))
        {
            terrainMaterial.SetTexture("_GrassTex", textures[0]);
            terrainMaterial.SetTexture("_DirtTex", textures[1]);
            terrainMaterial.SetTexture("_StoneTex", textures[2]);
            terrainMaterial.SetTexture("_CoalTex", textures[3]);
            terrainMaterial.SetTexture("_IronTex", textures[4]);
            terrainMaterial.SetFloat("_TexScale", textureMeters);
            terrainMaterial.SetFloat("_GrassScale", grassTextureScale);
            terrainMaterial.SetFloat("_Sharp", blendSharpness);
        }
        else
        {
            // Ersatz ohne eigenen Shader: nur die Stein-Textur.
            terrainMaterial.mainTexture = textures[2];
        }
    }

    // =====================================================================
    //  Hilfsfunktionen: Spalten und Schluessel
    // =====================================================================

    // Eindeutige Nummer einer Spalte (auch fuer negative Koordinaten).
    static long ColumnKey(int cx, int cz)
    {
        return ((long)cx << 32) | (uint)cz;
    }

    // Gehoert diese Spalte zur Welt? (Eine unendliche Welt hat keine Grenzen.)
    bool InWorld(int cx, int cz)
    {
        return infiniteWorld || (cx >= 0 && cz >= 0 && cx < chunksX && cz < chunksZ);
    }

    // Gehoert dieser Gitterpunkt (in X/Z) zur Welt?
    bool PointInWorld(int x, int z)
    {
        return infiniteWorld || (x >= 0 && z >= 0 && x < CellsX && z < CellsZ);
    }

    Column GetColumn(int cx, int cz)
    {
        Column c;
        columns.TryGetValue(ColumnKey(cx, cz), out c);
        return c;
    }

    // =====================================================================
    //  Erzeugung einer Spalte (rein aus Seed + Position)
    // =====================================================================

    // Rauschen in 3D: Unity hat nur 2D-Rauschen, deshalb wird der Mittelwert
    // aus drei Ebenen (XY, YZ, ZX) gebildet. "o" waehlt die Verschiebung.
    float Noise3(float mx, float my, float mz, float scale, int o)
    {
        float a = Mathf.PerlinNoise(mx * scale + noiseOffsets[o],     my * scale + noiseOffsets[o + 1]);
        float b = Mathf.PerlinNoise(my * scale + noiseOffsets[o + 2], mz * scale + noiseOffsets[o + 3]);
        float c = Mathf.PerlinNoise(mz * scale + noiseOffsets[o + 4], mx * scale + noiseOffsets[o + 5]);

        return (a + b + c) / 3f;
    }

    // Oberflaechenhoehe (Meter ueber der Weltecke) und Kohle-Rauschen an einer Stelle.
    void HeightAt(float mx, float mz, out float height, out float outcrop)
    {
        float hs = hillScale / Mathf.Max(0.1f, hillSizeMultiplier);
        float rs = regionScale / Mathf.Max(0.1f, landscapeSizeMultiplier);
        float vs = valleyScale / Mathf.Max(0.1f, landscapeSizeMultiplier);

        // Grosse Form der Huegel: zwei weiche Schichten (breit + halb so breit). Nur diese wird mit der Region verstaerkt.
        float macro =
            Mathf.PerlinNoise(mx * hs + noiseOffsets[0], mz * hs + noiseOffsets[1]) * 0.75f +
            Mathf.PerlinNoise(mx * hs * 2f + noiseOffsets[2], mz * hs * 2f + noiseOffsets[3]) * 0.25f;

        // Kleine Unebenheiten: feste, kleine Hoehe (Meter) und feste Groesse. Sie wachsen NICHT mit den Huegeln mit,
        // damit grosse Werte nicht zu wilden Zacken fuehren.
        float detail = (Mathf.PerlinNoise(mx * detailScale + noiseOffsets[30], mz * detailScale + noiseOffsets[31]) - 0.5f) * 2f * detailMeters;

        // Regionen-Karte: sehr langsames Rauschen. Niedrig = Ebene, mittel = normale Huegel, hoch = grosse Huegel.
        float region = Mathf.PerlinNoise(mx * rs + noiseOffsets[24], mz * rs + noiseOffsets[25]);
        region = Mathf.Clamp01((region - 0.5f) * 2.2f + regionBalance);   // 0..1, regionBalance verschiebt den Anteil
        float amp = region < 0.5f
            ? Mathf.Lerp(plainsFactor, 1f, Mathf.SmoothStep(0f, 1f, region * 2f))
            : Mathf.Lerp(1f, bigHillFactor, Mathf.SmoothStep(0f, 1f, (region - 0.5f) * 2f));

        float dev = (macro - 0.5f) * 2f * hillHeightMeters * amp;   // Abweichung von der Grundhoehe in Metern

        // Taeler: Dort, wo ein weiches Rauschen nahe 0,5 liegt, verlaeuft eine gewundene Rinne (wie ein Flussbett).
        if (valleyWidth > 0f && valleyDepthMeters > 0f)
        {
            float v = Mathf.PerlinNoise(mx * vs + noiseOffsets[26], mz * vs + noiseOffsets[27]);
            float ridge = 1f - Mathf.Abs(v * 2f - 1f);                        // 1 genau auf der Talachse
            float valley = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f - valleyWidth, 1f, ridge));
            valley = valley * valley * (3f - 2f * valley);                    // doppelt geglaettet: sanfte Haenge

            float where = Mathf.PerlinNoise(mx * rs * 1.7f + noiseOffsets[28], mz * rs * 1.7f + noiseOffsets[29]);
            float present = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f - valleyAmount, 1f - valleyAmount + 0.25f, where));

            // Talsohle eben machen: Dort wird die Huegelform abgeschwaecht, damit Dorf und Gleis flachen Boden finden.
            dev *= 1f - valleyFloorFlatness * valley * present;
            dev -= valleyDepthMeters * valley * present;
        }

        // Weiche Begrenzung: Die Abweichung naehert sich der Welthoehe bzw. dem Boden sanft an (tanh), statt hart
        // abgeschnitten zu werden. Dadurch entstehen auch bei grossen Werten keine flachen Plateaus und Klippen.
        float up = Mathf.Max(1f, CellsY * cellSize - cellSize * 2f - baseHeightMeters) * 0.92f;
        float down = Mathf.Max(1f, baseHeightMeters - cellSize * 3f) * 0.92f;
        dev = dev >= 0f ? up * (float)System.Math.Tanh(dev / up) : -down * (float)System.Math.Tanh(-dev / down);

        float h = baseHeightMeters + dev + detail;

        height = Mathf.Clamp(h, cellSize * 3f, CellsY * cellSize - cellSize * 2f);

        // Kohle-Flecken an der Oberflaeche
        outcrop = Mathf.PerlinNoise(
            mx * coalOutcropScale + noiseOffsets[22],
            mz * coalOutcropScale + noiseOffsets[23]);
    }

    // Die URSPRUENGLICHE Gelaendehoehe an einer Stelle (Weltkoordinate), ohne dass die Gegend
    // geladen sein muss und ohne Veraenderungen durch den Spieler.
    // Gedacht fuer Planung, z. B. wo ein Dorf entstehen soll.
    public float GetNaturalHeight(float worldX, float worldZ)
    {
        Vector3 l = new Vector3(worldX, 0f, worldZ) - transform.position;

        float h, o;
        HeightAt(l.x, l.z, out h, out o);

        return transform.position.y + h;
    }

    // Wie sehr liegt ein Ort in einem Tal? 0 = nicht im Tal, 1 = genau auf der Talsohle. Gleiche Rechnung wie in HeightAt
    // (veraendert nichts). Gibt es keine Taeler (Breite/Tiefe 0), kommt 1 zurueck, damit nichts blockiert wird.
    public float ValleyAmount(float worldX, float worldZ)
    {
        if (valleyWidth <= 0f || valleyDepthMeters <= 0f)
            return 1f;

        Vector3 o = transform.position;
        float mx = worldX - o.x, mz = worldZ - o.z;

        float rs = regionScale / Mathf.Max(0.1f, landscapeSizeMultiplier);
        float vs = valleyScale / Mathf.Max(0.1f, landscapeSizeMultiplier);

        float v = Mathf.PerlinNoise(mx * vs + noiseOffsets[26], mz * vs + noiseOffsets[27]);
        float ridge = 1f - Mathf.Abs(v * 2f - 1f);
        float valley = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f - valleyWidth, 1f, ridge));
        valley = valley * valley * (3f - 2f * valley);

        float where = Mathf.PerlinNoise(mx * rs * 1.7f + noiseOffsets[28], mz * rs * 1.7f + noiseOffsets[29]);
        float present = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f - valleyAmount, 1f - valleyAmount + 0.25f, where));

        return valley * present;
    }

    // Felsanteil (0 = Wiese, 1 = Fels) an einem Ort. mx/mz und surface sind Koordinaten relativ zur Welt (wie HeightAt).
    // Die Welt wird nicht veraendert; dieselbe Rechnung nutzt das Fernsicht-Gelaende (FarTerrain).
    float RockAmountLocal(float mx, float mz, float surface)
    {
        if (!rockyTerrain)
            return 0f;

        return Mathf.Max(RockZoneLocal(mx, mz, surface), RockSlopeLocal(mx, mz));
    }

    // Felsig an steilen Haengen: Steilheit aus der natuerlichen Hoehenformel (feste Messdistanz, daher ueberall gleich).
    float RockSlopeLocal(float mx, float mz)
    {
        if (!rockOnSlopes)
            return 0f;

        float d = Mathf.Max(0.5f, rockSlopeSample);
        float o, hl, hr, hd, hu;
        HeightAt(mx - d, mz, out hl, out o);
        HeightAt(mx + d, mz, out hr, out o);
        HeightAt(mx, mz - d, out hd, out o);
        HeightAt(mx, mz + d, out hu, out o);

        float ny = new Vector3(hl - hr, 2f * d, hd - hu).normalized.y;
        return Mathf.Clamp01((rockSlopeNormalY - ny) / 0.12f);
    }

    // Felsgebiete (Rauschen + Hoehe), unabhaengig von der Steilheit.
    float RockZoneLocal(float mx, float mz, float surface)
    {
        float above = surface - baseHeightMeters;

        if (above <= rockStartHeight)
            return 0f;

        float n = Mathf.PerlinNoise(mx * rockScale + noiseOffsets[20], mz * rockScale + noiseOffsets[21]) * 0.8f +
                  Mathf.PerlinNoise(mx * rockScale * 3.1f + noiseOffsets[18], mz * rockScale * 3.1f + noiseOffsets[19]) * 0.2f;

        float heightT = Mathf.Clamp01((above - rockStartHeight) / Mathf.Max(1f, rockHeightRange));
        float score = n + heightT * rockHeightInfluence;
        float threshold = Mathf.Lerp(0.8f, 0.38f, rockAmount);

        // Nahe der Mindesthoehe weich ausblenden (kein harter Rand zur Wiese).
        float fade = Mathf.Clamp01((above - rockStartHeight) / 3f);

        return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((score - threshold) / 0.06f)) * fade;
    }

    // Wie oben, aber mit Weltkoordinaten (worldHeight = Hoehe der Oberflaeche in der Welt).
    public float RockAmountWorld(float worldX, float worldZ, float worldHeight)
    {
        Vector3 p = transform.position;
        return RockAmountLocal(worldX - p.x, worldZ - p.z, worldHeight - p.y);
    }

    // Sammelt die Erzvorkommen, die eine Spalte beruehren koennten. Immer im Hauptthread (der Erz-Zustand aendert sich beim Abbau).
    void CollectDeposits(int cx, int cz, List<Deposit> list)
    {
        list.Clear();

        if (ore == null)
            return;

        int x0 = cx * ChunkCells;
        int z0 = cz * ChunkCells;

        ore.Collect(x0 * cellSize, z0 * cellSize,
                    (x0 + ChunkCells) * cellSize, (z0 + ChunkCells) * cellSize, list);
    }

    // Berechnet alle Punkte einer Spalte in die Felder dArr (Dichte) und mArr (Material).
    // Laeuft auch in Hintergrund-Threads: darum keine Unity-Objekte, keine gemeinsamen Zwischenspeicher
    // (hs/os/rs = eigene Hoehenfelder, deps = eigene Kopie der Vorkommen).
    void GenerateColumnData(float[] dArr, byte[] mArr, int cx, int cz, List<Deposit> deps,
                            float[] hs, float[] os, float[] rs)
    {
        int x0 = cx * ChunkCells;
        int z0 = cz * ChunkCells;

        // Schritt 1: Hoehenkarte der 16 x 16 Spalten dieser Spalte
        for (int lz = 0; lz < ChunkCells; lz++)
        {
            for (int lx = 0; lx < ChunkCells; lx++)
            {
                float h, o;
                HeightAt((x0 + lx) * cellSize, (z0 + lz) * cellSize, out h, out o);

                hs[lz * ChunkCells + lx] = h;
                os[lz * ChunkCells + lx] = o;
                rs[lz * ChunkCells + lx] = rockyTerrain ? RockAmountLocal((x0 + lx) * cellSize, (z0 + lz) * cellSize, h) : 0f;
            }
        }

        // Schritt 2: Dichte und Material jedes Gitterpunkts
        for (int lz = 0; lz < ChunkCells; lz++)
        {
            for (int y = 0; y < PY; y++)
            {
                for (int lx = 0; lx < ChunkCells; lx++)
                {
                    GeneratePoint(dArr, mArr, deps, lx, y, lz, x0 + lx, z0 + lz,
                        hs[lz * ChunkCells + lx],
                        os[lz * ChunkCells + lx],
                        rs[lz * ChunkCells + lx]);
                }
            }
        }
    }

    // Berechnet Dichte und Material eines Gitterpunkts.
    void GeneratePoint(float[] dArr, byte[] mArr, List<Deposit> deps, int lx, int y, int lz, int px, int pz,
                       float surface, float outcrop, float rock)
    {
        int index = (lz * PY + y) * ChunkCells + lx;

        float mx = px * cellSize;
        float my = y * cellSize;
        float mz = pz * cellSize;

        // Tiefe unter der Oberflaeche (negativ = darueber, also Luft).
        float depth = surface - my;

        // Grundform: positiv unter der Oberflaeche, negativ darueber.
        float d = depth;

        // Hoehlen: nur unter der Oberflaeche pruefen (spart viel Rechenzeit).
        if (generateCaves && depth > caveMinDepthMeters - 2f)
        {
            float n = Noise3(mx, my, mz, caveScale, 4);

            // Wo das Rauschen ueber der Schwelle liegt, ist Luft (negativer Wert).
            float cave = (caveThreshold - n) * 8f;

            // Nahe der Oberflaeche werden Hoehlen weich ausgeblendet,
            // damit sie nicht an der Oberflaeche aufbrechen.
            cave += Mathf.Max(0f, caveMinDepthMeters - depth) * 2f;

            d = Mathf.Min(d, cave);
        }

        // Am Rand einer begrenzten Welt faellt das Gelaende zu Luft ab (sonst gaebe es
        // dort eine offene Schnittflaeche).
        if (!infiniteWorld)
        {
            int edgeCells = Mathf.Min(
                Mathf.Min(px, CellsX - px),
                Mathf.Min(pz, CellsZ - pz));

            d = Mathf.Min(d, edgeCells * cellSize - cellSize * 0.5f);
        }

        // Die beiden untersten Punkt-Ebenen sind immer fest (Weltboden).
        if (y <= 1)
            d = Mathf.Max(d, cellSize * 0.5f);

        dArr[index] = d;

        if (d <= 0f)
        {
            mArr[index] = 0;
            return;
        }

        // ----- Material -----
        BlockType type;

        if (depth < grassDepthMeters) type = BlockType.Grass;
        else if (depth < dirtDepthMeters) type = BlockType.Dirt;
        else type = BlockType.Stone;

        // Felsige Gebiete: die Oberflaeche ist Stein statt Gras/Erde.
        if (rock > 0.5f && depth < dirtDepthMeters)
            type = BlockType.Stone;

        if (ore != null)
        {
            // Neue Vorkommen: Erz, wo ein Vorkommen liegt (auch an der Oberflaeche, wenn es bis oben reicht).
            if (deps.Count > 0)
            {
                int found = ore.BlockAt(deps, mx, my, mz, type);

                if (found >= 0)
                    type = (BlockType)found;
            }
        }
        // Kohle an der Oberflaeche (ueber Tage)
        else if (depth < coalOutcropDepthMeters && outcrop > coalOutcropThreshold)
        {
            type = BlockType.Coal;
        }
        else if (depth > 0.6f)
        {
            // Erzadern im Untergrund
            if (Noise3(mx, my, mz, coalScale, 10) > coalThreshold)
            {
                type = BlockType.Coal;
            }
            else if (depth > ironMinDepthMeters &&
                     type == BlockType.Stone &&
                     Noise3(mx, my, mz, ironScale, 16) > ironThreshold)
            {
                type = BlockType.Iron;
            }
        }

        mArr[index] = (byte)type;
    }

    // =====================================================================
    //  Start der Welt
    // =====================================================================

    bool noiseInit;

    // Setzt die Zufalls-Verschiebungen der Rauschfelder (aus dem Seed). Darf mehrfach aufgerufen werden.
    void EnsureNoise()
    {
        if (noiseInit)
            return;

        noiseInit = true;
        System.Random rnd = new System.Random(seed);

        for (int i = 0; i < noiseOffsets.Length; i++)
            noiseOffsets[i] = (float)rnd.NextDouble() * 1000f;
    }

    bool spawnCached;
    Vector3 spawnCache;

    // Der Startpunkt (Weltkoordinate). Mit 'Spawn In Valley' wird in der Naehe des Weltmittelpunkts (bzw. der Weltecke)
    // ein ebener Platz mitten in einem Tal gesucht; die Suche ist vom Seed abhaengig und liefert immer dasselbe Ergebnis.
    public Vector3 SpawnPoint()
    {
        if (spawnCached)
            return spawnCache;

        Vector3 o = transform.position;
        Vector3 basePoint = infiniteWorld
            ? o
            : new Vector3(o.x + CellsX * cellSize * 0.5f, o.y, o.z + CellsZ * cellSize * 0.5f);

        if (!spawnInValley)
        {
            spawnCache = basePoint;
            spawnCached = true;
            return basePoint;
        }

        EnsureNoise();
        spawnCache = FindValleySpawn(basePoint);
        spawnCached = true;
        return spawnCache;
    }

    // Ist der Platz mitten im Tal? Mitte plus vier Punkte rundherum (wie beim Dorf).
    bool SpawnValleyOk(float x, float z)
    {
        if (ValleyAmount(x, z) < spawnMinValley)
            return false;

        const float r = 45f;
        float sum = ValleyAmount(x + r, z) + ValleyAmount(x - r, z) + ValleyAmount(x, z + r) + ValleyAmount(x, z - r);
        return sum * 0.25f >= spawnMinValley * 0.8f;
    }

    // Hoehenunterschied rund um den Punkt (9 x 9 Raster, +-40 m) klein genug fuer ein Dorf?
    bool SpawnFlat(float x, float z)
    {
        float min = float.MaxValue, max = float.MinValue;

        for (int i = -4; i <= 4; i++)
        {
            for (int j = -4; j <= 4; j++)
            {
                float h = GetNaturalHeight(x + i * 10f, z + j * 10f);
                if (h < min) min = h;
                if (h > max) max = h;
            }
        }

        return max - min <= spawnMaxHeightRange;
    }

    // Sucht vom Ausgangspunkt nach aussen (Ringe) den naechsten ebenen Platz mitten in einem Tal.
    // Findet sich keiner, wird der Punkt mit der groessten Talnaehe genommen.
    Vector3 FindValleySpawn(Vector3 basePoint)
    {
        const float step = 24f;
        float margin = infiniteWorld ? 0f : 150f;

        Vector3 best = basePoint;
        float bestValley = ValleyAmount(basePoint.x, basePoint.z);

        for (float r = 0f; r <= spawnSearchRadius; r += step)
        {
            int count = r <= 0f ? 1 : Mathf.CeilToInt(r / step) * 8;

            for (int i = 0; i < count; i++)
            {
                float x = basePoint.x, z = basePoint.z;

                if (r > 0f)
                {
                    // Punkt auf dem Rand eines Quadrats mit Halbseite r
                    float u = (float)i / count * 4f;
                    int side = Mathf.Min(3, (int)u);
                    float t = (u - side) * 2f * r - r;

                    switch (side)
                    {
                        case 0: x += t; z -= r; break;
                        case 1: x += r; z += t; break;
                        case 2: x -= t; z += r; break;
                        default: x -= r; z -= t; break;
                    }
                }

                Vector3 pt = new Vector3(x, basePoint.y, z);

                if (!IsInsideWorld(pt, margin))
                    continue;

                float va = ValleyAmount(x, z);

                if (va > bestValley)
                {
                    bestValley = va;
                    best = pt;
                }

                if (va >= spawnMinValley && SpawnValleyOk(x, z) && SpawnFlat(x, z))
                    return pt;
            }
        }

        return best;
    }

    // Laedt die Gegend um den Startpunkt, setzt dann den Spieler.
    IEnumerator InitialLoad()
    {
        Vector3 spawn = SpawnPoint();

        PreloadAround(spawn, initialRadiusChunks);

        // Das Laden uebernimmt Update(); hier wird nur gewartet und der Balken gefuellt.
        yield return null;

        int total = Mathf.Max(1, PendingChunks);

        while (PendingChunks > 0)
        {
            Progress = 0.98f * (1f - (float)PendingChunks / total);
            yield return null;
        }

        ClearPreload();

        IsReady = true;
        Progress = 1f;

        PlacePlayer();

        // Die Ladekamera wird nicht mehr gebraucht (die Kamera des Spielers ist wieder da).
        if (loadingCamera != null)
            Destroy(loadingCamera);

        if (WorldReady != null)
            WorldReady();
    }

    // Setzt den Spieler auf die Oberflaeche am Startpunkt.
    void PlacePlayer()
    {
        if (player == null)
            return;

        Vector3 spawn = SpawnPoint();

        // Mit Startdorf beginnt der Spieler auf der Hauptstrasse des Dorfes.
        Vector3 villageStart;

        if (VillageSystem.Instance != null && VillageSystem.Instance.TryGetStartPoint(out villageStart))
            spawn = villageStart;

        player.position = new Vector3(
            spawn.x,
            GetSurfaceWorldY(spawn.x, spawn.z) + spawnHeightOffset,
            spawn.z
        );

        player.gameObject.SetActive(true);
    }

    // =====================================================================
    //  Streaming: Welche Spalten sollen gerade existieren?
    // =====================================================================

    // Haelt die Welt um einen Punkt herum (Radius in Chunks) fuer einige Zeit sicher geladen.
    // Das Speichersystem nutzt es, damit beim Laden eines Spielstands erst alles steht,
    // bevor Maschinen und Gegenstaende erscheinen.
    public void PreloadAround(Vector3 worldPos, float radiusChunks = UrgentRadius)
    {
        Preload p = new Preload();
        p.pos = worldPos;
        p.radius = radiusChunks;
        p.expire = Time.unscaledTime + 60f;

        preloads.Add(p);

        // Sofort neu planen.
        nextRefresh = 0f;
    }

    public void ClearPreload()
    {
        preloads.Clear();
    }

    // Maschinen und Gegenstaende melden sich hier an: Um sie herum bleibt die Welt geladen,
    // auch wenn der Spieler weit weg ist. radiusChunks < 0 = Standard (anchorRadiusChunks).
    public static void AddAnchor(Transform t, int radiusChunks = -1)
    {
        if (t != null)
            anchors[t] = radiusChunks;
    }

    public static void RemoveAnchor(Transform t)
    {
        if (t != null)
            anchors.Remove(t);
    }

    // Vermerkt, welche Spalten um einen Punkt gebraucht werden.
    void AddWanted(Vector3 worldPos, float radius)
    {
        float colSize = ChunkCells * cellSize;
        Vector3 origin = transform.position;

        float fx = (worldPos.x - origin.x) / colSize;
        float fz = (worldPos.z - origin.z) / colSize;

        int bx = Mathf.FloorToInt(fx);
        int bz = Mathf.FloorToInt(fz);
        int range = Mathf.CeilToInt(radius + 2.5f);

        for (int dz = -range; dz <= range; dz++)
        {
            for (int dx = -range; dx <= range; dx++)
            {
                int cx = bx + dx;
                int cz = bz + dz;

                if (!InWorld(cx, cz))
                    continue;

                float ddx = cx + 0.5f - fx;
                float ddz = cz + 0.5f - fz;
                float dist = Mathf.Sqrt(ddx * ddx + ddz * ddz);

                // Daten bleiben bis radius + 2,5, das Mesh bis radius + 1 (Spielraum gegen Flackern).
                if (dist > radius + 2.5f)
                    continue;

                long key = ColumnKey(cx, cz);
                Wanted w;

                if (!wanted.TryGetValue(key, out w))
                {
                    w = new Wanted();
                    w.cx = cx;
                    w.cz = cz;
                    w.dist = dist;
                }
                else if (dist < w.dist)
                {
                    w.dist = dist;
                }

                w.keepData = true;

                if (dist <= radius + 1.5f) w.load = true;
                if (dist <= radius + 1f) w.keepMesh = true;
                if (dist <= radius) w.mesh = true;

                wanted[key] = w;
            }
        }
    }

    // Plant neu: Was muss geladen, gemesht oder entladen werden?
    void RefreshStreaming()
    {
        wanted.Clear();

        bool playerActive = player != null && player.gameObject.activeInHierarchy;

        if (playerActive)
            AddWanted(player.position, viewRadiusChunks);

        // Vorladepunkte (laufen nach einer Weile von selbst ab).
        for (int i = preloads.Count - 1; i >= 0; i--)
        {
            if (Time.unscaledTime > preloads[i].expire)
                preloads.RemoveAt(i);
            else
                AddWanted(preloads[i].pos, preloads[i].radius);
        }

        // Maschinen und Gegenstaende: gleiche Spalten nur einmal bearbeiten.
        anchorSeen.Clear();
        List<Transform> dead = null;
        float colSize = ChunkCells * cellSize;

        foreach (KeyValuePair<Transform, int> pair in anchors)
        {
            if (pair.Key == null)
            {
                if (dead == null) dead = new List<Transform>();
                dead.Add(pair.Key);
                continue;
            }

            int r = pair.Value >= 0 ? pair.Value : anchorRadiusChunks;
            Vector3 pos = pair.Key.position;

            int ax = Mathf.FloorToInt((pos.x - transform.position.x) / colSize);
            int az = Mathf.FloorToInt((pos.z - transform.position.z) / colSize);
            long ak = ColumnKey(ax, az);

            int seenRadius;

            if (anchorSeen.TryGetValue(ak, out seenRadius) && seenRadius >= r)
                continue;

            anchorSeen[ak] = r;
            AddWanted(pos, r);
        }

        if (dead != null)
        {
            foreach (Transform t in dead)
                anchors.Remove(t);
        }

        // Ohne aktiven Spieler (und ohne Vorladepunkt) wenigstens den Startpunkt halten.
        if (IsReady && !playerActive && preloads.Count == 0 && anchors.Count == 0)
            AddWanted(SpawnPoint(), viewRadiusChunks);

        // ----- Entladen -----
        keyScratch.Clear();
        keyScratch.AddRange(columns.Keys);

        for (int i = 0; i < keyScratch.Count; i++)
        {
            Column col = columns[keyScratch[i]];
            Wanted w;

            if (!wanted.TryGetValue(keyScratch[i], out w) || !w.keepData)
                DestroyColumn(col);
            else if (col.meshed && !w.keepMesh)
                UnmeshColumn(col);
        }

        // ----- Auftraege: nahe zuerst -----
        queue.Clear();
        queueIndex = 0;

        foreach (KeyValuePair<long, Wanted> pair in wanted)
        {
            Wanted w = pair.Value;
            Column col = GetColumn(w.cx, w.cz);

            if (col == null)
            {
                if (w.load)
                    queue.Add(new Work { cx = w.cx, cz = w.cz, mesh = false, prio = w.dist });
            }
            else if (!col.meshed && w.mesh)
            {
                // Meshen erst nach dem Laden der Nachbarn (daher etwas spaeter einsortiert).
                queue.Add(new Work { cx = w.cx, cz = w.cz, mesh = true, prio = w.dist + 1.5f });
            }
        }

        queue.Sort((a, b) => a.prio.CompareTo(b.prio));
    }

    // Arbeitet die Auftraege ab, solange die Zeit reicht.
    // Durchschnittliche Dauer des Erzeugens einer Spalte (ms), zum Abschaetzen, ob noch eine ins Bild passt.
    float avgLoadMs;

    void StreamStep(float budgetMs)
    {
        bool fast = !IsReady || preloads.Count > 0;

        // Fertige Ergebnisse der Hintergrund-Threads uebernehmen (kostet nur wenig Zeit im Hauptthread).
        if (threadingActive)
        {
            System.Diagnostics.Stopwatch applyWatch = System.Diagnostics.Stopwatch.StartNew();
            float applyBudget = fast ? budgetMs : applyMillisecondsPerFrame;

            PollColumnJobs(applyWatch, applyBudget);
            PollMeshJobs(applyWatch, applyBudget);
        }

        if (Time.unscaledTime >= nextRefresh)
        {
            RefreshStreaming();
            nextRefresh = Time.unscaledTime + (fast ? 0f : 0.2f);
        }

        if (queueIndex >= queue.Count)
            return;

        System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        int loadedThisStep = 0;

        while (queueIndex < queue.Count)
        {
            Work w = queue[queueIndex++];
            Column col = GetColumn(w.cx, w.cz);

            if (!w.mesh)
            {
                if (col == null && threadingActive)
                {
                    // Im Hintergrund erzeugen lassen (laeuft schon eine? dann nichts tun).
                    if (columnsInFlight.Count < maxColumnsInFlight)
                        StartColumnJob(w.cx, w.cz);
                }
                else if (col == null)
                {
                    // Eine Spalte laesst sich nicht unterbrechen. Passt sie voraussichtlich nicht mehr ins
                    // Zeitbudget, kommt sie im naechsten Bild dran (die erste des Bildes wird immer gemacht).
                    if (loadedThisStep > 0 && sw.Elapsed.TotalMilliseconds + avgLoadMs > budgetMs)
                    {
                        queueIndex--;
                        break;
                    }

                    long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                    LoadColumn(w.cx, w.cz);
                    double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

                    avgLoadMs = avgLoadMs <= 0f ? (float)ms : Mathf.Lerp(avgLoadMs, (float)ms, 0.2f);
                    loadedThisStep++;
                }
            }
            else if (col != null && !col.meshed && NeighborsLoaded(col))
            {
                if (threadingActive)
                {
                    // Meshes im Hintergrund bauen lassen (kommt ein Auftrag nicht mehr unter, holt ihn die naechste Planung nach).
                    SubmitMeshJobs(col);
                }
                else if (!MeshColumn(col, sw, budgetMs))
                {
                    // Nicht fertig? Dann beim naechsten Bild an derselben Stelle weitermachen.
                    queueIndex--;
                }
            }

            if (sw.ElapsedMilliseconds > budgetMs)
                break;
        }
    }

    // Sind alle 8 Nachbarn geladen? (Das Mesh braucht ihre Randpunkte.)
    bool NeighborsLoaded(Column col)
    {
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (!InWorld(col.cx + dx, col.cz + dz))
                    continue;

                if (GetColumn(col.cx + dx, col.cz + dz) == null)
                    return false;
            }
        }

        return true;
    }

    // Teilt den Generatoren (Doerfer) mit, dass gleich eine Spalte entsteht (sie duerfen sich vorher anmelden).
    void RaiseColumnGenerating(int cx, int cz)
    {
        if (ColumnGenerating == null)
            return;

        Vector3 o = transform.position;
        float size = ChunkCells * cellSize;

        Vector3 min = new Vector3(o.x + cx * size, o.y, o.z + cz * size);
        ColumnGenerating(min, min + new Vector3(size, 0f, size));
    }

    // Erzeugt eine Spalte im Hauptthread (alter Weg, auch als Rueckfall).
    void LoadColumn(int cx, int cz)
    {
        Column col = new Column();
        col.cx = cx;
        col.cz = cz;

        int n = ChunkCells * PY * ChunkCells;
        col.d = new float[n];
        col.m = new byte[n];

        // Generatoren (Doerfer) duerfen sich anmelden, bevor die Spalte entsteht.
        RaiseColumnGenerating(cx, cz);

        CollectDeposits(cx, cz, columnDeposits);
        GenerateColumnData(col.d, col.m, cx, cz, columnDeposits, heightScratch, outcropScratch, rockScratch);

        FinishColumn(col);
    }

    // Traegt eine fertig berechnete Spalte ein und spielt die Veraenderungen ab, die sie betreffen.
    void FinishColumn(Column col)
    {
        long key = ColumnKey(col.cx, col.cz);
        columns[key] = col;

        PointBox ignored = new PointBox();
        List<int> list;

        // Erst die Weltgenerierung (Doerfer) ...
        if (genColumnOps.TryGetValue(key, out list))
        {
            for (int i = 0; i < list.Count; i++)
                ApplyOp(genOps[list[i]], col, null, ref ignored);
        }

        // ... dann die Veraenderungen des Spielers.
        if (columnOps.TryGetValue(key, out list))
        {
            for (int i = 0; i < list.Count; i++)
                ApplyOp(ops[list[i]], col, null, ref ignored);
        }
    }

    // Meshed eine Spalte Chunk fuer Chunk. Ist die Zeit (budgetMs) aufgebraucht, hoert es auf und
    // macht beim naechsten Aufruf weiter. Rueckgabe: true = Spalte fertig.
    // So gibt es keinen grossen Ruckler mehr, wenn eine ganze Spalte auf einmal gemeshed wuerde.
    bool MeshColumn(Column col, System.Diagnostics.Stopwatch sw, float budgetMs)
    {
        if (col.chunks == null)
            col.chunks = new Chunk[chunksY];

        // Waren schon Chunks im Hintergrund beauftragt (Threads wurden danach abgeschaltet), nicht doppelt bauen.
        if (col.meshProgress < col.meshSubmitted)
            col.meshProgress = col.meshSubmitted;

        while (col.meshProgress < chunksY)
        {
            int cy = col.meshProgress;

            Chunk c = new Chunk();
            c.column = col;
            c.cx = col.cx;
            c.cy = cy;
            c.cz = col.cz;

            col.chunks[cy] = c;
            RebuildChunk(c);
            col.meshProgress++;

            if (col.meshProgress < chunksY && sw != null && sw.Elapsed.TotalMilliseconds > budgetMs)
                return false;
        }

        col.meshed = true;
        return true;
    }

    // Entfernt Meshes und Collider einer Spalte (die Daten bleiben).
    void UnmeshColumn(Column col)
    {
        if (col.chunks != null)
        {
            foreach (Chunk c in col.chunks)
            {
                if (c == null)
                    continue;

                dirtyChunks.Remove(c);

                if (c.go != null)
                    Destroy(c.go);

                if (c.mesh != null)
                    Destroy(c.mesh);
            }
        }

        col.chunks = null;
        col.meshed = false;
        col.meshProgress = 0;

        // Noch laufende Hintergrund-Meshes dieser Spalte sind damit ungueltig.
        col.gen++;
        col.meshSubmitted = 0;
        col.meshApplied = 0;
    }

    // Wirft eine Spalte komplett aus dem Speicher. Spaeter wird sie neu erzeugt.
    void DestroyColumn(Column col)
    {
        UnmeshColumn(col);
        columns.Remove(ColumnKey(col.cx, col.cz));
    }

    // Zaehlt die Spalten rund um einen Punkt, die noch kein Mesh haben.
    int CountUnmeshedAround(Vector3 worldPos, float radius)
    {
        float colSize = ChunkCells * cellSize;
        Vector3 origin = transform.position;

        float fx = (worldPos.x - origin.x) / colSize;
        float fz = (worldPos.z - origin.z) / colSize;

        int bx = Mathf.FloorToInt(fx);
        int bz = Mathf.FloorToInt(fz);
        int range = Mathf.CeilToInt(radius);

        int count = 0;

        for (int dz = -range; dz <= range; dz++)
        {
            for (int dx = -range; dx <= range; dx++)
            {
                int cx = bx + dx;
                int cz = bz + dz;

                if (!InWorld(cx, cz))
                    continue;

                float ddx = cx + 0.5f - fx;
                float ddz = cz + 0.5f - fz;

                if (ddx * ddx + ddz * ddz > radius * radius)
                    continue;

                Column col = GetColumn(cx, cz);

                if (col == null || !col.meshed)
                    count++;
            }
        }

        return count;
    }

    // =====================================================================
    //  Zugriff (auch fuer Maschinen spaeter nutzbar)
    // =====================================================================

    // Hoehe der obersten festen Stelle einer Spalte (lokal, in Metern ueber der Weltecke).
    float SurfaceLocalY(Column col, int lx, int lz)
    {
        int b = (lz * PY) * ChunkCells + lx;

        for (int y = PY - 1; y >= 0; y--)
        {
            float d = col.d[b + y * ChunkCells];

            if (d <= 0f)
                continue;

            // Genaue Hoehe zwischen diesem festen und dem Luft-Punkt darueber.
            if (y == PY - 1)
                return y * cellSize;

            float above = col.d[b + (y + 1) * ChunkCells];
            float t = d / (d - above);

            return (y + t) * cellSize;
        }

        return 0f;
    }

    // Hoehe der Oberflaeche (Weltkoordinate) an einer Stelle.
    // Ist die Gegend nicht geladen, kommt die urspruengliche Gelaendehoehe zurueck.
    public float GetSurfaceWorldY(float worldX, float worldZ)
    {
        Vector3 local = new Vector3(worldX, 0f, worldZ) - transform.position;

        int px = Mathf.RoundToInt(local.x / cellSize);
        int pz = Mathf.RoundToInt(local.z / cellSize);

        if (!infiniteWorld)
        {
            px = Mathf.Clamp(px, 0, CellsX - 1);
            pz = Mathf.Clamp(pz, 0, CellsZ - 1);
        }

        Column col = GetColumn(px >> Shift, pz >> Shift);

        if (col == null)
            return GetNaturalHeight(worldX, worldZ);

        return transform.position.y + SurfaceLocalY(col, px & Mask, pz & Mask);
    }

    // Hoehe der Oberflaeche am Gitterpunkt (px, pz); false, wenn dort nichts geladen ist.
    bool SurfaceAtGrid(int px, int pz, out float worldY)
    {
        worldY = 0f;

        if (!infiniteWorld && (px < 0 || pz < 0 || px >= CellsX || pz >= CellsZ))
            return false;

        Column col = GetColumn(px >> Shift, pz >> Shift);

        if (col == null)
            return false;

        worldY = transform.position.y + SurfaceLocalY(col, px & Mask, pz & Mask);
        return true;
    }

    // Schnelle Oberflaechen-Abfrage OHNE Physik: weiche Hoehe (zwischen den vier Nachbarpunkten) und Steilheit
    // (normalY: 1 = flach). Fuer Bepflanzung gedacht; false, wenn die Gegend nicht geladen ist.
    public bool TrySurface(float worldX, float worldZ, out Vector3 point, out float normalY)
    {
        point = Vector3.zero;
        normalY = 1f;

        float gx = (worldX - transform.position.x) / cellSize;
        float gz = (worldZ - transform.position.z) / cellSize;
        int ix = Mathf.FloorToInt(gx);
        int iz = Mathf.FloorToInt(gz);
        float fx = gx - ix;
        float fz = gz - iz;

        float h00, h10, h01, h11;

        if (!SurfaceAtGrid(ix, iz, out h00) || !SurfaceAtGrid(ix + 1, iz, out h10) ||
            !SurfaceAtGrid(ix, iz + 1, out h01) || !SurfaceAtGrid(ix + 1, iz + 1, out h11))
            return false;

        float y = Mathf.Lerp(Mathf.Lerp(h00, h10, fx), Mathf.Lerp(h01, h11, fx), fz);
        float dx = ((h10 + h11) - (h00 + h01)) / (2f * cellSize);
        float dz = ((h01 + h11) - (h00 + h10)) / (2f * cellSize);

        point = new Vector3(worldX, y, worldZ);
        normalY = 1f / Mathf.Sqrt(1f + dx * dx + dz * dz);
        return true;
    }

    // Liest Dichte und Material eines Gitterpunkts (false = nicht geladen / ausserhalb).
    bool TryGetPoint(int x, int y, int z, out float density, out byte mat)
    {
        density = 0f;
        mat = 0;

        if (y < 0 || y >= PY || !PointInWorld(x, z))
            return false;

        Column col = GetColumn(x >> Shift, z >> Shift);

        if (col == null)
            return false;

        int index = ((z & Mask) * PY + y) * ChunkCells + (x & Mask);

        density = col.d[index];
        mat = col.m[index];

        return true;
    }

    // Welches Material liegt nahe dieser Stelle? (fuer die Abbau-Dauer)
    public BlockType GetMaterialNear(Vector3 worldPoint)
    {
        Vector3 l = (worldPoint - transform.position) / cellSize;

        int cx = Mathf.FloorToInt(l.x);
        int cy = Mathf.Clamp(Mathf.FloorToInt(l.y), 0, CellsY - 1);
        int cz = Mathf.FloorToInt(l.z);

        float best = float.MaxValue;
        byte bestMaterial = 0;
        bool found = false;

        // Naechster fester Eckpunkt der Zelle
        for (int i = 0; i < 8; i++)
        {
            int px = cx + (i & 1);
            int py = cy + ((i >> 1) & 1);
            int pz = cz + ((i >> 2) & 1);

            float d;
            byte m;

            if (!TryGetPoint(px, py, pz, out d, out m) || d <= 0f)
                continue;

            float dist = (new Vector3(px, py, pz) - l).sqrMagnitude;

            if (dist < best)
            {
                best = dist;
                bestMaterial = m;
                found = true;
            }
        }

        if (!found || bestMaterial == 0)
            return BlockType.Stone;

        return (BlockType)bestMaterial;
    }

    // Wie weit weicht das Gelaende unter einer Grundflaeche von der Hoehe
    // "baseWorldY" ab? (groesster Unterschied nach oben oder unten, in Metern)
    // Das Bausystem lehnt Bauplaetze ab, an denen zu viel eingeebnet werden muesste.
    public float MaxDeviation(Vector3 centerWorld, Vector2 halfExtents, float yaw, float baseWorldY)
    {
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
        float worst = 0f;

        // 5 x 5 Messpunkte ueber die Grundflaeche
        for (int i = 0; i < 5; i++)
        {
            for (int j = 0; j < 5; j++)
            {
                float fx = (i / 4f * 2f - 1f) * halfExtents.x;
                float fz = (j / 4f * 2f - 1f) * halfExtents.y;

                Vector3 p = centerWorld + rot * new Vector3(fx, 0f, fz);
                float h = GetSurfaceWorldY(p.x, p.z);

                worst = Mathf.Max(worst, Mathf.Abs(h - baseWorldY));
            }
        }

        return worst;
    }

    // Gehoert dieser Collider zur Voxel-Welt?
    public bool OwnsCollider(Collider col)
    {
        return col != null && col.transform.parent == transform;
    }

    // =====================================================================
    //  Veraenderungen (Op-Log)
    // =====================================================================

    [Header("Boeschungen (Doerfer, Gleise)")]
    [Tooltip("An: Die Reichweite der Boeschung passt sich an die Hoehe des Hangs an, sodass nie eine senkrechte Wand stehen bleibt " +
             "(sonst endet sie nach der festen Reichweite abrupt).")]
    public bool adaptiveBackfill = true;
    [Tooltip("Groesste Reichweite (Meter), die eine Boeschung bei Bedarf haben darf.")]
    public float backfillMaxReach = 45f;
    [Range(0.15f, 1.5f)]
    [Tooltip("Steilste Boeschung (Hoehe pro Meter Abstand) bei Doerfern und Gleisen: 0.5 = ca. 27 Grad, 1 = 45 Grad. Flacher = sanftere Haenge, aber mehr Erdbewegung.")]
    public float maxBackfillSlope = 0.6f;

    // So tief versinkt die Unterkante einer Maschine im Boden (Meter).
    public const float FlattenSink = 0.06f;

    // Ebnet das Gelaende unter einer Grundflaeche ein (wie ein Fundament):
    //  - Innerhalb der Flaeche wird die Oberflaeche exakt auf "baseWorldY" gesetzt:
    //    Huegel werden abgetragen, Mulden aufgefuellt.
    //  - Ausserhalb geht es ueber "blend" Meter sanft in das alte Gelaende zurueck.
    //  - Oberhalb/unterhalb der Flaeche wirkt es nur wenige Meter weit, tiefer
    //    liegende Hoehlen bleiben unberuehrt.
    // "sink" laesst die Unterkante ein kleines Stueck im Boden versinken, damit
    // zwischen Maschine und Boden kein Spalt bleibt.
    public void FlattenArea(Vector3 centerWorld, Vector2 halfExtents, float yaw,
                            float baseWorldY, float blend = 1f, float sink = FlattenSink)
    {
        if (!IsReady)
            return;

        // Die Flaeche ein wenig vergroessern: Das Gitter ist grob und der Mesher glaettet
        // die Kante, sonst entsteht am Maschinenrand (v. a. bei runden Formen) ein Spalt
        // zwischen Boden und Maschine.
        float margin = cellSize * 0.75f;

        Op op = new Op();
        op.type = OpFlatten;
        op.c = centerWorld - transform.position;
        op.half = halfExtents + new Vector2(margin, margin);
        op.yaw = yaw;
        op.p0 = baseWorldY - transform.position.y - sink;
        op.p1 = blend;

        Commit(op, null);
        RebuildDirtyNow();
    }

    // Wie weit muss die Boeschung um eine Flaeche reichen, damit sie am natuerlichen Hang endet (und nicht an einer Wand)?
    // Misst in 8 Richtungen nach aussen die natuerliche Hoehe. Liefert mindestens "minReach", hoechstens backfillMaxReach.
    float AdaptiveReach(Vector3 centerWorld, Vector2 half, float yaw, float levelWorldY, float slope, float minReach)
    {
        if (!adaptiveBackfill)
            return minReach;

        float worst = 0f;
        float maxReach = Mathf.Max(minReach, backfillMaxReach);
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);

        for (int dir = 0; dir < 8; dir++)
        {
            float ang = dir * Mathf.PI * 0.25f;
            Vector3 u = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));

            // Ausgangspunkt am Rand der (gedrehten) Flaeche in dieser Richtung
            float k = Mathf.Max(Mathf.Abs(u.x) / Mathf.Max(0.01f, half.x), Mathf.Abs(u.z) / Mathf.Max(0.01f, half.y));
            Vector3 edgeLocal = k > 0.0001f ? u / k : Vector3.zero;
            Vector3 edge = centerWorld + rot * edgeLocal;
            Vector3 outDir = rot * u;

            for (float d = 2f; d <= maxReach; d += 3f)
            {
                float nat = GetNaturalHeight(edge.x + outDir.x * d, edge.z + outDir.z * d);

                if (Mathf.Abs(nat - levelWorldY) > slope * d + 0.25f)
                    worst = Mathf.Max(worst, d);
            }
        }

        return worst > 0f ? Mathf.Clamp(worst + 4f, minReach, maxReach) : minReach;
    }

    // Passt das Gelaende rund um eine Grundflaeche an die Umgebung an (Boeschung):
    // Am Rand der Flaeche liegt das Gelaende auf "levelWorldY" (der eingeebneten Hoehe).
    // Nach aussen folgt es der urspruenglichen Gelaendehoehe, darf sich aber pro Meter
    // Abstand nur um "slope" Meter von diesem Niveau entfernen (1 = 45 Grad).
    //  - Huegel neben der Flaeche: Die Erde steigt als Rampe bis zur Hoehe des Huegels an.
    //  - Senken neben der Flaeche: Das Gelaende faellt als Rampe zur Senke hin ab.
    //  - Ist die Umgebung ohnehin auf gleicher Hoehe, aendert sich nichts.
    // Nach "reach" Metern endet die Anpassung. Die Erde orientiert sich also immer an der
    // Hoehe des Gelaendes dort, nie an der Oberkante der Platte oder Wand.
    public void BackfillSlope(Vector3 centerWorld, Vector2 halfExtents, float yaw,
                              float levelWorldY, float reach, float slope)
    {
        if (!IsReady || reach <= 0f)
            return;

        // Gleiche Vergroesserung wie beim Einebnen, damit beide nahtlos aneinander anschliessen.
        float margin = cellSize * 0.75f;

        Op op = new Op();
        op.type = OpBackfill;
        op.c = centerWorld - transform.position;
        op.half = halfExtents + new Vector2(margin, margin);
        op.yaw = yaw;
        op.p0 = levelWorldY - transform.position.y - FlattenSink;
        op.p1 = reach;
        op.p2 = Mathf.Max(slope, 0.1f);

        Commit(op, null);
        RebuildDirtyNow();
    }

    // Ein Abschnitt eines Weges (z. B. Gleisbett), der eingeebnet werden soll.
    public struct PathBox
    {
        public Vector3 center;   // Mitte in Weltkoordinaten
        public Vector2 half;     // x = halbe Breite (quer), y = halbe Laenge (laengs)
        public float yaw;        // Drehung in Grad (Blickrichtung des Abschnitts)
        public float baseY;      // Zielhoehe der Oberflaeche (Welt-Y)
    }

    // Ebnet einen ganzen Weg in einem Rutsch ein (Gleise, Strassen ...):
    //  1) alle Abschnitte werden eingeebnet,
    //  2) danach (optional) als Boeschung an das Gelaende angepasst,
    //  3) die Chunks werden nur EINMAL neu berechnet - das ist viel schneller, als
    //     FlattenArea fuer jeden Abschnitt einzeln aufzurufen.
    // backfillEvery: nur jeder n-te Abschnitt bekommt eine Boeschung (spart Operationen).
    public void FlattenPath(List<PathBox> boxes, float blend,
                            float backfillReach, float backfillSlope, int backfillEvery)
    {
        if (!IsReady || boxes == null || boxes.Count == 0)
            return;

        float margin = cellSize * 0.75f;

        for (int i = 0; i < boxes.Count; i++)
        {
            Op op = new Op();
            op.type = OpFlatten;
            op.c = boxes[i].center - transform.position;
            op.half = boxes[i].half + new Vector2(margin, margin);
            op.yaw = boxes[i].yaw;
            op.p0 = boxes[i].baseY - transform.position.y - FlattenSink;
            op.p1 = blend;

            Commit(op, null);
        }

        if (backfillReach > 0f)
        {
            int step = Mathf.Max(1, backfillEvery);
            backfillSlope = Mathf.Min(backfillSlope, maxBackfillSlope);

            for (int i = 0; i < boxes.Count; i += step)
            {
                // Reichweite an den Hang anpassen (Einschnitt/Damm endet sanft statt als Wand).
                float reachHere = AdaptiveReach(boxes[i].center, boxes[i].half + new Vector2(0f, (step - 1) * 0.5f),
                                                boxes[i].yaw, boxes[i].baseY - FlattenSink, backfillSlope, backfillReach);

                Op op = new Op();
                op.type = OpBackfill;
                op.c = boxes[i].center - transform.position;
                op.half = boxes[i].half + new Vector2(margin, margin + (step - 1) * 0.5f);
                op.yaw = boxes[i].yaw;
                op.p0 = boxes[i].baseY - transform.position.y - FlattenSink;
                op.p1 = reachHere;
                op.p2 = Mathf.Max(backfillSlope, 0.1f);

                Commit(op, null);
            }
        }

        RebuildDirtyNow();
    }

    // ---------- Schnittstelle fuer Generatoren (Doerfer) ----------

    // Liegt ein Punkt (mit Abstand "margin" zum Rand) innerhalb der Welt?
    public bool IsInsideWorld(Vector3 worldPos, float margin)
    {
        if (infiniteWorld)
            return true;

        Vector3 l = worldPos - transform.position;

        return l.x >= margin && l.z >= margin &&
               l.x <= CellsX * cellSize - margin &&
               l.z <= CellsZ * cellSize - margin;
    }

    // Ist das Gelaende rund um einen Punkt (Radius in Chunks) fertig mit Mesh und Collider?
    // Ist die Chunk-Spalte an diesem Punkt geladen und mit Mesh/Collider fertig? (fuer das Fernsicht-Gelaende)
    public bool IsMeshedAt(float worldX, float worldZ)
    {
        float colSize = ChunkCells * cellSize;
        Vector3 origin = transform.position;

        int cx = Mathf.FloorToInt((worldX - origin.x) / colSize);
        int cz = Mathf.FloorToInt((worldZ - origin.z) / colSize);

        if (!InWorld(cx, cz))
            return false;

        Column col = GetColumn(cx, cz);
        return col != null && col.meshed;
    }

    public bool IsMeshedAround(Vector3 worldPos, float radiusChunks)
    {
        return CountUnmeshedAround(worldPos, radiusChunks) == 0;
    }

    // Wie FlattenArea, gehoert aber zur Weltgenerierung: wird nicht gespeichert und bei jedem
    // Laden einer betroffenen Spalte automatisch wieder angewendet (vor den Spieler-Aenderungen).
    public void AddGeneratorFlatten(Vector3 centerWorld, Vector2 halfExtents, float yaw,
                                    float baseWorldY, float blend)
    {
        float margin = cellSize * 0.75f;

        Op op = new Op();
        op.type = OpFlatten;
        op.c = centerWorld - transform.position;
        op.half = halfExtents + new Vector2(margin, margin);
        op.yaw = yaw;
        op.p0 = baseWorldY - transform.position.y - FlattenSink;
        op.p1 = blend;

        AddGeneratorOp(op);
    }

    // Wie BackfillSlope, aber als Generator-Operation (siehe oben).
    public void AddGeneratorBackfill(Vector3 centerWorld, Vector2 halfExtents, float yaw,
                                     float levelWorldY, float reach, float slope)
    {
        float margin = cellSize * 0.75f;

        slope = Mathf.Min(slope, maxBackfillSlope);
        reach = AdaptiveReach(centerWorld, halfExtents, yaw, levelWorldY, slope, reach);

        Op op = new Op();
        op.type = OpBackfill;
        op.c = centerWorld - transform.position;
        op.half = halfExtents + new Vector2(margin, margin);
        op.yaw = yaw;
        op.p0 = levelWorldY - transform.position.y - FlattenSink;
        op.p1 = reach;
        op.p2 = Mathf.Max(slope, 0.1f);

        AddGeneratorOp(op);
    }

    // Ein Pfad-Stueck von a nach b (Weltkoordinaten), wie ein Trampelpfad IM Boden: Die Grasschicht wird zu Erde und
    // die Oberflaeche sinkt ein wenig ein (keine aufgesetzte Platte). Gehoert zur Weltgenerierung: wird nicht
    // gespeichert, beim Laden einer Spalte automatisch angewendet und passt sich dem Gelaende an.
    //   width  = Breite des Pfads in Metern (ohne weichen Rand)
    //   groove = wie tief der Pfad einsinkt (Meter)
    //   soft   = Breite des weichen Uebergangs am Rand (Meter)
    public void AddGeneratorPath(Vector3 aWorld, Vector3 bWorld, float width, float groove, float soft)
    {
        Vector3 d = bWorld - aWorld;
        d.y = 0f;
        float len = d.magnitude;

        if (len < 0.1f)
            return;

        d /= len;

        Op op = new Op();
        op.type = OpPath;
        op.c = (aWorld + bWorld) * 0.5f - transform.position;
        op.half = new Vector2(len * 0.5f, Mathf.Max(0.1f, width * 0.5f));
        op.yaw = Mathf.Atan2(-d.z, d.x) * Mathf.Rad2Deg;   // lokale X-Achse zeigt in Pfadrichtung
        op.p0 = Mathf.Max(0f, groove);
        op.p1 = Mathf.Max(0.05f, soft);

        AddGeneratorOp(op);
    }

    // Bemalt die Oberflaeche eines Rechtecks mit einem Material (z. B. Erde fuer Strassen, Stein/Schotter fuer Plaetze),
    // OHNE die Form des Gelaendes zu aendern. Nur Gras und Erde werden ueberschrieben (Stein, Kohle, Erz bleiben).
    // Weil Pflanzen nur auf Gras wachsen, verschwinden dort automatisch Gras, Buesche und Baeume.
    // Gehoert zur Weltgenerierung (nicht gespeichert). WICHTIG: erst nach dem Einebnen anmelden (gleiche Reihenfolge beim Laden).
    //   centerWorld.y = Hoehe der Oberflaeche (z. B. Dorfniveau), half = halbe Laenge/Breite, soft = weicher, unregelmaessiger Rand (Meter),
    //   depth = so tief (Meter) unter der Oberflaeche wird das Material gesetzt.
    public void AddGeneratorPaint(Vector3 centerWorld, Vector2 halfExtents, float yaw, BlockType material, float soft, float depth)
    {
        Op op = new Op();
        op.type = OpPaint;
        op.c = centerWorld - transform.position;
        op.c.y -= FlattenSink;
        op.half = halfExtents;
        op.yaw = yaw;
        op.p0 = (float)(int)material;
        op.p1 = Mathf.Max(0.05f, soft);
        op.p2 = Mathf.Max(cellSize, depth);

        AddGeneratorOp(op);
    }

    // Zahl zwischen 0 und 1, die nur von der Position abhaengt (fuer unregelmaessige Raender).
    static float Hash01(int x, int z)
    {
        float v = Mathf.Sin(x * 12.9898f + z * 78.233f) * 43758.5453f;
        return v - Mathf.Floor(v);
    }

    // Bemalt die Oberflaeche (siehe AddGeneratorPaint).
    void ApplyPaint(Op op, Column only, ref PointBox box,
                    int x0, int x1, int z0, int z1, ref bool complete)
    {
        Quaternion inverse = Quaternion.Euler(0f, -op.yaw, 0f);

        Vector3 c = op.c;
        Vector2 half = op.half;
        float soft = op.p1;
        float depth = op.p2;
        byte material = (byte)(int)op.p0;

        // Nur nahe der angegebenen Oberflaechenhoehe suchen (die Flaeche ist ja eingeebnet).
        int topY = Mathf.Min(PY - 1, Mathf.CeilToInt((c.y + 3f) / cellSize));
        int botY = Mathf.Max(2, Mathf.FloorToInt((c.y - 3f) / cellSize));

        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                Column col = OpColumn(x, z, only, ref complete);

                if (col == null)
                    continue;

                Vector3 off = inverse * new Vector3(x * cellSize - c.x, 0f, z * cellSize - c.z);

                float ex = Mathf.Max(Mathf.Abs(off.x) - half.x, 0f);
                float ez = Mathf.Max(Mathf.Abs(off.z) - half.y, 0f);
                float dist = Mathf.Sqrt(ex * ex + ez * ez);

                // 1 innerhalb, am Rand abfallend; mit Zufall verschoben ergibt das einen unregelmaessigen Rand.
                float t = 1f - Mathf.SmoothStep(0f, 1f, dist / soft);

                if (t < 0.55f + (Hash01(x, z) - 0.5f) * 0.5f)
                    continue;

                int b = ((z & Mask) * PY) * ChunkCells + (x & Mask);

                // Oberste feste Stelle dieser Spalte
                int surf = -1;

                for (int y = topY; y >= botY; y--)
                {
                    if (col.d[b + y * ChunkCells] > 0f)
                    {
                        surf = y;
                        break;
                    }
                }

                if (surf < 0)
                    continue;

                // Von der Oberflaeche nach unten das Material setzen (nur Gras und Erde).
                for (int y = surf; y >= botY && (surf - y) * cellSize < depth; y--)
                {
                    int index = b + y * ChunkCells;
                    byte current = col.m[index];

                    if (col.d[index] <= 0f)
                        break;

                    if ((current == (byte)BlockType.Grass || current == (byte)BlockType.Dirt) && current != material)
                    {
                        col.m[index] = material;
                        box.Add(x, y, z);
                    }
                }
            }
        }
    }

    void AddGeneratorOp(Op op)
    {
        genOps.Add(op);
        int index = genOps.Count - 1;

        RegisterOpIn(genColumnOps, op, index);

        // Sicherheitshalber: schon geladene Spalten sofort anpassen (normalerweise meldet sich
        // ein Generator vor dem Laden an, dann passiert hier nichts).
        int x0, x1, z0, z1;
        OpPointRect(op, out x0, out x1, out z0, out z1);

        PointBox box = new PointBox();

        for (int cz = z0 >> Shift; cz <= (z1 >> Shift); cz++)
        {
            for (int cx = x0 >> Shift; cx <= (x1 >> Shift); cx++)
            {
                Column col = GetColumn(cx, cz);

                if (col != null)
                    ApplyOp(op, col, null, ref box);
            }
        }

        if (box.any)
            MarkDirtyRange(box);
    }

    // Verteilt das Gewicht eines Punktes: 0 = ganz Luft, 1 = ganz fest.
    // Wird fuer die Volumen-Schaetzung beim Graben benutzt.
    float Occupancy(float d)
    {
        return Mathf.Clamp01(d / cellSize + 0.5f);
    }

    // Graebt eine Kugel aus dem Gelaende.
    // Gibt das entfernte Volumen (in Kubikmetern) pro Material zurueck;
    // der Index ist die Zahl der BlockType-Sorte (z. B. (int)BlockType.Coal).
    public float[] DigSphere(Vector3 worldCenter, float radius)
    {
        float[] volumes = new float[7];

        if (!IsReady)
            return volumes;

        Op op = new Op();
        op.type = OpDig;
        op.c = worldCenter - transform.position;
        op.p0 = radius;

        Commit(op, volumes);

        // Ausgegrabenes Erz zaehlt gegen den Vorrat des Vorkommens (Loecher sind schon echt im Gelaende).
        if (ore != null)
        {
            Vector3 l = worldCenter - transform.position;
            ore.NotifyDug(l.x, l.y, l.z, BlockType.Coal, volumes[(int)BlockType.Coal]);
            ore.NotifyDug(l.x, l.y, l.z, BlockType.Iron, volumes[(int)BlockType.Iron]);
        }

        return volumes;
    }

    // Fuehrt eine Operation jetzt aus (auf allen geladenen Spalten) und merkt sie im Log,
    // damit nicht geladene Spalten sie spaeter nachholen koennen.
    void Commit(Op op, float[] volumes)
    {
        PointBox box = new PointBox();
        bool complete = ApplyOp(op, null, volumes, ref box);

        // Hat die Operation nirgends etwas geaendert und waren alle Spalten geladen,
        // braucht sie auch nicht gespeichert zu werden.
        if (!box.any && complete)
            return;

        ops.Add(op);
        RegisterOp(ops.Count - 1);

        if (box.any)
            MarkDirtyRange(box);
    }

    // Traegt eine Operation bei allen Spalten ein, die sie beruehren kann.
    void RegisterOp(int index)
    {
        RegisterOpIn(columnOps, ops[index], index);
    }

    void RegisterOpIn(Dictionary<long, List<int>> table, Op op, int index)
    {
        int x0, x1, z0, z1;
        OpPointRect(op, out x0, out x1, out z0, out z1);

        for (int cz = z0 >> Shift; cz <= (z1 >> Shift); cz++)
        {
            for (int cx = x0 >> Shift; cx <= (x1 >> Shift); cx++)
            {
                long key = ColumnKey(cx, cz);
                List<int> list;

                if (!table.TryGetValue(key, out list))
                {
                    list = new List<int>();
                    table[key] = list;
                }

                list.Add(index);
            }
        }
    }

    // Der Bereich in X/Z (Gitterpunkte), den eine Operation beruehren kann.
    void OpPointRect(Op op, out int x0, out int x1, out int z0, out int z1)
    {
        float r;
        int pad;

        if (op.type == OpDig)
        {
            r = op.p0;
            pad = 1;
        }
        else if (op.type == OpRamp)
        {
            r = op.half.x + op.half.y + op.p1;
            pad = 0;
        }
        else
        {
            r = Mathf.Sqrt(op.half.x * op.half.x + op.half.y * op.half.y) + op.p1;
            pad = 0;
        }

        x0 = Mathf.FloorToInt((op.c.x - r) / cellSize) - pad;
        x1 = Mathf.CeilToInt((op.c.x + r) / cellSize) + pad;
        z0 = Mathf.FloorToInt((op.c.z - r) / cellSize) - pad;
        z1 = Mathf.CeilToInt((op.c.z + r) / cellSize) + pad;

        if (!infiniteWorld)
        {
            x0 = Mathf.Max(0, x0);
            z0 = Mathf.Max(0, z0);
            x1 = Mathf.Min(CellsX - 1, x1);
            z1 = Mathf.Min(CellsZ - 1, z1);
        }
    }

    // Findet die Spalte eines Punktes fuer eine Operation. null = ueberspringen.
    // "complete" wird false, wenn die Spalte zur Welt gehoert, aber gerade nicht geladen ist.
    // "only" gesetzt: Die Operation wird nur fuer diese eine Spalte ausgefuehrt (Nachholen beim Laden).
    Column OpColumn(int x, int z, Column only, ref bool complete)
    {
        if (!PointInWorld(x, z))
            return null;

        Column col = GetColumn(x >> Shift, z >> Shift);

        if (only != null)
            return col == only ? col : null;

        if (col == null)
        {
            complete = false;
            return null;
        }

        return col;
    }

    // Fuehrt eine Operation aus. Liefert true, wenn alle betroffenen Spalten geladen waren.
    bool ApplyOp(Op op, Column only, float[] volumes, ref PointBox box)
    {
        int x0, x1, z0, z1;
        OpPointRect(op, out x0, out x1, out z0, out z1);

        if (only != null)
        {
            x0 = Mathf.Max(x0, only.cx << Shift);
            x1 = Mathf.Min(x1, (only.cx << Shift) + Mask);
            z0 = Mathf.Max(z0, only.cz << Shift);
            z1 = Mathf.Min(z1, (only.cz << Shift) + Mask);
        }

        bool complete = true;

        switch (op.type)
        {
            case OpDig:
                ApplyDig(op, only, volumes, ref box, x0, x1, z0, z1, ref complete);
                break;

            case OpFlatten:
                ApplyFlatten(op, only, ref box, x0, x1, z0, z1, ref complete);
                break;

            case OpBackfill:
                ApplyBackfill(op, only, ref box, x0, x1, z0, z1, ref complete);
                break;

            case OpPit:
                ApplyPit(op, only, ref box, x0, x1, z0, z1, ref complete);
                break;

            case OpRamp:
                ApplyRamp(op, only, ref box, x0, x1, z0, z1, ref complete);
                break;

            case OpPath:
                ApplyPath(op, only, ref box, x0, x1, z0, z1, ref complete);
                break;

            case OpPaint:
                ApplyPaint(op, only, ref box, x0, x1, z0, z1, ref complete);
                break;
        }

        return complete;
    }

    // Glattes Wertrauschen (0 bis 1) fuer den Pfadrand: zwei Groessen (ca. 2,5 m und 1 m).
    static float PathEdgeNoise(float wx, float wz)
    {
        return Mathf.Clamp01(ValueNoise2(wx / 2.5f, wz / 2.5f) * 0.65f + ValueNoise2(wx / 1f + 31.7f, wz / 1f + 12.3f) * 0.35f);
    }

    static float HashCell(int ix, int iz)
    {
        uint h = unchecked((uint)(ix * 73856093) ^ (uint)(iz * 19349663));
        h ^= h >> 13;
        h = unchecked(h * 1274126177u);
        h ^= h >> 16;
        return (h & 0xFFFF) / 65535f;
    }

    static float ValueNoise2(float x, float z)
    {
        int ix = Mathf.FloorToInt(x);
        int iz = Mathf.FloorToInt(z);
        float fx = x - ix;
        float fz = z - iz;
        fx = fx * fx * (3f - 2f * fx);
        fz = fz * fz * (3f - 2f * fz);

        float a = HashCell(ix, iz);
        float b = HashCell(ix + 1, iz);
        float c = HashCell(ix, iz + 1);
        float d = HashCell(ix + 1, iz + 1);

        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fz);
    }

    // Pfad: Auf der Spur wird die oberste Gras-Schicht zu Erde, und die Oberflaeche sinkt ein kleines Stueck ein.
    // Am Rand geht beides weich zurueck. Erz, Stein und Kohle bleiben unveraendert, nur Gras wird Erde.
    void ApplyPath(Op op, Column only, ref PointBox box,
                   int x0, int x1, int z0, int z1, ref bool complete)
    {
        Quaternion inverse = Quaternion.Euler(0f, -op.yaw, 0f);

        Vector3 c = op.c;
        float halfLen = op.half.x;
        float halfWidth = op.half.y;
        float groove = op.p0;
        // Der weiche Rand ist mindestens anderthalb Zellen breit (bei kleinen Zellen sonst eine harte Kante).
        float soft = Mathf.Max(op.p1, 0.05f, cellSize * 1.5f);

        // So tief unter der Oberflaeche (Meter) wirkt die Rille (nimmt nach unten ab).
        const float GrooveDepth = 1.5f;

        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                Column col = OpColumn(x, z, only, ref complete);

                if (col == null)
                    continue;

                Vector3 off = inverse * new Vector3(x * cellSize - c.x, 0f, z * cellSize - c.z);

                float along = Mathf.Max(0f, Mathf.Abs(off.x) - halfLen);
                float lateral = Mathf.Max(0f, Mathf.Abs(off.z) - halfWidth);
                float dist = Mathf.Sqrt(along * along + lateral * lateral);
                float t = 1f - Mathf.SmoothStep(0f, 1f, dist / soft);

                if (t <= 0.001f)
                    continue;

                int b = ((z & Mask) * PY) * ChunkCells + (x & Mask);

                // Oberflaeche dieser Spalte: der oberste feste Punkt plus seine Dichte (Abstand zur Oberflaeche).
                int top = -1;

                for (int y = PY - 1; y >= 2; y--)
                {
                    if (col.d[b + y * ChunkCells] > 0f)
                    {
                        top = y;
                        break;
                    }
                }

                if (top < 0)
                    continue;

                float surface = top * cellSize + col.d[b + top * ChunkCells];
                int yLow = Mathf.Max(2, Mathf.FloorToInt((surface - GrooveDepth) / cellSize));

                for (int y = top; y >= yLow; y--)
                {
                    int index = b + y * ChunkCells;
                    float old = col.d[index];

                    if (old <= 0f)
                        continue;

                    float depth = surface - y * cellSize;
                    bool changed = false;

                    // Material: Gras wird Erde. Die Schwelle schwankt pro Gitterpunkt zufaellig (0,2 bis 0,8), dadurch
                    // franst der Rand der Spur unregelmaessig aus statt eine gerade, harte Linie zu bilden.
                    // Weiches, zusammenhaengendes Rauschen (statt Zufall pro Punkt): Der Rand franst in Flecken und Buchten aus,
                    // nicht in einzelnen Punkten.
                    float edgeNoise = PathEdgeNoise(x * cellSize, z * cellSize);

                    if (t >= Mathf.Lerp(0.08f, 0.92f, edgeNoise) && depth < grassDepthMeters + cellSize && col.m[index] == (byte)BlockType.Grass)
                    {
                        col.m[index] = (byte)BlockType.Dirt;
                        changed = true;
                    }

                    // Rille: Dichte senken, nach unten schwaecher.
                    if (groove > 0f)
                    {
                        float k = Mathf.Clamp01(1f - depth / GrooveDepth);
                        float now = old - groove * t * k;

                        if (!Mathf.Approximately(now, old))
                        {
                            col.d[index] = now;

                            if (now <= 0f)
                                col.m[index] = 0;

                            changed = true;
                        }
                    }

                    if (changed)
                        box.Add(x, y, z);
                }
            }
        }
    }

    // Tagebau-Grube: Alles oberhalb der Abbauhoehe wird innerhalb der Ellipse abgetragen, am Rand weich als
    // Boeschung. Es wird nur abgetragen (nichts aufgefuellt), die Materialien darunter bleiben (Stein, Kohle ...).
    void ApplyPit(Op op, Column only, ref PointBox box,
                  int x0, int x1, int z0, int z1, ref bool complete)
    {
        Quaternion inverse = Quaternion.Euler(0f, -op.yaw, 0f);

        Vector3 c = op.c;
        Vector2 half = op.half;
        float baseY = op.p0;
        float blend = Mathf.Max(op.p1, 0.01f);
        float minHalf = Mathf.Max(0.5f, Mathf.Min(half.x, half.y));

        // Ab 2 m unter der Abbauhoehe bis ganz nach oben (die Weltboden-Ebenen bleiben).
        int y0 = Mathf.Max(2, Mathf.FloorToInt((baseY - 2f) / cellSize));
        int y1 = PY - 1;

        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                Column col = OpColumn(x, z, only, ref complete);

                if (col == null)
                    continue;

                Vector3 off = inverse * new Vector3(x * cellSize - c.x, 0f, z * cellSize - c.z);

                // Normierter Abstand zur Ellipse: 1 = Rand.
                float e = Mathf.Sqrt((off.x * off.x) / Mathf.Max(0.01f, half.x * half.x) +
                                     (off.z * off.z) / Mathf.Max(0.01f, half.y * half.y));

                float t = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Max(0f, e - 1f) * minHalf / blend);

                if (t <= 0.001f)
                    continue;

                int b = ((z & Mask) * PY) * ChunkCells + (x & Mask);

                for (int y = y0; y <= y1; y++)
                {
                    int index = b + y * ChunkCells;

                    float plane = baseY - y * cellSize;   // + unter der Ebene, - darueber
                    float old = col.d[index];

                    if (plane >= old)
                        continue;

                    float now = Mathf.Lerp(old, plane, t);

                    if (Mathf.Approximately(now, old))
                        continue;

                    col.d[index] = now;

                    if (now <= 0f)
                        col.m[index] = 0;

                    box.Add(x, y, z);
                }
            }
        }
    }

    // Rampe in die Grube: Eine Fahrspur, deren Boden von der Grubensohle nach aussen mit gleichmaessiger Steigung
    // ansteigt, bis sie die Oberflaeche erreicht. Alles darueber wird abgetragen (seitlich als Boeschung).
    void ApplyRamp(Op op, Column only, ref PointBox box,
                   int x0, int x1, int z0, int z1, ref bool complete)
    {
        Quaternion inverse = Quaternion.Euler(0f, -op.yaw, 0f);

        Vector3 c = op.c;
        float s0 = c.y;
        float reach = op.half.x;
        float halfWidth = op.half.y;
        float baseY = op.p0;
        float blend = Mathf.Max(op.p1, 0.01f);
        float gradient = op.p2;

        int y0 = Mathf.Max(2, Mathf.FloorToInt((baseY - 2f) / cellSize));
        int y1 = PY - 1;

        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                Column col = OpColumn(x, z, only, ref complete);

                if (col == null)
                    continue;

                Vector3 off = inverse * new Vector3(x * cellSize - c.x, 0f, z * cellSize - c.z);

                if (off.x < 0f || off.x > reach)
                    continue;

                float lateral = Mathf.Max(0f, Mathf.Abs(off.z) - halfWidth);
                float t = 1f - Mathf.SmoothStep(0f, 1f, lateral / blend);

                if (t <= 0.001f)
                    continue;

                // Hoehe der Fahrbahn an dieser Stelle: unten flach, dann gleichmaessig ansteigend.
                float level = baseY + gradient * Mathf.Max(0f, off.x - s0);

                int b = ((z & Mask) * PY) * ChunkCells + (x & Mask);

                for (int y = y0; y <= y1; y++)
                {
                    int index = b + y * ChunkCells;

                    float plane = level - y * cellSize;
                    float old = col.d[index];

                    if (plane >= old)
                        continue;

                    float now = Mathf.Lerp(old, plane, t);

                    if (Mathf.Approximately(now, old))
                        continue;

                    col.d[index] = now;

                    if (now <= 0f)
                        col.m[index] = 0;

                    box.Add(x, y, z);
                }
            }
        }
    }

    void ApplyDig(Op op, Column only, float[] volumes, ref PointBox box,
                  int x0, int x1, int z0, int z1, ref bool complete)
    {
        Vector3 c = op.c;
        float radius = op.p0;

        // Die beiden untersten Ebenen (Weltboden) bleiben unberuehrt.
        int y0 = Mathf.Max(2, Mathf.FloorToInt((c.y - radius) / cellSize) - 1);
        int y1 = Mathf.Min(PY - 1, Mathf.CeilToInt((c.y + radius) / cellSize) + 1);

        float cellVolume = cellSize * cellSize * cellSize;

        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                Column col = OpColumn(x, z, only, ref complete);

                if (col == null)
                    continue;

                int b = ((z & Mask) * PY) * ChunkCells + (x & Mask);

                for (int y = y0; y <= y1; y++)
                {
                    Vector3 p = new Vector3(x, y, z) * cellSize;

                    // Abstand zur Kugeloberflaeche: negativ = innerhalb der Kugel.
                    float cut = (p - c).magnitude - radius;

                    int index = b + y * ChunkCells;
                    float old = col.d[index];

                    // Neuer Wert = der kleinere von beiden (Gelaende MINUS Kugel).
                    if (cut >= old)
                        continue;

                    // Entfernte Menge dem Material dieses Punktes zuordnen.
                    if (volumes != null)
                    {
                        float removed = (Occupancy(old) - Occupancy(cut)) * cellVolume;

                        if (removed > 0f && old > 0f)
                            volumes[col.m[index]] += removed;
                    }

                    col.d[index] = cut;
                    box.Add(x, y, z);
                }
            }
        }
    }

    void ApplyFlatten(Op op, Column only, ref PointBox box,
                      int x0, int x1, int z0, int z1, ref bool complete)
    {
        Quaternion inverse = Quaternion.Euler(0f, -op.yaw, 0f);

        Vector3 c = op.c;
        Vector2 half = op.half;
        float baseY = op.p0;
        float blend = op.p1;

        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                Column col = OpColumn(x, z, only, ref complete);

                if (col == null)
                    continue;

                // Abstand dieser Spalte zur (gedrehten) Rechteck-Grundflaeche.
                Vector3 off = inverse * new Vector3(x * cellSize - c.x, 0f, z * cellSize - c.z);

                float ex = Mathf.Max(Mathf.Abs(off.x) - half.x, 0f);
                float ez = Mathf.Max(Mathf.Abs(off.z) - half.y, 0f);
                float dist = Mathf.Sqrt(ex * ex + ez * ez);

                // 1 innerhalb der Flaeche, am Rand weich auf 0 abfallend.
                float t = 1f - Mathf.SmoothStep(0f, 1f, dist / Mathf.Max(blend, 0.01f));

                if (t <= 0.001f)
                    continue;

                int b = ((z & Mask) * PY) * ChunkCells + (x & Mask);

                // Hoehenbereich PRO SPALTE: von 2 m unter der tieferen der beiden Hoehen (Zielhoehe, aktuelle Oberflaeche)
                // bis 1 m ueber der hoeheren. So wird ein Huegel ganz abgetragen (keine ueberhaengende Platte)
                // und eine Senke bis zum Grund aufgefuellt (kein Hohlraum unter einer schwebenden Platte).
                // Tiefer liegende Hoehlen bleiben unberuehrt. (Die Weltboden-Ebenen bleiben.)
                float natural = SurfaceLocalY(col, x & Mask, z & Mask);
                int y0 = Mathf.Max(2, Mathf.FloorToInt((Mathf.Min(baseY, natural) - 2f) / cellSize));
                int y1 = Mathf.Min(PY - 1, Mathf.CeilToInt((Mathf.Max(baseY + 3f, natural) + 1f) / cellSize));

                // Material der obersten festen Stelle VOR dem Einebnen merken: Liegt die Maschine auf Stein, Sand, Erz usw.,
                // soll der Boden dort nicht zu Gras werden (nur echte Grasflaechen bekommen Gras).
                byte topMaterial = (byte)BlockType.Grass;

                for (int yy = PY - 1; yy >= 2; yy--)
                {
                    if (col.d[b + yy * ChunkCells] > 0f)
                    {
                        topMaterial = col.m[b + yy * ChunkCells];
                        break;
                    }
                }

                bool grassGround = topMaterial == (byte)BlockType.Grass || topMaterial == 0;

                for (int y = y0; y <= y1; y++)
                {
                    int index = b + y * ChunkCells;

                    float plane = baseY - y * cellSize;   // + unter der Ebene, - darueber
                    float old = col.d[index];
                    float now = Mathf.Lerp(old, plane, t);

                    if (Mathf.Approximately(now, old))
                        continue;

                    col.d[index] = now;

                    // Neu aufgefuellte oder oberste Punkte: Gras bzw. Erde.
                    // Aufgefuellte Punkte bekommen im Randbereich bewusst grosszuegig Gras
                    // (eine Zelle Toleranz), damit am Rand keine braunen Erdstreifen
                    // an der Oberflaeche sichtbar werden.
                    float grassLimit = grassDepthMeters + cellSize;

                    // "lowered": Hier wurde die Oberflaeche abgetragen; die frisch freigelegte
                    // oberste Schicht soll Gras sein (sonst blitzt braune Erde auf).
                    bool lowered = old - now > 0.1f;

                    if (now > 0f &&
                        (old <= 0f || (t > 0.5f && plane < grassDepthMeters) || (lowered && now < grassLimit)))
                    {
                        bool shallow = (t > 0.5f || old <= 0f) ? plane < grassLimit : now < grassLimit;

                        if (grassGround)
                        {
                            col.m[index] = (byte)(shallow
                                ? BlockType.Grass
                                : BlockType.Dirt);
                        }
                        else if (old <= 0f)
                        {
                            // Aufgefuellt auf Stein/Sand/Erz: das Material der Umgebung uebernehmen statt Gras.
                            col.m[index] = topMaterial;
                        }
                        // sonst: vorhandenes Material (Stein, Sand ...) bleibt unveraendert.
                    }
                    else if (now <= 0f)
                    {
                        col.m[index] = 0;
                    }

                    box.Add(x, y, z);
                }
            }
        }
    }

    void ApplyBackfill(Op op, Column only, ref PointBox box,
                       int x0, int x1, int z0, int z1, ref bool complete)
    {
        Quaternion inverse = Quaternion.Euler(0f, -op.yaw, 0f);

        Vector3 c = op.c;
        Vector2 half = op.half;
        float level = op.p0;
        float reach = op.p1;
        float slope = op.p2;

        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                Column col = OpColumn(x, z, only, ref complete);

                if (col == null)
                    continue;

                Vector3 off = inverse * new Vector3(x * cellSize - c.x, 0f, z * cellSize - c.z);

                float ex = Mathf.Max(Mathf.Abs(off.x) - half.x, 0f);
                float ez = Mathf.Max(Mathf.Abs(off.z) - half.y, 0f);
                float dist = Mathf.Sqrt(ex * ex + ez * ez);

                // Unter der Flaeche selbst hat das Einebnen schon gearbeitet.
                if (dist <= 0f || dist >= reach)
                    continue;

                int lx = x & Mask;
                int lz = z & Mask;

                // Urspruengliche Gelaendehoehe dieser Spalte (lokal).
                float natural = SurfaceLocalY(col, lx, lz);

                // Zielhoehe: dem Gelaende folgen, aber hoechstens "slope" pro Meter Abstand
                // vom Niveau der Flaeche entfernt.
                float allowed = slope * dist;
                float target = level + Mathf.Clamp(natural - level, -allowed, allowed);

                if (Mathf.Abs(target - natural) < 0.005f)
                    continue;

                bool fill = target > natural;

                int y0 = Mathf.Max(2, Mathf.FloorToInt((Mathf.Min(target, natural) - 1f) / cellSize));
                int y1 = Mathf.Min(PY - 1, Mathf.CeilToInt((Mathf.Max(target, natural) + 1f) / cellSize));

                int b = (lz * PY) * ChunkCells + lx;

                for (int y = y0; y <= y1; y++)
                {
                    int index = b + y * ChunkCells;

                    float plane = target - y * cellSize;   // + unter der Zielhoehe, - darueber
                    float old = col.d[index];

                    if (fill)
                    {
                        // Nur auffuellen.
                        if (plane <= old)
                            continue;
                    }
                    else
                    {
                        // Frisch freigelegte Erde direkt unter der neuen Oberflaeche wird Gras.
                        if (plane > 0f && plane < grassDepthMeters + cellSize && old > 0f &&
                            col.m[index] == (byte)BlockType.Dirt)
                        {
                            col.m[index] = (byte)BlockType.Grass;
                            box.Add(x, y, z);
                        }

                        // Abtragen: nur ueber der Zielhoehe, darunter bleibt alles.
                        if (plane >= 0f || plane >= old)
                            continue;
                    }

                    col.d[index] = plane;

                    if (plane > 0f && old <= 0f)
                    {
                        col.m[index] = (byte)(plane < grassDepthMeters + cellSize
                            ? BlockType.Grass
                            : BlockType.Dirt);
                    }
                    else if (plane <= 0f)
                    {
                        col.m[index] = 0;
                    }

                    box.Add(x, y, z);
                }
            }
        }
    }

    // Merkt alle Chunks vor, die von geaenderten Punkten beeinflusst werden.
    // (Ein Punkt beeinflusst Zellen und Kanten bis einen Schritt ausserhalb.)
    void MarkDirtyRange(PointBox box)
    {
        int cx0 = (box.minX - 1) >> Shift;
        int cx1 = (box.maxX + 1) >> Shift;
        int cz0 = (box.minZ - 1) >> Shift;
        int cz1 = (box.maxZ + 1) >> Shift;

        int cy0 = Mathf.Max(0, (box.minY - 1) >> Shift);
        int cy1 = Mathf.Min(chunksY - 1, (box.maxY + 1) >> Shift);

        for (int cz = cz0; cz <= cz1; cz++)
        {
            for (int cx = cx0; cx <= cx1; cx++)
            {
                Column col = GetColumn(cx, cz);

                if (col == null)
                    continue;

                // Merken, dass sich diese Spalte veraendert hat (Meshes, die gerade im Hintergrund entstehen, werden dann nachgebessert).
                col.editStamp = ++editCounter;

                // Chunks ohne Mesh bekommen es spaeter ohnehin mit den neuen Werten.
                if (col.chunks == null)
                    continue;

                for (int cy = cy0; cy <= cy1; cy++)
                {
                    Chunk ch = col.chunks[cy];

                    if (ch != null)
                        dirtyChunks.Add(ch);
                }
            }
        }
    }

    // ---------- Speichern und Laden ----------

    // Anzahl Chunks, die noch (neu) berechnet werden muessen: geaenderte Chunks plus die
    // noch fehlenden Spalten rund um den Spieler bzw. die Vorladepunkte.
    public int PendingChunks
    {
        get
        {
            int n = dirtyChunks.Count;

            if (player != null && player.gameObject.activeInHierarchy)
                n += CountUnmeshedAround(player.position, UrgentRadius);

            for (int i = 0; i < preloads.Count; i++)
                n += CountUnmeshedAround(preloads[i].pos, preloads[i].radius);

            return n;
        }
    }

    // Kennung der Welt: Ein Spielstand passt nur zur gleichen Welt.
    // ("s1" = Streaming-Format, die Veraenderungen werden als Op-Log gespeichert.)
    public string WorldSignature
    {
        get
        {
            string size = infiniteWorld ? "inf" : (chunksX + "x" + chunksY + "x" + chunksZ);

            if (infiniteWorld)
                size = "inf" + chunksY;

            return seed + ":" + size + ":"
                + cellSize.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ":s1";
        }
    }

    const int OpLogMagic = 0x3130504F;   // "OP01"

    // Schreibt alle Veraenderungen (Graben, Einebnen, Boeschung) in der Reihenfolge, in der sie passiert sind.
    public void WriteChanges(System.IO.BinaryWriter w)
    {
        w.Write(OpLogMagic);
        w.Write(ops.Count);

        for (int i = 0; i < ops.Count; i++)
        {
            Op op = ops[i];

            w.Write(op.type);
            w.Write(op.c.x);
            w.Write(op.c.y);
            w.Write(op.c.z);
            w.Write(op.half.x);
            w.Write(op.half.y);
            w.Write(op.yaw);
            w.Write(op.p0);
            w.Write(op.p1);
            w.Write(op.p2);
        }

        // Abbau der Vorkommen (Dorfabbau und Spieler).
        w.Write(ore != null);

        if (ore != null)
            ore.Write(w);
    }

    // Stellt die Welt aus dem Op-Log her: Alles wird verworfen und mit den gespeicherten
    // Veraenderungen neu aufgebaut (die Spalten entstehen dabei nach und nach neu).
    public bool ReadChanges(System.IO.BinaryReader r)
    {
        if (r.ReadInt32() != OpLogMagic)
            return false;

        int count = r.ReadInt32();

        if (count < 0 || count > 50000000)
            return false;

        List<Op> list = new List<Op>(Mathf.Min(count, 100000));

        for (int i = 0; i < count; i++)
        {
            Op op = new Op();

            op.type = r.ReadByte();
            op.c = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            op.half = new Vector2(r.ReadSingle(), r.ReadSingle());
            op.yaw = r.ReadSingle();
            op.p0 = r.ReadSingle();
            op.p1 = r.ReadSingle();
            op.p2 = r.ReadSingle();

            if (op.type < OpDig || op.type > OpRamp)
                return false;

            list.Add(op);
        }

        // Abbau der Vorkommen.
        bool hasDeposits = r.ReadBoolean();

        if (hasDeposits && ore != null)
            ore.Read(r);
        else if (hasDeposits)
            OreDeposits.SkipState(r);
        else if (ore != null)
            ore.Clear();

        lastPitCut.Clear();

        ResetTerrain(list);

        return true;
    }

    // Wirft alle geladenen Spalten weg und uebernimmt ein neues Op-Log.
    void ResetTerrain(List<Op> newOps)
    {
        foreach (Column col in columns.Values)
            UnmeshColumn(col);

        columns.Clear();
        dirtyChunks.Clear();
        queue.Clear();
        queueIndex = 0;
        columnOps.Clear();

        // Alles, was gerade im Hintergrund berechnet wird, gehoert zur alten Welt und wird verworfen.
        worldEpoch++;
        columnsInFlight.Clear();

        ops = newOps;

        for (int i = 0; i < ops.Count; i++)
            RegisterOp(i);

        // Sofort neu planen.
        nextRefresh = 0f;
    }

    // Berechnet alle vorgemerkten Chunks sofort neu (z. B. direkt nach dem Graben).
    public void RebuildDirtyNow()
    {
        if (dirtyChunks.Count == 0)
            return;

        rebuildList.Clear();
        rebuildList.AddRange(dirtyChunks);
        dirtyChunks.Clear();

        foreach (Chunk c in rebuildList)
        {
            RebuildChunk(c);
            NotifyTerrainChanged(c);
        }
    }

    void Update()
    {
        // Nachladen und Entladen rund um den Spieler.
        float budget = (!IsReady || preloads.Count > 0) ? loadMillisecondsPerFrame : maxMillisecondsPerFrame;
        StreamStep(budget);

        if (dirtyChunks.Count == 0)
            return;

        // Rest, der nicht sofort neu berechnet wurde, kommt hier nach und nach dran.
        rebuildList.Clear();

        foreach (Chunk c in dirtyChunks)
        {
            rebuildList.Add(c);

            if (rebuildList.Count >= rebuildChunksPerFrame)
                break;
        }

        // Zeitbudget: Nach jedem Chunk pruefen. Nicht fertige bleiben "dirty" und kommen im naechsten Bild dran.
        System.Diagnostics.Stopwatch rebuildWatch = System.Diagnostics.Stopwatch.StartNew();

        foreach (Chunk c in rebuildList)
        {
            dirtyChunks.Remove(c);
            RebuildChunk(c);
            NotifyTerrainChanged(c);

            if (rebuildWatch.Elapsed.TotalMilliseconds > rebuildMillisecondsPerFrame)
                break;
        }
    }

    // =====================================================================
    //  Mesh-Bau (Surface Nets)
    // =====================================================================

    static int ScratchIndex(int sx, int sy, int sz)
    {
        return sx + Sc * (sy + Sc * sz);
    }

    // Alles, was zum Berechnen EINES Chunk-Meshes gebraucht wird (Zwischenspeicher + Ergebnislisten).
    // Jeder Auftrag im Hintergrund bekommt seinen eigenen, der Hauptthread hat einen weiteren fuer sofortige Neuberechnungen.
    // Die Berechnung (Build) benutzt keine Unity-Objekte und darf deshalb in einem Thread laufen.
    class MeshBuilder
    {
        readonly VoxelWorld w;

        // Eingabe: die 18 x 18 x 18 Punkte (wird im Hauptthread mit FillScratch gefuellt)
        public readonly float[] density = new float[Sc * Sc * Sc];
        public readonly byte[] material = new byte[Sc * Sc * Sc];

        // Zwischenspeicher der Berechnung
        readonly Cell[] cellCache = new Cell[(ChunkCells + 1) * (ChunkCells + 1) * (ChunkCells + 1)];
        readonly float[] cornerDensity = new float[8];

        // Ergebnis
        public readonly List<Vector3> verts = new List<Vector3>();
        public readonly List<Vector3> normals = new List<Vector3>();
        public readonly List<Color> colors = new List<Color>();     // Gewichte Gras/Erde/Stein/Kohle
        public readonly List<Vector2> uvs = new List<Vector2>();    // x = Gewicht Eisen
        public readonly List<int> triangles = new List<int>();

        // Auftragsdaten
        public int cx, cy, cz;
        public Column column;
        public int colGen, epoch, stamp;
        public System.Exception error;

        public MeshBuilder(VoxelWorld world)
        {
            w = world;
        }

        // Berechnet das Mesh des Chunks (cx, cy, cz) aus den Punkten in density/material.
        public void Build()
        {
            verts.Clear();
            normals.Clear();
            colors.Clear();
            uvs.Clear();
            triangles.Clear();

            int x0 = cx * ChunkCells;
            int y0 = cy * ChunkCells;
            int z0 = cz * ChunkCells;

            int span = ChunkCells + 1;   // Zellen im Zwischenspeicher pro Achse
            int cellsY = w.CellsY;

            // 1) Alle Zellen berechnen, die dieser Chunk braucht: auch eine Reihe
            //    ausserhalb (Index -1), weil Flaechen an den Chunk-Raendern die
            //    Eckpunkte der Nachbarzellen benutzen.
            for (int lz = 0; lz < span; lz++)
            {
                for (int ly = 0; ly < span; ly++)
                {
                    for (int lx = 0; lx < span; lx++)
                    {
                        int gx = x0 - 1 + lx;
                        int gy = y0 - 1 + ly;
                        int gz = z0 - 1 + lz;

                        int cacheIndex = (lz * span + ly) * span + lx;

                        // Ausserhalb der Welt gibt es keine Zellen.
                        if (gy < 0 || gy >= cellsY || !w.PointInWorld(gx, gz))
                        {
                            cellCache[cacheIndex] = new Cell();
                            continue;
                        }

                        cellCache[cacheIndex] = ComputeCell(lx, ly, lz);
                    }
                }
            }

            // 2) Flaechen: Fuer jede Gitterkante, an der die Oberflaeche vorbeigeht
            //    (fester und leerer Punkt), entsteht ein Viereck aus den vier
            //    Zellen um die Kante. Dieser Chunk uebernimmt die Kanten, die in
            //    ihm starten.
            for (int lz = 0; lz < ChunkCells; lz++)
            {
                for (int ly = 0; ly < ChunkCells; ly++)
                {
                    for (int lx = 0; lx < ChunkCells; lx++)
                    {
                        bool solidHere = density[ScratchIndex(lx + 1, ly + 1, lz + 1)] > 0f;

                        for (int axis = 0; axis < 3; axis++)
                        {
                            bool solidThere = density[ScratchIndex(
                                lx + 1 + (axis == 0 ? 1 : 0),
                                ly + 1 + (axis == 1 ? 1 : 0),
                                lz + 1 + (axis == 2 ? 1 : 0))] > 0f;

                            if (solidHere == solidThere)
                                continue;

                            // Die vier Zellen um die Kante (Nummern im Zwischenspeicher).
                            int i0 = CachedIndex(lx, ly, lz, span, axis, 0);
                            int i1 = CachedIndex(lx, ly, lz, span, axis, 1);
                            int i2 = CachedIndex(lx, ly, lz, span, axis, 2);
                            int i3 = CachedIndex(lx, ly, lz, span, axis, 3);

                            if (!cellCache[i0].valid || !cellCache[i1].valid ||
                                !cellCache[i2].valid || !cellCache[i3].valid)
                                continue;

                            // Das Viereck aus den vier Zellen um die Kante ("aussen" zeigt vom
                            // festen zum leeren Punkt).
                            AddQuad(i0, i1, i2, i3, axis, solidHere);
                        }
                    }
                }
            }
        }

        // Berechnet den Eckpunkt einer Zelle (falls die Oberflaeche sie schneidet).
        // (sx, sy, sz) = Zelle im Zwischenspeicher; der Punkt wird relativ zum Chunk abgelegt.
        Cell ComputeCell(int sx, int sy, int sz)
        {
            Cell cell = new Cell();

            // Dichte der 8 Ecken lesen und merken, welche fest sind.
            int mask = 0;

            for (int i = 0; i < 8; i++)
            {
                float d = density[ScratchIndex(
                    sx + (i & 1),
                    sy + ((i >> 1) & 1),
                    sz + ((i >> 2) & 1))];

                cornerDensity[i] = d;

                if (d > 0f)
                    mask |= 1 << i;
            }

            // Alles fest oder alles Luft: die Oberflaeche geht nicht hindurch.
            if (mask == 0 || mask == 255)
                return cell;

            // Eckpunkt = Mittelwert aller Stellen, an denen die Oberflaeche eine
            // Kante der Zelle kreuzt.
            Vector3 sum = Vector3.zero;
            int count = 0;

            for (int e = 0; e < 12; e++)
            {
                int a = EdgeCorners[e, 0];
                int b = EdgeCorners[e, 1];

                bool solidA = ((mask >> a) & 1) == 1;
                bool solidB = ((mask >> b) & 1) == 1;

                if (solidA == solidB)
                    continue;

                // Wo zwischen den beiden Ecken wechselt der Wert das Vorzeichen?
                float t = cornerDensity[a] / (cornerDensity[a] - cornerDensity[b]);

                Vector3 pa = new Vector3(a & 1, (a >> 1) & 1, (a >> 2) & 1);
                Vector3 pb = new Vector3(b & 1, (b >> 1) & 1, (b >> 2) & 1);

                sum += Vector3.Lerp(pa, pb, t);
                count++;
            }

            Vector3 local = sum / count;

            // Der Zwischenspeicher beginnt eine Zelle vor dem Chunk (daher -1).
            cell.pos = new Vector3(sx - 1 + local.x, sy - 1 + local.y, sz - 1 + local.z) * w.cellSize;

            // Glatte Flaechenrichtung: zeigt dorthin, wo die Dichte abnimmt.
            float[] d8 = cornerDensity;

            Vector3 gradient = new Vector3(
                (d8[1] + d8[3] + d8[5] + d8[7]) - (d8[0] + d8[2] + d8[4] + d8[6]),
                (d8[2] + d8[3] + d8[6] + d8[7]) - (d8[0] + d8[1] + d8[4] + d8[5]),
                (d8[4] + d8[5] + d8[6] + d8[7]) - (d8[0] + d8[1] + d8[2] + d8[3]));

            Vector3 normal = -gradient;

            cell.normal = normal.sqrMagnitude > 1e-8f ? normal.normalized : Vector3.up;

            // Material-Gewichte: Jeder feste Eckpunkt bringt sein Material ein, und
            // zwar umso staerker, je naeher der Eckpunkt der Zelle am Eckpunkt
            // (trilineare Gewichtung). So geht ein Material weich ins naechste ueber.
            float wGrass = 0f, wDirt = 0f, wStone = 0f, wCoal = 0f, wIron = 0f;

            for (int i = 0; i < 8; i++)
            {
                if (((mask >> i) & 1) == 0)
                    continue;

                float wx = (i & 1) == 1 ? local.x : 1f - local.x;
                float wy = ((i >> 1) & 1) == 1 ? local.y : 1f - local.y;
                float wz = ((i >> 2) & 1) == 1 ? local.z : 1f - local.z;

                float weight = wx * wy * wz + 0.0001f;

                byte m = material[ScratchIndex(
                    sx + (i & 1),
                    sy + ((i >> 1) & 1),
                    sz + ((i >> 2) & 1))];

                switch ((BlockType)m)
                {
                    case BlockType.Grass: wGrass += weight; break;
                    case BlockType.Dirt:  wDirt += weight; break;
                    case BlockType.Coal:  wCoal += weight; break;
                    case BlockType.Iron:  wIron += weight; break;
                    default:              wStone += weight; break;
                }
            }

            float sumWeights = wGrass + wDirt + wStone + wCoal + wIron;

            cell.weights = new Vector4(wGrass, wDirt, wStone, wCoal) / sumWeights;
            cell.iron = wIron / sumWeights;
            cell.vertex = -1;
            cell.valid = true;

            return cell;
        }

        // Nummer einer der vier Zellen um eine Kante im Zwischenspeicher.
        static int CachedIndex(int lx, int ly, int lz, int span, int axis, int which)
        {
            int ix = lx + 1 + QuadCells[axis, which, 0];
            int iy = ly + 1 + QuadCells[axis, which, 1];
            int iz = lz + 1 + QuadCells[axis, which, 2];

            return (iz * span + iy) * span + ix;
        }

        // Traegt den Eckpunkt einer Zelle ins Mesh ein (nur beim ersten Mal) und
        // gibt seine Nummer zurueck. So teilen sich benachbarte Dreiecke ihre
        // Eckpunkte, und die Flaeche wird glatt beleuchtet.
        int GetVertex(int cacheIndex)
        {
            if (cellCache[cacheIndex].vertex >= 0)
                return cellCache[cacheIndex].vertex;

            Cell cell = cellCache[cacheIndex];

            int index = verts.Count;

            verts.Add(cell.pos);
            normals.Add(cell.normal);
            colors.Add(new Color(cell.weights.x, cell.weights.y, cell.weights.z, cell.weights.w));
            uvs.Add(new Vector2(cell.iron, 0f));

            cellCache[cacheIndex].vertex = index;

            return index;
        }

        // Fuegt das Viereck um eine Gitterkante als zwei Dreiecke hinzu.
        //
        // WICHTIG: Die Umlaufrichtung wird EINMAL fuer das ganze Viereck aus dem idealen Gitter
        // bestimmt, nicht fuer jedes Dreieck einzeln aus den verschobenen Eckpunkten. An scharfen
        // Kanten (z. B. am Rand eines frisch gegrabenen Lochs) sind die vier Eckpunkte verdreht;
        // wuerde man jedes Dreieck einzeln ausrichten, bekaeme eines davon die falsche Richtung.
        // Solche umgedrehten Dreiecke sind unsichtbar (Rueckseite), werfen aber dunkle Schatten
        // und wirken wie durchsichtige Spitzen im Gelaende.
        void AddQuad(int i0, int i1, int i2, int i3, int axis, bool solidHere)
        {
            Vector3 p0 = new Vector3(QuadCells[axis, 0, 0], QuadCells[axis, 0, 1], QuadCells[axis, 0, 2]);
            Vector3 p1 = new Vector3(QuadCells[axis, 1, 0], QuadCells[axis, 1, 1], QuadCells[axis, 1, 2]);
            Vector3 p2 = new Vector3(QuadCells[axis, 2, 0], QuadCells[axis, 2, 1], QuadCells[axis, 2, 2]);

            // Sollrichtung (Unity: die Flaeche zeigt dorthin, wohin Cross(b - a, c - a) zeigt).
            Vector3 ideal = Vector3.Cross(p1 - p0, p2 - p0);
            float outward = solidHere ? 1f : -1f;

            int a = i0, b = i1, c = i2, d = i3;

            // Zeigt der Umlauf nach innen, wird er fuer das ganze Viereck umgekehrt.
            if (ideal[axis] * outward < 0f)
            {
                b = i3;
                d = i1;
            }

            // Die kuerzere Diagonale waehlen: ergibt weniger spitze, verdrehte Dreiecke.
            float diagonalAC = (cellCache[a].pos - cellCache[c].pos).sqrMagnitude;
            float diagonalBD = (cellCache[b].pos - cellCache[d].pos).sqrMagnitude;

            if (diagonalAC <= diagonalBD)
            {
                AddTriangle(a, b, c);
                AddTriangle(a, c, d);
            }
            else
            {
                AddTriangle(b, c, d);
                AddTriangle(b, d, a);
            }
        }

        // Fuegt ein Dreieck hinzu (die Richtung ist schon durch AddQuad festgelegt).
        void AddTriangle(int a, int b, int c)
        {
            Vector3 n = Vector3.Cross(
                cellCache[b].pos - cellCache[a].pos,
                cellCache[c].pos - cellCache[a].pos);

            // Entartetes Dreieck (keine Flaeche): ueberspringen.
            if (n.sqrMagnitude < 1e-10f)
                return;

            triangles.Add(GetVertex(a));
            triangles.Add(GetVertex(b));
            triangles.Add(GetVertex(c));
        }
    }

    // Kopiert die 18 x 18 x 18 Punkte, die ein Chunk braucht, aus den Spalten in den Zwischenspeicher des Builders.
    // Punkte ausserhalb der Welt (oder der Hoehe) zaehlen als Luft. Nur im Hauptthread (liest die Spalten).
    void FillScratch(MeshBuilder b)
    {
        int x0 = b.cx * ChunkCells - 1;
        int y0 = b.cy * ChunkCells - 1;
        int z0 = b.cz * ChunkCells - 1;

        float air = -cellSize * 0.5f;

        for (int sz = 0; sz < Sc; sz++)
        {
            int gz = z0 + sz;

            for (int sx = 0; sx < Sc; sx++)
            {
                int gx = x0 + sx;

                Column col = PointInWorld(gx, gz) ? GetColumn(gx >> Shift, gz >> Shift) : null;

                int bse = col != null ? ((gz & Mask) * PY) * ChunkCells + (gx & Mask) : 0;

                for (int sy = 0; sy < Sc; sy++)
                {
                    int gy = y0 + sy;
                    int i = ScratchIndex(sx, sy, sz);

                    if (col == null || gy < 0 || gy >= PY)
                    {
                        b.density[i] = air;
                        b.material[i] = 0;
                    }
                    else
                    {
                        int index = bse + gy * ChunkCells;

                        b.density[i] = col.d[index];
                        b.material[i] = col.m[index];
                    }
                }
            }
        }
    }

    MeshBuilder mainBuilder;

    // Erzeugt Mesh und Collider eines Chunks neu (sofort, im Hauptthread: Graben soll ohne Verzoegerung wirken).
    void RebuildChunk(Chunk c)
    {
        if (mainBuilder == null)
            mainBuilder = new MeshBuilder(this);

        mainBuilder.cx = c.cx;
        mainBuilder.cy = c.cy;
        mainBuilder.cz = c.cz;

        FillScratch(mainBuilder);
        mainBuilder.Build();
        ApplyMesh(c, mainBuilder);
    }

    // Uebertraegt das fertig berechnete Mesh eines Builders auf den Chunk (Mesh + Collider). Nur im Hauptthread.
    void ApplyMesh(Chunk c, MeshBuilder b)
    {
        // Chunk ist leer: nichts anzeigen.
        if (b.verts.Count == 0)
        {
            if (c.go != null)
            {
                c.collider.sharedMesh = null;
                c.filter.sharedMesh = null;
                c.go.SetActive(false);
            }

            return;
        }

        if (c.go == null)
            CreateChunkObject(c);

        c.go.SetActive(true);

        Mesh m = c.mesh;
        m.Clear();

        // Bei sehr vielen Ecken reicht das normale 16-Bit-Format nicht.
        m.indexFormat = b.verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;

        m.SetVertices(b.verts);
        m.SetNormals(b.normals);
        m.SetColors(b.colors);
        m.SetUVs(1, b.uvs);
        m.SetTriangles(b.triangles, 0);
        m.RecalculateBounds();

        c.filter.sharedMesh = m;

        // Collider neu zuweisen, damit Unity ihn aktualisiert.
        c.collider.sharedMesh = null;
        c.collider.sharedMesh = m;
    }

    // =====================================================================
    //  Hintergrund-Threads
    //  Gelaendedaten und Meshes werden auf eigenen Kernen berechnet. Der Hauptthread bereitet nur vor (Eingaben kopieren)
    //  und uebernimmt die fertigen Ergebnisse (Unity-Objekte duerfen nur dort angefasst werden).
    // =====================================================================

    // Eine kleine Gruppe von Hintergrund-Threads, die Auftraege der Reihe nach abarbeiten.
    class WorkerPool
    {
        readonly System.Collections.Concurrent.ConcurrentQueue<System.Action> tasks =
            new System.Collections.Concurrent.ConcurrentQueue<System.Action>();
        readonly System.Threading.SemaphoreSlim signal = new System.Threading.SemaphoreSlim(0);
        readonly int count;
        volatile bool stop;

        public WorkerPool(int threadCount)
        {
            count = threadCount;

            for (int i = 0; i < threadCount; i++)
            {
                System.Threading.Thread t = new System.Threading.Thread(Run);
                t.IsBackground = true;
                t.Name = "VoxelWorker" + i;
                t.Priority = System.Threading.ThreadPriority.BelowNormal;   // Der Hauptthread soll Vorrang haben
                t.Start();
            }
        }

        public void Enqueue(System.Action task)
        {
            tasks.Enqueue(task);
            signal.Release();
        }

        void Run()
        {
            while (true)
            {
                signal.Wait();

                if (stop)
                    return;

                System.Action task;

                if (tasks.TryDequeue(out task))
                {
                    try { task(); }
                    catch (System.Exception) { }   // Fehler werden im Auftrag selbst festgehalten
                }
            }
        }

        public void Shutdown()
        {
            stop = true;
            signal.Release(count);
        }
    }

    // Ein Auftrag: Daten einer Spalte berechnen.
    class ColumnJob
    {
        public int cx, cz, epoch;
        public float[] d;
        public byte[] m;
        public List<Deposit> deps;
        public float[] hs, os, rs;
        public System.Exception error;
    }

    WorkerPool pool;
    bool threadingActive;
    int maxColumnsInFlight = 4;
    int maxMeshInFlight = 6;
    int worldEpoch;          // Zaehlt hoch, wenn die Welt neu geladen wird (alte Ergebnisse sind dann ungueltig)
    int editCounter;         // Zaehlt jede Veraenderung des Gelaendes

    readonly System.Collections.Concurrent.ConcurrentQueue<ColumnJob> doneColumns =
        new System.Collections.Concurrent.ConcurrentQueue<ColumnJob>();
    readonly System.Collections.Concurrent.ConcurrentQueue<MeshBuilder> doneMeshes =
        new System.Collections.Concurrent.ConcurrentQueue<MeshBuilder>();
    readonly HashSet<long> columnsInFlight = new HashSet<long>();
    readonly Stack<MeshBuilder> builderPool = new Stack<MeshBuilder>();
    int meshInFlight;
    int threadErrors;

    // Startet die Threads, aber nur, wenn ein Selbsttest zeigt, dass die Rechnung dort dasselbe Ergebnis liefert.
    void InitThreads()
    {
        threadingActive = false;

        if (!useWorkerThreads)
            return;

        if (!ThreadTestPassed())
        {
            Debug.LogWarning("VoxelWorld: Der Thread-Selbsttest ist fehlgeschlagen - die Welt wird wie frueher im Hauptthread berechnet.");
            return;
        }

        int n = workerThreads > 0 ? workerThreads : Mathf.Clamp(SystemInfo.processorCount - 2, 1, 6);

        pool = new WorkerPool(n);
        maxColumnsInFlight = n * 2;
        maxMeshInFlight = n * 3;
        threadingActive = true;
    }

    // Berechnet die Hoehe an einigen Stellen im Hauptthread und in einem Thread. Muss gleich sein und darf keinen Fehler werfen.
    bool ThreadTestPassed()
    {
        try
        {
            const int N = 8;
            float[] expected = new float[N];
            float[] got = new float[N];
            System.Exception failure = null;

            for (int i = 0; i < N; i++)
            {
                float h, o;
                HeightAt(100.3f + i * 37.1f, 200.7f - i * 53.9f, out h, out o);
                expected[i] = h + o;
            }

            System.Threading.Thread t = new System.Threading.Thread(() =>
            {
                try
                {
                    for (int i = 0; i < N; i++)
                    {
                        float h, o;
                        HeightAt(100.3f + i * 37.1f, 200.7f - i * 53.9f, out h, out o);
                        got[i] = h + o;
                    }
                }
                catch (System.Exception e) { failure = e; }
            });

            t.Start();

            if (!t.Join(3000) || failure != null)
                return false;

            for (int i = 0; i < N; i++)
            {
                if (Mathf.Abs(expected[i] - got[i]) > 1e-4f)
                    return false;
            }

            return true;
        }
        catch (System.Exception)
        {
            return false;
        }
    }

    // Gibt einen Spaltenauftrag in Auftrag (Eingaben werden hier im Hauptthread vorbereitet).
    void StartColumnJob(int cx, int cz)
    {
        long key = ColumnKey(cx, cz);

        if (columnsInFlight.Contains(key) || GetColumn(cx, cz) != null)
            return;

        ColumnJob j = new ColumnJob();
        j.cx = cx;
        j.cz = cz;
        j.epoch = worldEpoch;

        int n = ChunkCells * PY * ChunkCells;
        j.d = new float[n];
        j.m = new byte[n];
        j.hs = new float[ChunkCells * ChunkCells];
        j.os = new float[ChunkCells * ChunkCells];
        j.rs = new float[ChunkCells * ChunkCells];

        // Generatoren (Doerfer) duerfen sich anmelden, bevor die Spalte entsteht.
        RaiseColumnGenerating(cx, cz);

        // Die Vorkommen werden hier (Hauptthread) gesammelt; der Thread bekommt seine eigene Kopie.
        j.deps = new List<Deposit>();
        CollectDeposits(cx, cz, j.deps);

        columnsInFlight.Add(key);

        pool.Enqueue(() =>
        {
            try { GenerateColumnData(j.d, j.m, j.cx, j.cz, j.deps, j.hs, j.os, j.rs); }
            catch (System.Exception e) { j.error = e; }

            doneColumns.Enqueue(j);
        });
    }

    // Uebernimmt fertige Spalten (mindestens eine pro Aufruf, solange das Zeitbudget nicht aufgebraucht ist).
    void PollColumnJobs(System.Diagnostics.Stopwatch sw, float budgetMs)
    {
        ColumnJob j;

        while (doneColumns.TryDequeue(out j))
        {
            columnsInFlight.Remove(ColumnKey(j.cx, j.cz));

            // Gehoert zu einer alten Welt oder gibt es schon? Dann verwerfen.
            if (j.epoch == worldEpoch && GetColumn(j.cx, j.cz) == null)
            {
                if (j.error != null)
                {
                    // Im Thread ist etwas schiefgegangen: diese Spalte im Hauptthread nachrechnen.
                    ThreadProblem("Spalte " + j.cx + "/" + j.cz, j.error);
                    GenerateColumnData(j.d, j.m, j.cx, j.cz, j.deps, j.hs, j.os, j.rs);
                }

                Column col = new Column();
                col.cx = j.cx;
                col.cz = j.cz;
                col.d = j.d;
                col.m = j.m;

                FinishColumn(col);
            }

            if (sw.Elapsed.TotalMilliseconds > budgetMs)
                break;
        }
    }

    // Beauftragt das Meshen aller Chunks einer Spalte (die Nachbarn muessen geladen sein). Gibt es zu viele offene
    // Auftraege, kommen die uebrigen bei der naechsten Planung dran.
    void SubmitMeshJobs(Column col)
    {
        if (col.chunks == null)
            col.chunks = new Chunk[chunksY];

        while (col.meshSubmitted < chunksY)
        {
            if (meshInFlight >= maxMeshInFlight)
                return;

            MeshBuilder b = builderPool.Count > 0 ? builderPool.Pop() : new MeshBuilder(this);

            b.cx = col.cx;
            b.cy = col.meshSubmitted;
            b.cz = col.cz;
            b.column = col;
            b.colGen = col.gen;
            b.epoch = worldEpoch;
            b.stamp = NeighborEditStamp(col);
            b.error = null;

            // Eingaben jetzt kopieren: Danach darf sich die Welt aendern, der Thread arbeitet auf der Kopie.
            FillScratch(b);

            col.meshSubmitted++;
            meshInFlight++;

            pool.Enqueue(() =>
            {
                try { b.Build(); }
                catch (System.Exception e) { b.error = e; }

                doneMeshes.Enqueue(b);
            });
        }
    }

    // Hoechste Veraenderungsnummer der Spalte und ihrer 8 Nachbarn (das Mesh braucht auch deren Randpunkte).
    int NeighborEditStamp(Column col)
    {
        int max = 0;

        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                Column n = GetColumn(col.cx + dx, col.cz + dz);

                if (n != null && n.editStamp > max)
                    max = n.editStamp;
            }
        }

        return max;
    }

    // Uebernimmt fertige Meshes: Chunk-Objekt anlegen, Mesh und Collider setzen (mindestens eins pro Aufruf).
    void PollMeshJobs(System.Diagnostics.Stopwatch sw, float budgetMs)
    {
        MeshBuilder b;

        while (doneMeshes.TryDequeue(out b))
        {
            meshInFlight--;

            Column col = b.column;

            // Gilt das Ergebnis noch? (Spalte nicht entladen, Welt nicht neu geladen.)
            bool valid = b.epoch == worldEpoch && col != null && col.gen == b.colGen &&
                         col.chunks != null && GetColumn(col.cx, col.cz) == col;

            if (valid)
            {
                Chunk c = new Chunk();
                c.column = col;
                c.cx = b.cx;
                c.cy = b.cy;
                c.cz = b.cz;

                col.chunks[b.cy] = c;

                if (b.error != null)
                {
                    ThreadProblem("Chunk " + b.cx + "/" + b.cy + "/" + b.cz, b.error);
                    RebuildChunk(c);
                }
                else
                {
                    ApplyMesh(c, b);
                }

                col.meshApplied++;

                if (col.meshApplied >= chunksY)
                {
                    col.meshed = true;

                    // Jetzt erscheint die ganze Spalte auf einmal (nicht Chunk fuer Chunk, sonst ragen einzelne Stuecke
                    // durch das Fernsicht-Gelaende, waehrend der Rest der Spalte noch fehlt).
                    for (int k = 0; k < col.chunks.Length; k++)
                    {
                        Chunk ch = col.chunks[k];

                        if (ch != null && ch.go != null && ch.filter != null && ch.filter.sharedMesh != null)
                            ch.go.SetActive(true);
                    }
                }
                else if (c.go != null)
                {
                    // Bis die Spalte komplett ist, bleibt der fertige Chunk unsichtbar.
                    c.go.SetActive(false);
                }

                // Wurde das Gelaende veraendert, waehrend das Mesh berechnet wurde? Dann sofort nachbessern.
                if (b.stamp != NeighborEditStamp(col))
                    dirtyChunks.Add(c);
            }

            b.column = null;
            builderPool.Push(b);

            if (sw.Elapsed.TotalMilliseconds > budgetMs)
                break;
        }
    }

    // Ein Fehler in einem Thread: melden, und bei Haeufung auf den Hauptthread zurueckschalten.
    void ThreadProblem(string what, System.Exception e)
    {
        threadErrors++;
        Debug.LogWarning("VoxelWorld: Fehler im Hintergrund-Thread bei " + what + " (" + e.GetType().Name + ": " + e.Message + "). Wird im Hauptthread nachgeholt.");

        if (threadErrors >= 3 && threadingActive)
        {
            threadingActive = false;
            Debug.LogWarning("VoxelWorld: Zu viele Thread-Fehler - ab jetzt wird wieder im Hauptthread gerechnet.");
        }
    }

    // Legt das Spielobjekt fuer einen Chunk an (erst wenn er wirklich etwas enthaelt).
    void CreateChunkObject(Chunk c)
    {
        GameObject go = new GameObject("Chunk_" + c.cx + "_" + c.cy + "_" + c.cz);
        go.transform.SetParent(transform, false);
        go.transform.localPosition =
            new Vector3(c.cx, c.cy, c.cz) * (ChunkCells * cellSize);

        c.filter = go.AddComponent<MeshFilter>();

        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = terrainMaterial;
        mr.shadowCastingMode = terrainCastsShadows ? UnityEngine.Rendering.ShadowCastingMode.On
                                                   : UnityEngine.Rendering.ShadowCastingMode.Off;

        c.collider = go.AddComponent<MeshCollider>();

        c.mesh = new Mesh();
        c.mesh.name = go.name;
        c.mesh.MarkDynamic();   // wird oft veraendert

        // Das Bausystem erkennt das Gelaende als Boden, auf dem man bauen darf.
        BuildSurface surface = go.AddComponent<BuildSurface>();
        surface.type = BuildSurfaceType.Ground;

        // Zusaetzlich den Tag "Ground" setzen (falls er im Projekt existiert).
        try { go.tag = "Ground"; }
        catch (UnityException) { }

        c.go = go;
    }

    void OnDestroy()
    {
        GraphicsSettings.Changed -= ApplyViewRadius;

        // Hintergrund-Threads beenden (sonst laufen sie im Editor nach dem Beenden weiter).
        threadingActive = false;

        if (pool != null)
        {
            pool.Shutdown();
            pool = null;
        }

        if (Instance == this)
            Instance = null;

        if (loadingCamera != null)
            Destroy(loadingCamera);

        if (terrainMaterial != null)
            Destroy(terrainMaterial);

        for (int i = 0; i < MaterialCount; i++)
        {
            if (textures[i] != null)
                Destroy(textures[i]);
        }
    }

    // =====================================================================
    //  Anzeige waehrend der Erzeugung
    // =====================================================================

    void OnGUI()
    {
        if (IsReady)
            return;

        // Ist das Hauptmenue offen, zeigt es den Balken selbst.
        if (MainMenu.IsOpen)
            return;

        // Ladebalken mit Prozentanzeige mitten auf dem Bildschirm.
        LoadingScreen.DrawFullscreen(
            Loc.T("world.loading", Mathf.RoundToInt(Progress * 100f)),
            Progress,
            1f);
    }
}