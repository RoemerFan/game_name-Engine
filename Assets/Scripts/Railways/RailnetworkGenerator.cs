using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  Vorgebaute Strecken zwischen den Bahnhoefen der Doerfer.
//
//  So funktioniert es:
//   - Nur der Host (bzw. das Einzelspiel) arbeitet hier. Alles, was gebaut wird, laeuft ueber die
//     normalen Gleisbau-Kommandos (NetCommand.TrackBuild). Mitspieler bekommen die Gleise also wie
//     vom Spieler gebaut; gespeichert wird es auch wie normale Gleise.
//   - Kommt ein Spieler in die Naehe eines Dorfes mit Bahnhof, wird dessen Stationsgleis gebaut
//     (VillagePlan.stopA .. stopB). Dann wird es mit den naechsten Nachbar-Bahnhoefen verbunden.
//   - Die Strecke wird vorher geplant: eine Wegsuche (A*) ueber das natuerliche Gelaende. Sie haelt die
//     Bauregeln ein (Steigung, engste Kurve, Stuecklaenge), meidet Doerfer und bestehende Gleise und
//     darf das Gelaende bis "Rail Max Cut Fill" einschneiden bzw. aufschuetten.
//   - Die Strecke besteht aus Kreisbogen-Stuecken, die tangential aneinander anschliessen
//     (genau wie wenn man von Hand immer vom freien Ende aus weiterbaut).
//   - Jedes Paar wird nur einmal versucht (auch wenn es keinen Weg gibt) und im Spielstand vermerkt.
//
//  Einstellungen: im Inspector beim TrackManager unter "Vorgebaute Strecken".
// =====================================================================
public class RailNetworkGenerator
{
    // ---------- Gemerkter Zustand (wird mit dem Spielstand gespeichert) ----------

    // Doerfer, deren Stationsgleis schon gebaut (oder bewusst uebersprungen) wurde.
    static readonly HashSet<int> stationsDone = new HashSet<int>();

    // Paare "a:b" (a < b), die schon gebaut oder verworfen wurden.
    static readonly HashSet<string> linksDone = new HashSet<string>();

    // Doerfer, deren Ausweichgleis am Bahnhof schon gebaut (oder aufgegeben) wurde.
    static readonly HashSet<int> loopsDone = new HashSet<int>();
    static readonly Dictionary<int, int> loopTries = new Dictionary<int, int>();

    public static void Reset()
    {
        stationsDone.Clear();
        linksDone.Clear();
        loopsDone.Clear();
        loopTries.Clear();
    }

    public static void Save(StateBag bag)
    {
        if (bag == null)
            return;

        bag.SetString("rg.st", string.Join(",", ToStrings(stationsDone)));
        bag.SetString("rg.lp", string.Join(",", ToStrings(loopsDone)));

        List<string> links = new List<string>(linksDone);
        bag.SetString("rg.ln", string.Join(";", links.ToArray()));
    }

    public static void Load(StateBag bag)
    {
        Reset();

        if (bag == null)
            return;

        if (bag.Has("rg.st"))
        {
            foreach (string t in bag.GetString("rg.st").Split(','))
            {
                int id;

                if (int.TryParse(t, System.Globalization.NumberStyles.Integer,
                                 System.Globalization.CultureInfo.InvariantCulture, out id))
                    stationsDone.Add(id);
            }
        }

        if (bag.Has("rg.lp"))
        {
            foreach (string t in bag.GetString("rg.lp").Split(','))
            {
                int id;

                if (int.TryParse(t, System.Globalization.NumberStyles.Integer,
                                 System.Globalization.CultureInfo.InvariantCulture, out id))
                    loopsDone.Add(id);
            }
        }

        if (bag.Has("rg.ln"))
        {
            foreach (string t in bag.GetString("rg.ln").Split(';'))
            {
                if (t.Length > 2)
                    linksDone.Add(t);
            }
        }
    }

    static string[] ToStrings(HashSet<int> set)
    {
        List<string> list = new List<string>();

        foreach (int i in set)
            list.Add(i.ToString(System.Globalization.CultureInfo.InvariantCulture));

        return list.ToArray();
    }

    static string LinkKey(int a, int b)
    {
        int lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
        return lo.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" +
               hi.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    // ---------- Ablauf ----------

    // Kein eigenes Objekt: Der TrackManager ruft Tick() in seinem Update auf und startet die Coroutinen.
    // (So gibt es keine Probleme mit Dateinamen und Komponenten.)
    bool busy;
    float nextTick;
    float nextStatus;
    bool announced;

    public void Tick(TrackManager tm)
    {
        if (busy || Time.time < nextTick || tm == null)
            return;

        nextTick = Time.time + 1f;

        VillageSystem vs = VillageSystem.Instance;
        VoxelWorld world = VoxelWorld.Instance;

        if (vs == null || world == null || !world.IsReady || !tm.generateRailNetwork)
            return;

        // Mitspieler bauen nichts selbst: Der Host entscheidet und verteilt die Kommandos.
        if (NetSync.IsClient)
            return;

        List<Vector3> players = PlayerPositions(tm);

        if (!announced)
        {
            announced = true;
            Debug.Log("[Bahn] Streckenbauer ist aktiv.");
        }

        if (players.Count == 0)
        {
            if (Time.time >= nextStatus)
            {
                nextStatus = Time.time + 15f;
                Debug.LogWarning("[Bahn] Kein Spieler gefunden Beim TrackManager im Inspector die Kamera bei 'Player Camera' eintragen. Es wird nichts gebaut.");
            }

            return;
        }

        // Alle 15 Sekunden ein Lagebericht, damit man sieht, warum (noch) nichts passiert.
        if (Time.time >= nextStatus)
        {
            nextStatus = Time.time + 15f;

            int withStop = 0;
            float nearest = float.MaxValue;

            foreach (VillagePlan v in vs.KnownVillages)
            {
                if (!v.hasStop)
                    continue;

                withStop++;
                nearest = Mathf.Min(nearest, NearestPlayer(players, v.center));
            }

            Debug.Log("[Bahn] Doerfer bekannt: " + vs.KnownVillages.Count + ", davon mit Bahnhof: " + withStop +
                      (withStop > 0 ? ", naechster " + Mathf.RoundToInt(nearest) + " m entfernt (Ausloese-Abstand " +
                                      Mathf.RoundToInt(tm.railTriggerDistance) + " m)" : ""));
        }

        tm.StartCoroutine(Work(tm, vs, world, players));
    }

    static List<Vector3> PlayerPositions(TrackManager tm)
    {
        List<Vector3> list = new List<Vector3>();
        Camera cam = tm.PlayerCamera;

        if (cam != null)
            list.Add(cam.transform.position);

        foreach (RemotePlayer rp in Object.FindObjectsOfType<RemotePlayer>())
        {
            if (rp != null)
                list.Add(rp.transform.position);
        }

        return list;
    }

    static float NearestPlayer(List<Vector3> players, Vector3 p)
    {
        float best = float.MaxValue;

        foreach (Vector3 q in players)
        {
            float dx = q.x - p.x, dz = q.z - p.z;
            best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dz * dz));
        }

