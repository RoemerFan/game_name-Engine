#if UNITY_EDITOR
// Schutz: Liegt diese Datei versehentlich ausserhalb eines Editor-Ordners, wird sie beim Build trotzdem ignoriert.
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// =====================================================================
//  ScriptSorter: Sortiert die Skripte mit einem Klick in Unterordner von Assets/Scripts.
//  Menue: Tools > Factocreative > Skripte sortieren.   (Datei nach Assets/Editor)
//
//  - Es wird mit AssetDatabase.MoveAsset verschoben. Dabei bleiben die .meta-Dateien (GUIDs) erhalten,
//    alle Verweise in Szenen und Prefabs bleiben also erhalten.
//  - Es werden nur Skripte angefasst, die in der Liste unten stehen. Skripte in "Editor"-Ordnern und alles andere bleibt.
//  - Vorher fragt ein Fenster nach, und die Zusammenfassung zeigt, was passiert ist.
//  - Neues Skript? Einfach unten in der Liste eintragen ("Klassenname", "Ordner").
//  - Tipp: Vor dem ersten Mal ein Backup / einen Commit machen.
// =====================================================================
public static class ScriptSorter
{
    private const string Root = "Assets/Scripts";

    private static readonly Dictionary<string, string> Folders = new Dictionary<string, string>
    {
        { "AnchorToMesh", "Building" },
        { "AutoWire", "Power" },
        { "Axe", "Player" },
        { "Battery", "Power" },
        { "BatteryHolder", "Power" },
        { "BatteryHolderHandle", "Power" },
        { "BatteryItem", "Power" },
        { "BlastFurnace", "Machines" },
        { "Boiler", "Machines" },
        { "BoilerDamper", "Machines" },
        { "BoilerVisuals", "Machines" },
        { "BoomLever", "Machines" },
        { "BuildCategory", "Building" },
        { "BuildMenuController", "Building" },
        { "BuildPiece", "Building" },
        { "BuildSurface", "Building" },
        { "BuildingSystem", "Building" },
        { "CabPanelBuilder", "Trains" },
        { "CabPanelPlaceholderCreator", "Trains" },
        { "CarCoupler", "Trains" },
        { "CarHatchLever", "Trains" },
        { "CartPusher", "Machines" },
        { "Charcoal", "Items" },
        { "CharcoalKiln", "Machines" },
        { "CoalInlet", "Machines" },
        { "CoalPickup", "Items" },
        { "CollectibleCoal", "Items" },
        { "Composition", "Items" },
        { "ConveyorBelt", "Machines" },
        { "ConveyorPlaceholderCreator", "Machines" },
        { "CouplingBar", "Trains" },
        { "DecorDoor", "Building" },
        { "DieselEngine", "Machines" },
        { "DieselGenerator", "Machines" },
        { "DigTool", "Player" },
        { "DistanceMeasure", "Player" },
        { "ElectricEngine", "Machines" },
        { "ElectricFx", "Power" },
        { "ElectricPump", "Machines" },
        { "Elevator", "Machines" },
        { "ElevatorButton", "Machines" },
        { "EngineWear", "Machines" },
        { "FarTerrain", "World" },
        { "FellableTree", "World" },
        { "FirstPersonController", "Player" },
        { "Flashlight", "Player" },
        { "Foundry", "Machines" },
        { "FoundryInlet", "Machines" },
        { "FpsCounter", "Core" },
        { "FuelCanister", "Items" },
        { "FuelInlet", "Machines" },
        { "FurnaceInlet", "Machines" },
        { "GameInput", "Core" },
        { "GameSettings", "Core" },
        { "GeneratorControl", "Machines" },
        { "GeneratorWear", "Machines" },
        { "GoodsReceiver", "Items" },
        { "GraphicsSettings", "Core" },
        { "HoseNozzle", "Piping" },
        { "HosePlaceholderCreator", "Piping" },
        { "HoseReel", "Piping" },
        { "HouseBlueprint", "Houses" },
        { "HouseBuilder", "Houses" },
        { "HouseConnection", "Village" },
        { "HouseInstance", "Houses" },
        { "HouseKit", "Houses" },
        { "HouseMaterialSet", "Houses" },
        { "HouseModule", "Houses" },
        { "InlineDevice", "Piping" },
        { "ItemGenerator", "Items" },
        { "ItemStorage", "Items" },
        { "ItemTag", "Items" },
        { "Ladder", "Machines" },
        { "Lamp", "Power" },
        { "LoadingScreen", "Core" },
        { "Loc", "Core" },
        { "LocEditorPanel", "Core" },
        { "LocKeyAttribute", "Core" },
        { "LocalAvatar", "Player" },
        { "LocoShed", "Trains" },
        { "Locomotive", "Trains" },
        { "MachineSwitch", "Machines" },
        { "MainMenu", "Core" },
        { "MenuNav", "Core" },
        { "MetalRegistry", "Items" },
        { "Metals", "Items" },
        { "MineStation", "Village" },
        { "NetCommand", "Network" },
        { "NetConnection", "Network" },
        { "NetItems", "Network" },
        { "NetSync", "Network" },
        { "NpcFigure", "Village" },
        { "NpcLines", "Village" },
        { "NpcTrain", "Village" },
        { "NpcTrainSpawner", "Village" },
        { "OreDeposits", "World" },
        { "ParticleWind", "Core" },
        { "Pipe", "Piping" },
        { "PipeBuilder", "Piping" },
        { "PivotUtil", "Core" },
        { "PlacedMachine", "Building" },
        { "PlacementRules", "Building" },
        { "PlayerInteractor", "Player" },
        { "PlayerWallet", "Player" },
        { "Port", "Piping" },
        { "PowerBoard", "Power" },
        { "PowerFuse", "Power" },
        { "PowerGrid", "Power" },
        { "PowerGridMonitor", "Power" },
        { "PowerJunction", "Power" },
        { "PowerMeter", "Power" },
        { "PowerPlugVisual", "Power" },
        { "PowerPole", "Power" },
        { "PowerTransformer", "Power" },
        { "PrewiredLink", "Power" },
        { "RailNetworkGenerator", "Rail" },
        { "RailSignal", "Rail" },
        { "RemotePlayer", "Network" },
        { "RepairKit", "Player" },
        { "RollingMill", "Machines" },
        { "RotorSpin", "Core" },
        { "RuntimeItems", "Network" },
        { "SaveData", "Network" },
        { "SaveSystem", "Network" },
        { "SavedItem", "Network" },
        { "SettingsMenu", "Core" },
        { "ShaftClutch", "Shaft" },
        { "ShaftDrive", "Shaft" },
        { "ShaftElectricMotor", "Shaft" },
        { "ShaftGearbox", "Shaft" },
        { "ShaftGenerator", "Shaft" },
        { "ShaftGrid", "Shaft" },
        { "ShaftPlaceholderCreator", "Shaft" },
        { "ShaftSteamEngine", "Shaft" },
        { "ShaftWindmill", "Shaft" },
        { "SkyController", "World" },
        { "StationBoard", "Rail" },
        { "SteamEngine", "Machines" },
        { "SteamGenerator", "Machines" },
        { "SwitchLever", "Machines" },
        { "TelescopicBelt", "Machines" },
        { "TenderFuelInlet", "Machines" },
        { "TerrainPreview", "World" },
        { "ToolPlaceholderCreator", "Player" },
        { "TrackBuilder", "Rail" },
        { "TrackManager", "Rail" },
        { "TrackNetwork", "Rail" },
        { "TrainBogie", "Trains" },
        { "TrainCar", "Trains" },
        { "TrainCouplingRod", "Trains" },
        { "TrainCrosshead", "Trains" },
        { "TrainEngine", "Trains" },
        { "TrainGauge", "Trains" },
        { "TrainLever", "Trains" },
        { "TrainNet", "Network" },
        { "TrainPlaceholders", "Trains" },
        { "TrainRiderLock", "Trains" },
        { "TrainRodLink", "Trains" },
        { "TrainRouter", "Rail" },
        { "TrainSmoke", "Trains" },
        { "TrainSwingRod", "Trains" },
        { "TrainTender", "Trains" },
        { "TrainWheels", "Trains" },
        { "Turntable", "Rail" },
        { "UniversalJunction", "Piping" },
        { "VegetationSystem", "World" },
        { "VillageDecor", "Village" },
        { "VillageInfo", "Village" },
        { "VillagePowerSystem", "Village" },
        { "VillageResidents", "Village" },
        { "VillageSign", "Village" },
        { "VillageState", "Village" },
        { "VillageSystem", "Village" },
        { "VoxelBlocks", "World" },
        { "VoxelDigger", "World" },
        { "VoxelWorld", "World" },
        { "Wagon", "Trains" },
        { "WaterSource", "World" },
        { "Wheelbarrow", "Player" },
        { "WindmillWind", "Village" },
        { "WoodLog", "World" }
    };

