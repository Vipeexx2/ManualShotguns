using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace ManualShotgun;

[BepInPlugin("com.vipeexx2.manualshotgun", "ManualShotguns", "1.7.4")]
[BepInDependency("com.sptushonka.core", ">=5.0.1")]
public sealed class Plugin : BasePlugin
{
    internal static ManualLogSource LogSource { get; private set; } = null!;
    internal static ConfigEntry<bool> ManualLoading { get; private set; } = null!;
    internal static ConfigEntry<bool> FirstShellClick { get; private set; } = null!;
    internal static ConfigEntry<bool> CloseWhenFull { get; private set; } = null!;
    internal static ConfigEntry<bool> ManualPump { get; private set; } = null!;
    internal static ConfigEntry<bool> SmoothBarrels { get; private set; } = null!;
    internal static ConfigEntry<bool> M3FirstShell { get; private set; } = null!;
    internal static ConfigEntry<bool> SmoothKs23 { get; private set; } = null!;
    internal static ConfigEntry<bool> M870Stop { get; private set; } = null!;

    public override void Load()
    {
        LogSource = Log;
        ManualLoading = Config.Bind("General", "Manual Shell Loading", true,
            "Reload key starts loading, fire inserts one shell, reload key stops. Applies to tube-fed shotguns, double-barrels and the MTs-255.");
        FirstShellClick = Config.Bind("General", "First Shell Needs Click", true,
            "When the shotgun is empty, the first shell also waits for a click. Off: it goes in by itself after pressing reload.");
        CloseWhenFull = Config.Bind("General", "Close Double-Barrel When Full", false,
            "Close a double-barrel by itself once every barrel is loaded. Off: it stays open until you press reload.");
        ManualPump = Config.Bind("General", "Manual Pump After Shot", true,
            "After a shot a pump-action shotgun stays unpumped until you press the reload or unload chamber key.");

        SmoothBarrels = Config.Bind("Animations", "Smooth Double-Barrel", true,
            "The hand glides down to the rig after opening a double-barrel and after each shell, instead of stopping halfway.");
        M3FirstShell = Config.Bind("Animations", "Better M3 First Shell In Pump Mode", true,
            "An empty Benelli M3 in pump mode waits with the hand at the rig instead of floating next to the gun, and closes with its own animation.");
        SmoothKs23 = Config.Bind("Animations", "Smooth KS-23", true,
            "Softer pauses while loading the KS-23M, and a slower return of the hand when you stop.");
        M870Stop = Config.Bind("Animations", "Better M870 Stop When Empty", true,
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
                new OperationDurationPatch(),
                new DrawPatch(),
                new ShotStartPatch(),
                new ShotHidePatch(),
                new ReloadLockPatch(),
                new WeaponPartsLockPatch(),
                new InputPatch());
            AddComponent<ShotgunRunner>();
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
    public ShotgunRunner(IntPtr ptr) : base(ptr) { }

    private void Update()
    {
        LoadSession.TickCurrent();
        PumpShot.TickCurrent();
        UnpumpedWeapons.Tick();
        HandShell.Tick();
    }
}
