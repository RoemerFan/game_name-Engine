using System.Collections.Generic;
using UnityEngine;

// Auf den Spieler (oder das BuildingSystem-Objekt) haengen.
public class PipeBuilder : MonoBehaviour
{
    [Header("Bedienung")]
    [SerializeField] private KeyCode toggleKey = KeyCode.L;
    [SerializeField] private KeyCode removeKey = KeyCode.X;
    [SerializeField] private float reachDistance = 6f;

    [Tooltip("Wie weit ein Port hinter einer festen Flaeche noch " +
             "anvisierbar ist (Ports sitzen oft direkt an der Huelle).")]
    [SerializeField] private float portTolerance = 0.3f;

    [Header("Leitung")]
    [SerializeField] private float pipeRadius = 0.05f;
    [SerializeField] private float cableRadius = 0.02f;
    [Tooltip("Dicke (Radius) einer Welle in Metern.")]
    [SerializeField] private float shaftRadius = 0.07f;
    [Tooltip("Maximale Leistung eines Kabels in kW (gilt fuer neu gebaute Kabel).")]
    [SerializeField] private float cableRatingKW = 50f;
    [Tooltip("Nach wie vielen Sekunden brennt ein Kabel bei doppelter Last durch?")]
    [SerializeField] private float cableTripSecondsAtDouble = 6f;
    [Tooltip("Wie stark Stromkabel durchhaengen: Meter Durchhang pro Meter waagerechter " +
             "Strecke. 0 = starr gespannt.")]
    [SerializeField] private float cableSagPerMeter = 0.08f;
    [Tooltip("Groesster Durchhang eines Kabels in Metern.")]
    [SerializeField] private float cableMaxSag = 1.5f;
    [Header("Duenne Kabel (kleine Geraete, z. B. Lampen)")]
    [SerializeField] private float smallCableRadius = 0.008f;
    [Tooltip("Maximale Leistung eines duennen Kabels in kW.")]
    [SerializeField] private float smallCableRatingKW = 2f;
    [SerializeField] private float smallStubLength = 0.1f;
    [Tooltip("Durchhang duenner Kabel (Meter pro Meter Strecke).")]
    [SerializeField] private float smallCableSagPerMeter = 0.06f;

    [Header("Leitung (Form)")]
    [SerializeField] private float stubLength = 0.3f;
    [Tooltip("Wie weit die Kurven ausholen: klein = enge Kurve, gross = weiter Bogen.")]
    [Range(0.1f, 0.8f)]
    [SerializeField] private float bendStrength = 0.4f;

