using UnityEngine;

// =====================================================================
//  TrainPlaceholders: einfache Platzhalter-Modelle aus Wuerfeln und Zylindern.
//  Sie werden benutzt, solange im Lok-Typ (TrackManager > Locomotives) kein eigenes
//  Prefab eingetragen ist. Ein Koerper-Platzhalter fuer alle, dazu je ein Platzhalter
//  fuer Antrieb (Dampf / Diesel / Elektro) und Tender (Kohle / Diesel / Batterie).
//
//  Alle Teile haben ihren Ursprung in der Lok-Mitte auf Schienen-Oberkante, vorne = +Z.
//  Plattform: z = -3,4 ... 2, Oberkante y = 0,5.
// =====================================================================
public static class TrainPlaceholders
{
    private static readonly Color green = new Color(0.12f, 0.35f, 0.2f);
    private static readonly Color black = new Color(0.1f, 0.1f, 0.11f);
    private static readonly Color red = new Color(0.55f, 0.12f, 0.1f);
    private static readonly Color brown = new Color(0.35f, 0.22f, 0.13f);
    private static readonly Color orange = new Color(0.85f, 0.5f, 0.1f);
    private static readonly Color blue = new Color(0.15f, 0.3f, 0.6f);
    private static readonly Color grey = new Color(0.3f, 0.3f, 0.33f);
    private static readonly Color steel = new Color(0.62f, 0.64f, 0.68f);

    // ---------- Koerper: Plattform, Fuehrerstand, Raeder ----------

    public static GameObject Body(bool cabControls = false)
    {
        GameObject root = new GameObject("Lokomotive");

        // Plattform: der Collider, auf dem man steht.
        Prim(PrimitiveType.Cube, "Plattform", root.transform,
             new Vector3(0f, 0.4f, -0.7f), Vector3.zero, new Vector3(1.5f, 0.2f, 5.4f), green, true);

        // Fuehrerstand: vier Pfosten und ein Dach (zum Hineinstellen offen).
        Vector3 postScale = new Vector3(0.08f, 1.6f, 0.08f);
        Prim(PrimitiveType.Cube, "Pfosten1", root.transform, new Vector3(-0.7f, 1.3f, -0.55f), Vector3.zero, postScale, brown, false);
        Prim(PrimitiveType.Cube, "Pfosten2", root.transform, new Vector3(0.7f, 1.3f, -0.55f), Vector3.zero, postScale, brown, false);
        Prim(PrimitiveType.Cube, "Pfosten3", root.transform, new Vector3(-0.7f, 1.3f, -1.9f), Vector3.zero, postScale, brown, false);
        Prim(PrimitiveType.Cube, "Pfosten4", root.transform, new Vector3(0.7f, 1.3f, -1.9f), Vector3.zero, postScale, brown, false);
        Prim(PrimitiveType.Cube, "Dach", root.transform,
             new Vector3(0f, 2.15f, -1.2f), Vector3.zero, new Vector3(1.6f, 0.1f, 1.7f), green, false);

        // Raeder (nur Optik): Achsen laufen quer, Radius 0,3. Jedes Rad ist ein Dreh-Objekt "Rad..." mit
        // Scheibe, Speichen und Kurbelzapfen; TrainWheels dreht es, damit man die Drehung sieht.
        float[] wheelZ = { -1.0f, 0f, 1.0f };
        Transform[,] pins = new Transform[2, wheelZ.Length];

        for (int i = 0; i < wheelZ.Length; i++)
        {
            pins[0, i] = SpinWheel("RadL" + i, root.transform, new Vector3(-0.55f, 0.3f, wheelZ[i]), -1f, 0f);
            pins[1, i] = SpinWheel("RadR" + i, root.transform, new Vector3(0.55f, 0.3f, wheelZ[i]), 1f, 90f);   // rechts 90 Grad versetzt
        }

        // Stangen (nur Optik): Kuppelstange ueber alle Raeder, Treibstange vom vordersten Rad zum Kreuzkopf.
        int last = wheelZ.Length - 1;

        for (int side = 0; side < 2; side++)
        {
            float sign = side == 0 ? -1f : 1f;
            string n = side == 0 ? "L" : "R";

            Transform pinFirst = pins[side, 0];
            Transform pinLast = pins[side, last];

            // Kuppelstange
            GameObject coupling = Prim(PrimitiveType.Cube, "Kuppelstange" + n, root.transform, Vector3.zero, Vector3.zero,
                                       new Vector3(0.03f, 0.05f, 1f), grey, false);
            TrainRodLink cl = coupling.AddComponent<TrainRodLink>();
            cl.pointA = pinFirst;
            cl.pointB = pinLast;
            cl.localOffset = new Vector3(sign * 0.06f, 0f, 0f);
            cl.stretch = true;

            // Zylinder (fest) vor dem vordersten Rad
            Prim(PrimitiveType.Cube, "Zylinder" + n, root.transform, new Vector3(sign * 0.82f, 0.3f, 2.15f), Vector3.zero,
                 new Vector3(0.2f, 0.2f, 0.5f), black, false);

            GameObject cylAnchor = new GameObject("ZylinderAnker" + n);
            cylAnchor.transform.SetParent(root.transform, false);
            cylAnchor.transform.localPosition = new Vector3(sign * 0.82f, 0.3f, 1.95f);

            // Gleitbahn: zwei duenne Schienen ober- und unterhalb des Kreuzkopfs, er faehrt dazwischen.
            Prim(PrimitiveType.Cube, "GleitbahnOben" + n, root.transform, new Vector3(sign * 0.82f, 0.37f, 1.72f), Vector3.zero,
                 new Vector3(0.05f, 0.02f, 0.4f), grey, false);
            Prim(PrimitiveType.Cube, "GleitbahnUnten" + n, root.transform, new Vector3(sign * 0.82f, 0.23f, 1.72f), Vector3.zero,
                 new Vector3(0.05f, 0.02f, 0.4f), grey, false);

            // Kreuzkopf: faehrt auf der Gleitbahn vor und zurueck
            GameObject head = Prim(PrimitiveType.Cube, "Kreuzkopf" + n, root.transform, Vector3.zero, Vector3.zero,
                                   new Vector3(0.12f, 0.1f, 0.1f), steel, false);
            TrainCrosshead ch = head.AddComponent<TrainCrosshead>();
            ch.crankPin = pinLast;
            ch.rodLength = 0.7f;
            ch.lineHeight = 0.3f;

            // Treibstange (Kreuzkopf -> Zapfen) und Kolbenstange (Zylinder -> Kreuzkopf)
            GameObject drive = Prim(PrimitiveType.Cube, "Treibstange" + n, root.transform, Vector3.zero, Vector3.zero,
                                    new Vector3(0.03f, 0.06f, 1f), steel, false);
            TrainRodLink dl = drive.AddComponent<TrainRodLink>();
            dl.pointA = head.transform;
            dl.pointB = pinLast;
            dl.stretch = true;

            GameObject piston = Prim(PrimitiveType.Cube, "Kolbenstange" + n, root.transform, Vector3.zero, Vector3.zero,
                                     new Vector3(0.04f, 0.04f, 1f), steel, false);
            TrainRodLink pl = piston.AddComponent<TrainRodLink>();
            pl.pointA = cylAnchor.transform;
            pl.pointB = head.transform;
            pl.stretch = true;
            pl.stretchPadding = 0f;
        }

        // Raeder drehen sich passend zur Geschwindigkeit.
        root.AddComponent<TrainWheels>();

        // Optional: Instrumentenbrett und Hebel im Fuehrerstand (siehe CabPanelBuilder).
        if (cabControls)
            CabPanelBuilder.Build(root.transform, c => TrackManager.MakeMaterial(c, 0.2f));

        return root;
    }

