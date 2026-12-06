using Raylib_cs;

namespace OgreFalls;

enum Snd { Step, Bump, Swing, Hit, Hurt, Coin, Pickup, Potion, LevelUp, Door, Trap, Secret, Bow, Fireball, Boom, Stairs, Death, Victory, Roar, Thunder,
    // Enemy attacks (added at the end so the numbers sent over co-op don't shift).
    Bite, Claw, Smash, Slash, Sting, Squelch, Wail, Hiss,
    // Your attacks: a swing for each kind of weapon, and what it sounds like when it lands.
    SwordSwing, MaceSwing, LightSwing, Cleave, MaceHit, StaffHit, KnifeHit, ArrowHit, Sizzle, Crit,
    // Enemy deaths.
    Yelp, Groan, Rattle, Splat, Screech, Crumble, Fade,
    // Picking things up.
    CoinJingle, BottleClink, ArrowRattle, ScrollRustle, ChestOpen, Treasure }

/// <summary>
/// Every sound is synthesised at startup from oscillators, filtered noise, resonators and plucked strings,
/// so the game ships without audio files.
/// Each effect is made in a few slightly different takes, and each take has spare voices, so the same sound
/// can overlap itself (three wolves biting at once) without cutting off. Every take also has an echoing
/// "cave" copy that plays underground. The background music loops are 16 seconds long and seamless.
/// </summary>
static unsafe class Sfx
{
    public const int Rate = 44100;
    const float Tau = MathF.PI * 2f;
    const int Sine = 0, Tri = 1, Saw = 2, Square = 3;
    const int Lp = 0, Bp = 1, Hp = 2;
    /// <summary>How many voices each take gets, so a sound can overlap itself.</summary>
    const int VoicesPerTake = 2;

    /// <summary>All the takes of one sound and their voices. Plays whichever voice is free, so takes alternate.</summary>
    sealed class Bank
    {
        public readonly List<Sound> Takes = new(), Voices = new();
        int next;

        public Sound Take()
        {
            int n = Voices.Count;
            for (int k = 0; k < n; k++)
            {
                int i = (next + k) % n;
                if (!Raylib.IsSoundPlaying(Voices[i])) { next = (i + 1) % n; return Voices[i]; }
            }
            var s = Voices[next];          // all busy: cut off the oldest one
            next = (next + 1) % n;
            Raylib.StopSound(s);
            return s;
        }
    }

    static readonly Dictionary<Snd, Bank> dryBanks = new(), caveBanks = new();
    // Sounds are made on several threads at once, each with its own random numbers (seeded, so they never change).
    [ThreadStatic] static Random? rng;
    static Random synth => rng ??= new Random(2024);
    static readonly Random jitter = new();
    static Music ambienceUnder, ambienceOut;
    static bool ready, hasAmbience, outdoorNow = true;

    /// <summary>0 = everything on, 1 = music off (effects and voices still play), 2 = all sound off.</summary>
    public static int Mode { get; private set; }
    public static bool Enabled => Mode != 2;
    public static bool MusicOn => Mode == 0;
    public static string ModeName => Mode switch { 0 => "on", 1 => "no music", _ => "off" };

    /// <summary>Master volume in percent (music and effects together), 0-100 in steps of 10. The - and = keys.</summary>
    public static int Volume { get; private set; } = 80;

    public static void SetVolume(int percent)
    {
        Volume = Math.Clamp(percent / 10 * 10, 0, 100);
        if (ready) Raylib.SetMasterVolume(Enabled ? Volume / 100f : 0f);
    }

    /// <summary>
    /// Every effect, the recipe that makes it, and how loud it should sit in the mix
    /// (1 = as loud as anything gets; every sound is first matched for loudness, then scaled by this).
    /// </summary>
    static readonly (Snd Id, Func<float[]> Make, float Level)[] Recipes =
    {
        (Snd.Step, Step, 0.35f), (Snd.Bump, Bump, 0.6f), (Snd.Swing, Swing, 0.5f), (Snd.Hit, Hit, 0.85f),
        (Snd.Hurt, Hurt, 0.9f), (Snd.Coin, Coin, 0.55f), (Snd.Pickup, Pickup, 0.55f), (Snd.Potion, Potion, 0.65f),
        (Snd.LevelUp, LevelUp, 0.75f), (Snd.Door, Door, 0.7f), (Snd.Trap, Trap, 0.85f), (Snd.Secret, Secret, 0.6f),
        (Snd.Bow, Bow, 0.7f), (Snd.Fireball, FireCast, 0.8f), (Snd.Boom, Boom, 1f), (Snd.Stairs, Stairs, 0.6f),
        (Snd.Death, Death, 0.75f), (Snd.Victory, Victory, 0.8f), (Snd.Roar, Roar, 1f), (Snd.Thunder, Thunder, 1f),
        (Snd.Bite, Bite, 0.8f), (Snd.Claw, Claw, 0.75f), (Snd.Smash, Smash, 0.95f), (Snd.Slash, Slash, 0.8f),
        (Snd.Sting, Sting, 0.6f), (Snd.Squelch, Squelch, 0.75f), (Snd.Wail, Wail, 0.7f), (Snd.Hiss, Hiss, 0.6f),
        (Snd.SwordSwing, SwordSwing, 0.5f), (Snd.MaceSwing, MaceSwing, 0.55f), (Snd.LightSwing, LightSwing, 0.42f),
        (Snd.Cleave, Cleave, 0.85f), (Snd.MaceHit, MaceHit, 0.9f), (Snd.StaffHit, StaffHit, 0.75f),
        (Snd.KnifeHit, KnifeHit, 0.7f), (Snd.ArrowHit, ArrowHit, 0.75f), (Snd.Sizzle, Sizzle, 0.6f), (Snd.Crit, Crit, 0.75f),
        (Snd.Yelp, Yelp, 0.75f), (Snd.Groan, Groan, 0.7f), (Snd.Rattle, Rattle, 0.75f), (Snd.Splat, Splat, 0.75f),
        (Snd.Screech, Screech, 0.5f), (Snd.Crumble, Crumble, 0.75f), (Snd.Fade, Fade, 0.7f),
        (Snd.CoinJingle, CoinJingle, 0.55f), (Snd.BottleClink, BottleClink, 0.55f), (Snd.ArrowRattle, ArrowRattle, 0.55f),
        (Snd.ScrollRustle, ScrollRustle, 0.5f), (Snd.ChestOpen, ChestOpen, 0.7f), (Snd.Treasure, Treasure, 0.7f),
    };

    /// <summary>
    /// Makes every effect: three takes of each (two for long ones), each in a dry version for outdoors
    /// and an echoing one for caves and dungeons. Needs no audio device.
    /// </summary>
    public static (Snd Id, float[][] Dry, float[][] Cave)[] RenderAll()
    {
        var result = new (Snd, float[][], float[][])[Recipes.Length];
        Parallel.For(0, Recipes.Length, r =>
        {
            var (id, make, level) = Recipes[r];
            var dry = new List<float[]>();
            int takes = 3;
            for (int v = 0; v < takes; v++)
            {
                rng = new Random(7919 * ((int)id + 1) + v);
                dry.Add(Finish(make(), level));
                if (v == 0 && dry[0].Length > Rate * 0.8f) takes = 2;
            }
            result[r] = (id, dry.ToArray(), dry.Select(Cave).ToArray());
        });
        rng = null;
        return result;
    }

