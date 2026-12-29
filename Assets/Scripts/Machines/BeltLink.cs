using System.Collections.Generic;
using UnityEngine;

// =====================================================================
//  BeltLink: Foerderbaender in einer Reihe VERBINDEN (Einrasten beim Bauen).
//
//  BENUTZEN IM SPIEL:
//   - Ein Foerderband (normal ODER ausfahrbar) im Baumodus auswaehlen und mit dem Fadenkreuz nahe das
//     freie ENDE eines schon stehenden Bandes zielen (bis etwa 2,5 m). Die Vorschau rastet dann
//     Ende an Ende ein: gleiche Richtung, gleiche Hoehe, gleiche Neigung.
//       * Ziel nahe dem VORDEREN Ende des alten Bandes -> das neue Band setzt die Reihe fort.
//       * Ziel nahe dem HINTEREN Ende des alten Bandes -> das neue Band wird davor gesetzt.
//   - So kann man auf ein normales Band direkt ein ausfahrbares setzen (und umgekehrt): Die Bandflaechen
//     schliessen buendig aneinander an.
//   - Linke ALT-Taste gedrueckt halten: nicht einrasten (frei bauen wie bisher).
//   - Schon verbundene Enden werden uebersprungen.
//
//  EINRICHTEN:
//   Nichts noetig: ConveyorBelt ergaenzt dieses Skript selbst. Die Enden werden aus der Bandflaeche
//   (Box Collider) berechnet, auch bei ausgefahrenem / geneigtem Teleskopband.
// =====================================================================
public class BeltLink : MonoBehaviour
{
    [Tooltip("Bis zu dieser Entfernung (Meter) vom Zielpunkt rastet ein Bandende ein.")]
    [Min(0.2f)] public float snapRadius = 2.5f;

    [Tooltip("Ein Ende gilt als belegt, wenn dort schon ein anderes Band beginnt (Toleranz in Metern).")]
    [Min(0.01f)] public float occupiedTolerance = 0.15f;

    private static readonly List<BeltLink> all = new List<BeltLink>();

    private BoxCollider box;

    private void OnEnable()
    {
        if (!all.Contains(this))
            all.Add(this);
    }

    private void OnDisable()
    {
        all.Remove(this);
    }

    // Die Bandflaeche (Teleskopband: dessen Flaeche; sonst der erste feste Box Collider).
    private BoxCollider Surface()
    {
        if (box != null)
            return box;

        TelescopicBelt tele = GetComponent<TelescopicBelt>();

        if (tele != null && tele.surface != null)
            box = tele.surface;

        if (box == null)
        {
            foreach (BoxCollider b in GetComponentsInChildren<BoxCollider>(true))
            {
                if (!b.isTrigger)
                {
                    box = b;
                    break;
                }
            }
        }

        return box;
    }

    // Lage eines Endes: Position in der Mitte der Bandoberflaeche am Ende, Drehung = Laufrichtung.
    // front = true: vorderes Ende (in Laufrichtung), sonst das hintere.
    public bool EndPose(bool front, out Vector3 position, out Quaternion rotation)
    {
        BoxCollider b = Surface();
        position = transform.position;
        rotation = transform.rotation;

        if (b == null)
            return false;

        float sign = front ? 1f : -1f;
        Vector3 local = b.center + new Vector3(0f, b.size.y * 0.5f, b.size.z * 0.5f * sign);
        position = b.transform.TransformPoint(local);
        rotation = b.transform.rotation;
        return true;
    }

    // Sucht fuer dieses Band (die Vorschau) das naechste freie Ende eines anderen Bandes nahe "aim" und
    // liefert die Lage, in der die Vorschau anliegt.
    public bool TrySnap(Vector3 aim, out Vector3 newPosition, out Quaternion newRotation)
    {
        newPosition = transform.position;
        newRotation = transform.rotation;

        if (Surface() == null)
            return false;

        BeltLink bestOther = null;
        bool bestFront = false;
        Vector3 bestPos = Vector3.zero;
        Quaternion bestRot = Quaternion.identity;
        float best = snapRadius;

        for (int i = 0; i < all.Count; i++)
        {
            BeltLink other = all[i];

            if (other == null || other == this || !other.isActiveAndEnabled)
                continue;

            for (int e = 0; e < 2; e++)
            {
                bool front = e == 0;
                Vector3 p;
                Quaternion r;

                if (!other.EndPose(front, out p, out r))
                    continue;

                float d = Vector3.Distance(p, aim);

                if (d >= best || other.IsEndOccupied(front, p, this))
                    continue;

                best = d;
                bestOther = other;
                bestFront = front;
                bestPos = p;
                bestRot = r;
            }
        }

        if (bestOther == null)
            return false;

        // Vorderes Ende des alten Bandes -> unser HINTERES Ende kommt dorthin (Reihe geht weiter).
        // Hinteres Ende des alten Bandes -> unser VORDERES Ende kommt dorthin.
        Vector3 myPos;
        Quaternion myRot;

        if (!EndPose(!bestFront, out myPos, out myRot))
            return false;

        // Lage des Endes im Raum dieses Objekts.
        Quaternion localRot = Quaternion.Inverse(transform.rotation) * myRot;
        Vector3 localPos = Quaternion.Inverse(transform.rotation) * (myPos - transform.position);

        newRotation = bestRot * Quaternion.Inverse(localRot);
        newPosition = bestPos - newRotation * localPos;
        return true;
    }

    // Liegt am Ende "front" (Position p) schon ein anderes Band (ausser "ignore")?
    private bool IsEndOccupied(bool front, Vector3 p, BeltLink ignore)
    {
        for (int i = 0; i < all.Count; i++)
        {
            BeltLink o = all[i];

            if (o == null || o == this || o == ignore || !o.isActiveAndEnabled)
                continue;

            Vector3 q;
            Quaternion r;

            // Ein Anschluss ist belegt, wenn das GEGENUEBERLIEGENDE Ende des anderen Bandes dort liegt.
            if (o.EndPose(!front, out q, out r) && Vector3.Distance(p, q) < occupiedTolerance)
                return true;
        }

        return false;
    }
}