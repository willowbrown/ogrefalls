using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using Num = System.Numerics;

namespace OgreFalls.World
{
    /// <summary>
    /// Co-op over the network (GameNet.cs), the same messages as the raylib game so either can host the other. The host
    /// chooses "Host co-op" in the pause menu; a friend chooses "Join a friend's game" on the title screen and types
    /// the host's address. The friend joins the host's party as a companion they steer themselves; the host's game
    /// decides everything (and is the only one saved). Port 7777. From the command line too: <c>-host</c>, or
    /// <c>-join address [name] [class]</c>.
    /// </summary>
    public sealed partial class Player
    {
        const float SnapRate = 0.1f, StateRate = 0.05f;

        NetLink link;
        TcpListener listener;
        bool hosting;
        Companion guestMate;
        bool guestFallen;
        int guestWarp, nextNetId, guestTileX, guestTileZ;
        float snapTimer, guestStateAt, guestMeleeReady, guestShotReady;
        readonly List<NetLine> pendingLines = new List<NetLine>();
        readonly List<NetFloat> pendingFloats = new List<NetFloat>();
        readonly List<NetSpeech> pendingSpeech = new List<NetSpeech>();

        // The friend's side.
        bool guest, joined, worldFromHost, meFallen, storageWasOff, hostDeadSeen;
        TcpClient connecting;
        Task connectTask;
        float connectStarted, stateSendAt, guestSwingReady, guestShotLocal;
        NetHello joinHello;
        NetSnap pendingSnap;
        int myWarp, myJumps;
        float lastJumpAt = -10f;
        readonly List<Companion> guestParty = new List<Companion>();
        Companion leader;

        /// <summary>True while playing in a friend's game.</summary>
        internal bool Guest => guest;
        internal bool Hosting => hosting;
        internal Companion GuestMate => guestMate;
        internal bool Joined => joined && guest && Me != null && worldFromHost && pendingSnap == null && life != null && life.Puppet;

        // ================================================================== hosting

        internal void StartHosting(bool quiet = false)
        {
            if (hosting) return;
            try
            {
                listener = new TcpListener(IPAddress.Any, NetLink.Port);
                listener.Start();
            }
            catch (SocketException e)
            {
                listener = null;
                box.Show(new Dialog { Title = "Couldn't host", Pauses = true, Lines = { $"Port {NetLink.Port} is in use or blocked ({e.Message})." }, Options = { ("OK", null) } });
                return;
            }
            hosting = true;
            Voice.Spoken = (text, who, vol, important) => { if (guestMate != null) pendingSpeech.Add(new NetSpeech { Who = who, Text = text, Volume = vol, Important = important }); };
            Say($"Hosting co-op on port {NetLink.Port}.");
            if (quiet) return;
            var d = new Dialog { Title = "Hosting co-op", Pauses = true };
            d.Lines.Add($"Your friend chooses \"Join a friend's game\" on their title screen and types one of these addresses (port {NetLink.Port}):");
            var addrs = LocalAddresses();
            d.Lines.Add(addrs.Count > 0 ? string.Join("   ", addrs) : "(no network found)");
            d.Lines.Add("Over the internet they need your public address, with port 7777 forwarded to this computer, or a VPN such as Tailscale.");
            d.Lines.Add("Windows may ask whether to let OgreFalls through the firewall: allow it on private networks.");
            d.Lines.Add("Your friend's game can be this version or the classic 6.0.1.");
            d.Options.Add(("OK", null));
            box.Show(d);
        }

        internal void StopHosting()
        {
            if (link != null) { link.Send(new NetMsg { T = "bye" }); link.Dispose(); link = null; }
            try { listener?.Stop(); } catch (SocketException) { }
            listener = null;
            hosting = false;
            if (guestMate != null) Me?.Data.Party?.Remove(guestMate);
            guestMate = null; guestFallen = false;
            Voice.Spoken = null;
        }

