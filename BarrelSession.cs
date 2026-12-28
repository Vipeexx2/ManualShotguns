using AnimationEventSystem;
using EFT.InventoryLogic;
using UnityEngine;
using Chamber = EFT.Player.FirearmController.ChamberForReloading;
using LoadOp = EFT.Player.FirearmController.ReloadMultiBarrelOperation;
#if SPT5
using ChamberList = Il2CppSystem.Collections.Generic.List<EFT.Player.FirearmController.ChamberForReloading>;
#else
using ChamberList = System.Collections.Generic.List<EFT.Player.FirearmController.ChamberForReloading>;
#endif

namespace ManualShotgun;

/// <summary>
/// Double-barrels. The game picks the shells for all empty barrels up front and plays RELOAD START (opens) ->
/// RELOAD THROW (only with spent shells) -> RELOAD IN (once, for one barrel or both) -> RELOAD END (closes).
/// We play RELOAD IN once per barrel and in between go back to the end of RELOAD START, where the gun is open and the
/// hand is empty. The hand still is at the barrels there, so it waits at the start of the next RELOAD IN instead, down
/// at the rig. Closing early gives back the shells that were not loaded.
/// </summary>
internal sealed class BarrelSession : LoadSession
{
    private enum Phase { Opening, Ready, Loading, Closing }

    // RELOAD START and RELOAD THROW go on by themselves at 0.9, or at 0.8 if there are spent shells to throw out.
    private const float OpenHoldTime = 0.84f;
    private const float ThrowHoldTime = 0.86f;

    // The barrels are open from 0.47 on.
    private const float OpenReturnTime = 0.7f;

    // The shell is in at about half of the animation. At 0.9 the game starts to close the gun.
    private const float LoadedTime = 0.78f;
    private const float ReturnBlendSeconds = 0.25f;

    // Smooth: RELOAD IN begins with the hand resting at the rig, which is also where RELOAD START and THROW end. So let
    // those play out and stop right there. The shell is pushed home before going back.
    private const float RestTime = 0.045f;
    private const float SmoothLoadedTime = 0.86f;
    private const float LastRestTime = 0.95f;

    private static readonly int OpenState = Animator.StringToHash("Hands.RELOAD START");
    private static readonly int ThrowState = Animator.StringToHash("Hands.RELOAD THROW");

    private readonly LoadOp _op;
    private readonly ChamberList? _chambers;
    private Phase _phase = Phase.Opening;
    private int _requested;
    private int _inserted;
    private bool _close;
    private bool _shownTooEarly;
    private readonly bool _smooth = Plugin.SmoothBarrels.Value;
    private int _aimedAt = -1;
    private float _openLength;
    private float _loopLength;

    public BarrelSession(LoadOp op) : base(op)
    {
        _op = op;
        Freeze.SlowSeconds = _smooth ? 0.1f : 0f;
        _chambers = (op._reloadMultiBarrelResult.ChambersForReloading as Il2CppObjectBase)
            ?.TryCast<ChamberList>();
        if (!Plugin.FirstShellClick.Value && Count == op.Weapon.Chambers.Length)
        {
            _requested = 1;
        }
    }

    public bool HasWork => Count > 0;

    protected override bool GameIgnoresAim => true;

    /// <summary>The game ends the reload at the end of RELOAD END, which must not happen before we close the gun.</summary>
    public bool MayFinish => _phase == Phase.Closing;

    private int Count => _chambers?.Count ?? 0;

    public override bool Stopping => _close;

    protected override bool ReadyForClick => _phase != Phase.Loading && _requested <= _inserted;

    public override void RequestShell(bool held = false)
    {
        if (!_close && _requested < Count && !(held && _requested > _inserted))
        {
            _requested++;
        }
    }

    public override void CancelNext()
    {
        if (_phase == Phase.Ready)
        {
            _requested = _inserted;
        }
    }

    public override void RequestStop(bool letGo = false)
    {
        if (!_close)
        {
            if (letGo)
            {
                CancelNext();
            }

            _close = true;
            GiveBackFrom(Math.Min(_requested, _inserted + 1));
        }
    }

