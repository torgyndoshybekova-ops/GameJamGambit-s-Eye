using System;
using System.Collections.Generic;
using Horse.Core;

namespace Horse.Gameplay.Gambit
{
    /// <summary>Timed excerpts of the authored chapters. Dialogue text has a single source in Story JSON.</summary>
    public sealed class CutsceneCaptionTrack
    {
        public const float PrologueDuration = 36f;
        public const float HeartDuration = 30f;

        public sealed class Cue
        {
            public float Start { get; }
            public string NodeId { get; }
            public int LineIndex { get; }
            public string Speaker { get; }
            public string Text { get; }
            public string DisplayText { get; }

            internal Cue(float start, string node, int index, StoryLine line)
            {
                Start = start; NodeId = node; LineIndex = index;
                Speaker = line.Speaker;
                Text = line.Text;
                // Keep the chosen captain class open when a cutscene runs outside CampaignDirector.
                string speaker = Speaker == "{captain}" ? "Капитан" : Speaker;
                DisplayText = speaker == "Рассказчик" ? Text : speaker + ": «" + Text + "»";
            }
        }

        readonly List<Cue> cues = new List<Cue>();
        public IReadOnlyList<Cue> Cues => cues.AsReadOnly();
        public string ChapterId { get; }
        public float Duration { get; }

        CutsceneCaptionTrack(StoryChapter chapter, string expectedId, float duration)
        {
            if (chapter == null) throw new ArgumentNullException(nameof(chapter));
            if (!string.Equals(chapter.ChapterId, expectedId, StringComparison.Ordinal))
                throw new ArgumentException("Expected authored chapter: " + expectedId, nameof(chapter));
            ChapterId = chapter.ChapterId;
            Duration = duration;
        }

        public static CutsceneCaptionTrack Prologue(StoryChapter chapter)
        {
            var track = new CutsceneCaptionTrack(chapter, "prologue", PrologueDuration);
            StoryNode wake = chapter.GetNode("prologue.wake");
            if (wake != null && wake.Lines.Count > 10)
            {
                track.Add(chapter, 0f, "prologue.wake", 0, "Рассказчик");
                track.Add(chapter, 8.5f, "prologue.wake", 10, "Рассказчик");
                track.Add(chapter, 24f, "prologue.gate", 0, "Рассказчик");
                track.Add(chapter, 29f, "prologue.gate", 1, "Глаз");
                track.Add(chapter, 32.5f, "prologue.gate", 2, "{captain}");
            }
            else
            {
                track.Add(chapter, 0f, "prologue.wake", 0, "Рассказчик");
                track.Add(chapter, 12f, "prologue.captain", 0, "Рассказчик");
                track.Add(chapter, 24f, "prologue.gate", 0, "Рассказчик");
            }
            return track;
        }

        public static CutsceneCaptionTrack Heart(StoryChapter chapter)
        {
            var track = new CutsceneCaptionTrack(chapter, "chapter5", HeartDuration);
            StoryNode entry = chapter.GetNode("chapter5.entry");
            if (entry != null && entry.Lines.Count > 1)
            {
                track.Add(chapter, 0f, "chapter5.entry", 0, "Рассказчик");
                track.Add(chapter, 6f, "chapter5.entry", 1, "Глаз");
                track.Add(chapter, 16.5f, "chapter5.vision", 0, "Рассказчик");
                track.Add(chapter, 25.4f, "chapter5.vision", 2, "Волшебник");
            }
            else
            {
                track.Add(chapter, 0f, "chapter5.entry", 0, "Рассказчик");
                track.Add(chapter, 9f, "chapter5.rings", 0, "Рассказчик");
                track.Add(chapter, 18f, "chapter5.sacrifice", 0, "Чародей");
                track.Add(chapter, 24f, "chapter5.vision", 0, "Рассказчик");
            }
            return track;
        }

        public string At(float seconds)
        {
            if (float.IsNaN(seconds) || seconds < 0f || cues.Count == 0) return string.Empty;
            for (int i = cues.Count - 1; i >= 0; i--)
                if (seconds >= cues[i].Start) return cues[i].DisplayText;
            return string.Empty;
        }

        void Add(StoryChapter chapter, float start, string nodeId, int lineIndex, string expectedSpeaker)
        {
            StoryNode node = chapter.GetNode(nodeId);
            if (node == null || lineIndex >= node.Lines.Count || lineIndex < 0 ||
                node.Lines[lineIndex].Speaker != expectedSpeaker || string.IsNullOrWhiteSpace(node.Lines[lineIndex].Text))
                throw new InvalidOperationException("Authored cutscene line missing or reordered: " + ChapterId + "/" + nodeId + "/" + lineIndex);
            if (start < 0f || start >= Duration || (cues.Count > 0 && start <= cues[cues.Count - 1].Start))
                throw new ArgumentOutOfRangeException(nameof(start));
            cues.Add(new Cue(start, nodeId, lineIndex, node.Lines[lineIndex]));
        }
    }
}
