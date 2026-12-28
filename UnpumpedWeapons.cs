using EFT;
using EFT.InputSystem;
using EFT.InventoryLogic;
using UnityEngine;
using Controller = EFT.Player.FirearmController;

namespace ManualShotgun;

/// <summary>
/// Shotguns no longer in a shot but still to be pumped: put away, inventory opened, or drawn with an empty chamber.
/// The game already moved the next shell into the chamber, so what is left is to keep the weapon from firing and to
/// play the pump half of the fire animation on reload.
/// </summary>
internal static class UnpumpedWeapons
{
    private const float BlendSeconds = 0.1f;
    private const float GiveUpSeconds = 5f;

    /// <summary>Weapon key (see <see cref="KeyOf"/>) -> the spent shell still in it.</summary>
    private static readonly Dictionary<string, Ammo?> Spent = new();

    private static Controller? _controller;
    private static PumpProfile? _profile;
    private static string _key = "";
    private static bool _playing;
    private static bool _seen;
    private static bool _ejected;
    private static bool _fed;
    private static float _elapsed;

    public static void Add(string key, Ammo? spent)
    {
        Spent[key] = spent;
        Plugin.LogSource.LogInfo($"Shotgun {key} left unpumped.");
    }

    public static bool Any => Spent.Count > 0;

    public static void Remove(string key) => Spent.Remove(key);

    public static bool Contains(Controller controller) => Spent.Count > 0
        && controller._player?.IsYourPlayer == true && Spent.ContainsKey(KeyOf(controller));

    /// <summary>
    /// The id of the weapon the player really owns. In the hideout the player holds copies with new ids, made again
    /// on every visit, so look up the original in the same equipment slot.
    /// </summary>
    public static string KeyOf(Controller controller)
    {
        var weapon = controller.Item;
        var hideoutPlayer = controller._player?.TryCast<HideoutPlayer>();
        var slotId = hideoutPlayer == null ? null : weapon.Parent?.Container?.ID;
        var slots = hideoutPlayer?.OriginalInventory?.Inventory?.Equipment?.Slots;
        if (slotId != null && slots != null)
        {
            foreach (var slot in slots)
            {
                var original = slot?.ID == slotId ? slot.ContainedItem : null;
                if (original != null && original.StringTemplateId == weapon.StringTemplateId)
                {
                    return original.Id;
                }
            }
        }

        return weapon.Id;
    }

    /// <summary>Returns true if the command must not reach the game.</summary>
    public static bool Intercept(Player? player, ECommand command)
    {
        if (Spent.Count == 0)
        {
            return false;
        }

        var controller = player?.HandsController?.TryCast<Controller>();
        if (controller == null || !Contains(controller))
        {
            return false;
        }

        switch (command)
        {
            case ECommand.ReloadWeapon:
            case ECommand.QuickReloadWeapon:
            case ECommand.UnloadMagazine:
            case ECommand.ChamberUnload:
                if (!_playing)
                {
                    // Starts from Tick, as soon as the weapon is fully drawn.
                    _controller = controller;
                    _key = KeyOf(controller);
                }

                return true;
            case ECommand.ToggleShooting:
                return true;
            case ECommand.CheckChamber:
            case ECommand.CheckAmmo:
            case ECommand.CheckFireMode:
            case ECommand.ChangeWeaponMode:
            case ECommand.ExamineWeapon:
            case ECommand.FoldStock:
                return _playing;
            default:
                return false;
        }
    }

    public static void Tick()
    {
        if (ReferenceEquals(_controller, null))
        {
            return;
        }

        try
        {
            Step();
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Could not work the pump, the weapon is ready to fire again: {ex}");
            Finish();
        }
    }

    private static void Step()
    {
        var controller = _controller;
        if (controller == null)
        {
            Stop();
            return;
        }

        var idle = controller.CurrentOperation?.TryCast<Controller.Idling>() != null;
        if (!_playing)
        {
            if (idle)
            {
                Play(controller);
            }

            return;
        }

        if (!idle)
        {
            Stop();
            return;
        }

        var state = controller.FirearmsAnimator.Animator.GetCurrentAnimatorStateInfo(FirearmsAnimator.HANDS_LAYER_INDEX);
        _elapsed += Time.deltaTime;
        if (state.fullPathHash == PumpProfile.FireState)
        {
            _seen = true;
            if (!_ejected && state.normalizedTime >= _profile!.Eject)
            {
                Eject(controller);
            }

            if (!_fed && state.normalizedTime >= _profile!.Feed)
            {
                Feed(controller);
            }
        }
        else if (_seen || _elapsed > GiveUpSeconds)
        {
            Finish();
        }
    }

    private static void Play(Controller controller)
    {
        var layer = FirearmsAnimator.HANDS_LAYER_INDEX;
        var animator = PumpProfile.UnityAnimator(controller);
        _profile = PumpProfile.Any(controller);
        if (_profile == null || animator == null || !animator.HasState(layer, PumpProfile.FireState))
        {
            Finish();
            return;
        }

        _playing = true;
        _seen = _ejected = _fed = false;
        _elapsed = 0f;

        // Skip the shot half. The blend time counts in lengths of the current state, the offset in the new one's.
        var length = Mathf.Max(animator.GetCurrentAnimatorStateInfo(layer).length, BlendSeconds);
        animator.CrossFade(PumpProfile.FireState, BlendSeconds / length, layer, _profile.Hold);
    }

    private static void Eject(Controller controller)
    {
        _ejected = true;
        var firearms = controller.Firearms;
        firearms.DestroyPatronInWeapon(0);
        if (Spent.TryGetValue(_key, out var spent) && spent != null)
        {
            firearms.SetRoundIntoWeapon(spent, 0);
            firearms.MoveAmmoFromChamberToShellPort(true, 0);
            firearms.StartSpawnShell(controller._player.Velocity * 0.66f, 0);
        }
    }

    private static void Feed(Controller controller)
    {
        _fed = true;
        var weapon = controller.Item;
        var next = weapon.HasChambers ? weapon.Chambers[0].ContainedItem?.TryCast<Ammo>() : null;
        if (next != null)
        {
            controller.Firearms.SetRoundIntoWeapon(next, 0);
        }
    }

    /// <summary>Interrupted. If the case is still in, the pump has to be worked again.</summary>
    private static void Stop()
    {
        if (_playing && _ejected)
        {
            Finish();
            return;
        }

        _controller = null;
        _playing = false;
    }

    private static void Finish()
    {
        Spent.Remove(_key);
        _controller = null;
        _playing = false;
    }
}
