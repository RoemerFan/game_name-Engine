using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  ReceptionDesk: Der Empfang (Stellenboerse) in einem Gebaeude.
//
//  So benutzt du es:
//   1. Dieses Skript auf ein Objekt im Gebaeude legen (Tresen, Schreibtisch ...) und einen Collider daran lassen,
//      damit du es anvisieren kannst.
//   2. "Ankunftspunkt": leeres Kind-Objekt an der Tuer / vor dem Tresen. Dort tauchen Bewerber auf und dort
//      kommen die Arbeiter morgens an und gehen abends ab. Ohne Ankunftspunkt: 2 m vor dem Tresen.
//   3. Im Spiel auf den Empfang schauen und E druecken: Fenster mit drei Reitern
//        Stellen    - Arbeitsplaetze in der Naehe ausschreiben / zurueckziehen, Lohn einstellen
//        Bewerber   - wer sich gemeldet hat: einstellen oder ablehnen
//        Angestellte- wer arbeitet, Zufriedenheit, entlassen
//      Optional "Automatisch einstellen": Bewerber werden sofort angenommen.
//   4. Gekuendigt wird von den Arbeitern selbst, wenn sie zu lange keinen Lohn bekommen oder dauerhaft unter dem
//      fairen Lohn bezahlt werden. Die Stelle ist dann wieder frei (und bleibt ausgeschrieben).
// =====================================================================
public class ReceptionDesk : MonoBehaviour, IInteractable
{
    public static readonly List<ReceptionDesk> All = new List<ReceptionDesk>();

    // Ist gerade ein Empfangsfenster offen? (Andere Skripte koennen darauf Ruecksicht nehmen.)
    public static bool IsOpen { get; private set; }

    [Header("Ort")]
    [Tooltip("Hier erscheinen Bewerber, hier kommen die Arbeiter an. Leer = 2 m vor dem Tresen.")]
    public Transform arrivePoint;

    [Tooltip("Arbeitsplaetze bis zu dieser Entfernung (Meter) gehoeren zu diesem Empfang.")]
    public float radius = 150f;

    [Header("Gelaende")]
    [Tooltip("So viele Chunk-Spalten (je 8 m) rund um den Empfang bleiben geladen, auch ohne Spieler in der Naehe. 0 = nicht halten.")]
    [Range(0, 6)] public int keepTerrainChunks = 2;

    [Header("Bewerber")]
    [Tooltip("So viele Bewerber warten hoechstens gleichzeitig am Empfang.")]
    public int maxApplicants = 4;

    [Tooltip("Etwa alle so viele Spielstunden meldet sich ein neuer Bewerber (bei fairem Lohn).")]
    public float applicantEveryHours = 3f;

    [Tooltip("Ein Bewerber geht wieder, wenn er so viele Spielstunden vergeblich gewartet hat.")]
    public float applicantWaitHours = 12f;

    // Fenster
    private int tab;
    private Vector2 scroll;
    private FirstPersonController frozen;
    private bool open;
    private int cachedKey;
    private int cachedFrame = -1;
    private Rect window;

    public int Key
    {
        get
        {
            if (cachedFrame != Time.frameCount)
            {
                cachedKey = WorkerManager.KeyOf(this);
                cachedFrame = Time.frameCount;
            }

            return cachedKey;
        }
    }

    void OnEnable()
    {
        if (!All.Contains(this))
            All.Add(this);

        WorkerManager.Ensure();
        TerrainKeeper.Attach(transform, ref anchorObject, keepTerrainChunks);
    }

    private Transform anchorObject;

    void OnDisable()
    {
        All.Remove(this);
        TerrainKeeper.Detach(ref anchorObject);

        if (open)
            CloseWindow();
    }

    public Vector3 ArrivePosition()
    {
        if (arrivePoint != null)
            return arrivePoint.position;

        return transform.position + transform.forward * 2f;
    }

    // Platz Nr. i fuer wartende Bewerber (nebeneinander vor dem Ankunftspunkt).
    public Vector3 WaitSpot(int i)
    {
        Vector3 basePos = ArrivePosition();
        Vector3 right = arrivePoint != null ? arrivePoint.right : transform.right;
        float offset = (i - (maxApplicants - 1) * 0.5f) * 0.9f;

        return basePos + right * offset;
    }

    public string GetPrompt()
    {
        return Loc.T("work.reception.prompt");
    }

    public void Interact()
    {
        if (IsOpen)
            return;

        frozen = FindObjectOfType<FirstPersonController>();

        if (frozen != null)
            frozen.enabled = false;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        IsOpen = true;
        open = true;
        window = new Rect(0f, 0f, 0f, 0f);
        tab = 0;
    }

    private void CloseWindow()
    {
        IsOpen = false;
        open = false;

        if (frozen != null)
            frozen.enabled = true;

        frozen = null;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Update()
    {
        if (open && (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.E)))
            CloseWindow();
    }

    // ---------- Fenster (IMGUI) ----------

