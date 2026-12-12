#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  PrefabConnectionTest: Prueft, womit sich die Ports eines Prefabs verbinden lassen.
//
//  Jedes Prefab wird einmal unsichtbar im Editor erzeugt (ohne dass Spielskripte starten) und die echte Regel
//  Port.CanConnect(...) gegen alle Ports der anderen Prefabs getestet. So sieht man, ob z. B. ein Wasser-Einlauf
//  ueberhaupt einen passenden Auslauf im Projekt hat.
// =====================================================================
public class ConnResult
{
    public readonly List<string> lines = new List<string>();
    public int issues;   // Ports ohne jeden Partner
}

public static class PrefabConnectionTest
{
    private class Entry
    {
        public PrefabInfo info;
        public GameObject instance;
        public Port[] ports;
    }

    // Testet alle uebergebenen Prefabs gegeneinander. Ergebnis je Prefab-Pfad.
    public static Dictionary<string, ConnResult> Run(List<PrefabInfo> targets, List<PrefabInfo> all)
    {
        Dictionary<string, ConnResult> results = new Dictionary<string, ConnResult>();
        List<Entry> entries = new List<Entry>();

        try
        {
            foreach (PrefabInfo i in all)
            {
                if (i.portCount == 0 || i.kind == PrefabKind.Item)
                    continue;

                Entry e = new Entry();
                e.info = i;
                e.instance = (GameObject)Object.Instantiate(i.asset);
                e.instance.hideFlags = HideFlags.HideAndDontSave;
                e.ports = e.instance.GetComponentsInChildren<Port>(true);
                entries.Add(e);
            }

            foreach (PrefabInfo t in targets)
            {
                Entry mine = entries.Find(x => x.info == t);
                ConnResult res = new ConnResult();
                results[t.path] = res;

                if (mine == null)
                    continue;

                foreach (Port p in mine.ports)
                {
                    // Partner suchen: andere Prefabs und eine zweite Kopie derselben Art
                    SortedDictionary<string, int> partners = new SortedDictionary<string, int>();

                    foreach (Entry other in entries)
                    {
                        // Gegen eine Kopie des eigenen Prefabs: die Ports der eigenen Instanz zaehlen als "dasselbe Geraet",
                        // deshalb wird fuer den Selbsttest eine zweite Instanz benutzt.
                        GameObject opponent = other.instance;
                        Port[] opponentPorts = other.ports;
                        GameObject extra = null;

                        if (other == mine)
                        {
                            extra = (GameObject)Object.Instantiate(t.asset);
                            extra.hideFlags = HideFlags.HideAndDontSave;
                            opponent = extra;
                            opponentPorts = extra.GetComponentsInChildren<Port>(true);
                        }

                        foreach (Port q in opponentPorts)
                        {
                            if (p.CanConnect(q))
                            {
                                string key = other.info.name + "." + q.name;
                                int n;
                                partners.TryGetValue(key, out n);
                                partners[key] = n + 1;
                            }
                        }

                        if (extra != null)
                            Object.DestroyImmediate(extra);
                    }

                    string what = PrefabScanner.MediumName(p.RawMedium) + ", " + (p.RawMedium == PortMedium.Power ? (p.CableSize == PortCableSize.Small ? "dünn" : "normal") : p.Direction.ToString());

                    if (partners.Count == 0)
                    {
                        res.issues++;
                        res.lines.Add("✖ " + p.name + " (" + what + "): kein passender Partner im Projekt.");
                    }
                    else
                    {
                        List<string> names = new List<string>();

                        foreach (KeyValuePair<string, int> kv in partners)
                        {
                            if (names.Count < 8)
                                names.Add(kv.Key);
                        }

                        res.lines.Add("✔ " + p.name + " (" + what + "): " + partners.Count + " Partner, z. B. " + string.Join(", ", names.ToArray()) + (partners.Count > 8 ? " …" : ""));
                    }
                }
            }
        }
        finally
        {
            foreach (Entry e in entries)
            {
                if (e.instance != null)
                    Object.DestroyImmediate(e.instance);
            }
        }

        return results;
    }
}
#endif