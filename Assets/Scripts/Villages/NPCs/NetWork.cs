using System.Collections.Generic;
using System.IO;
using UnityEngine;

// =====================================================================
//  NetWork: Synchronisation der NPC-Arbeiter im Mehrspieler (siehe WorkerManager).
//
//  Nachrichten:
//   60 Roster    Host -> alle: Arbeiter, Bewerber, Ausschreibungen/Loehne der Arbeitsplaetze (bei jeder Aenderung)
//   61 Command   Mitspieler -> Host: Ausschreiben, Lohn, Einstellen, Ablehnen, Entlassen, Automatik
//   62 Request   Mitspieler -> Host: "Schick mir die aktuelle Liste" (nach dem Beitritt)
//   63 Positions Host -> alle: Positionen der Arbeiter (5 Mal pro Sekunde)
//
//  Gehen, Maschinen bedienen, Lohn und Kuendigung rechnet nur der Host. Die Maschinen-Wirkung sieht jeder, weil
//  der Host die normalen Kommandos benutzt (Schalter, Kohle).
// =====================================================================
public static class NetWork
{
    public const byte MsgRoster = 60;
    public const byte MsgCommand = 61;
    public const byte MsgRequest = 62;
    public const byte MsgPositions = 63;

    public const byte CmdPost = 1;
    public const byte CmdWage = 2;
    public const byte CmdHire = 3;
    public const byte CmdReject = 4;
    public const byte CmdDismiss = 5;
    public const byte CmdAutoHire = 6;

    public static bool IsWorkMessage(byte type)
    {
        return type >= MsgRoster && type <= MsgPositions;
    }

    // ---------- Senden ----------

    public static void SendCommand(byte cmd, int a, float value)
    {
        using (MemoryStream ms = new MemoryStream())
        using (BinaryWriter w = new BinaryWriter(ms))
        {
            w.Write(cmd);
            w.Write(a);
            w.Write(value);
            w.Flush();
            NetSync.SendItemMessage(MsgCommand, ms.ToArray(), -1);
        }
    }

    public static void BroadcastRoster(WorkerManager wm)
    {
        using (MemoryStream ms = new MemoryStream())
        using (BinaryWriter w = new BinaryWriter(ms))
        {
            w.Write(wm.autoHire);

            w.Write(wm.Employed.Count);

            foreach (WorkerManager.Worker k in wm.Employed)
            {
                w.Write(k.id);
                w.Write(k.seed);
                w.Write(k.wage);
                w.Write(k.satisfaction);
                w.Write((byte)k.state);
                w.Write(k.visible);
                w.Write((byte)Mathf.Clamp(k.carryCount, 0, 255));
                NetIO.Write(w, k.pos);
                w.Write(k.yaw);
            }

            w.Write(wm.Applicants.Count);

            foreach (WorkerManager.Applicant a in wm.Applicants)
            {
                w.Write(a.id);
                w.Write(a.seed);
                w.Write(a.expected);
                w.Write(a.receptionKey);
                w.Write(a.stationKey);
                w.Write(a.age);
            }

            // Arbeitsplaetze: Ausschreibung, Lohn, Arbeiter
            List<WorkStation> stations = new List<WorkStation>();

            foreach (WorkStation s in WorkStation.All)
            {
                if (s != null)
                    stations.Add(s);
            }

            w.Write(stations.Count);

            foreach (WorkStation s in stations)
            {
                w.Write(s.Key);
                w.Write(s.posted);
                w.Write(s.wage);
                w.Write(s.workerId);
            }

            w.Flush();
            NetSync.SendItemMessage(MsgRoster, ms.ToArray(), -1);
        }
    }

    public static void BroadcastPositions(WorkerManager wm)
    {
        if (wm.Employed.Count == 0)
            return;

        using (MemoryStream ms = new MemoryStream())
        using (BinaryWriter w = new BinaryWriter(ms))
        {
            w.Write(wm.Employed.Count);

            foreach (WorkerManager.Worker k in wm.Employed)
            {
                w.Write(k.id);
                w.Write(k.visible);
                w.Write((byte)Mathf.Clamp(k.carryCount, 0, 255));
                NetIO.Write(w, k.pos);
                w.Write(k.yaw);
            }

            w.Flush();
            NetSync.SendItemMessage(MsgPositions, ms.ToArray(), -1);
        }
    }

    // ---------- Empfangen ----------

