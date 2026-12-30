using EFT;
using UnityEngine;

namespace ManualShotgun;

/// <summary>One reload by the local player, driven by hand. The animation is frozen between shells.</summary>
internal abstract class LoadSession
{
    protected const float BlendSeconds = 0.15f;

    // Hands are down at the rig here on every shotgun. While blending in, wait a little longer.
    protected const float HoldTime = 0.06f;
    protected const float HoldTimeInTransition = 0.1f;

    protected static readonly int LoopState = Animator.StringToHash("Hands.RELOAD IN");
    protected static readonly int EndState = Animator.StringToHash("Hands.RELOAD END");

    public static LoadSession? Current { get; private set; }

    private readonly Player.FirearmController.BaseReloadOperation _reload;
    private readonly IntPtr _operation;
    protected readonly Player.FirearmController Controller;
    protected readonly FirearmsAnimator Weapon;
    protected readonly AnimatorHold Freeze;
    private float _length = 1f;

    protected LoadSession(Player.FirearmController.BaseReloadOperation operation)
    {
        _reload = operation;
        _operation = operation.Pointer;
        Controller = operation.Controller;
        var animator = operation.FirearmsAnimator;
        Weapon = animator;
        Freeze = new AnimatorHold(animator.Animator);
    }

    public static void Begin(LoadSession session)
    {
        Current?.Freeze.ReleaseNow();
        Current = session;
    }

    public static bool Owns(IntPtr operation) => Current != null && Current._operation == operation;

    public static void TickCurrent()
    {
        var session = Current;
        if (session == null)
        {
            return;
        }

        try
        {
            var alive = session.Controller != null;
            var current = alive ? session.Controller!.CurrentOperation : null;
            if (current == null || current.Pointer != session._operation)
            {
                Current = null;
                if (alive)
                {
                    session.End();
                }
                else
                {
                    session.Freeze.ReleaseGone();
                }

                return;
            }

            session.Tick();
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Manual loading stopped, the game finishes it normally: {ex}");
            Current = null;
            try { session.Freeze.ReleaseNow(); session.Abandon(); } catch { /* the weapon is already gone */ }
        }
    }

    /// <summary>Fire button. A click while the previous shell still goes in is not meant for the next one.</summary>
    public void Click()
    {
        if (!ReadyForClick && Plugin.ClickToStop.Value)
        {
            if (!FireHold.DecidesLater())
            {
                RequestStop();
            }
        }
        else if (!Plugin.IgnoreExtraClicks.Value || ReadyForClick)
        {
            RequestShell();
        }
    }

    /// <summary>The key that only inserts. A press while the previous shell still goes in never ends the reload.</summary>
    public void InsertShell()
    {
        if (!Plugin.IgnoreExtraClicks.Value || ReadyForClick)
        {
            RequestShell();
        }
    }

    /// <summary>It is about to end.</summary>
    public abstract bool Stopping { get; }

    /// <summary>Every shell asked for so far is in.</summary>
    protected abstract bool ReadyForClick { get; }

    /// <summary>One more shell. While a key is held this is called every frame.</summary>
    public abstract void RequestShell(bool held = false);

    /// <summary>Takes back the next shell if the hand did not start on it yet.</summary>
    public abstract void CancelNext();

    /// <summary>
    /// Finish, after the shell currently being pushed in. If a held key was let go, not with one the hand did not start on.
    /// </summary>
    public abstract void RequestStop(bool letGo = false);

    /// <summary>
    /// The game ignores the aim key while a double-barrel is reloaded, which here can take as long as the player likes.
    /// It handles the key itself during all other reloads.
    /// </summary>
    protected virtual bool GameIgnoresAim => false;

    /// <summary>Aim key set to click. Returns true if the game must not handle it as well.</summary>
    public bool ClickAim()
    {
        if (!GameIgnoresAim)
        {
            return false;
        }

        Aim(!Controller.IsAiming);
#if SPT5
        Controller._isClickedAim = Controller.IsAiming;
#endif
        return true;
    }

    /// <summary>Aim key set to hold, pressed or released.</summary>
    public void HoldAim(bool held)
    {
        if (GameIgnoresAim)
        {
            Aim(held);
        }
    }

    private void Aim(bool aim)
    {
        if (!aim)
        {
            Controller.IsAiming = false;
        }
        else if (!Controller.IsAiming)
        {
            _reload.TacticalReload(true); // does nothing without enough mastery, like a magazine reload
        }
    }

    protected abstract void Tick();

    /// <summary>Something went wrong. Leave the reload in a state that the game can finish.</summary>
    protected virtual void Abandon() { }

    /// <summary>The reload is over, but its last animation is not.</summary>
    protected void End()
    {
        Current = null;
        Freeze.ReleaseNow();
        Settle.Begin(Controller);
    }

    /// <summary>The state being played, or the one being blended into, with its time within the current loop.</summary>
    protected (int State, float Time, bool Blending) Playing()
    {
        var layer = FirearmsAnimator.HANDS_LAYER_INDEX;
        var animator = Weapon.Animator;
        var blending = animator.IsInTransition(layer);
        var state = blending ? animator.GetNextAnimatorStateInfo(layer) : animator.GetCurrentAnimatorStateInfo(layer);
        _length = state.length;
        return (state.fullPathHash, state.normalizedTime - Mathf.Floor(state.normalizedTime), blending);
    }

    /// <summary>Seconds until this point of the animation last returned by <see cref="Playing"/>.</summary>
    protected float Until(float point, float time) => AnimatorHold.Until(point, time, _length);

    protected float Length => _length;

    protected void BlendTo(int state, float seconds = BlendSeconds) =>
        PumpProfile.UnityAnimator(Controller)
            ?.CrossFadeInFixedTime(state, seconds, FirearmsAnimator.HANDS_LAYER_INDEX, 0f);
}