    void OnGUI()
    {
        if (!open)
            return;

        GUI.skin.label.richText = true;
        float scale = Mathf.Max(0.75f, Screen.height / 900f);
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

        float vw = Screen.width / scale;
        float vh = Screen.height / scale;
        float w = Mathf.Min(720f, vw - 40f);
        float h = Mathf.Min(560f, vh - 40f);
        Rect r = new Rect((vw - w) * 0.5f, (vh - h) * 0.5f, w, h);

        GUI.Box(r, "");
        GUILayout.BeginArea(new Rect(r.x + 12f, r.y + 10f, r.width - 24f, r.height - 20f));

        GUILayout.BeginHorizontal();
        GUILayout.Label("<b>" + Loc.T("work.reception.title") + "</b>");
        GUILayout.FlexibleSpace();
        GUILayout.Label(Loc.T("work.money", Mathf.RoundToInt(PlayerWallet.Money)));

        if (GUILayout.Button(Loc.T("work.close"), GUILayout.Width(90f)))
        {
            CloseWindow();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            return;
        }

        GUILayout.EndHorizontal();

        WorkerManager wm = WorkerManager.Instance;

        if (wm == null)
        {
            GUILayout.EndArea();
            return;
        }

        bool auto = GUILayout.Toggle(wm.autoHire, Loc.T("work.autohire"));

        if (auto != wm.autoHire)
            wm.RequestAutoHire(auto);

        tab = GUILayout.Toolbar(tab, new string[]
        {
            Loc.T("work.tab.posts"),
            Loc.T("work.tab.applicants") + " (" + wm.Applicants.Count + ")",
            Loc.T("work.tab.staff") + " (" + wm.Employed.Count + ")"
        });

        scroll = GUILayout.BeginScrollView(scroll);

        if (tab == 0)
            DrawPosts(wm);
        else if (tab == 1)
            DrawApplicants(wm);
        else
            DrawStaff(wm);

        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    private void DrawPosts(WorkerManager wm)
    {
        int shown = 0;

        foreach (WorkStation s in WorkStation.All)
        {
            if (s == null || WorkerManager.ReceptionFor(s) != this)
                continue;

            shown++;
            GUILayout.BeginVertical(GUI.skin.box);

            string status = !s.Vacant ? Loc.T("work.status.filled", wm.NameOfWorker(s.workerId))
                          : s.posted ? Loc.T("work.status.posted") : Loc.T("work.status.free");

            GUILayout.Label("<b>" + s.DisplayName() + "</b>  -  " + status);
            GUILayout.Label(Loc.T("work.shift", FormatHour(s.shiftStart), FormatHour(s.shiftEnd), Mathf.RoundToInt(s.fairWage)));

            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T("work.wage", Mathf.RoundToInt(s.wage)), GUILayout.Width(180f));

            if (GUILayout.Button("-5", GUILayout.Width(40f)))
                wm.RequestWage(s, Mathf.Max(0f, s.wage - 5f));

            if (GUILayout.Button("+5", GUILayout.Width(40f)))
                wm.RequestWage(s, s.wage + 5f);

            GUILayout.FlexibleSpace();

            if (s.Vacant)
            {
                if (GUILayout.Button(s.posted ? Loc.T("work.unpost") : Loc.T("work.post"), GUILayout.Width(150f)))
                    wm.RequestPost(s, !s.posted);
            }

            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        if (shown == 0)
            GUILayout.Label(Loc.T("work.noposts"));
    }

    private void DrawApplicants(WorkerManager wm)
    {
        int shown = 0;

        foreach (WorkerManager.Applicant a in wm.Applicants)
        {
            if (a.receptionKey != Key)
                continue;

            shown++;
            WorkStation s = WorkerManager.FindStation(a.stationKey);

            GUILayout.BeginHorizontal(GUI.skin.box);
            GUILayout.Label("<b>" + NpcFigure.NameFor(a.seed) + "</b>  -  " + (s != null ? s.DisplayName() : "?") +
                            "  -  " + Loc.T("work.expects", Mathf.RoundToInt(a.expected)));
            GUILayout.FlexibleSpace();

            if (GUILayout.Button(Loc.T("work.hire"), GUILayout.Width(110f)))
                wm.RequestHire(a.id);

            if (GUILayout.Button(Loc.T("work.reject"), GUILayout.Width(110f)))
                wm.RequestReject(a.id);

            GUILayout.EndHorizontal();
        }

        if (shown == 0)
            GUILayout.Label(Loc.T("work.noapplicants"));
    }

    private void DrawStaff(WorkerManager wm)
    {
        if (wm.Employed.Count == 0)
        {
            GUILayout.Label(Loc.T("work.nostaff"));
            return;
        }

        foreach (WorkerManager.Worker wk in wm.Employed)
        {
            WorkStation s = WorkerManager.FindStationOfWorker(wk.id);

            GUILayout.BeginHorizontal(GUI.skin.box);
            GUILayout.Label("<b>" + NpcFigure.NameFor(wk.seed) + "</b>  -  " + (s != null ? s.DisplayName() : "?") +
                            "  -  " + Loc.T("work.wage", Mathf.RoundToInt(wk.wage)) +
                            "  -  " + Loc.T("work.mood", Mathf.RoundToInt(wk.satisfaction * 100f)));
            GUILayout.FlexibleSpace();

            if (GUILayout.Button(Loc.T("work.fire"), GUILayout.Width(110f)))
                wm.RequestDismiss(wk.id);

            GUILayout.EndHorizontal();
        }
    }

    private static string FormatHour(float h)
    {
        int hh = Mathf.FloorToInt(h) % 24;
        int mm = Mathf.FloorToInt((h - Mathf.Floor(h)) * 60f);
        return hh.ToString("00") + ":" + mm.ToString("00");
    }
}