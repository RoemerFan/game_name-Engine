using System.Collections.Generic;

// Der veraenderliche Zustand eines Dorfes: Lagerbestand und Ansehen beim Spieler.
// (Das Aussehen des Dorfes steht im VillagePlan und entsteht immer neu aus dem Seed.)
public class VillageState
{
    public int id;

    // Ansehen des Spielers in diesem Dorf (steigt durch Lieferungen).
    public float reputation;

    // Lagerbestand pro Ware (nur Waren, die das Dorf herstellt oder braucht).
    public Dictionary<string, float> stock = new Dictionary<string, float>();

    // Wartende Fahrgaeste am Bahnhof (waechst mit der Dorfgroesse; Personenzuege nehmen sie mit). Wird nicht gespeichert.
    public float passengers;

    // Entwicklung des Dorfes (siehe VillageGrowth). level 0 = noch nicht berechnet.
    public int level;
    public float satisfaction = 55f;   // Zufriedenheit 0..100
    public float progress;             // Fortschritt zur naechsten Stufe
    public float decline;              // Abwanderung (bei lang anhaltender Unzufriedenheit)
    public int trend;                  // -1 faellt, 0 stabil, +1 steigt (nur Anzeige, wird nicht gespeichert)
    public VillageEval eval;           // letzte Bewertung (nur Anzeige, wird nicht gespeichert)

    // Wachstum (siehe VillageExpansion): geplante neue/abzureissende Gebaeude und die gespeicherten gewachsenen Teile.
    public int pendingBuilds;
    public int pendingDemolish;
    public int grownCount;
    public string grownData = "";

    // Bis zu diesem Spielzeitpunkt (Sekunden) wurde das Lager nachgerechnet.
    public double lastSim;
}