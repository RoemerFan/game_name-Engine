using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

// =====================================================================
//  Composition: die ZUSAMMENSETZUNG von Metall in Prozent (Massenanteile), z. B. 94,5 % Eisen, 3,8 % Kohlenstoff,
//  1,2 % Mangan ... Erz, Schmelze, Barren, Blech und Stab tragen so eine Zusammensetzung.
//
//  EINRICHTUNG (Inspector, optional): An der MetalRegistry pflegst du die "Elements" (welche Elemente es gibt) und
//  die "Classes" (aus welcher Zusammensetzung welcher Name wird, z. B. Kohlenstoff unter 2,1 % = Stahl). Ohne
//  Eintraege gelten die eingebauten Voreinstellungen (Fe, C, Mn, Si, P, S, Cu, Sn, Cr, Ni und die Namen
//  Schmiedeeisen, Stahl, Gusseisen, Roheisen, Edelstahl).
//
//  DARSTELLUNG: Im Spiel ist eine Zusammensetzung ein float-Feld (ein Wert pro Element, Summe = 100). Als Text
//  (Speichern, Mehrspieler) sieht sie so aus: "Fe:94.5,C:3.8,Mn:1.2,Si:0.5". Sie wird mit "#" an die Metall-ID
//  gehaengt, wo bisher nur die ID uebertragen wurde ("Iron#Fe:94.5,C:3.8"). Alte Daten ohne Zusammensetzung
//  bekommen die Standard-Zusammensetzung des Metalls (MetalDef > Default Composition).
// =====================================================================

// Ein Element (Eisen, Kohlenstoff ...). Wird im Inspector an der MetalRegistry gepflegt.
[System.Serializable]
public class ElementDef
{
    [Tooltip("Kurzzeichen, z. B. Fe. Dieses Wort steht in den Zusammensetzungen (Speicherstand!).")]
    public string id = "Fe";
    [Tooltip("Anzeigename, falls es keinen Textschluessel gibt.")]
    public string displayName = "Eisen";
    [Tooltip("Optional: Textschluessel fuer den Namen, z. B. element.Fe.")]
    public string nameKey = "";
    public Color color = new Color(0.55f, 0.55f, 0.58f);
}

// Eine Bedingung an ein Element: Anteil zwischen min und max (Prozent).
[System.Serializable]
public class ElementRange
{
    public string element = "C";
    public float minPercent = 0f;
    public float maxPercent = 100f;
}

// Eine Benennungsregel: Passen ALLE Bedingungen, bekommt das Material diesen Namen. Die erste passende Regel gewinnt.
[System.Serializable]
public class ClassRule
{
    [Tooltip("Kennwort, z. B. steel. Der Name steht in den Sprachdateien unter alloy.<Kennwort>.")]
    public string id = "steel";
    public string displayName = "Stahl";
    public List<ElementRange> conditions = new List<ElementRange>();
}

public static class Composition
{
    private static readonly List<ElementDef> elements = DefaultElements();
    private static readonly List<ClassRule> rules = DefaultRules();

    // ---------- Voreinstellungen ----------

    private static ElementDef E(string id, string name, float r, float g, float b)
    {
        return new ElementDef { id = id, displayName = name, nameKey = "element." + id, color = new Color(r, g, b) };
    }

    public static List<ElementDef> DefaultElements()
    {
        return new List<ElementDef>
        {
            E("Fe", "Eisen", 0.55f, 0.55f, 0.58f),
            E("C", "Kohlenstoff", 0.1f, 0.1f, 0.1f),
            E("Mn", "Mangan", 0.7f, 0.45f, 0.65f),
            E("Si", "Silizium", 0.6f, 0.6f, 0.7f),
            E("P", "Phosphor", 0.9f, 0.7f, 0.3f),
            E("S", "Schwefel", 0.9f, 0.9f, 0.2f),
            E("Cu", "Kupfer", 0.8f, 0.45f, 0.25f),
            E("Sn", "Zinn", 0.75f, 0.78f, 0.8f),
            E("Cr", "Chrom", 0.5f, 0.7f, 0.75f),
            E("Ni", "Nickel", 0.6f, 0.75f, 0.6f)
        };
    }

    private static ClassRule R(string id, string name, params ElementRange[] cond)
    {
        return new ClassRule { id = id, displayName = name, conditions = new List<ElementRange>(cond) };
    }

    private static ElementRange Range(string e, float min, float max)
    {
        return new ElementRange { element = e, minPercent = min, maxPercent = max };
    }

    public static List<ClassRule> DefaultRules()
    {
        return new List<ClassRule>
        {
            R("stainless", "Edelstahl", Range("Fe", 50f, 100f), Range("Cr", 10.5f, 100f), Range("C", 0f, 1.2f)),
            R("wrought", "Schmiedeeisen", Range("Fe", 50f, 100f), Range("C", 0f, 0.08f)),
            R("steel", "Stahl", Range("Fe", 50f, 100f), Range("C", 0.08f, 2.1f)),
            R("castiron", "Gusseisen", Range("Fe", 50f, 100f), Range("C", 2.1f, 3.2f)),
            R("pigiron", "Roheisen", Range("Fe", 50f, 100f), Range("C", 3.2f, 100f))
        };
    }

