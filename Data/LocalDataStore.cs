using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Oraclover
{
    internal sealed record ConnectionProfile(
        string Username, string Host, int Port, string Service, bool UseTcps)
    {
        public override string ToString() => $"{Username} @ {Host}:{Port}/{Service}";
    }

    internal sealed class WorksheetData
    {
        [JsonRequired]
        public List<string> History { get; set; } = new List<string>();
        [JsonRequired]
        public List<string> Favorites { get; set; } = new List<string>();
        public bool HistoryEnabled { get; set; }
    }

    internal static class LocalDataStore
    {
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            WriteIndented = true,
            RespectRequiredConstructorParameters = true
        };
        private static readonly object Sync = new object();
        private static readonly string ProfilesPath =
            Path.Combine(AppContext.BaseDirectory, "connections.json");
        private static readonly string WorksheetPath =
            Path.Combine(AppContext.BaseDirectory, "worksheet.json");

        public static List<ConnectionProfile> LoadProfiles() =>
            LoadProfiles(ProfilesPath);

        internal static List<ConnectionProfile> LoadProfiles(string path) =>
            Read<List<ConnectionProfile>>(path) ?? new List<ConnectionProfile>();

        public static void SaveProfile(ConnectionProfile profile) =>
            SaveProfile(ProfilesPath, profile);

        internal static void SaveProfile(string path, ConnectionProfile profile)
        {
            Update(path, () => new List<ConnectionProfile>(), profiles =>
            {
                profiles.RemoveAll(p => SameConnection(p, profile));
                profiles.Add(profile);
            });
        }

        public static void DeleteProfile(ConnectionProfile profile) =>
            DeleteProfile(ProfilesPath, profile);

        internal static void DeleteProfile(string path, ConnectionProfile profile)
        {
            Update(path, () => new List<ConnectionProfile>(),
                profiles => profiles.RemoveAll(p => SameConnection(p, profile)));
        }

        public static WorksheetData LoadWorksheet() =>
            LoadWorksheet(WorksheetPath);

        internal static WorksheetData LoadWorksheet(string path) =>
            Read<WorksheetData>(path) ?? new WorksheetData();

        public static void SetHistoryEnabled(bool enabled) =>
            SetHistoryEnabled(WorksheetPath, enabled);

        internal static void SetHistoryEnabled(string path, bool enabled) =>
            Update(path, () => new WorksheetData(), data => data.HistoryEnabled = enabled);

        public static void AddHistory(string sql) =>
            AddHistory(WorksheetPath, sql);

        internal static void AddHistory(string path, string sql)
        {
            if (!LoadWorksheet(path).HistoryEnabled) return;

            Update(path, () => new WorksheetData(), data =>
            {
                data.History.RemoveAll(item => item == sql);
                data.History.Insert(0, sql);
                if (data.History.Count > 200)
                {
                    data.History.RemoveRange(200, data.History.Count - 200);
                }
            }, data => data.HistoryEnabled);
        }

        public static void AddFavorite(string sql) =>
            AddFavorite(WorksheetPath, sql);

        internal static void AddFavorite(string path, string sql)
        {
            Update(path, () => new WorksheetData(), data =>
            {
                if (!data.Favorites.Contains(sql, StringComparer.Ordinal))
                {
                    data.Favorites.Add(sql);
                }
            });
        }

        public static void RemoveWorksheetEntry(string sql, bool favorite) =>
            RemoveWorksheetEntry(WorksheetPath, sql, favorite);

        internal static void RemoveWorksheetEntry(string path, string sql, bool favorite)
        {
            Update(path, () => new WorksheetData(), data =>
                (favorite ? data.Favorites : data.History).RemoveAll(item => item == sql));
        }

        private static bool SameConnection(ConnectionProfile left, ConnectionProfile right) =>
            string.Equals(left.Username, right.Username, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(left.Host, right.Host, StringComparison.OrdinalIgnoreCase) &&
            left.Port == right.Port &&
            string.Equals(left.Service, right.Service, StringComparison.OrdinalIgnoreCase);

        private static T? Read<T>(string path) where T : class
        {
            if (!File.Exists(path)) return null;
            T value = JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options)
                ?? throw new InvalidDataException($"The file '{path}' is empty or invalid.");
            if (value is WorksheetData data &&
                (data.History == null || data.Favorites == null ||
                 data.History.Any(string.IsNullOrWhiteSpace) ||
                 data.Favorites.Any(string.IsNullOrWhiteSpace)))
            {
                throw new InvalidDataException($"The file '{path}' has invalid worksheet lists.");
            }
            if (value is List<ConnectionProfile> profiles && profiles.Any(p =>
                p == null || string.IsNullOrWhiteSpace(p.Username) ||
                string.IsNullOrWhiteSpace(p.Host) || string.IsNullOrWhiteSpace(p.Service) ||
                p.Port is < 1 or > 65535))
            {
                throw new InvalidDataException($"The file '{path}' has an invalid connection profile.");
            }
            return value;
        }

        private static void Update<T>(
            string path, Func<T> create, Action<T> change, Func<T, bool>? shouldUpdate = null)
            where T : class
        {
            lock (Sync)
            {
                using FileStream fileLock = new FileStream(
                    path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None,
                    bufferSize: 1, options: FileOptions.DeleteOnClose);
                T data = Read<T>(path) ?? create();
                if (shouldUpdate != null && !shouldUpdate(data)) return;
                change(data);
                string temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(temporaryPath, JsonSerializer.Serialize(data, Options));
                    File.Move(temporaryPath, path, true);
                }
                finally
                {
                    if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
                }
            }
        }
    }
}