    /// <summary>The hand comes up with a shell. The game would show the shells for all barrels.</summary>
    public void ShowShell()
    {
        if (_phase == Phase.Loading && _inserted < Count)
        {
            var chamber = _chambers![_inserted];
            _op.Firearms.SetRoundIntoWeapon(chamber.InsertResult.ResultItem.Cast<Ammo>(), chamber.ChamberIndex);
        }
        else if (_phase == Phase.Ready)
        {
            _shownTooEarly = true; // a very long frame went past the point where the hand waits
        }
    }

    protected override void Tick()
    {
        if (Controller.InventoryOpened)
        {
            RequestStop();
        }

        var (state, time, blending) = Playing();
        if (state == EndState && !blending)
        {
            _phase = Phase.Closing;
        }

        NoteLengths(state);
        switch (_phase)
        {
            case Phase.Opening when _smooth:
                OpenSmoothly(state, time, blending);
                break;
            case Phase.Opening:
                var open = state == LoopState
                    || (!blending && state == ThrowState && time >= ThrowHoldTime)
                    || (!blending && state == OpenState && time >= OpenHoldTime && _op.Weapon.ShellsInWeaponCount == 0);
                if (open)
                {
                    _phase = Phase.Ready;
                    Ready(state, time, blending);
                }

                break;
            case Phase.Ready:
                Ready(state, time, blending);
                break;
            case Phase.Loading:
                Load(state, time, blending);
                break;
            default:
                Freeze.Release();
                break;
        }
    }

    private void NoteLengths(int state)
    {
        if (state == OpenState)
        {
            _openLength = Length;
        }
        else if (state == LoopState)
        {
            _loopLength = Length;
        }
    }

    /// <summary>
    /// The time in RELOAD START that looks like the end of RELOAD IN: gun open and at rest, hand just off the barrels.
    /// It differs between the long and the sawed-off MP-43. The MP-43-1C has a very short RELOAD START.
    /// </summary>
    private float ReturnTime
    {
        get
        {
            var ratio = _smooth && _openLength > 0f ? _loopLength / _openLength : 0f;
            return ratio is > 1f and < 1.4f ? 0.8f : ratio is >= 1.4f and < 2f ? 0.76f : OpenReturnTime;
        }
    }

    /// <summary>Lets the game go on into RELOAD IN by itself, only for the right barrel.</summary>
    private void OpenSmoothly(int state, float time, bool blending)
    {
        var atRig = state == LoopState;
        var nearlyOpen = !blending && ((state == ThrowState && time >= ThrowHoldTime)
            || (state == OpenState && time >= OpenHoldTime && _op.Weapon.ShellsInWeaponCount == 0));
        if (atRig || nearlyOpen)
        {
            AimAtBarrel();
        }

        if (atRig)
        {
            _phase = Phase.Ready;
            Ready(state, time, blending);
        }
    }

    /// <summary>The gun is open and the hand is empty, or on its way back from the last shell.</summary>
    private void Ready(int state, float time, bool blending)
    {
        var atRig = state == LoopState;
        if (atRig && _smooth)
        {
            AimAtBarrel(); // the game can get here by itself, still set to the last barrel
        }

        var restTime = _smooth ? RestTime : blending ? HoldTimeInTransition : HoldTime;
        if (blending && state == OpenState && !(_smooth && _close))
        {
            if (_smooth && _inserted >= Count)
            {
                Freeze.HoldIn(Until(LastRestTime, time)); // all barrels are loaded, wait at the rig
            }
            else
            {
                Freeze.Release();
            }
        }
        else if (_requested > _inserted && _inserted < Count)
        {
            _phase = Phase.Loading;
            Freeze.Release();
            if (!atRig)
            {
                ReachForShell();
            }
            else if (_shownTooEarly)
            {
                ShowShell();
            }

            _shownTooEarly = false;
        }
        else if (atRig && !_close)
        {
            Freeze.HoldIn(Until(restTime, time));
        }
        else if (atRig && !_smooth && time < restTime)
        {
            Freeze.Release();
        }
        else if (_close)
        {
            _phase = Phase.Closing;
            Freeze.Release();
            if (atRig)
            {
                SkipEvents(LoopState, 0.9999f); // no shell was loaded, so no sound of one either
            }

            BlendTo(EndState);
        }
        else if (state == OpenState && _inserted < Count)
        {
            Freeze.Release();
            ReachForShell();
        }
        else
        {
            Freeze.Hold();
        }
    }

