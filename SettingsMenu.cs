using BepInEx.Configuration;

namespace ManualShotgun;

/// <summary>Read by the F12 menu, which looks for a class with this name and these fields.</summary>
internal sealed class ConfigurationManagerAttributes
{
    public int? Order;
    public string? Category;
}

/// <summary>
/// Adds settings to the F12 menu in the order they are added, instead of by name. The heading in the menu can differ
/// from the section in the config file, which has to stay the same or players would lose their settings.
/// </summary>
internal sealed class SettingsMenu(ConfigFile config)
{
    private int _order = 1000;

    public ConfigEntry<T> Add<T>(string heading, string section, string name, T value, string description) =>
        config.Bind(section, name, value, new ConfigDescription(description, null,
            new ConfigurationManagerAttributes { Order = _order--, Category = heading }));
}
