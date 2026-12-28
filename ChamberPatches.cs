using System.Reflection;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using CylinderOp = EFT.Player.FirearmController.ReloadCylinderMagOperation;
using LoadOp = EFT.Player.FirearmController.ReloadInternalMagOperation;

namespace ManualShotgun;

/// <summary>The first shell of an empty shotgun waits for a click like the others.</summary>
public sealed class FirstShellPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(LoadOp), nameof(LoadOp.OnAddAmmoInChamber));

    [PatchPrefix]
    private static bool Prefix(LoadOp __instance) =>
        !(LoadSession.Owns(__instance.Pointer) && LoadSession.Current is TubeSession session && session.DeferFirstShell());
}

/// <summary>
/// Leaving an animation early makes the game fire the rest of its events. Once the MTs-255 is closing that must not
/// count as another shell.
/// </summary>
public sealed class CylinderClosingPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(CylinderOp), nameof(CylinderOp.OnAddAmmoInChamber));

    [PatchPrefix]
    private static bool Prefix(CylinderOp __instance) =>
        !(LoadSession.Owns(__instance.Pointer) && LoadSession.Current is CylinderSession && __instance._reloadEnded);
}

/// <summary>
/// The game refuses to change the fire mode of the M3 while its bolt is locked open, so not without loading a shell
/// first. Let the bolt go forward instead. Loading in pump mode would never release it.
/// </summary>
public sealed class EmptyFireModePatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(EFT.Player.FirearmController.Idling), nameof(EFT.Player.FirearmController.Idling.ChangeFireMode));

    [PatchPrefix]
    private static void Prefix(EFT.Player.FirearmController.Idling __instance, EFT.InventoryLogic.Weapon.EFireMode fireMode)
    {
        try
        {
            var weapon = __instance.Weapon;
            if (__instance.Player.IsYourPlayer && weapon.NoFiremodeOnBoltcatch && weapon.SelectedFireMode != fireMode
                && ShotgunCheck.IsShotgun(__instance.Controller) && __instance.FirearmsAnimator.GetBoltCatch())
            {
                __instance.FirearmsAnimator.SetBoltCatch(false);
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Could not release the bolt to change the fire mode: {ex}");
        }
    }
}