    /// <summary>Picks the animation for the barrel that is next.</summary>
    private void AimAtBarrel()
    {
        if (_aimedAt != _inserted && _inserted < Count)
        {
            _aimedAt = _inserted;
            Weapon.SetChamberIndexForLoadUnloadAmmo(_chambers![_inserted].ChamberIndex);
        }
    }

    private void ReachForShell()
    {
        AimAtBarrel();
        BlendTo(LoopState);
    }

    private void Load(int state, float time, bool blending)
    {
        Freeze.Release();
        if (state == EndState)
        {
            // A very long frame skipped the point below and the gun started to close.
            _inserted++;
            if (ClosesNow())
            {
                _phase = Phase.Closing;
                return;
            }

            _phase = Phase.Ready;
            SkipEvents(OpenState, ReturnTime);
            Weapon.Animator.Play(OpenState, FirearmsAnimator.HANDS_LAYER_INDEX, ReturnTime);
            return;
        }

        if (state != LoopState || blending || time < (_smooth ? SmoothLoadedTime : LoadedTime))
        {
            return;
        }

        _inserted++;
        if (ClosesNow())
        {
            _phase = Phase.Closing; // it goes on into RELOAD END by itself
            return;
        }

        var animator = PumpProfile.UnityAnimator(Controller);
        if (animator == null)
        {
            _phase = Phase.Closing;
            return;
        }

        // Not back into RELOAD IN itself: a jump makes the hand vanish, and blending an animation into itself makes
        // the game repeat its sounds without end.
        _phase = Phase.Ready;
        SkipEvents(OpenState, ReturnTime);
        var layer = FirearmsAnimator.HANDS_LAYER_INDEX;
        var length = Mathf.Max(animator.GetCurrentAnimatorStateInfo(layer).length, ReturnBlendSeconds);
        animator.CrossFade(OpenState, ReturnBlendSeconds / length, layer, ReturnTime);
    }

    private bool ClosesNow() => _inserted >= Count && (_close || Plugin.CloseWhenFull.Value);

    /// <summary>
    /// Entering an animation near its end, or leaving it early, makes the game fire all its other events as well, such
    /// as the sound of the barrels opening. This makes it think that the ones before the given time already happened.
    /// </summary>
    private void SkipEvents(int state, float before)
    {
        var behaviours = PumpProfile.UnityAnimator(Controller)?.GetBehaviours(state, FirearmsAnimator.HANDS_LAYER_INDEX);
        for (var i = 0; i < (behaviours?.Length ?? 0); i++)
        {
            var events = behaviours![i]?.TryCast<AnimationEventsStateBehaviour>()?.EventsContainer;
            if (events != null)
            {
                events._previousNormalizedTime = before;
            }
        }
    }

    /// <summary>
    /// The shells were moved into the barrels when the reload started. Undo that for the ones from this index on, last
    /// one first, the way the game does when a move fails. Spent shells stay thrown out.
    /// </summary>
    private void GiveBackFrom(int index)
    {
        var owner = _op.Player.InventoryController;
        for (var i = Count - 1; i >= index; i--)
        {
            var chamber = _chambers![i];
            var spent = chamber.OldAmmoResult;
            try
            {
#if SPT5
                chamber.OldAmmoResult = null;
                chamber.RollBack();
#else
                chamber.InsertResult.RollBack();
#endif
            }
            catch (Exception ex)
            {
                // No room for it any more, for example. Then it counts as loaded, like in the normal game.
#if SPT5
                chamber.OldAmmoResult = spent;
#endif
                Plugin.LogSource.LogWarning($"Could not give back a shell, it stays in the barrel: {ex}");
                break;
            }

            _chambers.RemoveAt(i);
#if SPT5
            chamber.RaiseEvents(owner, CommandStatus.Failed);
#else
            chamber.InsertResult.RaiseEvents(owner, CommandStatus.Failed);
#endif
            spent?.Cast<IOperationResult>().RaiseEvents(owner.Cast<IItemOwner>(), CommandStatus.Succeed);
        }

        if (Count == 0)
        {
            // Otherwise the game does this together with the shells.
            _op.Weapon.Parent.RaiseRemoveEvent(_op.Weapon, CommandStatus.Failed, owner.Cast<IItemOwner>());
        }

        Weapon.SetAmmoInChamber(_op.Weapon.ChamberAmmoCount);
    }
}
