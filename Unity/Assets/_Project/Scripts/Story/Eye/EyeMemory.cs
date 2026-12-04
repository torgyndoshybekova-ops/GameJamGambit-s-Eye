using System;
using System.IO;
using Horse.Core;
using UnityEngine;

namespace Horse.Gameplay.Story.Eye
{
    /// <summary>
    /// Память Глаза за кампанию: каждый сюжетный забег добавляет в неё ходы игрока и обученный Алгоритм
    /// (PlayerProfile.Absorb). Финальный забег Главы VI стартует с этой памятью целиком (перенос 100%).
    /// Хранится рядом с сохранением кампании и сбрасывается вместе с ним.
    /// </summary>
    public sealed class EyeMemory
    {
        public const string FileName = "gambit-eye-memory.json";

        readonly string path;
        public PlayerProfile Profile { get; private set; } = new PlayerProfile();

        /// <summary>Ходов, которые Глаз запомнил за кампанию.</summary>
        public long Moves => Profile.TotalMoves;
        public int Runs => Profile.RunsPlayed;

        EyeMemory(string path) { this.path = path; }

        /// <summary>Память в persistentDataPath; persist=false — только в памяти (проверки, запись трейлера).</summary>
        public static EyeMemory Open(bool persist)
        {
            var memory = new EyeMemory(persist ? Path.Combine(Application.persistentDataPath, FileName) : null);
            memory.Load();
            return memory;
        }

        public void Absorb(GameSession session)
        {
            if (session == null || session.State != SessionState.GameOver || session.Summary == null) return;
            try
            {
                Profile.Absorb(session);
                Save();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("EyeMemory: run not absorbed: " + ex.Message);
            }
        }

        public void Reset()
        {
            Profile = new PlayerProfile();
            if (string.IsNullOrEmpty(path)) return;
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception ex) { Debug.LogWarning("EyeMemory: reset failed: " + ex.Message); }
        }

        void Load()
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            try { Profile = PlayerProfile.FromJson(File.ReadAllText(path)) ?? new PlayerProfile(); }
            catch (Exception ex)
            {
                Debug.LogWarning("EyeMemory: could not load, starting empty: " + ex.Message);
                Profile = new PlayerProfile();
            }
        }

        void Save()
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, Profile.ToJson(false));
            }
            catch (Exception ex)
            {
                Debug.LogWarning("EyeMemory: save failed: " + ex.Message);
            }
        }
    }
}
