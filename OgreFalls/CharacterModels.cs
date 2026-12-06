using System.Numerics;
using System.Reflection;
using Raylib_cs;
using static OgreFalls.Art;

namespace OgreFalls;

/// <summary>
/// Which 3D model (from Assets/Characters, built into the program) each person and creature uses, and how it is
/// coloured and sized. Anything not listed here is still drawn the old way, as a rounded figure made from its sprite.
/// The models are free CC0 models by Quaternius; see Assets/Characters/CREDITS.md.
/// </summary>
/// <param name="File">Model file name in Assets/Characters, without ".glb".</param>
/// <param name="Height">How tall it stands, as a share of the creature's size.</param>
/// <param name="Tint">Multiplies every colour (for recoloured kin: a dark dire wolf, a white frost wolf).</param>
/// <param name="Colours">Replaces the colour of named materials ("Shirt", "Skin"...), for clothes and skin.</param>
/// <param name="Long">Beasts that are longer than tall: sized by length rather than height.</param>
record CharacterSpec(string File, float Height = 1f, Color? Tint = null, (string Mat, Color Col)[]? Colours = null, bool Long = false,
    HeldItem? Held = null);

/// <summary>Something carried in one hand (a sword, staff or bow): itself a small model in Assets/Characters.</summary>
/// <param name="Bone">The hand bone that holds it.</param>
/// <param name="Length">Its length as a share of the character's height.</param>
/// <param name="Grip">Where along its length (0 = bottom, 1 = top) the hand holds it.</param>
/// <param name="Turn">How it is turned in the hand (degrees about the hand bone's x, y and z).</param>
record HeldItem(string File, string Bone, float Length, float Grip, Vector3 Turn);

partial class Game
{
    /// <summary>Set OGREFALLS_CLASSIC=1 to draw everyone the old way (no 3D models).</summary>
    static readonly bool classicFigures = Environment.GetEnvironmentVariable("OGREFALLS_CLASSIC") == "1";

    static (string, Color)[] Wear(params (string, Color)[] c) => c;

    // Things held in the hand. Quaternius' adventurers hold with "Wrist", the townsfolk with "Palm", the rogue with "Fist".
    // A hand bone points down the arm towards the fingers, so an item turned (0, 0, 0) hangs from the hand, its top
    // pointing down (a lowered sword); turned (180, 0, 0) it stands up out of the fist (a staff, an axe).
    static readonly Vector3 Hanging = new(0, 0, 0), Raised = new(180, 0, 0);
    static HeldItem Sword(string bone = "Wrist.R") => new("sword", bone, 0.5f, 0.12f, Hanging);
    static HeldItem Staff(string bone = "Wrist.R") => new("staff", bone, 1.05f, 0.4f, Raised);
    static HeldItem Bow(string bone = "Wrist.L") => new("bow", bone, 0.6f, 0.5f, Hanging);
    static HeldItem Axe(string bone = "Palm.R") => new("axe", bone, 0.42f, 0.55f, Raised);
    static HeldItem ShortSword(string bone = "Fist.R") => new("short-sword", bone, 0.32f, 0.08f, Hanging);

