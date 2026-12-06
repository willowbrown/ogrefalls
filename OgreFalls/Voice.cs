using System.Collections.Concurrent;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using Raylib_cs;

// The game only ships for Windows (Windows speech, XInput rumble).
[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

namespace OgreFalls;

/// <summary>
/// Bosses, townsfolk (and bandits and orcs, with their battle cries) speak out loud, using the voices built into Windows. Speech is made on a background thread (it takes
/// a moment), dressed up for each boss (deeper, echoing, growling...), then played through the game's own audio
/// so it obeys the sound on/off switch. A new line cuts off whatever was being said before.
/// </summary>
static unsafe class Voice
{
    const int Rate = 22050;

    enum Fx { None, Hall, Hiss, Ghost, Growl }

    /// <summary>How each speaker sounds. Playing the speech slower makes it deeper, so speed it up first to match.</summary>
    record struct Profile(bool Female, float Pitch, int Speed, Fx Effect);

    /// <summary>
    /// <paramref name="who"/> is a boss's key, or a common foe's key and a number ("bandit#12"): the number gives
    /// each bandit or orc a voice of their own, a little higher or deeper, and makes some bandits women.
    /// </summary>
    static Profile ProfileOf(string who)
    {
        int hash = who.IndexOf('#');
        string key = hash < 0 ? who : who[..hash];
        int n = hash < 0 ? 0 : int.TryParse(who[(hash + 1)..], out int v) ? Math.Abs(v) : 0;
        float vary = n % 7 * 0.025f - 0.075f;                     // -0.075 .. +0.075
        return key switch
        {
            "spiderqueen" => new(true, 0.86f, 1, Fx.Hiss),
            "banditlord" => new(false, 0.93f, 0, Fx.Hall),
            "wraithlord" => new(false, 0.74f, 2, Fx.Ghost),
            "ogreking" => new(false, 0.68f, 2, Fx.Growl),
            "hrimfang" => new(false, 0.72f, 1, Fx.Hall),       // a giant, booming through the ice caverns
            "morvanna" => new(true, 0.9f, 1, Fx.Hall),        // the Ember Witch: cold, and echoing through her forge
            "cinderqueen" => new(true, 0.8f, 1, Fx.Hiss),     // a great fire salamander: she hisses her words
            "bandit" => new(n % 3 == 0, 0.97f + vary, 2, Fx.None), // rough and quick
            "raider" => new(n % 3 == 1, 0.9f + vary, 1, Fx.None),   // the Witch's raiders: harder, fiercer
            "orc" => new(false, 0.76f + vary, 3, Fx.Growl),          // deep, snarling
            "goblin" => new(n % 4 == 0, 1.32f + vary, 0, Fx.Hiss),   // squeaky, quick and spitting
            "hobgoblin" => new(false, 1.12f + vary, 0, Fx.Hiss),      // a bigger goblin, still nasty
            "ogre" => new(false, 0.66f + vary, 3, Fx.Growl),         // huge and slow-witted
            "brute" => new(false, 0.6f + vary, 4, Fx.Growl),         // even bigger
            "shaman" => new(false, 0.74f + vary, 2, Fx.Ghost),       // an ogre with a spell in his throat
            // Townsfolk (GameVoice.cs): plain, friendly voices, each person a little different.
            "villager" => new(false, 1.0f + vary, 0, Fx.None),
            "villagerf" => new(true, 1.04f + vary, 0, Fx.None),
            "innkeeper" => new(false, 0.92f + vary * 0.5f, 0, Fx.None),   // warm and easy-going
            "shopkeeper" => new(false, 1.02f + vary * 0.5f, 1, Fx.None),  // a quick seller
            "smith" => new(false, 0.84f + vary * 0.5f, 1, Fx.None),       // gruff
            "wizard" => new(false, 0.9f + vary * 0.5f, 0, Fx.Hall),       // among the bookshelves
            "priest" => new(false, 0.95f + vary * 0.5f, -1, Fx.Hall),     // calm, in an echoing temple
            "captain" => new(false, 0.88f, 1, Fx.None),                    // a big voice, used to shouting over the wind
            "ferryman" => new(false, 0.82f + vary * 0.5f, 1, Fx.None),    // an old salt
            "recruit" => new(false, 0.97f + vary, 0, Fx.None),
            "recruitf" => new(true, 1.02f + vary, 0, Fx.None),
            _ => new(false, 0.9f, 0, Fx.Hall),
        };
    }

    static readonly ConcurrentQueue<(string Text, string Who, float Volume, bool Important, int Gen)> jobs = new();
    static readonly ConcurrentQueue<(short[] Pcm, float Pitch, float Volume, bool Important, int Gen)> done = new();
    static readonly AutoResetEvent wake = new(false);
    static Thread? worker;
    static volatile bool broken;
    public static bool Broken => broken;
    public static int Made;   // lines made into sound so far (--voicetest)
    static int gen;
    static Sound current;
    static bool loaded, currentImportant, importantPending;

    /// <summary>Whether a boss is speaking (or about to): battle cries wait their turn rather than cut it off.</summary>
    public static bool BossTalking => importantPending || (loaded && currentImportant && Raylib.IsSoundPlaying(current));

    /// <summary>
    /// Says <paramref name="text"/> in the voice of <paramref name="who"/>. A boss's speech is
    /// <paramref name="important"/>; anything else is skipped while a boss is talking.
    /// </summary>
    public static string LastWho = "", LastText = "";

    public static void Speak(string text, string who, float volume = 1f, bool important = true)
    {
        LastWho = who; LastText = text;   // for the testing aid (--voicetest)
        if (broken || string.IsNullOrWhiteSpace(text)) return;
        if (!important && BossTalking) return;
        if (worker == null)
        {
            worker = new Thread(Work) { IsBackground = true, Name = "Voices" };
            worker.Start();
        }
        int g = Interlocked.Increment(ref gen);
        if (important) importantPending = true;
        jobs.Enqueue((text, who, volume, important, g));
        wake.Set();
    }

    static void Work()
    {
        SpeechSynthesizer synth;
        try { synth = new SpeechSynthesizer(); }
        catch (Exception) { broken = true; return; }   // no speech on this computer: bosses only shout in text
        var format = new SpeechAudioFormatInfo(Rate, AudioBitsPerSample.Sixteen, AudioChannel.Mono);
        while (true)
        {
            wake.WaitOne();
            while (jobs.TryDequeue(out var job))
            {
                if (job.Gen != Volatile.Read(ref gen)) continue;   // something newer was said already
                try
                {
                    var p = ProfileOf(job.Who);
                    try { synth.SelectVoiceByHints(p.Female ? VoiceGender.Female : VoiceGender.Male, VoiceAge.Adult); }
                    catch (Exception) { }
                    synth.Rate = p.Speed;
                    synth.Volume = 100;
                    using var ms = new MemoryStream();
                    synth.SetOutputToAudioStream(ms, format);
                    synth.Speak(job.Text);
                    synth.SetOutputToNull();
                    var bytes = ms.ToArray();
                    var s = new float[bytes.Length / 2];
                    for (int i = 0; i < s.Length; i++) s[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
                    s = Apply(s, p.Effect);
                    var pcm = new short[s.Length];
                    for (int i = 0; i < s.Length; i++) pcm[i] = (short)(Math.Clamp(s[i], -1f, 1f) * 32000);
                    done.Enqueue((pcm, p.Pitch, job.Volume, job.Important, job.Gen)); Interlocked.Increment(ref Made);                }
                catch (Exception) { done.Enqueue((Array.Empty<short>(), 1f, 0f, job.Important, job.Gen)); }
            }
        }
    }

    // ------------------------------------------------------------------ making a voice sound like a boss

    static float[] Apply(float[] s, Fx fx)
    {
        switch (fx)
        {
            case Fx.Hall: s = Echo(s, 0.11f, 0.25f, 3); break;                 // a stone keep
            case Fx.Hiss:
            {
                // A breathy hiss rides on the voice, following how loud it is, plus a chamber echo.
                var rng = new Random(7);
                float env = 0;
                for (int i = 0; i < s.Length; i++)
                {
                    env += (MathF.Abs(s[i]) - env) * 0.01f;
                    s[i] += (rng.NextSingle() * 2f - 1f) * env * 0.9f;
                }
                s = Echo(s, 0.09f, 0.3f, 3);
                break;
            }
            case Fx.Ghost:
            {
                // A second, slightly slower copy makes a hollow, doubled voice, then a long cold echo.
                var o = new float[s.Length];
                for (int i = 0; i < s.Length; i++)
                {
                    float wob = 0.012f * Rate * (1f + MathF.Sin(i * MathF.Tau * 0.7f / Rate));
                    int j = i - (int)wob;
                    o[i] = s[i] * 0.7f + (j >= 0 ? s[j] : 0f) * 0.6f;
                }
                s = Echo(o, 0.23f, 0.45f, 6);
                break;
            }
            case Fx.Growl:
            {
                // Rough the voice up with a throaty rumble and a little overdrive.
                for (int i = 0; i < s.Length; i++)
                {
                    float rumble = 0.75f + 0.25f * MathF.Sin(i * MathF.Tau * 32f / Rate);
                    s[i] = MathF.Tanh(s[i] * rumble * 2.6f) * 0.8f;
                }
                s = Echo(s, 0.13f, 0.28f, 3);
                break;
            }
        }
        float peak = 0.001f;
        foreach (var v in s) peak = MathF.Max(peak, MathF.Abs(v));
        for (int i = 0; i < s.Length; i++) s[i] *= 0.95f / peak;
        return s;
    }

    /// <summary>Repeats the sound <paramref name="taps"/> times, <paramref name="delay"/> seconds apart, each quieter.</summary>
    static float[] Echo(float[] s, float delay, float gain, int taps)
    {
        int d = (int)(delay * Rate);
        var o = new float[s.Length + d * taps];
        float g = 1f;
        for (int t = 0; t <= taps; t++, g *= gain)
            for (int i = 0; i < s.Length; i++) o[i + d * t] += s[i] * g;
        return o;
    }

    // ------------------------------------------------------------------ playing

    /// <summary>Once a frame on the main thread: start any freshly made line, and tidy up finished ones.</summary>
    public static void Update()
    {
        while (done.TryDequeue(out var line))
        {
            if (line.Gen != Volatile.Read(ref gen)) continue;
            if (line.Important) importantPending = false;
            if (line.Pcm.Length == 0) continue;
            if (loaded) { Raylib.StopSound(current); Raylib.UnloadSound(current); loaded = false; }
            fixed (short* p = line.Pcm)
            {
                var w = new Wave { SampleCount = (uint)line.Pcm.Length, SampleRate = Rate, SampleSize = 16, Channels = 1, Data = p };
                current = Raylib.LoadSoundFromWave(w);
            }
            loaded = true;
            currentImportant = line.Important;
            Raylib.SetSoundPitch(current, line.Pitch);
            Raylib.SetSoundVolume(current, line.Volume);
            Raylib.PlaySound(current);
        }
        if (loaded && !Raylib.IsSoundPlaying(current)) { Raylib.UnloadSound(current); loaded = false; }
    }

    /// <summary>Stops whatever is being said (leaving a fight, quitting to the title).</summary>
    public static void Stop()
    {
        Interlocked.Increment(ref gen);
        importantPending = false;
        if (loaded) { Raylib.StopSound(current); Raylib.UnloadSound(current); loaded = false; }
    }

    public static void Shutdown() => Stop();
}
