using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;
#if SPT5
using BepInEx.Unity.IL2CPP;
using BepInEx.Unity.IL2CPP.Configuration;
#endif

namespace ManualShotgun;

[BepInPlugin("com.vipeexx2.manualshotgun", "ManualShotguns", "2.0.0")]
#if SPT5
[BepInDependency("com.sptushonka.core", ">=5.0.1")]
public sealed class Plugin : BasePlugin
#else
[BepInDependency("com.SPT.core", "4.1.0")]
public sealed class Plugin : BaseUnityPlugin
#endif
{
    internal static ManualLogSource LogSource { get; private set; } = null!;
    internal static ConfigEntry<bool> ManualLoading { get; private set; } = null!;
    internal static ConfigEntry<bool> FirstShellClick { get; private set; } = null!;
    internal static ConfigEntry<bool> CloseWhenFull { get; private set; } = null!;
    internal static ConfigEntry<bool> ManualPump { get; private set; } = null!;
    internal static ConfigEntry<bool> IgnoreExtraClicks { get; private set; } = null!;
    internal static ConfigEntry<bool> ClickToStop { get; private set; } = null!;
    internal static ConfigEntry<bool> HoldToLoad { get; private set; } = null!;
    /// <summary>Hold the fire button to keep loading.</summary>
    internal static ConfigEntry<bool> HoldClick { get; private set; } = null!;
    internal static ConfigEntry<KeyboardShortcut> PumpKey { get; private set; } = null!;
    internal static ConfigEntry<bool> SmoothBarrels { get; private set; } = null!;
    internal static ConfigEntry<bool> M3FirstShell { get; private set; } = null!;
    internal static ConfigEntry<bool> SmoothKs23 { get; private set; } = null!;
    internal static ConfigEntry<bool> M870Stop { get; private set; } = null!;

#if SPT5
    public override void Load()
    {
        LogSource = Log;
        SetUp(() => AddComponent<ShotgunRunner>());
    }
#else
    private void Awake()
    {
        LogSource = Logger;
        SetUp(() => gameObject.AddComponent<ShotgunRunner>());
    }
#endif

    private void SetUp(Action addRunner)
    {
        // Called "Manual Shell Loading" up to 1.0.0.
        var loading = Config.Bind("General", "Manual Shell Loading", true, "");
        var wasOff = !loading.Value;
        Config.Remove(loading.Definition);

        var menu = new SettingsMenu(Config);
        ManualLoading = menu.Add("Reloading", "General", "Reload Overhaul", true,
            "Turns the reloading part of the mod on or off. On: the reload key or Tarkov's Detach magazine key starts loading, fire inserts one shell, either key stops. Applies to tube-fed shotguns, double-barrels and the MTs-255. Off: shotguns reload normally and you only work the pump by hand.");
        if (wasOff)
        {
            ManualLoading.Value = false;
        }

        FirstShellClick = menu.Add("Reloading", "General", "First Shell Needs Click", true,
            "When the shotgun is empty, the first shell also waits for a click. Off: it goes in by itself after pressing reload.");
        CloseWhenFull = menu.Add("Reloading", "General", "Close Double-Barrel When Full", false,
            "Close a double-barrel by itself once every barrel is loaded. Off: it stays open until you press reload.");

        ManualPump = menu.Add("After A Shot", "General", "Manual Pump After Shot", true,
            "After a shot a pump-action shotgun stays unpumped until you press the reload or unload chamber key.");

        PumpKey = menu.Add("Controls", "Controls", "Pump Key", KeyboardShortcut.Empty,
            "An extra key or mouse button that works the pump after a shot. The reload key keeps working too. With Hold Reload Key To Load on, holding it also loads.");
        HoldToLoad = menu.Add("Controls", "Controls", "Hold Reload Key To Load", false,
            "Hold the reload key or the Pump Key to load shell after shell, let go to stop and close. Also goes on with a reload you started with a short press. A short press still works as usual.");
        HoldClick = menu.Add("Controls", "Controls", "Hold Left Click To Load", false,
            "While reloading, hold the fire button to load shell after shell, let go to stop. The gun stays open until you press reload. A short click still loads one shell. With Click Again To Stop on, only a short click stops.");
        IgnoreExtraClicks = menu.Add("Controls", "Controls", "Ignore Extra Clicks", true,
            "A click only counts once the previous shell is in, so clicking fast does not load more shells than you want. Off: extra clicks are remembered while a shell goes in.");
        ClickToStop = menu.Add("Controls", "Controls", "Click Again To Stop", false,
            "Clicking again while a shell is going in finishes that shell and closes the gun, so it is ready to fire. Such a click then never counts as another shell, whatever Ignore Extra Clicks is set to.");

        SmoothBarrels = menu.Add("Animations", "Animations", "Smooth Double-Barrel", true,
            "The hand glides down to the rig after opening a double-barrel and after each shell, instead of stopping halfway.");
        SmoothKs23 = menu.Add("Animations", "Animations", "Smooth KS-23", true,
            "Softer pauses while loading the KS-23M, and a slower return of the hand when you stop.");
        M3FirstShell = menu.Add("Animations", "Animations", "Better M3 First Shell In Pump Mode", true,
            "An empty Benelli M3 in pump mode waits with the hand at the rig instead of floating next to the gun, and closes with its own animation.");
        M870Stop = menu.Add("Animations", "Animations", "Better M870 Stop When Empty", true,
            "Stopping on an empty M870 or M590A1 just closes the pump, instead of swinging the gun around.");

        try
        {
            Startup.CheckGame();
            Startup.EnableAll(
                new LoadStartPatch(),
                new FirstShellTakenPatch(),
                new ShellInsertedPatch(),
                new FirstShellPatch(),
                new CylinderStartPatch(),
                new CylinderClosingPatch(),
                new EmptyFireModePatch(),
                new CylinderShellPatch(),
                new BarrelStartPatch(),
                new BarrelShellShownPatch(),
                new BarrelFinishPatch(),
#if SPT5
                new OperationDurationPatch(),
#endif
                new AnimationSpeedPatch(),
                new DrawPatch(),
                new ShotStartPatch(),
                new ShotHidePatch(),
                new ReloadLockPatch(),
                new WeaponPartsLockPatch(),
                new InputPatch());
            addRunner();
            LogSource.LogInfo("ManualShotgun loaded.");
        }
        catch (Exception ex)
        {
            LogSource.LogError($"ManualShotgun is off because it does not work with this SPT version, look for an update of the mod. Details: {ex}");
        }
    }
}

/// <summary>Drives shell loading and pumping once per frame.</summary>
public sealed class ShotgunRunner : MonoBehaviour
{
#if SPT5
    public ShotgunRunner(IntPtr ptr) : base(ptr) { }
#endif

    private void Update()
    {
        ManualShotgun.PumpKey.Tick();
        DetachKey.Tick();
        ReloadHold.Tick();
        FireHold.Tick();
        LoadSession.TickCurrent();
        PumpShot.TickCurrent();
        UnpumpedWeapons.Tick();
        HandShell.Tick();
    }
}
