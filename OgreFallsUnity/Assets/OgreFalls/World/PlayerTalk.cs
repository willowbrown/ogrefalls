using System.Collections.Generic;
using UnityEngine;

namespace OgreFalls.World
{
    /// <summary>
    /// Townsfolk speak out loud (GameVoice.cs): whatever they say in quotes is read out in their own voice, once per
    /// conversation, so buying something doesn't repeat the greeting.
    /// </summary>
    public sealed partial class Player
    {
        Npc talkingTo, lastTalker;
        float lastTalkEnd = -99f;
        Dialog heardDialog;
        readonly HashSet<string> saidThisTalk = new HashSet<string>();

        /// <summary>Starts a conversation (just before their dialog opens or their words are shown).</summary>
        void StartTalk(Npc npc)
        {
            if (npc != lastTalker || time - lastTalkEnd > 3f) saidThisTalk.Clear();
            talkingTo = lastTalker = npc;
            heardDialog = null;
        }

        /// <summary>Says the quoted words of a line in the voice of whoever you're talking to.</summary>
        void SpeakQuoted(IEnumerable<string> lines)
        {
            if (talkingTo == null) return;
            var said = new List<string>();
            foreach (var line in lines)
                foreach (var q in Voice.Quoted(line))
                    if (saidThisTalk.Add(q)) said.Add(q);
            if (said.Count > 0) Voice.Speak(string.Join(" ", said), Voice.TownVoice(talkingTo), 1f, important: false);
        }

        /// <summary>Once a frame: speak any new words in the open dialog; forget the conversation once it closes.</summary>
        void UpdateTownTalk()
        {
            var d = box.Open;
            if (d == null)
            {
                if (talkingTo != null && time - talkStarted > 0.2f) { lastTalkEnd = time; talkingTo = null; }
                heardDialog = null;
                return;
            }
            if (talkingTo == null || d == heardDialog) return;
            heardDialog = d;
            SpeakQuoted(d.Lines);
        }
        float talkStarted;

        /// <summary>Talks to someone: their business (a menu), or a few words.</summary>
        internal void TalkWith(Npc who)
        {
            StartTalk(who);
            talkStarted = time;
            if (Business(who)) { UpdateTownTalk(); return; }
            string s = Chat(who);
            Say(s);
            SpeakQuoted(new[] { s });
        }
    }
}