    // ---------- Antriebe ----------

    public static GameObject Engine(FuelType type, Transform parent)
    {
        GameObject engine = new GameObject("Antrieb");
        engine.transform.SetParent(parent, false);

        switch (type)
        {
            case FuelType.Diesel:
                BuildDiesel(engine);
                break;

            case FuelType.Electric:
                BuildElectric(engine);
                break;

            default:
                BuildSteam(engine);
                break;
        }

        return engine;
    }

    private static void BuildSteam(GameObject engine)
    {
        Transform t = engine.transform;

        // Kessel (liegender Zylinder) und Schornstein.
        Prim(PrimitiveType.Cylinder, "Kessel", t,
             new Vector3(0f, 0.95f, 0.8f), new Vector3(90f, 0f, 0f), new Vector3(0.9f, 1.1f, 0.9f), black, false);
        Prim(PrimitiveType.Cylinder, "Schornstein", t,
             new Vector3(0f, 1.65f, 1.55f), Vector3.zero, new Vector3(0.22f, 0.35f, 0.22f), black, false);

        // Austrittspunkt fuer den Rauch (TrainSmoke findet ihn am Namen "Rauchpunkt").
        GameObject smokePoint = new GameObject("Rauchpunkt");
        smokePoint.transform.SetParent(t, false);
        smokePoint.transform.localPosition = new Vector3(0f, 2.02f, 1.55f);

        // Feuerbuechse zwischen Kessel und Fuehrerstand (fest, damit man sie anvisieren kann).
        Prim(PrimitiveType.Cube, "Feuerbuechse", t,
             new Vector3(0f, 1.0f, -0.35f), Vector3.zero, new Vector3(1.0f, 1.0f, 0.3f), red, true);

        // Der Kessel selbst: Kohle, Feuer, Wasser, Dampf. Startet mit Wasser, damit man gleich testen kann.
        Boiler boiler = engine.AddComponent<Boiler>();
        boiler.AddWater(100f);

        engine.AddComponent<SteamEngine>();

        // Optionaler Rauch (Haken "Smoke Enabled" am TrainSmoke zum Abschalten).
        engine.AddComponent<TrainSmoke>();

        // Wasser-Eingang des Kessels (Port, Wasser, Eingang): Hier steckst du den Schlauch ein bzw. fuehrst eine
        // Leitung vom Wassertank hin. Eigene Modelle setzen ihren eigenen Port an den Kessel.
        Prim(PrimitiveType.Cylinder, "WasserStutzen", t,
             new Vector3(0.5f, 1.0f, 0.4f), new Vector3(0f, 0f, 90f), new Vector3(0.14f, 0.08f, 0.14f), orange, false);

        GameObject waterIn = new GameObject("KesselWasserPort");
        waterIn.transform.SetParent(t, false);
        waterIn.transform.localPosition = new Vector3(0.58f, 1.0f, 0.4f);
        waterIn.transform.localRotation = Quaternion.LookRotation(Vector3.right);

        SphereCollider waterCol = waterIn.AddComponent<SphereCollider>();
        waterCol.isTrigger = true;
        waterCol.radius = 0.22f;

        Port waterPort = waterIn.AddComponent<Port>();
        waterPort.Configure(PortMedium.Water, PortDirection.Input, 5f);

        // Dampf-Ausgang des Kessels (Port, Dampf, Ausgang): Hier geht eine Leitung zu anderen Geraeten, die mit Dampf
        // laufen (Pfeife, Pumpe, Generator ...). Der Kessel gibt Dampf ab, solange Druck da ist. Eigene Modelle
        // setzen einen Port (Stoff Steam, Richtung Output) irgendwo unter den Kessel.
        Prim(PrimitiveType.Cylinder, "DampfStutzen", t,
             new Vector3(-0.5f, 1.0f, 0.4f), new Vector3(0f, 0f, 90f), new Vector3(0.14f, 0.08f, 0.14f), grey, false);

        GameObject steamOut = new GameObject("KesselDampfPort");
        steamOut.transform.SetParent(t, false);
        steamOut.transform.localPosition = new Vector3(-0.58f, 1.0f, 0.4f);
        steamOut.transform.localRotation = Quaternion.LookRotation(Vector3.left);

        SphereCollider steamCol = steamOut.AddComponent<SphereCollider>();
        steamCol.isTrigger = true;
        steamCol.radius = 0.22f;

        Port steamPort = steamOut.AddComponent<Port>();
        steamPort.Configure(PortMedium.Steam, PortDirection.Output, 5f);

        BuildFirebox(engine, boiler);

        // Feuerklappe: Kohle, die man hier hineinwirft oder davor ablegt, kommt ins Feuer.
        GameObject inlet = new GameObject("Feuerklappe");
        inlet.transform.SetParent(t, false);
        inlet.transform.localPosition = new Vector3(0f, 0.85f, -0.65f);

        BoxCollider box = inlet.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(0.7f, 0.7f, 0.35f);

        inlet.AddComponent<CoalInlet>();
    }

