using System;
using System.IO;
using UnityEngine;

// Schreibt Fehler und Ausnahmen des Spiels zusaetzlich in eine eigene, uebersichtliche Datei
// (Factocreative_errors.log im Datenordner des Spiels, gleicher Ordner wie die Spielstaende).
// Jeder Eintrag enthaelt Zeit, Spielversion und Seed. Testspieler koennen die Datei einfach mitschicken.
// Legt sich beim Spielstart selbst an, es muss nichts in die Szene gezogen werden.
public static class ErrorLogger
{
    const string FileName = "Factocreative_errors.log";

    // Die Datei wird nicht unendlich gross: Ab dieser Groesse (Bytes) wird sie neu begonnen.
    const long MaxBytes = 2 * 1024 * 1024;

    // Gleiche Fehler (z. B. jedes Bild) nicht tausendfach schreiben.
    const int MaxEntriesPerSession = 300;

    static int written;
    static string lastMessage = "";
    static int repeat;
    static bool active;

    public static string FilePath
    {
        get { return Path.Combine(Application.persistentDataPath, FileName); }
    }

    // Ordner mit Log und Spielstaenden.
    public static string Folder
    {
        get { return Application.persistentDataPath; }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        if (active)
            return;

        active = true;
        Application.logMessageReceived += OnLog;
        Write("=== Spielstart, Version " + Application.version + ", " + SystemInfo.operatingSystem + ", "
              + SystemInfo.graphicsDeviceName + " ===");
    }

    static void OnLog(string message, string stackTrace, LogType type)
    {
        if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert)
            return;

        if (message == lastMessage)
        {
            repeat++;
            return;
        }

        if (repeat > 0)
            Write("   (vorige Meldung noch " + repeat + "x wiederholt)");

        repeat = 0;
        lastMessage = message;

        if (written >= MaxEntriesPerSession)
            return;

        written++;

        string seed = VoxelWorld.Instance != null ? VoxelWorld.Instance.seed.ToString() : "-";
        Write("[" + type + "] Seed " + seed + "\n" + message + "\n" + stackTrace);
    }

    static void Write(string text)
    {
        try
        {
            string path = FilePath;

            if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                File.Delete(path);

            File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + "\n");
        }
        catch (Exception)
        {
            // Das Logbuch darf nie selbst zu Fehlern fuehren.
        }
    }

    // Oeffnet den Ordner im Dateimanager des Systems.
    public static void OpenFolder()
    {
        try
        {
            Application.OpenURL("file://" + Folder.Replace('\\', '/'));
        }
        catch (Exception)
        {
        }
    }
}