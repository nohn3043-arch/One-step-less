using OneStepLess.Services;

namespace OneStepLess;

public static class AppServices
{
    public static ConfigStore Config { get; private set; } = null!;
    public static IconService Icons { get; private set; } = null!;
    public static SettingsStore Settings { get; private set; } = null!;
    public static SigninService Signin { get; private set; } = null!;
    public static WebAppStore Web { get; private set; } = null!;
    public static WebIconService WebIcons { get; private set; } = null!;
    public static WebSigninService WebSignin { get; private set; } = null!;

    public static void Initialize()
    {
        Config = new ConfigStore();
        Icons = new IconService(Config);
        Settings = new SettingsStore(Config.SettingsPath);
        Signin = new SigninService(Config.SigninStatePath, Config.SigninCatalogPath);
        Web = new WebAppStore(Config.WebAppsPath);
        WebIcons = new WebIconService(Config.WebIconsDir);
        WebSignin = new WebSigninService(Config.WebSigninStatePath);
    }
}
