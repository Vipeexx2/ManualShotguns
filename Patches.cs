using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.InputSystem;
using EFT.InventoryLogic;
using EFT.InventoryLogic.Operations;
using HarmonyLib;
using FireOp = EFT.Player.FirearmController.FireOperation;
using FireOpBase = EFT.Player.FirearmController.FireOperationBase;
using LoadOp = EFT.Player.FirearmController.ReloadInternalMagOperation;
using Spawn = EFT.Player.FirearmController.SpawnOperation;

namespace ManualShotgun;

/// <summary>Takes over when the local player starts loading shells into a tube.</summary>
public sealed class LoadStartPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(LoadOp), nameof(LoadOp.Start), new[] { typeof(AmmoPack), typeof(Callback) });

    [PatchPostfix]
    private static void Postfix(LoadOp __instance)
    {
        try
        {
            if (Plugin.ManualLoading.Value && __instance.Player.IsYourPlayer && ShotgunCheck.IsShotgun(__instance.Controller))
            {
                LoadSession.Begin(new TubeSession(__instance));
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Could not start manual loading: {ex}");
            if (FirstShellTakenPatch.IsPutOff(__instance))
            {
                FirstShellTakenPatch.Take(__instance);
            }
        }
    }
}

/// <summary>
/// With an empty chamber the game takes the first shell from the rig as soon as the reload starts. Puts that off until
/// the shell is asked for, so that nothing is loaded if the player stops before that.
/// </summary>
public sealed class FirstShellTakenPatch : ModulePatch
{
    private static IntPtr _putOff;

    protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(LoadOp), nameof(LoadOp.Prepare));

    internal static bool IsPutOff(LoadOp operation) => _putOff != IntPtr.Zero && _putOff == operation.Pointer;

    /// <summary>Do what was put off.</summary>
    internal static void Take(LoadOp operation)
    {
        _taking = true;
        try
        {
            _putOff = IntPtr.Zero;
            operation.Prepare();
        }
        finally
        {
            _taking = false;
        }
    }

    private static bool _taking;

    [PatchPrefix]
    private static bool Prefix(LoadOp __instance)
    {
        if (_taking)
        {
            return true;
        }

        try
        {
            var weapon = __instance.Weapon;
            if (!Plugin.ManualLoading.Value || !__instance.Player.IsYourPlayer || !ShotgunCheck.IsShotgun(__instance.Controller))
            {
                return true;
            }

            _putOff = IntPtr.Zero;
            if (!weapon.HasChambers || weapon.ChamberAmmoCount > 0 || weapon.MalfState.State != Weapon.EMalfunctionState.None)
            {
                return true;
            }

            _putOff = __instance.Pointer;
            return false;
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Could not put off the first shell: {ex}");
            return true;
        }
    }
}

public sealed class ShellInsertedPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(LoadOp), nameof(LoadOp.AddAmmoToMag));

    [PatchPrefix]
    private static void Prefix(LoadOp __instance)
    {
        if (LoadSession.Owns(__instance.Pointer) && LoadSession.Current is TubeSession session)
        {
            session.BeforeShellInserted();
        }
    }

    [PatchPostfix]
    private static void Postfix(LoadOp __instance)
    {
        if (LoadSession.Owns(__instance.Pointer) && LoadSession.Current is TubeSession session)
        {
            session.OnShellInserted();
        }
    }
}

/// <summary>Holds the pump after the local player fires a pump-action.</summary>
public sealed class ShotStartPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(FireOp), nameof(FireOp.Start));

    [PatchPostfix]
    private static void Postfix(FireOp __instance)
    {
        try
        {
            if (!Plugin.ManualPump.Value || !__instance.Player.IsYourPlayer)
            {
                return;
            }

            var profile = PumpProfile.For(__instance.Controller);
            if (profile != null)
            {
                PumpShot.Begin(__instance, profile);
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Could not hold the pump: {ex}");
        }
    }
}

/// <summary>Putting the weapon away must not pump it. PumpShot ends the shot on its next update.</summary>
public sealed class ShotHidePatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(FireOpBase), nameof(FireOpBase.HideWeapon));

    [PatchPostfix]
    private static void Postfix(FireOpBase __instance)
    {
        if (PumpShot.Owns(__instance.Pointer))
        {
            PumpShot.Current!.Hiding = true;
        }
    }
}

/// <summary>
/// Drawing a weapon with an empty chamber and shells in the tube normally pumps it. The game has already moved the
/// shell when Start returns, so show the animator a chambered weapon and leave it unpumped.
/// </summary>
public sealed class DrawPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(Spawn), nameof(Spawn.Start), new[] { typeof(GameAction) });

    [PatchPostfix]
    private static void Postfix(Spawn __instance)
    {
        try
        {
            var weapon = __instance.Weapon;
            if (__instance._ammoFromMagToChamber == null || !Plugin.ManualPump.Value || !__instance.Player.IsYourPlayer
                || PumpProfile.For(__instance.Controller) == null || weapon.MalfState.State != Weapon.EMalfunctionState.None)
            {
                return;
            }

            UnpumpedWeapons.Add(UnpumpedWeapons.KeyOf(__instance.Controller), null);
            __instance._ammoFromMagToChamber = null;
            __instance.FirearmsAnimator.SetAmmoInChamber(weapon.ChamberAmmoCount);
            __instance.FirearmsAnimator.SetAmmoOnMag(weapon.GetCurrentMagazineCount());
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Could not keep the pump still while drawing: {ex}");
        }
    }
}

