using UnityEngine;
using LoadOp = EFT.Player.FirearmController.ReloadInternalMagOperation;

namespace ManualShotgun;

/// <summary>
/// Tube-fed shotguns. The game plays RELOAD START -> RELOAD IN (loops, one shell each) -> RELOAD END.
/// With an empty chamber it plays an animation for the first shell instead of RELOAD START, see <see cref="FirstShell"/>.
/// </summary>
internal sealed class TubeSession : LoadSession
{
    private readonly LoadOp _op;
    private readonly FirstShell _first;
    private int _requested;
    private bool _stop;
    private bool _finishingLoop;
    private float _lastTime;
    private int _idleFrames;

    private static readonly int FirstState = Animator.StringToHash("Hands.RELOAD FIRST");
    private static readonly int ReloadTrigger = Animator.StringToHash("Reload");

    // The shell for the chamber is only taken from the rig once it is asked for, so stopping before that loads nothing.
    private readonly bool _fromEmpty;
    private bool _awaitingFirst;
    private bool _firstWanted;
    private bool _insertingFirst;

    private const float SoftStopSeconds = 0.32f;
    private const float CloseSeconds = 0.3f;
    private const float Ks23CloseSeconds = 0.12f; // as fast as its own animation closes the pump
    private const float M3BlendSeconds = 0.2f;

    // Only these guns have these animations, which also covers guns that mods built on them.
    private static readonly int Ks23State = Animator.StringToHash("Hands.RELOAD FIRST TO RELOAD IN");
    private static readonly int M870State = Animator.StringToHash("Hands.RELOAD FIRST HELPER");
    private static readonly int M3State = Animator.StringToHash("Hands.PA RELOAD FIRST");
    private static readonly int M3EndState = Animator.StringToHash("Hands.PA RELOAD FIRST TO IDLE");

    private readonly bool _ks23;
    private readonly bool _m870;
    private readonly bool _m3;
    private bool _firstDeferred;

    public TubeSession(LoadOp op) : base(op)
    {
        _op = op;
        _first = new FirstShell(op.Controller, LoopState);
        _fromEmpty = _awaitingFirst = FirstShellTakenPatch.IsPutOff(op);

        var animator = PumpProfile.UnityAnimator(op.Controller);
        bool Has(int state) => animator != null && animator.HasState(FirearmsAnimator.HANDS_LAYER_INDEX, state);
        _ks23 = Plugin.SmoothKs23.Value && Has(Ks23State);
        _m870 = Plugin.M870Stop.Value && Has(M870State);
        _m3 = Plugin.M3FirstShell.Value && Has(M3State) && Has(M3EndState);
        Freeze.SlowSeconds = _ks23 ? 0.08f : 0f;
    }

    public override bool Stopping => _stop;

    protected override bool ReadyForClick => _awaitingFirst
        || (!_finishingLoop && !_insertingFirst && _requested <= _op.AmmoToLoadIntoMag);

    /// <summary>At most one shell is queued behind the one being inserted.</summary>
    public override void RequestShell(bool held = false)
    {
        if (_awaitingFirst)
        {
            _firstWanted = true;
            return;
        }

        var pending = _requested - _op.AmmoToLoadIntoMag;
        if (_stop || pending > (held ? 0 : 1))
        {
            return;
        }

        var loaded = _op.AmmoToLoadIntoMag + pending;
        if (loaded < _op._ammoPack.AmmoCount && _op._magazine.Count + loaded < _op._magazine.MaxCount)
        {
            _requested++;
        }
    }

    public override void CancelNext()
    {
        if (_finishingLoop || _insertingFirst)
        {
            _requested = _op.AmmoToLoadIntoMag;
        }
    }

    public override void RequestStop(bool letGo = false)
    {
        if (letGo)
        {
            CancelNext();
        }

        _stop = true;
    }

    /// <summary>Returns true if the shell must not go into the chamber yet, because nobody asked for it.</summary>
    public bool DeferFirstShell()
    {
        if (_awaitingFirst)
        {
            _firstDeferred = true;
        }

        return _awaitingFirst;
    }

    /// <summary>The game ends the reload by itself after this shell if it is marked as aborted.</summary>
    public void BeforeShellInserted()
    {
        if (_stop)
        {
            _op.ReloadAborted = true;
        }
    }

    public void OnShellInserted()
    {
        _finishingLoop = true;
        _requested = Math.Max(_requested, _op.AmmoToLoadIntoMag);
    }

    protected override void Abandon()
    {
        if (_awaitingFirst)
        {
            _awaitingFirst = false;
            FirstShellTakenPatch.Take(_op);
        }
    }

