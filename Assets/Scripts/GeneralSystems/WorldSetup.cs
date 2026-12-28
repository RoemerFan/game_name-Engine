using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// Einstellungen fuer eine neue Welt: Name und Seed. Der Seed bestimmt das Gelaende und wird beim Start der Welt
// gelesen. Soll ein anderer Seed gelten als der der gerade geladenen Welt, wird die Szene neu geladen
// und der Seed dabei uebernommen (MainMenu ruft dazu Apply() auf).
public static class WorldSetup
{
    // Unity startet die automatisch angelegten Hilfsobjekte (Speichern, Netzwerk, Karte F8, Menue-Steuerung ...)
    // nur EINMAL beim Spielstart. Wird die Szene neu geladen (neue Welt mit anderem Seed), waeren sie weg.
    // Darum werden diese Startmethoden nach jedem Szenenladen noch einmal aufgerufen; sie legen ihr Objekt nur an,
    // wenn es noch keines gibt.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void WatchSceneLoads()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static bool firstSceneSeen;

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Beim allerersten Laden hat Unity die Startmethoden selbst aufgerufen.
        if (!firstSceneSeen)
        {
            firstSceneSeen = true;
            return;
        }

        foreach (Type type in typeof(WorldSetup).Assembly.GetTypes())
        {
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                object[] attrs = method.GetCustomAttributes(typeof(RuntimeInitializeOnLoadMethodAttribute), false);

                if (attrs.Length == 0 || method.GetParameters().Length != 0)
                    continue;

                RuntimeInitializeOnLoadMethodAttribute attr = (RuntimeInitializeOnLoadMethodAttribute)attrs[0];

                if (attr.loadType != RuntimeInitializeLoadType.AfterSceneLoad)
                    continue;

                try
                {
                    method.Invoke(null, null);
                }
                catch (Exception e)
                {
                    Debug.LogError("Startmethode " + type.Name + "." + method.Name + " nach Szenenwechsel fehlgeschlagen: " + e.Message);
                }
            }
        }
    }

    const string NameKey = "World.Name";
    const string PendingSeedKey = "World.PendingSeed";
    const string PendingKey = "World.PendingSeedSet";
    const string AutoStartKey = "World.AutoStart";

    // Name der aktuellen Welt (wird im Spielstand mitgespeichert und im Lade-Menue angezeigt).
    public static string Name
    {
        get { return PlayerPrefs.GetString(NameKey, ""); }
        set { PlayerPrefs.SetString(NameKey, value ?? ""); }
    }

    // Wandelt Eingabe in einen Seed um: Zahlen werden direkt benutzt, Text ergibt immer denselben Seed (stabiler Hash).
    public static int ParseSeed(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 12345;

        text = text.Trim();

        int number;

        if (int.TryParse(text, out number))
            return number;

        unchecked
        {
            int hash = 17;

            foreach (char c in text)
                hash = hash * 31 + c;

            return hash & 0x7FFFFFFF;
        }
    }

    // Zufaelliger Seed.
    public static int RandomSeed()
    {
        return UnityEngine.Random.Range(1, 1000000000);
    }

    // Merkt Seed und Name fuer den Neustart der Szene vor.
    public static void Prepare(int seed, string worldName)
    {
        Name = worldName;
        PlayerPrefs.SetInt(PendingSeedKey, seed);
        PlayerPrefs.SetInt(PendingKey, 1);
        PlayerPrefs.SetInt(AutoStartKey, 1);
        PlayerPrefs.Save();
    }

    // Von der VoxelWorld beim Erwachen aufgerufen: gibt es einen vorgemerkten Seed?
    public static bool TryConsumeSeed(out int seed)
    {
        seed = 0;

        if (PlayerPrefs.GetInt(PendingKey, 0) == 0)
            return false;

        seed = PlayerPrefs.GetInt(PendingSeedKey, 0);
        PlayerPrefs.SetInt(PendingKey, 0);
        return true;
    }

    // Vom Hauptmenue beim Erwachen aufgerufen: Nach dem Neuladen direkt ins Spiel, nicht wieder ins Menue.
    public static bool TryConsumeAutoStart()
    {
        if (PlayerPrefs.GetInt(AutoStartKey, 0) == 0)
            return false;

        PlayerPrefs.SetInt(AutoStartKey, 0);
        return true;
    }
}