/// <summary>No reload of any kind until the weapon is pumped.</summary>
public sealed class ReloadLockPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(Player.FirearmController), nameof(Player.FirearmController.CanStartReload));

    [PatchPostfix]
    private static void Postfix(Player.FirearmController __instance, ref bool __result)
    {
        if (__result && NeedsPump(__instance))
        {
            __result = false;
        }
    }

    internal static bool NeedsPump(Player.FirearmController controller) =>
        PumpShot.Uses(controller) || UnpumpedWeapons.Contains(controller);
}

/// <summary>Same for dragging shells or parts in the inventory. Moving the weapon itself stays possible.</summary>
public sealed class WeaponPartsLockPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(Player.FirearmController), nameof(Player.FirearmController.CanExecute));

    [PatchPostfix]
    private static void Postfix(Player.FirearmController __instance, IInventoryOperation operation, ref bool __result)
    {
        if (!__result || !ReloadLockPatch.NeedsPump(__instance) || !__instance.HasPartOfWeapon(operation))
        {
            return;
        }

        var item = (operation as Il2CppObjectBase)?.TryCast<IOneItemOperation>()?.Item1;
        if (item != null && item.Id != __instance.Item.Id)
        {
            __result = false;
        }
    }
}

#if SPT5 // SPT 4.1.7 has no such limit
/// <summary>The pump or the next shell may wait for as long as the player likes.</summary>
public sealed class OperationDurationPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(Player.ObjectInHandsOperation), "GetMaxOperationDuration");

    [PatchPostfix]
    private static void Postfix(Player.ObjectInHandsOperation __instance, ref double __result)
    {
        if (LoadSession.Owns(__instance.Pointer) || PumpShot.Owns(__instance.Pointer))
        {
            __result = 1e9;
        }
    }
}
#endif

/// <summary>Reload pumps after a shot. While loading, fire inserts a shell and reload stops. Follows the key binds.</summary>
public sealed class InputPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(FirearmHandsInputTranslator), nameof(FirearmHandsInputTranslator.TranslateCommand));

    [PatchPrefix]
    private static bool Prefix(FirearmHandsInputTranslator __instance, ECommand command, ref InputNode.ETranslateResult __result,
        bool __runOriginal)
    {
        // ManualReloading or ManualBolties may already have used the key.
        if (!__runOriginal || !Handle(__instance, command))
        {
            return true;
        }

        __result = InputNode.ETranslateResult.Ignore;
        return false;
    }

    private static bool Handle(FirearmHandsInputTranslator translator, ECommand command)
    {
        if (DetachKey.Swallows(command) || ReloadHold.Swallows(command))
        {
            return true;
        }

        var session = LoadSession.Current;
        if (session != null)
        {
            switch (command)
            {
                case ECommand.ToggleShooting:
                    session.Click();
                    return true;
                case ECommand.ReloadWeapon:
                    session.RequestStop();
                    return true;
                case ECommand.UnloadMagazine:
                    DetachKey.Used();
                    session.RequestStop();
                    return true;
                case ECommand.ToggleAlternativeShooting:
                    return session.ClickAim();

                // The game keeps aiming for as long as it thinks the button is held, so it must see both of these.
#if SPT5
                case ECommand.PressAlternativeShooting:
                    session.HoldAim(true);
                    return false;
#endif
                case ECommand.EndAlternativeShooting:
                    session.HoldAim(false);
                    return false;
                case ECommand.QuickReloadWeapon:
                    return true;
                default:
                    return false;
            }
        }

        if (command == ECommand.ToggleShooting && Settle.BlocksTrigger(translator._player))
        {
            return true;
        }

        if ((command is ECommand.ReloadWeapon or ECommand.QuickReloadWeapon) && Settle.BlocksReload(translator._player))
        {
            return true;
        }

        var shot = PumpShot.Current;
        if (shot == null)
        {
            return UnpumpedWeapons.Intercept(translator._player, command)
                || (command == ECommand.UnloadMagazine && DetachKey.Start(translator));
        }

        switch (command)
        {
            case ECommand.ToggleShooting:
                return shot.Waiting;

            // With Ctrl or Alt held the game turns the reload key into one of the other two.
            case ECommand.ReloadWeapon:
            case ECommand.QuickReloadWeapon:
            case ECommand.UnloadMagazine:
            case ECommand.ChamberUnload:
                if (shot.Waiting)
                {
                    shot.Pump();
                }

                return true;
            default:
                return false;
        }
    }
}
