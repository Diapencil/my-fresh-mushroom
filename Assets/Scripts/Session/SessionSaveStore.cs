using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace MyFreshMushroom
{
    internal sealed class SessionSaveStore
    {
        private readonly string primary;
        private readonly string backup;
        private readonly string temporary;
        private bool preserveBackup;
        internal bool NeedsRepair { get; private set; }
        internal bool WriteBlocked { get; private set; }
        internal void BlockWrites() => WriteBlocked = true;
        internal bool HasSaveFiles => File.Exists(primary) || File.Exists(backup)
            || Directory.Exists(primary) || Directory.Exists(backup);

        internal SessionSaveStore(string directory)
        {
            primary = Path.Combine(directory, "save.json");
            backup = Path.Combine(directory, "save.json.bak");
            temporary = Path.Combine(directory, "save.json.tmp");
        }

        internal RestoredSession Load(Func<SessionSaveData, RestoredSession> restore)
        {
            bool found = HasSaveFiles;
            var result = Read(primary, restore, ref found);
            if (result != null || WriteBlocked) return result;
            preserveBackup = true;
            result = Read(backup, restore, ref found);
            if (result == null && found) WriteBlocked = true;
            NeedsRepair = result != null;
            if (NeedsRepair) Debug.LogWarning("Recovered the game from the backup save.");
            return result;
        }

        private RestoredSession Read(string path, Func<SessionSaveData, RestoredSession> restore, ref bool found)
        {
            byte[] original;
            try
            {
                original = File.ReadAllBytes(path);
                found = true;
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            catch (Exception error) when (IsFileError(error))
            {
                WriteBlocked = true;
                Debug.LogWarning($"Could not access save {path}: {error.Message}");
                return null;
            }

            try
            {
                using var reader = new StreamReader(new MemoryStream(original), Encoding.UTF8, true);
                var data = JsonUtility.FromJson<SessionSaveData>(reader.ReadToEnd());
                if (data != null && data.version > SessionSaveData.CurrentVersion)
                {
                    WriteBlocked = true;
                    Debug.LogWarning($"Save version {data.version} is newer than this game supports: {path}");
                    return null;
                }
                bool upgrading = data != null && data.version > 0 && data.version < SessionSaveData.CurrentVersion;
                if (upgrading)
                {
                    // Never fall back to an older snapshot if archiving the source failed.
                    try { ArchiveOriginal(data.version, original); }
                    catch (Exception error) when (IsFileError(error) || error is ArgumentException)
                    {
                        WriteBlocked = true;
                        Debug.LogWarning($"Could not archive save {path}: {error.Message}");
                        return null;
                    }
                }
                var result = SessionSaveMigration.TryUpgrade(data) ? restore(data) : null;
                if (result != null && upgrading) NeedsRepair = true;
                if (result == null) Debug.LogWarning($"Invalid save data: {path}");
                return result;
            }
            catch (Exception error) when (IsFileError(error) || error is ArgumentException)
            {
                Debug.LogWarning($"Could not read save {path}: {error.Message}");
                return null;
            }
        }

        private void ArchiveOriginal(int version, byte[] original)
        {
            string directory = Path.Combine(Path.GetDirectoryName(primary), "Backups");
            Directory.CreateDirectory(directory);
            string stem = Path.Combine(directory, $"save_v{version}");
            string path = stem + ".json";
            for (int suffix = 1; File.Exists(path); suffix++)
            {
                if (File.ReadAllBytes(path).SequenceEqual(original)) return;
                path = $"{stem}_{suffix}.json";
            }
            string staging = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(original, 0, original.Length);
                    stream.Flush(true);
                }
                File.Move(staging, path);
            }
            finally { TryDelete(staging); }
        }

        internal bool Write(SessionSaveData data, bool reset = false)
        {
            if (WriteBlocked) return false;
            string resetBackup = temporary + ".backup";
            string previousBackup = temporary + ".previous";
            bool backupReplaced = false;
            bool committed = false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(primary));
                string json = JsonUtility.ToJson(data, true);
                WriteTemporary(temporary, json);
                if (reset)
                {
                    // Put the fresh snapshot in the backup before committing the primary. After the
                    // primary is replaced neither load path can recover the previous game.
                    WriteTemporary(resetBackup, json);
                    if (File.Exists(backup)) File.Replace(resetBackup, backup, previousBackup);
                    else File.Move(resetBackup, backup);
                    backupReplaced = true;
                }
                if (File.Exists(primary))
                    File.Replace(temporary, primary, reset || preserveBackup ? null : backup);
                else
                    File.Move(temporary, primary);
                committed = true;
                preserveBackup = false;
                NeedsRepair = false;
                return true;
            }
            catch (Exception error) when (IsFileError(error) || error is ArgumentException)
            {
                Debug.LogWarning($"Could not save the game: {error.Message}");
                if (backupReplaced)
                {
                    try
                    {
                        if (File.Exists(previousBackup)) File.Replace(previousBackup, backup, null);
                        else File.Delete(backup);
                    }
                    catch (Exception rollbackError) when (IsFileError(rollbackError))
                    {
                        Debug.LogWarning($"Could not restore the previous backup: {rollbackError.Message}");
                    }
                }
                return false;
            }
            finally
            {
                TryDelete(temporary);
                if (reset)
                {
                    TryDelete(resetBackup);
                    if (committed) TryDelete(previousBackup);
                }
            }
        }

        private static void WriteTemporary(string path, string json)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(true);
        }

        private static void TryDelete(string path)
        {
            try { File.Delete(path); }
            catch (Exception error) when (IsFileError(error))
            {
                Debug.LogWarning($"Could not clean up temporary save {path}: {error.Message}");
            }
        }

        private static bool IsFileError(Exception error) =>
            error is IOException || error is UnauthorizedAccessException || error is NotSupportedException
            || error is System.Security.SecurityException;
    }
}