    // Wird von der MetalRegistry beim Start aufgerufen. Leere Listen = Voreinstellung behalten.
    public static void SetAll(IList<ElementDef> defs, IList<ClassRule> classRules)
    {
        if (defs != null && defs.Count > 0)
        {
            elements.Clear();

            foreach (ElementDef d in defs)
            {
                if (d != null && !string.IsNullOrEmpty(d.id) && IndexOf(d.id) < 0)
                    elements.Add(d);
            }
        }

        if (classRules != null && classRules.Count > 0)
        {
            rules.Clear();

            foreach (ClassRule r in classRules)
            {
                if (r != null)
                    rules.Add(r);
            }
        }
    }

    // ---------- Elemente ----------

    public static int Count { get { return elements.Count; } }

    public static int IndexOf(string id)
    {
        if (string.IsNullOrEmpty(id))
            return -1;

        for (int i = 0; i < elements.Count; i++)
        {
            if (elements[i].id == id)
                return i;
        }

        return -1;
    }

    public static string IdAt(int index)
    {
        return index >= 0 && index < elements.Count ? elements[index].id : "";
    }

    public static Color ColorAt(int index)
    {
        return index >= 0 && index < elements.Count ? elements[index].color : Color.gray;
    }

    public static string ElementName(int index)
    {
        if (index < 0 || index >= elements.Count)
            return "-";

        ElementDef d = elements[index];

        if (!string.IsNullOrEmpty(d.nameKey) && Loc.Has(d.nameKey))
            return Loc.T(d.nameKey);

        return string.IsNullOrEmpty(d.displayName) ? d.id : d.displayName;
    }

    // ---------- Rechnen ----------

    public static float[] Empty()
    {
        return new float[Mathf.Max(1, elements.Count)];
    }

    public static float[] Copy(float[] c)
    {
        if (c == null)
            return null;

        float[] r = Empty();

        for (int i = 0; i < r.Length && i < c.Length; i++)
            r[i] = c[i];

        return r;
    }

    public static float Get(float[] c, string element)
    {
        int i = IndexOf(element);
        return (c != null && i >= 0 && i < c.Length) ? c[i] : 0f;
    }

    public static void Set(float[] c, string element, float percent)
    {
        int i = IndexOf(element);

        if (c != null && i >= 0 && i < c.Length)
            c[i] = Mathf.Max(0f, percent);
    }

    // Summe auf 100 bringen.
    public static void Normalize(float[] c)
    {
        if (c == null)
            return;

        float sum = 0f;

        for (int i = 0; i < c.Length; i++)
        {
            c[i] = Mathf.Max(0f, c[i]);
            sum += c[i];
        }

        if (sum <= 0.0001f)
            return;

        float k = 100f / sum;

        for (int i = 0; i < c.Length; i++)
            c[i] *= k;
    }

    // Mischt "add" (addKg) in "target" (targetKg) nach Masse. Ist target leer, wird add uebernommen.
    public static void MixInto(ref float[] target, float targetKg, float[] add, float addKg)
    {
        if (add == null || addKg <= 0f)
            return;

        if (target == null || targetKg <= 0.0001f)
        {
            target = Copy(add);
            return;
        }

        float total = targetKg + addKg;

        for (int i = 0; i < target.Length; i++)
        {
            float a = i < add.Length ? add[i] : 0f;
            target[i] = (target[i] * targetKg + a * addKg) / total;
        }
    }

    // Bewegt den Anteil eines Elements ein Stueck (fraction 0 bis 1) in Richtung targetPercent. Die anderen Elemente
    // werden so angepasst, dass die Summe 100 bleibt (Beispiel: Kohlenstoffaufnahme im Hochofen).
    public static void MoveToward(float[] c, string element, float targetPercent, float fraction)
    {
        int idx = IndexOf(element);

        if (c == null || idx < 0 || idx >= c.Length)
            return;

        float old = c[idx];
        float now = Mathf.Lerp(old, targetPercent, Mathf.Clamp01(fraction));
        now = Mathf.Clamp(now, 0f, 99.9f);

        float restOld = 100f - old;
        float restNew = 100f - now;

        if (restOld > 0.0001f)
        {
            float k = restNew / restOld;

            for (int i = 0; i < c.Length; i++)
            {
                if (i != idx)
                    c[i] *= k;
            }
        }

        c[idx] = now;
    }

    // Entfernt einen Teil (fraction 0 bis 1) eines Elements (z. B. Kohlenstoff verbrennt beim Frischen) und
    // rechnet die Prozente neu. Gibt den Anteil der Gesamtmasse zurueck, der dabei verloren ging (0 bis 1).
    public static float Remove(float[] c, string element, float fraction)
    {
        int idx = IndexOf(element);

        if (c == null || idx < 0 || idx >= c.Length)
            return 0f;

        float removed = c[idx] * Mathf.Clamp01(fraction);
        c[idx] -= removed;

        float remaining = 100f - removed;

        if (remaining > 0.0001f)
        {
            float k = 100f / remaining;

            for (int i = 0; i < c.Length; i++)
                c[i] *= k;
        }

        return removed / 100f;
    }

