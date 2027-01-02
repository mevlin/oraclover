using System.Text.Json;

namespace Oraclover.Tests;

public class LocalDataStoreTests
{
    [Fact]
    public void ProfilesPersistReplaceCaseInsensitivelyAndDelete()
    {
        string path = Path.Combine(Path.GetTempPath(), $"oraclover-test-{Guid.NewGuid():N}.json");
        try
        {
            ConnectionProfile original = new ConnectionProfile("Alice", "DB", 1521, "Service", true);
            ConnectionProfile replacement = new ConnectionProfile("alice", "db", 1521, "service", false);
            ConnectionProfile other = new ConnectionProfile("Bob", "db", 1521, "service", true);

            Assert.Empty(LocalDataStore.LoadProfiles(path));
            LocalDataStore.SaveProfile(path, original);
            LocalDataStore.SaveProfile(path, other);
            LocalDataStore.SaveProfile(path, replacement);

            Assert.Equal(new[] { other, replacement }, LocalDataStore.LoadProfiles(path));
            LocalDataStore.DeleteProfile(path, original);
            Assert.Equal(new[] { other }, LocalDataStore.LoadProfiles(path));
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".lock");
        }
    }

    [Fact]
    public void InvalidStoredProfileIsRejected()
    {
        string path = Path.Combine(Path.GetTempPath(), $"oraclover-test-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path,
                "[{\"Username\":\"alice\",\"Host\":\"db\",\"Port\":0,\"Service\":\"svc\",\"UseTcps\":true}]");

            Assert.Throws<InvalidDataException>(() => LocalDataStore.LoadProfiles(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void WorksheetHistoryIsDeduplicatedAndLimitedAndFavoritesAreIndependent()
    {
        string path = Path.Combine(Path.GetTempPath(), $"oraclover-test-{Guid.NewGuid():N}.json");
        try
        {
            LocalDataStore.SetHistoryEnabled(path, true);
            for (int i = 0; i < 201; i++)
            {
                LocalDataStore.AddHistory(path, $"SELECT {i} FROM dual");
            }

            LocalDataStore.AddHistory(path, "SELECT 100 FROM dual");
            LocalDataStore.AddFavorite(path, "SELECT 100 FROM dual");
            LocalDataStore.AddFavorite(path, "SELECT 100 FROM dual");

            WorksheetData data = LocalDataStore.LoadWorksheet(path);
            Assert.Equal(200, data.History.Count);
            Assert.Equal("SELECT 100 FROM dual", data.History[0]);
            Assert.DoesNotContain("SELECT 0 FROM dual", data.History);
            Assert.Single(data.History, sql => sql == "SELECT 100 FROM dual");
            Assert.Equal(new[] { "SELECT 100 FROM dual" }, data.Favorites);

            LocalDataStore.RemoveWorksheetEntry(path, "SELECT 100 FROM dual", favorite: false);
            data = LocalDataStore.LoadWorksheet(path);
            Assert.DoesNotContain("SELECT 100 FROM dual", data.History);
            Assert.Single(data.Favorites);
            LocalDataStore.RemoveWorksheetEntry(path, "SELECT 100 FROM dual", favorite: true);
            Assert.Empty(LocalDataStore.LoadWorksheet(path).Favorites);
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".lock");
        }
    }

    [Fact]
    public void HistoryIsOptInAndDisablingItPreservesExistingEntries()
    {
        string path = Path.Combine(Path.GetTempPath(), $"oraclover-test-{Guid.NewGuid():N}.json");
        try
        {
            Assert.False(LocalDataStore.LoadWorksheet(path).HistoryEnabled);
            LocalDataStore.AddHistory(path, "SELECT 'private' FROM dual");
            Assert.False(File.Exists(path));

            LocalDataStore.SetHistoryEnabled(path, true);
            LocalDataStore.AddHistory(path, "SELECT 1 FROM dual");
            LocalDataStore.AddFavorite(path, "SELECT 2 FROM dual");
            Assert.True(LocalDataStore.LoadWorksheet(path).HistoryEnabled);

            LocalDataStore.SetHistoryEnabled(path, false);
            LocalDataStore.AddHistory(path, "SELECT 'private' FROM dual");
            WorksheetData data = LocalDataStore.LoadWorksheet(path);
            Assert.False(data.HistoryEnabled);
            Assert.Equal(new[] { "SELECT 1 FROM dual" }, data.History);
            Assert.Equal(new[] { "SELECT 2 FROM dual" }, data.Favorites);
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".lock");
        }
    }

    [Fact]
    public void ExistingWorksheetHistoryDefaultsToDisabled()
    {
        string path = Path.Combine(Path.GetTempPath(), $"oraclover-test-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "{\"History\":[\"SELECT 1 FROM dual\"],\"Favorites\":[]}");
            LocalDataStore.AddHistory(path, "SELECT 2 FROM dual");

            WorksheetData data = LocalDataStore.LoadWorksheet(path);
            Assert.False(data.HistoryEnabled);
            Assert.Equal(new[] { "SELECT 1 FROM dual" }, data.History);

            LocalDataStore.SetHistoryEnabled(path, true);
            LocalDataStore.AddHistory(path, "SELECT 2 FROM dual");
            Assert.Equal(new[] { "SELECT 2 FROM dual", "SELECT 1 FROM dual" },
                LocalDataStore.LoadWorksheet(path).History);
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".lock");
        }
    }

    [Theory]
    [InlineData("{\"History\":[],\"Favorites\":null}")]
    [InlineData("{\"History\":[\"\"],\"Favorites\":[]}")]
    public void InvalidWorksheetListsAreRejected(string json)
    {
        string path = Path.Combine(Path.GetTempPath(), $"oraclover-test-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, json);

            Assert.Throws<InvalidDataException>(() => LocalDataStore.LoadWorksheet(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void StorageLockIsRemovedAfterSuccessfulAndFailedWrites()
    {
        string path = Path.Combine(Path.GetTempPath(), $"oraclover-test-{Guid.NewGuid():N}.json");
        string lockPath = path + ".lock";
        try
        {
            File.WriteAllText(lockPath, "");
            LocalDataStore.AddFavorite(path, "SELECT 1 FROM dual");
            Assert.False(File.Exists(lockPath));

            File.WriteAllText(path, "invalid json");
            Assert.Throws<JsonException>(() => LocalDataStore.AddFavorite(path, "SELECT 2 FROM dual"));
            Assert.False(File.Exists(lockPath));
            Assert.Equal("invalid json", File.ReadAllText(path));
        }
        finally
        {
            File.Delete(path);
            File.Delete(lockPath);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StorageLockRemainsExclusiveUntilItsOwnerClosesIt(bool deleteOnClose)
    {
        string path = Path.Combine(Path.GetTempPath(), $"oraclover-test-{Guid.NewGuid():N}.json");
        string lockPath = path + ".lock";
        try
        {
            using (FileStream held = new FileStream(
                lockPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
                bufferSize: 1, options: deleteOnClose ? FileOptions.DeleteOnClose : FileOptions.None))
            {
                Assert.Throws<IOException>(() => LocalDataStore.AddFavorite(path, "SELECT 1 FROM dual"));
                Assert.True(File.Exists(lockPath));
                Assert.False(File.Exists(path));
            }

            LocalDataStore.AddFavorite(path, "SELECT 1 FROM dual");
            Assert.False(File.Exists(lockPath));
            Assert.Equal(new[] { "SELECT 1 FROM dual" }, LocalDataStore.LoadWorksheet(path).Favorites);
        }
        finally
        {
            File.Delete(path);
            File.Delete(lockPath);
        }
    }
}
