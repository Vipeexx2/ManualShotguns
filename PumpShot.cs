using EFT;
using EFT.InventoryLogic;
using FireOp = EFT.Player.FirearmController.FireOperation;

namespace ManualShotgun;

/// <summary>One shot of the local player's pump-action, frozen before the pump until the player works it.</summary>
internal sealed class PumpShot
{
    public static PumpShot? Current { get; private set; }

    private readonly FireOp _op;
    private readonly Player.FirearmController _controller;
    private readonly PumpProfile _profile;
    private readonly AnimatorHold _hold;
    private readonly string _key;
    private Ammo? _spent;

    public bool Waiting { get; private set; } = true;

    /// <summary>The player is putting the weapon away.</summary>
    public bool Hiding { get; set; }

    public bool Fired => _op._isShotFired;

    private PumpShot(FireOp op, PumpProfile profile)
    {
        _op = op;
        _controller = op.Controller;
        _profile = profile;
        _hold = new AnimatorHold(op.FirearmsAnimator.Animator);
        _key = UnpumpedWeapons.KeyOf(_controller);
    }

    public static void Begin(FireOp op, PumpProfile profile)
    {
        Current?._hold.Release();
        Current = new PumpShot(op, profile);
        UnpumpedWeapons.Remove(Current._key);
    }

    public static bool Owns(IntPtr operation) => Current != null && Current._op.Pointer == operation;

    public static bool Uses(Player.FirearmController controller) =>
        Current != null && Current._controller.Pointer == controller.Pointer;

    public static void TickCurrent()
    {
        var shot = Current;
        if (shot == null)
        {
            return;
        }

        try
        {
            shot.Tick();
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Manual pump stopped, the game pumps normally: {ex}");
            Current = null;
            try { shot._hold.Release(); } catch { /* the weapon is already gone */ }
        }
    }

    /// <summary>Let the animation run on into the pump.</summary>
    public void Pump()
    {
        Waiting = false;
        _hold.Release();
    }

    private void Tick()
    {
        if (_controller == null)
        {
            // Gone from the hands without being put away, for example when the hideout closes for a raid.
            Current = null;
            _hold.ReleaseGone();
            if (Waiting && _spent != null)
            {
                UnpumpedWeapons.Add(_key, _spent);
            }

            return;
        }

        var current = _controller.CurrentOperation;
        if (current == null || current.Pointer != _op.Pointer)
        {
            Current = null;
            _hold.Release();

            // Jams go to their own operation and are left to the game.
            if (Waiting && current?.TryCast<Player.FirearmController.Idling>() != null)
            {
                Plugin.LogSource.LogInfo("The shot ended before the pump.");
                UnpumpedWeapons.Add(_key, _spent);
            }

            return;
        }

        if (!Waiting)
        {
            _hold.Release();
            return;
        }

        if (!_op._isShotFired)
        {
            return;
        }

        _spent ??= _op._singleShotData.AmmoToFire;

        // Both wait for the shot to finish, so finish it without the pump.
        if ((Hiding && _op._plannedAction != null) || _op._openInventory)
        {
            UnpumpedWeapons.Add(_key, _spent);
            Current = null;
            Waiting = false;
            _hold.Release();
            _op.FastForward();
            return;
        }

        if (_op._plannedAction != null)
        {
            Pump();
            return;
        }

        var layer = FirearmsAnimator.HANDS_LAYER_INDEX;
        var animator = _op.FirearmsAnimator.Animator;
        if (_profile.AtOnce)
        {
            if (animator.GetCurrentAnimatorStateInfo(layer).fullPathHash == PumpProfile.FireState
                || (animator.IsInTransition(layer) && animator.GetNextAnimatorStateInfo(layer).fullPathHash == PumpProfile.FireState))
            {
                _hold.Hold();
            }

            return;
        }

        var state = animator.GetCurrentAnimatorStateInfo(layer);
        if (state.fullPathHash == PumpProfile.FireState)
        {
            _hold.HoldIn(AnimatorHold.Until(_profile.Hold, state.normalizedTime, state.length));
        }
    }
}