    public static void Init()
    {
        Raylib.InitAudioDevice();
        ready = Raylib.IsAudioDeviceReady();
        if (!ready) return;

        foreach (var (id, dry, cave) in RenderAll())
        {
            dryBanks[id] = Load(dry);
            caveBanks[id] = Load(cave);
        }

        try
        {
            rng = new Random(2024);
            ambienceUnder = LoadLoop("ogrefalls_under.wav", Ambience(), 0.85f);
            ambienceOut = LoadLoop("ogrefalls_outdoor.wav", OutdoorAmbience(), 0.85f);
            rng = null;
            Raylib.PlayMusicStream(outdoorNow ? ambienceOut : ambienceUnder);
            hasAmbience = true;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static Bank Load(float[][] takes)
    {
        var bank = new Bank();
        foreach (var t in takes) bank.Takes.Add(ToSound(t));
        // Voices go take 1, take 2, take 3, take 1 again... so back-to-back plays use different takes.
        for (int c = 0; c < VoicesPerTake; c++)
            foreach (var t in bank.Takes) bank.Voices.Add(c == 0 ? t : Raylib.LoadSoundAlias(t));
        return bank;
    }

    static Sound ToSound(float[] samples)
    {
        var pcm = ToPcm(samples);
        fixed (short* p = pcm)
        {
            var w = new Wave { SampleCount = (uint)pcm.Length, SampleRate = Rate, SampleSize = 16, Channels = 1, Data = p };
            return Raylib.LoadSoundFromWave(w); // raylib copies the samples
        }
    }

    static Music LoadLoop(string file, float[] samples, float volume)
    {
        string path = Path.Combine(Path.GetTempPath(), file);
        File.WriteAllBytes(path, ToWav(samples));
        var music = Raylib.LoadMusicStream(path);
        Raylib.SetMusicVolume(music, volume);
        return music;
    }

    /// <summary>
    /// Switches between the outdoor (minor-key pad and lute) and underground (drone, drum, bell, drips) loops.
    /// Effects echo underground.
    /// </summary>
    public static void SetAmbience(bool outdoor)
    {
        if (outdoor == outdoorNow) return;
        outdoorNow = outdoor;
        if (!hasAmbience) return;
        Raylib.StopMusicStream(outdoor ? ambienceUnder : ambienceOut);
        Raylib.PlayMusicStream(outdoor ? ambienceOut : ambienceUnder);
    }

    /// <summary>Co-op host: told about every sound played, so the guest can hear it too.</summary>
    public static Action<Snd, float>? Echo;

    public static void Play(Snd id, float volume = 1f, float pitchJitter = 0.06f, float pitch = 1f)
    {
        Echo?.Invoke(id, volume);
        if (!ready || !Enabled || !(outdoorNow ? dryBanks : caveBanks).TryGetValue(id, out var bank)) return;
        var s = bank.Take();
        Raylib.SetSoundVolume(s, volume * (0.9f + jitter.NextSingle() * 0.1f));
        Raylib.SetSoundPitch(s, pitch * (1f + (jitter.NextSingle() * 2f - 1f) * pitchJitter));
        Raylib.PlaySound(s);
    }

    /// <summary>The V key: all sound on, then music off, then silent, then back to all on.</summary>
    public static void Toggle() => SetMode((Mode + 1) % 3);

    public static void SetMode(int mode)
    {
        Mode = Math.Clamp(mode, 0, 2);
        if (!ready) return;
        Raylib.SetMasterVolume(Enabled ? Volume / 100f : 0f);
        if (hasAmbience)
        {
            float v = MusicOn ? 0.85f : 0f;
            Raylib.SetMusicVolume(ambienceUnder, v);
            Raylib.SetMusicVolume(ambienceOut, v);
        }
    }

    public static void Update()
    {
        if (hasAmbience) Raylib.UpdateMusicStream(outdoorNow ? ambienceOut : ambienceUnder);
    }

    public static void Shutdown()
    {
        if (!ready) return;
        foreach (var bank in dryBanks.Values.Concat(caveBanks.Values))
        {
            foreach (var v in bank.Voices.Skip(bank.Takes.Count)) Raylib.UnloadSoundAlias(v); // aliases first
            foreach (var t in bank.Takes) Raylib.UnloadSound(t);
        }
        if (hasAmbience) { Raylib.UnloadMusicStream(ambienceUnder); Raylib.UnloadMusicStream(ambienceOut); }
        Raylib.CloseAudioDevice();
    }

    // ------------------------------------------------------------------ finishing: loudness, echo

    /// <summary>
    /// Matches every sound for loudness (by its loudest 30 ms, ignoring deep bass the ear barely hears),
    /// scales it by its mix level, rounds off peaks gently instead of clipping, and trims silence.
    /// </summary>
    static float[] Finish(float[] b, float level)
    {
        // Take out DC and sub-bass rumble below ~30 Hz.
        float hpA = MathF.Exp(-Tau * 30f / Rate), y = 0, prev = 0;
        for (int i = 0; i < b.Length; i++) { y = hpA * (y + b[i] - prev); prev = b[i]; b[i] = y; }

        // Soften the very top end (gently, from about 5 kHz) so nothing is piercing, and ease in over 1 ms so nothing clicks.
        var soft = new Svf();
        for (int i = 0; i < b.Length; i++) b[i] = soft.Run(b[i], 5000f, 0.6f, Lp);
        int ease = Math.Min(b.Length, Rate / 1000);
        for (int i = 0; i < ease; i++) b[i] *= i / (float)ease;

        // Loudness, measured through a gentle bass cut (~150 Hz) the way the ear weighs it.
        float wA = MathF.Exp(-Tau * 150f / Rate), wy = 0, wp = 0;
        int win = Rate * 30 / 1000;
        var sq = new double[b.Length];
        for (int i = 0; i < b.Length; i++) { wy = wA * (wy + b[i] - wp); wp = b[i]; sq[i] = wy * wy; }
        double sum = 0, loudest = 0;
        for (int i = 0; i < b.Length; i++)
        {
            sum += sq[i];
            if (i >= win) sum -= sq[i - win];
            loudest = Math.Max(loudest, sum / win);
        }
        float rms = (float)Math.Sqrt(loudest);
        if (rms > 1e-6f)
        {
            float gain = 0.16f * level / rms;
            for (int i = 0; i < b.Length; i++) b[i] *= gain;
        }
        SoftLimit(b);
        return Trim(b);
    }

    /// <summary>Leaves quiet samples alone and rounds anything above 0.7 smoothly towards 0.95.</summary>
    static void SoftLimit(float[] b)
    {
        for (int i = 0; i < b.Length; i++)
        {
            float a = MathF.Abs(b[i]);
            if (a > 0.7f) b[i] = MathF.Sign(b[i]) * (0.7f + 0.25f * MathF.Tanh((a - 0.7f) / 0.25f));
        }
    }

    /// <summary>Cuts trailing silence, with a short fade so nothing clicks.</summary>
    static float[] Trim(float[] b)
    {
        int end = b.Length;
        while (end > 1 && MathF.Abs(b[end - 1]) < 0.0015f) end--;
        end = Math.Min(b.Length, end + Rate / 100);
        var o = b[..end];
        int fade = Math.Min(o.Length, Rate / 200);
        for (int i = 0; i < fade; i++) o[o.Length - 1 - i] *= i / (float)fade;
        return o;
    }

    // Freeverb's tunings (Jezar's public-domain design): eight damped echoes into four smearing filters.
    static readonly int[] CombLen = { 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 };
    static readonly int[] SmearLen = { 556, 441, 341, 225 };

    /// <summary>The same sound in a stone cave: a short gap, then a dark echoing tail about a second long.</summary>
    static float[] Cave(float[] dry)
    {
        const float feedback = 0.82f, damp = 0.3f, wet = 0.22f;
        int pre = (int)(0.02f * Rate), tail = (int)(1.2f * Rate);
        var o = new float[dry.Length + tail];
        var combs = CombLen.Select(l => new float[l]).ToArray();
        var smears = SmearLen.Select(l => new float[l]).ToArray();
        var store = new float[combs.Length];
        var ci = new int[combs.Length];
        var si = new int[smears.Length];
        for (int i = 0; i < o.Length; i++)
        {
            int j = i - pre;
            float x = (j >= 0 && j < dry.Length ? dry[j] : 0f) * 0.03f, s = 0;
            for (int c = 0; c < combs.Length; c++)
            {
                float y = combs[c][ci[c]];
                s += y;
                store[c] = y * (1f - damp) + store[c] * damp;
                combs[c][ci[c]] = x + store[c] * feedback;
                if (++ci[c] == combs[c].Length) ci[c] = 0;
            }
            for (int a = 0; a < smears.Length; a++)
            {
                float bo = smears[a][si[a]], y = bo - s;
                smears[a][si[a]] = s + bo * 0.5f;
                s = y;
                if (++si[a] == smears[a].Length) si[a] = 0;
            }
            o[i] = (i < dry.Length ? dry[i] : 0f) + s * 3f * wet;
        }
        SoftLimit(o);
        return Trim(o);
    }

    // ------------------------------------------------------------------ synthesis helpers

    static float[] Buf(float seconds) => new float[(int)(seconds * Rate)];
    static float Noise() => synth.NextSingle() * 2f - 1f;
    static float Rnd(float lo, float hi) => lo + synth.NextSingle() * (hi - lo);

    /// <summary>Smooths the jump in a saw or square wave so it doesn't alias into a harsh, buzzy fizz.</summary>
    static float Blep(float t, float dt)
    {
        if (dt <= 0f) return 0f;
        dt = MathF.Min(dt, 0.5f);
        if (t < dt) { t /= dt; return t + t - t * t - 1f; }
        if (t > 1f - dt) { t = (t - 1f) / dt; return t * t + t + t + 1f; }
        return 0f;
    }

    static float Osc(int type, double phase, float dt)
    {
        float f = (float)(phase - Math.Floor(phase));
        switch (type)
        {
            case Sine: return MathF.Sin(Tau * f);
            case Tri: return 4f * MathF.Abs(f - 0.5f) - 1f;
            case Saw: return 2f * f - 1f - Blep(f, dt);
            default:
                float g = f + 0.5f; g -= MathF.Floor(g);
                return (f < 0.5f ? 1f : -1f) + Blep(f, dt) - Blep(g, dt);
        }
    }

    static float Env(float t, float dur, float attack, float decay) =>
        MathF.Min(1f, t / MathF.Max(attack, 0.0015f)) * MathF.Exp(-t * decay) * Math.Clamp((dur - t) / 0.01f, 0f, 1f);

    static void Tone(float[] b, float start, float dur, Func<float, float> freq, int type, float vol, float decay, float attack = 0.004f)
    {
        int s0 = (int)(start * Rate), n = (int)(dur * Rate);
        double phase = 0;
        for (int i = 0; i < n && s0 + i < b.Length; i++)
        {
            float t = i / (float)Rate, f = freq(t);
            phase += f / Rate;
            b[s0 + i] += Osc(type, phase, MathF.Abs(f) / Rate) * vol * Env(t, dur, attack, decay);
        }
    }

    /// <summary>The one-pole filter settings below were tuned at 22,050 Hz; this keeps their cutoff the same at today's rate.</summary>
    static float OnePole(float a) => 1f - MathF.Pow(1f - Math.Clamp(a, 0f, 1f), 22050f / Rate);

    /// <summary>One-pole low-passed noise; lower <paramref name="lp"/> = darker, rumblier.</summary>
    static void NoiseBurst(float[] b, float start, float dur, float lp, float vol, float decay, float attack = 0.002f)
    {
        int s0 = (int)(start * Rate), n = (int)(dur * Rate);
        float a = OnePole(lp), y = 0, gain = 0.6f / MathF.Sqrt(a);
        for (int i = 0; i < n && s0 + i < b.Length; i++)
        {
            float t = i / (float)Rate;
            y += (Noise() - y) * a;
            b[s0 + i] += y * gain * vol * Env(t, dur, attack, decay);
        }
    }

    /// <summary>A state-variable filter (Simper's): low-, band- or high-pass, with a cutoff that can move every sample.</summary>
    sealed class Svf
    {
        float ic1, ic2;

        public float Run(float x, float fc, float q, int mode)
        {
            float g = MathF.Tan(MathF.PI * Math.Clamp(fc, 20f, Rate * 0.45f) / Rate), k = 1f / q;
            float a1 = 1f / (1f + g * (g + k)), a2 = g * a1, a3 = g * a2;
            float v3 = x - ic2, v1 = a1 * ic1 + a2 * v3, v2 = ic2 + a2 * ic1 + a3 * v3;
            ic1 = 2f * v1 - ic1;
            ic2 = 2f * v2 - ic2;
            return mode switch { Lp => v2, Bp => v1 * k, _ => x - k * v1 - v2 };
        }
    }

    /// <summary>Makes up for a narrow filter letting through less of the noise, so <c>vol</c> means about the same at any width.</summary>
    static float BandGain(float fc, float q) => MathF.Min(40f, MathF.Sqrt(q * Rate * 0.5f / MathF.Max(fc, 20f))) * 0.5f;

    /// <summary>Noise shaped by an envelope, then filtered (so a narrow band rings on a little, like a real object).</summary>
    static void Band(float[] b, float start, float dur, Func<float, float> fc, float q, float vol, float decay, float attack = 0.002f, int mode = Bp)
    {
        var f = new Svf();
        int s0 = (int)(start * Rate), n = (int)(dur * Rate);
        for (int i = 0; i < n && s0 + i < b.Length; i++)
        {
            float t = i / (float)Rate, c = fc(t);
            float y = f.Run(Noise() * Env(t, dur, attack, decay), c, q, mode);
            float g = mode == Bp ? BandGain(c, q) : mode == Lp ? BandGain(c, 1f) : 1f;
            b[s0 + i] += y * g * vol * Math.Clamp((dur - t) / 0.01f, 0f, 1f);
        }
    }

    /// <summary>Air rushing past: noise that swells and dies away, its pitch rising with its loudness.</summary>
    static void Whoosh(float[] b, float start, float dur, float fLo, float fHi, float q, float vol, float peakAt = 0.4f)
    {
        var bp = new Svf();
        var lp = new Svf();
        int s0 = (int)(start * Rate), n = (int)(dur * Rate);
        for (int i = 0; i < n && s0 + i < b.Length; i++)
        {
            float x = i / (float)n;
            float e = x < peakAt ? MathF.Sin(MathF.PI * 0.5f * x / peakAt) : MathF.Cos(MathF.PI * 0.5f * (x - peakAt) / (1f - peakAt));
            e *= e;
            float fc = fLo + (fHi - fLo) * e, src = Noise() * e;
            float y = bp.Run(src, fc, q, Bp) * BandGain(fc, q) + 0.3f * lp.Run(src, fc * 0.6f, 0.7f, Lp) * BandGain(fc * 0.6f, 1f);
            b[s0 + i] += y * vol;
        }
    }

    /// <summary>A single tap on something that rings at <paramref name="f"/>: wood, bone, a tooth, a stone.</summary>
    static void Knock(float[] b, float at, float f, float q, float vol)
    {
        var r = new Svf();
        float gain = q * Rate / (MathF.PI * f) * 0.5f;
        int s0 = (int)(at * Rate), n = (int)(MathF.Min(1.5f, 7f * q / (MathF.PI * f)) * Rate);
        for (int i = 0; i < n && s0 + i < b.Length; i++)
            b[s0 + i] += r.Run(i == 0 ? 1f : 0f, f, q, Bp) * gain * vol;
    }

    /// <summary>
    /// A throat: a buzzing source (with some breath, wobble and roughness) through the two resonances that make a vowel.
    /// Used for grunts, groans, snarls, wails and screeches.
    /// </summary>
    static void Voice(float[] b, float start, float dur, Func<float, float> pitch, float f1, float f2, float vol, float decay, float attack, float rough, float breath = 0.1f)
    {
        var r1 = new Svf();
        var r2 = new Svf();
        var r3 = new Svf();
        int s0 = (int)(start * Rate), n = (int)(dur * Rate);
        double ph = 0;
        float drift = 0, flutter = synth.NextSingle();
        for (int i = 0; i < n && s0 + i < b.Length; i++)
        {
            float t = i / (float)Rate;
            drift += (Noise() - drift) * 0.002f;
            float f = pitch(t) * (1f + drift * rough * 2f);
            ph += f / Rate;
            float rasp = 1f - rough * 0.45f * (0.5f + 0.5f * MathF.Sin(Tau * (27f * t + flutter)));
            float src = Osc(Saw, ph, f / Rate) * rasp + Noise() * breath;
            float y = r1.Run(src, f1, 5f, Bp) + 0.7f * r2.Run(src, f2, 6f, Bp) + 0.3f * r3.Run(src, f2 * 2.1f + 400f, 7f, Bp);
            b[s0 + i] += y * 2.5f * vol * Env(t, dur, attack, decay);
        }
    }

    // Struck metal: inharmonic partials, each a pair slightly out of tune with itself so it shimmers.
    static readonly float[] MetalRatio = { 1f, 2.76f, 5.4f, 8.93f }, MetalAmp = { 1f, 0.55f, 0.3f, 0.16f };

    static void Metal(float[] b, float at, float f, float dur, float vol, float decay)
    {
        for (int p = 0; p < MetalRatio.Length; p++)
        {
            float fr = f * MetalRatio[p] * Rnd(0.995f, 1.005f), d = decay * (1f + p * 0.6f);
            if (fr * 1.004f > Rate * 0.45f) break;
            Tone(b, at, dur, _ => fr, Sine, vol * MetalAmp[p], d, 0.0005f);
            Tone(b, at, dur, _ => fr * 1.0035f, Sine, vol * MetalAmp[p] * 0.45f, d, 0.0005f);
        }
        Band(b, at, 0.015f, _ => 5000f, 0.7f, vol * 0.3f, 200f, 0.0003f, Hp);
    }

    // A big old bell: a low hum, the strike note, a minor third, a fifth and an octave.
    static readonly float[] BellRatio = { 0.5f, 1f, 1.2f, 1.5f, 2f, 2.5f, 3f }, BellAmp = { 0.5f, 1f, 0.6f, 0.4f, 0.5f, 0.25f, 0.2f };

    static void Bell(float[] b, float at, float f, float dur, float vol, float decay)
    {
        for (int p = 0; p < BellRatio.Length; p++)
        {
            float fr = f * BellRatio[p];
            Tone(b, at, dur, _ => fr, Sine, vol * BellAmp[p], decay * (0.6f + p * 0.35f), 0.002f);
        }
    }

    /// <summary>A soft glassy chime (a celesta, more or less) for magic and rewards.</summary>
    static void Chime(float[] b, float at, float f, float dur, float vol, float decay = 4f)
    {
        Tone(b, at, dur, _ => f, Sine, vol, decay, 0.002f);
        Tone(b, at, dur, _ => f * 2.002f, Sine, vol * 0.22f, decay * 1.6f, 0.002f);
        Tone(b, at, dur, _ => f * 3.01f, Sine, vol * 0.08f, decay * 2.4f, 0.002f);
        if (f * 4.2f < 7000f) Tone(b, at, dur * 0.6f, _ => f * 4.2f, Sine, vol * 0.07f, decay * 4f, 0.001f);
    }

    /// <summary>A plucked string (Karplus-Strong): a burst of noise circling a short delay, mellowing as it rings.</summary>
    static void Pluck(float[] b, float at, float f, float dur, float vol, float bright = 0.5f, float sustain = 0.996f)
    {
        int period = Math.Max(2, (int)MathF.Round(Rate / f));
        var line = new float[period];
        float y = 0, mean = 0;
        for (int k = 0; k < period; k++) { y += (Noise() - y) * bright; line[k] = y; mean += y / period; }
        for (int k = 0; k < period; k++) line[k] = (line[k] - mean) * 2f;
        int s0 = (int)(at * Rate), n = (int)(dur * Rate);
        for (int i = 0; i < n && s0 + i < b.Length; i++)
        {
            int k = i % period;
            float cur = line[k];
            b[s0 + i] += cur * vol * Math.Clamp((dur - i / (float)Rate) / 0.02f, 0f, 1f);
            line[k] = sustain * 0.5f * (cur + line[(k + 1) % period]);
        }
    }

    // Body resonances of a wooden door or chest lid.
    static readonly float[] Wood = { 340f, 870f, 1850f };

    /// <summary>A hinge creaking: stick-slip friction (a run of tiny jolts at <paramref name="rate"/> per second) ringing the wood.</summary>
    static void Creak(float[] b, float start, float dur, Func<float, float> rate, float vol)
    {
        var res = Wood.Select(_ => new Svf()).ToArray();
        int s0 = (int)(start * Rate), n = (int)(dur * Rate);
        double ph = 0;
        for (int i = 0; i < n && s0 + i < b.Length; i++)
        {
            float t = i / (float)Rate;
            ph += rate(t) * (1f + 0.3f * Noise()) / Rate;
            float x = 0;
            if (ph >= 1) { ph -= 1; x = 0.5f + synth.NextSingle() * 0.5f; }
            float env = MathF.Sqrt(MathF.Sin(MathF.PI * MathF.Min(1f, t / dur))), y = 0;
            for (int r = 0; r < Wood.Length; r++)
                y += res[r].Run(x, Wood[r], 9f, Bp) * 9f * Rate / (MathF.PI * Wood[r]) * 0.3f / (r + 1);
            b[s0 + i] += y * vol * env;
        }
    }

    /// <summary>A brass note: two saws through a filter that opens as it's blown.</summary>
    static void Brass(float[] b, float at, float f, float dur, float vol)
    {
        var lp = new Svf();
        int s0 = (int)(at * Rate), n = (int)(dur * Rate);
        float release = MathF.Min(0.08f, dur * 0.3f);
        double p1 = 0, p2 = 0;
        for (int i = 0; i < n && s0 + i < b.Length; i++)
        {
            float t = i / (float)Rate;
            float fr = f * (1f + 0.004f * MathF.Sin(Tau * 5.2f * t) * MathF.Min(1f, t / 0.3f));
            p1 += fr / Rate;
            p2 += fr * 1.005f / Rate;
            float src = Osc(Saw, p1, fr / Rate) + 0.6f * Osc(Saw, p2, fr * 1.005f / Rate);
            float open = MathF.Min(1f, t / 0.04f) * (0.55f + 0.45f * MathF.Exp(-t * 6f));
            float env = MathF.Min(1f, t / 0.025f) * MathF.Exp(-t * 0.8f) * Math.Clamp((dur - t) / release, 0f, 1f);
            b[s0 + i] += lp.Run(src, f * (1f + 7f * open), 0.8f, Lp) * vol * env;
        }
    }

    /// <summary>A bubble popping: a little sine that sweeps up as it closes, which is how real bubbles sound.</summary>
    static void Bubble(float[] b, float at, float f, float vol) => Tone(b, at, 0.06f, t => f * (1f + 12f * t), Sine, vol, 45f, 0.002f);

    // ------------------------------------------------------------------ recipes

    /// <summary>A footstep: heel, then the scuff of the toe and a little grit.</summary>
    static float[] Step()
    {
        var b = Buf(0.16f);
        float tone = Rnd(0.85f, 1.15f), toe = Rnd(0.035f, 0.06f), scuff = Rnd(1200f, 2200f);
        Band(b, 0, 0.09f, _ => 220f * tone, 0.8f, 0.9f, 45f, 0.002f, Lp);
        Tone(b, 0, 0.08f, t => (95f - 300f * t) * tone, Sine, 0.45f, 45f, 0.002f);
        Band(b, toe, 0.07f, _ => scuff, 0.9f, 0.35f, 55f, 0.004f, Bp);
        for (int k = 0; k < 4; k++) Knock(b, Rnd(0f, 0.08f), Rnd(2500f, 5000f), 4f, 0.06f);
        return b;
    }

    /// <summary>Walking into a wall, or a deal going badly: a dull thud.</summary>
    static float[] Bump()
    {
        var b = Buf(0.22f);
        Tone(b, 0, 0.2f, t => 75f - 120f * t, Sine, 0.9f, 22f, 0.001f);
        Band(b, 0, 0.12f, _ => 350f, 0.7f, 0.6f, 35f, 0.001f, Lp);
        Knock(b, 0, 180f, 3f, 0.3f);
        return b;
    }

    static float[] Swing()
    {
        var b = Buf(0.22f);
        Whoosh(b, 0, 0.22f, 400f, 1500f, 1.4f, 0.8f);
        return b;
    }

    /// <summary>A blow landing: a thump, a crunch and a crack.</summary>
    static float[] Hit()
    {
        var b = Buf(0.3f);
        Tone(b, 0, 0.18f, t => 150f - 420f * t, Sine, 0.9f, 20f, 0.001f);
        Band(b, 0, 0.1f, _ => 900f, 1.1f, 0.7f, 35f, 0.001f, Bp);
        Band(b, 0, 0.22f, _ => 300f, 0.7f, 0.6f, 18f, 0.001f, Lp);
        Band(b, 0, 0.012f, _ => 4000f, 0.7f, 0.4f, 200f, 0.0003f, Hp);
        return b;
    }

    /// <summary>You get hit: the blow, and a grunt.</summary>
    static float[] Hurt()
    {
        var b = Buf(0.4f);
        float p = Rnd(150f, 175f);
        Tone(b, 0, 0.14f, t => 120f - 300f * t, Sine, 0.7f, 25f, 0.001f);
        Band(b, 0, 0.08f, _ => 700f, 1f, 0.5f, 40f, 0.001f, Bp);
        Voice(b, 0.02f, 0.28f, t => p * (1.15f - 0.9f * t), 620f, 1050f, 0.5f, 6f, 0.015f, 0.35f, 0.15f);
        return b;
    }

    /// <summary>Paying or being paid: two coins clinking down on the counter.</summary>
    static float[] Coin()
    {
        var b = Buf(0.45f);
        CoinClink(b, 0, Rnd(1400f, 1800f), 0.3f);
        CoinClink(b, 0.055f, Rnd(1800f, 2200f), 0.22f);
        Knock(b, 0.055f, 900f, 2f, 0.12f);
        return b;
    }

    /// <summary>Something going into your pack, with a soft chime.</summary>
    static float[] Pickup()
    {
        var b = Buf(0.5f);
        Band(b, 0, 0.12f, _ => 2200f, 0.8f, 0.35f, 30f, 0.01f, Bp);
        Tone(b, 0.03f, 0.1f, t => 110f - 200f * t, Sine, 0.4f, 35f, 0.002f);
        GotIt(b, 0.02f, 1047f, 0.22f);
        return b;
    }

    /// <summary>Three gulps, then the magic taking hold.</summary>
    static float[] Potion()
    {
        var b = Buf(0.9f);
        for (int k = 0; k < 3; k++)
        {
            float at = 0.04f + k * 0.15f + Rnd(0f, 0.02f), f0 = Rnd(220f, 280f);
            Band(b, at, 0.11f, t => f0 + 1800f * t, 5f, 0.6f, 25f, 0.01f, Bp);
            Tone(b, at, 0.09f, t => f0 * 0.8f + 900f * t, Sine, 0.3f, 30f, 0.008f);
        }
        foreach (var (at, f) in new[] { (0.5f, 1319f), (0.56f, 1760f), (0.62f, 2349f) })
            Chime(b, at, f, 0.35f, 0.07f, 7f);
        Band(b, 0.48f, 0.4f, _ => 6000f, 1f, 0.1f, 6f, 0.08f, Hp);
        return b;
    }

    /// <summary>A harp run up a major chord, with a shimmer and a warm low note under it.</summary>
    static float[] LevelUp()
    {
        var b = Buf(1.5f);
        float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
        for (int i = 0; i < notes.Length; i++)
        {
            Pluck(b, i * 0.08f, notes[i], 1.1f, 0.3f, 0.55f, 0.997f);
            Chime(b, i * 0.08f, notes[i] * 2f, 0.8f, 0.06f, 5f);
        }
        Chime(b, 0.32f, 1567.98f, 1.1f, 0.12f, 3f);
        Band(b, 0.25f, 1.0f, _ => 7000f, 1f, 0.06f, 3f, 0.15f, Hp);
        Tone(b, 0.3f, 1.1f, _ => 261.63f, Sine, 0.12f, 2.5f, 0.05f);
        Tone(b, 0.3f, 1.1f, _ => 392f, Sine, 0.08f, 2.5f, 0.05f);
        return b;
    }

    /// <summary>A door's hinges creaking, then it swinging to against the frame.</summary>
    static float[] Door()
    {
        var b = Buf(0.75f);
        Creak(b, 0, 0.5f, t => 45f + 60f * t + 15f * MathF.Sin(Tau * 3f * t), 0.5f);
        Tone(b, 0.5f, 0.2f, t => 70f - 100f * t, Sine, 0.8f, 25f, 0.001f);
        Band(b, 0.5f, 0.15f, _ => 400f, 0.7f, 0.6f, 30f, 0.001f, Lp);
        Knock(b, 0.5f, 220f, 6f, 0.3f);
        return b;
    }

    /// <summary>A trap springing: a click, iron jaws slamming, the spring still quivering.</summary>
    static float[] Trap()
    {
        var b = Buf(0.7f);
        Band(b, 0, 0.015f, _ => 3000f, 0.7f, 0.6f, 200f, 0.0003f, Hp);
        Metal(b, 0.03f, 380f, 0.6f, 0.35f, 9f);
        Tone(b, 0.03f, 0.15f, t => 90f - 150f * t, Sine, 0.7f, 25f, 0.001f);
        Tone(b, 0.03f, 0.5f, t => 260f + 40f * MathF.Sin(Tau * 14f * t) * MathF.Exp(-t * 6f), Tri, 0.12f, 7f, 0.002f);
        return b;
    }

    /// <summary>A secret found: rising chimes and a breath of sparkle.</summary>
    static float[] Secret()
    {
        var b = Buf(1.4f);
        float[] notes = { 523.25f, 783.99f, 1046.5f, 1567.98f };
        for (int i = 0; i < notes.Length; i++) Chime(b, i * 0.1f, notes[i], 0.9f, 0.22f, 3.5f);
        Band(b, 0.25f, 0.9f, t => 5000f + 2000f * t, 2f, 0.05f, 3f, 0.2f, Bp);
        Chime(b, 0.4f, 2093f, 0.8f, 0.06f, 3f);
        return b;
    }

    /// <summary>The bowstring's twang and the arrow hissing away.</summary>
    static float[] Bow()
    {
        var b = Buf(0.4f);
        Pluck(b, 0, Rnd(150f, 175f), 0.35f, 0.5f, 0.7f, 0.985f);
        Knock(b, 0, 200f, 2f, 0.2f);
        Whoosh(b, 0.01f, 0.14f, 900f, 2400f, 1.6f, 0.25f, 0.25f);
        return b;
    }

    /// <summary>A fireball roaring out of your hands, crackling.</summary>
    static float[] FireCast()
    {
        var b = Buf(0.8f);
        Whoosh(b, 0, 0.7f, 250f, 1300f, 0.9f, 0.8f, 0.3f);
        Band(b, 0, 0.7f, t => 160f + 300f * t, 0.7f, 0.6f, 3.5f, 0.08f, Lp);
        for (int k = 0; k < 10; k++) Knock(b, Rnd(0.05f, 0.6f), Rnd(2500f, 6000f), 2f, Rnd(0.05f, 0.15f));
        return b;
    }

    /// <summary>An explosion: a crack, the blast, a deep thump and debris pattering down.</summary>
    static float[] Boom()
    {
        var b = Buf(1.4f);
        Band(b, 0, 0.04f, _ => 2500f, 0.7f, 0.9f, 80f, 0.0005f, Hp);
        Band(b, 0, 1.3f, t => 120f + 1400f * MathF.Exp(-t * 7f), 0.7f, 1.2f, 3.2f, 0.002f, Lp);
        Tone(b, 0, 1.0f, t => 70f * MathF.Exp(-t * 1.2f) + 25f, Sine, 0.9f, 4f, 0.002f);
        for (int k = 0; k < 14; k++) Knock(b, Rnd(0.1f, 1.1f), Rnd(800f, 3500f), 3f, Rnd(0.03f, 0.1f));
        return b;
    }

    /// <summary>Three footsteps on stone stairs.</summary>
    static float[] Stairs()
    {
        var b = Buf(0.75f);
        for (int k = 0; k < 3; k++)
        {
            float at = k * 0.17f, p = 1f - k * 0.08f;
            Band(b, at, 0.1f, _ => 260f * p, 0.8f, 0.8f, 40f, 0.002f, Lp);
            Tone(b, at, 0.09f, t => (110f - 300f * t) * p, Sine, 0.4f, 40f, 0.002f);
            Band(b, at + 0.04f, 0.07f, _ => 1600f * p, 0.9f, 0.3f, 50f, 0.004f, Bp);
        }
        Whoosh(b, 0.05f, 0.6f, 200f, 700f, 0.8f, 0.15f, 0.5f);
        return b;
    }

    /// <summary>You die: a last groan, the fall, and a bell tolling.</summary>
    static float[] Death()
    {
        var b = Buf(2.6f);
        Voice(b, 0, 0.9f, t => 150f * MathF.Pow(0.55f, t / 0.9f), 560f, 950f, 0.45f, 1.6f, 0.04f, 0.4f, 0.2f);
        Tone(b, 0.75f, 0.35f, t => 60f - 70f * t, Sine, 1f, 10f, 0.001f);
        Band(b, 0.75f, 0.3f, _ => 300f, 0.7f, 0.8f, 12f, 0.001f, Lp);
        Metal(b, 0.78f, 1200f, 0.4f, 0.06f, 12f);
        Bell(b, 0.95f, 196f, 1.6f, 0.25f, 2f);
        return b;
    }

    /// <summary>A short brass fanfare over a kettle drum.</summary>
    static float[] Victory()
    {
        var b = Buf(2.2f);
        (float f, float at, float len)[] notes = { (523.25f, 0f, 0.14f), (659.25f, 0.15f, 0.14f), (783.99f, 0.3f, 0.14f), (1046.5f, 0.45f, 1.5f) };
        foreach (var (f, at, len) in notes)
        {
            Brass(b, at, f, len + 0.05f, 0.25f);
            Brass(b, at, f / 2f, len + 0.05f, 0.12f);
        }
        Tone(b, 0.45f, 1.0f, t => 98f * (1f + 0.1f * MathF.Exp(-t * 20f)), Sine, 0.5f, 3f, 0.002f);
        Band(b, 0.45f, 0.2f, _ => 250f, 0.7f, 0.4f, 15f, 0.001f, Lp);
        Chime(b, 0.47f, 2093f, 1.2f, 0.06f, 2.5f);
        return b;
    }

    /// <summary>A huge creature's roar: a deep, rasping throat and a rush of breath.</summary>
    static float[] Roar()
    {
        var b = Buf(1.5f);
        Voice(b, 0, 1.4f, t => 85f + 20f * MathF.Sin(MathF.PI * t / 1.4f) + 6f * MathF.Sin(Tau * 7f * t), 420f, 760f, 0.9f, 1.8f, 0.12f, 0.9f, 0.35f);
        Voice(b, 0, 1.4f, t => 43f + 10f * MathF.Sin(MathF.PI * t / 1.4f), 300f, 600f, 0.4f, 1.8f, 0.15f, 1f, 0.2f);
        Band(b, 0, 1.4f, _ => 500f, 0.7f, 0.4f, 2f, 0.15f, Lp);
        return b;
    }

    // ------------------------------------------------------------------ enemy attacks

    /// <summary>A short snarl, then the snap of jaws.</summary>
    static float[] Bite()
    {
        var b = Buf(0.38f);
        const float at = 0.12f;
        Voice(b, 0, 0.14f, t => 120f + 30f * MathF.Sin(Tau * 25f * t), 500f, 950f, 0.55f, 6f, 0.02f, 0.8f, 0.3f);
        Knock(b, at, Rnd(1700f, 2300f), 6f, 0.5f);
        Knock(b, at + 0.006f, Rnd(2800f, 3500f), 5f, 0.3f);
        Band(b, at, 0.03f, _ => 3000f, 1f, 0.5f, 90f, 0.0005f, Bp);
        Tone(b, at, 0.12f, t => 110f - 300f * t, Sine, 0.5f, 28f, 0.001f);
        return b;
    }

    /// <summary>Three quick raking scratches.</summary>
    static float[] Claw()
    {
        var b = Buf(0.4f);
        for (int k = 0; k < 3; k++)
        {
            float at = k * 0.07f + Rnd(0f, 0.015f);
            Band(b, at, 0.1f, t => 4200f - 15000f * t, 2.5f, 0.6f - k * 0.1f, 25f, 0.015f, Bp);
            Band(b, at + 0.01f, 0.07f, _ => 700f, 1f, 0.3f, 35f, 0.005f, Bp);
        }
        Tone(b, 0.04f, 0.14f, t => 100f - 200f * t, Sine, 0.4f, 22f, 0.002f);
        return b;
    }

    /// <summary>A heavy weapon or fist coming down: a low whoosh, a big thud and grit flying.</summary>
    static float[] Smash()
    {
        var b = Buf(0.75f);
        Whoosh(b, 0, 0.17f, 150f, 600f, 1f, 0.45f, 0.75f);
        Tone(b, 0.15f, 0.5f, t => 80f * MathF.Exp(-t * 3f) + 30f, Sine, 1f, 8f, 0.001f);
        Band(b, 0.15f, 0.45f, t => 200f + 1200f * MathF.Exp(-t * 25f), 0.7f, 1.1f, 9f, 0.001f, Lp);
        Band(b, 0.15f, 0.03f, _ => 2500f, 0.7f, 0.5f, 90f, 0.0003f, Hp);
        for (int k = 0; k < 5; k++) Knock(b, 0.16f + Rnd(0f, 0.2f), Rnd(500f, 1500f), 3f, 0.08f);
        return b;
    }

    /// <summary>A blade: a sharp swish and a ring of steel.</summary>
    static float[] Slash()
    {
        var b = Buf(0.55f);
        Whoosh(b, 0, 0.14f, 600f, 2100f, 1.6f, 0.6f, 0.6f);
        Metal(b, 0.11f, Rnd(1200f, 1500f), 0.4f, 0.12f, 12f);
        Band(b, 0.11f, 0.04f, _ => 3500f, 0.8f, 0.5f, 80f, 0.0005f, Bp);
        return b;
    }

    /// <summary>An insect's angry buzz and a stab.</summary>
    static float[] Sting()
    {
        var b = Buf(0.38f);
        Voice(b, 0, 0.22f, t => 220f + 25f * MathF.Sin(Tau * 40f * t), 900f, 2400f, 0.35f, 3f, 0.03f, 0.9f, 0.05f);
        Band(b, 0.19f, 0.06f, t => 3500f - 20000f * t, 3f, 0.5f, 60f, 0.0005f, Bp);
        Knock(b, 0.19f, 1200f, 3f, 0.3f);
        return b;
    }

    /// <summary>A wet slap of slime.</summary>
    static float[] Squelch()
    {
        var b = Buf(0.45f);
        Band(b, 0, 0.35f, t => 700f - 1200f * t + 150f * MathF.Sin(Tau * 21f * t), 4f, 0.8f, 8f, 0.008f, Bp);
        Band(b, 0, 0.3f, _ => 250f, 0.8f, 0.6f, 10f, 0.005f, Lp);
        Tone(b, 0, 0.3f, t => 130f - 150f * t + 30f * MathF.Sin(Tau * 23f * t), Sine, 0.4f, 10f, 0.01f);
        for (int k = 0; k < 3; k++) Bubble(b, 0.05f + k * 0.08f + Rnd(0f, 0.02f), Rnd(350f, 650f), 0.12f);
        return b;
    }

    /// <summary>A ghostly moan with a cold breath behind it.</summary>
    static float[] Wail()
    {
        var b = Buf(0.95f);
        Voice(b, 0, 0.9f, t => 520f - 200f * t + 14f * MathF.Sin(Tau * 6f * t), 550f, 1000f, 0.45f, 2.2f, 0.12f, 0.1f, 0.25f);
        Voice(b, 0, 0.9f, t => 785f - 300f * t + 18f * MathF.Sin(Tau * 5.6f * t), 600f, 1200f, 0.18f, 2.6f, 0.15f, 0.1f, 0.2f);
        Band(b, 0, 0.9f, t => 2500f - 1500f * t, 1.5f, 0.25f, 2.5f, 0.15f, Bp);
        return b;
    }

    /// <summary>A snake's hiss, then the strike.</summary>
    static float[] Hiss()
    {
        var b = Buf(0.48f);
        Band(b, 0, 0.32f, _ => 3800f, 1.2f, 0.4f, 2.5f, 0.05f, Bp);
        Band(b, 0, 0.32f, _ => 3200f, 2f, 0.2f, 2.5f, 0.05f, Bp);
        Band(b, 0.3f, 0.08f, t => 1800f - 8000f * t, 2f, 0.5f, 40f, 0.001f, Bp);
        Tone(b, 0.3f, 0.12f, t => 120f - 300f * t, Sine, 0.5f, 30f, 0.001f);
        return b;
    }

    // ------------------------------------------------------------------ your attacks

    /// <summary>A sword cutting the air: a whoosh with the faint whistle of the blade inside it.</summary>
    static float[] SwordSwing()
    {
        var b = Buf(0.3f);
        float lift = Rnd(0.9f, 1.15f);
        Whoosh(b, 0, 0.26f, 400f * lift, 1700f * lift, 1.5f, 0.8f, 0.45f);
        Whoosh(b, 0.02f, 0.22f, 900f * lift, 1500f * lift, 14f, 0.08f, 0.5f);
        return b;
    }

    /// <summary>A heavy mace swung round: a deeper, slower whoosh.</summary>
    static float[] MaceSwing()
    {
        var b = Buf(0.34f);
        Whoosh(b, 0, 0.32f, 200f, 950f, 1.1f, 0.9f, 0.5f);
        Whoosh(b, 0, 0.32f, 80f, 250f, 0.8f, 0.3f, 0.5f);
        return b;
    }

    /// <summary>A quick flick of a dagger or staff.</summary>
    static float[] LightSwing()
    {
        var b = Buf(0.16f);
        Whoosh(b, 0, 0.15f, 600f, 1800f, 1.6f, 0.7f, 0.4f);
        return b;
    }

    /// <summary>A sword biting in: a thick chop with a ring of steel.</summary>
    static float[] Cleave()
    {
        var b = Buf(0.45f);
        Tone(b, 0, 0.16f, t => 170f - 550f * t, Sine, 0.8f, 18f, 0.0005f);
        Band(b, 0, 0.12f, _ => 1300f, 1.2f, 0.8f, 30f, 0.0005f, Bp);
        Band(b, 0, 0.2f, _ => 400f, 0.8f, 0.5f, 18f, 0.001f, Lp);
        Metal(b, 0, Rnd(2000f, 2400f), 0.4f, 0.07f, 13f);
        return b;
    }

    /// <summary>A mace landing: a crunching, bone-deep thud.</summary>
    static float[] MaceHit()
    {
        var b = Buf(0.42f);
        Tone(b, 0, 0.32f, t => 110f * MathF.Exp(-t * 5f) + 40f, Sine, 1f, 12f, 0.0005f);
        Band(b, 0, 0.3f, t => 250f + 2000f * MathF.Exp(-t * 30f), 0.7f, 0.9f, 14f, 0.0005f, Lp);
        for (int k = 0; k < 3; k++) Knock(b, Rnd(0f, 0.035f), Rnd(1300f, 2200f), 4f, 0.25f);
        Band(b, 0, 0.01f, _ => 4000f, 0.7f, 0.5f, 300f, 0.0003f, Hp);
        return b;
    }

    /// <summary>A wooden staff knocking against something.</summary>
    static float[] StaffHit()
    {
        var b = Buf(0.25f);
        Knock(b, 0, Rnd(400f, 450f), 14f, 0.6f);
        Knock(b, 0, Rnd(640f, 700f), 12f, 0.35f);
        Knock(b, 0, 1450f, 9f, 0.15f);
        Tone(b, 0, 0.12f, t => 120f - 300f * t, Sine, 0.4f, 25f, 0.001f);
        Band(b, 0, 0.02f, _ => 3000f, 1f, 0.3f, 150f, 0.0003f, Bp);
        return b;
    }

    /// <summary>A quick dagger stab.</summary>
    static float[] KnifeHit()
    {
        var b = Buf(0.22f);
        Band(b, 0, 0.06f, _ => 2200f, 1.2f, 0.7f, 45f, 0.0005f, Bp);
        Tone(b, 0, 0.12f, t => 300f - 1400f * t, Sine, 0.5f, 25f, 0.0005f);
        Band(b, 0.005f, 0.12f, _ => 500f, 0.8f, 0.4f, 25f, 0.001f, Lp);
        return b;
    }

    /// <summary>An arrow thunking home, the shaft quivering.</summary>
    static float[] ArrowHit()
    {
        var b = Buf(0.35f);
        Tone(b, 0, 0.14f, t => 170f - 500f * t, Sine, 0.85f, 28f, 0.0005f);
        Knock(b, 0, Rnd(700f, 900f), 5f, 0.4f);
        Band(b, 0, 0.015f, _ => 4000f, 0.7f, 0.4f, 200f, 0.0003f, Hp);
        Pluck(b, 0.01f, Rnd(280f, 340f), 0.3f, 0.12f, 0.3f, 0.99f);
        return b;
    }

    /// <summary>Flame searing a foe: a hiss and crackle.</summary>
    static float[] Sizzle()
    {
        var b = Buf(0.5f);
        Band(b, 0, 0.45f, _ => 3200f, 0.9f, 0.4f, 6f, 0.005f, Bp);
        Band(b, 0, 0.2f, _ => 300f, 0.7f, 0.5f, 12f, 0.002f, Lp);
        for (int k = 0; k < 10; k++) Knock(b, Rnd(0.02f, 0.38f), Rnd(2000f, 7000f), 2f, Rnd(0.1f, 0.3f));
        return b;
    }

    /// <summary>A critical hit: a bright, ringing clang over the blow.</summary>
    static float[] Crit()
    {
        var b = Buf(0.7f);
        Metal(b, 0, Rnd(1450f, 1650f), 0.65f, 0.22f, 6f);
        Band(b, 0, 0.05f, _ => 3000f, 0.8f, 0.6f, 60f, 0.0005f, Bp);
        Tone(b, 0, 0.12f, t => 140f - 400f * t, Sine, 0.6f, 25f, 0.0005f);
        Chime(b, 0.03f, 3136f, 0.5f, 0.05f, 6f);
        return b;
    }

    // ------------------------------------------------------------------ enemy deaths

    /// <summary>An animal's dying yelp, then it drops.</summary>
    static float[] Yelp()
    {
        var b = Buf(0.6f);
        float p = Rnd(0.9f, 1.1f);
        Voice(b, 0, 0.36f, t => p * (t < 0.06f ? 550f + 5000f * t : 850f - 1300f * (t - 0.06f)), 900f, 1900f, 0.55f, 4f, 0.01f, 0.25f, 0.15f);
        Tone(b, 0.36f, 0.2f, t => 70f - 120f * t, Sine, 0.6f, 20f, 0.002f);
        Band(b, 0.36f, 0.15f, _ => 350f, 0.7f, 0.5f, 25f, 0.002f, Lp);
        return b;
    }

    /// <summary>A long dying groan, then the heavy fall of a body.</summary>
    static float[] Groan()
    {
        var b = Buf(1.1f);
        float p = Rnd(0.9f, 1.1f);
        Voice(b, 0, 0.7f, t => p * (150f - 80f * t + 5f * MathF.Sin(Tau * 5.5f * t)), 480f, 820f, 0.55f, 2.4f, 0.05f, 0.45f, 0.2f);
        Tone(b, 0.66f, 0.35f, t => 62f - 80f * t, Sine, 1f, 11f, 0.002f);
        Band(b, 0.66f, 0.3f, _ => 280f, 0.7f, 0.9f, 13f, 0.002f, Lp);
        return b;
    }

    /// <summary>Bones clattering apart onto the floor.</summary>
    static float[] Rattle()
    {
        var b = Buf(0.9f);
        for (int k = 0; k < 14; k++)
        {
            float at = k * 0.045f + Rnd(0f, 0.03f), f = Rnd(900f, 2400f), fade = 1f - k / 16f;
            Knock(b, at, f, 12f, 0.3f * fade);
            Knock(b, at, f * 1.73f, 10f, 0.12f * fade);
        }
        Tone(b, 0.05f, 0.2f, t => 90f - 150f * t, Sine, 0.4f, 18f, 0.002f);
        return b;
    }

    /// <summary>A slimy creature bursting into a puddle.</summary>
    static float[] Splat()
    {
        var b = Buf(0.65f);
        Band(b, 0, 0.4f, t => 900f - 1500f * t, 3f, 0.8f, 8f, 0.001f, Bp);
        Band(b, 0, 0.3f, _ => 250f, 0.7f, 0.8f, 10f, 0.001f, Lp);
        Tone(b, 0, 0.35f, t => 200f - 400f * t + 40f * MathF.Sin(Tau * 19f * t), Sine, 0.5f, 8f, 0.002f);
        for (int k = 0; k < 5; k++) Bubble(b, 0.1f + k * 0.08f + Rnd(0f, 0.03f), Rnd(300f, 700f), 0.15f);
        return b;
    }

    /// <summary>A thin, shrill dying screech (spiders, insects, harpies, snakes).</summary>
    static float[] Screech()
    {
        var b = Buf(0.65f);
        Voice(b, 0, 0.5f, t => 1700f - 1800f * t + 100f * MathF.Sin(Tau * 26f * t), 1900f, 2800f, 0.5f, 4f, 0.01f, 0.3f, 0.2f);
        Band(b, 0, 0.45f, t => 3500f - 2500f * t, 2f, 0.25f, 6f, 0.01f, Bp);
        Band(b, 0.42f, 0.12f, _ => 350f, 0.7f, 0.4f, 25f, 0.002f, Lp);
        return b;
    }

    /// <summary>Stone breaking up and tumbling down.</summary>
    static float[] Crumble()
    {
        var b = Buf(1.3f);
        Band(b, 0, 1.2f, _ => 110f, 0.7f, 0.8f, 2.5f, 0.02f, Lp);
        Tone(b, 0, 1f, t => 48f - 15f * t, Sine, 0.5f, 3f, 0.01f);
        for (int k = 0; k < 22; k++)
        {
            float at = k * 0.045f + Rnd(0f, 0.04f), f = Rnd(250f, 1400f), fade = 1f - k / 26f;
            Knock(b, at, f, 4f, 0.45f * fade);
            Band(b, at, 0.05f, _ => f, 1f, 0.3f * fade, 50f, 0.001f, Bp);
        }
        return b;
    }

    /// <summary>A spirit coming apart: a falling, wavering moan sucked away into nothing.</summary>
    static float[] Fade()
    {
        var b = Buf(1.3f);
        Voice(b, 0, 1.15f, t => 700f * MathF.Pow(0.3f, t / 1.15f) + 15f * MathF.Sin(Tau * 7f * t), 600f, 1100f, 0.4f, 2f, 0.04f, 0.15f, 0.3f);
        Band(b, 0, 1.15f, t => 4000f * MathF.Pow(0.12f, t / 1.15f) + 200f, 2.5f, 0.35f, 2.2f, 0.2f, Bp);
        return b;
    }

    // ------------------------------------------------------------------ picking things up

    /// <summary>A coin's ring: inharmonic partials like struck metal, with a tiny click.</summary>
    static void CoinClink(float[] b, float at, float f, float vol)
    {
        Tone(b, at, 0.3f, _ => f, Sine, vol, 14f, 0.0005f);
        Tone(b, at, 0.3f, _ => f * 1.004f, Sine, vol * 0.4f, 14f, 0.0005f);
        Tone(b, at, 0.22f, _ => f * 2.41f, Sine, vol * 0.3f, 26f, 0.0005f);
        Tone(b, at, 0.15f, _ => f * 3.93f, Sine, vol * 0.1f, 40f, 0.0005f);
        Band(b, at, 0.006f, _ => 7000f, 0.8f, vol * 0.4f, 400f, 0.0002f, Hp);
    }

    /// <summary>A soft "got it" chime that sits under every pickup.</summary>
    static void GotIt(float[] b, float at, float f, float vol)
    {
        Chime(b, at, f, 0.4f, vol, 9f);
        Chime(b, at + 0.07f, f * 1.5f, 0.45f, vol, 8f);
    }

    /// <summary>A handful of coins jingling into your purse.</summary>
    static float[] CoinJingle()
    {
        var b = Buf(0.7f);
        for (int k = 0; k < 9; k++) CoinClink(b, k * 0.035f + Rnd(0f, 0.03f), Rnd(1300f, 2200f), 0.2f * (1f - k / 12f));
        Band(b, 0, 0.3f, _ => 1800f, 0.8f, 0.08f, 10f, 0.005f, Bp);
        GotIt(b, 0.05f, 1318.5f, 0.07f);
        return b;
    }

    /// <summary>A glass bottle clinking, the potion sloshing inside.</summary>
    static float[] BottleClink()
    {
        var b = Buf(0.7f);
        float g = Rnd(1850f, 2100f);
        foreach (var (at, v) in new[] { (0f, 0.3f), (0.09f, 0.15f) })
        {
            Tone(b, at, 0.3f, _ => g, Sine, v, 13f, 0.0005f);
            Tone(b, at, 0.25f, _ => g * 2.32f, Sine, v * 0.35f, 18f, 0.0005f);
            Tone(b, at, 0.2f, _ => g * 4.25f, Sine, v * 0.15f, 28f, 0.0005f);
            Band(b, at, 0.006f, _ => 6000f, 0.8f, v, 400f, 0.0002f, Hp);
        }
        Band(b, 0.08f, 0.35f, t => 500f + 300f * MathF.Sin(Tau * 7f * t), 2f, 0.4f, 7f, 0.05f, Bp);
        Bubble(b, 0.12f, 330f, 0.2f);
        Bubble(b, 0.24f, 400f, 0.15f);
        GotIt(b, 0.1f, 880f, 0.05f);
        return b;
    }

    /// <summary>A bundle of arrows rattling into the quiver.</summary>
    static float[] ArrowRattle()
    {
        var b = Buf(0.5f);
        for (int k = 0; k < 10; k++) Knock(b, k * 0.028f + Rnd(0f, 0.02f), Rnd(650f, 1200f), 8f, 0.3f);
        Band(b, 0.02f, 0.3f, _ => 1800f, 1f, 0.25f, 9f, 0.04f, Bp);
        Tone(b, 0.28f, 0.12f, t => 140f - 300f * t, Sine, 0.3f, 25f, 0.002f);
        GotIt(b, 0.08f, 784f, 0.05f);
        return b;
    }

    /// <summary>Parchment crinkling, with a faint shimmer of magic.</summary>
    static float[] ScrollRustle()
    {
        var b = Buf(0.75f);
        var paper = Buf(0.4f);
        Band(paper, 0, 0.4f, _ => 2000f, 0.8f, 0.5f, 4f, 0.02f, Bp);
        float crinkle = 0;
        for (int i = 0; i < paper.Length; i++)
        {
            if (synth.NextSingle() < 0.0015f) crinkle = 1f;
            crinkle *= 0.995f;
            b[i] += paper[i] * (0.3f + 0.7f * crinkle);
        }
        foreach (var (at, f) in new[] { (0.15f, 1568f), (0.22f, 2093f), (0.29f, 2637f) })
            Chime(b, at, f, 0.45f, 0.05f, 6f);
        return b;
    }

    /// <summary>A chest's latch and creaking hinges, the lid thumping back, and the coins inside.</summary>
    static float[] ChestOpen()
    {
        var b = Buf(1.2f);
        Knock(b, 0, 1200f, 5f, 0.25f);
        Creak(b, 0.02f, 0.38f, t => 55f + 90f * t, 0.4f);
        Tone(b, 0.4f, 0.2f, t => 85f - 120f * t, Sine, 0.7f, 18f, 0.002f);
        Band(b, 0.4f, 0.15f, _ => 350f, 0.7f, 0.6f, 25f, 0.002f, Lp);
        Knock(b, 0.4f, 240f, 6f, 0.3f);
        for (int k = 0; k < 8; k++) CoinClink(b, 0.52f + k * 0.04f + Rnd(0f, 0.03f), Rnd(1300f, 2200f), 0.16f * (1f - k / 11f));
        GotIt(b, 0.57f, 1047f, 0.07f);
        Chime(b, 0.71f, 2093f, 0.4f, 0.05f, 7f);
        return b;
    }

    /// <summary>Something precious: a harp run over a warm chord, with coins and sparkle.</summary>
    static float[] Treasure()
    {
        var b = Buf(1.6f);
        float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f, 1318.5f };
        for (int i = 0; i < notes.Length; i++)
        {
            Pluck(b, i * 0.07f, notes[i], 1.0f, 0.18f, 0.6f, 0.997f);
            Chime(b, i * 0.07f, notes[i] * 2f, 0.7f, 0.06f, 4f);
        }
        foreach (float f in new[] { 261.63f, 329.63f, 392f })
            Tone(b, 0.35f, 1.1f, _ => f, Sine, 0.1f, 2.2f, 0.03f);
        Band(b, 0.3f, 1.0f, _ => 7000f, 1f, 0.05f, 3f, 0.1f, Hp);
        return b;
    }

    /// <summary>A thunderclap: the crack, then a long rolling rumble.</summary>
    static float[] Thunder()
    {
        var b = Buf(2.0f);
        Band(b, 0, 0.08f, _ => 1800f, 0.8f, 1.0f, 40f, 0.0005f, Hp);
        Band(b, 0.01f, 0.25f, _ => 900f, 0.7f, 0.8f, 14f, 0.002f, Bp);
        var rumble = Buf(2.0f);
        Band(rumble, 0.05f, 1.9f, t => 160f + 120f * MathF.Exp(-t * 2f), 0.7f, 1.2f, 1.6f, 0.03f, Lp);
        float r1 = Rnd(1.5f, 3f), r2 = Rnd(4f, 7f), p1 = Rnd(0f, Tau), p2 = Rnd(0f, Tau);
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            b[i] += rumble[i] * (0.55f + 0.45f * MathF.Sin(Tau * r1 * t + p1) * MathF.Sin(Tau * r2 * t + p2));
        }
        Tone(b, 0, 1.2f, _ => 42f, Sine, 0.5f, 3f, 0.01f);
        return b;
    }