    // Feuerstelle an der Fuehrerstand-Seite der Feuerbuechse (nur Platzhalter): Rost mit Kohle, Flammen und Licht
    // (BoilerVisuals im Fallback-Modus) und eine Feuertuer, die der Regler (BoilerDamper) oeffnet und schliesst.
    // Alles ist ein Fallback: Eigene Modelle setzen ihre Teile direkt in BoilerVisuals / BoilerDamper ein.
    private static void BuildFirebox(GameObject engine, Boiler boiler)
    {
        Transform t = engine.transform;

        // Rost, zwei Wangen und Haube: ein kleiner offener Kasten, in dem Kohle und Feuer liegen.
        Prim(PrimitiveType.Cube, "Rost", t, new Vector3(0f, 0.68f, -0.6f), Vector3.zero, new Vector3(0.56f, 0.04f, 0.22f), grey, false);
        Prim(PrimitiveType.Cube, "FeuerWangeL", t, new Vector3(-0.29f, 0.9f, -0.6f), Vector3.zero, new Vector3(0.03f, 0.46f, 0.24f), black, false);
        Prim(PrimitiveType.Cube, "FeuerWangeR", t, new Vector3(0.29f, 0.9f, -0.6f), Vector3.zero, new Vector3(0.03f, 0.46f, 0.24f), black, false);
        Prim(PrimitiveType.Cube, "FeuerHaube", t, new Vector3(0f, 1.13f, -0.6f), Vector3.zero, new Vector3(0.62f, 0.03f, 0.26f), black, false);

        // Stelle, an der Kohle liegt und die Flammen aufsteigen.
        GameObject fire = new GameObject("Feuerstelle");
        fire.transform.SetParent(t, false);
        fire.transform.localPosition = new Vector3(0f, 0.72f, -0.6f);

        // Glut, Flammen, Licht und Kohlehaufen (alles Fallback in BoilerVisuals).
        BoilerVisuals vis = engine.AddComponent<BoilerVisuals>();
        vis.UseFallback(fire.transform, new Vector3(0.44f, 0.1f, 0.16f));

        // Feuertuer: Gelenk links, Platte mit Collider. Der Regler dreht das Gelenk:
        // 0 % = zu, 100 % = ganz offen (schwenkt nach hinten in den Fuehrerstand), Automatik = halb offen.
        GameObject hinge = new GameObject("FeuertuerGelenk");
        hinge.transform.SetParent(t, false);
        hinge.transform.localPosition = new Vector3(-0.3f, 0.9f, -0.73f);

        GameObject door = Prim(PrimitiveType.Cube, "Feuertuer", hinge.transform,
                               new Vector3(0.3f, 0f, 0f), Vector3.zero, new Vector3(0.6f, 0.46f, 0.03f), orange, true);

        BoilerDamper damper = door.AddComponent<BoilerDamper>();
        damper.Configure(hinge.transform, new Vector3(0f, 35f, 0f), Vector3.zero, new Vector3(0f, 80f, 0f));
    }

