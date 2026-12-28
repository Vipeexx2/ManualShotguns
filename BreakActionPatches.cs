using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using BarrelOp = EFT.Player.FirearmController.ReloadMultiBarrelOperation;
using CylinderOp = EFT.Player.FirearmController.ReloadCylinderMagOperation;

namespace ManualShotgun;

/// <summary>Takes over when the local player starts loading the MTs-255.</summary>
public sealed class CylinderStartPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(CylinderOp), nameof(CylinderOp.Start),
        new[] { typeof(AmmoPack), typeof(Callback), typeof(bool) });

    [PatchPostfix]
    private static void Postfix(CylinderOp __instance)
    {
        try
        {
            if (Plugin.ManualLoading.Value && __instance.Player.IsYourPlayer && ShotgunCheck.IsShotgun(__instance.Controller))
            {
                LoadSession.Begin(new CylinderSession(__instance));
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Could not start manual loading: {ex}");
        }
    }
}

public sealed class CylinderShellPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(CylinderOp), nameof(CylinderOp.AddAmmoToMag));

    [PatchPrefix]
    private static void Prefix(CylinderOp __instance)
    {
        if (LoadSession.Owns(__instance.Pointer) && LoadSession.Current is CylinderSession session)
        {
            session.BeforeShellFinished();
        }
    }
}

/// <summary>Takes over when the local player starts loading a double-barrel.</summary>
public sealed class BarrelStartPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(BarrelOp), nameof(BarrelOp.Start),
        new[] { typeof(Player.FirearmController.ReloadMultiBarrelResult), typeof(Callback) });

    [PatchPostfix]
    private static void Postfix(BarrelOp __instance)
    {
        try
        {
            if (!Plugin.ManualLoading.Value || !__instance.Player.IsYourPlayer || !ShotgunCheck.IsShotgun(__instance.Controller))
            {
                return;
            }

            var session = new BarrelSession(__instance);
            if (session.HasWork)
            {
                LoadSession.Begin(session);
            }
            else
            {
                Plugin.LogSource.LogWarning("Could not read the shells to load, the game reloads normally.");
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Could not start manual loading: {ex}");
        }
    }
}

public sealed class BarrelShellShownPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(BarrelOp), nameof(BarrelOp.OnMagAppeared));

    [PatchPrefix]
    private static bool Prefix(BarrelOp __instance)
    {
        if (!LoadSession.Owns(__instance.Pointer) || LoadSession.Current is not BarrelSession session)
        {
            return true;
        }

        try
        {
            session.ShowShell();
            return false;
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Could not show a single shell: {ex}");
            return true;
        }
    }
}

/// <summary>Leaving RELOAD END early makes the game fire the rest of its events, which would end the reload.</summary>
public sealed class BarrelFinishPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(BarrelOp), nameof(BarrelOp.AddAmmoToMag));

    [PatchPrefix]
    private static bool Prefix(BarrelOp __instance) =>
        !(LoadSession.Owns(__instance.Pointer) && LoadSession.Current is BarrelSession { MayFinish: false });
}