        /// <summary>This computer's network addresses a friend could reach, home networks first.</summary>
        static List<string> LocalAddresses()
        {
            var home = new List<string>(); var other = new List<string>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        var b = ua.Address.GetAddressBytes();
                        bool lan = b[0] == 10 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] >= 16 && b[1] <= 31);
                        (lan ? home : other).Add(ua.Address.ToString());
                    }
                }
            }
            catch (System.Exception) { }
            return home.Concat(other).Distinct().ToList();
        }

        void HostNetUpdate(float dt)
        {
            while (listener != null && listener.Pending())
            {
                var c = listener.AcceptTcpClient();
                if (link == null) link = new NetLink(c);
                else Turnaway(new NetLink(c), "Someone has already joined this game.");
            }
            if (link == null) return;
            while (link != null && link.TryReceive(out var msg))
            {
                switch (msg.T)
                {
                    case "hello" when msg.Hello != null: GuestHello(msg.Hello); break;
                    case "cmd" when msg.Cmd != null && !Travelling && !IsDead: GuestAct(msg.Cmd); break;
                    case "bye": link.Dispose(); break;
                }
                if (link == null || link.Closed) break;
            }
            if (link == null) return;
            if (link.Closed)
            {
                if (guestMate != null) Say($"{guestMate.Name} has left the game.");
                if (guestMate != null) Me?.Data.Party?.Remove(guestMate);
                guestMate = null; guestFallen = false;
                link.Dispose(); link = null;
                return;
            }
            if (guestMate != null && Me != null)
            {
                if (!guestFallen && Me.Data.Party != null && !Me.Data.Party.Contains(guestMate))
                {
                    guestFallen = true;   // fell in battle (the companions' rules took them out of the party)
                    TellGuest("You have fallen! You get back up when the party reaches a new area or rests at an inn.");
                }
                UpdateGuestTile();
                if ((snapTimer -= dt) <= 0) { snapTimer = SnapRate; link.Send(new NetMsg { T = "snap", Snap = BuildSnapshot() }); }
            }
        }

        static void Turnaway(NetLink l, string why)
        {
            l.Send(new NetMsg { T = "reject", Text = why });
            Task.Delay(1500).ContinueWith(_ => l.Dispose());
        }

        void TellGuest(string text) => link?.Send(new NetMsg { T = "say", Text = text });

        void GuestHello(NetHello h)
        {
            var party = Me?.Data.Party;
            if (Me != null && party == null) party = Me.Data.Party = new List<Companion>();
            string why = h.Version != NetLink.Version ? "Your copy of OgreFalls is a different version from the host's."
                : guestMate != null ? "Someone has already joined this game."
                : Me == null || IsDead ? "The host isn't in a game right now."
                : party.Count >= Party.MaxSize ? "The host's party is full. They need to free a place (P) first."
                : null;
            if (why != null) { var l = link; link = null; Turnaway(l, why); return; }
            var c = Party.Make(h.Class, CleanName(h.Name), false);
            for (int i = 1; i < Me.Level; i++) Party.LevelUp(c);
            c.Hp = c.MaxHp;
            c.Remote = true;
            c.From = c.To = c.NetGoal = new Num.Vector2(pos.x, pos.y);
            guestMate = c;
            guestFallen = false;
            party.Add(c);
            guestTileX = c.X = tileX; guestTileZ = c.Z = tileZ;
            guestStateAt = time;
            link.Send(new NetMsg { T = "welcome", Text = c.Name });
            snapTimer = 0;
            Sounds.Play(Snd.Secret);
            Say($"{c.Title} has joined your party!");
        }

        static string CleanName(string s)
        {
            var name = new string((s ?? "").Where(ch => char.IsLetterOrDigit(ch) || ch == ' ' || ch == '-').ToArray()).Trim();
            if (name.Length > 14) name = name.Substring(0, 14);
            return name.Length == 0 ? "Ally" : name;
        }

        /// <summary>After you arrive somewhere new: the friend comes along beside you (and gets up again if they had fallen).</summary>
        void BringGuestAlong()
        {
            var g = guestMate;
            if (g == null || Me == null) return;
            if (guestFallen) { g.Hp = Mathf.Max(g.Hp, g.MaxHp / 2); guestFallen = false; Say($"{g.Name} is back on their feet."); }
            var party = Me.Data.Party ??= new List<Companion>();
            if (!party.Contains(g) && party.Count < Party.MaxSize) party.Add(g);
            g.From = g.To = g.NetGoal = new Num.Vector2(pos.x, pos.y);
            guestTileX = g.X = tileX; guestTileZ = g.Z = tileZ;
            guestWarp++;
        }

        static float[] A(Vector3 v) => new[] { v.x, v.y, v.z };
        static uint Pack(Color c) { Color32 k = c; return ((uint)k.r << 24) | ((uint)k.g << 16) | ((uint)k.b << 8) | k.a; }
        static Color Unpack(uint u) => new Color32((byte)(u >> 24), (byte)((u >> 16) & 255), (byte)((u >> 8) & 255), (byte)(u & 255));

        internal NetSnap BuildSnapshot()
        {
            var g = guestMate;
            var gp = g == null || guestFallen ? pos : new Vector2(g.To.X, g.To.Y);
            var dir = GameSpace.YawDir(yaw);
            if (jumpAt != hostJumpSeen && jumpAt > 0f) { hostJumpSeen = jumpAt; hostJumps++; }
            var s = new NetSnap
            {
                Seed = world.BuiltSeed, MapKey = map.Key, State = IsDead ? NetSnap.Dead : NetSnap.Playing,
                Flags = Me.Flags.ToList(), Tiles = new Dictionary<int, byte>(map.Delta.Tiles),
                Gold = Me.Gold, Potions = Me.Potions, Level = Me.Level, Xp = Me.Xp, XpNext = Me.XpNext,
                HostName = $"the {Me.Class}", HostSprite = Me.Class.ToString().ToLowerInvariant(), HostClass = Me.Class,
                HostX = pos.x, HostZ = pos.y, HostYaw = Mathf.Atan2(dir.x, dir.y), HostJumps = hostJumps, HostHp = Me.Hp, HostMaxHp = Me.MaxHp,
                YouFallen = guestFallen, Warp = guestWarp,
            };
            foreach (var c in Me.Data.Party ?? new List<Companion>())
            {
                var m = new NetMate { Name = c.Name, Class = c.Class, Hp = c.Hp, MaxHp = c.MaxHp, X = c.To.X, Z = c.To.Y, Atk = c.Attack, Def = c.Defense, Cooldown = c.Cooldown, Remote = c.Remote, Hurt = c.Hurt };
                var kit = new[] { c.Kit.Weapon, c.Kit.Armor, c.Kit.Shield };
                for (int i = 0; i < 3; i++) { m.GearNames[i] = kit[i]?.Name ?? ""; m.GearPower[i] = kit[i]?.Power ?? 0; }
                s.Party.Add(m);
            }
            const float Reach = 28f;
            bool Near(float x, float z) => Mathf.Max(Mathf.Abs(x - gp.x), Mathf.Abs(z - gp.y)) <= Reach;
            foreach (var e in map.Enemies)
            {
                if (!Near(e.To.X, e.To.Y)) continue;
                if (e.NetId == 0) e.NetId = ++nextNetId;
                s.Enemies.Add(new NetEnemy { Id = e.NetId, Key = e.Def.Key, Level = e.Level, X = e.To.X, Z = e.To.Y, Hp = e.Hp, MaxHp = e.MaxHp, Awake = e.Awake, Hurt = e.Hurt, Sink = e.Sink });
            }
            foreach (var it in map.Items) if (Near(it.X, it.Z)) s.Items.Add(new NetItem { Kind = it.Kind, X = it.X, Z = it.Z });
            foreach (var n in map.Npcs) s.Npcs.Add(new NetNpc { Name = n.Name, Sprite = n.Sprite, X = n.X, Z = n.Z });
            s.Floats.AddRange(pendingFloats); pendingFloats.Clear();
            s.Lines.AddRange(pendingLines); pendingLines.Clear();
            s.Speech.AddRange(pendingSpeech); pendingSpeech.Clear();
            return s;
        }
        int hostJumps; float hostJumpSeen = -10f;

        /// <summary>What the host is told goes to the friend too.</summary>
        void NoteForGuest(string text)
        {
            if (guestMate != null && !string.IsNullOrEmpty(text) && pendingLines.Count < 30) pendingLines.Add(new NetLine { Text = text, Color = 0xFFFFFFFF });
        }

        void NoteFloat(Vector3 p, string text, Color c)
        {
            if (guestMate != null && pendingFloats.Count < 40) pendingFloats.Add(new NetFloat { Pos = A(p), Text = text, Color = Pack(c) });
        }

        void GuestAct(NetCmd cmd)
        {
            var g = guestMate;
            if (g == null || guestFallen || !(Me.Data.Party?.Contains(g) ?? false)) return;
            switch (cmd.Kind)
            {
                case "state": GuestState(g, cmd); break;
                case "melee":
                    if (time < guestMeleeReady) return;
                    guestMeleeReady = time + MeleeCooldown * 0.9f;
                    life?.RemoteMelee(g, float.IsNaN(cmd.Yaw) || float.IsInfinity(cmd.Yaw) ? Vector2.up : new Vector2(Mathf.Sin(cmd.Yaw), Mathf.Cos(cmd.Yaw)));
                    break;
                case "shoot":
                    if (g.Class != PartyClass.Archer || time < guestShotReady) return;
                    guestShotReady = time + BowCooldown * 0.9f;
                    life?.RemoteShot(g, Aim(cmd), false);
                    break;
                case "ability": GuestAbility(g, cmd); break;
                case "potion":
                    if (Me.Potions <= 0) { TellGuest("The party has no healing potions."); return; }
                    if (g.Hp >= g.MaxHp) { TellGuest("You are already at full health."); return; }
                    Me.Potions--;
                    int h = Mathf.Min(g.MaxHp - g.Hp, 20 + Me.Level * 3);
                    g.Hp += h;
                    Sounds.Play(Snd.Potion);
                    life?.FloatOver(g, "+" + h, new Color(0.5f, 0.95f, 0.5f));
                    Say($"{g.Name} drinks a potion from the party's pack (+{h}).");
                    break;
                case "use": GuestUse(g, cmd.TileX, cmd.TileZ); break;
                case "talk": GuestTalk(cmd.Npc, cmd.Name); break;
                case "buy": TellGuest("The party leader does the buying in this version: ask them to pick it up for you."); break;
            }
        }

        static Vector3 Aim(NetCmd cmd) => cmd.Aim != null && cmd.Aim.Length == 3 ? new Vector3(cmd.Aim[0], cmd.Aim[1], cmd.Aim[2]) : Vector3.zero;

        void GuestState(Companion g, NetCmd cmd)
        {
            if (cmd.Warp != guestWarp) return;   // still catching up with the last time we moved them
            var to = new Vector2(cmd.X, cmd.Z);
            float elapsed = Mathf.Min(1f, time - guestStateAt);
            guestStateAt = time;
            float allowed = WalkSpeed * 1.6f * elapsed + 0.6f;
            bool ok = !float.IsNaN(to.x) && !float.IsNaN(to.y) && Vector2.Distance(to, new Vector2(g.To.X, g.To.Y)) <= allowed && !HitsWall(to, BodyRadius * 0.8f);
            if (!ok) { guestWarp++; return; }   // they snap back to where we have them
            g.From = g.To;
            g.To = g.NetGoal = new Num.Vector2(to.x, to.y);
            if (!float.IsNaN(cmd.Yaw)) g.NetYaw = cmd.Yaw;
            if (cmd.Jumps != g.NetJumps) { g.NetJumps = cmd.Jumps; g.NetJumpAt = time; }
            g.X = Mathf.RoundToInt(to.x); g.Z = Mathf.RoundToInt(to.y);
        }

        /// <summary>On the host: the friend stepping onto a square picks up what lies there, for the party.</summary>
        void UpdateGuestTile()
        {
            var g = guestMate;
            if (g == null || guestFallen || life == null) return;
            if (g.X == guestTileX && g.Z == guestTileZ) return;
            guestTileX = g.X; guestTileZ = g.Z;
            if (map.Items.Exists(i => i.X == g.X && i.Z == g.Z)) life.PickUp(g.X, g.Z);
        }

        void GuestUse(Companion g, int x, int z)
        {
            if (Vector2.Distance(new Vector2(x, z), new Vector2(g.To.X, g.To.Y)) > 1.6f) return;
            var t = map.Get(x, z);
            if (t != Tile.Door && t != Tile.Secret) return;
            map.Change(x, z, t == Tile.Door ? Tile.DoorOpen : map.Style == MapStyle.Dungeon ? Tile.DungeonFloor : Tile.CaveFloor);
            world.TileChanged(x, z);
            mapView.TileChanged(map, x, z);
            Sounds.Play(t == Tile.Door ? Snd.Door : Snd.Secret);
            Say(t == Tile.Door ? $"{g.Name} pushes the door open." : $"{g.Name} finds a hidden room behind a cracked wall!");
        }

        void GuestAbility(Companion g, NetCmd cmd)
        {
            switch (g.Class)
            {
                case PartyClass.Archer:
                    if (time < guestShotReady) return;
                    guestShotReady = time + BowCooldown * 0.9f;
                    life?.RemoteShot(g, Aim(cmd), false);
                    return;
                case PartyClass.Mage:
                    if (time < g.BoltReadyAt) return;
                    g.BoltReadyAt = time + FireboltCooldown;
                    life?.RemoteShot(g, Aim(cmd), true);
                    return;
                case PartyClass.Cleric:
                    if (g.Cooldown > 0) { TellGuest($"Heal will be ready in {g.Cooldown} s."); return; }
                    int healed = life?.RemoteHeal(g, pos) ?? 0;
                    if (healed == 0) { TellGuest("No one nearby needs healing."); return; }
                    g.Cooldown = 6;
                    Sounds.Play(Snd.Secret);
                    Say($"{g.Name} calls down healing light on {healed} of the party.");
                    return;
                default:
                    TellGuest("Warriors have no spells. Left click to swing at a foe.");
                    return;
            }
        }

        void GuestTalk(int index, string name)
        {
            var n = index >= 0 && index < map.Npcs.Count && map.Npcs[index].Name == name ? map.Npcs[index] : map.Npcs.Find(o => o.Name == name);
            if (n == null) return;
            TellGuest(n.Role == NpcRole.Villager && n.Town != null ? $"{n.Name}: \"{quests.VillagerLine(n)}\"" : Inhabitants.Talk(n, map));
        }

        /// <summary>Once a second on the host: the friend's Heal comes back.</summary>
        void GuestSecond() { if (guestMate != null && guestMate.Cooldown > 0) guestMate.Cooldown--; }

        // ================================================================== joining (the friend's side)

        void JoinPrompt()
        {
            Prompt("Join a friend's game", $"Type the host's address (for example 192.168.1.20). Port {NetLink.Port} is used unless you add :port.", settings.LastHost, 60, addr =>
            {
                if (addr == "") { TitleScreen(); return; }
                Prompt("Your name", "What should the party call you?", settings.LastName != "" ? settings.LastName : Me != null && !string.IsNullOrEmpty(Me.Data.Name) ? Me.Data.Name : "Ally", 14, name => ChooseJoinClass(addr, CleanName(name)));
            });
        }

        void ChooseJoinClass(string addr, string name)
        {
            var d = new Dialog { Title = $"Join as {name}: choose your class", Pauses = true };
            foreach (PartyClass c in System.Enum.GetValues(typeof(PartyClass)))
            {
                var cls = c;
                d.Options.Add((c.ToString(), () => Connect(addr, name, cls)));
            }
            d.Options.Add(("Cancel", TitleScreen));
            box.Show(d);
        }

        internal void Connect(string addr, string name, PartyClass cls)
        {
            settings.LastHost = addr; settings.LastName = name;
            Storage.SaveSettings(settings);
            string host = addr; int port = NetLink.Port;
            int colon = addr.LastIndexOf(':');
            if (colon > 0 && addr.IndexOf(':') == colon && int.TryParse(addr.Substring(colon + 1), out int p)) { host = addr.Substring(0, colon); port = p; }
            connecting = new TcpClient();
            connectTask = connecting.ConnectAsync(host, port);
            connectStarted = Time.unscaledTime;
            joinHello = new NetHello { Version = NetLink.Version, Name = name, Class = cls };
            box.Show(new Dialog { Title = "Joining", Pauses = true, Lines = { $"Connecting to {addr}..." }, Options = { ("Cancel", CancelJoin) } });
        }

        void CancelJoin() { NetShutdown(); TitleScreen(); }

        void JoinFailed(string why)
        {
            NetShutdown();
            box.Show(new Dialog { Title = "Could not join", Pauses = true, Lines = { why }, Options = { ("OK", TitleScreen) } });
        }

        /// <summary>Closes any connection (leaving a game, going to the title, quitting).</summary>
        internal void NetShutdown()
        {
            if (hosting) StopHosting();
            if (link != null) { link.Send(new NetMsg { T = "bye" }); link.Dispose(); link = null; }
            try { connecting?.Close(); } catch (SocketException) { }
            connecting = null; connectTask = null;
            if (guest) { guest = false; Storage.Off = storageWasOff; }
            joined = false; worldFromHost = false; guestPlaced = false; pendingSnap = null;
        }

        void GuestNetUpdate()
        {
            if (connectTask != null)
            {
                if (!connectTask.IsCompleted)
                {
                    if (Time.unscaledTime - connectStarted > 10f) JoinFailed("No answer from that address. Check it, and that the host chose \"Host co-op\" in their pause menu.");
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
                guest = true;
                storageWasOff = Storage.Off;
                Storage.Off = true;   // the host's game is the one that's saved; yours is left alone
                link.Send(new NetMsg { T = "hello", Hello = joinHello });
                box.Show(new Dialog { Title = "Joining", Pauses = true, Lines = { "Connected. Waiting for the host..." }, Options = { ("Cancel", CancelJoin) } });
            }
            if (link == null || !guest) return;
            while (link != null && link.TryReceive(out var msg))
            {
                switch (msg.T)
                {
                    case "welcome": joined = true; break;
                    case "reject": JoinFailed(msg.Text ?? "The host turned you away."); return;
                    case "say" when msg.Text != null:
                        Say(msg.Text);
                        if (talkingTo != null) SpeakQuoted(new[] { msg.Text });
                        break;
                    case "shop" when msg.Shop != null && joined: GuestShop(msg.Shop); break;
                    case "snap" when msg.Snap != null && joined: pendingSnap = msg.Snap; break;
                    case "bye": LeftByHost("The host has ended the game."); return;
                }
            }
            if (link != null && link.Closed) { LeftByHost("The connection to the host was lost."); return; }
            if (pendingSnap != null) ApplySnapshot();
        }

        void LeftByHost(string why)
        {
            bool was = joined;
            NetShutdown();
            if (was && Storage.HasSave) LoadLastSave();   // back to your own adventure
            box.Show(new Dialog { Title = was ? "Co-op ended" : "Could not join", Pauses = true, Lines = { why }, Options = { ("OK", was && Storage.HasSave ? (System.Action)null : TitleScreen) } });
        }

        void LeaveGame()
        {
            NetShutdown();
            if (Storage.HasSave) LoadLastSave(); else TitleScreen();
        }

        /// <summary>A raylib host's shop, opened for you: pick something and the host sells it to you.</summary>
        void GuestShop(NetShop s)
        {
            var d = new Dialog { Title = s.Title, Pauses = true };
            if (!string.IsNullOrEmpty(s.Greeting)) d.Lines.Add(s.Greeting);
            if (!string.IsNullOrEmpty(s.Note)) d.Lines.Add(s.Note);
            d.Lines.Add($"The party has {s.Gold} gold.");
            foreach (var w in s.Items)
            {
                var ware = w;
                d.Options.Add(($"{w.Name} ({w.Price}g){(string.IsNullOrEmpty(w.Desc) ? "" : "  " + w.Desc)}", () => GuestSend(new NetCmd { Kind = "buy", Npc = s.Npc, Item = ware.Index, Name = talkingTo?.Name ?? "" })));
            }
            d.Options.Add(("Leave", null));
            box.Show(d);
        }

        /// <summary>Takes in the host's world (once your copy of it is built from the same seed).</summary>
        void ApplySnapshot()
        {
            var s = pendingSnap;
            if (!worldFromHost || world.BuiltSeed != s.Seed)
            {
                defaultClass = joinHello.Class;
                worldFromHost = true;
                guestPlaced = false;
                box.Close();
                world.Build(s.Seed, true);   // Spawn runs next frame: a fresh you of your class, in the host's world
                return;
            }
            if (builtSeen != world.BuildCount || Me == null) return;
            pendingSnap = null;
            if (box.Open != null && box.Open.Title == "Joining") box.Close();

            // The party: yours is the Remote one; the leader walks as a companion here.
            NetMate mine = s.Party.FirstOrDefault(m => m.Remote);
            var fresh = new List<Companion>();
            foreach (var m in s.Party)
            {
                if (m == mine) continue;
                var at = new Num.Vector2(m.X, m.Z);
                var c = guestParty.FirstOrDefault(o => o != leader && o.Name == m.Name && o.Class == m.Class && !fresh.Contains(o))
                        ?? new Companion { Name = m.Name, Class = m.Class, From = at, To = at };
                c.NetGoal = at; c.Hp = m.Hp; c.MaxHp = m.MaxHp; c.Atk = m.Atk; c.Def = m.Def; c.Cooldown = m.Cooldown; c.Remote = false;
                if (m.Hurt > c.Hurt + 0.05f) c.Hurt = m.Hurt;
                fresh.Add(c);
            }
            var hostAt = new Num.Vector2(s.HostX, s.HostZ);
            if (leader == null || leader.Class != s.HostClass) leader = new Companion { Name = "Leader", Class = s.HostClass, From = hostAt, To = hostAt };
            leader.NetGoal = hostAt;
            leader.Hp = Mathf.Max(1, s.HostHp); leader.MaxHp = Mathf.Max(1, s.HostMaxHp);
            fresh.Insert(0, leader);
            guestParty.Clear(); guestParty.AddRange(fresh);
            Me.Data.Party = guestParty;

            bool newMap = !guestPlaced || map == null || map.Key != s.MapKey || life == null || !life.Puppet;
            if (newMap)
            {
                if (!world.Maps.TryGet(s.MapKey, out var m)) return;
                m.Enemies.Clear();
                var at = mine != null ? new Vector2(mine.X, mine.Z) : new Vector2(s.HostX, s.HostZ);
                Arrive(m, at, 0);
                life.Puppet = true;
                guestPlaced = true;
                foreach (var c in guestParty) c.From = c.To = c.NetGoal;
                myWarp = s.Warp;
            }

            foreach (var kv in s.Tiles)
            {
                if (kv.Key < 0 || kv.Key >= map.W * map.H) continue;
                int x = kv.Key % map.W, z = kv.Key / map.W;
                if (map.Get(x, z) == (Tile)kv.Value) continue;
                map.Change(x, z, (Tile)kv.Value);
                world.TileChanged(x, z);
                mapView.TileChanged(map, x, z);
            }
            Me.Flags.Clear(); Me.Flags.UnionWith(s.Flags);

            // Your own health, and the party's purse.
            int before = Me.Hp;
            Me.Gold = s.Gold; Me.Potions = s.Potions; Me.Level = s.Level; Me.Xp = s.Xp; Me.XpNext = s.XpNext;
            meFallen = s.YouFallen || mine == null;
            if (mine != null) { Me.MaxHp = Mathf.Max(1, mine.MaxHp); Me.Hp = Mathf.Clamp(mine.Hp, 1, Me.MaxHp); Me.BaseAtk = mine.Atk; Me.BaseDef = mine.Def; }
            if (meFallen) pos = new Vector2(s.HostX, s.HostZ);   // you watch from beside the leader until you're back up
            else if (!newMap && s.Warp != myWarp && mine != null) { myWarp = s.Warp; pos = lastPos = new Vector2(mine.X, mine.Z); tileX = Mathf.RoundToInt(pos.x); tileZ = Mathf.RoundToInt(pos.y); }
            if (!newMap && Me.Hp < before && life != null) life.NoteYouHurt();

            if (s.State == NetSnap.Dead && !hostDeadSeen) Say("The leader has fallen! Wait for them to wake at their last inn.");
            hostDeadSeen = s.State == NetSnap.Dead;

            life.NetFoes(s.Enemies, pos);
            life.NetItems(s.Items, pos, 28f);
            foreach (var f in s.Floats) if (f.Pos != null && f.Pos.Length == 3) life.NetFloat(new Vector3(f.Pos[0], f.Pos[1], f.Pos[2]), f.Text, Unpack(f.Color));
            foreach (var l in s.Lines) Say(l.Text);
            foreach (var snd in s.Sounds) Sounds.Play(snd.Id, snd.Volume);
            foreach (var line in s.Speech) Voice.Speak(line.Text, line.Who, line.Volume, line.Important);
            snapsTaken++;
        }
        internal int snapsTaken;
        bool guestPlaced;

        /// <summary>The friend's own frame: what the keys and buttons do (the host decides what they hit).</summary>
        void GuestKeys(Keyboard kb, Mouse mouse, Gamepad pad)
        {
            if (meFallen) return;
            bool use = (keys.Pressed(kb, KeyAction.Use)) || PadPressed(pad, PadAction.Use);
            if (use) GuestUseInFront();
            bool attack = (mouse != null && mouse.leftButton.wasPressedThisFrame && !cursorFree && !mouse.rightButton.isPressed) || PadPressed(pad, PadAction.Attack);
            if (attack) GuestMelee();
            if ((keys.Pressed(kb, KeyAction.Potion)) || PadPressed(pad, PadAction.Potion)) GuestSend(new NetCmd { Kind = "potion" });
            if ((keys.Pressed(kb, KeyAction.Arrow)) || PadPressed(pad, PadAction.Arrow)) GuestShootCmd("shoot");
            if ((keys.Pressed(kb, KeyAction.Ability)) || PadPressed(pad, PadAction.Skill)) GuestShootCmd("ability");
            if (keys.Pressed(kb, KeyAction.Party)) trade.PartyMenu();
            if ((keys.Pressed(kb, KeyAction.Map)) || PadPressed(pad, PadAction.Map)) mapView.Cycle();
            if (kb != null && (keys.Pressed(kb, KeyAction.Elixir) || keys.Pressed(kb, KeyAction.FireScroll) || keys.Pressed(kb, KeyAction.ThunderScroll) || keys.Pressed(kb, KeyAction.FrostScroll)
                               || keys.Pressed(kb, KeyAction.Recall) || keys.Pressed(kb, KeyAction.Bag) || keys.Pressed(kb, KeyAction.Stats) || keys.Pressed(kb, KeyAction.Eat)))
                Say("Scrolls, elixirs, food and the bag are carried by the party leader.");
        }

        internal void GuestMelee()
        {
            if (time < guestSwingReady) return;
            guestSwingReady = time + MeleeCooldown;
            swingAt = time;
            Sounds.Play(Sounds.Swing(Me.Class), 0.8f, 0.1f);
            var d = GameSpace.YawDir(yaw);
            GuestSend(new NetCmd { Kind = "melee", Yaw = Mathf.Atan2(d.x, d.y) });
        }

        void GuestSendState()
        {
            if (link == null || meFallen || !joined || time < stateSendAt || Me == null || !worldFromHost || builtSeen != world.BuildCount) return;
            stateSendAt = time + StateRate;
            if (jumpAt != lastJumpAt && jumpAt > 0f) { lastJumpAt = jumpAt; myJumps++; }
            var d = GameSpace.YawDir(yaw);
            link.Send(new NetMsg { T = "cmd", Cmd = new NetCmd { Kind = "state", X = pos.x, Z = pos.y, Yaw = Mathf.Atan2(d.x, d.y), Jumps = myJumps, Warp = myWarp } });
        }

        void GuestSend(NetCmd cmd)
        {
            if (link == null || meFallen) return;
            link.Send(new NetMsg { T = "cmd", Cmd = cmd });
        }

        /// <summary>An arrow or your class skill, aimed where you look (game x, height, game z).</summary>
        void GuestShootCmd(string kind)
        {
            if (life == null) return;
            if (kind == "shoot" && Me.Class != PartyClass.Archer) { Say("Only archers carry a bow."); return; }
            if (time < guestShotLocal) return;
            guestShotLocal = time + 0.3f;
            swingAt = time;
            var eye = ShooterPos();
            var dir = Crosshair() - eye;
            GuestSend(new NetCmd { Kind = kind, Eye = new[] { eye.x, eye.y, -eye.z }, Aim = new[] { dir.x, dir.y, -dir.z } });
        }

        /// <summary>E as a friend: talk to the person beside you, or open the door you face.</summary>
        void GuestUseInFront()
        {
            var who = life?.PersonNear(pos, 1.6f);
            if (who != null)
            {
                StartTalk(who);
                talkStarted = time;
                GuestSend(new NetCmd { Kind = "talk", Npc = map.Npcs.IndexOf(who), Name = who.Name });
                return;
            }
            var f = GameSpace.YawDir(yaw);
            for (float d = 0.5f; d <= 1.2f; d += 0.1f)
            {
                var p = pos + f * d;
                int x = Mathf.RoundToInt(p.x), z = Mathf.RoundToInt(p.y);
                if (x == tileX && z == tileZ) continue;
                var t = map.Get(x, z);
                if (t == Tile.Door || t == Tile.Secret) { GuestSend(new NetCmd { Kind = "use", TileX = x, TileZ = z }); return; }
                if (!map.Walkable(x, z)) return;
            }
        }

        void GuestPauseMenu()
        {
            var d = new Dialog { Title = "Co-op" };
            d.Lines.Add($"You are playing in {leader?.Name ?? "your friend"}'s party. Their game is the one that is saved; the game keeps running while this menu is open.");
            d.Lines.Add($"{keys.Name(KeyAction.Forward)}{keys.Name(KeyAction.StepLeft)}{keys.Name(KeyAction.Back)}{keys.Name(KeyAction.StepRight)} move, mouse look, left click attack, {keys.Name(KeyAction.Ability)} class skill, {keys.Name(KeyAction.Arrow)} arrow, {keys.Name(KeyAction.Potion)} party potion, {keys.Name(KeyAction.Use)} talk or open doors.");
            d.Options.Add(("Resume", null));
            d.Options.Add(($"Display: {DisplayModeName} (F11 to switch)", () => { ToggleFullscreen(); GuestPauseMenu(); }));
            d.Options.Add(("Keyboard keys", () => KeysPage()));
            d.Options.Add(("Controller buttons", () => ControllerPage()));
            d.Options.Add(("Leave the game", LeaveGame));
            box.Show(d);
        }

        /// <summary>Every frame: the network, either side.</summary>
        void NetUpdate(float dt)
        {
            NetArgs();
            if (hosting) HostNetUpdate(dt);
            if (guest || connectTask != null) GuestNetUpdate();
            if (guest) GuestSendState();
        }

        void OnApplicationQuit() => NetShutdown();

        // ------------------------------------------------------------------ the command line

        /// <summary><c>-host</c> starts hosting once you're in the world; <c>-join address [name] [class]</c> joins a game.</summary>
        void NetArgs()
        {
            if (netArgsDone || Me == null) return;
            netArgsDone = true;
            var a = System.Environment.GetCommandLineArgs();
            bool check = a.Contains("-coopshot");
            if (check) Storage.Off = true;   // a check run: nothing of yours is written, not even what you joined with last
            int h = System.Array.IndexOf(a, "-host"), j = System.Array.IndexOf(a, "-join");
            if (h >= 0) { titleShown = true; box.Close(); 
                var pty = Me.Data.Party;
                if (check && pty != null && pty.Count >= Party.MaxSize) pty.RemoveAt(pty.Count - 1);   // room for the friend (not saved)
                StartHosting(quiet: true);
            }
            if (j >= 0 && j + 1 < a.Length)
            {
                titleShown = true;
                string name = j + 2 < a.Length && !a[j + 2].StartsWith("-") ? CleanName(a[j + 2]) : "Ally";
                var cls = j + 3 < a.Length && System.Enum.TryParse(a[j + 3], true, out PartyClass c) ? c : PartyClass.Archer;
                Connect(a[j + 1], name, cls);
            }
        }
        bool netArgsDone;

        // ------------------------------------------------------------------ typing an address or a name

        string promptTitle, promptHint, promptText;
        int promptMax;
        System.Action<string> promptDone;
        bool promptFocused;
        GUIStyle promptStyle, promptField;

        void Prompt(string title, string hint, string text, int max, System.Action<string> done)
        {
            box.Close();
            promptTitle = title; promptHint = hint; promptText = text ?? ""; promptMax = max; promptDone = done; promptFocused = false;
        }

        bool Prompting => promptDone != null;

        void DrawPrompt()
        {
            if (!Prompting) return;
            int fs = Mathf.Max(14, Screen.height / 42);
            promptStyle ??= new GUIStyle(GUI.skin.label) { wordWrap = true };
            promptField ??= new GUIStyle(GUI.skin.textField);
            promptStyle.fontSize = fs; promptField.fontSize = fs;
            float w = Mathf.Min(Screen.width * 0.8f, fs * 36f), h = fs * 9f;
            var r = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
            GUI.color = new Color(0.07f, 0.05f, 0.04f, 0.94f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
            promptStyle.normal.textColor = new Color(1f, 0.85f, 0.45f);
            GUI.Label(new Rect(r.x + fs, r.y + fs * 0.6f, w - fs * 2, fs * 1.6f), promptTitle, promptStyle);
            promptStyle.normal.textColor = new Color(0.93f, 0.9f, 0.82f);
            GUI.Label(new Rect(r.x + fs, r.y + fs * 2.2f, w - fs * 2, fs * 2.6f), promptHint, promptStyle);
            var e = Event.current;
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)) { e.Use(); FinishPrompt(true); return; }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { e.Use(); FinishPrompt(false); return; }
            GUI.SetNextControlName("prompt");
            promptText = GUI.TextField(new Rect(r.x + fs, r.y + fs * 5f, w - fs * 2, fs * 1.8f), promptText, promptMax, promptField);
            if (!promptFocused) { GUI.FocusControl("prompt"); promptFocused = true; }
            if (GUI.Button(new Rect(r.x + w - fs * 13f, r.y + h - fs * 2.2f, fs * 6f, fs * 1.7f), "OK")) FinishPrompt(true);
            if (GUI.Button(new Rect(r.x + w - fs * 6.6f, r.y + h - fs * 2.2f, fs * 5.6f, fs * 1.7f), "Cancel")) FinishPrompt(false);
        }

        void FinishPrompt(bool ok)
        {
            var done = promptDone;
            string text = (promptText ?? "").Trim();
            promptDone = null;
            if (ok) done(text); else TitleScreen();
        }
    }
}