    private static void BuildDiesel(GameObject engine)
    {
        Transform t = engine.transform;

        Prim(PrimitiveType.Cube, "Motorhaube", t,
             new Vector3(0f, 0.95f, 0.8f), Vector3.zero, new Vector3(1.1f, 0.9f, 2.2f), orange, true);
        Prim(PrimitiveType.Cylinder, "Auspuff", t,
             new Vector3(0.3f, 1.6f, 1.4f), Vector3.zero, new Vector3(0.12f, 0.25f, 0.12f), black, false);

        engine.AddComponent<DieselEngine>();
    }

    private static void BuildElectric(GameObject engine)
    {
        Transform t = engine.transform;

        Prim(PrimitiveType.Cube, "Motorkasten", t,
             new Vector3(0f, 0.95f, 0.8f), Vector3.zero, new Vector3(1.1f, 0.9f, 2.2f), blue, true);
        Prim(PrimitiveType.Cube, "Stromabnehmer", t,
             new Vector3(0f, 1.5f, 0.8f), Vector3.zero, new Vector3(0.9f, 0.05f, 0.1f), grey, false);

        engine.AddComponent<ElectricEngine>();
    }

    // ---------- Tender ----------

    public static GameObject Tender(FuelType type, Transform parent)
    {
        GameObject tender = new GameObject("Tender");
        tender.transform.SetParent(parent, false);

        switch (type)
        {
            case FuelType.Diesel:
                BuildDieselTender(tender);
                break;

            case FuelType.Electric:
                BuildBatteryTender(tender);
                break;

            default:
                BuildCoalTender(tender);
                break;
        }

        return tender;
    }

    private static void BuildCoalTender(GameObject tender)
    {
        Transform t = tender.transform;

        // Kohlekasten: Boden-Collider zum Anvisieren, Waende ebenfalls fest.
        Prim(PrimitiveType.Cube, "KohleBoden", t,
             new Vector3(0f, 0.55f, -2.7f), Vector3.zero, new Vector3(1.3f, 0.1f, 1.3f), black, true);
        Prim(PrimitiveType.Cube, "KastenL", t,
             new Vector3(-0.65f, 0.85f, -2.7f), Vector3.zero, new Vector3(0.08f, 0.5f, 1.3f), brown, true);
        Prim(PrimitiveType.Cube, "KastenR", t,
             new Vector3(0.65f, 0.85f, -2.7f), Vector3.zero, new Vector3(0.08f, 0.5f, 1.3f), brown, true);
        Prim(PrimitiveType.Cube, "KastenHinten", t,
             new Vector3(0f, 0.85f, -3.35f), Vector3.zero, new Vector3(1.3f, 0.5f, 0.08f), brown, true);
        Prim(PrimitiveType.Cube, "KastenVorne", t,
             new Vector3(0f, 0.85f, -2.05f), Vector3.zero, new Vector3(1.3f, 0.5f, 0.08f), brown, true);

        // Aufnahme-Zone ueber dem Kasten, Haufen auf dem Boden.
        GameObject zoneObject = new GameObject("KohleZone");
        zoneObject.transform.SetParent(t, false);
        zoneObject.transform.localPosition = new Vector3(0f, 0.95f, -2.7f);

        BoxCollider zoneBox = zoneObject.AddComponent<BoxCollider>();
        zoneBox.isTrigger = true;
        zoneBox.size = new Vector3(1.1f, 0.7f, 1.1f);

        GameObject pile = new GameObject("KohleHaufen");
        pile.transform.SetParent(t, false);
        pile.transform.localPosition = new Vector3(0f, 0.6f, -2.7f);

        ItemStorage storage = tender.AddComponent<ItemStorage>();
        storage.zone = zoneBox;
        storage.pileCenter = pile.transform;
        storage.pileSize = new Vector3(1.0f, 0.3f, 1.0f);
        storage.maxItems = 40;
        storage.piecesPerLayer = 10;
        storage.layerHeight = 0.1f;
        storage.takeFrom = t.Find("KohleBoden").GetComponents<Collider>();

        TrainTender trainTender = tender.AddComponent<TrainTender>();
        trainTender.fuelType = FuelType.Coal;
        trainTender.coalStorage = storage;

        // Wassertank (Platzhalter wird beim Start angelegt, siehe TrainTender.EnsureWaterTank).
        trainTender.waterCapacity = 300f;
        trainTender.waterStart = 200f;
    }

