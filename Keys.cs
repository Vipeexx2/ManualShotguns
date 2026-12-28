using Comfort.Common;
using EFT;
using EFT.InputSystem;
using EFT.InventoryLogic;
using EFT.Settings;
using UnityEngine;

namespace ManualShotgun;

/// <summary>An extra key of the player's choice that works the pump after a shot.</summary>
internal static class PumpKey
{
    /// <summary>Its own IsPressed() fails while any other key is held, such as the ones for walking.</summary>
    public static bool Held
    {
        get
        {
            var shortcut = Plugin.PumpKey.Value;
            if (shortcut.MainKey == KeyCode.None || !Input.GetKey(shortcut.MainKey))
            {
                return false;
            }

            foreach (var modifier in shortcut.Modifiers)
            {
                if (!Input.GetKey(modifier))
                {
                    return false;
                }
            }

            return true;
        }
    }

    public static void Tick()
    {
        var shot = PumpShot.Current;
        if (shot == null && !UnpumpedWeapons.Any)
        {
            return;
        }

        var main = Plugin.PumpKey.Value.MainKey;
        if (main == KeyCode.None || !Input.GetKeyDown(main) || Cursor.visible || !Held)
        {
            return;
        }

        if (shot == null)
        {
            UnpumpedWeapons.Intercept(GamePlayerOwner.MyPlayer, ECommand.ReloadWeapon);
        }
        else if (shot.Waiting && shot.Fired)
        {
            shot.Pump();
        }
    }
}

/// <summary>
/// Holding the reload key or the pump key loads shell after shell until it is let go. The game only reports the
/// reload key once it is released (its default), so this watches the key itself. A short press still
/// works as usual, also while loading.
/// </summary>
internal static class ReloadHold
{
    private const float HoldSeconds = 0.25f;
    private const float LateSeconds = 0.3f;

    private static readonly List<KeyCode[]> Keys = new();

    private static bool _keysRead;
    private static bool _firesOnRelease;
    private static bool _down;
    private static bool _busy;
    private static bool _wasActive;
    private static bool _loading;
    private static bool _swallow;
    private static float _since;
    private static float _releasedAt = float.MinValue;
    private static bool _closeLate;
    private static bool _closeOnRelease;

    public static bool Active => LoadSession.Current != null;
    private static bool Stopping => LoadSession.Current?.Stopping == true;

    /// <summary>The game reports the key being let go as a reload, which must not start another one.</summary>
    public static bool Swallows(ECommand command)
    {
        if (command != ECommand.ReloadWeapon)
        {
            return false;
        }

        // With the key set to react when pressed, wait for the release to know if it was a short press.
        if (!_firesOnRelease && Plugin.HoldToLoad.Value && _wasActive && Active && !Stopping && ReloadKeyHeld())
        {
            _closeOnRelease = true;
            return true;
        }

        if (!_swallow)
        {
            return false;
        }

        _swallow = false;
        return true;
    }

    public static void Tick()
    {
        Step();
        _wasActive = Active;
    }

    private static void Step()
    {
        if (!Plugin.HoldToLoad.Value)
        {
            if (_down)
            {
                Release();
                _swallow = _closeLate = false;
            }

            return;
        }

        // The binds can only be changed in a menu.
        if (Cursor.visible)
        {
            _keysRead = false;
            Release();
            return;
        }

        if (!_keysRead)
        {
            _keysRead = true;
            _firesOnRelease = GameKeys.Read(EGameKey.ReloadWeapon, KeyCode.R, Keys);
        }

        if (!Held())
        {
            Release();
            if (Time.time - _releasedAt > LateSeconds)
            {
                _swallow = _closeLate = false;
            }
            else if (_closeLate && Active)
            {
                _closeLate = false; // it only started after the key was let go
                Stop(letGo: true);
            }

            return;
        }

        if (!_down)
        {
            _down = true;
            _since = Time.time;
            _busy = false;
            _swallow = _closeLate = false;
        }

        if (_loading)
        {
            RequestNext();
        }
        else if (!_busy && Time.time - _since >= HoldSeconds && !(Active && Stopping)
            && !Settle.BlocksTrigger(GamePlayerOwner.MyPlayer))
        {
            _busy = true; // only once per press
            Start();
        }
    }

