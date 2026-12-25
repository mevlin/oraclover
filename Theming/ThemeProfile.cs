using System;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Oraclover
{
    internal sealed class ThemeProfile
    {
        public int SchemaVersion { get; set; } = 1;
        public string Background { get; set; } = "#F3F4F6";
        public string Surface { get; set; } = "#FFFFFF";
        public string Foreground { get; set; } = "#1F1F1F";
        public string Accent { get; set; } = "#D3E3FD";
        public string Border { get; set; } = "#C7CDD4";
        public string AlternateRow { get; set; } = "#F7F9FC";
        public string FontFamily { get; set; } = "Segoe UI";
        public float FontSize { get; set; } = 9F;

        public static ThemeProfile CreateFallbackLight()
        {
            return new ThemeProfile();
        }

        public ThemeProfile Copy()
        {
            return (ThemeProfile)MemberwiseClone();
        }
    }

    internal static class ThemeProfileStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        public static string DefaultProfilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Oraclover",
            "theme.json");

        public static string ThemeDirectoryPath =>
            Path.Combine(AppContext.BaseDirectory, "themes");

        public static ThemeProfile LoadLight() =>
            Load(Path.Combine(ThemeDirectoryPath, "Light.json"));

        public static ThemeProfile LoadDefault()
        {
            if (!File.Exists(DefaultProfilePath)) return LoadLight();

            ThemeProfile saved = Load(DefaultProfilePath);
            return IsRetiredPreset(saved) ? LoadLight() : saved;
        }

        private static bool IsRetiredPreset(ThemeProfile profile)
        {
            return string.Equals(profile.Background, "#0B1020", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(profile.Surface, "#151B2B", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(profile.Foreground, "#F4F7FF", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(profile.Accent, "#7257D9", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(profile.Border, "#2B3550", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(profile.AlternateRow, "#111827", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(profile.FontFamily, "Segoe UI", StringComparison.OrdinalIgnoreCase) &&
                profile.FontSize == 9F;
        }

        public static ThemeProfile Load(string path)
        {
            string json = File.ReadAllText(path);
            ThemeProfile? profile = JsonSerializer.Deserialize<ThemeProfile>(json);
            if (profile == null)
            {
                throw new InvalidDataException("The selected file does not contain a theme profile.");
            }

            Validate(profile);
            return profile;
        }

        public static void Save(string path, ThemeProfile profile)
        {
            Validate(profile);
            string json = JsonSerializer.Serialize(profile, JsonOptions);
            File.WriteAllText(path, json);
        }

        public static void SaveDefault(ThemeProfile profile)
        {
            string path = DefaultProfilePath;
            string? directory = Path.GetDirectoryName(path);
            if (directory == null)
            {
                throw new InvalidOperationException("The application theme profile path is invalid.");
            }

            Directory.CreateDirectory(directory);
            Save(path, profile);
        }

        private static void Validate(ThemeProfile profile)
        {
            if (profile.SchemaVersion != 1)
            {
                throw new InvalidDataException(
                    $"Theme profile version {profile.SchemaVersion} is not supported.");
            }

            ValidateColor(profile.Background, nameof(profile.Background));
            ValidateColor(profile.Surface, nameof(profile.Surface));
            ValidateColor(profile.Foreground, nameof(profile.Foreground));
            ValidateColor(profile.Accent, nameof(profile.Accent));
            ValidateColor(profile.Border, nameof(profile.Border));
            ValidateColor(profile.AlternateRow, nameof(profile.AlternateRow));

            if (string.IsNullOrWhiteSpace(profile.FontFamily) ||
                !float.IsFinite(profile.FontSize) ||
                profile.FontSize is < 8F or > 24F)
            {
                throw new InvalidDataException(
                    "The profile must specify an installed font and a font size from 8 to 24 points.");
            }

            using InstalledFontCollection fonts = new InstalledFontCollection();
            if (!fonts.Families.Any(font => string.Equals(
                font.Name, profile.FontFamily, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException(
                    $"The font '{profile.FontFamily}' is not installed on this computer.");
            }
        }

        private static void ValidateColor(string? value, string propertyName)
        {
            if (value == null || value.Length != 7 || value[0] != '#')
            {
                throw new InvalidDataException(
                    $"{propertyName} must be a six-digit hexadecimal color such as #336699.");
            }

            for (int i = 1; i < value.Length; i++)
            {
                if (!Uri.IsHexDigit(value[i]))
                {
                    throw new InvalidDataException(
                        $"{propertyName} must be a six-digit hexadecimal color such as #336699.");
                }
            }
        }
    }
}