    // Host: Nachricht eines Mitspielers.
    public static void HandleHost(int fromPlayer, byte type, byte[] payload)
    {
        WorkerManager wm = WorkerManager.Instance;

        if (wm == null)
            return;

        using (MemoryStream ms = new MemoryStream(payload))
        using (BinaryReader r = new BinaryReader(ms))
        {
            if (type == MsgCommand)
            {
                byte cmd = r.ReadByte();
                int a = r.ReadInt32();
                float value = r.ReadSingle();
                wm.ExecuteCommand(cmd, a, value);
            }
            else if (type == MsgRequest)
            {
                wm.MarkRosterDirty();
            }
        }
    }

    // Mitspieler: Nachricht vom Host.
    public static void HandleClient(byte type, byte[] payload)
    {
        WorkerManager.Ensure();
        WorkerManager wm = WorkerManager.Instance;

        if (wm == null)
            return;

        using (MemoryStream ms = new MemoryStream(payload))
        using (BinaryReader r = new BinaryReader(ms))
        {
            if (type == MsgRoster)
                ReadRoster(wm, r);
            else if (type == MsgPositions)
                ReadPositions(wm, r);
        }
    }

    private static void ReadRoster(WorkerManager wm, BinaryReader r)
    {
        wm.autoHire = r.ReadBoolean();

        HashSet<int> workerIds = new HashSet<int>();
        HashSet<int> applicantIds = new HashSet<int>();

        int n = r.ReadInt32();

        for (int i = 0; i < n; i++)
        {
            int id = r.ReadInt32();
            WorkerManager.Worker k = wm.EnsureWorker(id);
            bool isNew = k.figure == null && k.seed == 0;

            k.seed = r.ReadInt32();
            k.wage = r.ReadSingle();
            k.satisfaction = r.ReadSingle();
            k.state = (WorkerManager.WState)r.ReadByte();
            k.visible = r.ReadBoolean();
            k.carryCount = r.ReadByte();
            k.netPos = NetIO.ReadVector3(r);
            k.netYaw = r.ReadSingle();

            if (isNew)
            {
                k.pos = k.netPos;
                k.yaw = k.netYaw;
            }

            workerIds.Add(id);
        }

        n = r.ReadInt32();

        for (int i = 0; i < n; i++)
        {
            int id = r.ReadInt32();
            WorkerManager.Applicant a = wm.EnsureApplicant(id);
            a.seed = r.ReadInt32();
            a.expected = r.ReadSingle();
            a.receptionKey = r.ReadInt32();
            a.stationKey = r.ReadInt32();
            a.age = r.ReadSingle();
            applicantIds.Add(id);
        }

        wm.KeepOnly(workerIds, applicantIds);

        n = r.ReadInt32();

        for (int i = 0; i < n; i++)
        {
            int key = r.ReadInt32();
            bool posted = r.ReadBoolean();
            float wage = r.ReadSingle();
            int workerId = r.ReadInt32();

            WorkStation s = WorkerManager.FindStation(key);

            if (s != null)
            {
                s.posted = posted;
                s.wage = wage;
                s.workerId = workerId;
            }
        }
    }

    private static void ReadPositions(WorkerManager wm, BinaryReader r)
    {
        int n = r.ReadInt32();

        for (int i = 0; i < n; i++)
        {
            int id = r.ReadInt32();
            bool visible = r.ReadBoolean();
            int carrying = r.ReadByte();
            Vector3 pos = NetIO.ReadVector3(r);
            float yaw = r.ReadSingle();

            WorkerManager.Worker k = wm.GetWorker(id);

            if (k == null)
                continue;

            k.visible = visible;
            k.carryCount = carrying;
            k.netPos = pos;
            k.netYaw = yaw;
        }
    }

    // ---------- Lebenslauf der Verbindung ----------

    // Host gestartet: Es laeuft normal weiter (Einzelspieler-Daten bleiben).
    public static void OnHostStarted()
    {
        if (WorkerManager.Instance != null)
            WorkerManager.Instance.MarkRosterDirty();
    }

    // Mitspieler ist fertig geladen: Liste beim Host anfordern.
    public static void OnReady()
    {
        if (!NetSync.IsClient)
            return;

        WorkerManager.Ensure();
        WorkerManager.Instance.ClearAll();

        using (MemoryStream ms = new MemoryStream())
        {
            NetSync.SendItemMessage(MsgRequest, ms.ToArray(), -1);
        }
    }

    // Verbindung getrennt: Die fremden Arbeiter verschwinden.
    public static void OnDisconnected()
    {
        if (WorkerManager.Instance != null && WorkerManager.Instance.mirror)
            WorkerManager.Instance.ClearAll();
    }

    // Ein Mitspieler ist beigetreten/gegangen: neue Liste fuer alle (ist billig).
    public static void OnPlayerChanged()
    {
        if (WorkerManager.Instance != null)
            WorkerManager.Instance.MarkRosterDirty();
    }
}