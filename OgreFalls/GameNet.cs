using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Numerics;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>A one-line text box (the host's address, your name) drawn over everything.</summary>
class TextPrompt
{
    public string Title = "", Hint = "", Text = "";
    public int Max = 40;
    public Action<string>? Done;
}

/// <summary>
/// Online co-op, in real time. One player hosts and runs the real game; a friend joins over TCP and plays
/// a member of the host's party. Each player walks freely on their own screen: the guest moves locally and
/// sends where they are about 20 times a second, and sends each attack as they make it. The host checks
/// both, works out what every swing and shot hits, and sends the world back about 20 times a second.
/// Nobody waits for anybody.
/// </summary>
partial class Game
{
    enum NetRole { None, Host, Guest }
    NetRole netRole;
    bool IsHost => netRole == NetRole.Host;
    bool IsGuest => netRole == NetRole.Guest;

    NetLink? link;                     // host: the guest; guest: the host
    TextPrompt? prompt;
    Settings settings = new();
    const float SnapRate = 1f / 20f, StateRate = 1f / 20f;

    // ---- host
    TcpListener? listener;
    Companion? guestMate;              // the guest's party member, once they have joined
    bool guestFallen;
    int nextNetId, guestWarp, guestTileX, guestTileZ;
    float snapTimer, guestStateAt, guestMeleeReady, guestShotReady;
    readonly HashSet<object> sentEvents = new(ReferenceEqualityComparer.Instance);
    readonly List<NetLine> pendingLines = new();
    readonly List<NetSound> pendingSounds = new();
    Dictionary<uint, string>? texKeys;

    // ---- guest
    TcpClient? connecting;
    Task? connectTask;
    float connectStarted, stateSendAt;
    NetHello? joinHello;
    bool joined, worldFromHost, meFallen, hostDeadSeen;
    string hostSprite = "warrior", hostTitle = "the leader";
    int hostHp, hostMaxHp, myWarp = -1;
    Vector2 hostFrom, hostTo, hostGoal;
    float hostYawRad;
    int hostJumps;
    float hostJumpAt = -10f;

    static string SpriteFor(PartyClass c) => c switch
    {
        PartyClass.Warrior => "warrior", PartyClass.Archer => "archer", PartyClass.Cleric => "cleric", _ => "mage",
    };

    static float[] A(Vector3 v) => new[] { v.X, v.Y, v.Z };
    static Vector3 V(float[]? a) => a is { Length: >= 3 } && a.All(float.IsFinite) ? new Vector3(a[0], a[1], a[2]) : Vector3.Zero;
    static uint Pack(Color c) => ((uint)c.R << 24) | ((uint)c.G << 16) | ((uint)c.B << 8) | c.A;
    static Color Unpack(uint u) => C((int)(u >> 24), (int)((u >> 16) & 255), (int)((u >> 8) & 255), (int)(u & 255));

    string KeyOf(Texture2D t)
    {
        texKeys ??= spr.GroupBy(kv => kv.Value.Id).ToDictionary(g => g.Key, g => g.First().Key);
        return texKeys.TryGetValue(t.Id, out var k) ? k : "fireball";
    }

    /// <summary>Command line, handy for trying co-op on one computer:
    /// <c>OgreFalls.exe --host [class]</c> starts a new game and hosts it;
    /// <c>OgreFalls.exe --join address [name] [class]</c> joins one.</summary>
    public string[] StartArgs = Array.Empty<string>();

    void ApplyStartArgs()
    {
        var a = StartArgs;
        PartyClass ClassAt(int i, PartyClass fallback) =>
            i < a.Length && Enum.TryParse<PartyClass>(a[i], true, out var c) ? c : fallback;
        Storage.Off = a.Length >= 1 && a[0].StartsWith("--") && a[0] is not ("--host" or "--join");   // testing aids never save
        if (a.Length >= 1 && a[0] == "--host")
        {
            StartNewGame(ClassAt(1, PartyClass.Warrior));
            dialog = null;
            // Testing aid: "--host warrior --shop" starts inside the home town's first shop.
            if (a.Contains("--shop") && map.Buildings.FirstOrDefault(b => b.Kind is BuildingKind.Weapons or BuildingKind.Armor) is { } shopHouse)
                EnterBuilding(shopHouse);
            StartHosting();
            dialog = null;
            Raylib.SetWindowTitle("OgreFalls (co-op host)");
        }
        else if (a.Length >= 3 && a[0] == "--lineup") StartLineup(a[1], a[2]);   // testing aid (Lineup.cs)
        else if (a.Length >= 2 && a[0] == "--showcase") StartShowcase(a[1]);   // testing aid (Lineup.cs)
        else if (a.Length >= 3 && a[0] == "--bosstest") StartBossTest(a[1], a[2]);   // testing aid (Lineup.cs)
        else if (a.Length >= 3 && a[0] == "--snap") StartSnap(a[1], a[2]);   // testing aid (Lineup.cs)
        else if (a.Length >= 1 && a[0] == "--shoptest") StartShopTest(a.Length >= 2 ? a[1] : null);   // testing aid (Lineup.cs)
        else if (a.Length >= 1 && a[0] == "--talktest") StartTalkTest();
        else if (a.Length >= 1 && a[0] == "--voicetest") StartVoiceTest();
        else if (a.Length >= 1 && a[0] == "--islestest") StartIslesTest();   // testing aid (GameIsles.cs)
        else if (a.Length >= 1 && a[0] == "--rimetest") StartRimeTest();   // testing aid (GameIsles.cs)
        else if (a.Length >= 1 && a[0] == "--cindertest") StartCinderTest();   // testing aid (GameCinder.cs)
        else if (a.Length >= 1 && a[0] == "--gnashertest") StartGnasherTest();   // testing aid (GameGnasher.cs)
        else if (a.Length >= 1 && a[0] == "--forgetest") StartForgeTest();   // testing aid (GameForge.cs)
        else if (a.Length >= 3 && a[0] == "--islessnap") StartIslesSnap(a[1], a[2]);   // testing aid (GameIsles.cs)   // testing aid (GameVoice.cs)   // testing aid (Lineup.cs)
        else if (a.Length >= 1 && a[0] == "--questtest") StartQuestTest();   // testing aid (Quests.cs)
        else if (a.Length >= 2 && a[0] == "--questsnap") StartQuestSnap(a[1]);   // testing aid (Quests.cs)
        else if (a.Length >= 2 && a[0] == "--bagtest") StartBagTest(a[1], a.Length >= 3 && a[2] == "big");   // testing aid (Lineup.cs)
        else if (a.Length >= 2 && a[0] == "--join")
        {
            Connect(a[1], CleanName(a.Length >= 3 ? a[2] : "Ally"), ClassAt(3, PartyClass.Archer));
            Raylib.SetWindowTitle("OgreFalls (co-op guest)");
        }
    }

    /// <summary>Set OGREFALLS_NETLOG=1 to write a co-op trace to %TEMP%\ogrefalls-net-*.log.</summary>
    static readonly bool netTrace = Environment.GetEnvironmentVariable("OGREFALLS_NETLOG") == "1";
    void NetTrace(string line)
    {
        if (!netTrace) return;
        try { File.AppendAllText(Path.Combine(Path.GetTempPath(), $"ogrefalls-net-{(IsHost ? "host" : "guest")}.log"), $"{DateTime.Now:HH:mm:ss.fff} {line}\n"); }
        catch (IOException) { }
    }

    // ================================================================== every frame

    void NetUpdate(float dt)
    {
        if (IsHost) HostNetUpdate(dt);
        else if (IsGuest || connectTask != null) GuestNetUpdate();
    }

    /// <summary>Called when quitting or going back to the title: closes any connection.</summary>
    void NetShutdown()
    {
        if (link != null) { link.Send(new NetMsg { T = "bye" }); Thread.Sleep(50); link.Dispose(); }
        link = null;
        listener?.Stop();
        listener = null;
        connecting?.Dispose();
        connecting = null; connectTask = null;
        if (guestMate != null) party.Remove(guestMate);
        guestMate = null; guestFallen = false;
        Sfx.Echo = null;
        netRole = NetRole.None;
        joined = worldFromHost = false;
        myWarp = -1;
        pendingLines.Clear(); pendingSounds.Clear(); sentEvents.Clear();
    }

    // ================================================================== hosting

    void StartHosting()
    {
        try
        {
            listener = new TcpListener(IPAddress.Any, NetLink.Port);
            listener.Start();
        }
        catch (SocketException e)
        {
            listener = null;
            Log($"Could not open port {NetLink.Port} for co-op: {e.Message}", Red);
            return;
        }
        netRole = NetRole.Host;
        Sfx.Echo = (id, vol) => { if (guestMate != null) pendingSounds.Add(new NetSound { Id = id, Volume = vol }); };
        var (home, vpn, vpnName) = LocalAddresses();
        var lines = new List<string>
        {
            "A friend can now join your party: on their computer they choose \"Join a friend's game\" on the title screen.",
            home.Count > 0 ? $"In the same home (same network), they type: {string.Join("   or   ", home)}" : "Could not find this computer's home network address.",
        };
        if (vpn.Count > 0)
            lines.Add($"Only if your friend is on your {vpnName} network too, they can type this from anywhere: {string.Join("   or   ", vpn)}");
        lines.Add($"Otherwise, over the internet, your router must forward TCP port {NetLink.Port} to this computer, and they type your public address.");
        lines.Add("If Windows asks whether OgreFalls may use the network, allow it. While a friend is playing, menus don't pause the game.");
        dialog = new Dialog { Title = "Hosting co-op", Lines = lines, Options = { ("Continue", null) } };
        Log($"Hosting co-op on port {NetLink.Port}. Waiting for a friend...", Blue);
    }

    void StopHosting()
    {
        if (guestMate != null) Log($"{guestMate.Name} leaves the party.", Gray);
        NetShutdown();
        Log("Co-op hosting stopped.", Gray);
    }

    // Adapters a friend can never reach (virtual machines, WSL, Docker): their addresses aren't shown.
    static readonly string[] HiddenAdapters = { "virtualbox", "vmware", "hyper-v", "vethernet", "wsl", "docker", "host-only" };
    // Private networks laid over the internet: they only work if the friend is on the same one.
    static readonly (string Key, string Name)[] VpnAdapters =
        { ("tailscale", "Tailscale"), ("zerotier", "ZeroTier"), ("hamachi", "Hamachi"), ("radmin", "Radmin VPN"), ("wireguard", "WireGuard"), ("vpn", "VPN") };

    /// <summary>
    /// This computer's addresses, sorted by who can use them. Home: ordinary home-network addresses
    /// (192.168.x.x, 10.x.x.x, 172.16-31.x.x), wired before Wi-Fi. Vpn: addresses on Tailscale or another VPN
    /// (including the 100.64-127.x.x range Tailscale uses), which only a friend on the same VPN can reach.
    /// </summary>
    static (List<string> Home, List<string> Vpn, string VpnName) LocalAddresses()
    {
        var home = new List<(int Rank, string Ip)>();
        var vpn = new List<string>();
        string vpnName = "VPN";
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                string about = (nic.Name + " " + nic.Description).ToLowerInvariant();
                if (HiddenAdapters.Any(about.Contains)) continue;
                var vpnKind = VpnAdapters.FirstOrDefault(v => about.Contains(v.Key));
                foreach (var ua in nic.GetIPProperties().UnicastAddresses)
                {
                    var a = ua.Address;
                    if (a.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(a)) continue;
                    var b = a.GetAddressBytes();
                    if (b[0] == 169 && b[1] == 254) continue;   // self-assigned: this adapter has no real network
                    bool sharedRange = b[0] == 100 && b[1] >= 64 && b[1] <= 127;
                    if (vpnKind.Key != null || sharedRange)
                    {
                        vpn.Add(a.ToString());
                        if (vpnKind.Name != null && vpnName == "VPN") vpnName = vpnKind.Name;
                        else if (vpnKind.Name == null && sharedRange && vpnName == "VPN") vpnName = "Tailscale";
                        continue;
                    }
                    bool privateRange = b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
                    int rank = !privateRange ? 2 : nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? 0 : 1;
                    home.Add((rank, a.ToString()));
                }
            }
        }
        catch (NetworkInformationException) { }
        return (home.OrderBy(h => h.Rank).Select(h => h.Ip).Distinct().ToList(), vpn.Distinct().ToList(), vpnName);
    }

    void HostNetUpdate(float dt)
    {
        // New connections. Only one friend at a time; anyone else is politely turned away.
        while (listener != null && listener.Pending())
        {
            var c = listener.AcceptTcpClient();
            if (link == null) link = new NetLink(c);
            else Turnaway(new NetLink(c), "Someone has already joined this game.");
        }
        if (link == null) return;

        while (link.TryReceive(out var msg))
        {
            switch (msg.T)
            {
                case "hello" when msg.Hello != null: GuestHello(msg.Hello); break;
                case "cmd" when msg.Cmd != null && state == GameState.Playing && pendingTravel == null: GuestAct(msg.Cmd); break;
                case "bye": link.Dispose(); break;
            }
            if (link == null || link.Closed) break;
        }
        if (link == null) return;
        if (link.Closed)
        {
            if (guestMate != null) Log($"{guestMate.Name} has left the game.", Orange);
            if (guestMate != null) party.Remove(guestMate);
            guestMate = null; guestFallen = false;
            link.Dispose();
            link = null;
            return;
        }

        if (guestMate != null && (snapTimer -= dt) <= 0)
        {
            snapTimer = SnapRate;
            link.Send(new NetMsg { T = "snap", Snap = BuildSnapshot() });
        }
    }

    static void Turnaway(NetLink l, string why)
    {
        l.Send(new NetMsg { T = "reject", Text = why });
        Task.Delay(1500).ContinueWith(_ => l.Dispose());
    }

    void GuestHello(NetHello h)
    {
        string? why = h.Version != NetLink.Version ? "Your copy of OgreFalls is a different version from the host's."
            : guestMate != null ? "Someone has already joined this game."
            : state != GameState.Playing ? "The host isn't in a game right now."
            : party.Count >= Party.MaxSize ? "The host's party is full. They need to free a place (P) first."
            : null;
        if (why != null)
        {
            var l = link!;
            link = null;
            Turnaway(l, why);
            return;
        }
        var c = Party.Make(h.Class, CleanName(h.Name), veteran: false);
        for (int i = 1; i < level; i++) Party.LevelUp(c);
        c.Hp = c.MaxHp;
        c.Remote = true;
        guestMate = c;
        guestFallen = false;
        party.Add(c);
        PlaceParty();
        (guestTileX, guestTileZ) = (c.X, c.Z);
        guestStateAt = time;
        sentEvents.Clear();
        link!.Send(new NetMsg { T = "welcome", Text = c.Name });
        snapTimer = 0;
        Sfx.Play(Snd.Secret);
        Log($"{c.Title} has joined your party!", Green);
        NetTrace($"guest joined: {c.Title} at {c.X},{c.Z} hp {c.Hp}; host at {px},{pz} on {map.Key}");
    }

    static string CleanName(string s)
    {
        var name = new string(s.Where(ch => char.IsLetterOrDigit(ch) || ch == ' ' || ch == '-').ToArray()).Trim();
        if (name.Length > 14) name = name[..14];
        return name.Length == 0 ? "Ally" : name;
    }

    /// <summary>Adds the guest back to the party after a map change or a load (they rise again if they had fallen).</summary>
    void EnsureGuestInParty(bool fullHealth = false)
    {
        var g = guestMate;
        if (g == null) return;
        if (guestFallen || fullHealth)
        {
            if (guestFallen) Log($"{g.Name} is back on their feet.", Green);
            g.Hp = fullHealth ? g.MaxHp : Math.Max(g.Hp, g.MaxHp / 2);
            guestFallen = false;
        }
        if (!party.Contains(g) && party.Count < Party.MaxSize)
        {
            g.X = px; g.Z = pz;
            g.From = g.To = new Vector2(px, pz);
            party.Add(g);
            guestWarp++;
        }
    }

    NetSnap BuildSnapshot()
    {
        var g = guestMate!;
        var gp = guestFallen ? Me : g.To;
        var s = new NetSnap
        {
            Seed = seed, MapKey = map.Key, Turn = turn, State = state,
            Flags = flags.ToList(), Tiles = new Dictionary<int, byte>(map.Delta.Tiles),
            Gold = gold, Potions = potions, Level = level, Xp = xp, XpNext = xpNext,
            HostName = $"the {playerClass}", HostSprite = SpriteFor(playerClass), HostClass = playerClass,
            HostX = Me.X, HostZ = Me.Y, HostYaw = MathF.Atan2(camFlat.X, camFlat.Z), HostJumps = jumps, HostHp = hp, HostMaxHp = maxHp,
            YouFallen = guestFallen, Warp = guestWarp,
        };
        foreach (var c in party)
        {
            var m = new NetMate { Name = c.Name, Class = c.Class, Hp = c.Hp, MaxHp = c.MaxHp, X = c.To.X, Z = c.To.Y, Atk = c.Attack, Def = c.Defense, Cooldown = c.Cooldown, Remote = c.Remote, Hurt = c.Hurt };
            PackGear(c, m);
            s.Party.Add(m);
        }
        const float Reach = 28f;
        bool Near(float x, float z) => MathF.Max(MathF.Abs(x - gp.X), MathF.Abs(z - gp.Y)) <= Reach;
        foreach (var e in map.Enemies)
        {
            if (!Near(e.To.X, e.To.Y)) continue;
            if (e.NetId == 0) e.NetId = ++nextNetId;
            s.Enemies.Add(new NetEnemy { Id = e.NetId, Key = e.Def.Key, Level = e.Level, X = e.To.X, Z = e.To.Y, Hp = e.Hp, MaxHp = e.MaxHp, Awake = e.Awake, Hurt = e.Hurt, Sink = e.Sink });
        }
        foreach (var it in map.Items) if (Near(it.X, it.Z)) s.Items.Add(new NetItem { Kind = it.Kind, X = it.X, Z = it.Z });
        foreach (var n in map.Npcs) s.Npcs.Add(new NetNpc { Name = n.Name, Sprite = n.Sprite, X = n.X, Z = n.Z });

        // Things that happened since the last snapshot.
        foreach (var p in projectiles)
            if (sentEvents.Add(p))
                s.Shots.Add(new NetShot { Pos = A(p.Pos), Vel = A(p.Vel), Sprite = KeyOf(p.Tex), Size = p.Size, Glow = p.Glow, Hostile = p.Hostile, Life = p.Life });
        foreach (var f in floats)
            if (sentEvents.Add(f)) s.Floats.Add(new NetFloat { Pos = A(f.Pos), Text = f.Text, Color = Pack(f.Color) });
        foreach (var f in flashes)
            if (sentEvents.Add(f)) s.Flashes.Add(new NetFlash { Pos = A(f.Pos), Life = f.Life });
        foreach (var b in burns) s.Burns.Add(new NetFlash { Pos = A(b.Pos), Life = b.Life });
        sentEvents.IntersectWith(projectiles.Cast<object>().Concat(floats).Concat(flashes));
        s.Lines.AddRange(pendingLines); pendingLines.Clear();
        s.Sounds.AddRange(pendingSounds); pendingSounds.Clear();
        s.Speech.AddRange(pendingSpeech); pendingSpeech.Clear();
        return s;
    }

    void TellGuest(string text) => link?.Send(new NetMsg { T = "say", Text = text });

    // ================================================================== the guest's actions, decided by the host

    void GuestAct(NetCmd cmd)
    {
        var g = guestMate;
        if (g == null || guestFallen || !party.Contains(g)) return;
        if (cmd.Kind != "state") NetTrace($"cmd {cmd.Kind} guest at {g.To.X:0.00},{g.To.Y:0.00} hp {g.Hp} foes near {map.Enemies.Count(e => Vector2.Distance(e.To, g.To) < 3f)} shots {projectiles.Count}");
        switch (cmd.Kind)
        {
            case "state": GuestState(g, cmd); break;
            case "melee": GuestMelee(g, cmd.Yaw); break;
            case "shoot": GuestShoot(g, cmd, false); break;
            case "ability": GuestAbility(g, cmd); break;
            case "potion": GuestPotion(g); break;
            case "use": GuestUse(g, cmd.TileX, cmd.TileZ); break;
            case "talk": GuestTalk(g, cmd.Npc, cmd.Name); break;           // GameNetShop.cs
            case "buy": GuestBuy(g, cmd.Npc, cmd.Name, cmd.Item); break;
        }
    }

    /// <summary>The guest says where they are. Believable moves are taken as they come; anything else puts them back.</summary>
    void GuestState(Companion g, NetCmd cmd)
    {
        if (cmd.Warp != guestWarp) return;           // still catching up with the last time we moved them
        var to = new Vector2(cmd.X, cmd.Z);
        float elapsed = MathF.Min(1f, time - guestStateAt);
        guestStateAt = time;
        float allowed = WalkSpeed * 1.6f * elapsed + 0.6f;
        bool ok = float.IsFinite(to.X) && float.IsFinite(to.Y) && Vector2.Distance(to, g.To) <= allowed && !HitsWall(to, BodyRadius * 0.8f);
        if (!ok) { guestWarp++; NetTrace($"state rejected: {to.X:0.00},{to.Y:0.00} from {g.To.X:0.00},{g.To.Y:0.00} -> warp {guestWarp}"); return; } // they snap back to g.To
        g.From = g.To;
        g.To = to;
        g.NetYaw = float.IsFinite(cmd.Yaw) ? cmd.Yaw : g.NetYaw;
        if (cmd.Jumps != g.NetJumps) { g.NetJumps = cmd.Jumps; g.NetJumpAt = time; }   // they hopped
        (g.X, g.Z) = TileOf(to);
    }

    /// <summary>Called every frame on the host: what happens when the guest steps onto a new square.</summary>
    void UpdateGuestTile()
    {
        var g = guestMate;
        if (g == null || guestFallen || !party.Contains(g)) return;
        if (g.X == guestTileX && g.Z == guestTileZ) return;
        (guestTileX, guestTileZ) = (g.X, g.Z);
        PickUp(g.X, g.Z);
        if (map.Get(g.X, g.Z) is Tile.TrapHidden or Tile.TrapShown)
        {
            map.Change(g.X, g.Z, Tile.TrapShown);
            int dmg = Math.Max(1, 3 + map.Tier * 2 + rng.Next(0, 4) - g.Defense / 2);
            Sfx.Play(Snd.Trap);
            Log($"Spikes burst from the floor under {g.Name}! ({dmg} damage)", Red);
            HurtGuest(g, dmg);
        }
    }

    void GuestUse(Companion g, int x, int z)
    {
        if (Vector2.Distance(new Vector2(x, z), g.To) > 1.6f) return;
        var t = map.Get(x, z);
        if (t == Tile.Door)
        {
            map.Change(x, z, Tile.DoorOpen);
            Sfx.Play(Snd.Door);
            Log($"{g.Name} pushes the door open.", Gray);
        }
        else if (t == Tile.Secret)
        {
            map.Change(x, z, map.Style == MapStyle.Dungeon ? Tile.DungeonFloor : Tile.CaveFloor);
            Sfx.Play(Snd.Secret);
            Log($"{g.Name} finds a hidden room behind a cracked wall!", GoldC);
        }
    }

    void GuestMelee(Companion g, float yawRad)
    {
        if (time < guestMeleeReady) return;
        guestMeleeReady = time + MeleeCooldown * 0.9f;
        var facing = float.IsFinite(yawRad) ? new Vector2(MathF.Sin(yawRad), MathF.Cos(yawRad)) : new Vector2(0, -1);
        var foes = FoesInArc(g.To, facing);
        if (foes.Count == 0) return;
        foreach (var e in g.Class == PartyClass.Warrior ? foes : foes.Take(1))
        {
            if (rng.NextDouble() < 0.1)
            {
                e.Awake = true;
                AddFloat(LabelPos(e), "miss", Gray);
                continue;
            }
            int dmg = Damage(g.Attack, e.Armor);
            bool crit = rng.NextDouble() < 0.1;
            if (crit) { dmg *= 2; Sfx.Play(Snd.Crit, 0.7f); }
            HurtEnemy(e, dmg, crit ? $"{g.Name} lands a critical hit on" : $"{g.Name} hits", crit ? GoldC : White, true, MeleeHitSound(g.Class));
        }
    }

    /// <summary>The guest's eye, as they sent it, kept honest: it must be near them.</summary>
    static Vector3 GuestEye(Companion g, NetCmd cmd)
    {
        var eye = V(cmd.Eye);
        var home = new Vector3(g.To.X, 0.7f, g.To.Y);
        return Vector3.Distance(eye, home) < 6f ? eye : home;
    }

    bool GuestShoot(Companion g, NetCmd cmd, bool firebolt)
    {
        var aim = V(cmd.Aim);
        if (aim.LengthSquared() < 1e-4f) return false;
        if (!firebolt && g.Class != PartyClass.Archer) return false;
        if (!firebolt && time < guestShotReady) return false;
        if (!firebolt) guestShotReady = time + BowCooldown * 0.9f;
        var (end, _, _, _, _) = CastAim(GuestEye(g, cmd), aim, 30f);
        var dirFlat = new Vector2(aim.X, aim.Z);
        dirFlat = dirFlat.LengthSquared() > 1e-4f ? Vector2.Normalize(dirFlat) : new Vector2(0, -1);
        var from = new Vector3(g.To.X + dirFlat.X * 0.3f, 0.55f, g.To.Y + dirFlat.Y * 0.3f);
        if (firebolt)
        {
            Sfx.Play(Snd.Fireball);
            Projectile? bolt = null;
            bolt = Launch("fireball", 0.35f, true, end, 12f, 12f,
                foe => { flashes.Add(new Flash { Pos = bolt!.Pos, Life = 0.35f }); HurtEnemy(foe, g.Attack * 2 + 4 + rng.Next(0, 3), $"{g.Name}'s firebolt burns", Orange, true, Snd.Sizzle); },
                at => flashes.Add(new Flash { Pos = at, Life = 0.3f }), from);
        }
        else
        {
            Sfx.Play(Snd.Bow);
            Launch("arrow", 0.3f, false, end, 16f, 14f, foe => HurtEnemy(foe, Damage(g.Attack * 3 / 2 + 3, foe.Armor), $"{g.Name}'s arrow hits", White, true, Snd.ArrowHit), null, from);
        }
        return true;
    }

    void GuestAbility(Companion g, NetCmd cmd)
    {
        switch (g.Class)
        {
            case PartyClass.Archer:
                GuestShoot(g, cmd, false);
                return;
            case PartyClass.Mage:
                if (time < g.BoltReadyAt) return;   // a moment between Firebolts
                g.BoltReadyAt = time + FireboltCooldown;
                GuestShoot(g, cmd, true);
                return;
            case PartyClass.Cleric:
                if (g.Cooldown > 0) { TellGuest($"Heal will be ready in {g.Cooldown} s."); return; }
                int amount = 8 + g.Attack * 2, healed = 0;
                if (Vector2.Distance(Me, g.To) <= 6f && hp < maxHp)
                {
                    int h = Math.Min(amount, maxHp - hp);
                    hp += h; healed++;
                    AddFloat(InFront, $"+{h}", Green);
                }
                foreach (var c in party)
                {
                    if (c.Hp >= c.MaxHp || Vector2.Distance(c.To, g.To) > 6f) continue;
                    int h = Math.Min(amount, c.MaxHp - c.Hp);
                    c.Hp += h; healed++;
                    AddFloat(new Vector3(c.To.X, 0.8f, c.To.Y), $"+{h}", Green);
                }
                if (healed == 0) { TellGuest("No one nearby needs healing."); return; }
                g.Cooldown = 6;
                Sfx.Play(Snd.Secret);
                Log($"{g.Name} calls down healing light on {healed} of the party.", Green);
                return;
            default:
                TellGuest("Warriors have no spells. Left click to swing at a foe.");
                return;
        }
    }

    void GuestPotion(Companion g)
    {
        if (potions <= 0) { TellGuest("The party has no healing potions."); return; }
        if (g.Hp >= g.MaxHp) { TellGuest("You are already at full health."); return; }
        potions--;
        int h = Math.Min(g.MaxHp - g.Hp, 20 + level * 3);
        g.Hp += h;
        Sfx.Play(Snd.Potion);
        AddFloat(new Vector3(g.To.X, 0.8f, g.To.Y), $"+{h}", Green);
        Log($"{g.Name} drinks a potion from the party's pack (+{h}).", Green);
    }

    void HurtGuest(Companion g, int dmg)
    {
        g.Hp -= dmg;
        g.Hurt = 0.3f;
        AddFloat(new Vector3(g.To.X, 0.8f, g.To.Y), dmg.ToString(), Red);
        if (g.Hp <= 0) GuestFalls(g);
    }

    void GuestFalls(Companion g)
    {
        g.Hp = 0;
        party.Remove(g);
        guestFallen = true;
        Sfx.Play(Snd.Hurt, 1f, 0f);
        Log($"{g.Name} has fallen! They get back up when the party reaches a new area or rests at an inn.", Red);
    }

    // ================================================================== joining (the guest's side)

    void JoinPrompt()
    {
        prompt = new TextPrompt
        {
            Title = "Join a friend's game",
            Hint = $"Type the host's address (for example 192.168.1.20). Port {NetLink.Port} is used unless you add :port.",
            Text = settings.LastHost,
            Done = addr =>
            {
                if (addr == "") return;
                prompt = new TextPrompt
                {
                    Title = "Your name",
                    Hint = "What should the party call you?",
                    Text = settings.LastName == "" ? "Ally" : settings.LastName,
                    Max = 14,
                    Done = name => ChooseJoinClass(addr, CleanName(name)),
                };
            },
        };
    }

    void ChooseJoinClass(string addr, string name)
    {
        var d = new Dialog { Title = $"Join as {name}: choose your class" };
        foreach (var c in Enum.GetValues<PartyClass>())
        {
            d.Lines.Add($"{c}: {Party.Make(c, name, false).Role}");
            var cls = c;
            d.Options.Add((c.ToString(), () => Connect(addr, name, cls)));
        }
        d.Options.Add(("Cancel", null));
        dialog = d;
    }

    void Connect(string addr, string name, PartyClass cls)
    {
        settings.LastHost = addr; settings.LastName = name;
        Storage.SaveSettings(settings);
        string host = addr;
        int port = NetLink.Port;
        int colon = addr.LastIndexOf(':');
        if (colon > 0 && addr.IndexOf(':') == colon && int.TryParse(addr[(colon + 1)..], out int p)) { host = addr[..colon]; port = p; }

        connecting = new TcpClient();
        connectTask = connecting.ConnectAsync(host, port);
        connectStarted = time;
        joinHello = new NetHello { Version = NetLink.Version, Name = name, Class = cls };
        dialog = new Dialog { Title = "Joining", Lines = { $"Connecting to {addr}..." }, Options = { ("Cancel", CancelJoin) } };
    }

    void CancelJoin()
    {
        NetShutdown();
        dialog = null;
    }

    void JoinFailed(string why)
    {
        NetShutdown();
        dialog = new Dialog { Title = "Could not join", Lines = { why }, Options = { ("OK", null) } };
    }

    void GuestNetUpdate()
    {
        if (connectTask != null)
        {
            if (!connectTask.IsCompleted)
            {
                if (time - connectStarted > 10f) JoinFailed("No answer from that address. Check it, and that the host chose \"Host co-op\" in their pause menu.");
                return;
            }
            if (connectTask.IsFaulted || connecting == null || !connecting.Connected)
            {
                string why = connectTask.Exception?.InnerException?.Message ?? "The connection failed.";
                JoinFailed($"{why} Check the address, and that the host chose \"Host co-op\" in their pause menu.");
                return;
            }
            link = new NetLink(connecting);
            connecting = null; connectTask = null;
            netRole = NetRole.Guest;
            link.Send(new NetMsg { T = "hello", Hello = joinHello });
            dialog = new Dialog { Title = "Joining", Lines = { "Connected. Waiting for the host..." }, Options = { ("Cancel", CancelJoin) } };
        }
        if (link == null) return;

        while (link != null && link.TryReceive(out var msg))
        {
            switch (msg.T)
            {
                case "welcome":
                    joined = true;
                    break;
                case "reject":
                    JoinFailed(msg.Text ?? "The host turned you away.");
                    return;
                case "say" when msg.Text != null:
                    Log(msg.Text, Gray);
                    SayToGuest(msg.Text);   // a townsperson answering out loud (GameVoice.cs)
                    break;
                case "shop" when msg.Shop != null && joined:
                    ShowGuestShop(msg.Shop);
                    break;
                case "snap" when msg.Snap != null && joined:
                    ApplySnapshot(msg.Snap);
                    break;
                case "bye":
                    LeftByHost("The host has ended the game.");
                    return;
            }
        }
        if (link != null && link.Closed) LeftByHost("The connection to the host was lost.");
    }

    void LeftByHost(string why)
    {
        bool wasPlaying = joined;
        EnterTitle();   // also closes the connection
        dialog = new Dialog { Title = wasPlaying ? "Co-op ended" : "Could not join", Lines = { why }, Options = { ("OK", null) } };
    }

    void LeaveGame() => EnterTitle();

    /// <summary>Takes in the host's world. Foes and companions glide towards their new spots (GuestUpdate).</summary>
    void ApplySnapshot(NetSnap s)
    {
        if (state == GameState.Title)
        {
            state = GameState.Playing;
            dialog = null;
            messages.Clear();
            bag.Clear();
            myGear = new Gear();
            fireScrolls = thunderScrolls = frostScrolls = elixirs = 0;
            hasRecall = false; recallCooldown = 0; extraBags.Clear(); goods.Clear(); mealLeft = mealSecs = 0;
            blessTurns = 0; wardBonus = 0;
            Log("You join the party. WASD to move, the mouse aims, left click to attack, right click for your skill.", Blue);
        }

        bool newWorld = !worldFromHost || s.Seed != seed;
        if (newWorld)
        {
            seed = s.Seed;
            int sd = seed;
            world = GenerateWorld(ref sd);
            world.Enemies.Clear();
            cache.Clear();
            deltas = new();
            worldFromHost = true;
        }
        flags = s.Flags.ToHashSet();
        bool newMap = newWorld || map.Key != s.MapKey;
        if (newMap)
        {
            if (!cache.ContainsKey(s.MapKey)) deltas[s.MapKey] = new MapDelta { Tiles = new Dictionary<int, byte>(s.Tiles) };
            map = GetMap(s.MapKey);
            map.Enemies.Clear();
            projectiles.Clear(); floats.Clear(); flashes.Clear();
            fade = 1f;
            flow = null;
            Sfx.SetAmbience(map.Style is MapStyle.Outdoor or MapStyle.Interior);
            if (map != world) Log(map.Name, Blue);
        }
        foreach (var (idx, t) in s.Tiles)
            if (idx >= 0 && idx < map.W * map.H) map.T[idx % map.W, idx / map.W] = (Tile)t;

        // Party (the guest's own member is the Remote one).
        var fresh = new List<Companion>();
        foreach (var m in s.Party)
        {
            var at = new Vector2(m.X, m.Z);
            var c = party.FirstOrDefault(o => o.Name == m.Name && o.Class == m.Class && !fresh.Contains(o))
                ?? new Companion { Name = m.Name, Class = m.Class, From = at, To = at };
            if (newMap) c.From = c.To = at;
            c.NetGoal = at;
            (c.X, c.Z) = TileOf(at);
            // Atk/Def arrive with gear included; keep the base apart so Attack/Defense don't count gear twice.
            c.Kit = GearFrom(m);
            c.Hp = m.Hp; c.MaxHp = m.MaxHp; c.Cooldown = m.Cooldown; c.Remote = m.Remote;
            c.Atk = m.Atk - c.Kit.WeaponBonus; c.Def = m.Def - c.Kit.ArmorBonus - c.Kit.ShieldBonus;
            if (m.Hurt > c.Hurt + 0.05f) c.Hurt = m.Hurt;
            fresh.Add(c);
        }
        party.Clear();
        party.AddRange(fresh);
        var me = party.FirstOrDefault(c => c.Remote);

        // Where I stand is mine to decide, except when the host moves me (a new area, or a move it didn't believe).
        meFallen = s.YouFallen || me == null;
        if (meFallen)
        {
            posFrom = posTo = new Vector2(s.HostX, s.HostZ);
            (px, pz) = TileOf(posTo);
        }
        else if (newMap || s.Warp != myWarp)
        {
            myWarp = s.Warp;
            posFrom = posTo = me!.NetGoal;
            (px, pz) = TileOf(posTo);
            tileX = px; tileZ = pz;
            UpdateExplored();
        }

        // The leader.
        hostGoal = new Vector2(s.HostX, s.HostZ);
        if (newMap) hostFrom = hostTo = hostGoal;
        hostYawRad = s.HostYaw;
        if (s.HostJumps != hostJumps) { if (!newMap) hostJumpAt = time; hostJumps = s.HostJumps; }
        hostHp = s.HostHp; hostMaxHp = s.HostMaxHp;
        hostSprite = s.HostSprite; hostTitle = s.HostName;

        // Foes, matched by id so they glide rather than jump.
        var old = map.Enemies.Where(e => e.NetId != 0).ToDictionary(e => e.NetId);
        var foes = new List<Enemy>();
        foreach (var ne in s.Enemies)
        {
            if (!Bestiary.Defs.TryGetValue(ne.Key, out var def)) continue;
            var at = new Vector2(ne.X, ne.Z);
            if (!old.TryGetValue(ne.Id, out var e) || newMap)
                e = new Enemy { Def = def, NetId = ne.Id, From = at, To = at, Live = true };
            e.NetGoal = at;
            (e.X, e.Z) = TileOf(at);
            e.Level = ne.Level; e.Hp = ne.Hp; e.MaxHp = ne.MaxHp; e.Awake = ne.Awake; e.Sink = ne.Sink;
            if (ne.Hurt > e.Hurt + 0.05f) e.Hurt = ne.Hurt;
            foes.Add(e);
        }
        map.Enemies.Clear();
        map.Enemies.AddRange(foes);

        map.Items.Clear();
        foreach (var it in s.Items) map.Items.Add(new Item { Kind = it.Kind, X = it.X, Z = it.Z });

        var people = new List<Npc>();
        bool walked = false;
        for (int i = 0; i < s.Npcs.Count; i++)
        {
            var nn = s.Npcs[i];
            var n = i < map.Npcs.Count && map.Npcs[i].Name == nn.Name && !newMap ? map.Npcs[i]
                : new Npc { Name = nn.Name, Sprite = nn.Sprite, X = nn.X, Z = nn.Z, From = new(nn.X, nn.Z), To = new(nn.X, nn.Z) };
            if (n.X != nn.X || n.Z != nn.Z) { n.From = Vector2.Lerp(n.From, n.To, Ease(npcAnim)); n.To = new Vector2(nn.X, nn.Z); walked = true; }
            n.X = nn.X; n.Z = nn.Z;
            people.Add(n);
        }
        map.Npcs.Clear();
        map.Npcs.AddRange(people);
        if (walked) npcAnim = 0;

        // The HUD shows my own member's health and skills, and what the party shares.
        int before = hp;
        gold = s.Gold; potions = s.Potions; level = s.Level; xp = s.Xp; xpNext = s.XpNext;
        if (me != null)
        {
            hp = me.Hp; maxHp = me.MaxHp; baseAtk = me.Atk; baseDef = me.Def; myGear = me.Kit;
            playerClass = me.Class; abilityCooldown = me.Cooldown;
            hasBow = me.Class == PartyClass.Archer; arrows = hasBow ? 99 : 0;
        }
        else hp = 0;
        if (!newMap && hp < before) hurtFlash = 0.35f;

        if (s.State == GameState.Won) state = GameState.Won;
        else if (state == GameState.Won && s.State == GameState.Playing) state = GameState.Playing;   // the leader sailed on (GameIsles.cs)
        if (s.State == GameState.Dead && !hostDeadSeen) Log("The leader has fallen! Wait for them to wake at their last inn.", Red);
        hostDeadSeen = s.State == GameState.Dead;

        foreach (var sh in s.Shots)
            projectiles.Add(new Projectile
            {
                Pos = V(sh.Pos), Vel = V(sh.Vel), Tex = spr.TryGetValue(sh.Sprite, out var tx2) ? tx2 : spr["fireball"],
                Size = sh.Size, Glow = sh.Glow, Hostile = sh.Hostile, Life = MathF.Max(0.05f, sh.Life),
            });
        foreach (var f in s.Floats) floats.Add(new FloatText { Pos = V(f.Pos), Text = f.Text, Color = Unpack(f.Color) });
        foreach (var f in s.Flashes) flashes.Add(new Flash { Pos = V(f.Pos), Life = f.Life });
        burns.Clear();
        foreach (var b in s.Burns) burns.Add(new Burn { Pos = V(b.Pos), Life = b.Life });
        foreach (var l in s.Lines) Log(l.Text, Unpack(l.Color));
        foreach (var snd in s.Sounds) Sfx.Play(snd.Id, snd.Volume);
        foreach (var line in s.Speech) Voice.Speak(line.Text, line.Who, line.Volume, line.Important);
        if (newMap || s.Lines.Count > 0)
            NetTrace($"snap map={map.Key} newMap={newMap} me={Me.X:0.0},{Me.Y:0.0} host={s.HostX:0.0},{s.HostZ:0.0} party={party.Count} foes={map.Enemies.Count} lines={string.Join(" | ", s.Lines.Select(l => l.Text))}");
    }

    // ================================================================== the guest's own frame

    void GuestUpdate(float dt)
    {
        // Glide everything the host told us about towards where it really is.
        float k = MathF.Min(1f, dt * 14f);
        Vector2 Glide(Vector2 cur, Vector2 goal) => Vector2.DistanceSquared(cur, goal) > 9f ? goal : Vector2.Lerp(cur, goal, k);
        foreach (var e in map.Enemies) { e.From = e.To; e.To = Glide(e.To, e.NetGoal); }
        foreach (var c in party) { if (c.Remote) continue; c.From = c.To; c.To = Glide(c.To, c.NetGoal); }
        hostFrom = hostTo; hostTo = Glide(hostTo, hostGoal);
        npcAnim = MathF.Min(1, npcAnim + dt / 0.45f);
        UpdateProjectiles(dt);   // for show only: the host decides what they hit

        UpdateMouseLock();
        if (padPage) { PadPageInput(); return; }
        if (prompt != null) { PromptInput(); return; }
        if (dialog != null) { DialogInput(); return; }
        if (Raylib.IsKeyPressed(KeyboardKey.Escape) || Bound(PadAction.Menu)) { GuestPauseMenu(); return; }
        if (Raylib.IsKeyPressed(KeyboardKey.M) || Bound(PadAction.Map)) CycleMap();
        MapKeys();

        TurnKeys(dt);
        UpdatePitchKeys(dt);
        UpdateHover();
        if (!meFallen)
        {
            HandleMouse();
            PlayerMovement(dt);
            static bool Pressed(KeyboardKey key) => Raylib.IsKeyPressed(key);
            if (Pressed(KeyboardKey.Space)) Jump();
            if (Pressed(KeyboardKey.F)) GuestSend(new NetCmd { Kind = "potion" });
            else if (Pressed(KeyboardKey.Z)) ShootArrow();
            else if (Pressed(KeyboardKey.T)) UseAbility();
            else if (Pressed(KeyboardKey.P)) PartyMenu();
            else if (Pressed(KeyboardKey.E)) TalkKey();
            else if (Pressed(KeyboardKey.G) || Pressed(KeyboardKey.X) || Pressed(KeyboardKey.C) || Pressed(KeyboardKey.Q) || Pressed(KeyboardKey.R) || Pressed(KeyboardKey.B) || Pressed(KeyboardKey.I) || Pressed(KeyboardKey.H))
                Log("Scrolls, elixirs, food and the bag are carried by the party leader.", Gray);
            PadGuestActions();
        }

        if (link != null && !meFallen && time >= stateSendAt)
        {
            stateSendAt = time + StateRate;
            link.Send(new NetMsg { T = "cmd", Cmd = new NetCmd { Kind = "state", X = Me.X, Z = Me.Y, Yaw = MathF.Atan2(camFlat.X, camFlat.Z), Jumps = jumps, Warp = myWarp } });
        }
    }

    void GuestSend(NetCmd cmd)
    {
        if (link == null || meFallen) return;
        link.Send(new NetMsg { T = "cmd", Cmd = cmd });
    }

    void GuestShootCmd(string kind, Vector3? aim)
    {
        var (eye, dir) = ShotRay(aim);
        GuestSend(new NetCmd { Kind = kind, Eye = A(eye), Aim = A(dir) });
    }

    void GuestUseTile(int x, int z) => GuestSend(new NetCmd { Kind = "use", TileX = x, TileZ = z });

    /// <summary>E as a guest: talk to the person beside you (shops open for you), or open the door you face.</summary>
    void GuestUseInFront()
    {
        if (NearestNpc(1.6f) is { } near) { GuestTalkTo(near.npc); return; }
        var f = Flat2;
        for (float d = 0.5f; d <= 1.2f; d += 0.1f)
        {
            var (x, z) = TileOf(Me + f * d);
            if (x == px && z == pz) continue;
            if (map.Get(x, z) is Tile.Door or Tile.Secret) { GuestUseTile(x, z); return; }
            if (!map.Walkable(x, z)) return;
        }
    }

    void GuestPauseMenu()
    {
        dialog = new Dialog
        {
            Title = "Co-op",
            Lines =
            {
                $"You are playing in {hostTitle}'s party. Their game is the one that is saved. The game keeps running while this menu is open.",
                "WASD: move   Mouse: look and aim   Left click: attack   Right click or T: class skill   F: party potion   Space: talk, shop, open doors",
                pad >= 0 ? PadHelp : "Plug in a game controller to play with one (Xbox or PlayStation style).",
                $"Display: {DisplayModeName}. F11 or Alt+Enter switches.",
            },
            Options =
            {
                ("Resume", null),
                (fullscreen ? "Switch to windowed" : "Switch to full screen", ToggleFullscreen),
                ("Controller buttons...", OpenPadPage),
                ("Leave the game", LeaveGame),
            },
        };
    }

    /// <summary>One line under the location bar about the co-op game.</summary>
    void DrawCoopStatus()
    {
        string text;
        Color col;
        if (IsGuest && joined)
        {
            text = meFallen ? "You have fallen. You'll rise when the party moves on or rests." : $"In {hostTitle}'s party";
            col = meFallen ? Red : Gray;
            text += $"   |   Leader {Math.Max(0, hostHp)}/{hostMaxHp}";
        }
        else if (IsHost)
        {
            var g = guestMate;
            if (g == null) { text = $"Hosting co-op (port {NetLink.Port}): waiting for a friend"; col = Gray; }
            else if (guestFallen) { text = $"{g.Name} has fallen"; col = Red; }
            else { text = $"{g.Name} is with you   {g.Hp}/{g.MaxHp}"; col = Gray; }
        }
        else return;
        int w = Raylib.MeasureText(text, 18) + 24;
        Raylib.DrawRectangle(ScreenW / 2 - w / 2, 46, w, 26, C(0, 0, 0, 140));
        TextCentered(text, ScreenW / 2, 50, 18, col);
    }

    // ================================================================== the text box

    void PromptInput()
    {
        var p = prompt!;
        int ch;
        while ((ch = Raylib.GetCharPressed()) != 0)
            if (ch >= 32 && ch < 127 && p.Text.Length < p.Max) p.Text += (char)ch;
        if ((Raylib.IsKeyPressed(KeyboardKey.Backspace) || Raylib.IsKeyPressedRepeat(KeyboardKey.Backspace)) && p.Text.Length > 0)
            p.Text = p.Text[..^1];
        if (Raylib.IsKeyPressed(KeyboardKey.Enter) || Raylib.IsKeyPressed(KeyboardKey.KpEnter))
        {
            prompt = null;
            p.Done?.Invoke(p.Text.Trim());
        }
        else if (Raylib.IsKeyPressed(KeyboardKey.Escape) || Raylib.IsMouseButtonPressed(MouseButton.Right) || PadPressed(GamepadButton.RightFaceRight)) prompt = null;
    }

    void DrawPrompt()
    {
        if (prompt == null) return;
        const int w = 760, h = 190;
        int x = ScreenW / 2 - w / 2, y = ScreenH / 2 - h / 2 - 40;
        Raylib.DrawRectangle(x - 3, y - 3, w + 6, h + 6, C(140, 90, 40));
        Raylib.DrawRectangle(x, y, w, h, C(18, 14, 22, 245));
        Text(prompt.Title, x + 22, y + 20, 26, GoldC);
        Text(prompt.Hint, x + 22, y + 58, 16, Gray);
        Raylib.DrawRectangle(x + 22, y + 88, w - 44, 40, C(0, 0, 0, 200));
        bool caret = (int)(time * 2) % 2 == 0;
        Text(prompt.Text + (caret ? "_" : ""), x + 32, y + 97, 24, White);
        Text("Enter to accept, Esc to cancel.", x + 22, y + h - 30, 15, Gray);
    }
}