    protected override void Tick()
    {
        // Set by opening the inventory or switching weapons, both of which wait for the reload to end.
        if (_op.ReloadAborted || _op._onHideAction != null)
        {
            _stop = true;
        }

        var (state, time, blending) = Playing();
        if (_fromEmpty && !blending && _idleFrames < 3)
        {
            SkipIdleWait(state);
        }

        if (_awaitingFirst)
        {
            if (_stop)
            {
                Stop(state, time);
                return;
            }

            if (!blending && !_firstWanted)
            {
                var m3 = _m3 && state == M3State;
                Freeze.SlowSeconds = m3 ? 0.12f : _ks23 ? 0.08f : 0f;
                var wait = Until(m3 ? FirstShell.M3HoldPoint : _ks23 ? FirstShell.Ks23HoldPoint : _first.HoldPoint(state), time);
                if (!Plugin.FirstShellClick.Value)
                {
                    _firstWanted = wait <= 0f;
                }
                else if (wait <= 0f || wait < Freeze.SlowSeconds)
                {
                    Freeze.HoldIn(wait);
                    return;
                }
            }

            if (state == LoopState && !_firstWanted)
            {
                // An animation we don't know went by without a pause. Don't lose the shell.
                _firstWanted = true;
                Plugin.LogSource.LogWarning($"{_op.Weapon.StringTemplateId} has an unknown first shell animation, it did not wait for a click.");
            }

            if (_firstWanted)
            {
                _awaitingFirst = false;
                _insertingFirst = true;
                Freeze.SlowSeconds = _m3 && state == M3State ? 0.12f : _ks23 ? 0.08f : 0f;
                FirstShellTakenPatch.Take(_op);
                if (_op._ammoToChamber == null)
                {
                    Plugin.LogSource.LogWarning("The first shell could not be taken from the rig.");
                    Stop(state, time);
                    return;
                }
            }
        }

        if (!_awaitingFirst && _firstDeferred)
        {
            _firstDeferred = false;
            Freeze.Release();
            if (_stop)
            {
                _op.ReloadAborted = true;
            }

            _op.OnAddAmmoInChamber(); // may end the reload
            return;
        }

        if (state != LoopState)
        {
            Freeze.Release();
            return;
        }

        _insertingFirst = false;
        Freeze.SlowSeconds = _ks23 ? 0.08f : 0f;
        if (time < _lastTime)
        {
            _finishingLoop = false;
        }

        _lastTime = time;

        if (!_finishingLoop && _op.AmmoToLoadIntoMag < _requested)
        {
            Freeze.Release();
        }
        else if (_stop)
        {
            Stop(state, time);
        }
        else if (_finishingLoop)
        {
            Freeze.Release();
        }
        else if (_first.CountsEarly && time >= (blending ? HoldTimeInTransition : HoldTime))
        {
            Freeze.Hold();
        }
        else if (!blending)
        {
            Freeze.HoldIn(Until(HoldTime, time));
        }
    }

    /// <summary>
    /// Completely empty, the M870 and M590A1 only start once their idle animation is nearly over. All others start at
    /// once, so if the weapon is still idle after a few frames, start it here.
    /// </summary>
    private void SkipIdleWait(int state)
    {
        if (state != Animator.StringToHash(Weapon.FullIdleStateName) || ++_idleFrames < 3)
        {
            return;
        }

        var animator = PumpProfile.UnityAnimator(Controller);
        if (animator != null && animator.HasState(FirearmsAnimator.HANDS_LAYER_INDEX, FirstState))
        {
            animator.ResetTrigger(ReloadTrigger); // or it would start again after the reload
            BlendTo(FirstState);
        }
    }

    /// <summary>
    /// How to end the reload from here. RELOAD END starts with the gun turned over and the hand at the loading port.
    /// That fits the loading loop, but not the animation for the first shell, where the gun is upright with an open action.
    /// </summary>
    private (int State, float Seconds) Ending(int state, int idle)
    {
        if (state == LoopState)
        {
            return (EndState, _ks23 ? SoftStopSeconds : BlendSeconds);
        }

        if (_m3 && state == M3State)
        {
            return (M3EndState, M3BlendSeconds);
        }

        return _ks23 ? (idle, Ks23CloseSeconds) : _m870 ? (idle, CloseSeconds) : (EndState, BlendSeconds);
    }

    /// <summary>End now. Left alone, the loop would push in a shell nobody asked for.</summary>
    private void Stop(int state, float time)
    {
        End();
        _op.ReloadAborted = true;
        var idle = Animator.StringToHash(Weapon.FullIdleStateName);
        var (end, seconds) = Ending(state, idle);
        HandShell.Hide(Controller, end);
        var animator = PumpProfile.UnityAnimator(Controller);
        animator?.ResetTrigger(ReloadTrigger); // still set if the reload animation did not begin yet
        if (state == LoopState)
        {
            GunEvents.Skip(animator, state);
        }
        else
        {
            GunEvents.SkipFirstRound(animator, state, time, _m3 && state == M3State);
        }

        if (state != idle)
        {
            BlendTo(end, seconds);
        }

        _op.SwitchToIdle(); // moves the inserted shells into the tube
    }
}
