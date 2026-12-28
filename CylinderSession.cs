using UnityEngine;
using LoadOp = EFT.Player.FirearmController.ReloadCylinderMagOperation;

namespace ManualShotgun;

/// <summary>
/// The MTs-255. Normally it loops RELOAD IN like a tube. An empty one in practised hands instead gets all five shells
/// in one animation, RELOAD INSERT ALL, which is frozen before each shell.
/// </summary>
internal sealed class CylinderSession : LoadSession
{
    private static readonly int AllState = Animator.StringToHash("Hands.RELOAD INSERT ALL");
    private static readonly int AllInterruptState = Animator.StringToHash("Hands.INSERT ALL INTERRUPT");

    // Shells go in at 0.15, 0.32, 0.51, 0.71 and 0.88.
    private static readonly float[] AllHoldTimes = { 0.09f, 0.23f, 0.41f, 0.60f, 0.79f };

    // The shell counts at 0.23 of the loop.
    private const float LatestHoldTime = 0.18f;

    // With all shells in one animation, a click counts this long before the next one goes in.
    private const float EarlySeconds = 0.25f;

    private readonly LoadOp _op;
    private int _requested;
    private int _seenLoaded;
    private bool _stop;
    private bool _finishingLoop;
    private bool _ready = true;
    private float _lastTime;

    public CylinderSession(LoadOp op) : base(op)
    {
        _op = op;
        if (!Plugin.FirstShellClick.Value && op._magazine.Count == 0)
        {
            _requested = 1;
        }
    }

    public override bool Stopping => _stop;

    protected override bool ReadyForClick => _ready && _requested <= _op.AmmoToLoadIntoMag;

    public override void RequestShell(bool held = false)
    {
        var capacity = Math.Min(_op._ammoPack.AmmoCount, _op._freeCamorasIndexes.Count);
        if (!_stop && _requested < capacity && _requested - _op.AmmoToLoadIntoMag <= (held ? 0 : 1))
        {
            _requested++;
        }
    }

    public override void CancelNext()
    {
        if (!_ready)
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

    /// <summary>The game ends the reload by itself after this shell if it is marked as aborted.</summary>
    public void BeforeShellFinished()
    {
        if (_stop)
        {
            _op.ReloadAborted = true;
        }
    }

    protected override void Tick()
    {
        if (_op._reloadEnded)
        {
            Freeze.Release();
            return;
        }

        if (_op.ReloadAborted || _op._onHideAction != null)
        {
            _stop = true;
        }

        var (state, time, blending) = Playing();
        var all = state == AllState;
        if (!all && state != LoopState)
        {
            Freeze.Release();
            return;
        }

        var loaded = _op.AmmoToLoadIntoMag;
        _requested = Math.Max(_requested, loaded);

        var wait = 0f;
        if (all)
        {
            wait = Until(AllHoldTimes[Math.Min(loaded, AllHoldTimes.Length - 1)], time);
            _ready = wait <= EarlySeconds;
        }
        else
        {
            // The shell counts early in the loop, the hand needs the rest of it to push it in.
            if (loaded != _seenLoaded)
            {
                _finishingLoop = true;
            }
            else if (time < _lastTime)
            {
                _finishingLoop = false;
            }

            wait = _finishingLoop ? float.MaxValue : Until(blending ? LatestHoldTime : HoldTime, time);
            _ready = !_finishingLoop;
        }

        _seenLoaded = loaded;
        _lastTime = time;

        if (loaded < _requested || (_stop && wait > 0f))
        {
            Freeze.Release();
        }
        else if (_stop) // and at a point where it can stop
        {
            Freeze.Release();
            _op.ReloadAborted = true;
            _op.FirearmsAnimator.SetMasteringReloadAborted(all);
            _op.EndReload();

            // Closing the cylinder ends the operation.
            BlendTo(all ? AllInterruptState : EndState);
        }
        else
        {
            Freeze.HoldIn(wait);
        }
    }
}