    static readonly Dictionary<string, CharacterSpec> CharacterSpecs = new()
    {
        // People
        ["villager"] = new("man-shirt", 0.98f),
        ["villager2"] = new("woman", 0.95f),
        ["villager3"] = new("man", 0.98f, Colours: Wear(("Shirt", C(150, 80, 60)), ("Hair", C(190, 190, 190)), ("Skin", C(170, 120, 86)))),
        ["innkeeper"] = new("woman-in-dress", 0.95f, Colours: Wear(("Dress", C(150, 60, 50)))),
        ["shopkeeper"] = new("man-long-sleeves", 0.98f, Colours: Wear(("Shirt", C(60, 140, 140)), ("Hair", C(170, 70, 40)))),
        ["smith"] = new("man", 1.02f, Colours: Wear(("Shirt", C(110, 75, 45)), ("Pants", C(60, 50, 45)), ("Hair", C(30, 30, 30)), ("Skin", C(170, 120, 86))), Held: Axe()),
        ["wizard"] = new("adventurer-man", 1f, Colours: Wear(("Green", C(90, 60, 160)), ("LightGreen", C(70, 45, 130)), ("Hair", C(215, 215, 220)), ("Eyebrows", C(215, 215, 220))), Held: Staff()),
        ["priest"] = new("man-long-sleeves", 0.98f, Colours: Wear(("Shirt", C(240, 240, 235)), ("Pants", C(225, 225, 220)), ("Hair", C(120, 110, 100))), Held: Staff("Palm.R")),
        ["captain"] = new("casual-man", 1.04f, Colours: Wear(("White", C(30, 30, 45)), ("LightBlue", C(150, 30, 30)), ("Hair", C(70, 50, 35)))),
        ["ferryman"] = new("casual-man", 1f, Colours: Wear(("White", C(40, 60, 100)), ("LightBlue", C(80, 65, 50)), ("Hair", C(150, 150, 150)))),

        // You and your companions
        ["warrior"] = new("king", 1f, Held: Sword()),
        ["archer"] = new("adventurer-woman", 1f, Held: Bow()),
        ["cleric"] = new("woman-green-dress", 1f, Colours: Wear(("LimeGreen", C(240, 240, 230)), ("Red", C(210, 170, 60))), Held: Staff()),
        ["mage"] = new("adventurer-man", 1f, Colours: Wear(("Green", C(170, 45, 45)), ("LightGreen", C(120, 30, 30)), ("Hair", C(60, 35, 25))), Held: Staff()),

        // Humanoid foes
        ["bandit"] = new("rogue", 1f, Colours: Wear(("Shirt", C(120, 40, 40)), ("UnderShirt", C(60, 50, 45)), ("Pants", C(40, 35, 35)), ("Hair", C(30, 30, 30))), Held: ShortSword()),
        ["raider"] = new("rogue", 1.02f, Colours: Wear(("Shirt", C(160, 65, 20)), ("UnderShirt", C(40, 30, 30)), ("Pants", C(35, 30, 30)), ("Hair", C(25, 20, 20))), Held: Sword()),
        ["banditlord"] = new("king", 1.05f, Colours: Wear(("Blue", C(150, 25, 25)), ("Metal", C(70, 70, 75)), ("Metal_Dark", C(40, 40, 45)), ("Hair_White", C(25, 25, 25))), Held: Sword()),
        ["goblin"] = new("orc", 0.85f),
        ["hobgoblin"] = new("orc", 0.95f, Colours: Wear(("Orc_Main", C(200, 120, 60)), ("Orc_Secondary", C(150, 80, 40)))),
        ["orc"] = new("orc", 1f, Colours: Wear(("Orc_Main", C(70, 110, 60)), ("Orc_Secondary", C(45, 75, 40)), ("Orc_Hair", C(30, 30, 30)))),
        ["zombie"] = new("zombie", 1f),
        ["mummy"] = new("zombie", 1f, Tint: C(225, 210, 175)),
        ["skeleton"] = new("skeleton", 0.9f),
        ["lizardman"] = new("frog", 0.9f, Tint: C(150, 255, 150)),
        ["swamphag"] = new("woman-in-dress", 0.95f, Colours: Wear(("Dress", C(70, 62, 50)), ("Skin", C(130, 160, 110)), ("Hair", C(175, 175, 165)))),
        ["witchdoctor"] = new("man", 1f, Colours: Wear(("Shirt", C(60, 110, 50)), ("Pants", C(90, 60, 40)), ("Skin", C(170, 120, 86)), ("Hair", C(200, 60, 40))), Held: Staff("Palm.R")),

        // Beasts
        ["rat"] = new("rat", 0.9f, Long: true),
        ["wolf"] = new("wolf", 1f, Long: true),
        ["direwolf"] = new("wolf", 1.1f, Tint: C(110, 100, 115), Long: true),
        ["frostwolf"] = new("wolf", 1f, Tint: C(255, 255, 255), Colours: Wear(("Main", C(225, 232, 240))), Long: true),
        ["hellhound"] = new("wolf", 1.05f, Tint: C(160, 60, 40), Long: true),
        ["panther"] = new("wolf", 1f, Tint: C(70, 65, 80), Long: true),
        ["boar"] = new("pig", 1f, Tint: C(140, 95, 70), Long: true),
        ["spider"] = new("spider", 1f, Long: true),
        ["spiderqueen"] = new("spider", 1.1f, Tint: C(200, 120, 255), Long: true),
        ["scorpion"] = new("spider", 1f, Tint: C(255, 170, 90), Long: true),
        ["crab"] = new("crab", 1f, Long: true),
        ["slime"] = new("slime", 0.8f, Long: true),
        ["bat"] = new("bat", 1f, Long: true),
        ["wasp"] = new("wasp", 1f, Long: true),
        ["bear"] = new("yeti", 1f, Tint: C(150, 105, 70)),
        ["polarbear"] = new("yeti", 1f, Tint: C(255, 255, 255)),
        ["yeti"] = new("yeti", 1f),
        ["ape"] = new("yeti", 1f, Tint: C(110, 85, 70)),

        // Monsters
        ["ogre"] = new("blue-demon", 1f, Colours: Wear(("BlueDemon_Main", C(120, 140, 70)), ("BlueDemon_Secondary", C(90, 105, 55)))),
        ["brute"] = new("blue-demon", 1.05f, Colours: Wear(("BlueDemon_Main", C(150, 110, 80)), ("BlueDemon_Secondary", C(110, 80, 60)))),
        ["shaman"] = new("blue-demon", 0.95f, Colours: Wear(("BlueDemon_Main", C(110, 130, 90)), ("BlueDemon_Secondary", C(100, 50, 130)))),
        ["troll"] = new("blue-demon", 1.05f, Colours: Wear(("BlueDemon_Main", C(100, 120, 110)), ("BlueDemon_Secondary", C(75, 90, 80)))),
        ["marshtroll"] = new("blue-demon", 1.05f, Colours: Wear(("BlueDemon_Main", C(80, 112, 82)), ("BlueDemon_Secondary", C(60, 85, 60)))),
        ["boglurker"] = new("blue-demon", 1f, Colours: Wear(("BlueDemon_Main", C(70, 92, 60)), ("BlueDemon_Secondary", C(60, 52, 40)))),
        ["ogreking"] = new("blue-demon", 1.1f, Colours: Wear(("BlueDemon_Main", C(140, 120, 60)), ("BlueDemon_Secondary", C(120, 30, 30)))),
        ["hrimfang"] = new("blue-demon", 1.22f, Colours: Wear(("BlueDemon_Main", C(95, 145, 215)), ("BlueDemon_Secondary", C(40, 45, 80)))),
        ["icewolf"] = new("wolf", 1.1f, Tint: C(200, 225, 255), Colours: Wear(("Main", C(185, 215, 245))), Long: true),
        ["frostwisp"] = new("ghost", 0.75f, Tint: C(200, 245, 255)),
        ["ashimp"] = new("winged-demon", 0.75f, Tint: C(120, 105, 100)),
        ["lavahound"] = new("wolf", 1.1f, Tint: C(90, 55, 40), Colours: Wear(("Main", C(60, 40, 35))), Long: true),
        ["forgeguardian"] = new("king", 1.15f, Colours: Wear(("Blue", C(60, 25, 20)), ("Metal", C(55, 50, 55)), ("Metal_Dark", C(30, 26, 30)), ("Hair_White", C(20, 18, 18))), Held: Sword()),
        ["morvanna"] = new("woman-in-dress", 1.05f, Colours: Wear(("Dress", C(130, 20, 30)), ("Hair", C(25, 18, 18)), ("Skin", C(230, 205, 195))), Held: Staff()),
        ["oldgnasher"] = new("dragon", 1.6f, Colours: Wear(("Main", C(45, 115, 120)), ("Belly", C(190, 200, 160)), ("Wings", C(30, 75, 85))), Long: true),
        ["cinderqueen"] = new("dragon", 1.3f, Colours: Wear(("Main", C(175, 55, 25)), ("Belly", C(255, 175, 50)), ("Wings", C(95, 30, 20))), Long: true),
        ["frostgiant"] = new("blue-demon", 1.1f, Colours: Wear(("BlueDemon_Main", C(130, 170, 210)), ("BlueDemon_Secondary", C(80, 100, 140)))),
        ["golem"] = new("giant", 1f, Tint: C(170, 165, 160)),
        ["magmagolem"] = new("giant", 1f, Tint: C(150, 80, 60)),
        ["wraith"] = new("ghost", 1f, Tint: C(200, 210, 255)),
        ["wraithlord"] = new("ghost", 1.1f),
        ["frostwraith"] = new("ghost", 1f, Tint: C(170, 220, 255)),
        ["djinn"] = new("ghost", 1f, Tint: C(120, 170, 255)),
        ["harpy"] = new("winged-demon", 1f, Tint: C(220, 180, 140)),
        ["fireimp"] = new("winged-demon", 0.9f),
        ["wyvern"] = new("dragon", 1f, Tint: C(120, 200, 130), Long: true),
        ["dunedrake"] = new("dragon", 1f, Tint: C(230, 180, 110), Long: true),
        ["firewyrm"] = new("dragon", 1.1f, Tint: C(255, 110, 70), Long: true),
    };

