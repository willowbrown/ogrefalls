// Ported from the raylib version (OgreFalls/Net.cs): the same messages, so the Unity and the raylib games can play
// together. System.Text.Json there, Newtonsoft here; both write public fields by name and enums as numbers.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Newtonsoft.Json;

namespace OgreFalls
{
    /// <summary>
    /// One TCP connection carrying newline-separated JSON messages. Reading and writing happen on background
    /// threads; the game thread only queues messages to send and drains the ones received.
    /// </summary>
    sealed class NetLink : IDisposable
    {
        public const int Port = 7777;
        public const int Version = 4;   // 2: real-time play; 3: guests can shop; 4: the Shattered Isles (6.0)

        readonly TcpClient client;
        readonly NetworkStream stream;
        readonly ConcurrentQueue<NetMsg> inbox = new ConcurrentQueue<NetMsg>();
        readonly BlockingCollection<string> outbox = new BlockingCollection<string>();
        volatile bool closed;

        public bool Closed => closed;

        public NetLink(TcpClient c)
        {
            client = c;
            client.NoDelay = true;
            stream = c.GetStream();
            new Thread(ReadLoop) { IsBackground = true, Name = "net-read" }.Start();
            new Thread(WriteLoop) { IsBackground = true, Name = "net-write" }.Start();
        }

        void ReadLoop()
        {
            try
            {
                using (var reader = new StreamReader(stream, new UTF8Encoding(false), false, 1 << 16, true))
                {
                    string line;
                    while (!closed && (line = reader.ReadLine()) != null)
                    {
                        if (line.Length == 0) continue;
                        try
                        {
                            var msg = JsonConvert.DeserializeObject<NetMsg>(line);
                            if (msg != null) inbox.Enqueue(msg);
                        }
                        catch (JsonException) { }   // ignore a garbled message rather than dropping the game
                    }
                }
            }
            catch (Exception e) when (e is IOException || e is ObjectDisposedException || e is SocketException) { }
            closed = true;
        }

        void WriteLoop()
        {
            try
            {
                foreach (var line in outbox.GetConsumingEnumerable())
                {
                    var bytes = Encoding.UTF8.GetBytes(line + "\n");
                    stream.Write(bytes, 0, bytes.Length);
                }
            }
            catch (Exception e) when (e is IOException || e is ObjectDisposedException || e is SocketException || e is InvalidOperationException) { }
            closed = true;
        }

        public void Send(NetMsg msg)
        {
            if (closed || outbox.IsAddingCompleted) return;
            try { outbox.Add(JsonConvert.SerializeObject(msg)); }
            catch (InvalidOperationException) { }
        }

        public bool TryReceive(out NetMsg msg) => inbox.TryDequeue(out msg);

        public void Dispose()
        {
            closed = true;
            outbox.CompleteAdding();
            try { client.Close(); } catch (SocketException) { }
        }
    }

    /// <summary>Every message has a type T and fills in only the part it needs.</summary>
    class NetMsg
    {
        public string T = "";   // hello, welcome, reject, cmd, snap, say, shop, bye
        public NetHello Hello;
        public NetCmd Cmd;
        public NetSnap Snap;
        public NetShop Shop;
        public string Text;
    }

    /// <summary>A shop opened for the guest: what they can buy here, and what they wear now.</summary>
    class NetShop
    {
        public int Npc;
        public string Title = "", Greeting = "", Note = "";
        public int Gold;
        public List<NetWare> Items = new List<NetWare>();
    }

    class NetWare { public int Index, Price; public string Name = "", Desc = "", Now = ""; }

    class NetHello
    {
        public int Version;
        public string Name = "";
        public PartyClass Class;
    }

    /// <summary>From the guest: where they are ("state", 20 times a second) or what they do (melee, shoot, ability,
    /// potion, use, talk, buy). The host checks the position is believable and decides what every attack hits.</summary>
    class NetCmd
    {
        public string Kind = "";
        public float X, Z, Yaw;         // Yaw in radians: facing (sin, cos) in game x, z
        public int Jumps;
        public int Warp;                // the last host "move you here" the guest has applied
        public int TileX, TileZ;        // "use": the door or wall
        public int Npc = -1, Item = -1; // "talk" / "buy": which person (index in the map's list) and which of their wares
        public string Name = "";
        public float[] Eye = new float[3];   // game x, height, game z
        public float[] Aim = new float[3];
    }

    class NetEnemy { public int Id; public string Key = ""; public int Level, Hp, MaxHp; public float X, Z; public bool Awake; public float Hurt, Sink; }
    class NetItem { public ItemKind Kind; public int X, Z; }
    class NetNpc { public string Name = "", Sprite = ""; public int X, Z; }
    class NetMate
    {
        public string Name = ""; public PartyClass Class; public int Hp, MaxHp, Atk, Def, Cooldown; public float X, Z; public bool Remote; public float Hurt;
        public string[] GearNames = new string[3];   // weapon, armor, shield ("" = none)
        public int[] GearPower = new int[3];
    }
    class NetShot { public float[] Pos = new float[3], Vel = new float[3]; public string Sprite = ""; public float Size, Life; public bool Glow, Hostile; }
    class NetFloat { public float[] Pos = new float[3]; public string Text = ""; public uint Color; }
    class NetFlash { public float[] Pos = new float[3]; public float Life; }
    class NetLine { public string Text = ""; public uint Color; }
    class NetSound { public Snd Id; public float Volume; }
    /// <summary>A line said out loud; Who picks the voice (a boss's key, or "bandit#12"). Important = a boss's speech.</summary>
    class NetSpeech { public string Who = "", Text = ""; public float Volume = 1f; public bool Important = true; }

    /// <summary>The host's world as the guest needs to see it, plus what happened since the last snapshot.</summary>
    class NetSnap
    {
        public const int Title = 0, Playing = 1, Dead = 2, Won = 3;   // the raylib game's GameState

        public int Seed;
        public string MapKey = "";
        public int Turn;
        public int State;
        public List<string> Flags = new List<string>();
        public Dictionary<int, byte> Tiles = new Dictionary<int, byte>();

        public int Gold, Potions, Level, Xp, XpNext;

        public string HostName = "", HostSprite = "";
        public PartyClass HostClass;
        public float HostX, HostZ, HostYaw;
        public int HostJumps;
        public int HostHp, HostMaxHp;

        public List<NetMate> Party = new List<NetMate>();
        public bool YouFallen;
        public int Warp;

        public List<NetEnemy> Enemies = new List<NetEnemy>();
        public List<NetItem> Items = new List<NetItem>();
        public List<NetNpc> Npcs = new List<NetNpc>();

        public List<NetShot> Shots = new List<NetShot>();
        public List<NetFloat> Floats = new List<NetFloat>();
        public List<NetFlash> Flashes = new List<NetFlash>();
        public List<NetFlash> Burns = new List<NetFlash>();
        public List<NetLine> Lines = new List<NetLine>();
        public List<NetSound> Sounds = new List<NetSound>();
        public List<NetSpeech> Speech = new List<NetSpeech>();
    }
}
