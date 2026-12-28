using EFT.InventoryLogic;
using UnityEngine;
using Controller = EFT.Player.FirearmController;

namespace ManualShotgun;

internal static class ShotgunCheck
{
    private static readonly int BoltState = Animator.StringToHash("Hands.FIRE RELOAD");

    /// <summary>Also by caliber, because guns from mods are not always filed under shotguns.</summary>
    public static bool IsShotgun(Controller controller)
    {
        var weapon = controller.Item;
        if (weapon.WeapClass != "shotgun" && weapon.AmmoCaliber is not ("Caliber12g" or "Caliber20g" or "Caliber23x75")
            && !WorksLikeOne(controller))
        {
            return false;
        }

        // Lever-actions have no separate animation for the bolt. ManualBoltReload loads those.
        return !weapon.BoltAction
            || PumpProfile.UnityAnimator(controller)?.HasState(FirearmsAnimator.HANDS_LAYER_INDEX, BoltState) == true;
    }

    /// <summary>Pump-action and double-barreled rifles from mods.</summary>
    private static bool WorksLikeOne(Controller controller)
    {
        var weapon = controller.Item;
        return weapon.ReloadMode switch
        {
            Weapon.EReloadMode.InternalMagazine => !weapon.BoltAction && PumpProfile.Any(controller) != null,
            Weapon.EReloadMode.OnlyBarrel => weapon.Chambers.Length > 1,
            _ => false,
        };
    }
}