    /// <summary>A loaded model and the animations it plays.</summary>
    sealed class CharacterModel
    {
        public required GltfFigure Fig;
        public required CharacterSpec Spec;
        public int Idle, Walk, Attack;
        public float Height, Long;   // model units: standing height, and length along the ground
        public GltfFigure? Item;     // what it holds, and the hand bone holding it
        public int Hand = -1;
    }

    readonly Dictionary<string, CharacterModel?> characterModels = new();
    static readonly Dictionary<string, byte[]?> characterFiles = new();

    static byte[]? CharacterFile(string name)
    {
        if (characterFiles.TryGetValue(name, out var b)) return b;
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Characters/" + name + ".glb");
        if (s != null) { b = new byte[s.Length]; s.ReadExactly(b); }
        return characterFiles[name] = b;
    }

    /// <summary>The 3D model for a sprite key, loaded the first time it is needed; null to draw it the old way.</summary>
    CharacterModel? CharacterModelFor(string key)
    {
        if (classicFigures) return null;
        if (characterModels.TryGetValue(key, out var cm)) return cm;
        cm = null;
        if (CharacterSpecs.TryGetValue(key, out var spec) && CharacterFile(spec.File) is { } bytes)
        {
            try
            {
                var cols = spec.Colours;
                var fig = new GltfFigure(bytes, cols == null ? null : (mat, col) =>
                {
                    foreach (var (m, c) in cols) if (m.Equals(mat, StringComparison.OrdinalIgnoreCase)) return c;
                    return col;
                });
                cm = new CharacterModel
                {
                    Fig = fig, Spec = spec,
                    Idle = fig.FindAnim("Idle", "Flying_Idle", "Flying", "Walk"),
                    Walk = fig.FindAnim("Walk", "Fast_Flying", "Flying", "Run"),
                    Attack = fig.FindAnim("SwordSlash", "Sword_Slash", "Weapon", "Attack", "Dagger_Attack", "Punch", "Headbutt"),
                    Height = MathF.Max(fig.Max.Y - fig.Min.Y, 1e-3f),
                    Long = MathF.Max(fig.Max.X - fig.Min.X, fig.Max.Z - fig.Min.Z),
                };
                if (spec.Held is { } held && fig.FindNode(held.Bone) is int hand and >= 0 && CharacterFile(held.File) is { } itemBytes)
                {
                    cm.Item = new GltfFigure(itemBytes);
                    cm.Hand = hand;
                }
            }
            catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or IndexOutOfRangeException or ArgumentException or KeyNotFoundException or InvalidOperationException)
            {
                cm = null; // a model that won't load: fall back to the old figure
            }
        }
        characterModels[key] = cm;
        return cm;
    }

    /// <summary>Loads every character model up front, so nothing stutters the first time a creature appears.</summary>
    void LoadCharacterModels()
    {
        foreach (var key in CharacterSpecs.Keys) CharacterModelFor(key);
    }

    void UnloadCharacterModels()
    {
        foreach (var cm in characterModels.Values) { cm?.Fig.Unload(); cm?.Item?.Unload(); }
        characterModels.Clear();
    }

    /// <summary>
    /// Draws a character's 3D model with its feet at <paramref name="foot"/>, about <paramref name="size"/> tall, facing
    /// <paramref name="angle"/>. It walks in step with <paramref name="step"/> (eased into standing still), idles
    /// otherwise, and plays its attack for a moment after <paramref name="attackAge"/> seconds ago (negative: no attack).
    /// </summary>
    void DrawCharacterModel(CharacterModel cm, Vector3 foot, float size, float angle, Color col, float squash, Step step, float attackAge, float seed)
    {
        var fig = cm.Fig;
        float h = cm.Spec.Long ? MathF.Max(cm.Height, cm.Long * 0.55f) : cm.Height;
        float s = size * cm.Spec.Height / h;

        float idleT = time + seed * 0.37f;
        float walkT = step.Phase / MathF.Tau * fig.Duration(cm.Walk);
        // Walking when moving; strikes override both for their length (then blend back out).
        int a1 = cm.Idle; float t1 = idleT, blend = 0f; int a2 = cm.Walk; float t2 = walkT;
        if (cm.Walk >= 0 && cm.Walk != cm.Idle) blend = Math.Clamp(step.Amp, 0f, 1f);
        float atkLen = MathF.Min(fig.Duration(cm.Attack), 0.9f);
        if (cm.Attack >= 0 && attackAge >= 0f && attackAge < atkLen)
        {
            // Play the strike at whatever speed fits it into atkLen, easing it in and out.
            float k = attackAge / atkLen;
            float w = MathF.Min(1f, MathF.Min(k, 1f - k) * 6f);
            if (blend > 0.5f) { a1 = cm.Walk; t1 = walkT; }
            a2 = cm.Attack; t2 = k * fig.Duration(cm.Attack) * 0.999f; blend = w;
        }
        fig.Pose(a1, t1, a2, t2, blend);

        var mtx = Raymath.MatrixMultiply(Raymath.MatrixMultiply(Raymath.MatrixMultiply(
            Raymath.MatrixTranslate(0, -fig.Min.Y, 0),
            Raymath.MatrixScale(s, s * squash, s)), Raymath.MatrixRotateY(angle)), Raymath.MatrixTranslate(foot.X, foot.Y, foot.Z));
        if (cm.Spec.Tint is Color t) col = C(col.R * t.R / 255, col.G * t.G / 255, col.B * t.B / 255);
        DrawLit(fig.Mesh, mtx, col);

        if (cm.Item is { } item && cm.Spec.Held is { } held)
        {
            // The hand bone's position and direction (its scale taken out), in model space.
            var m = fig.NodeTransform(cm.Hand);
            var ax = Vector3.Normalize(new Vector3(m.M11, m.M12, m.M13));
            var ay = Vector3.Normalize(new Vector3(m.M21, m.M22, m.M23));
            var az = Vector3.Normalize(new Vector3(m.M31, m.M32, m.M33));
            var hand = new Matrix4x4(ax.X, ax.Y, ax.Z, 0, ay.X, ay.Y, ay.Z, 0, az.X, az.Y, az.Z, 0, m.M41, m.M42, m.M43, 1);
            float len = MathF.Max(item.Max.Y - item.Min.Y, 1e-3f), grip = item.Min.Y + held.Grip * len;
            const float Deg = MathF.PI / 180f;
            var turn = heldTurnTest ?? held.Turn;
            var inHand = Matrix4x4.CreateTranslation(0, -grip, 0) * Matrix4x4.CreateScale(held.Length * cm.Height / len)
                * Matrix4x4.CreateRotationX(turn.X * Deg) * Matrix4x4.CreateRotationY(turn.Y * Deg) * Matrix4x4.CreateRotationZ(turn.Z * Deg);
            DrawLit(item.Mesh, ToRaylib(inHand * hand * FromRaylib(mtx)), col);
        }
    }

    // Raylib-cs keeps raylib's matrices in System.Numerics' type but laid out the other way round (column vectors);
    // these turn one form into the other (checked once, by where a translation ends up).
    static readonly Vector3? heldTurnTest = Environment.GetEnvironmentVariable("OGREFALLS_HELD_TURN") is string ht ? new Vector3(ht.Split(',').Select(float.Parse).ToArray()) : null;
    static readonly bool raylibTransposed = Raymath.MatrixTranslate(1, 2, 3).M41 != 1f;
    static Matrix4x4 ToRaylib(Matrix4x4 m) => raylibTransposed ? Matrix4x4.Transpose(m) : m;
    static Matrix4x4 FromRaylib(Matrix4x4 m) => raylibTransposed ? Matrix4x4.Transpose(m) : m;
}