    // ---------- Text ----------

    public static string Format(float[] c)
    {
        if (c == null)
            return "";

        StringBuilder sb = new StringBuilder();

        for (int i = 0; i < c.Length && i < elements.Count; i++)
        {
            if (c[i] < 0.005f)
                continue;

            if (sb.Length > 0)
                sb.Append(',');

            sb.Append(elements[i].id).Append(':').Append(c[i].ToString("0.##", CultureInfo.InvariantCulture));
        }

        return sb.ToString();
    }

    // Null = leer oder unlesbar.
    public static float[] Parse(string s)
    {
        if (string.IsNullOrEmpty(s))
            return null;

        float[] c = Empty();
        bool any = false;

        foreach (string part in s.Split(','))
        {
            string[] kv = part.Split(':');
            float v;

            if (kv.Length != 2 || !float.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                continue;

            int i = IndexOf(kv[0].Trim());

            if (i >= 0)
            {
                c[i] = Mathf.Max(0f, v);
                any = true;
            }
        }

        if (!any)
            return null;

        Normalize(c);
        return c;
    }

    // "Iron#Fe:94,C:4" -> Metall "Iron" und Zusammensetzung "Fe:94,C:4".
    public static string Pack(string metal, string comp)
    {
        return string.IsNullOrEmpty(comp) ? (metal ?? "") : (metal ?? "") + "#" + comp;
    }

    public static string Pack(string metal, float[] comp)
    {
        return Pack(metal, Format(comp));
    }

    public static string BaseOf(string packed)
    {
        if (string.IsNullOrEmpty(packed))
            return "";

        int i = packed.IndexOf('#');
        return i < 0 ? packed : packed.Substring(0, i);
    }

    public static string CompOf(string packed)
    {
        if (string.IsNullOrEmpty(packed))
            return "";

        int i = packed.IndexOf('#');
        return i < 0 ? "" : packed.Substring(i + 1);
    }

    // Zusammensetzung eines Gegenstands/einer Schmelze: die angegebene, sonst die Standard-Zusammensetzung des Metalls.
    public static float[] OrDefault(string comp, string metal)
    {
        float[] c = Parse(comp);

        if (c != null)
            return c;

        MetalDef def = Metals.Get(string.IsNullOrEmpty(metal) ? "Iron" : metal) ?? Metals.Default;
        c = Parse(def.defaultComposition);

        if (c == null)
        {
            c = Empty();
            c[0] = 100f;
        }

        return c;
    }

    // ---------- Namen und Anzeige ----------

    // Name aus der Zusammensetzung (z. B. "Stahl"). Leer, wenn keine Regel passt.
    public static string ClassName(float[] c)
    {
        if (c == null)
            return "";

        foreach (ClassRule r in rules)
        {
            bool ok = true;

            foreach (ElementRange cond in r.conditions)
            {
                float v = Get(c, cond.element);

                if (v < cond.minPercent || v >= cond.maxPercent + (cond.maxPercent >= 100f ? 0.001f : 0f))
                {
                    ok = false;
                    break;
                }
            }

            if (ok)
            {
                string key = "alloy." + r.id;
                return Loc.Has(key) ? Loc.T(key) : r.displayName;
            }
        }

        return "";
    }

    // Mehrzeilige Anzeige, die groessten Anteile zuerst ("Eisen 94,5 %"). Winzige Anteile (unter 0,01 %) fehlen.
    public static string Describe(float[] c, int maxLines = 6)
    {
        if (c == null)
            return "";

        List<int> order = new List<int>();

        for (int i = 0; i < c.Length && i < elements.Count; i++)
        {
            if (c[i] >= 0.01f)
                order.Add(i);
        }

        order.Sort((a, b) => c[b].CompareTo(c[a]));

        StringBuilder sb = new StringBuilder();

        for (int k = 0; k < order.Count && k < maxLines; k++)
        {
            if (k > 0)
                sb.Append('\n');

            int i = order[k];
            sb.Append(ElementName(i)).Append(' ').Append(c[i].ToString("0.0#", CultureInfo.CurrentCulture)).Append(" %");
        }

        return sb.ToString();
    }

    // Kurzform in einer Zeile: "Fe 94,5 % · C 3,8 % · Mn 1,2 %".
    public static string DescribeShort(float[] c, int maxParts = 4)
    {
        if (c == null)
            return "";

        List<int> order = new List<int>();

        for (int i = 0; i < c.Length && i < elements.Count; i++)
        {
            if (c[i] >= 0.05f)
                order.Add(i);
        }

        order.Sort((a, b) => c[b].CompareTo(c[a]));

        StringBuilder sb = new StringBuilder();

        for (int k = 0; k < order.Count && k < maxParts; k++)
        {
            if (k > 0)
                sb.Append(" · ");

            int i = order[k];
            sb.Append(elements[i].id).Append(' ').Append(c[i].ToString("0.#", CultureInfo.CurrentCulture)).Append(" %");
        }

        return sb.ToString();
    }
}