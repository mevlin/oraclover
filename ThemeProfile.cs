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
        public string Background { get; set; } = "#F0F0F0";
        public string Surface { get; set; } = "#FFFFFF";
        public string Foreground { get; set; } = "#202020";
        public string Accent { get; set; } = "#0078D4";
        public string Border { get; set; } = "#B0B0B0";
        public string AlternateRow { get; set; } = "#F5F5F5";
        public string FontFamily { get; set; } = "Segoe UI";
        public float FontSize { get; set; } = 9F;

        public static ThemeProfile CreateLight()
        {
            return new ThemeProfile();
        }

        public static ThemeProfile CreateDark()
        {
            return new ThemeProfile
            {
                Background = "#1E1E1E",
                Surface = "#2D2D30",
                Foreground = "#E6E6E6",
                Accent = "#37557D",
                Border = "#46464A",
                AlternateRow = "#262628"
            };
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

        public static ThemeProfile LoadDefault()
        {
            return File.Exists(DefaultProfilePath)
                ? Load(DefaultProfilePath)
                : ThemeProfile.CreateLight();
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