    [Header("Referenzen")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private BuildingSystem buildingSystem;

    private bool pipeMode;
    private Port firstPort;
    private Port hoveredPort;
    private Pipe hoveredPipe;      // anvisierte Leitung (Kabel/Rohr selbst), falls kein Port getroffen wird

    private LineRenderer previewLine;
    private Material previewMaterial;

    private readonly List<Pipe> pipes = new List<Pipe>();

    private void Start()
    {
        if (playerCamera == null)
            playerCamera = Camera.main;

        if (buildingSystem == null)
            buildingSystem = FindObjectOfType<BuildingSystem>();

        if (playerCamera == null)
        {
            Debug.LogError("PipeBuilder: Kamera fehlt!", this);
            enabled = false;
            return;
        }

        CreatePreviewLine();
    }

    private void Update()
    {
        // Im Einstellungsmenue steuert das Steuerkreuz das Menue.
        if (SettingsMenu.IsOpen)
            return;

        // Das Steuerkreuz (oben) wird auch vom Gleis-Werkzeug und beim Lok-Fahren benutzt: dann ignorieren.
        bool padBusy = GameInput.UsingGamepad && (TrackBuilder.AnyActive || Locomotive.IsDriving);

        if (!padBusy && GameInput.Pressed(GameAction.PipeMode, toggleKey) && !IsBuildMenuOpen())
            SetPipeMode(!pipeMode);

        if (!pipeMode)
            return;

        // Wird das Baumenue geoeffnet, endet der Leitungsmodus.
        if (IsBuildMenuOpen())
        {
            SetPipeMode(false);
            return;
        }

        Vector3 aimPoint;
        hoveredPort = FindPortUnderCrosshair(out aimPoint);

        // Zeigt das Fadenkreuz auf keinen belegten Port, kann man auch die Leitung selbst anvisieren
        // (so lassen sich auch Kabel entfernen, deren Anschluss im Inneren eines Koerpers liegt).
        hoveredStubPort = null;
        Pipe aimedPipe = (hoveredPort != null && hoveredPort.IsConnected) ? null : FindPipeUnderCrosshair();

        if (aimedPipe != hoveredPipe)
        {
            if (hoveredPipe != null)
                hoveredPipe.SetHover(false);

            hoveredPipe = aimedPipe;

            if (hoveredPipe != null)
                hoveredPipe.SetHover(true);
        }

        if (GameInput.Pressed(GameAction.Remove, removeKey) && hoveredPipe != null && hoveredPipe.AutoOwner != null)
        {
            // Automatisch gebautes Lampenkabel (AutoWire): wird dort abgebaut und bleibt weg.
            hoveredPipe.AutoOwner.RemoveByPlayer();
            hoveredPipe = null;
        }
        else if (GameInput.Pressed(GameAction.Remove, removeKey))
        {
            // Entweder der anvisierte Port oder die anvisierte Leitung (dann ueber ihren ersten Port).
            Port removePort = (hoveredPort != null && hoveredPort.IsConnected) ? hoveredPort
                            : (hoveredPipe != null ? (hoveredStubPort != null ? hoveredStubPort : hoveredPipe.PortA) : null);

            if (removePort != null && removePort.IsConnected)
            {
                int removeId, removeIndex;

                if (NetSync.DescribePort(removePort, out removeId, out removeIndex))
                    NetSync.Submit(NetCommand.PipeRemove(removeId, removeIndex));
                else
                    TryRemovePipe(removePort);

                hoveredPipe = null;
            }
        }

        if (GameInput.Pressed(GameAction.Secondary))
        {
            // Erst Auswahl abbrechen, danach den Modus verlassen.
            if (firstPort != null)
                firstPort = null;
            else
                SetPipeMode(false);

            return;
        }

        if (GameInput.Pressed(GameAction.Primary) &&
            Cursor.lockState == CursorLockMode.Locked)
        {
            HandleClick();
        }

        UpdatePreviewLine(aimPoint);
    }

    private bool IsBuildMenuOpen()
    {
        return buildingSystem != null
            && buildingSystem.menuController != null
            && buildingSystem.menuController.buildPanel != null
            && buildingSystem.menuController.buildPanel.activeSelf;
    }

    private void SetPipeMode(bool on)
    {
        pipeMode = on;
        firstPort = null;
        hoveredPort = null;

        if (hoveredPipe != null)
            hoveredPipe.SetHover(false);

        hoveredPipe = null;

        if (previewLine != null)
            previewLine.gameObject.SetActive(false);

        // Eine laufende Maschinen-Vorschau waere im Weg (Linksklick).
        if (on && buildingSystem != null)
            buildingSystem.CancelPlacement();
    }

    // Sucht den Port, auf den das Fadenkreuz zeigt.
    private Port FindPortUnderCrosshair(out Vector3 aimPoint)
    {
        Ray ray = playerCamera.ViewportPointToRay(
            new Vector3(0.5f, 0.5f, 0f)
        );

        RaycastHit[] hits = Physics.RaycastAll(
            ray,
            reachDistance,
            ~0,
            QueryTriggerInteraction.Collide
        );

        System.Array.Sort(
            hits,
            (a, b) => a.distance.CompareTo(b.distance)
        );

        Port found = null;
        float portDistance = 0f;
        float solidDistance = float.MaxValue;

        foreach (RaycastHit hit in hits)
        {
            Port port = hit.collider.GetComponent<Port>();

            if (port != null)
            {
                if (found == null)
                {
                    found = port;
                    portDistance = hit.distance;
                }

                continue;
            }

            // Feste Flaechen (keine Trigger) verdecken Ports dahinter.
            if (!hit.collider.isTrigger && hit.distance < solidDistance)
                solidDistance = hit.distance;
        }

        if (found != null && portDistance > solidDistance + portTolerance)
            found = null;

        if (found != null)
            aimPoint = found.transform.position;
        else if (solidDistance < float.MaxValue)
            aimPoint = ray.GetPoint(solidDistance);
        else
            aimPoint = ray.GetPoint(reachDistance);

        return found;
    }

    // Sucht die Leitung, auf die das Fadenkreuz zeigt: kleinster Abstand zwischen Blickstrahl und Mittellinie,
    // hoechstens Rohrradius + Toleranz, und nicht hinter einer festen Wand.
    // Bei durchgebrannten Kabeln: welcher der beiden Reste anvisiert wird.
    private Port hoveredStubPort;

    private Pipe FindPipeUnderCrosshair()
    {
        Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

        float solid = reachDistance;
        RaycastHit solidHit;

        if (Physics.Raycast(ray, out solidHit, reachDistance, ~0, QueryTriggerInteraction.Ignore))
            solid = solidHit.distance;

        Pipe best = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < Pipe.All.Count; i++)
        {
            Pipe pipe = Pipe.All[i];

            if (pipe == null)
                continue;

            // Durchgebrannte Kabel bestehen aus zwei einzelnen Resten, sonst aus einer Linie.
            int pathCount = pipe.IsBurnt ? pipe.StubCount : 1;

            for (int pi = 0; pi < pathCount; pi++)
            {
                Vector3[] pts = pipe.IsBurnt ? pipe.GetStubPath(pi) : pipe.PathPoints;

                if (pts == null || pts.Length < 2)
                    continue;

                // Duenne Kabel sind schwer zu treffen: grosszuegige Toleranz (6 cm um die Mittellinie).
                float reachRadius = pipe.TubeRadius + 0.06f;

                for (int k = 0; k < pts.Length - 1; k++)
                {
                    float rayT;
                    float d = RaySegmentDistance(ray, pts[k], pts[k + 1], out rayT);

                    if (d > reachRadius || rayT > solid + portTolerance || rayT > reachDistance)
                        continue;

                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = pipe;
                        hoveredStubPort = pipe.IsBurnt ? pipe.GetStubPort(pi) : null;
                    }
                }
            }
        }