    [MenuItem("Tools/Factocreative/Skripte sortieren")]
    public static void Sort()
    {
        List<string> moves = new List<string>();
        List<string> targets = new List<string>();

        string[] guids = AssetDatabase.FindAssets("t:MonoScript");

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);

            if (!path.EndsWith(".cs") || path.Contains("/Editor/"))
                continue;

            string name = Path.GetFileNameWithoutExtension(path);
            string folder;

            if (!Folders.TryGetValue(name, out folder))
                continue;

            string target = Root + "/" + folder + "/" + name + ".cs";

            if (path == target)
                continue;

            moves.Add(path);
            targets.Add(target);
        }

        if (moves.Count == 0)
        {
            EditorUtility.DisplayDialog("Skripte sortieren", "Alles liegt schon am richtigen Platz.", "OK");
            return;
        }

        if (!EditorUtility.DisplayDialog("Skripte sortieren",
            moves.Count + " Skripte werden in Unterordner von " + Root + " verschoben.\n(Verweise bleiben erhalten.) Fortfahren?",
            "Ja", "Abbrechen"))
            return;

        int ok = 0;
        List<string> failed = new List<string>();

        AssetDatabase.StartAssetEditing();

        try
        {
            for (int i = 0; i < moves.Count; i++)
            {
                EnsureFolder(Path.GetDirectoryName(targets[i]).Replace('\\', '/'));
                string error = AssetDatabase.MoveAsset(moves[i], targets[i]);

                if (string.IsNullOrEmpty(error))
                    ok++;
                else
                    failed.Add(moves[i] + ": " + error);
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
            AssetDatabase.Refresh();
        }

        string message = ok + " Skripte verschoben.";

        if (failed.Count > 0)
            message += "\n\nNicht verschoben:\n" + string.Join("\n", failed.ToArray());

        EditorUtility.DisplayDialog("Skripte sortieren", message, "OK");
    }

    // Legt einen Ordner samt Eltern an, falls er fehlt.
    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;

        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
#endif