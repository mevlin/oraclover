namespace Oraclover.Tests;

public class ThemeProfileStoreTests
{
    [Fact]
    public void FallbackProfileCanBeSavedAndLoaded()
    {
        string path = Path.Combine(Path.GetTempPath(), $"oraclover-theme-{Guid.NewGuid():N}.json");
        try
        {
            ThemeProfile original = ThemeProfile.CreateFallbackLight();
            ThemeProfileStore.Save(path, original);

            ThemeProfile loaded = ThemeProfileStore.Load(path);

            Assert.Equal(original.SchemaVersion, loaded.SchemaVersion);
            Assert.Equal(original.Background, loaded.Background);
            Assert.Equal(original.Foreground, loaded.Foreground);
            Assert.Equal(original.FontFamily, loaded.FontFamily);
            Assert.Equal(original.FontSize, loaded.FontSize);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("{\"SchemaVersion\":2}")]
    [InlineData("{\"Background\":\"#invalid\"}")]
    [InlineData("{\"FontSize\":7}")]
    public void InvalidProfilesAreRejected(string json)
    {
        string path = Path.Combine(Path.GetTempPath(), $"oraclover-theme-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, json);

            Assert.Throws<InvalidDataException>(() => ThemeProfileStore.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
