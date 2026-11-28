using UnityEngine;

// =====================================================================
//  PrewiredLink: eine im Editor vorgesehene Leitung / ein Kabel zwischen zwei Ports.
//
//  Wofuer? Du willst z. B. am Kessel-Prefab schon das Kabel von der Batterie zur Lampe oder die
//  Dampfleitung zur Pfeife fertig verlegt haben. Beim Start des Spiels erscheint die Verbindung als
//  GANZ NORMALE Leitung bzw. Kabel - genau so, als haette der Spieler sie gebaut:
//    - Im Leitungsmodus (Taste L) kann man sie anvisieren und mit der Entfernen-Taste (X) abbauen.
//    - Danach kann man sie von Hand wieder neu verlegen.
//    - Wurde sie abgebaut, bleibt sie auch nach dem Speichern und Laden abgebaut.
//
//  So richtest du es ein:
//    1. Dieses Skript auf die Maschine / das Fahrzeug legen (irgendein Objekt im Prefab).
//       Fuer mehrere Verbindungen: das Skript mehrfach anlegen (je Verbindung eins).
//    2. "Port A" und "Port B" einsetzen (die beiden Port-Objekte, die verbunden werden sollen).
//       Beide muessen den gleichen Stoff haben (z. B. beide Power oder beide Steam). Dampf, Wasser:
//       einer Eingang, einer Ausgang.
//    3. Fertig. Die Verbindung gibt es erst im Spiel (die Leitung wird zur Laufzeit gebaut).
//
//  Hinweis: Die Ports duerfen auch beide zur selben Maschine gehoeren (das darf der Spieler selbst nicht).
// =====================================================================
public class PrewiredLink : MonoBehaviour, ISaveable
{
    [Tooltip("Erster Anschluss.")]
    public Port portA;

    [Tooltip("Zweiter Anschluss.")]
    public Port portB;

    [Tooltip("Aus: Die Verbindung wird nicht gebaut (zum Testen).")]
    public bool enabledLink = true;

    private Pipe pipe;
    private bool built;        // wurde schon einmal gebaut
    private bool removed;      // wurde vom Spieler abgebaut (bleibt so)
    private float retryTimer;

    private void Start()
    {
        retryTimer = 0.1f;
    }

    private void Update()
    {
        if (!enabledLink || removed || portA == null || portB == null)
            return;

        if (!built)
        {
            // Erst nach dem Laden eines Spielstands bauen (der entscheidet, ob sie abgebaut war).
            retryTimer -= Time.unscaledDeltaTime;

            if (retryTimer > 0f)
                return;

            PipeBuilder builder = FindObjectOfType<PipeBuilder>();

            if (builder == null)
            {
                retryTimer = 0.5f;
                return;
            }

            // Wurde einer der Ports schon anderweitig verbunden (z. B. aus einem Spielstand), nichts doppelt bauen.
            if (portA.IsConnected || portB.IsConnected)
            {
                built = true;
                pipe = portA.Cable;
                return;
            }

            pipe = builder.CreatePrewired(portA, portB);
            built = true;
            return;
        }

        // Hat der Spieler die Verbindung abgebaut? Dann bleibt sie weg.
        if (!portA.IsConnected || portA.Connected != portB)
            removed = true;
    }

    // Entfernt die Verbindung falls sie noch besteht (z. B. nach dem Laden eines Spielstands, in dem sie fehlte).
    private void RemoveNow()
    {
        if (portA != null && portA.IsConnected && portA.Connected == portB)
        {
            Pipe cable = portA.Cable;
            portA.Disconnect();

            if (cable != null)
                Destroy(cable.gameObject);
        }

        pipe = null;
    }

    public void SaveState(StateBag bag)
    {
        bag.SetBool("removed", removed);
    }

    public void LoadState(StateBag bag)
    {
        bool nowRemoved = bag.GetBool("removed", false);

        if (nowRemoved && !removed)
            RemoveNow();

        removed = nowRemoved;
    }
}