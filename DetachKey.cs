using EFT;
using EFT.InputSystem;
using EFT.InventoryLogic;
using UnityEngine;

namespace ManualShotgun;

/// <summary>
/// The game's key for taking the magazine out does nothing on guns that are loaded round by round, so there it starts and
/// stops loading like the reload key.
/// </summary>
internal static class DetachKey
{
    private const float LateSeconds = 0.15f;

    private static readonly List<KeyCode[]> Keys = new();
    private static readonly List<KeyCode[]> ReloadKeys = new();

    private static bool _sending;
    private static bool _held;
    private static float _until;

    /// <summary>Letting go of Alt+R can count as pressing R, which would undo what the key just did.</summary>
    public static bool Swallows(ECommand command) => _held && !_sending && command == ECommand.ReloadWeapon;

    /// <summary>The key was used. Until it is let go the reload key does not count, if the two share a key.</summary>
    public static void Used()
    {
        GameKeys.Read(EGameKey.ReloadWeapon, KeyCode.R, ReloadKeys);
        GameKeys.Read(EGameKey.UnloadMagazine, KeyCode.R, Keys);
        _held = ReloadKeys.Any(reload => reload.Any(key => Input.GetKey(key) || Input.GetKeyUp(key)))
            && ReloadKeys.Any(reload => Keys.Any(detach => reload.All(key => Array.IndexOf(detach, key) >= 0)));
        _until = 0f;
    }

    public static void Tick()
    {
        if (!_held)
        {
            return;
        }

        if (GameKeys.Held(ReloadKeys))
        {
            _until = 0f;
        }
        else if (_until == 0f)
        {
            _until = Time.time + LateSeconds;
        }
        else if (Time.time > _until)
        {
            _held = false;
        }
    }

    /// <summary>Starts loading in the same way as the reload key. Returns true if the game must not see the command.</summary>
    public static bool Start(FirearmHandsInputTranslator translator)
    {
        var controller = translator._player?.HandsController?.TryCast<Player.FirearmController>();
        if (controller == null || !Loads(controller) || controller.CurrentOperation?.TryCast<Player.FirearmController.Idling>() == null)
        {
            return false;
        }

        _sending = true;
        try
        {
            translator.TranslateCommand(ECommand.ReloadWeapon); // other mods see it too
        }
        finally
        {
            _sending = false;
        }

        Used();
        return true;
    }

    /// <summary>Tubes, cylinders and double-barrels. A single barrel is not loaded by this mod.</summary>
    private static bool Loads(Player.FirearmController controller)
    {
        var weapon = controller.Item;
        return Plugin.ManualLoading.Value && ShotgunCheck.IsShotgun(controller) && weapon.ReloadMode switch
        {
            Weapon.EReloadMode.InternalMagazine => weapon.GetCurrentMagazine() != null,
            Weapon.EReloadMode.OnlyBarrel => weapon.Chambers.Length > 1,
            _ => false,
        };
    }
}