    // ------------------------------------------------------------------ background loops
    // Both loops are 16 s long. Every note is written "around the loop" (anything that runs past the end
    // carries on at the start), so the seam is never heard.

    const int LoopSeconds = 16;

    /// <summary>One note made of a few partials (frequency ratios and loudness), wrapped around the loop.</summary>
    static void LoopNote(float[] b, float start, float dur, float freq, float[] ratios, float[] amps, float vol, Func<float, float> env)
    {
        int n = b.Length, s0 = (int)(start * Rate), len = (int)(dur * Rate);
        for (int i = 0; i < len; i++)
        {
            float t = i / (float)Rate, s = 0;
            for (int p = 0; p < ratios.Length; p++) s += amps[p] * MathF.Sin(Tau * freq * ratios[p] * t + p * 1.3f);
            b[((s0 + i) % n + n) % n] += s * vol * env(t);
        }
    }

    /// <summary>Low-passed noise that matches up at the seam (filtered twice around the loop).</summary>
    static float[] LoopNoise(int n, float lp)
    {
        var noise = new float[n];
        for (int i = 0; i < n; i++) noise[i] = Noise();
        var o = new float[n];
        float y = 0;
        lp = OnePole(lp);
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < n; i++) { y += (noise[i] - y) * lp; if (pass == 1) o[i] = y; }
        return o;
    }

    // A softly bowed string-like pad: fundamental plus a few weaker overtones.
    static readonly float[] PadRatios = { 1f, 2f, 3f, 4f }, PadAmps = { 1f, 0.35f, 0.15f, 0.06f };
    // A plucked lute string: bright at first, the overtones fade faster than the body.
    static readonly float[] LuteRatios = { 1f, 2f, 3f, 5f }, LuteAmps = { 1f, 0.5f, 0.25f, 0.1f };
    // An old iron bell: inharmonic partials make it sound eerie rather than musical.
    static readonly float[] BellRatios = { 1f, 2.76f, 5.4f, 8.93f }, BellAmps = { 1f, 0.5f, 0.25f, 0.12f };

    /// <summary>
    /// Above ground: a slow, moody minor-key pad (Am - F - C - Em) with a lute picking a few notes over it,
    /// and only the faintest breath of wind, the sort of thing you'd hear on a dungeon crawler's world map.
    /// </summary>
    static float[] OutdoorAmbience()
    {
        int n = Rate * LoopSeconds;
        var b = new float[n];
        const float A2 = 110f, C3 = 130.81f, E3 = 164.81f, F2 = 87.31f, G3 = 196f, A3 = 220f, B2 = 123.47f;
        var chords = new[]
        {
            new[] { A2 / 2, A2, C3, E3 },        // A minor
            new[] { F2 / 2, F2, A2, C3 },        // F major
            new[] { C3 / 2, C3 / 2 * 1.5f, E3, G3 },   // C major
            new[] { E3 / 4, B2, E3, G3 },        // E minor
        };
        for (int c = 0; c < chords.Length; c++)
        {
            float start = c * 4f - 0.8f, dur = 5.6f; // overlap so each chord melts into the next
            for (int v = 0; v < chords[c].Length; v++)
            {
                float f = chords[c][v], vol = v == 0 ? 0.11f : 0.06f;
                Func<float, float> swell = t => { float s = MathF.Sin(MathF.PI * t / dur); return s * s; };
                LoopNote(b, start, dur, f, PadRatios, PadAmps, vol, swell);
                LoopNote(b, start, dur, f * 1.003f, PadRatios, PadAmps, vol * 0.6f, swell); // slight chorus
            }
        }

        // A lute wandering over the chords, sparse and unhurried (notes from A minor).
        var scale = new[] { A3, 261.63f, 293.66f, 329.63f, 392f, 440f, 523.25f };
        var times = new[] { 0.5f, 1.6f, 2.4f, 4.6f, 5.2f, 6.9f, 8.5f, 9.4f, 10.1f, 12.4f, 13.3f, 14.8f };
        foreach (float at in times)
        {
            float f = scale[synth.Next(scale.Length)];
            LoopNote(b, at, 2.6f, f, LuteRatios, LuteAmps, 0.07f, t => MathF.Min(1f, t / 0.004f) * MathF.Exp(-t * 2.2f));
        }
        // Low hand drum on the first beat of each chord, far away.
        for (int c = 0; c < 4; c++)
            Tone(b, c * 4f + 0.02f, 0.5f, t => 75f - 30f * t, Sine, 0.12f, 9f, 0.003f);

        var air = LoopNoise(n, 0.01f);
        for (int i = 0; i < n; i++) b[i] += air[i] * 0.9f;

        Loudify(b, 2.4f);
        return b;
    }

    /// <summary>
    /// Underground: a deep throbbing drone, a slow distant heartbeat drum, an old bell tolling somewhere,
    /// water dripping, a chain rattling far off and faint cave air.
    /// </summary>
    static float[] Ambience()
    {
        int n = Rate * LoopSeconds;
        var b = new float[n];

        // Drone: 55 Hz against 55.0625 Hz beats once every 16 s; all whole multiples of 1/16 Hz so it loops.
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float slow = 0.75f + 0.25f * MathF.Sin(Tau * t / LoopSeconds);
            b[i] = 0.13f * MathF.Sin(Tau * 55f * t) * slow
                 + 0.11f * MathF.Sin(Tau * 55.0625f * t)
                 + 0.05f * MathF.Sin(Tau * 82.5f * t) * (0.6f + 0.4f * MathF.Sin(Tau * 2 * t / LoopSeconds + 1f))
                 + 0.03f * MathF.Sin(Tau * 110.125f * t) * (0.5f + 0.5f * MathF.Sin(Tau * 3 * t / LoopSeconds));
        }

        // A slow heartbeat drum, lub-dub every 4 s.
        for (int beat = 0; beat < 4; beat++)
        {
            float at = beat * 4f + 0.3f;
            Tone(b, at, 0.45f, t => 62f - 25f * t, Sine, 0.32f, 8f, 0.004f);
            Tone(b, at + 0.32f, 0.4f, t => 55f - 20f * t, Sine, 0.22f, 9f, 0.004f);
        }

        // A bell tolling far off, twice per loop, with a long ringing tail.
        foreach (var (at, f) in new[] { (2.1f, 98f), (10.6f, 92.5f) })
            LoopNote(b, at, 6f, f * 2, BellRatios, BellAmps, 0.08f, t => MathF.Min(1f, t / 0.003f) * MathF.Exp(-t * 0.8f));

        // Drips, each a quick falling "plink" with a softer echo.
        foreach (float at in new[] { 1.3f, 4.9f, 7.4f, 11.8f, 14.2f })
        {
            float pitch = 1500f + synth.Next(0, 700);
            Tone(b, at, 0.09f, t => pitch - 6000f * t, Sine, 0.12f, 35f);
            Tone(b, at + 0.23f, 0.09f, t => pitch - 6000f * t, Sine, 0.04f, 35f);
        }

        // A chain rattling somewhere: a little burst of metal clinks.
        for (int k = 0; k < 9; k++)
        {
            float at = 8.6f + k * 0.07f + synth.NextSingle() * 0.03f, f = 2600f + synth.Next(0, 1600);
            Tone(b, at, 0.05f, _ => f, Sine, 0.025f * (1f - k / 10f), 60f, 0.001f);
        }

        // Faint cave air, steady (no swells, so it doesn't sound like waves).
        var air = LoopNoise(n, 0.012f);
        for (int i = 0; i < n; i++) b[i] += air[i] * 1.1f;

        Loudify(b, 2.6f);
        return b;
    }


    /// <summary>
    /// Makes a loop sound fuller and louder: the loud peaks (drum hits, bells) are gently squashed so the
    /// quiet parts can be turned up without clipping.
    /// </summary>
    static void Loudify(float[] b, float drive)
    {
        Normalize(b, 1f);
        float k = MathF.Tanh(drive);
        for (int i = 0; i < b.Length; i++) b[i] = MathF.Tanh(b[i] * drive) / k;
        Normalize(b, 0.97f);
    }

    static void Normalize(float[] b, float target)
    {
        float peak = 0;
        foreach (var v in b) peak = MathF.Max(peak, MathF.Abs(v));
        if (peak > target)
            for (int i = 0; i < b.Length; i++) b[i] *= target / peak;
    }

    static short[] ToPcm(float[] s)
    {
        var pcm = new short[s.Length];
        for (int i = 0; i < s.Length; i++) pcm[i] = (short)(Math.Clamp(s[i], -1f, 1f) * 32000f);
        return pcm;
    }

    public static byte[] ToWav(float[] s)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        int dataLen = s.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + dataLen); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(dataLen);
        foreach (var p in ToPcm(s)) w.Write(p);
        w.Flush();
        return ms.ToArray();
    }
}
