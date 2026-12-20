namespace Oraclover;

static class Program
{
    /// <summary>
    ///  The main entry point for the application.
    /// </summary>
    [STAThread]
    static void Main()
    {
        // To customize application configuration such as set high DPI settings or default font,
        // see https://aka.ms/applicationconfiguration.
        ApplicationConfiguration.Initialize();

        ThemeProfile themeProfile;
        try
        {
            themeProfile = ThemeProfileStore.LoadDefault();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Unable to load the saved theme profile. The default theme will be used.{Environment.NewLine}{ex.Message}",
                "Theme profile",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            themeProfile = ThemeProfile.CreateLight();
        }
        ThemeManager.SetProfile(themeProfile);

        using LoginForm loginForm = new LoginForm();

        if (loginForm.ShowDialog() == DialogResult.OK)
        {
            Application.Run(new DatabaseBrowserForm(loginForm.ConnectionString));
        }
    }    
}