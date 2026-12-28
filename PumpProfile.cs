using AnimationSystem;
using EFT.InventoryLogic;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;
using Controller = EFT.Player.FirearmController;

namespace ManualShotgun;

/// <summary>
/// Pump-actions play the shot and the pump as one animation. Times are fractions of it, read from the game's
/// animation events: Hold lies between the shot and the pump going back.
/// </summary>
internal sealed record PumpProfile(float Hold, float Eject, float Feed)
{
    public static readonly int FireState = Animator.StringToHash("Hands.FIRE");
    private static readonly int SemiAutoFireState = Animator.StringToHash("Hands.SA FIRE");

    // Reading the events can only fail for these. Guns from mods have other ids and need the events.
    private static readonly Dictionary<string, PumpProfile> Known = new()
    {
        ["54491c4f4bdc2db1078b4568"] = new(0.18f, 0.44f, 0.53f), // MP-133
        ["5a7828548dc32e5a9c28b516"] = new(0.18f, 0.49f, 0.55f), // M870
        ["5e870397991fd70db46995c8"] = new(0.18f, 0.49f, 0.55f), // M590A1
        ["5e848cc2988a8701445df1e8"] = new(0.22f, 0.45f, 0.50f), // KS-23M
        ["6259b864ebedf17603599e88"] = new(0.09f, 0.45f, 0.57f), // M3, pump mode only
    };

    /// <summary>By weapon template id. Null: not a pump-action.</summary>
    private static readonly Dictionary<string, PumpProfile?> Profiles = new();

    private const int MostTries = 5;
    private static readonly Dictionary<string, int> Tries = new();

    /// <summary>Null if the weapon is not a pump-action, or is one like the M3 switched to semi-auto.</summary>
    public static PumpProfile? For(Controller controller)
    {
        var profile = Any(controller);
        return profile != null && controller.Item.SelectedFireMode == Weapon.EFireMode.semiauto
            && UnityAnimator(controller)?.HasState(FirearmsAnimator.HANDS_LAYER_INDEX, SemiAutoFireState) != false
            ? null
            : profile;
    }

    /// <summary>The same regardless of fire mode, for a weapon already known to be unpumped.</summary>
    public static PumpProfile? Any(Controller controller)
    {
        var id = controller.Item.StringTemplateId;
        if (Known.TryGetValue(id, out var profile) || Profiles.TryGetValue(id, out profile))
        {
            return profile;
        }

        // Reading a gun's animations takes a moment. Don't do that for every rifle at its first shot.
        if (controller.Item.ReloadMode != Weapon.EReloadMode.InternalMagazine && !ShotgunCheck.IsShotgun(controller))
        {
            return Profiles[id] = null;
        }

        var animator = UnityAnimator(controller);
        var events = animator == null ? null : GunEvents.Read(animator, FireState);
        if (events == null || events.Count == 0)
        {
            // Not ready yet, or a gun that has none. Reading is slow, so don't try again at every shot forever.
            var tries = Tries.GetValueOrDefault(id) + 1;
            Tries[id] = tries;
            if (tries >= MostTries)
            {
                Profiles[id] = null;
            }

            return null;
        }

        var back = events.FirstSound("PumpBack");
        if (!controller.Item.BoltAction && back is > 0.05f)
        {
            // The same proportions as the known guns. Some feed the chamber at the shot already, unseen.
            var eject = events.First("ShellEject", back.Value) ?? back.Value + 0.12f;
            profile = new PumpProfile(back.Value * 0.59f, eject, events.First("AddAmmoInChamber", eject) ?? eject + 0.06f);
        }

        Profiles[id] = profile;
        Plugin.LogSource.LogInfo($"{id} read from its animations: {profile?.ToString() ?? "not a pump-action"}");
        return profile;
    }

    public static Animator? UnityAnimator(Controller controller) =>
        (controller.FirearmsAnimator?.Animator as Il2CppObjectBase)?.TryCast<UnityAnimatorWrapper>()?.Animator;
}