    private static void BuildDieselTender(GameObject tender)
    {
        Transform t = tender.transform;

        // Liegender Tank mit Einfuellstutzen.
        Prim(PrimitiveType.Cylinder, "Tank", t,
             new Vector3(0f, 1.0f, -2.5f), new Vector3(90f, 0f, 0f), new Vector3(0.95f, 0.8f, 0.95f), red, true);
        Prim(PrimitiveType.Cylinder, "Stutzen", t,
             new Vector3(0f, 1.52f, -2.5f), Vector3.zero, new Vector3(0.2f, 0.05f, 0.2f), black, false);

        GameObject inlet = new GameObject("Einfuellstutzen");
        inlet.transform.SetParent(t, false);
        inlet.transform.localPosition = new Vector3(0f, 1.7f, -2.5f);

        BoxCollider box = inlet.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(0.6f, 0.5f, 0.6f);
        inlet.AddComponent<TenderFuelInlet>();

        TrainTender trainTender = tender.AddComponent<TrainTender>();
        trainTender.fuelType = FuelType.Diesel;
        trainTender.capacity = 200f;
        trainTender.startAmount = 100f;
    }

    private static void BuildBatteryTender(GameObject tender)
    {
        Transform t = tender.transform;

        Prim(PrimitiveType.Cube, "Batterie", t,
             new Vector3(0f, 0.9f, -2.7f), Vector3.zero, new Vector3(1.2f, 0.8f, 1.3f), grey, true);
        Prim(PrimitiveType.Cube, "Streifen", t,
             new Vector3(0f, 1.0f, -2.7f), Vector3.zero, new Vector3(1.22f, 0.12f, 1.32f), orange, false);

        TrainTender trainTender = tender.AddComponent<TrainTender>();
        trainTender.fuelType = FuelType.Electric;
        trainTender.capacity = 40f;
        trainTender.startAmount = 40f;
    }

    // ---------- Wagen ----------

    // Tender-Wagen (Platzhalter): Fahrwerk und Boden wie beim Gueterwagen, darauf der gleiche Platzhalter-Tender wie
    // bei der Lok (Kohlekasten + Wassertank, Dieseltank oder Batterie). Eine angekuppelte Lok findet den TrainTender
    // von selbst (siehe Locomotive.ActiveTender). Eigene Modelle: Prefab mit Wagon + TrainTender am Wagen.
    private static GameObject BuildTenderWagon(GameObject root, Wagon wagon, WagonKind kind)
    {
        Transform t = root.transform;

        wagon.wheelBase = 4f;
        wagon.frontClearance = 1.2f;
        wagon.rearClearance = 1.2f;
        wagon.riderOffset = new Vector3(0f, 1.2f, 0f);
        wagon.riderHalfExtents = new Vector3(0.9f, 1.2f, 3.0f);
        wagon.emptyMassTons = 8f;

        // Durchgehender Boden.
        Prim(PrimitiveType.Cube, "Boden", t, new Vector3(0f, 0.45f, 0f), Vector3.zero, new Vector3(1.5f, 0.1f, 6.4f), grey, true);

        // Raeder (nur Optik), drehen sich mit (TrainWheels).
        float[] wheelZ = { -2f, -1.4f, 1.4f, 2f };

        for (int i = 0; i < wheelZ.Length; i++)
        {
            SpinWheel("RadL" + i, t, new Vector3(-0.55f, 0.3f, wheelZ[i]), -1f, 0f);
            SpinWheel("RadR" + i, t, new Vector3(0.55f, 0.3f, wheelZ[i]), 1f, 0f);
        }

        root.AddComponent<TrainWheels>();

        // Der Tender-Aufbau liegt beim Lok-Tender bei z = -2,7; hier wird er in die Wagenmitte geschoben.
        GameObject holder = new GameObject("Tender");
        holder.transform.SetParent(t, false);
        holder.transform.localPosition = new Vector3(0f, 0f, 2.7f);

        switch (kind)
        {
            case WagonKind.TenderDiesel:
                BuildDieselTender(holder);
                break;

            case WagonKind.TenderElectric:
                BuildBatteryTender(holder);
                break;

            default:
                BuildCoalTender(holder);
                break;
        }

        wagon.RefreshParts();
        return root;
    }

