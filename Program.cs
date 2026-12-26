using System.Text;

namespace Oraclover;

static class Program
{
    /// <summary>
    ///  The main entry point for the application.
    /// </summary>
    [STAThread]
    static void Main()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        AppErrorLog.InitializeExceptionHandlers();
        AppErrorLog.StartNewRun();
        // Configure WinForms for classic/high-DPI environments where
        // ApplicationConfiguration is unavailable.
        System.Windows.Forms.Application.EnableVisualStyles();
        System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
        AppErrorLog.WriteInformation(
            $"Application started. Version: " +
            $"{typeof(Program).Assembly.GetName().Version?.ToString() ?? "unknown"}; " +
            $".NET: {Environment.Version}");

        ThemeProfile themeProfile;
        if (ThemeManager.ThemeEditorEnabled)
        {
            try
            {
                themeProfile = ThemeProfileStore.LoadDefault();
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, "Loading saved theme profile");
                try
                {
                    themeProfile = ThemeProfileStore.LoadLight();
                }
                catch (Exception fallbackException)
                {
                    AppErrorLog.Write(fallbackException, "Loading the default light theme");
                    themeProfile = ThemeProfile.CreateFallbackLight();
                }
                MessageBox.Show(
                    $"Unable to load the selected theme. A light theme will be used.{Environment.NewLine}{ex.Message}",
                    "Theme profile",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
        else
        {
            themeProfile = ThemeProfile.CreateFallbackLight();
        }
        ThemeManager.SetProfile(themeProfile);

        Application.Run(new MainForm());
    }
}