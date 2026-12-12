#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public enum RuleScope
{
    Alle,
    Maschinen,
    Gegenstaende,
    Bauteile
}

public enum RuleCheck
{
    [Tooltip("Mindestens so viele Ports mit diesem Stoff (und dieser Richtung).")]
    HatPort,
    [Tooltip("Das Prefab braucht dieses Skript (Klassenname).")]
    HatSkript,
    [Tooltip("Die laengste Seite darf nicht groesser sein (Meter).")]
    GroesseMax,
    [Tooltip("Die laengste Seite muss mindestens so gross sein (Meter).")]
    GroesseMin,
    [Tooltip("Muss im Baumenue stehen.")]
    InBaumenue
}

public enum RuleDirection
{
    Egal,
    Eingang,
    Ausgang
}

// =====================================================================
//  PrefabRuleSet: Deine eigenen Pruefregeln fuer den Prefab-Manager.
//  Anlegen/Oeffnen: im Prefab-Manager auf "Regeln" klicken (legt Assets/Editor/PrefabRegeln.asset an).
//
//  Beispiel: "Alle Maschinen der Kategorie power brauchen einen Strom-Port"
//   -> Scope = Maschinen, Category = power, Check = HatPort, Port Medium = Power, Min Count = 1.
//  Verstoesse erscheinen im Manager als Hinweis (oder Fehler) mit dem Namen der Regel.
// =====================================================================
[CreateAssetMenu(menuName = "Factocreative/Prefab-Regeln", fileName = "PrefabRegeln")]
public class PrefabRuleSet : ScriptableObject
{
    [Serializable]
    public class Rule
    {
        public string name = "Neue Regel";
        public bool enabled = true;
        public RuleScope scope = RuleScope.Maschinen;

        [Tooltip("Nur Prefabs dieser Kategorie (z. B. power). Leer = alle.")]
        public string category = "";

        public RuleCheck check = RuleCheck.HatPort;

        [Header("Bei 'HatPort'")]
        public PortMedium portMedium = PortMedium.Power;
        public RuleDirection portDirection = RuleDirection.Egal;
        [Min(1)] public int minCount = 1;

        [Header("Bei 'HatSkript'")]
        public string scriptName = "";

        [Header("Bei 'GroesseMax' / 'GroesseMin'")]
        public float meters = 10f;

        [Header("Ergebnis")]
        [Tooltip("An: Verstoss ist ein Fehler, sonst ein Hinweis.")]
        public bool isError = false;

        [Tooltip("Eigener Text. Leer = automatischer Text.")]
        public string message = "";
    }

    public List<Rule> rules = new List<Rule>
    {
        new Rule { name = "Strom-Maschinen brauchen einen Strom-Port (Beispiel, bitte anpassen)", scope = RuleScope.Maschinen, category = "power", check = RuleCheck.HatPort, portMedium = PortMedium.Power },
        new Rule { name = "Keine Maschine größer als 25 m (Beispiel)", scope = RuleScope.Maschinen, check = RuleCheck.GroesseMax, meters = 25f }
    };

    // ---------- Suchen / Anlegen ----------

    public static PrefabRuleSet Find()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:PrefabRuleSet"))
        {
            PrefabRuleSet set = AssetDatabase.LoadAssetAtPath<PrefabRuleSet>(AssetDatabase.GUIDToAssetPath(guid));

            if (set != null)
                return set;
        }

        return null;
    }

    public static PrefabRuleSet FindOrCreate()
    {
        PrefabRuleSet set = Find();

        if (set != null)
            return set;

        if (!AssetDatabase.IsValidFolder("Assets/Editor"))
            AssetDatabase.CreateFolder("Assets", "Editor");

        set = CreateInstance<PrefabRuleSet>();
        AssetDatabase.CreateAsset(set, "Assets/Editor/PrefabRegeln.asset");
        AssetDatabase.SaveAssets();
        return set;
    }

    // ---------- Auswerten ----------

    private static readonly Dictionary<string, Type> typeCache = new Dictionary<string, Type>();

    private static Type FindType(string name)
    {
        if (string.IsNullOrEmpty(name))
            return null;

        Type t;

        if (typeCache.TryGetValue(name, out t))
            return t;

        foreach (Type c in TypeCache.GetTypesDerivedFrom<Component>())
        {
            if (c.Name == name)
            {
                t = c;
                break;
            }
        }

        typeCache[name] = t;
        return t;
    }

    private bool Applies(Rule r, PrefabInfo info)
    {
        switch (r.scope)
        {
            case RuleScope.Maschinen: if (info.kind != PrefabKind.Machine) return false; break;
            case RuleScope.Gegenstaende: if (info.kind != PrefabKind.Item) return false; break;
            case RuleScope.Bauteile: if (info.kind != PrefabKind.Piece) return false; break;
        }

        if (!string.IsNullOrEmpty(r.category) && !string.Equals(r.category.Trim(), info.category, StringComparison.OrdinalIgnoreCase))
            return false;

        return true;
    }

    public void Evaluate(PrefabInfo info, GameObject go)
    {
        foreach (Rule r in rules)
        {
            if (r == null || !r.enabled || !Applies(r, info))
                continue;

            string fail = null;
            float big = info.hasBounds ? Mathf.Max(info.size.x, Mathf.Max(info.size.y, info.size.z)) : 0f;

            switch (r.check)
            {
                case RuleCheck.HatPort:
                {
                    int n = 0;

                    foreach (Port p in go.GetComponentsInChildren<Port>(true))
                    {
                        if (p.RawMedium != r.portMedium)
                            continue;

                        if (r.portDirection == RuleDirection.Eingang && p.Direction != PortDirection.Input && p.Direction != PortDirection.Both)
                            continue;

                        if (r.portDirection == RuleDirection.Ausgang && p.Direction != PortDirection.Output && p.Direction != PortDirection.Both)
                            continue;

                        n++;
                    }

                    if (n < r.minCount)
                        fail = "braucht mindestens " + r.minCount + " Port(s) „" + PrefabScanner.MediumName(r.portMedium) + "“" + (r.portDirection == RuleDirection.Egal ? "" : " (" + r.portDirection + ")") + ", hat " + n + ".";

                    break;
                }

                case RuleCheck.HatSkript:
                {
                    Type t = FindType(r.scriptName);

                    if (t == null)
                        fail = "das Skript „" + r.scriptName + "“ gibt es nicht (Tippfehler im Klassennamen?).";
                    else if (go.GetComponentInChildren(t, true) == null)
                        fail = "braucht das Skript „" + r.scriptName + "“.";

                    break;
                }

                case RuleCheck.GroesseMax:
                    if (info.hasBounds && big > r.meters)
                        fail = "ist mit " + big.ToString("0.0") + " m größer als erlaubt (" + r.meters.ToString("0.0") + " m).";
                    break;

                case RuleCheck.GroesseMin:
                    if (info.hasBounds && big < r.meters)
                        fail = "ist mit " + big.ToString("0.00") + " m kleiner als verlangt (" + r.meters.ToString("0.00") + " m).";
                    break;

                case RuleCheck.InBaumenue:
                    if (!info.inMenu)
                        fail = "muss im Baumenü stehen.";
                    break;
            }

            if (fail != null)
                PrefabScanner.Add(info, r.isError, "Regel „" + r.name + "“: " + (string.IsNullOrEmpty(r.message) ? fail : r.message));
        }
    }
}
#endif