    // Personenwagen (Platzhalter): 2,2 m breit, 6,4 m lang. Je Seite eine Tuer in der Mitte (aufschwingend nach aussen),
    // davor eine kleine Treppe, an den Waenden je 6 Sitzplaetze (Baenke, Blick zum Gang), Dach und Stirnwaende.
    // Boden-Oberkante y = 0,5 (wie beim Gueterwagen). Eigene Modelle: Prefab mit Wagon + PassengerCoach, CoachSeat, CoachDoor.
    private static GameObject BuildPassengerWagon(GameObject root, Wagon wagon)
    {
        Transform t = root.transform;

        wagon.wheelBase = 4f;
        wagon.frontClearance = 1.2f;
        wagon.rearClearance = 1.2f;
        wagon.riderOffset = new Vector3(0f, 1.4f, 0f);
        wagon.riderHalfExtents = new Vector3(1.1f, 1.4f, 3.0f);
        wagon.emptyMassTons = 10f;

        // Boden, Waende (mit Tuerluecke in der Mitte), Stirnwaende, Dach.
        Prim(PrimitiveType.Cube, "Boden", t, new Vector3(0f, 0.45f, 0f), Vector3.zero, new Vector3(2.2f, 0.1f, 6.4f), grey, true);

        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * 1.05f;
            string n = side < 0 ? "L" : "R";

            Prim(PrimitiveType.Cube, "WandHinten" + n, t, new Vector3(x, 1.45f, -1.85f), Vector3.zero, new Vector3(0.08f, 1.9f, 2.7f), blue, true);
            Prim(PrimitiveType.Cube, "WandVorne" + n, t, new Vector3(x, 1.45f, 1.85f), Vector3.zero, new Vector3(0.08f, 1.9f, 2.7f), blue, true);
            Prim(PrimitiveType.Cube, "Sturz" + n, t, new Vector3(x, 2.2f, 0f), Vector3.zero, new Vector3(0.08f, 0.4f, 1f), blue, true);
        }

        Prim(PrimitiveType.Cube, "StirnHinten", t, new Vector3(0f, 1.45f, -3.16f), Vector3.zero, new Vector3(2.2f, 1.9f, 0.08f), blue, true);
        Prim(PrimitiveType.Cube, "StirnVorne", t, new Vector3(0f, 1.45f, 3.16f), Vector3.zero, new Vector3(2.2f, 1.9f, 0.08f), blue, true);
        Prim(PrimitiveType.Cube, "Dach", t, new Vector3(0f, 2.45f, 0f), Vector3.zero, new Vector3(2.3f, 0.1f, 6.5f), grey, true);

        // Raeder (nur Optik), drehen sich mit.
        float[] wheelZ = { -2f, -1.4f, 1.4f, 2f };

        for (int i = 0; i < wheelZ.Length; i++)
        {
            SpinWheel("RadL" + i, t, new Vector3(-0.55f, 0.3f, wheelZ[i]), -1f, 0f);
            SpinWheel("RadR" + i, t, new Vector3(0.55f, 0.3f, wheelZ[i]), 1f, 0f);
        }

        root.AddComponent<TrainWheels>();