    /// <summary>Starts a reload, or goes on with the one a short press started.</summary>
    private static void Start()
    {
        // With these the reload key does something else.
        var reloadKey = ReloadKeyHeld();
        if (reloadKey && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)
            || Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)))
        {
            return;
        }

        if (!Active)
        {
            var controller = GamePlayerOwner.MyPlayer?.HandsController?.TryCast<Player.FirearmController>();
#if SPT5
            var hands = GamePlayerOwner.MyHandsInputTranslator;
#else
            var hands = GamePlayerOwner.MyPlayer?.GetComponent<GamePlayerOwner>()?.HandsInputTranslator;
#endif
            var translator = hands?.TryCast<FirearmHandsInputTranslator>();
            if (controller == null || translator == null || !LoadsByHand(controller) || ReloadLockPatch.NeedsPump(controller)
                || controller.CurrentOperation?.TryCast<Player.FirearmController.Idling>() == null)
            {
                return;
            }

            translator.TranslateCommand(ECommand.ReloadWeapon);
        }

        _swallow = reloadKey && _firesOnRelease;
        _loading = true;
    }

    private static bool LoadsByHand(Player.FirearmController controller)
    {
        return Plugin.ManualLoading.Value && controller.Item.ReloadMode != Weapon.EReloadMode.ExternalMagazine
            && ShotgunCheck.IsShotgun(controller);
    }

    private static void Release()
    {
        if (!_down)
        {
            return;
        }

        _down = false;
        _releasedAt = Time.time;
        if (_loading)
        {
            _loading = false;
            _closeLate = !Active;
            Stop(letGo: true);
        }
        else if (_closeOnRelease)
        {
            Stop(letGo: false);
        }

        _closeOnRelease = false;
    }

    public static void RequestNext()
    {
        LoadSession.Current?.RequestShell(held: true);
    }

    /// <summary>Takes back the next shell if the hand did not start on it yet.</summary>
    public static void CancelNext()
    {
        LoadSession.Current?.CancelNext();
    }

    public static void Stop(bool letGo)
    {
        LoadSession.Current?.RequestStop(letGo);
    }

    private static bool Held() => ReloadKeyHeld() || PumpKey.Held;

    private static bool ReloadKeyHeld() => GameKeys.Held(Keys);
}

/// <summary>
/// Holding the fire button during a reload loads shell after shell until it is let go. The gun then stays open, just like
/// after a single click.
/// </summary>
internal static class FireHold
{
    private const float HoldSeconds = 0.25f;

    private static readonly List<KeyCode[]> Keys = new();

    private static bool _keysRead;
    private static bool _down;
    private static bool _counts;
    private static bool _loading;
    private static bool _stopOnRelease;
    private static float _since;

    /// <summary>
    /// For Click Again To Stop: returns true if the click only stops the reload once it turns out to be a short one.
    /// </summary>
    public static bool DecidesLater()
    {
        _stopOnRelease = Plugin.HoldClick.Value;
        return _stopOnRelease;
    }

    public static void Tick()
    {
        // The binds can only be changed in a menu.
        if (!Plugin.HoldClick.Value || Cursor.visible || !ReloadHold.Active)
        {
            _keysRead &= !Cursor.visible;
            _down = _counts = _loading = _stopOnRelease = false;
            if (!ReloadHold.Active && Plugin.HoldClick.Value && !Cursor.visible && GamePlayerOwner.MyPlayer != null)
            {
                _down = Held(); // held since before the reload, so not meant for it
            }

            return;
        }

        if (!Held())
        {
            if (_loading)
            {
                ReloadHold.CancelNext();
            }
            else if (_stopOnRelease)
            {
                ReloadHold.Stop(letGo: false);
            }

            _down = _counts = _loading = _stopOnRelease = false;
            return;
        }

        if (!_down)
        {
            _down = _counts = true;
            _since = Time.time;
        }

        if (_counts && Time.time - _since >= HoldSeconds)
        {
            _loading = true;
            _stopOnRelease = false;
            ReloadHold.RequestNext();
        }
    }

    private static bool Held()
    {
        if (!_keysRead)
        {
            _keysRead = true;
            GameKeys.Read(EGameKey.Shoot, KeyCode.Mouse0, Keys);
        }

        return GameKeys.Held(Keys);
    }
}

/// <summary>What the player has set in the game's own control settings.</summary>
internal static class GameKeys
{
    public static bool Held(List<KeyCode[]> binds)
    {
        foreach (var keys in binds)
        {
            var held = true;
            foreach (var key in keys)
            {
                held &= Input.GetKey(key);
            }

            if (held)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Returns true if the game reacts when the key is let go.</summary>
    public static bool Read(EGameKey name, KeyCode fallback, List<KeyCode[]> binds)
    {
        binds.Clear();
        var firesOnRelease = true;
        try
        {
            var groups = Singleton<SettingsManager>.Instance?.Control?.Settings?.GetAllKeyBindings();
            for (var i = 0; i < (groups?.Length ?? 0); i++)
            {
                var group = groups![i];
                if (group == null || group.keyName != name)
                {
                    continue;
                }

                firesOnRelease = group.pressType == EPressType.Release;
                for (var v = 0; v < (group.variants?.Count ?? 0); v++)
                {
                    var source = group.variants![v];
                    var keys = new List<KeyCode>();
                    for (var k = 0; k < (source?.keyCode?.Count ?? 0); k++)
                    {
                        keys.Add(source!.keyCode![k]);
                    }

                    if (keys.Count > 0 && !source!.isAxis)
                    {
                        binds.Add(keys.ToArray());
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Could not read the key for {name}: {ex}");
        }

        if (binds.Count == 0)
        {
            Plugin.LogSource.LogWarning($"No key found for {name}, so holding it uses {fallback}.");
            binds.Add(new[] { fallback });
        }

        return firesOnRelease;
    }
}