        return best;
    }

    // Sucht ein Dorf mit Bahnhof in der Naehe eines Spielers, dem noch Strecken fehlen, und baut sie.
    IEnumerator Work(TrackManager tm, VillageSystem vs, VoxelWorld world, List<Vector3> players)
    {
        busy = true;
        IEnumerator inner = WorkInner(tm, vs, world, players);

        while (true)
        {
            bool more;

            // Ein Fehler darf den Streckenbauer nicht dauerhaft blockieren.
            try
            {
                more = inner.MoveNext();
            }
            catch (System.Exception ex)
            {
                Debug.LogError("[Bahn] Fehler beim Streckenbau: " + ex);
                break;
            }

            if (!more)
                break;

            yield return null;
        }

        busy = false;
    }

    IEnumerator WorkInner(TrackManager tm, VillageSystem vs, VoxelWorld world, List<Vector3> players)
    {
        List<VillagePlan> villages = new List<VillagePlan>(vs.KnownVillages);

        foreach (VillagePlan v in villages)
        {
            if (!v.hasStop || NearestPlayer(players, v.center) > tm.railTriggerDistance)
                continue;

            bool didWork = false;

            // 1) Das Stationsgleis.
            if (!stationsDone.Contains(v.id))
            {
                BuildStation(tm, v);
                didWork = true;
                yield return null;
            }

            // 1a) Das Ausweichgleis neben dem Stationsgleis (zwei Weichen, damit sich Zuege begegnen koennen).
            if (stationsDone.Contains(v.id) && v.hasLoop && !loopsDone.Contains(v.id) &&
                tm.Network.FindNode(v.stopA, 1f, false) != null && tm.Network.FindNode(v.stopB, 1f, false) != null)
            {
                int tries;
                loopTries.TryGetValue(v.id, out tries);
                loopTries[v.id] = tries + 1;

                if (BuildLoop(tm, v) || tries >= 6)
                    loopsDone.Add(v.id);

                didWork = true;
                yield return null;
            }

            // 1b) Haltestellen der Dorfminen: Gleis bauen und per Weiche mit dem Stationsgleis des Dorfes verbinden.
            //     (Die Weiche sitzt nahe einem Ende des Stationsgleises, so bleiben beide Enden fuer Strecken
            //      zu anderen Doerfern frei. Klappt das nicht, wird ein freies Ende benutzt.)
            if (stationsDone.Contains(v.id) && tm.Network.FindNode(v.stopA, 1f, false) != null)
            {
                List<MineStop> stops = new List<MineStop>(v.mineStops);

                foreach (MineStop ms in stops)
                {
                    string mkey = "m" + v.id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + ms.key;

                    if (linksDone.Contains(mkey))
                        continue;

                    // Das kurze Gleis der Haltestelle (steht es schon, passiert hier nichts).
                    if (!BuildStub(tm, ms.stopA, ms.stopB, v.name + " (Mine)"))
                    {
                        linksDone.Add(mkey);
                        continue;
                    }

                    TrackNode mineNode = tm.Network.FindNode(ms.stopB, 0.6f, true);
                    float mineOut;

                    if (mineNode == null || !tm.Network.OutwardYaw(mineNode, out mineOut))
                    {
                        linksDone.Add(mkey);
                        continue;
                    }

                    Route mroute = null;

                    // a) Weiche auf dem Stationsgleis, 6 m vom Ende (zuerst das Ende, das naeher an der Mine liegt).
                    Vector3 ea = v.stopA, eb = v.stopB;
                    Vector3 axis = eb - ea;
                    axis.y = 0f;
                    axis.Normalize();
                    bool nearA = (ms.stopB - ea).sqrMagnitude <= (ms.stopB - eb).sqrMagnitude;
                    bool anyJoin = false;

                    for (int c = 0; c < 2 && mroute == null; c++)
                    {
                        bool useA = (c == 0) == nearA;
                        Vector3 jp = useA ? ea + axis * 6f : eb - axis * 6f;
                        jp.y = ea.y;

                        TrackManager.TrackJoin j = tm.FindJoin(jp, 1f);

                        if (j == null)
                            continue;

                        anyJoin = true;
                        didWork = true;

                        Vector3 toJoin = j.pos - mineNode.pos;
                        toJoin.y = 0f;
                        float chordYaw = TrackEdge.DirToYaw(toJoin);
                        float arrive = Mathf.Abs(Mathf.DeltaAngle(j.yawFwd, chordYaw)) <= 90f ? j.yawFwd : j.yawFwd + 180f;

                        Route r = new Route();
                        IEnumerator f = FindRoute(tm, vs, world, v, v, mineNode.pos, mineOut, j.pos, arrive - 180f, r, true);

                        while (f.MoveNext())
                            yield return null;

                        if (r.search != null)
                            mroute = r;
                    }

                    // Das Stationsgleis ist gerade nicht teilbar (z. B. steht ein Fahrzeug darauf): spaeter nochmal.
                    if (!anyJoin && mroute == null)
                    {
                        Vector3 freeEnd;
                        float freeOut;
                        Vector3 toMine = ms.stopB - v.center;
                        toMine.y = 0f;

                        if (!PickEnd(tm, v, toMine, out freeEnd, out freeOut))
                            continue;
                    }

                    // b) Sonst ein freies Ende des Stationsgleises.
                    if (mroute == null)
                    {
                        Vector3 freeEnd;
                        float freeOut;
                        Vector3 toMine = ms.stopB - v.center;
                        toMine.y = 0f;

                        if (PickEnd(tm, v, toMine, out freeEnd, out freeOut))
                        {
                            didWork = true;
                            Route r = new Route();
                            IEnumerator f = FindRoute(tm, vs, world, v, v, freeEnd, freeOut, mineNode.pos, mineOut, r, false);

                            while (f.MoveNext())
                                yield return null;

                            if (r.search != null)
                                mroute = r;
                        }
                    }

                    linksDone.Add(mkey);

                    if (mroute == null)
                    {
                        Debug.Log("[Bahn] Keine Anbindung der Mine von " + v.name + " an den Bahnhof gefunden.");
                        continue;
                    }

                    IEnumerator mbuild = BuildChain(tm, mroute.search, v, v);

                    while (mbuild.MoveNext())
                        yield return null;
                }
            }

            // 2) Die Nachbarn: alle Doerfer in Reichweite planen lassen, dann die naechsten Bahnhoefe nehmen.
            List<VillagePlan> around = vs.FindVillagesAround(v.center, vs.RailLinkRange(tm.railMaxLinkDistance));
            List<VillagePlan> candidates = new List<VillagePlan>();

            foreach (VillagePlan w in around)
            {
                if (w != v && w.hasStop)
                    candidates.Add(w);
            }

            // (FindVillagesAround sortiert schon nach Entfernung zur Mitte dieses Dorfes.)
            int wanted = Mathf.Clamp(tm.railLinksPerStation, 1, 2);
            // Schon belegte Enden des Stationsgleises zaehlen als Verbindung.
            int linked = (EndUsed(tm, v.stopA) ? 1 : 0) + (EndUsed(tm, v.stopB) ? 1 : 0);
            int attempts = 0;

            // Durchgang 0: normale Verbindungen. Durchgang 1 (nur Modus Limited): Hat der Bahnhof noch keinen Anschluss,
            // werden auch weiter entfernte Doerfer probiert, bis einer klappt.
            for (int pass = 0; pass < 2; pass++)
            {
            if (pass == 1)
            {
                linked = (EndUsed(tm, v.stopA) ? 1 : 0) + (EndUsed(tm, v.stopB) ? 1 : 0);

                if (!vs.IsLimited || linked > 0 || candidates.Count == 0)
                    break;

                attempts = 0;
            }

            foreach (VillagePlan w in candidates)
            {
                if (pass == 0 ? (linked >= wanted || attempts >= 6) : (linked >= 1 || attempts >= 4))
                    break;

                string key = LinkKey(v.id, w.id);

                if (linksDone.Contains(key))
                    continue;

                attempts++;
                didWork = true;
                linksDone.Add(key);

                if (!stationsDone.Contains(w.id))
                {
                    BuildStation(tm, w);
                    yield return null;
                }

                Vector3 posV, posW;
                float outV, outW;
                Vector3 dirToW = w.center - v.center;
                dirToW.y = 0f;

                if (!PickEnd(tm, v, dirToW, out posV, out outV) || !PickEnd(tm, w, -dirToW, out posW, out outW))
                {
                    Debug.Log("[Bahn] Keine Strecke " + v.name + " - " + w.name + ": kein freies Ende am Stationsgleis.");
                    continue;
                }

                Route route = new Route();
                IEnumerator find = FindRoute(tm, vs, world, v, w, posV, outV, posW, outW, route);

                while (find.MoveNext())
                    yield return null;

                if (route.search == null)
                {
                    Debug.Log("[Bahn] Keine Strecke " + v.name + " - " + w.name + ": " + route.reason);
                    continue;
                }

                PathSearch search = route.search;

                // Bauen: wenige Stuecke pro Bild.
                IEnumerator build = BuildChain(tm, search, v, w);

                while (build.MoveNext())
                    yield return null;

                linked++;
            }
            }

            // Pro Durchgang nur ein Dorf bearbeiten, an dem etwas zu tun war; dann wieder ruhig.
            if (didWork)
                break;
        }
    }

    static bool EndUsed(TrackManager tm, Vector3 pos)
    {
        TrackNode n = tm.Network.FindNode(pos, 0.6f, false);
        return n != null && n.Degree >= 2;
    }

    // ---------- Stationsgleis ----------

    void BuildStation(TrackManager tm, VillagePlan v)
    {
        stationsDone.Add(v.id);

        if (tm.Network.FindNode(v.stopA, 1f, false) != null || tm.Network.FindNode(v.stopB, 1f, false) != null)
            return;

        // Ein Gleisstueck darf hoechstens MaxEdgeLength lang sein: Ein langes Stationsgleis (mit Ausweichgleis)
        // wird deshalb in der Mitte geteilt (die Mitte ist ein gewoehnlicher Verbindungspunkt).
        Vector3 d = v.stopB - v.stopA;
        d.y = 0f;
        bool split = d.magnitude > TrackSpec.MaxEdgeLength - 2f;

        Vector3 mid = (v.stopA + v.stopB) * 0.5f;

        Vector3[] pts = split ? new Vector3[] { v.stopA, mid, v.stopB } : new Vector3[] { v.stopA, v.stopB };

        for (int i = 0; i + 1 < pts.Length; i++)
        {
            TrackManager.TrackPlan plan = tm.Plan(pts[i], false, 0f, pts[i + 1], false, 0f);

            if (!plan.valid || (i == 0 && tm.CrossesTracks(plan.curve, pts[i], pts[i + 1])))
            {
                Debug.Log("[Bahn] Stationsgleis in " + v.name + " nicht moeglich: " + plan.error);
                return;
            }
        }

        for (int i = 0; i + 1 < pts.Length; i++)
            NetSync.Submit(NetCommand.TrackBuild(0, pts[i], 0, pts[i + 1]));
    }

    // Baut neben dem Stationsgleis ein zweites Gleis als Umgehung: zwei Weichen (10 m von den Enden), dazwischen
    // zwei S-Kurven und ein Stueck Parallelgleis. Es besteht aus fuenf Gleisstuecken, die tangential anschliessen.
    // Rueckgabe: true = fertig (oder aufgegeben), false = spaeter nochmal versuchen (z. B. steht ein Fahrzeug auf dem Gleis).
    bool BuildLoop(TrackManager tm, VillagePlan v)
    {
        if (!v.hasLoop)
            return true;

        Vector3 a = v.stopA, b = v.stopB;
        Vector3 ax = b - a;
        ax.y = 0f;
        float total = ax.magnitude;
        ax /= Mathf.Max(0.01f, total);

        Vector3 sd = v.loopSide;
        float theta, chord, x;
        VillageSystem.LoopShape(v.loopSpacing, out theta, out chord, out x);

        float run = total - 2f * VillageSystem.LoopJoinDist - 2f * x;

        if (run < 2f)
        {
            Debug.Log("[Bahn] Ausweichgleis in " + v.name + ": Stationsgleis zu kurz (" + Mathf.RoundToInt(total) + " m).");
            return true;
        }

        float y = a.y;
        Vector3 jA = a + ax * VillageSystem.LoopJoinDist;
        Vector3 jB = b - ax * VillageSystem.LoopJoinDist;
        jA.y = y;
        jB.y = y;

        // Beide Weichenpunkte muessen auf dem Gleis liegen und teilbar sein (kein Fahrzeug darauf).
        if (tm.FindJoin(jA, 1f) == null || tm.FindJoin(jB, 1f) == null)
            return false;

        float half = theta * 0.5f;
        Vector3 d1 = ax * Mathf.Cos(half) + sd * Mathf.Sin(half);   // Richtung der Sehnen beim Abbiegen zur Seite
        Vector3 d2 = ax * Mathf.Cos(half) - sd * Mathf.Sin(half);   // ... und beim Zurueckbiegen

        Vector3 p1 = jA + d1 * chord;
        Vector3 p2 = p1 + d1 * chord;
        Vector3 p3 = p2 + ax * run;
        Vector3 p4 = p3 + d2 * chord;
        p1.y = p2.y = p3.y = p4.y = y;

        // Drehsinn: Giert das Gleis zur Seite sd "nach rechts" (Gierwinkel waechst), ist sgn = +1.
        float sgn = Vector3.Cross(ax, sd).y >= 0f ? 1f : -1f;
        float yawAx = TrackEdge.DirToYaw(ax);
        float thetaDeg = theta * Mathf.Rad2Deg;

        Vector3[] pts = { jA, p1, p2, p3, p4, jB };

        // Vorab pruefen, ob jedes Stueck nach den Bauregeln moeglich ist (sonst bliebe ein halbes Gleis stehen).
        TrackManager.TrackPlan[] plans = new TrackManager.TrackPlan[5];
        plans[0] = tm.Plan(pts[0], true, yawAx, pts[1], false, 0f);
        plans[1] = tm.Plan(pts[1], true, yawAx + sgn * thetaDeg, pts[2], false, 0f);
        plans[2] = tm.Plan(pts[2], true, yawAx, pts[3], false, 0f);
        plans[3] = tm.Plan(pts[3], true, yawAx, pts[4], false, 0f);
        plans[4] = tm.Plan(pts[4], true, yawAx - sgn * thetaDeg, pts[5], true, yawAx);

        for (int i = 0; i < plans.Length; i++)
        {
            if (!plans[i].valid)
            {
                Debug.Log("[Bahn] Ausweichgleis in " + v.name + " nicht moeglich (Stueck " + (i + 1) + "): " + plans[i].error);
                return true;
            }
        }

        // Bau: Weiche A -> P1 -> P2 -> P3 -> P4 -> Weiche B.
        for (int i = 0; i < 5; i++)
        {
            NetSync.Submit(NetCommand.TrackBuild(0, pts[i], 0, pts[i + 1]));

            if (tm.Network.FindNode(pts[i + 1], 0.8f, false) == null)
            {
                Debug.Log("[Bahn] Ausweichgleis in " + v.name + ": Bau bei Stueck " + (i + 1) + " fehlgeschlagen.");
                return true;
            }
        }

        return true;
    }

    // ---------- Wegsuche vorbereiten ----------

    // Ergebnis einer Routensuche (Coroutinen koennen keine "out"-Werte liefern).
    class Route
    {
        public PathSearch search;   // null = nichts gefunden
        public string reason;
    }

    // Sucht eine Strecke von posA nach posB und prueft sie mit den echten Bauregeln. Klappt es nicht, wird mit
    // groesserem Kurven-Sicherheitsabstand (weitere Bogen, groessere Schritte) erneut gesucht.
    static readonly float[] safeties = { 1.15f, 1.4f, 1.8f };

    static IEnumerator FindRoute(TrackManager tm, VillageSystem vs, VoxelWorld world, VillagePlan a, VillagePlan b,
                                 Vector3 posA, float outA, Vector3 posB, float outB, Route result,
                                 bool goalIsJoin = false)
    {
        result.reason = "";

        for (int i = 0; i < safeties.Length; i++)
        {
            PathSearch s = new PathSearch();
            s.tm = tm;
            s.world = world;
            s.start = posA;
            s.startYaw = outA;
            s.goal = posB;
            s.goalYaw = outB + 180f;         // Ankunft: entgegen der Richtung, in die das Ende zeigt
            s.villageA = a;
            s.villageB = b;
            s.villages = new List<VillagePlan>(vs.KnownVillages);
            s.safety = safeties[i];
            s.goalIsJoin = goalIsJoin;
            s.Init();

            // Wegsuche in kleinen Haeppchen, damit das Spiel nicht ruckelt.
            while (s.Step(300, tm.railSearchMsPerFrame) == PathSearch.Status.Running)
                yield return null;

            if (s.status != PathSearch.Status.Found)
            {
                result.reason = "kein Weg gefunden (" + s.expanded + " Zustaende geprueft)";
                continue;
            }

            string error = ValidateChain(tm, s);

            if (error != null)
            {
                result.reason = "verworfen: " + error;
                continue;
            }

            result.search = s;
            yield break;
        }
    }

    // Baut ein einzelnes Gleisstueck (Haltestelle). true = es steht jetzt (oder stand schon).
    static bool BuildStub(TrackManager tm, Vector3 a, Vector3 b, string name)
    {
        if (tm.Network.FindNode(a, 1f, false) != null || tm.Network.FindNode(b, 1f, false) != null)
            return tm.Network.FindNode(a, 1f, false) != null && tm.Network.FindNode(b, 1f, false) != null;

        TrackManager.TrackPlan plan = tm.Plan(a, false, 0f, b, false, 0f);

        if (!plan.valid || tm.CrossesTracks(plan.curve, a, b))
        {
            Debug.Log("[Bahn] Haltestellengleis " + name + " nicht moeglich: " + plan.error);
            return false;
        }

        NetSync.Submit(NetCommand.TrackBuild(0, a, 0, b));
        return tm.Network.FindNode(b, 0.6f, false) != null;
    }

    // Das Ende des Stationsgleises, das am besten zur Richtung "toward" passt und noch frei ist.
    static bool PickEnd(TrackManager tm, VillagePlan v, Vector3 toward, out Vector3 pos, out float outwardYaw)
    {
        pos = Vector3.zero;
        outwardYaw = 0f;

        Vector3[] ends = { v.stopA, v.stopB };
        float bestScore = float.MinValue;
        bool found = false;

        for (int i = 0; i < 2; i++)
        {
            TrackNode n = tm.Network.FindNode(ends[i], 0.6f, true);
            float yaw;

            if (n == null || !tm.Network.OutwardYaw(n, out yaw))
                continue;

            float score = Vector3.Dot(TrackEdge.YawToDir(yaw), toward.normalized);

            if (score > bestScore)
            {
                bestScore = score;
                pos = n.pos;
                outwardYaw = yaw;
                found = true;
            }
        }

        return found;
    }

    // ---------- Pruefen und Bauen ----------

    // Rechnet die ganze Strecke mit den echten Bauregeln durch, bevor das erste Stueck gebaut wird.
    static string ValidateChain(TrackManager tm, PathSearch s)
    {
        Vector3 a = s.start;
        float yaw = s.startYaw;

        for (int i = 0; i < s.waypoints.Count; i++)
        {
            Vector3 b = s.waypoints[i];
            TrackManager.TrackPlan plan = tm.Plan(a, true, yaw, b, false, 0f);

            if (!plan.valid)
                return plan.error;

            if (tm.CrossesTracks(plan.curve, a, b))
                return "track.err.occupied";

            if (HitsPlatform(s, plan.curve))
                return "Bahnsteig im Weg";

            yaw = plan.yawEnd;
            a = b;
        }

        TrackManager.TrackPlan last = tm.Plan(a, true, yaw, s.goal, true, s.goalYaw);

        if (!last.valid)
            return last.error;

        // An einer Weiche zweigt das Gleis flach ab: dort darf es nah am Hauptgleis liegen (wie beim echten Bau).
        if (tm.CrossesTracks(last.curve, a, s.goal, s.goalIsJoin ? 14f : 3f))
            return "track.err.occupied";

        if (HitsPlatform(s, last.curve))
            return "Bahnsteig im Weg";

        return null;
    }

    // Laeuft die Kurve ueber einen Bahnsteig des Dorfes (Platzhalter-Platte, ca. 3,4 m breit)?
    static bool HitsPlatform(PathSearch s, TrackEdge curve)
    {
        if (curve == null || curve.pts == null)
            return false;

        VillagePlan[] vs = { s.villageA, s.villageB };

        for (int k = 0; k < vs.Length; k++)
        {
            if (vs[k] == null || (k == 1 && vs[1] == vs[0]))
                continue;

            foreach (VillagePart part in vs[k].parts)
            {
                if (part.type != VillageSystem.PartPlatform)
                    continue;

                float r = part.yaw * Mathf.Deg2Rad;
                float c = Mathf.Cos(r), sn = Mathf.Sin(r);

                for (int i = 0; i < curve.pts.Length; i += 2)
                {
                    float dx = curve.pts[i].x - part.pos.x, dz = curve.pts[i].z - part.pos.z;
                    float along = dx * c - dz * sn;
                    float across = dx * sn + dz * c;

                    if (Mathf.Abs(along) <= part.size.x * 0.5f + 0.5f && Mathf.Abs(across) <= part.size.y * 0.5f + 0.8f)
                        return true;
                }
            }
        }

        return false;
    }

    IEnumerator BuildChain(TrackManager tm, PathSearch s, VillagePlan v, VillagePlan w)
    {
        List<Vector3> points = new List<Vector3>(s.waypoints);
        points.Add(s.goal);

        Vector3 a = s.start;
        float length = 0f;

        for (int i = 0; i < points.Count; i++)
        {
            Vector3 b = points[i];

            NetSync.Submit(NetCommand.TrackBuild(0, a, 0, b));

            length += Vector3.Distance(a, b);
            a = b;

            if (tm.Network.FindNode(b, 0.6f, false) == null)
            {
                Debug.LogWarning("[Bahn] Strecke " + v.name + " - " + w.name + " bricht bei Stueck " + (i + 1) +
                                 " ab (Bau abgelehnt).");
                yield break;
            }

            // Zwei Stuecke pro Bild (Einebnen und Mesh-Bau brauchen etwas Zeit).
            if (i % 2 == 1)
                yield return null;
        }

        Debug.Log("[Bahn] Strecke " + v.name + " - " + w.name + " gebaut (" + points.Count + " Stuecke, ca. " +
                  Mathf.RoundToInt(length) + " m).");
    }

    // =====================================================================
    //  Wegsuche (A*) ueber das natuerliche Gelaende
    //
    //  Ein Zustand ist Ort + Fahrtrichtung + Gleishoehe. Von dort geht es mit einem Bogenstueck
    //  (Sehne "step" Meter, leicht links oder rechts) weiter. Die Gleishoehe folgt dem Gelaende,
    //  darf aber pro Stueck nur so viel steigen, wie die Steigungsgrenze erlaubt, und muss das Ziel
    //  rechtzeitig erreichen koennen.
    // =====================================================================
    public class PathSearch
    {
        public enum Status { Running, Found, Failed }

        public TrackManager tm;
        public VoxelWorld world;
        public Vector3 start, goal;
        public float startYaw, goalYaw;
        public VillagePlan villageA, villageB;
        public List<VillagePlan> villages;
        public bool goalIsJoin;          // Ziel ist eine Weiche mitten auf einem Gleis (kein freies Ende)
        public float safety = 1.15f;     // Kurven-Sicherheitsabstand: Bogen mit mindestens MinRadius * safety

        public Status status = Status.Running;
        public int expanded;
        public List<Vector3> waypoints = new List<Vector3>();   // Zwischenpunkte (ohne Start und Ziel)

        class State
        {
            public float x, z, y, yaw, g, f;
            public int parent;
        }

        readonly List<State> states = new List<State>();
        readonly List<int> heap = new List<int>();
        readonly Dictionary<long, float> bestG = new Dictionary<long, float>();
        readonly HashSet<long> trackCells = new HashSet<long>();

        float step = 18f;                 // Sehne eines Bogenstuecks (Meter), richtet sich nach dem Kurvenradius
        float cell = 8f;                  // Raster fuer "schon besucht"
        float grade;                      // erlaubte Steigung (0,06 = 6 %)
        float maxCutFill;
        int budget;

        float[] turns;                    // Kursaenderungen pro Stueck (halber Richtungswechsel)

        public void Init()
        {
            grade = Mathf.Min(tm.railMaxGradePercent * 0.01f, TrackSpec.MaxGrade * 0.9f);
            maxCutFill = tm.railMaxCutFill;
            budget = Mathf.Max(500, tm.railSearchBudget);

            // Schrittweite und groesste Kurve aus dem Mindestradius ableiten: Eine Sehne "step", die um den Winkel
            // "turn" vom Kurs abweicht, ist ein Bogen mit Radius step / (2 sin(turn)). Der muss >= MinRadius * safety sein.
            float radius = TrackSpec.MinRadius * Mathf.Max(1f, safety);
            step = Mathf.Clamp(radius * 0.8f, 18f, 40f);
            float maxTurn = Mathf.Asin(Mathf.Clamp01(step / (2f * radius))) * Mathf.Rad2Deg;
            maxTurn = Mathf.Clamp(maxTurn, 6f, 36f);
            cell = Mathf.Max(8f, step * 0.45f);
            turns = new float[] { -maxTurn, -maxTurn * 2f / 3f, -maxTurn / 3f, 0f, maxTurn / 3f, maxTurn * 2f / 3f, maxTurn };

            // Bestehende Gleise merken (4-m-Raster), damit die neue Strecke nicht hineinlaeuft.
            foreach (TrackEdge e in tm.Network.edges.Values)
            {
                if (e.pts == null || tm.Network.bridgeEdges.Contains(e.id))
                    continue;

                for (int i = 0; i < e.pts.Length; i += 3)
                    trackCells.Add(TrackCell(e.pts[i].x, e.pts[i].z));
            }

            State s = new State();
            s.x = start.x; s.z = start.z; s.y = start.y; s.yaw = startYaw;
            s.g = 0f; s.parent = -1;
            s.f = Heuristic(s);

            states.Add(s);
            Push(0);
            bestG[Key(s.x, s.z, s.yaw)] = 0f;
        }

        static long TrackCell(float x, float z)
        {
            int cx = Mathf.FloorToInt(x / 4f), cz = Mathf.FloorToInt(z / 4f);
            return ((long)cx << 32) | (uint)cz;
        }

        long Key(float x, float z, float yaw)
        {
            int cx = Mathf.RoundToInt(x / cell), cz = Mathf.RoundToInt(z / cell);
            int bin = Mathf.RoundToInt(Mathf.Repeat(yaw, 360f) / 15f) % 24;
            return (((long)cx & 0xFFFFF) << 40) | (((long)cz & 0xFFFFF) << 16) | (long)bin;
        }

        float Heuristic(State s)
        {
            float dx = goal.x - s.x, dz = goal.z - s.z;
            float dist = Mathf.Sqrt(dx * dx + dz * dz);
            float climb = Mathf.Abs(s.y - goal.y) / Mathf.Max(0.01f, grade);

            // Etwas gierig (1,15), das beschleunigt die Suche deutlich.
            return Mathf.Max(dist, climb) * 1.15f;
        }

        // ---------- Halde (Binary Heap) ----------

        void Push(int i)
        {
            heap.Add(i);
            int c = heap.Count - 1;

            while (c > 0)
            {
                int p = (c - 1) / 2;

                if (states[heap[p]].f <= states[heap[c]].f)
                    break;

                int t = heap[p]; heap[p] = heap[c]; heap[c] = t;
                c = p;
            }
        }

        int Pop()
        {
            int top = heap[0];
            int last = heap[heap.Count - 1];
            heap.RemoveAt(heap.Count - 1);

            if (heap.Count > 0)
            {
                heap[0] = last;
                int c = 0;

                while (true)
                {
                    int l = c * 2 + 1, r = l + 1, m = c;

                    if (l < heap.Count && states[heap[l]].f < states[heap[m]].f) m = l;
                    if (r < heap.Count && states[heap[r]].f < states[heap[m]].f) m = r;
                    if (m == c) break;

                    int t = heap[m]; heap[m] = heap[c]; heap[c] = t;
                    c = m;
                }
            }

            return top;
        }

        // ---------- Hindernisse ----------

        bool Blocked(float x, float z)
        {
            // Bestehende Gleise (ausser rund um Start und Ziel, dort schliesst die Strecke ja an).
            if (Flat(x - start.x, z - start.z) > 30f && Flat(x - goal.x, z - goal.z) > 30f)
            {
                int cx = Mathf.FloorToInt(x / 4f), cz = Mathf.FloorToInt(z / 4f);

                for (int i = -1; i <= 1; i++)
                    for (int j = -1; j <= 1; j++)
                    {
                        if (trackCells.Contains(((long)(cx + i) << 32) | (uint)(cz + j)))
                            return true;
                    }
            }

            foreach (VillagePlan v in villages)
            {
                if (v == villageA || v == villageB)
                {
                    // Das eigene Dorf: nicht durch Strassen und Gebaeude (Bahnsteig und Gleisbett sind frei).
                    if (Flat(x - v.center.x, z - v.center.z) < v.radius + 2f && InsideParts(v, x, z, 7f))
                        return true;
                }
                else if (Flat(x - v.center.x, z - v.center.z) < v.radius + 10f)
                {
                    return true;
                }
            }

            return false;
        }

        static float Flat(float dx, float dz)
        {
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        // Liegt der Punkt in einem Gebaeude oder auf einer Strasse des Dorfes (mit Abstand "inflate")?
        static bool InsideParts(VillagePlan v, float x, float z, float inflate)
        {
            foreach (VillagePart part in v.parts)
            {
                if (part.type == VillageSystem.PartSign || part.type == VillageSystem.PartPlatform ||
                    part.type == VillageSystem.PartRailBed)
                    continue;

                float r = part.yaw * Mathf.Deg2Rad;
                float c = Mathf.Cos(r), s = Mathf.Sin(r);

                // Laengsachse des Teils (Breite size.x): (cos, -sin); Querachse (size.y): (sin, cos).
                float dx = x - part.pos.x, dz = z - part.pos.z;
                float along = dx * c - dz * s;
                float across = dx * s + dz * c;

                if (Mathf.Abs(along) <= part.size.x * 0.5f + inflate && Mathf.Abs(across) <= part.size.y * 0.5f + inflate)
                    return true;
            }

            return false;
        }

        // ---------- Suche ----------

        // Macht bis zu "count" Schritte der Suche.
        // Rechnet hoechstens "count" Zustaende, hoert aber schon frueher auf, wenn "maxMs" Millisekunden
        // verbraucht sind (so bleibt das Bild fluessig, auch wenn die Gelaendeabfragen teuer sind).
        public Status Step(int count, float maxMs)
        {
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();

            if (status != Status.Running)
                return status;

            for (int n = 0; n < count; n++)
            {
                if (heap.Count == 0 || expanded >= budget)
                {
                    status = Status.Failed;
                    return status;
                }

                int index = Pop();
                State s = states[index];
                expanded++;

                // Ziel in Reichweite? Dann pruefen, ob das letzte Stueck mit beiden festen Richtungen geht.
                if (TryFinish(index, s))
                {
                    status = Status.Found;
                    return status;
                }

                Expand(index, s);

                if (sw.Elapsed.TotalMilliseconds > maxMs)
                    break;
            }

            return Status.Running;
        }

        bool TryFinish(int index, State s)
        {
            float dist = Flat(goal.x - s.x, goal.z - s.z);

            if (dist > 58f || dist < TrackSpec.MinEdgeLength + 0.5f)
                return false;

            Vector3 from = new Vector3(s.x, s.y, s.z);
            Vector3 chord = goal - from;
            chord.y = 0f;
            float chordYaw = TrackEdge.DirToYaw(chord);

            if (Mathf.Abs(Mathf.DeltaAngle(s.yaw, chordYaw)) > 70f || Mathf.Abs(Mathf.DeltaAngle(chordYaw, goalYaw)) > 70f)
                return false;

            TrackManager.TrackPlan plan = tm.Plan(from, true, s.yaw, goal, true, goalYaw, safety);

            if (!plan.valid)
                return false;

            // Weg zurueckverfolgen: alle Zustaende ausser dem Start sind Zwischenpunkte.
            List<Vector3> path = new List<Vector3>();
            int i = index;

            while (i > 0)
            {
                State t = states[i];
                path.Add(new Vector3(t.x, t.y, t.z));
                i = t.parent;
            }

            path.Reverse();
            waypoints = path;
            return true;
        }

        void Expand(int index, State s)
        {
            float goalDist = Flat(goal.x - s.x, goal.z - s.z);

            foreach (float turn in turns)
            {
                float bearing = s.yaw + turn;
                Vector3 dir = TrackEdge.YawToDir(bearing);

                float nx = s.x + dir.x * step;
                float nz = s.z + dir.z * step;
                float nyaw = s.yaw + 2f * turn;

                if (!world.IsInsideWorld(new Vector3(nx, 0f, nz), 15f))
                    continue;

                if (Blocked(nx, nz) || Blocked(s.x + dir.x * step * 0.5f, s.z + dir.z * step * 0.5f))
                    continue;

                // Gleishoehe: folgt dem Gelaende, begrenzt durch die Steigung und durch das Ziel.
                float natural = world.GetNaturalHeight(nx, nz);
                float maxDy = grade * step * 0.97f;
                float ny = Mathf.Clamp(natural, s.y - maxDy, s.y + maxDy);

                float dGoal = Flat(goal.x - nx, goal.z - nz);
                float reach = grade * Mathf.Max(0f, dGoal - 10f) * 0.95f;
                ny = Mathf.Clamp(ny, goal.y - reach, goal.y + reach);

                if (Mathf.Abs(ny - s.y) > maxDy + 0.001f)
                    continue;

                // Abweichung vom Gelaende: nicht nur in der Gleismitte, sondern auch 2,5 m daneben (dort liegen
                // Schotterbett und Uebergang). Quer zum Hang waere das Gleis sonst auf der Bergseite im Boden versenkt.
                Vector3 side = new Vector3(dir.z, 0f, -dir.x);
                float dev = 0f;

                for (int k = 1; k <= 2; k++)
                {
                    float f = k == 2 ? 1f : 0.5f;
                    float px = s.x + dir.x * step * f;
                    float pz = s.z + dir.z * step * f;
                    float py = Mathf.Lerp(s.y, ny, f);

                    dev = Mathf.Max(dev, Mathf.Abs(world.GetNaturalHeight(px, pz) - py));
                    dev = Mathf.Max(dev, Mathf.Abs(world.GetNaturalHeight(px + side.x * 2.5f, pz + side.z * 2.5f) - py));
                    dev = Mathf.Max(dev, Mathf.Abs(world.GetNaturalHeight(px - side.x * 2.5f, pz - side.z * 2.5f) - py));
                }

                if (dev > maxCutFill)
                    continue;

                // Haenge neben der Strecke: Dort wuerde eine Boeschung (Einschnitt bzw. Damm) bis zum Gleis reichen.
                // Gemessen wird, wie weit das Gelaende 6 m und 12 m seitlich ueber die erlaubte Boeschung hinausragt.
                float sideExcess = 0f;
                float slopeAllowed = Mathf.Max(0.15f, tm.Network != null && world != null ? world.maxBackfillSlope : 0.6f);

                if (tm.railMaxSideCut > 0f)
                {
                    for (int k = 1; k <= 2; k++)
                    {
                        float f = k == 2 ? 1f : 0.5f;
                        float px = s.x + dir.x * step * f;
                        float pz = s.z + dir.z * step * f;
                        float py = Mathf.Lerp(s.y, ny, f);

                        for (int o = 1; o <= 2; o++)
                        {
                            float off = o * 6f;
                            float cone = slopeAllowed * (off - 2.5f);
                            float hp = Mathf.Abs(world.GetNaturalHeight(px + side.x * off, pz + side.z * off) - py);
                            float hm = Mathf.Abs(world.GetNaturalHeight(px - side.x * off, pz - side.z * off) - py);
                            sideExcess = Mathf.Max(sideExcess, Mathf.Max(hp, hm) - cone);
                        }
                    }

                    sideExcess = Mathf.Max(0f, sideExcess);

                    if (sideExcess > tm.railMaxSideCut)
                        continue;
                }

                // Kosten: Weg, Erdarbeiten, Hoehenaenderung, ein bisschen Abneigung gegen Kurven.
                float w = tm.railTerrainFollowing;
                float cost = step * (1f + w * dev + 0.5f * w * dev * dev + w * (0.5f * sideExcess + 0.15f * sideExcess * sideExcess)) + Mathf.Abs(ny - s.y) * 4f + Mathf.Abs(turn) * 0.08f;
                float g = s.g + cost;

                long key = Key(nx, nz, nyaw);
                float old;

                if (bestG.TryGetValue(key, out old) && old <= g)
                    continue;

                bestG[key] = g;

                State t = new State();
                t.x = nx; t.z = nz; t.y = ny; t.yaw = nyaw;
                t.g = g; t.parent = index;
                t.f = g + Heuristic(t);

                states.Add(t);
                Push(states.Count - 1);
            }
        }
    }
}