        // Sitze: je Seite 6 (z = +-1,0 / 1,7 / 2,4). Sitzflaeche 0,9 m ueber der Schiene, Becken-Punkt 0,1 m darueber.
        float[] seatZ = { -2.4f, -1.7f, -1.0f, 1.0f, 1.7f, 2.4f };

        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < seatZ.Length; i++)
            {
                float x = side * 0.72f;
                GameObject bench = Prim(PrimitiveType.Cube, "Sitz" + (side < 0 ? "L" : "R") + i, t,
                                        new Vector3(x, 0.7f, seatZ[i]), Vector3.zero, new Vector3(0.45f, 0.4f, 0.6f), brown, true);

                GameObject sit = new GameObject("SitzPunkt");
                sit.transform.SetParent(bench.transform, false);
                sit.transform.position = t.TransformPoint(new Vector3(x, 1.0f, seatZ[i]));

                // Blick zum Gang: linke Seite nach +X, rechte nach -X.
                sit.transform.rotation = t.rotation * Quaternion.Euler(0f, side < 0 ? 90f : -90f, 0f);

                CoachSeat seat = bench.AddComponent<CoachSeat>();
                seat.sitPoint = sit.transform;
            }
        }

        // Tueren und Treppen (jeweils auf einem zunaechst inaktiven Objekt aufgebaut, damit die Felder vor Awake gesetzt sind).
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * 1.05f;
            string n = side < 0 ? "L" : "R";

            GameObject hinge = new GameObject("TuerGelenk" + n);
            hinge.transform.SetParent(t, false);
            hinge.transform.localPosition = new Vector3(x, 1.25f, 0.5f);

            GameObject leaf = Prim(PrimitiveType.Cube, "Tuer" + n, t, new Vector3(x, 1.25f, 0f), Vector3.zero, new Vector3(0.06f, 1.5f, 1f), orange, true);
            leaf.SetActive(false);

            CoachDoor door = leaf.AddComponent<CoachDoor>();
            door.leaf = leaf.transform;
            door.style = CoachDoor.DoorStyle.Hinged;
            door.hingePoint = hinge.transform;
            door.hingeAxis = Vector3.up;
            door.openAngle = side < 0 ? 95f : -95f;   // nach aussen aufschwingen
            leaf.SetActive(true);

            GameObject stairs = new GameObject("Treppe" + n);
            stairs.SetActive(false);
            stairs.transform.SetParent(t, false);
            stairs.transform.localPosition = new Vector3(side * 1.65f, 0f, -0.05f);
            stairs.transform.localRotation = Quaternion.Euler(0f, side < 0 ? 90f : -90f, 0f);

            CoachStairs cs = stairs.AddComponent<CoachStairs>();
            cs.steps = 2;
            cs.totalHeight = 0.5f;
            cs.stepDepth = 0.3f;
            cs.width = 0.9f;
            stairs.SetActive(true);
        }

        // Zuletzt: findet Sitze und Tueren in den Kindern.
        root.AddComponent<PassengerCoach>();

        wagon.RefreshParts();
        return root;
    }

    // Offener Gueterwagen mit Bodenklappe (Platzhalter).
    // Maasse: Laenge 6,4 m (z = -3,2 ... 3,2), Boden-Oberkante y = 0,5, Waende bis y = 1,3.
    // In der Mitte liegt die Bodenklappe (1 x 1 m): Die Platte hat ihr Gelenk bei z = -0,5 und kippt
    // beim Oeffnen mit der +Z-Seite nach unten. Der Hebel sitzt aussen an der rechten Wand (x = +0,95).
    public static GameObject WagonBody(WagonKind kind)
    {
        GameObject root = new GameObject("Wagen");
        Transform t = root.transform;

        Wagon wagon = root.AddComponent<Wagon>();

        if (kind == WagonKind.Passenger)
            return BuildPassengerWagon(root, wagon);

        if (kind == WagonKind.TenderCoal || kind == WagonKind.TenderDiesel || kind == WagonKind.TenderElectric)
            return BuildTenderWagon(root, wagon, kind);

        // Fahrwerk: Achsen bei +-2 m, Enden bei +-3,2 m.
        wagon.wheelBase = 4f;
        wagon.frontClearance = 1.2f;
        wagon.rearClearance = 1.2f;
        wagon.riderOffset = new Vector3(0f, 1.2f, 0f);
        wagon.riderHalfExtents = new Vector3(0.9f, 1.2f, 3.0f);

        // Boden: zwei feste Haelften und zwei Seitenstreifen, dazwischen die Oeffnung der Klappe.
        Prim(PrimitiveType.Cube, "BodenHinten", t, new Vector3(0f, 0.45f, -1.85f), Vector3.zero, new Vector3(1.5f, 0.1f, 2.7f), grey, true);
        Prim(PrimitiveType.Cube, "BodenVorne", t, new Vector3(0f, 0.45f, 1.85f), Vector3.zero, new Vector3(1.5f, 0.1f, 2.7f), grey, true);
        Prim(PrimitiveType.Cube, "BodenLinks", t, new Vector3(-0.625f, 0.45f, 0f), Vector3.zero, new Vector3(0.25f, 0.1f, 1f), grey, true);
        Prim(PrimitiveType.Cube, "BodenRechts", t, new Vector3(0.625f, 0.45f, 0f), Vector3.zero, new Vector3(0.25f, 0.1f, 1f), grey, true);

        // Waende (fest, damit man den Haufen anvisieren kann).
        Prim(PrimitiveType.Cube, "WandL", t, new Vector3(-0.75f, 0.9f, 0f), Vector3.zero, new Vector3(0.08f, 0.8f, 6.4f), brown, true);
        Prim(PrimitiveType.Cube, "WandR", t, new Vector3(0.75f, 0.9f, 0f), Vector3.zero, new Vector3(0.08f, 0.8f, 6.4f), brown, true);
        Prim(PrimitiveType.Cube, "WandVorne", t, new Vector3(0f, 0.9f, 3.16f), Vector3.zero, new Vector3(1.5f, 0.8f, 0.08f), brown, true);
        Prim(PrimitiveType.Cube, "WandHinten", t, new Vector3(0f, 0.9f, -3.16f), Vector3.zero, new Vector3(1.5f, 0.8f, 0.08f), brown, true);

        // Raeder (nur Optik), drehen sich mit (TrainWheels).
        float[] wheelZ = { -2f, -1.4f, 1.4f, 2f };

        for (int i = 0; i < wheelZ.Length; i++)
        {
            SpinWheel("RadL" + i, t, new Vector3(-0.55f, 0.3f, wheelZ[i]), -1f, 0f);
            SpinWheel("RadR" + i, t, new Vector3(0.55f, 0.3f, wheelZ[i]), 1f, 0f);
        }

        root.AddComponent<TrainWheels>();

        // Bodenklappe: ein Gelenk-Objekt, daran die Platte (Collider bleibt, wird beim Oeffnen abgeschaltet).
        GameObject hinge = new GameObject("KlappeGelenk");
        hinge.transform.SetParent(t, false);
        hinge.transform.localPosition = new Vector3(0f, 0.45f, -0.5f);

        Prim(PrimitiveType.Cube, "Klappe", hinge.transform, new Vector3(0f, 0f, 0.5f), Vector3.zero, new Vector3(1f, 0.08f, 1f), red, true);
        Collider plateCollider = hinge.transform.Find("Klappe").GetComponent<Collider>();

        // Punkt unter der Klappe, an dem die Stuecke herausfallen.
        GameObject drop = new GameObject("KlappeAuswurf");
        drop.transform.SetParent(t, false);
        drop.transform.localPosition = new Vector3(0f, 0.2f, 0f);

        wagon.hatchPlate = hinge.transform;
        wagon.hatchCollider = plateCollider;
        wagon.hatchDrop = drop.transform;

        // Hebel aussen an der rechten Wand.
        GameObject lever = new GameObject("KlappenHebel");
        lever.transform.SetParent(t, false);
        lever.transform.localPosition = new Vector3(0.95f, 0.85f, 0f);

        BoxCollider leverBox = lever.AddComponent<BoxCollider>();
        leverBox.isTrigger = true;
        leverBox.size = new Vector3(0.4f, 0.7f, 0.4f);

        Prim(PrimitiveType.Cube, "HebelStange", lever.transform, new Vector3(0f, 0.2f, 0f), Vector3.zero, new Vector3(0.06f, 0.5f, 0.06f), orange, false);

        CarHatchLever hatchLever = lever.AddComponent<CarHatchLever>();
        hatchLever.wagon = wagon;
        hatchLever.handle = lever.transform.Find("HebelStange");

        // Ladezone: Trigger-Box ueber dem Boden, Haufen auf dem Boden. Nimmt alle Arten Gegenstaende an.
        GameObject zoneObject = new GameObject("LadeZone");
        zoneObject.transform.SetParent(t, false);
        zoneObject.transform.localPosition = new Vector3(0f, 1.0f, 0f);

        BoxCollider zoneBox = zoneObject.AddComponent<BoxCollider>();
        zoneBox.isTrigger = true;
        zoneBox.size = new Vector3(1.3f, 1.0f, 5.8f);

        GameObject pile = new GameObject("LadungHaufen");
        pile.transform.SetParent(t, false);
        pile.transform.localPosition = new Vector3(0f, 0.52f, 0f);

        ItemStorage storage = root.AddComponent<ItemStorage>();
        storage.zone = zoneBox;
        storage.pileCenter = pile.transform;
        storage.pileSize = new Vector3(1.3f, 0.6f, 5.6f);
        storage.accepts = new ItemKind[] { ItemKind.Coal, ItemKind.Ore, ItemKind.Ingot, ItemKind.Slag };
        storage.maxItems = 120;
        storage.piecesPerLayer = 30;
        storage.layerHeight = 0.12f;

        wagon.storage = storage;
        wagon.RefreshParts();

        return root;
    }

    // ---------- Hilfe ----------

    // Ein drehbares Rad: leeres Dreh-Objekt in der Achse, darin Scheibe, zwei Speichen und ein Kurbelzapfen.
    // side = -1 links / +1 rechts, crankAngle = Stellung des Zapfens in Grad (rechts 90 Grad versetzt).
    // Gibt den Kurbelzapfen zurueck (fuer die Stangen).
    private static Transform SpinWheel(string name, Transform parent, Vector3 pos, float side, float crankAngle)
    {
        GameObject pivot = new GameObject(name);
        pivot.transform.SetParent(parent, false);
        pivot.transform.localPosition = pos;

        Transform pt = pivot.transform;

        // Scheibe (liegender Zylinder, Achse quer).
        Prim(PrimitiveType.Cylinder, "Scheibe", pt, Vector3.zero, new Vector3(0f, 0f, 90f), new Vector3(0.6f, 0.04f, 0.6f), black, false);

        // Zwei Speichen als Kreuz, damit man die Drehung sieht.
        Prim(PrimitiveType.Cube, "Speiche1", pt, new Vector3(side * 0.045f, 0f, 0f), Vector3.zero, new Vector3(0.03f, 0.5f, 0.05f), grey, false);
        Prim(PrimitiveType.Cube, "Speiche2", pt, new Vector3(side * 0.045f, 0f, 0f), Vector3.zero, new Vector3(0.03f, 0.05f, 0.5f), grey, false);

        // Kurbelzapfen: Radius 0,12 vom Mittelpunkt. Er ragt weit nach aussen (bis x = 0,55 + 0,5), damit Stangen
        // und Kreuzkopf AUSSERHALB der Plattform (x = +-0,75) liegen und sichtbar sind.
        float rad = crankAngle * Mathf.Deg2Rad;
        GameObject pin = Prim(PrimitiveType.Cube, "Kurbelzapfen", pt,
                              new Vector3(side * 0.27f, Mathf.Cos(rad) * 0.12f, Mathf.Sin(rad) * 0.12f),
                              Vector3.zero, new Vector3(0.46f, 0.06f, 0.06f), steel, false);

        return pin.transform;
    }

    private static GameObject Prim(PrimitiveType type, string name, Transform parent,
                             Vector3 pos, Vector3 euler, Vector3 scale, Color color, bool keepCollider)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localEulerAngles = euler;
        g.transform.localScale = scale;

        g.GetComponent<Renderer>().sharedMaterial = TrackManager.MakeMaterial(color, 0.2f);

        if (!keepCollider)
        {
            Collider c = g.GetComponent<Collider>();

            if (c != null)
                Object.DestroyImmediate(c);
        }

        return g;
    }
}