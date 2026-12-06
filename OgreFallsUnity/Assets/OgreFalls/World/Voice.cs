using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace OgreFalls.World
{
    /// <summary>
    /// Bosses, townsfolk, and bandits and orcs with their battle cries speak out loud (Voice.cs), with the voices built
    /// into the computer: Windows speech (through PowerShell) or the Mac's own <c>say</c>. Speech is made on a
    /// background thread, dressed up for each speaker (deeper, echoing, growling...), then played through the game's
    /// audio so it obeys the sound switch and volume. A new line cuts off whatever was being said before.
    /// </summary>
    static class Voice
    {
        enum Fx { None, Hall, Hiss, Ghost, Growl }

        /// <summary>How each speaker sounds. Playing the speech slower makes it deeper, so speed it up first to match.</summary>
        readonly struct Profile
        {
            public readonly bool Female; public readonly float Pitch; public readonly int Speed; public readonly Fx Effect;
            public Profile(bool female, float pitch, int speed, Fx fx) { Female = female; Pitch = pitch; Speed = speed; Effect = fx; }
        }

        /// <summary>A boss's key, or a common foe's or townsperson's key and a number ("bandit#12"): the number gives
        /// each one a voice of their own, a little higher or deeper, and makes some bandits women.</summary>
        static Profile ProfileOf(string who)
        {
            int hash = who.IndexOf('#');
            string key = hash < 0 ? who : who.Substring(0, hash);
            int n = hash < 0 ? 0 : int.TryParse(who.Substring(hash + 1), out int v) ? Math.Abs(v) : 0;
            float vary = n % 7 * 0.025f - 0.075f;
            switch (key)
            {
                case "spiderqueen": return new Profile(true, 0.86f, 1, Fx.Hiss);
                case "banditlord": return new Profile(false, 0.93f, 0, Fx.Hall);
                case "wraithlord": return new Profile(false, 0.74f, 2, Fx.Ghost);
                case "ogreking": return new Profile(false, 0.68f, 2, Fx.Growl);
                case "hrimfang": return new Profile(false, 0.72f, 1, Fx.Hall);
                case "morvanna": return new Profile(true, 0.9f, 1, Fx.Hall);
                case "cinderqueen": return new Profile(true, 0.8f, 1, Fx.Hiss);
                case "bandit": return new Profile(n % 3 == 0, 0.97f + vary, 2, Fx.None);
                case "raider": return new Profile(n % 3 == 1, 0.9f + vary, 1, Fx.None);
                case "orc": return new Profile(false, 0.76f + vary, 3, Fx.Growl);
                case "goblin": return new Profile(n % 4 == 0, 1.32f + vary, 0, Fx.Hiss);
                case "hobgoblin": return new Profile(false, 1.12f + vary, 0, Fx.Hiss);
                case "ogre": return new Profile(false, 0.66f + vary, 3, Fx.Growl);
                case "brute": return new Profile(false, 0.6f + vary, 4, Fx.Growl);
                case "shaman": return new Profile(false, 0.74f + vary, 2, Fx.Ghost);
                case "villager": return new Profile(false, 1.0f + vary, 0, Fx.None);
                case "villagerf": return new Profile(true, 1.04f + vary, 0, Fx.None);
                case "innkeeper": return new Profile(false, 0.92f + vary * 0.5f, 0, Fx.None);
                case "shopkeeper": return new Profile(false, 1.02f + vary * 0.5f, 1, Fx.None);
                case "smith": return new Profile(false, 0.84f + vary * 0.5f, 1, Fx.None);
                case "wizard": return new Profile(false, 0.9f + vary * 0.5f, 0, Fx.Hall);
                case "priest": return new Profile(false, 0.95f + vary * 0.5f, -1, Fx.Hall);
                case "captain": return new Profile(false, 0.88f, 1, Fx.None);
                case "ferryman": return new Profile(false, 0.82f + vary * 0.5f, 1, Fx.None);
                case "recruit": return new Profile(false, 0.97f + vary, 0, Fx.None);
                case "recruitf": return new Profile(true, 1.02f + vary, 0, Fx.None);
                default: return new Profile(false, 0.9f, 0, Fx.Hall);
            }
        }

        readonly struct Job { public readonly string Text, Who; public readonly float Volume; public readonly bool Important; public readonly int Gen;
            public Job(string t, string w, float v, bool i, int g) { Text = t; Who = w; Volume = v; Important = i; Gen = g; } }
        readonly struct Line { public readonly float[] Pcm; public readonly int Rate; public readonly float Pitch, Volume; public readonly bool Important; public readonly int Gen;
            public Line(float[] p, int r, float pi, float v, bool i, int g) { Pcm = p; Rate = r; Pitch = pi; Volume = v; Important = i; Gen = g; } }

        static readonly ConcurrentQueue<Job> jobs = new ConcurrentQueue<Job>();
        static readonly ConcurrentQueue<Line> done = new ConcurrentQueue<Line>();
        static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static Thread worker;
        static volatile bool broken;
        static int gen, made;
        static AudioSource source;
        static bool currentImportant, importantPending;

        /// <summary>Off in batch-mode tests (they check what would be said, not the sound).</summary>
        public static bool Off;
        public static bool Broken => broken;
        public static int Made => made;
        public static string LastWho = "", LastText = "";
        /// <summary>Everything said, for the co-op host to pass on to its friend.</summary>
        public static System.Action<string, string, float, bool> Spoken;

        /// <summary>Whether a boss is speaking (or about to): battle cries wait their turn rather than cut it off.</summary>
        public static bool BossTalking => importantPending || (source != null && currentImportant && source.isPlaying);

        /// <summary>Says text in the voice of who. A boss's speech is important; anything else is skipped while a boss talks.</summary>
        public static void Speak(string text, string who, float volume = 1f, bool important = true)
        {
            LastWho = who; LastText = text;
            Spoken?.Invoke(text, who, volume, important);
            if (Off || broken || string.IsNullOrWhiteSpace(text)) return;
            if (!important && BossTalking) return;
            if (worker == null)
            {
                worker = new Thread(Work) { IsBackground = true, Name = "Voices" };
                worker.Start();
            }
            int g = Interlocked.Increment(ref gen);
            if (important) importantPending = true;
            jobs.Enqueue(new Job(text, who, volume, important, g));
            wake.Set();
        }

        /// <summary>Once a frame on the main thread: start any freshly made line.</summary>
        public static void Update()
        {
            while (done.TryDequeue(out var line))
            {
                if (line.Gen != Volatile.Read(ref gen)) continue;
                if (line.Important) importantPending = false;
                if (line.Pcm.Length == 0) continue;
                if (source == null)
                {
                    var host = new GameObject("Voice");
                    UnityEngine.Object.DontDestroyOnLoad(host);
                    source = host.AddComponent<AudioSource>();
                    source.playOnAwake = false;
                    source.spatialBlend = 0f;
                }
                if (source.clip != null) { source.Stop(); UnityEngine.Object.Destroy(source.clip); }
                var clip = AudioClip.Create("speech", line.Pcm.Length, 1, line.Rate, false);
                clip.SetData(line.Pcm, 0);
                source.clip = clip;
                source.pitch = line.Pitch;
                source.volume = line.Volume;
                currentImportant = line.Important;
                source.Play();
            }
        }

        /// <summary>Stops whatever is being said (leaving a fight, quitting to the title).</summary>
        public static void Stop()
        {
            Interlocked.Increment(ref gen);
            importantPending = false;
            if (source != null) source.Stop();
        }

        // ------------------------------------------------------------------ making speech

        static readonly bool mac = Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.OSXEditor;
        static readonly bool windows = Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor;
        static readonly string tempDir = Path.Combine(Application.temporaryCachePath, "voices");

        static void Work()
        {
            try { Directory.CreateDirectory(tempDir); }
            catch (Exception) { broken = true; return; }
            if (!windows && !mac) { broken = true; return; }
            int n = 0;
            while (true)
            {
                wake.WaitOne();
                while (jobs.TryDequeue(out var job))
                {
                    if (job.Gen != Volatile.Read(ref gen)) continue;   // something newer was said already
                    var p = ProfileOf(job.Who);
                    float[] s = null; int rate = 22050;
                    try
                    {
                        string wav = Path.Combine(tempDir, $"line{n++ % 4}.wav");
                        if (File.Exists(wav)) File.Delete(wav);
                        string text = job.Text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
                        if (windows ? WindowsSpeak(text, p, wav) : MacSpeak(text, p, wav)) s = ReadWav(wav, out rate);
                    }
                    catch (Exception e) { Debug.LogWarning("OgreFalls voices: " + e.Message); }
                    if (s == null || s.Length == 0) { done.Enqueue(new Line(Array.Empty<float>(), rate, 1f, 0f, job.Important, job.Gen)); continue; }
                    s = Apply(s, p.Effect, rate);
                    Interlocked.Increment(ref made);
                    done.Enqueue(new Line(s, rate, p.Pitch, job.Volume, job.Important, job.Gen));
                }
            }
        }

        // Windows: one PowerShell kept running, reading "gender<TAB>rate<TAB>file<TAB>text" lines and answering "ok".
        static Process ps;
        const string PsScript = @"
Add-Type -AssemblyName System.Speech
$s = New-Object System.Speech.Synthesis.SpeechSynthesizer
$f = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(22050, [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)
[Console]::Out.WriteLine('ready')
while ($true) {
  $l = [Console]::In.ReadLine()
  if ($l -eq $null) { break }
  $p = $l.Split([char]9, 4)
  try {
    try { $s.SelectVoiceByHints([System.Speech.Synthesis.VoiceGender]$p[0], [System.Speech.Synthesis.VoiceAge]::Adult) } catch {}
    $s.Rate = [int]$p[1]
    $s.SetOutputToWaveFile($p[2], $f)
    $s.Speak([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($p[3])))
    $s.SetOutputToNull()
    [Console]::Out.WriteLine('ok')
  } catch { [Console]::Out.WriteLine('fail') }
}";

        static bool WindowsSpeak(string text, Profile p, string wav)
        {
            if (ps == null || ps.HasExited)
            {
                // The script goes in plain and readable on one line (no encoded command, no change to the execution policy):
                // virus checkers rightly distrust a program that hands PowerShell hidden, encoded scripts.
                string oneLine = string.Join("; ", PsScript.Split(new[] { (char)13, (char)10 }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(l => l.Trim()).Where(l => l.Length > 0)).Replace("{; ", "{ ").Replace("; }", " }");
                ps = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -Command \"" + oneLine + "\"")
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
                });
                if (ps == null || ps.StandardOutput.ReadLine() != "ready") { broken = true; return false; }
            }
            string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
            ps.StandardInput.WriteLine($"{(p.Female ? "Female" : "Male")}\t{p.Speed}\t{wav}\t{b64}");
            ps.StandardInput.Flush();
            string answer = ps.StandardOutput.ReadLine();
            if (answer == null) { broken = true; return false; }
            return answer == "ok";
        }

        // The Mac: the built-in say command, with an English voice of the right sort if one is installed.
        static string macFemale, macMale;
        static bool macVoicesKnown;

        static bool MacSpeak(string text, Profile p, string wav)
        {
            if (!macVoicesKnown) { macVoicesKnown = true; PickMacVoices(); }
            string voice = p.Female ? macFemale : macMale;
            string txt = Path.ChangeExtension(wav, ".txt");
            File.WriteAllText(txt, text);
            int wpm = 180 + p.Speed * 18;
            string args = (voice != null ? $"-v \"{voice}\" " : "") + $"-r {wpm} -o \"{wav}\" --file-format=WAVE --data-format=LEI16@22050 -f \"{txt}\"";
            using (var pr = Process.Start(new ProcessStartInfo("/usr/bin/say", args) { UseShellExecute = false, CreateNoWindow = true }))
            {
                if (pr == null) { broken = true; return false; }
                if (!pr.WaitForExit(20000)) { try { pr.Kill(); } catch (Exception) { } return false; }
                return pr.ExitCode == 0 && File.Exists(wav);
            }
        }

        static void PickMacVoices()
        {
            var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var pr = Process.Start(new ProcessStartInfo("/usr/bin/say", "-v ?") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
                {
                    string all = pr.StandardOutput.ReadToEnd();
                    pr.WaitForExit(5000);
                    foreach (var row in all.Split('\n'))
                    {
                        int cut = row.IndexOf("  ", StringComparison.Ordinal);
                        if (cut > 0 && row.Contains("en_")) installed.Add(row.Substring(0, cut).Trim());
                    }
                }
            }
            catch (Exception) { }
            foreach (var v in new[] { "Samantha", "Karen", "Moira", "Tessa", "Victoria", "Fiona", "Serena" }) if (installed.Contains(v)) { macFemale = v; break; }
            foreach (var v in new[] { "Daniel", "Alex", "Fred", "Tom", "Rishi", "Ralph", "Aaron" }) if (installed.Contains(v)) { macMale = v; break; }
        }

        /// <summary>A WAV file's samples (16-bit, any rate, the first channel).</summary>
        static float[] ReadWav(string path, out int rate)
        {
            rate = 22050;
            var b = File.ReadAllBytes(path);
            if (b.Length < 44 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF") return null;
            int channels = 1, bits = 16, at = 12;
            while (at + 8 <= b.Length)
            {
                string id = Encoding.ASCII.GetString(b, at, 4);
                int size = BitConverter.ToInt32(b, at + 4);
                if (id == "fmt ") { channels = BitConverter.ToInt16(b, at + 10); rate = BitConverter.ToInt32(b, at + 12); bits = BitConverter.ToInt16(b, at + 22); }
                else if (id == "data")
                {
                    if (bits != 16) return null;
                    size = Math.Min(size, b.Length - at - 8);
                    int frames = size / (2 * channels);
                    var s = new float[frames];
                    for (int i = 0; i < frames; i++) s[i] = BitConverter.ToInt16(b, at + 8 + i * 2 * channels) / 32768f;
                    return s;
                }
                at += 8 + size + (size & 1);
            }
            return null;
        }

        // ------------------------------------------------------------------ making a voice sound like a boss

        static float[] Apply(float[] s, Fx fx, int rate)
        {
            switch (fx)
            {
                case Fx.Hall: s = Echo(s, 0.11f, 0.25f, 3, rate); break;   // a stone keep
                case Fx.Hiss:
                {
                    var rng = new System.Random(7);
                    float env = 0;
                    for (int i = 0; i < s.Length; i++)
                    {
                        env += (Mathf.Abs(s[i]) - env) * 0.01f;
                        s[i] += ((float)rng.NextDouble() * 2f - 1f) * env * 0.9f;
                    }
                    s = Echo(s, 0.09f, 0.3f, 3, rate);
                    break;
                }
                case Fx.Ghost:
                {
                    var o = new float[s.Length];
                    for (int i = 0; i < s.Length; i++)
                    {
                        float wob = 0.012f * rate * (1f + Mathf.Sin(i * Mathf.PI * 2f * 0.7f / rate));
                        int j = i - (int)wob;
                        o[i] = s[i] * 0.7f + (j >= 0 ? s[j] : 0f) * 0.6f;
                    }
                    s = Echo(o, 0.23f, 0.45f, 6, rate);
                    break;
                }
                case Fx.Growl:
                {
                    for (int i = 0; i < s.Length; i++)
                    {
                        float rumble = 0.75f + 0.25f * Mathf.Sin(i * Mathf.PI * 2f * 32f / rate);
                        s[i] = (float)Math.Tanh(s[i] * rumble * 2.6f) * 0.8f;
                    }
                    s = Echo(s, 0.13f, 0.28f, 3, rate);
                    break;
                }
            }
            float peak = 0.001f;
            foreach (var v in s) peak = Mathf.Max(peak, Mathf.Abs(v));
            for (int i = 0; i < s.Length; i++) s[i] *= 0.95f / peak;
            return s;
        }

        static float[] Echo(float[] s, float delay, float gain, int taps, int rate)
        {
            int d = (int)(delay * rate);
            var o = new float[s.Length + d * taps];
            float g = 1f;
            for (int t = 0; t <= taps; t++, g *= gain)
                for (int i = 0; i < s.Length; i++) o[i + d * t] += s[i] * g;
            return o;
        }

        // ------------------------------------------------------------------ who says what

        /// <summary>The parts of a line between double quotes.</summary>
        public static IEnumerable<string> Quoted(string line)
        {
            int at = 0;
            while (line != null)
            {
                int a = line.IndexOf('"', at);
                if (a < 0) yield break;
                int b = line.IndexOf('"', a + 1);
                if (b < 0) yield break;
                string s = line.Substring(a + 1, b - a - 1).Trim();
                if (s.Length > 0) yield return s;
                at = b + 1;
            }
        }

        static readonly HashSet<string> WomensNames = new HashSet<string>
        {
            "Ada", "Della", "Greta", "Jessa",
            "Sela", "Mira", "Kaye", "Ysolde", "Wren", "Isa", "Elowen", "Nessa",
            "Kira Stormblade", "Sigrun Frostbow", "Ashara Flamecaller",
        };

        /// <summary>Which voice a townsperson has: their job, and a number that makes each person sound a bit different.</summary>
        public static string TownVoice(Npc n)
        {
            int id = n.X * 31 + n.Z * 7;
            foreach (char ch in n.Name) id = unchecked(id * 17 + ch);
            id = Math.Abs(id % 1000);
            string key = n.Role switch
            {
                NpcRole.Innkeeper => "innkeeper",
                NpcRole.Priest => "priest",
                NpcRole.Ferryman or NpcRole.Boatman => "ferryman",
                NpcRole.Captain => "captain",
                NpcRole.Shopkeeper => n.Sprite == "smith" || n.Sprite == "wizard" ? n.Sprite : "shopkeeper",
                NpcRole.Recruit => WomensNames.Contains(n.Hire?.Name ?? "") ? "recruitf" : "recruit",
                _ => WomensNames.Contains(n.Name) ? "villagerf" : "villager",
            };
            return $"{key}#{id}";
        }
    }
}
