using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>
    /// Plays the game's sounds (the raylib Sfx player). Every sound is made from numbers by <see cref="Sfx"/> on a
    /// background thread when the game starts, so there are no audio files; until they're ready, nothing plays.
    /// Each sound has a few takes that alternate, an echoing copy for caves and dungeons, and the two 16-second
    /// background loops (outdoors, underground). V cycles all sound, no music, silent; - and = set the volume.
    /// </summary>
    static class Sounds
    {
        sealed class Bank { public AudioClip[] Dry, Cave; public int Next; }

        static readonly Dictionary<Snd, Bank> banks = new Dictionary<Snd, Bank>();
        static Task<(Snd Id, float[][] Dry, float[][] Cave)[]> making;
        static Task<(float[] Out, float[] Under)> makingLoops;
        static readonly List<AudioSource> voices = new List<AudioSource>();
        static AudioSource outLoop, underLoop;
        static GameObject host;
        static bool outdoor = true;
        static readonly System.Random jitter = new System.Random();

        /// <summary>0 = everything on, 1 = music off, 2 = silent.</summary>
        public static int Mode { get; private set; }
        public static int Volume { get; private set; } = 80;
        public static string ModeName => Mode switch { 0 => "on", 1 => "no music", _ => "off" };
        public static bool Ready => banks.Count > 0;

        /// <summary>Starts making the sounds (call once; batch-mode tests skip it).</summary>
        public static void Start(int mode, int volume)
        {
            Mode = Mathf.Clamp(mode, 0, 2);
            Volume = Mathf.Clamp(volume / 10 * 10, 0, 100);
            if (making != null) return;
            making = Task.Run(Sfx.RenderAll);
            makingLoops = Task.Run(() => (Sfx.OutdoorAmbience(), Sfx.Ambience()));
        }

        static AudioClip Clip(string name, float[] samples)
        {
            var c = AudioClip.Create(name, samples.Length, 1, Sfx.Rate, false);
            c.SetData(samples, 0);
            return c;
        }

        /// <summary>Call every frame: turns the finished sounds into clips, and keeps the volumes right.</summary>
        public static void Update()
        {
            if (making != null && making.IsCompleted && banks.Count == 0)
            {
                if (making.IsFaulted) { Debug.LogWarning("OgreFalls: couldn't make the sounds: " + making.Exception?.GetBaseException().Message); making = null; return; }
                foreach (var (id, dry, cave) in making.Result)
                {
                    var b = new Bank { Dry = new AudioClip[dry.Length], Cave = new AudioClip[cave.Length] };
                    for (int i = 0; i < dry.Length; i++) b.Dry[i] = Clip(id + "-" + i, dry[i]);
                    for (int i = 0; i < cave.Length; i++) b.Cave[i] = Clip(id + "-cave-" + i, cave[i]);
                    banks[id] = b;
                }
                Host();
            }
            if (makingLoops != null && makingLoops.IsCompleted && outLoop == null && !makingLoops.IsFaulted)
            {
                var (o, u) = makingLoops.Result;
                Host();
                outLoop = Loop(Clip("outdoors", o));
                underLoop = Loop(Clip("underground", u));
            }
            AudioListener.volume = Mode == 2 ? 0f : Volume / 100f;
            if (outLoop != null)
            {
                float music = Mode == 0 ? 0.85f * 0.6f : 0f;   // the raylib loops sit under the effects
                outLoop.volume = outdoor ? music : 0f;
                underLoop.volume = outdoor ? 0f : music;
            }
        }

        static void Host()
        {
            if (host != null) return;
            host = new GameObject("Sounds");
            Object.DontDestroyOnLoad(host);
            for (int i = 0; i < 24; i++)
            {
                var s = host.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                voices.Add(s);
            }
        }

        static AudioSource Loop(AudioClip clip)
        {
            var s = host.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.playOnAwake = false;
            s.volume = 0f;
            s.Play();
            return s;
        }

        /// <summary>Outdoors (and in houses) the sounds are dry and the outdoor music plays; underground they echo.</summary>
        public static void SetOutdoor(bool on) => outdoor = on;

        public static void Toggle() => Mode = (Mode + 1) % 3;
        public static void Louder(int by) => Volume = Mathf.Clamp(Volume + by, 0, 100);

        public static void Play(Snd id, float volume = 1f, float pitchJitter = 0.06f, float pitch = 1f)
        {
            if (Mode == 2 || !banks.TryGetValue(id, out var bank)) return;
            var takes = outdoor ? bank.Dry : bank.Cave;
            var clip = takes[bank.Next++ % takes.Length];
            AudioSource free = null;
            foreach (var v in voices) if (!v.isPlaying) { free = v; break; }
            if (free == null) { free = voices[0]; voices.RemoveAt(0); voices.Add(free); }   // all busy: cut off the oldest
            free.clip = clip;
            free.volume = volume * (0.9f + (float)jitter.NextDouble() * 0.1f);
            free.pitch = pitch * (1f + ((float)jitter.NextDouble() * 2f - 1f) * pitchJitter);
            free.Play();
        }

        // What each class's weapon and each creature sounds like (GamePlay.SwingSound, MeleeHitSound, DeathSound,
        // Realtime.AttackSound).
        public static Snd Swing(PartyClass c) => c switch
        {
            PartyClass.Warrior => Snd.SwordSwing, PartyClass.Cleric => Snd.MaceSwing, _ => Snd.LightSwing,
        };

        public static Snd MeleeHit(PartyClass c) => c switch
        {
            PartyClass.Warrior => Snd.Cleave, PartyClass.Cleric => Snd.MaceHit, PartyClass.Mage => Snd.StaffHit, _ => Snd.KnifeHit,
        };

        public static Snd Death(Enemy e) => e.Def.Key switch
        {
            "rat" or "wolf" or "direwolf" or "frostwolf" or "icewolf" or "hellhound" or "lavahound" or "boar" or "bat" or "panther"
                or "bear" or "polarbear" or "ape" or "yeti" => Snd.Yelp,
            "skeleton" => Snd.Rattle,
            "slime" or "leech" or "boglurker" => Snd.Splat,
            "spider" or "spiderqueen" or "scorpion" or "wasp" or "harpy" or "sandviper" or "python" or "seaserpent" or "oldgnasher" or "crab" => Snd.Screech,
            "golem" or "magmagolem" or "forgeguardian" or "firecrystal" => Snd.Crumble,
            "wraith" or "wraithlord" or "frostwraith" or "frostwisp" or "djinn" or "fireimp" or "ashimp" or "salamander" or "cinderqueen" or "morvanna" => Snd.Fade,
            _ => Snd.Groan,
        };

        public static Snd Attack(Enemy e) => e.Def.Key switch
        {
            "rat" or "wolf" or "direwolf" or "frostwolf" or "icewolf" or "hellhound" or "lavahound" or "boar" or "bat" or "seaserpent"
                or "wyvern" or "dunedrake" or "firewyrm" or "salamander" or "cinderqueen" or "oldgnasher" => Snd.Bite,
            "goblin" or "bandit" or "raider" or "banditlord" or "skeleton" or "orc" or "hobgoblin" or "lizardman" or "witchdoctor" => Snd.Slash,
            "golem" or "magmagolem" or "forgeguardian" or "troll" or "marshtroll" or "ogre" or "brute" or "ogreking" or "shaman"
                or "frostgiant" or "yeti" or "ape" or "hrimfang" => Snd.Smash,
            "spider" or "spiderqueen" or "scorpion" or "wasp" => Snd.Sting,
            "slime" or "leech" or "boglurker" => Snd.Squelch,
            "wraith" or "wraithlord" or "frostwraith" or "frostwisp" or "djinn" => Snd.Wail,
            "sandviper" or "python" => Snd.Hiss,
            _ => Snd.Claw,
        };
    }
}
