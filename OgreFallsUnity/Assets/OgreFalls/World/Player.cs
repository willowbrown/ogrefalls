using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OgreFalls.World
{
    /// <summary>
    /// You, walking the outdoor world: ported from the raylib game (Realtime.cs, GameAim.cs, GameMouse.cs, GamePad.cs)
    /// with the same speeds, collision, jump and third-person camera. Positions and angles are kept in the game's own
    /// coordinates (see GameSpace) so the numbers match the raylib game and its saves; only drawing converts.
    ///
    /// Keys: WASD or the arrow keys walk (A/D step sideways, Left/Right turn), the mouse looks, Space jumps, the wheel
    /// zooms, both mouse buttons walk forward, Page Up / Page Down look up and down and Home looks ahead, Tab (or Esc)
    /// frees the mouse pointer (then hold the right button to look). A controller: left stick walks, right stick looks,
    /// L3 auto-runs, R3 steps the zoom (or hold it and push the right stick). F1 switches to the free camera, F12 saves
    /// a screenshot.
    /// </summary>
    public sealed partial class Player : MonoBehaviour
    {
        public WorldBuilder world;
        public Camera cam;
        [Tooltip("The four classes' models, in PartyClass order: warrior, archer, cleric, mage.")]
        public CharacterModel[] classModels = new CharacterModel[4];
        [Tooltip("The class shown when there's no saved game.")]
        public PartyClass defaultClass = PartyClass.Warrior;

        // As in the raylib game (Realtime.cs, GameAim.cs, GameMouse.cs, GamePad.cs).
        const float WalkSpeed = 3.3f, TurnSpeed = 150f, BodyRadius = 0.27f;
        const float JumpSpeed = 3.4f, JumpGravity = 15f, JumpAir = 2 * JumpSpeed / JumpGravity;
        const float MaxPitch = 55f, PitchKeySpeed = 70f, MouseLookSpeed = 0.22f;
        const float StickDead = 0.2f, PadLookYaw = 170f, PadLookPitch = 100f;
        const float FigureHeight = 0.84f;
        static readonly float[] ZoomSteps = { 0.6f, 1.4f, 2.3f, 3.4f, 5f };

        GameMap map;
        MapShape shape;
        int builtSeen = -1;
        Inhabitants life;              // the people, things and creatures of the map you are on
        internal Inhabitants Life => life;
        System.Action travel;           // a trip to another map, made while the screen is black
        float fade;                     // 0 clear .. 1 black
        bool fadingOut;
        Vector2 pos, lastPos;           // game coordinates (the raylib posTo)
        float yaw, yawTarget, pitch, pitchTarget, camDist = 2.3f;
        float time, jumpAt = -10f, footY;
        bool autoRun, autoRunPad, cursorFree, cursorLocked, skipDelta, flying, zoomHeld, zoomStickUsed;
        int tileX, tileZ;
        PartyClass cls;
        CharacterFigure figure;
        FlyCamera fly;
        string message = "";
        float messageUntil, waterMsgAt, hintUntil;
        float swingAt = -10f, attackReady, slainAt = -10f;
        Settings settings = new Settings();
        float stepSound;
        float secondTick;
        const float MeleeCooldown = 0.6f;

        /// <summary>You in a fight: health, level, gold and potions (read from your save; nothing is written back yet).</summary>
        internal Fighter Me { get; private set; }
        public bool IsDead => Me != null && Me.Dead;
        readonly DialogBox box = new DialogBox();
        Trade trade;
        Voyages sea;
        Questbook quests;
        /// <summary>The menu on screen (the inn, a shop, the bag), or null.</summary>
        internal Dialog OpenDialog => box.Open;
        internal Questbook Quests => quests;
        internal Texture2D MapPicture => mapView.Picture(map);
        internal void Hire(Npc n) => trade.Hire(n);
        internal Trade Trades => trade;
        internal void ChooseOption(int i) => box.Choose(i);
        internal void StopTravel() { travel = null; fade = 0f; fadingOut = false; }

        public Vector2 GamePosition => pos;
        public float Yaw => yaw;
        /// <summary>The key of the map you're on ("world", "place3", "place3/b1", "place5/L2").</summary>
        public string MapKey => map != null ? map.Key : "";
        public bool Travelling => travel != null || fade > 0f;

        void Start()
        {
            var startArgs = System.Environment.GetCommandLineArgs();
            if (System.Array.IndexOf(startArgs, "-autoshot") >= 0 || System.Array.IndexOf(startArgs, "-coopshot") >= 0) Storage.Off = true;   // check runs write nothing of yours
            if (world == null) world = FindAnyObjectByType<WorldBuilder>();
            if (cam == null) cam = Camera.main;
            settings = Storage.LoadSettings();
            Voice.Off = Application.isBatchMode;
            if (!Application.isBatchMode) Sounds.Start(settings.Sound, settings.Volume);
            StartDisplay();
            if (cam != null)
            {
                fly = cam.GetComponent<FlyCamera>();
                if (fly != null) fly.enabled = false;
            }
        }

        void OnDisable() => SetCursor(false);

        void OnDestroy() { figure?.Destroy(); life?.Destroy(); }

        // ------------------------------------------------------------------ arriving

        /// <summary>
        /// Puts you in a newly built world where your save says you are (any map: the world, a town, a building, a
        /// cave or dungeon level) if it is this world, or else in your home town. The save is only read.
        /// </summary>
        void Spawn()
        {
            builtSeen = world.BuildCount;
            travel = null;
            fade = 0f;
            SaveData save = world.Maps.Save;
            cls = save != null ? save.PlayerClass : defaultClass;
            Me = save != null ? Fighter.From(save) : Fighter.New(cls, world.BuiltSeed);
            if (save == null && !string.IsNullOrEmpty(newName)) Me.Data.Name = newName;   // a new adventure: the name you gave
            newName = null;
            world.Maps.Adopt(Me.Data);
            world.Maps.LiveFlags = Me.Flags;
            trade = new Trade(Me, () => map, Say, box.Show, SaveGame);
            trade.Use = UseFromBag;
            sea = new Voyages(Me, world.Map, Say, box.Show, Land);
            quests = new Questbook(Me, world.Map, () => map, Say, box.Show) { YouX = () => tileX };
            trade.Quests = quests;
            trade.Hired = n => life?.RemovePerson(n);
            box.Close();
            slainAt = -10f;

            figure?.Destroy();
            figure = MakeFigure(cls);
            figure.Root.transform.SetParent(transform, false);
            hintUntil = time + 14f;

            if (save != null && world.Maps.TryGet(save.MapKey, out var m) && m.Walkable(save.X, save.Z))
                Arrive(m, new Vector2(save.X, save.Z), save.Dir);
            else if (save != null && PlaceOf(save.MapKey) is Place p)
                Arrive(world.Map, new Vector2(p.X, p.Z), GameMaps.OpenDir(world.Map, p.X, p.Z));
            else if (world.Map.Places.Find(p => p.IsHome) is Place home && world.Maps.TryGet(home.Key, out var town))
            {
                // A new adventure starts inside your home town, just in from its gate (as the raylib game does), facing the square.
                Arrive(town, new Vector2(town.StartX, town.StartZ), 0);
                if (string.IsNullOrEmpty(Me.Data.RecallKey)) { Me.Data.RecallKey = town.Key; Me.Data.RecallX = town.StartX; Me.Data.RecallZ = town.StartZ; }   // the Scroll of Return knows the way home
                var middle = new Vector2(town.W / 2f, town.H / 2f) - pos;
                if (middle.sqrMagnitude > 0.01f) yaw = yawTarget = GameSpace.YawOf(middle);
                if (!string.IsNullOrEmpty(Me.Data.Name)) Say($"{Me.Data.Name} the {cls} sets out from {town.Name}.");
            }
            else
            {
                Arrive(world.Map, world.StartTile, 0);
                yaw = yawTarget = world.StartYaw;
            }
        }

        /// <summary>The place a save's map key is in or under ("place3", or a building or level inside it).</summary>
        Place PlaceOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            Place best = null;
            foreach (var p in world.Map.Places)
            {
                string k = p.Key;
                if (!key.StartsWith(k) || (key.Length > k.Length && char.IsDigit(key[k.Length]))) continue;
                if (best == null || k.Length > best.Key.Length) best = p;
            }
            return best;
        }

        /// <summary>Shows a map and stands you on a square of it, facing a direction (0 north .. 3 west).</summary>
        void Arrive(GameMap m, Vector2 at, int dir)
        {
            world.Show(m);
            map = m;
            shape = world.CurrentShape;
            pos = lastPos = at;
            yaw = yawTarget = dir * 90f;
            Sounds.SetOutdoor(m.Style is MapStyle.Outdoor or MapStyle.Interior);
            pitch = pitchTarget = 0f;
            tileX = Mathf.RoundToInt(pos.x); tileZ = Mathf.RoundToInt(pos.y);   // the square you arrive on doesn't trigger
            footY = shape.WalkHeight(pos.x, pos.y);
            jumpAt = -10f;
            if (m.Style != MapStyle.Outdoor) camDist = Mathf.Min(camDist, 1.4f);
            life?.Destroy();
            life = new Inhabitants(world, m, shape, Say);
            life.Me = Me;
            life.Slain = Slain;
            life.Killed = quests.Killed;
            life.Hunted = quests.Hunted;
            Me.Data.Party ??= new System.Collections.Generic.List<Companion>();
            life.Party = Me.Data.Party;
            life.ShowDialog = box.Show;
            life.SaveNow = SaveGame;
            life.Won = WonScreen;
            life.Shove = by => { pos = Slide(pos, by, b => HitsWall(b, BodyRadius)); };
            if (hosting) { life.Floated = NoteFloat; BringGuestAlong(); }
            if (guest) life.Puppet = true;
            Explore();
            Say(m.Key == "world" ? "" : m.Name + ".");
        }

        readonly MapView mapView = new MapView();
        int SightBonus => (Me.HasLantern ? 2 : 0) + (Me.Class == PartyClass.Archer ? 1 : 0);
        void Explore() => mapView.Explore(map, tileX, tileZ, SightBonus);

        // ------------------------------------------------------------------ going places (Game.cs in the raylib game)

        /// <summary>Starts a trip: the screen fades to black, you're moved, and it fades back.</summary>
        void Go(System.Action trip)
        {
            if (travel != null) return;
            travel = trip;
            fadingOut = true;
        }

        void UpdateFade(float dt)
        {
            if (fadingOut)
            {
                fade = Mathf.Min(1f, fade + dt / 0.25f);
                if (fade < 1f) return;
                var trip = travel;
                fadingOut = false;
                try { trip?.Invoke(); }
                catch (System.Exception e) { Debug.LogException(e); Say("You can't go that way."); }
                travel = null;
            }
            else if (fade > 0f) fade = Mathf.Max(0f, fade - dt / 0.35f);
        }

        /// <summary>For tests: goes straight to a map of this world, as if you'd walked in.</summary>
        public bool TravelTo(string key)
        {
            if (!world.Maps.TryGet(key, out var m)) return false;
            travel = null; fade = 0f; fadingOut = false;
            if (m.Style == MapStyle.Outdoor && m.Key != "world") Arrive(m, new Vector2(m.StartX, m.StartZ), 0);
            else if (m.Style == MapStyle.Interior) Arrive(m, new Vector2(m.StartX, m.StartZ), 0);
            else if (m.Key == "world") Arrive(m, world.StartTile, 0);
            else Arrive(m, new Vector2(m.UpX, m.UpZ), GameMaps.OpenDir(m, m.UpX, m.UpZ));
            return true;
        }

        /// <summary>For tests: stands you on a square of the map you're on, facing a direction (0 north .. 3 west).</summary>
        public void StandAt(int x, int z, int dir) => Arrive(map, new Vector2(x, z), dir);

        Place Here => map.Place;

        void EnterPlace(Place p)
        {
            if (sea.Sealed(p)) return;   // Mount Kharun, until you hold the Ember Keys
            if (quests.FallsSealed(p)) return;   // Ogre Falls, until every task in the old lands is done
            if (p.Kind == PlaceKind.Town)
            {
                trade.ForgetHaggling();
                var town = world.Maps.Get(p.Key);
                Go(() => Arrive(town, new Vector2(town.StartX, town.StartZ), 0));
            }
            else
            {
                var first = world.Maps.Get(p.Key + "/L1");
                Go(() => Arrive(first, new Vector2(first.UpX, first.UpZ), GameMaps.OpenDir(first, first.UpX, first.UpZ)));
            }
        }

        /// <summary>Innkeepers and shopkeepers do business; the ferryman, the captain and the boatmen take you places.</summary>
        /// <summary>For tests: as if you'd walked onto a place's square.</summary>
        internal void Enter(Place p) => EnterPlace(p);

        bool Business(Npc who) => trade.Talk(who) || sea.Talk(who) || quests.Talk(who);

        /// <summary>Just talk: townsfolk tell you the way ahead (Guide.cs) between their own gossip.</summary>
        string Chat(Npc who) => who.Role == NpcRole.Villager && who.Town != null ? $"{who.Name}: \"{quests.VillagerLine(who)}\"" : Inhabitants.Talk(who, map);

        /// <summary>Ashore on the world map after a voyage (Voyages): the screen fades, and you're told how it went.</summary>
        void Land(int x, int z, int dir, string told)
        {
            var w = world.Map;
            Go(() => { Arrive(w, new Vector2(x, z), dir); Say(told); });
        }

        void LeaveToWorld()
        {
            var p = Here;
            var w = world.Map;
            if (p == null) return;
            Go(() => Arrive(w, new Vector2(p.X, p.Z), GameMaps.OpenDir(w, p.X, p.Z)));
        }

        void EnterBuilding(int x, int z)
        {
            var b = map.Buildings.Find(k => k.DoorX == x && k.DoorZ == z);
            if (b == null || Here == null) return;
            var inside = world.Maps.Get($"{Here.Key}/b{b.Index}");
            Go(() => Arrive(inside, new Vector2(inside.StartX, inside.StartZ), 0));
        }

        void ExitBuilding()
        {
            if (Here == null) return;
            var town = world.Maps.Get(Here.Key);
            int slash = map.Key.LastIndexOf("/b");
            if (slash < 0 || !int.TryParse(map.Key.Substring(slash + 2), out int n) || n >= town.Buildings.Count) return;
            var b = town.Buildings[n];
            Go(() => Arrive(town, new Vector2(b.DoorX, b.DoorZ + 1), 2));
        }

        int LevelNumber
        {
            get
            {
                int i = map.Key.LastIndexOf("/L");
                return i >= 0 && int.TryParse(map.Key.Substring(i + 2), out int n) ? n : 0;
            }
        }

        void GoUp()
        {
            Sounds.Play(Snd.Stairs);
            int n = LevelNumber;
            if (n <= 1) { LeaveToWorld(); return; }
            var up = world.Maps.Get($"{Here.Key}/L{n - 1}");
            Go(() => Arrive(up, new Vector2(up.DownX, up.DownZ), GameMaps.OpenDir(up, up.DownX, up.DownZ)));
        }

        void GoDown()
        {
            Sounds.Play(Snd.Stairs);
            var down = world.Maps.Get($"{Here.Key}/L{LevelNumber + 1}");
            Go(() => Arrive(down, new Vector2(down.UpX, down.UpZ), GameMaps.OpenDir(down, down.UpX, down.UpZ)));
        }

        /// <summary>E: talk to the person nearest in front of you, or use the door or wall you face (Realtime.UseInFront).</summary>
        void UseInFront()
        {
            var who = life?.PersonNear(pos, 1.6f);
            if (who != null) { TalkWith(who); return; }
            var f = GameSpace.YawDir(yaw);
            for (float d = 0.5f; d <= 1.2f; d += 0.1f)
            {
                var at = pos + f * d;
                int x = Mathf.RoundToInt(at.x), z = Mathf.RoundToInt(at.y);
                if (x == tileX && z == tileZ) continue;
                if (Use(x, z)) return;
                if (!map.Walkable(x, z)) break;
            }
            Say("Nothing to do here.");
        }

        /// <summary>For tests: talks to whoever is nearest within reach; returns what they said, or null.</summary>
        public string TalkToNearest(float reach)
        {
            var who = life?.PersonNear(pos, reach);
            if (who == null) return null;
            TalkWith(who);
            return box.Open != null ? box.Open.Title : message;   // the innkeeper, a shopkeeper, the ferryman: their menu opens
        }

        /// <summary>Doing something to the square in front: doors open, secret walls give way, house doors lead in.</summary>
        bool Use(int x, int z)
        {
            switch (map.Get(x, z))
            {
                case Tile.HouseDoor: Sounds.Play(Snd.Door); EnterBuilding(x, z); return true;
                case Tile.ExitDoor: Sounds.Play(Snd.Door); ExitBuilding(); return true;
                case Tile.Door:
                    map.Change(x, z, Tile.DoorOpen);
                    world.TileChanged(x, z);
                    Say("The door creaks open.");
                    Sounds.Play(Snd.Door);
                    return true;
                case Tile.Secret:
                    map.Change(x, z, map.Style == MapStyle.Cave ? Tile.CaveFloor : Tile.DungeonFloor);
                    world.TileChanged(x, z);
                    Say("The wall gives way: a secret passage!");
                    Sounds.Play(Snd.Secret);
                    return true;
            }
            return false;
        }

        CharacterFigure MakeFigure(PartyClass c)
        {
            var m = classModels != null && (int)c < classModels.Length ? classModels[(int)c] : null;
            if (m != null && m.prefab != null)
            {
                var fig = new CharacterFigure(m, FigureHeight, Wear(c));
                // Your weapon in your hand, as your companions carry theirs: a sword, a bow, or a staff.
                var held = CharacterLooks.For(c.ToString().ToLowerInvariant())?.Held;
                if (held != null) fig.Hold(world.ModelFile(held.File), held);
                return fig;
            }
            // No model assigned: a plain stand-in of the right height.
            Debug.LogWarning($"OgreFalls: no model for the {c}; run OgreFalls > Set Up Project.");
            var stand = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            DestroyImmediate(stand.GetComponent<Collider>());
            stand.transform.localScale = new Vector3(0.3f, FigureHeight * 0.5f, 0.3f);
            stand.transform.localPosition = Vector3.up * FigureHeight * 0.5f;
            var holder = new CharacterModel { key = c.ToString(), prefab = stand, clips = null };
            var f = new CharacterFigure(holder, FigureHeight, null);
            Destroy(stand);
            return f;
        }

        /// <summary>Clothes recoloured per class, as CharacterModels.cs in the raylib game.</summary>
        internal static (string, Color32)[] Wear(PartyClass c)
        {
            switch (c)
            {
                case PartyClass.Cleric: return new (string, Color32)[] { ("LimeGreen", new Color32(240, 240, 230, 255)), ("Red", new Color32(210, 170, 60, 255)) };
                case PartyClass.Mage: return new (string, Color32)[] { ("Green", new Color32(170, 45, 45, 255)), ("LightGreen", new Color32(120, 30, 30, 255)), ("Hair", new Color32(60, 35, 25, 255)) };
                default: return null;
            }
        }

        // ------------------------------------------------------------------ each frame

        void Update()
        {
            if (world == null || world.Map == null || cam == null) return;
            if (world.BuildCount != builtSeen) Spawn();
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            time += dt;
            NetUpdate(dt);
            if (Me == null) return;
            if (Me != null && !Frozen && !IsDead && !guest && (secondTick += dt) >= 1f)
            {
                secondTick -= 1f;
                var (healed, note) = Me.Tick(life?.Party);
                if (healed > 0) life?.FloatAt(pos, "+" + healed, new Color(0.5f, 0.95f, 0.5f));
                if (note != null) Say(note);
                if (Me.Data.RecallCooldown > 0) Me.Data.RecallCooldown--;
                GuestSecond();
            }
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var pad = Gamepad.current;
            Sounds.Update();
            Voice.Update();
            UpdateTownTalk();
            AutoShot();
            DisplayKeys(kb);
            UpdateRumble(pad);

            if (kb != null && kb.f1Key.wasPressedThisFrame) SetFlying(!flying);
            if (kb != null && kb.f12Key.wasPressedThisFrame) Screenshot();
            if (kb != null && box.Open == null && keys.Pressed(kb, KeyAction.Sound)) { Sounds.Toggle(); settings.Sound = Sounds.Mode; Storage.SaveSettings(settings); Say("Sound: " + Sounds.ModeName + "."); }
            if (kb != null && box.Open == null && (kb.minusKey.wasPressedThisFrame || kb.equalsKey.wasPressedThisFrame || kb.numpadMinusKey.wasPressedThisFrame || kb.numpadPlusKey.wasPressedThisFrame))
            {
                Sounds.Louder(kb.minusKey.wasPressedThisFrame || kb.numpadMinusKey.wasPressedThisFrame ? -10 : 10);
                settings.Volume = Sounds.Volume;
                Storage.SaveSettings(settings);
                Say($"Volume {Sounds.Volume}%.");
                Sounds.Play(Snd.Pickup, 0.8f, 0f);
            }
            if (flying) { figure?.Animate(0f, dt); return; }

            if (PadListen(kb, pad) || KeyListen(kb)) return;
            if (Prompting) { SetCursor(false); return; }
            bool wasOpen = box.Open != null;
            bool menu = box.Input(kb, pad);
            if (!wasOpen && !menu && !IsDead && !Travelling && ((kb != null && kb.escapeKey.wasPressedThisFrame) || PadPressed(pad, PadAction.Menu))) { if (guest) GuestPauseMenu(); else PauseMenu(); }
            if (box.Open == null && !titleShown && !Application.isBatchMode && !guest && connectTask == null) TitleScreen();
            UpdateMouseLock(kb, mouse);
            if (box.Open != null) SetCursor(false);
            UpdateFade(dt);
            if (menu || box.Open != null) { }
            else if (!Travelling)
            {
                HandleMouse(mouse);
                TurnKeys(kb, pad, dt);
                if (keys.Pressed(kb, KeyAction.Jump) && time - jumpAt >= JumpAir) jumpAt = time;
                if (guest)
                {
                    if (!meFallen) Movement(kb, pad, dt);
                    GuestKeys(kb, mouse, pad);
                }
                else if (!IsDead)
                {
                    Movement(kb, pad, dt);
                    bool use = (keys.Pressed(kb, KeyAction.Use)) || PadPressed(pad, PadAction.Use);
                    if (use && !Travelling) UseInFront();
                    bool attack = (mouse != null && mouse.leftButton.wasPressedThisFrame && !cursorFree && !mouse.rightButton.isPressed)
                        || PadPressed(pad, PadAction.Attack);
                    if (attack) { if (Me.Class == PartyClass.Archer && Me.HasBow && Me.Arrows > 0) Shoot("arrow"); else Attack(); }
                    bool drink = (keys.Pressed(kb, KeyAction.Potion)) || PadPressed(pad, PadAction.Potion);
                    if (drink) Drink();
                    bool bag = (keys.Pressed(kb, KeyAction.Bag)) || PadPressed(pad, PadAction.Bag);
                    if (bag) trade.Bag();
                    if (keys.Pressed(kb, KeyAction.Party)) trade.PartyMenu();
                    if (keys.Pressed(kb, KeyAction.Map)) mapView.Cycle();
                    if (kb != null && kb.rightBracketKey.wasPressedThisFrame) mapView.Zoom(1);
                    if (kb != null && kb.leftBracketKey.wasPressedThisFrame) mapView.Zoom(-1);
                    if (keys.Pressed(kb, KeyAction.Stats)) box.Show(CharacterSheet());
                    if (kb != null)
                    {
                        if (keys.Pressed(kb, KeyAction.Arrow)) Shoot("arrow");
                        if (keys.Pressed(kb, KeyAction.FireScroll)) Shoot("fire");
                        if (keys.Pressed(kb, KeyAction.ThunderScroll)) Say(life?.CastThunder(pos));
                        if (keys.Pressed(kb, KeyAction.FrostScroll)) Say(life?.CastFrost(pos));
                        if (keys.Pressed(kb, KeyAction.Ability)) Ability();
                        if (keys.Pressed(kb, KeyAction.Elixir)) Say(Me.DrinkElixir());
                        if (keys.Pressed(kb, KeyAction.Eat)) Say(Me.Eat(life?.Party));
                        if (keys.Pressed(kb, KeyAction.Recall)) ReadRecall();
                    }
                    if (PadPressed(pad, PadAction.Skill)) Ability();
                    if (PadPressed(pad, PadAction.Arrow)) Shoot("arrow");
                    if (PadPressed(pad, PadAction.FireScroll)) Shoot("fire");
                    if (PadPressed(pad, PadAction.ThunderScroll)) Say(life?.CastThunder(pos));
                    if (PadPressed(pad, PadAction.Elixir)) Say(Me.DrinkElixir());
                    if (PadPressed(pad, PadAction.Recall)) ReadRecall();
                    if (PadPressed(pad, PadAction.Party)) trade.PartyMenu();
                    if (PadPressed(pad, PadAction.Stats)) box.Show(CharacterSheet());
                    if (PadPressed(pad, PadAction.Map)) mapView.Cycle();
                    if (PadPressed(pad, PadAction.Eat)) Say(Me.Eat(life?.Party));
                    if (PadPressed(pad, PadAction.LookAhead)) pitchTarget = 0f;
                }
                else if (time - slainAt > 2.5f && box.Open == null) DeathScreen();
            }

            yaw += (yawTarget - yaw) * Mathf.Min(1f, dt * 12f);
            pitch += (pitchTarget - pitch) * Mathf.Min(1f, dt * 12f);

            // Feet follow the ground (eased a little, so steps up onto a bridge don't jolt).
            float ground = shape.WalkHeight(pos.x, pos.y);
            footY += (ground - footY) * (1f - Mathf.Exp(-dt * 20f));
            float jumpY = HopHeight(time - jumpAt);

            figure.Root.transform.SetPositionAndRotation(GameSpace.ToUnity(pos, footY + jumpY), Quaternion.Euler(0f, yaw, 0f));
            figure.Animate(Vector2.Distance(pos, lastPos), dt, time - swingAt);
            if (life != null) figure.Flash(Mathf.Max(0f, 1f - (life.Time - life.YouHurtAt) / 0.3f) * 0.8f);
            if (Vector2.Distance(pos, lastPos) > dt * 0.8f && jumpY <= 0.01f && (stepSound -= dt) <= 0f) { stepSound = 0.36f; Sounds.Play(Snd.Step, map.Key == "world" ? 0.3f : 0.45f, 0.12f); }
            if (life != null) life.YouFacing = GameSpace.YawDir(yaw);
            if (!Frozen) life?.Update(dt, pos);
            figure.SetVisible(camDist > 0.5f);   // pulled right in, the view is through your eyes
            lastPos = pos;

            var centre = GameSpace.ToUnity(pos, footY + 0.72f + jumpY * 0.5f);   // the camera rises a little as you jump
            var eye = CameraEye(centre);
            cam.transform.SetPositionAndRotation(eye, Quaternion.Euler(-pitch, yaw, 0f));
            Aimed = life != null && !IsDead && box.Open == null ? life.AimedFoe(eye, cam.transform.forward, 30f) : null;
            UpdateClearing(eye);
            var hand = figure.Root.transform.position + Vector3.up * 0.9f + Quaternion.Euler(0f, yaw, 0f) * Vector3.right * 0.18f;
            world.Follow(centre, hand);
        }

        readonly System.Collections.Generic.HashSet<int> clearing = new System.Collections.Generic.HashSet<int>();
        static readonly Vector2[] Around = { Vector2.zero, Vector2.right, Vector2.left, Vector2.up, Vector2.down };

        /// <summary>
        /// As in the raylib game, no trees on your tile or where the camera is, so it never ends up inside a crown. Here
        /// crowns reach further, so the tiles along the line from you to the camera, and a little to each side, are clear.
        /// </summary>
        void UpdateClearing(Vector3 eye)
        {
            clearing.Clear();
            var to = GameSpace.ToGame(eye);
            int n = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(pos, to) / 0.25f));
            for (int i = 0; i <= n; i++)
            {
                var p = Vector2.Lerp(pos, to, i / (float)n);
                foreach (var o in Around)
                {
                    int x = Mathf.RoundToInt(p.x + o.x * 0.55f), z = Mathf.RoundToInt(p.y + o.y * 0.55f);
                    if (map.In(x, z)) clearing.Add(z * map.W + x);
                }
            }
            world.ClearFoliage(clearing);
        }

        void SetFlying(bool on)
        {
            flying = on;
            if (fly != null) fly.enabled = on;
            if (on) { SetCursor(false); clearing.Clear(); world.ClearFoliage(clearing); }   // every tree back for the free camera
            else skipDelta = true;
            Say(on ? "Free camera (F1 to come back)." : "");
        }

        // ------------------------------------------------------------------ looking

        void SetPitch(float deg) => pitch = pitchTarget = Mathf.Clamp(deg, -MaxPitch, MaxPitch);

        /// <summary>The pointer is hidden and the mouse steers while you play; Tab or Esc frees it (hold right to look).</summary>
        void UpdateMouseLock(Keyboard kb, Mouse mouse)
        {
            if (kb != null && kb.tabKey.wasPressedThisFrame) cursorFree = !cursorFree;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) cursorFree = true;
            if (cursorFree && box.Open == null && mouse != null && mouse.leftButton.wasPressedThisFrame && Application.isFocused) cursorFree = false;
            bool look = Application.isFocused && (!cursorFree || (mouse != null && mouse.rightButton.isPressed));
            SetCursor(look);
        }

        void SetCursor(bool locked)
        {
            if (locked == cursorLocked && Cursor.lockState == (locked ? CursorLockMode.Locked : CursorLockMode.None)) return;
            cursorLocked = locked;
            skipDelta = true;   // the first movement after hiding the pointer can be a jump
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void HandleMouse(Mouse mouse)
        {
            if (mouse == null) return;
            if (cursorLocked)
            {
                var d = mouse.delta.ReadValue();
                if (skipDelta) { skipDelta = false; d = Vector2.zero; }
                if (d.x != 0) { yawTarget += d.x * MouseLookSpeed; yaw = yawTarget; }
                if (d.y != 0) SetPitch(pitchTarget + d.y * MouseLookSpeed);   // Unity's mouse y points up; raylib's down
            }
            float wheel = mouse.scroll.ReadValue().y;
            if (wheel != 0) camDist = Mathf.Clamp(camDist - Mathf.Sign(wheel) * 0.35f, 0.4f, 5f);
            autoRun = mouse.leftButton.isPressed && mouse.rightButton.isPressed;   // both buttons walk forward
        }

        /// <summary>Left and right arrows turn; Page Up / Page Down look up and down; Home looks ahead; and the right stick.</summary>
        void TurnKeys(Keyboard kb, Gamepad pad, float dt)
        {
            PadLook(pad, dt);
            if (kb == null) return;
            int k = (kb.leftArrowKey.isPressed ? -1 : 0) + (kb.rightArrowKey.isPressed ? 1 : 0);
            if (k != 0) { yawTarget += k * TurnSpeed * dt; yaw = yawTarget; }
            int p = (kb.pageUpKey.isPressed ? 1 : 0) - (kb.pageDownKey.isPressed ? 1 : 0);
            if (p != 0) SetPitch(pitchTarget + p * PitchKeySpeed * dt);
            if (kb.homeKey.wasPressedThisFrame) pitchTarget = 0f;
        }

        static Vector2 Dead(Vector2 v)
        {
            float len = v.magnitude;
            if (len < StickDead) return Vector2.zero;
            return v / len * Mathf.Min(1f, (len - StickDead) / (1f - StickDead));
        }

        /// <summary>
        /// Right stick looks around (gentle pushes turn slowly). R3 steps the camera nearer or further on a tap; held,
        /// the right stick's up and down zoom smoothly instead of looking. L3 turns running on and off.
        /// </summary>
        void PadLook(Gamepad pad, float dt)
        {
            if (pad == null) return;
            var r = Dead(pad.rightStick.ReadValue());
            bool zoomNow = pads.Held(pad, PadAction.Zoom);
            if (zoomNow && r.y != 0)
            {
                camDist = Mathf.Clamp(camDist - r.y * 3f * dt, 0.4f, 5f);   // stick down pulls back, up moves in
                zoomStickUsed = true;
                r.y = 0;
            }
            if (zoomHeld && !zoomNow)
            {
                if (!zoomStickUsed)
                {
                    int next = System.Array.FindIndex(ZoomSteps, s => s > camDist + 0.05f);
                    camDist = next < 0 ? ZoomSteps[0] : ZoomSteps[next];
                }
                zoomStickUsed = false;
            }
            zoomHeld = zoomNow;
            if (r.x != 0) { yawTarget += r.x * Mathf.Abs(r.x) * PadLookYaw * dt; yaw = yawTarget; }
            if (r.y != 0) SetPitch(pitchTarget + r.y * Mathf.Abs(r.y) * PadLookPitch * dt);
            if (PadPressed(pad, PadAction.AutoRun)) autoRunPad = !autoRunPad;
        }

        // ------------------------------------------------------------------ walking

        static float HopHeight(float since) =>
            since <= 0 || since >= JumpAir ? 0f : JumpSpeed * since - 0.5f * JumpGravity * since * since;

        static float TerrainSpeed(Tile t)
        {
            switch (t)
            {
                case Tile.Swamp: return 0.55f;
                case Tile.Water: return 0.6f;   // wading a cave pool
                case Tile.Jungle: return 0.8f;
                case Tile.Snow: return 0.85f;
                case Tile.Desert: return 0.92f;
                default: return 1f;
            }
        }

        /// <summary>WASD walks (A/D step sideways) relative to where the camera looks; what's in the way is slid along.</summary>
        void Movement(Keyboard kb, Gamepad pad, float dt)
        {
            float fwd = 0f, side = 0f;
            if (kb != null)
            {
                fwd = (keys.Held(kb, KeyAction.Forward) || kb.upArrowKey.isPressed || autoRun ? 1f : 0f) - (keys.Held(kb, KeyAction.Back) || kb.downArrowKey.isPressed ? 1f : 0f);
                side = (keys.Held(kb, KeyAction.StepRight) ? 1f : 0f) - (keys.Held(kb, KeyAction.StepLeft) ? 1f : 0f);
            }
            else if (autoRun) fwd = 1f;
            // The left stick walks too, slowly if pushed gently.
            float analog = 1f;
            var stick = pad != null ? Dead(pad.leftStick.ReadValue()) : Vector2.zero;
            if (stick.sqrMagnitude > 0) { fwd = stick.y; side = stick.x; analog = Mathf.Min(1f, stick.magnitude); autoRunPad = autoRunPad && stick.y >= -0.5f; }
            else if (autoRunPad && fwd == 0 && side == 0) fwd = 1f;

            var f = GameSpace.YawDir(yaw);
            var right = new Vector2(-f.y, f.x);
            var wish = f * fwd + right * side;
            if (wish.sqrMagnitude < 1e-4f) return;
            float speed = WalkSpeed * analog * TerrainSpeed(map.Get(tileX, tileZ)) * (fwd < 0 ? 0.65f : 1f) * (life != null && life.Chilled ? 0.55f : 1f);
            var delta = wish.normalized * speed * dt;
            var target = pos + delta;
            var np = Slide(pos, delta, b => HitsWall(b, BodyRadius) || (life != null && life.Blocks(pos, b, BodyRadius)));
            if ((np - target).sqrMagnitude > 1e-6f) Bumped(delta.normalized);
            pos = np;

            int tx = Mathf.RoundToInt(np.x), tz = Mathf.RoundToInt(np.y);
            if (tx != tileX || tz != tileZ) { tileX = tx; tileZ = tz; Explore(); OnEnterTile(); }
        }

        /// <summary>True if a round body of radius r at p overlaps a square nobody can walk on.</summary>
        bool HitsWall(Vector2 p, float r)
        {
            int x0 = Mathf.FloorToInt(p.x - r + 0.5f), x1 = Mathf.FloorToInt(p.x + r + 0.5f);
            int z0 = Mathf.FloorToInt(p.y - r + 0.5f), z1 = Mathf.FloorToInt(p.y + r + 0.5f);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    if (map.Walkable(x, z)) continue;
                    float cx = Mathf.Clamp(p.x, x - 0.5f, x + 0.5f), cz = Mathf.Clamp(p.y, z - 0.5f, z + 0.5f);
                    if ((p.x - cx) * (p.x - cx) + (p.y - cz) * (p.y - cz) < r * r) return true;
                }
            return false;
        }

        /// <summary>Moves p by delta, sliding along anything in the way (x and z tried separately, in small steps).</summary>
        static Vector2 Slide(Vector2 p, Vector2 delta, System.Func<Vector2, bool> blocked)
        {
            int n = Mathf.Max(1, Mathf.CeilToInt(delta.magnitude / 0.15f));
            var step = delta / n;
            for (int i = 0; i < n; i++)
            {
                var nx = new Vector2(p.x + step.x, p.y);
                if (!blocked(nx)) p = nx;
                var nz = new Vector2(p.x, p.y + step.y);
                if (!blocked(nz)) p = nz;
            }
            return p;
        }

        /// <summary>Walked into something: the water says why you can't.</summary>
        void Bumped(Vector2 dir)
        {
            var probe = pos + dir * (BodyRadius + 0.15f);
            int x = Mathf.RoundToInt(probe.x), z = Mathf.RoundToInt(probe.y);
            if (x == tileX && z == tileZ) return;
            var t = map.Get(x, z);
            if (Tiles.IsWater(t) && time > waterMsgAt)
            {
                waterMsgAt = time + 5f;
                Say(t == Tile.Ocean ? "The open sea. Only a ship can cross it." : "The water is too deep to wade. Find a bridge.");
            }
            else Use(x, z);   // walking into a door opens it, as in the raylib game
        }

        /// <summary>Stepping onto a square: a town, cave or dungeon takes you in; a gate or stairs take you on.</summary>
        void OnEnterTile()
        {
            if (guest) { Explore(); return; }   // the host decides what your steps do
            life?.PickUp(tileX, tileZ);
            if (map.Get(tileX, tileZ) is Tile.TrapHidden or Tile.TrapShown) TriggerTrap();
            SpotTraps();
            EnterTileTravel();
        }

        /// <summary>Spikes burst from the floor (GamePlay.TriggerTrap): the trap shows from then on.</summary>
        void TriggerTrap()
        {
            Reveal(tileX, tileZ);
            int dmg = Mathf.Max(1, 3 + map.Tier * 2 + Random.Range(0, 4) - Me.Defense / 2);
            Say($"Spikes burst from the floor! You take {dmg} damage.");
            Sounds.Play(Snd.Trap);
            life?.HurtBy(pos, dmg, "a spike trap");
        }

        /// <summary>Each step, a one-in-four chance of spotting each hidden trap beside you.</summary>
        void SpotTraps()
        {
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    if (map.Get(tileX + dx, tileZ + dz) == Tile.TrapHidden && Random.value < 0.25f)
                    {
                        Reveal(tileX + dx, tileZ + dz);
                        Say("You spot a hidden spike trap.");
                    }
        }

        void Reveal(int x, int z)
        {
            if (map.Get(x, z) == Tile.TrapShown) return;
            map.Change(x, z, Tile.TrapShown);
            world.TileChanged(x, z);
            mapView.TileChanged(map, x, z);
        }

        void EnterTileTravel()
        {
            switch (map.Get(tileX, tileZ))
            {
                case Tile.TownSite: case Tile.CaveSite: case Tile.DungeonSite:
                    var place = map.Places.Find(p => p.X == tileX && p.Z == tileZ);
                    if (place != null) EnterPlace(place);
                    break;
                case Tile.TownGate: LeaveToWorld(); break;
                case Tile.StairsUp: GoUp(); break;
                case Tile.StairsDown: GoDown(); break;
            }
        }

        // ------------------------------------------------------------------ the third-person camera

        /// <summary>
        /// The camera floats behind and above your right shoulder, looking where you look, pulled in so the ground and
        /// the water never come between it and you (Unity coordinates).
        /// </summary>
        Vector3 CameraEye(Vector3 centre)
        {
            var fwd = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
            var right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            var pivot = centre + right * 0.3f;
            if (CamSolid(pivot)) pivot = centre;
            float d = camDist;
            for (float t = 0.05f; t <= camDist; t += 0.04f)
            {
                if (!CamSolid(pivot - fwd * t)) continue;
                d = Mathf.Max(0f, t - 0.14f);
                break;
            }
            return pivot - fwd * d;
        }

        bool CamSolid(Vector3 q)
        {
            var g = GameSpace.ToGame(q);
            return q.y < shape.WalkHeight(g.x, g.y) + 0.12f || q.y > shape.Ceiling(g.x, g.y) - 0.1f
                || q.y < shape.SolidTop(g.x, g.y) + 0.05f;
        }

        // ------------------------------------------------------------------ messages

        // ------------------------------------------------------------------ fighting (GamePlay.cs, Realtime.PrimaryAttack)

        float shotReady, boltReady, healReady;
        const float BowCooldown = 0.5f, FireboltCooldown = 1f, HealCooldown = 6f;

        /// <summary>Your chest, a little ahead and to the right: where your shots leave from (Realtime.ShooterPos).</summary>
        Vector3 ShooterPos()
        {
            var f = GameSpace.YawDir(yaw);
            var fwd = GameSpace.ToUnity(f, 0f);
            var right = Vector3.Cross(Vector3.up, fwd).normalized;
            return GameSpace.ToUnity(pos, footY + 0.55f) + fwd * 0.3f + right * 0.1f;
        }

        /// <summary>Where the crosshair points: the foe it is on (see AimedFoe), or else the first surface along the camera's ray.</summary>
        Vector3 Crosshair()
        {
            var foe = life.AimedFoe(cam.transform.position, cam.transform.forward, 30f);
            return foe != null ? life.ChestOf(foe) : life.AimPoint(cam.transform.position, cam.transform.forward, 30f);
        }

        /// <summary>The foe under the crosshair this frame (for drawing it red, with the foe's name and health).</summary>
        internal Enemy Aimed { get; private set; }

        /// <summary>An arrow (Z) or a fire scroll (X), at the crosshair or at <paramref name="at"/>.</summary>
        internal void Shoot(string what, Vector3? at = null)
        {
            if (life == null || IsDead) return;
            var target = at ?? Crosshair();
            if (what == "arrow")
            {
                if (time < shotReady) return;
                shotReady = time + BowCooldown;
                string s = life.ShootArrow(ShooterPos(), target);
                if (s != null) { Say(s); shotReady = time + 1f; }
                else swingAt = time;
            }
            else
            {
                Say(life.CastFire(ShooterPos(), target));
                swingAt = time;
            }
        }

        /// <summary>
        /// Your class's ability (T): a mage's Firebolt (one a second), a cleric's Heal (every 6 s), an archer's arrow.
        /// Warriors have none.
        /// </summary>
        internal void Ability(Vector3? at = null)
        {
            if (life == null || IsDead) return;
            switch (Me.Class)
            {
                case PartyClass.Warrior: Say("Warriors have no spells. Left click to swing at a foe."); return;
                case PartyClass.Archer: Shoot("arrow", at); return;
                case PartyClass.Mage:
                    if (time < boltReady) return;
                    boltReady = time + FireboltCooldown;
                    swingAt = time;
                    life.Firebolt(ShooterPos(), at ?? Crosshair());
                    return;
                case PartyClass.Cleric:
                    if (time < healReady) { Say($"Heal will be ready in {Mathf.CeilToInt(healReady - time)} s."); return; }
                    if (Me.Hp == Me.MaxHp) { Say("No one needs healing."); return; }
                    int heal = Mathf.Min(Me.MaxHp - Me.Hp, 12 + Me.Level * 3 + Me.MyGear.WeaponBonus * 2);
                    Me.Hp += heal;
                    Sounds.Play(Snd.Potion, 0.5f);
                    healReady = time + HealCooldown;
                    Say($"Healing light restores {heal} health.");
                    return;
            }
        }

        /// <summary>A swing at what's in front of you, at most one every 0.6 s.</summary>
        void Attack()
        {
            if (time < attackReady || life == null) return;
            Sounds.Play(Sounds.Swing(Me.Class), 0.8f, 0.1f);
            attackReady = time + MeleeCooldown;
            swingAt = time;
            life.Swing(pos, GameSpace.YawDir(yaw), BodyRadius);
        }

        /// <summary>For tests: turn to face a point (game coordinates).</summary>
        public void FaceTowards(Vector2 p) { yaw = yawTarget = GameSpace.YawOf(p - pos); }

        /// <summary>For tests: swing now, whatever the cooldown. Returns how many foes were in reach.</summary>
        public int SwingNow()
        {
            if (life == null || IsDead) return 0;
            attackReady = time + MeleeCooldown;
            swingAt = time;
            return life.Swing(pos, GameSpace.YawDir(yaw), BodyRadius);
        }

        /// <summary>
        /// Writes your save (Game.SaveGame): you, what you carry, where you stand and what changed on every map. The
        /// same save.json the raylib game reads, so either version can carry on from it.
        /// </summary>
        bool SaveGame()
        {
            if (guest) return false;   // only the host's game is saved
            if (guestMate == null) return Storage.Save(MakeSave());
            var party = Me.Data.Party;
            int at = party?.IndexOf(guestMate) ?? -1;
            if (at >= 0) party.RemoveAt(at);   // a friend isn't kept in your save
            try { return Storage.Save(MakeSave()); }
            finally { if (at >= 0) party.Insert(Mathf.Min(at, party.Count), guestMate); }
        }

        /// <summary>What a save written now would hold (for SaveGame, and the tests).</summary>
        internal SaveData MakeSave()
        {
            var f = GameSpace.YawDir(yaw);
            int dir = 0; float best = -2f;
            for (int k = 0; k < 4; k++)
            {
                float d = f.x * Dirs.DX[k] + f.y * Dirs.DZ[k];
                if (d > best) { best = d; dir = k; }
            }
            return Me.ToSave(world.BuiltSeed, map.Key, tileX, tileZ, dir, world.Maps.Deltas());
        }

        /// <summary>Something used from the bag (Trade.Use): the same as its key.</summary>
        void UseFromBag(string what)
        {
            switch (what)
            {
                case "potion": Drink(); break;
                case "elixir": Say(Me.DrinkElixir()); break;
                case "fire": Shoot("fire"); break;
                case "thunder": Say(life?.CastThunder(pos)); break;
                case "frost": Say(life?.CastFrost(pos)); break;
                case "recall": ReadRecall(); break;
            }
        }

        /// <summary>R: the Scroll of Return takes you (and your companions) back to the inn where you last rested,
        /// then needs ten minutes of play to recover (GamePlay.ReadRecall).</summary>
        void ReadRecall()
        {
            if (!Me.HasRecall) { Say("You have no Scroll of Return. Rest at an inn and the innkeeper will give you one."); return; }
            if (Me.Data.RecallCooldown > 0) { Say($"The Scroll of Return is still recovering: ready in {Me.Data.RecallCooldown / 60}:{Me.Data.RecallCooldown % 60:00}."); return; }
            if (string.IsNullOrEmpty(Me.Data.RecallKey) || !world.Maps.TryGet(Me.Data.RecallKey, out var inn))
            {
                Say("The scroll has not been bound to an inn yet. Rest at one first.");
                return;
            }
            if (map == inn && Vector2.Distance(new Vector2(tileX, tileZ), new Vector2(Me.Data.RecallX, Me.Data.RecallZ)) < 3f) { Say("You're already at your inn."); return; }
            Me.Data.RecallCooldown = Trade.RecallCooldownSecs;
            Sounds.Play(Snd.Secret);
            Go(() => Arrive(inn, new Vector2(Me.Data.RecallX, Me.Data.RecallZ), 0));
            Say("The scroll flares, and you are back at your inn.");
        }

        void Drink()
        {
            string s = Me.DrinkPotion(out int healed);
            if (healed > 0) Sounds.Play(Snd.Potion);
            if (s != null) Say(s);
        }

        void Slain(string killer)
        {
            slainAt = time;
            Say($"You were slain by {killer}" + (killer.EndsWith(".") || killer.EndsWith("\"") ? "" : "."));
        }

        /// <summary>
        /// After you fall you wake at the world's start with your health back. (The raylib game shows its death screen
        /// and loads your last save; the Unity version has no menus or saving yet.)
        /// </summary>
        void WakeUp()
        {
            Me.Hp = Me.MaxHp;
            slainAt = -10f;
            TravelTo("world");
            yaw = yawTarget = world.StartYaw;
            Say("You come to on the road, your wounds bound. (Dying will load your last save once saving is ported.)");
        }

        void Say(string text)
        {
            if (text == null) return;
            NoteForGuest(text);
            message = text;
            messageUntil = time + Mathf.Clamp(text.Length * 0.06f, 5f, 9f);
        }

        void Screenshot()
        {
            string file = $"OgreFalls-{world.BuiltSeed}-{System.DateTime.Now:yyyyMMdd-HHmmss}.png";
            ScreenCapture.CaptureScreenshot(file);
            Say("Saved " + file);
        }

        GUIStyle style, shadow;

        void OnGUI()
        {
            DrawPrompt();
            if (map == null) return;
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 50), alignment = TextAnchor.MiddleCenter, wordWrap = true };
                style.normal.textColor = Color.white;
                shadow = new GUIStyle(style);
                shadow.normal.textColor = new Color(0, 0, 0, 0.7f);
            }
            if (!flying && !cursorFree && box.Open == null && !Prompting) DrawCrosshair();
            if (Me != null) Hud();
            float h = style.fontSize * 2.2f;
            if (time < messageUntil && message.Length > 0) Label(new Rect(0, Screen.height - h * 2.2f, Screen.width, h), message);
            if (time < hintUntil && !flying)
                Label(new Rect(0, h * 0.4f, Screen.width, h * 1.6f),
                    $"{keys.Name(KeyAction.Forward)}{keys.Name(KeyAction.StepLeft)}{keys.Name(KeyAction.Back)}{keys.Name(KeyAction.StepRight)} walk · mouse look · left click attack · {keys.Name(KeyAction.Ability)} ability · {keys.Name(KeyAction.Arrow)} arrow · {keys.Name(KeyAction.FireScroll)}/{keys.Name(KeyAction.ThunderScroll)}/{keys.Name(KeyAction.FrostScroll)} scrolls · {keys.Name(KeyAction.Potion)} potion · {keys.Name(KeyAction.Bag)} bag · {keys.Name(KeyAction.Stats)} character · {keys.Name(KeyAction.Party)} party · Esc pause · {keys.Name(KeyAction.Map)} map · {keys.Name(KeyAction.Jump)} jump · {keys.Name(KeyAction.Use)} talk/use · wheel zoom · Tab frees the mouse · F1 free camera");
            if (Me != null && life != null)
            {
                var w = world.Map;
                var marks = new MapView.Marks
                {
                    Places = w.Places.Where(p => w.Explored[p.X, p.Z] || Me.Flags.Contains("told:" + p.Key)),
                    Goal = quests.MarkedGoal(),
                    Tasks = quests.Tasks().ToList(),
                    Hunt = quests.HuntSpots(w).ToList(),
                    Foes = life.SeenFoes(pos),
                    Party = Me.Data.Party.Select(c => (c.X, c.Z)),
                };
                mapView.Draw(map, pos, yaw, marks, style.fontSize / 18f);
            }
            box.Draw(style.fontSize);
            if (fade > 0f)
            {
                GUI.color = new Color(0, 0, 0, fade);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
        }


        GUIStyle markStyle;
        GUIStyle hudStyle, floatStyle;

        /// <summary>Your health bar and what you carry, top left; numbers floating up from blows; red when you're hit.</summary>
        void Hud()
        {
            if (hudStyle == null)
            {
                hudStyle = new GUIStyle(style) { alignment = TextAnchor.MiddleLeft, wordWrap = false, fontSize = Mathf.Max(12, style.fontSize * 4 / 5) };
                floatStyle = new GUIStyle(style) { wordWrap = false, fontStyle = FontStyle.Bold };
            }
            float s = hudStyle.fontSize;
            // Your name, then your bar and numbers, then everyone in your party below (a name, a bar and their numbers each).
            string hero = string.IsNullOrEmpty(Me.Data.Name) ? $"The {Me.Class}" : $"{Me.Data.Name} the {Me.Class}";
            Label(new Rect(s, s * 0.2f, s * 40f, s * 1.4f), hero);
            var bar = new Rect(s, s * 1.8f, s * 13f, s * 1.3f);
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = new Color(0.72f, 0.1f, 0.08f, 0.95f);
            GUI.DrawTexture(new Rect(bar.x + 2, bar.y + 2, (bar.width - 4) * Mathf.Clamp01(Me.Hp / (float)Me.MaxHp), bar.height - 4), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(bar.x + s * 0.4f, bar.y, bar.width, bar.height), $"{Me.Hp} / {Me.MaxHp}", hudStyle);
            GUI.Label(new Rect(bar.x, bar.yMax + s * 0.2f, s * 70f, s * 1.4f),
                $"Level {Me.Level}   XP {Me.Xp}/{Me.XpNext}   Gold {Me.Gold}   Potions {Me.Potions} (F)   Arrows {Me.Arrows} (Z)   Scrolls: fire {Me.FireScrolls} (X), thunder {Me.ThunderScrolls} (C)", hudStyle);

            float y = bar.yMax + s * 2.0f;
            foreach (var c in life?.Party ?? Me.Data.Party ?? new System.Collections.Generic.List<Companion>())
            {
                Label(new Rect(s, y, s * 40f, s * 1.3f), $"{c.Title}{(c.Remote ? " (friend)" : "")}   Attack {c.Attack}   Defense {c.Defense}");
                var cb = new Rect(s, y + s * 1.35f, s * 13f, s * 1.0f);
                GUI.color = new Color(0f, 0f, 0f, 0.55f);
                GUI.DrawTexture(cb, Texture2D.whiteTexture);
                float frac = Mathf.Clamp01(c.Hp / (float)Mathf.Max(1, c.MaxHp));
                GUI.color = frac > 0.5f ? new Color(0.25f, 0.65f, 0.2f, 0.95f) : frac > 0.25f ? new Color(0.8f, 0.6f, 0.1f, 0.95f) : new Color(0.72f, 0.1f, 0.08f, 0.95f);
                GUI.DrawTexture(new Rect(cb.x + 2, cb.y + 2, (cb.width - 4) * frac, cb.height - 4), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(cb.x + s * 0.4f, cb.y, cb.width, cb.height), $"{c.Hp} / {c.MaxHp}", hudStyle);
                y += s * 2.7f;
            }

            if (life != null)
            {
                foreach (var (at, text, colour, born) in life.Floats)
                {
                    float age = life.Time - born;
                    if (age > 1.2f || age < 0f) continue;
                    var sp = cam.WorldToScreenPoint(at + Vector3.up * age * 0.5f);
                    if (sp.z <= 0f) continue;
                    floatStyle.normal.textColor = new Color(0f, 0f, 0f, 0.7f * (1f - age / 1.2f));
                    var r = new Rect(sp.x - 60f, Screen.height - sp.y - 20f, 120f, 40f);
                    GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, floatStyle);
                    floatStyle.normal.textColor = new Color(colour.r, colour.g, colour.b, 1f - age / 1.2f);
                    GUI.Label(r, text, floatStyle);
                }
                // A gold ! over anyone with a task for you, a green ? over anyone waiting to pay you.
                foreach (var (who, head) in life.Heads())
                {
                    char mark = quests.Mark(who);
                    if (mark == ' ') continue;
                    var sp = cam.WorldToScreenPoint(head);
                    if (sp.z <= 0f || sp.z > 16f) continue;
                    int size = Mathf.RoundToInt(Mathf.Clamp(260f / Mathf.Max(sp.z, 0.5f), 28f, 64f) * s / 18f);
                    markStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerCenter, fontStyle = FontStyle.Bold };
                    markStyle.fontSize = Mathf.Max(12, size);
                    var r = new Rect(sp.x - size, Screen.height - sp.y - size * 1.6f, size * 2f, size * 1.6f);
                    markStyle.normal.textColor = new Color(0f, 0f, 0f, 0.6f);
                    string shown = mark == 'q' ? "?" : mark.ToString();
                    GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), shown, markStyle);
                    markStyle.normal.textColor = mark == '?' ? new Color(0.55f, 0.9f, 0.47f) : mark == 'q' ? new Color(0.78f, 0.82f, 0.88f) : new Color(1f, 0.82f, 0.3f);
                    GUI.Label(r, shown, markStyle);
                }
                float hurt = life.Time - life.YouHurtAt;
                if (hurt < 0.35f || IsDead)
                {
                    GUI.color = new Color(0.6f, 0f, 0f, IsDead ? 0.35f : 0.25f * (1f - hurt / 0.35f));
                    GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                }
            }
        }

        void Label(Rect r, string text)
        {
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, shadow);
            GUI.Label(r, text, style);
        }
    }
}
