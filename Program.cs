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
        // To customize application configuration such as set high DPI settings or default font,
        // see https://aka.ms/applicationconfiguration.
        ApplicationConfiguration.Initialize();
        AppErrorLog.WriteInformation(
            $"Application started. Version: " +
            $"{typeof(Program).Assembly.GetName().Version?.ToString() ?? "unknown"}; " +
            $".NET: {Environment.Version}");

        ThemeProfile themeProfile;
        if (!ThemeManager.ThemeEditorEnabled)
        {
            themeProfile = ThemeProfile.CreateLight();
        }
        else
        {
            try
            {
                themeProfile = ThemeProfileStore.LoadDefault();
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, "Loading saved theme profile");
                MessageBox.Show(
                    $"Unable to load the saved theme profile. The default theme will be used.{Environment.NewLine}{ex.Message}",
                    "Theme profile",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                themeProfile = ThemeProfile.CreateLight();
            }
        }
        ThemeManager.SetProfile(themeProfile);

        while (true)
        {
            using LoginForm loginForm = new LoginForm();
            if (loginForm.ShowDialog() != DialogResult.OK)
            {
                break;
            }

            using DatabaseBrowserForm browser =
                new DatabaseBrowserForm(
                    loginForm.ConnectionString,
                    loginForm.UsesTcps,
                    loginForm.ConnectionIdentity);
            Application.Run(browser);
            if (!browser.ReturnToLogin) break;
        }
    }    
}