        return best;
    }

    // Kleinster Abstand zwischen einem Strahl und einer Strecke; "rayT" = Entfernung des naechsten Punkts auf dem Strahl.
    private static float RaySegmentDistance(Ray ray, Vector3 a, Vector3 b, out float rayT)
    {
        Vector3 d1 = ray.direction;
        Vector3 d2 = b - a;
        Vector3 r = ray.origin - a;

        float aa = Vector3.Dot(d1, d1);
        float e = Vector3.Dot(d2, d2);
        float f = Vector3.Dot(d2, r);

        float s, t;

        if (e < 1e-8f)
        {
            s = 0f;
            t = 0f;
        }
        else
        {
            float c = Vector3.Dot(d1, r);
            float bb = Vector3.Dot(d1, d2);
            float denom = aa * e - bb * bb;

            s = denom > 1e-8f ? Mathf.Max(0f, (bb * f - c * e) / denom) : 0f;
            t = (bb * s + f) / e;

            if (t < 0f)
            {
                t = 0f;
                s = Mathf.Max(0f, -c / aa);
            }
            else if (t > 1f)
            {
                t = 1f;
                s = Mathf.Max(0f, (bb - c) / aa);
            }
        }

        Vector3 p1 = ray.origin + d1 * s;
        Vector3 p2 = a + d2 * t;

        rayT = s;
        return Vector3.Distance(p1, p2);
    }

    private void HandleClick()
    {
        if (hoveredPort == null)
            return;

        // Erster Port.
        if (firstPort == null)
        {
            if (!hoveredPort.IsConnected)
                firstPort = hoveredPort;

            return;
        }

        // Nochmal derselbe Port = Auswahl aufheben.
        if (hoveredPort == firstPort)
        {
            firstPort = null;
            return;
        }

        // Zweiter Port: Verbinden laeuft als Kommando (alle Spieler sehen die Leitung).
        if (firstPort.CanConnect(hoveredPort))
        {
            int idA, portA, idB, portB;

            if (NetSync.DescribePort(firstPort, out idA, out portA) &&
                NetSync.DescribePort(hoveredPort, out idB, out portB))
            {
                NetSync.Submit(NetCommand.PipeAdd(idA, portA, idB, portB));
            }
            else if (Port.TryConnect(firstPort, hoveredPort))
            {
                // Nicht zuzuordnen: nur lokal verlegen.
                CreatePipe(firstPort, hoveredPort);
            }

            firstPort = null;
        }
    }

    // Stellt eine Leitung aus einem Spielstand wieder her.
    public bool RestorePipe(Port a, Port b)
    {
        if (!Port.TryConnect(a, b))
        {
            // Zwei noch unbestimmte Universal-Ports: Die Leitung zwischen ihnen
            // kann erst gebaut werden, wenn einer ueber eine andere gespeicherte
            // Leitung seinen Stoff bekommen hat. Sie wartet deshalb kurz.
            if (a != null && b != null &&
                a.Medium == PortMedium.Any && b.Medium == PortMedium.Any &&
                !a.IsConnected && !b.IsConnected)
            {
                deferred.Add(new Port[] { a, b });
                deferredTime = Time.unscaledTime;
                return true;
            }

            return false;
        }

        CreatePipe(a, b);
        RetryDeferred(false);
        return true;
    }

    // Legt eine im Editor vorgesehene Verbindung (siehe PrewiredLink) als ganz normale Leitung/Kabel an.
    // Sie gehoert dann dem PipeBuilder und laesst sich im Leitungsmodus mit der Entfernen-Taste wieder abbauen.
    // Anders als beim Spieler duerfen beide Ports zur selben Maschine gehoeren.
    public Pipe CreatePrewired(Port a, Port b)
    {
        if (a == null || b == null || a == b || a.IsConnected || b.IsConnected)
            return null;

        PortMedium ma = a.Medium, mb = b.Medium;

        if (ma != PortMedium.Any && mb != PortMedium.Any && ma != mb)
        {
            Debug.LogWarning("PrewiredLink: Die Ports '" + a.name + "' (" + ma + ") und '" + b.name + "' (" + mb +
                             ") haben unterschiedliche Stoffe.", a);
            return null;
        }

        if (!Port.TryConnect(a, b, true))
            return null;

        CreatePipe(a, b);
        return a.Cable;
    }

    // Wartende Leitungen (siehe RestorePipe).
    private readonly List<Port[]> deferred = new List<Port[]>();
    private float deferredTime;

    private void RetryDeferred(bool force)
    {
        bool progress = true;

        while (progress && deferred.Count > 0)
        {
            progress = false;

            for (int i = deferred.Count - 1; i >= 0; i--)
            {
                Port x = deferred[i][0];
                Port y = deferred[i][1];

                if (x == null || y == null || x.IsConnected || y.IsConnected)
                {
                    deferred.RemoveAt(i);
                    continue;
                }

                if (Port.TryConnect(x, y, force))
                {
                    CreatePipe(x, y);
                    deferred.RemoveAt(i);
                    progress = true;
                }
            }
        }
    }

    private void LateUpdate()
    {
        // Wurde der Stoff nach einer Sekunde immer noch nicht bestimmt (z. B. eine
        // Verteilerkette ohne Quelle), wird die Leitung trotzdem wiederhergestellt.
        if (deferred.Count > 0 && Time.unscaledTime - deferredTime > 1f)
            RetryDeferred(true);
    }

    private void CreatePipe(Port a, Port b)
    {
        GameObject pipeObject = new GameObject("Pipe_" + a.Medium);
        Pipe pipe = pipeObject.AddComponent<Pipe>();

        bool small = a.Medium == PortMedium.Power && a.CableSize == PortCableSize.Small;

        float radius =
            small ? smallCableRadius :
            a.Medium == PortMedium.Power ? cableRadius :
            a.Medium == PortMedium.Shaft ? shaftRadius : pipeRadius;

        // Die Leitung wird als weich gebogenes Rohr gebaut.
        // Nur Kabel haengen durch, Rohre bleiben starr.
        float sag =
            small ? smallCableSagPerMeter :
            a.Medium == PortMedium.Power ? cableSagPerMeter : 0f;

        pipe.Build(a, b, radius, small ? smallStubLength : stubLength,
            GetColor(a.Medium), bendStrength, sag, cableMaxSag);

        // Jeder Port merkt sich seine Leitung, damit sie beim Abriss oder
        // Umplatzieren der Maschine mit entfernt werden kann.
        a.Cable = pipe;
        b.Cable = pipe;

        // Nur Strom-Kabel haben eine Leistungsgrenze.
        if (a.Medium == PortMedium.Power)
            pipe.ConfigureCable(small ? smallCableRatingKW : cableRatingKW, cableTripSecondsAtDouble);

        pipes.Add(pipe);
    }

    // Entfernt die Leitung an diesem Port (vom NetSync auf allen Rechnern aufgerufen).
    public void RemovePipeAt(Port port)
    {
        TryRemovePipe(port);
    }

    // Stellt aus einem Spielstand einen Kabelrest (durchgebranntes Kabel) an diesem Port wieder her.
    public void RestoreStub(Port port)
    {
        if (port == null || port.IsConnected)
            return;

        bool small = port.Medium == PortMedium.Power && port.CableSize == PortCableSize.Small;

        GameObject go = new GameObject("Kabelrest");
        Pipe pipe = go.AddComponent<Pipe>();
        pipe.InitBurntStub(port, small ? smallCableRadius : cableRadius, small ? smallCableRatingKW : cableRatingKW);
        pipes.Add(pipe);
    }

    // Laesst das Kabel an diesem Port durchbrennen (vom NetSync auf allen Rechnern aufgerufen).
    public void BurnPipeAt(Port port)
    {
        if (port == null)
            return;

        pipes.RemoveAll(p => p == null);

        for (int i = 0; i < pipes.Count; i++)
        {
            if (!pipes[i].IsBurnt && (pipes[i].PortA == port || pipes[i].PortB == port))
            {
                pipes[i].Burn();
                return;
            }
        }

        if (port.Cable != null)
            port.Cable.Burn();
    }

    private void TryRemovePipe(Port port)
    {
        if (port == null || !port.IsConnected)
            return;

        pipes.RemoveAll(p => p == null);

        for (int i = 0; i < pipes.Count; i++)
        {
            Pipe pipe = pipes[i];

            // Durchgebrannt: nur den Rest an DIESEM Port entfernen, der andere bleibt stehen.
            if (pipe.IsBurnt && pipe.HasStub(port))
            {
                pipe.RemoveStub(port);
                return;
            }

            // Ein durchgebranntes Kabel gehoert nur noch ueber seine Reste zum Port.
            if (pipe.IsBurnt)
                continue;

            if (pipe.PortA == port || pipe.PortB == port)
            {
                // Sofort trennen, die Leitung selbst verschwindet danach.
                port.Disconnect();
                Destroy(pipe.gameObject);
                pipes.RemoveAt(i);
                return;
            }
        }
    }

    private static Color GetColor(PortMedium medium)
    {
        switch (medium)
        {
            case PortMedium.Water:
                return new Color(0.2f, 0.45f, 0.9f);
            case PortMedium.Steam:
                return new Color(0.82f, 0.82f, 0.86f);
            case PortMedium.Power:
                return new Color(0.95f, 0.75f, 0.1f);
            case PortMedium.Melt:
                return new Color(1f, 0.45f, 0.1f);
            case PortMedium.Shaft:
                return new Color(0.5f, 0.52f, 0.56f);
            default:
                return new Color(0.2f, 0.18f, 0.17f);
        }
    }

    // ---------- Vorschau-Linie ----------

    private void CreatePreviewLine()
    {
        GameObject lineObject = new GameObject("PipePreviewLine");
        lineObject.transform.SetParent(transform, false);

        previewLine = lineObject.AddComponent<LineRenderer>();
        previewLine.useWorldSpace = true;
        previewLine.positionCount = 2;
        previewLine.startWidth = 0.03f;
        previewLine.endWidth = 0.03f;

        previewLine.shadowCastingMode =
            UnityEngine.Rendering.ShadowCastingMode.Off;

        previewLine.receiveShadows = false;

        Shader shader = Shader.Find("Sprites/Default");

        if (shader != null)
        {
            previewMaterial = new Material(shader);
            previewLine.sharedMaterial = previewMaterial;
        }

        lineObject.SetActive(false);
    }

    private void UpdatePreviewLine(Vector3 aimPoint)
    {
        if (previewLine == null)
            return;

        if (firstPort == null)
        {
            previewLine.gameObject.SetActive(false);
            return;
        }

        previewLine.gameObject.SetActive(true);

        Color color = Color.white;

        if (hoveredPort != null && hoveredPort != firstPort)
        {
            color = firstPort.CanConnect(hoveredPort)
                ? new Color(0.2f, 1f, 0.2f)
                : new Color(1f, 0.2f, 0.2f);
        }

        previewLine.startColor = color;
        previewLine.endColor = color;

        previewLine.SetPosition(0, firstPort.transform.position);
        previewLine.SetPosition(1, aimPoint);
    }

    // ---------- Anzeige ----------

    private void OnGUI()
    {
        if (!pipeMode)
            return;

        string text =
            Loc.T("pipe.hint", GameInput.Hint(GameAction.PipeMode, toggleKey), GameInput.Hint(GameAction.Remove, removeKey)) + "\n" +
            Loc.T(firstPort == null ? "pipe.hint.first" : "pipe.hint.second");

        if (hoveredPort != null)
        {
            text += "\n" + Describe(hoveredPort);

            // Welle passt nicht? Dann sagen wir warum (Winkel der Anschluesse).
            if (firstPort != null && hoveredPort != firstPort
                && (firstPort.Medium == PortMedium.Shaft || hoveredPort.Medium == PortMedium.Shaft)
                && !firstPort.IsConnected && !hoveredPort.IsConnected && !firstPort.CanConnect(hoveredPort))
            {
                float a, b;
                firstPort.ShaftAngles(hoveredPort, out a, out b);

                bool badA = a > Port.MaxShaftJointAngle;
                bool badB = b > Port.MaxShaftJointAngle;

                if (badA || badB)
                {
                    text += "\n" + Loc.T("pipe.shaft.angle",
                        a < 0f ? Loc.T("pipe.shaft.free") : a.ToString("F0"),
                        b < 0f ? Loc.T("pipe.shaft.free") : b.ToString("F0"),
                        Port.MaxShaftJointAngle.ToString("F0"));
                }
            }
        }
        else if (hoveredPipe != null)
        {
            text += "\n" + Loc.T("pipe.aimed", GameInput.Hint(GameAction.Remove, removeKey));
        }

        GameSettings.DrawBoxBottomCenter(text);
    }

    private static string Describe(Port port)
    {
        string state = Loc.T(port.IsConnected ? "port.occupied" : "port.free");

        // Universal-Port, an dem noch nichts angesteckt ist.
        if (port.Medium == PortMedium.Any)
            return Loc.T("pipe.port.any", state);

        string medium = Loc.T(
            port.Medium == PortMedium.Water ? "medium.water" :
            port.Medium == PortMedium.Steam ? "medium.steam" :
            port.Medium == PortMedium.Power ? "medium.power" :
            port.Medium == PortMedium.Melt ? "medium.melt" :
            port.Medium == PortMedium.Shaft ? "medium.shaft" : "medium.soot");

        string direction = Loc.T(
            port.Direction == PortDirection.Input ? "port.input" :
            port.Direction == PortDirection.Output ? "port.output" : "port.universal");

        if (port.Medium == PortMedium.Power)
        {
            // Strom-Anschluesse sind Stecker: Ein- und Ausgang zugleich.
            string info = Loc.T("pipe.port.power",
                medium + " - " + Loc.T("port.both")
                + (port.CableSize == PortCableSize.Small ? " (" + Loc.T("port.cable.small") + ")" : ""),
                state);

            if (port.Cable != null && port.Cable.RatingKW > 0f)
            {
                info = Loc.T(
                    "pipe.port.cable",
                    info,
                    port.Cable.LoadKW.ToString("F1"),
                    port.Cable.RatingKW.ToString("F0"));
            }

            return info;
        }

        if (port.Medium == PortMedium.Shaft)
            return Loc.T("pipe.port.shaft", medium, state, ShaftGrid.RpmAt(port).ToString("F0"));

        return Loc.T("pipe.port.flow", medium, direction, state);
    }

    private void OnDestroy()
    {
        if (previewMaterial != null)
            Destroy(previewMaterial);
    }
}