#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;

// =====================================================================
//  PrefabBackup: Sicherungskopien von Prefabs (fuer den Prefab-Manager).
//
//  Vor jeder Aenderung, die der Manager direkt in die Prefab-Datei schreibt, und beim Oeffnen des Prefab-Modus
//  wird eine Kopie gespeichert: <Projekt>/Library/FactocreativePrefabBackups/<Prefab-GUID>/<Zeitstempel>.prefab
//  Pro Prefab bleiben die letzten 20 Sicherungen. Der Ordner "Library" gehoert nicht zur Versionsverwaltung
//  und kann jederzeit geloescht werden (dann sind nur die Sicherungen weg).
// =====================================================================
public static class PrefabBackup
{
    private const int Keep = 20;

    private static string ProjectRoot { get { return Directory.GetParent(Application.dataPath).FullName; } }
    private static string Root { get { return Path.Combine(ProjectRoot, "Library/FactocreativePrefabBackups"); } }

    private static string DirFor(string assetPath)
    {
        return Path.Combine(Root, AssetDatabase.AssetPathToGUID(assetPath));
    }

    private static string FullPath(string assetPath)
    {
        return Path.Combine(ProjectRoot, assetPath);
    }

    public static void Create(string assetPath)
    {
        try
        {
            string src = FullPath(assetPath);

            if (!File.Exists(src))
                return;

            string dir = DirFor(assetPath);
            Directory.CreateDirectory(dir);
            File.Copy(src, Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".prefab"), true);

            List<string> all = List(assetPath);

            for (int i = Keep; i < all.Count; i++)
                File.Delete(all[i]);
        }
        catch (Exception e)
        {
            Debug.LogWarning("Prefab-Sicherung fehlgeschlagen: " + e.Message);
        }
    }

    // Alle Sicherungen, neueste zuerst (volle Dateipfade).
    public static List<string> List(string assetPath)
    {
        List<string> files = new List<string>();
        string dir = DirFor(assetPath);

        if (Directory.Exists(dir))
            files.AddRange(Directory.GetFiles(dir, "*.prefab"));

        files.Sort((a, b) => string.CompareOrdinal(Path.GetFileName(b), Path.GetFileName(a)));
        return files;
    }

    public static string Label(string file)
    {
        string n = Path.GetFileNameWithoutExtension(file);
        DateTime t;

        if (n.Length >= 15 && DateTime.TryParseExact(n.Substring(0, 15), "yyyyMMdd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t))
            return t.ToString("dd.MM.yyyy  HH:mm:ss");

        return n;
    }

    // Stellt eine Sicherung wieder her (der aktuelle Stand wird vorher selbst gesichert).
    public static void Restore(string assetPath, string backupFile)
    {
        Create(assetPath);
        File.Copy(backupFile, FullPath(assetPath), true);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
    }

    public static void DeleteAll(string assetPath)
    {
        foreach (string f in List(assetPath))
            File.Delete(f);
    }
}
#endif