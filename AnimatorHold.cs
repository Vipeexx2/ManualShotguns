using System.Reflection;
using AnimationSystem;
using HarmonyLib;
using UnityEngine;

namespace ManualShotgun;

/// <summary>
/// Freezes a weapon animator and puts its speed back afterwards. With <see cref="SlowSeconds"/> set it slows down into
/// the pause and speeds up out of it, and catches up the time that the speeding up cost.
/// </summary>
internal sealed class AnimatorHold
{
    private const float BrakeSeconds = 0.05f;
    private const float SlowestApproach = 0.2f;
    private const float SpeedUpSeconds = 0.1f;
    private const float CatchUpSeconds = 0.2f;

    // Those that changed the speed of their animator right now.
    private static readonly List<AnimatorHold> Active = new();

    private static bool _writing;
    private static bool _overrideNoted;
    private static bool _movementNoted;

    private readonly IAnimator _animator;
    private readonly IntPtr _pointer;
    private int _heldState;
    private float _heldTime;
    private bool _changed;
    private float _speed;
    private float _factor = 1f;

    private bool _resuming;
    private float _resumeTime;
    private float _resumeFrom;

    public AnimatorHold(IAnimator animator)
    {
        _animator = animator;
        _pointer = (animator as Il2CppObjectBase)?.Pointer ?? IntPtr.Zero;
    }

    /// <summary>
    /// The game or another mod sets the speed of an animator. During a pause that would let the reload creep on, so it
    /// only becomes the speed to go on with after the pause.
    /// </summary>
    public static float Filter(IntPtr animator, float speed)
    {
        if (_writing || Active.Count == 0 || speed <= 0f)
        {
            return speed;
        }

        foreach (var hold in Active)
        {
            if (hold._pointer == animator)
            {
                if (!_overrideNoted)
                {
                    _overrideNoted = true;
                    Plugin.LogSource.LogInfo($"Something else set the animation speed to {speed:F2} during a pause, it is used after the pause.");
                }

                hold._speed = speed;
                return speed * hold._factor;
            }
        }

        return speed;
    }

    private void Write(float speed)
    {
        _writing = true;
        try
        {
            _animator.speed = speed;
        }
        finally
        {
            _writing = false;
        }
    }

    /// <summary>For finding out what goes wrong if a paused animation moves anyway.</summary>
    private void CheckHeld(bool alreadyHeld)
    {
        if (_movementNoted)
        {
            return;
        }

        var state = _animator.GetCurrentAnimatorStateInfo(FirearmsAnimator.HANDS_LAYER_INDEX);
        if (alreadyHeld && state.fullPathHash == _heldState && state.normalizedTime > _heldTime + 0.0005f)
        {
            _movementNoted = true;
            Plugin.LogSource.LogWarning($"The animation moved during a pause, by {state.normalizedTime - _heldTime:F4} in one frame. Its speed was {_animator.speed:F2}.");
        }

        _heldState = state.fullPathHash;
        _heldTime = state.normalizedTime;
    }

    /// <summary>Slowing down starts this long before the pause. 0 stops and goes on at once.</summary>
    public float SlowSeconds { get; set; }

    /// <summary>Stop at once.</summary>
    public void Hold() => Apply(0f);

    /// <summary>Freeze once this many seconds are down to zero, run until then. Call every frame.</summary>
    public void HoldIn(float seconds)
    {
        if (seconds <= 0f)
        {
            Apply(SlowSeconds > 0f ? Mathf.Max(0f, Mathf.Min(_factor, 1f) - Time.deltaTime / BrakeSeconds) : 0f);
        }
        else if (seconds < SlowSeconds)
        {
            Apply(Mathf.Min(_factor, Mathf.Max(SlowestApproach, Mathf.Sqrt(seconds / SlowSeconds))));
        }
        else
        {
            Release();
        }
    }

    /// <summary>Go on. Call every frame until the animation is over.</summary>
    public void Release()
    {
        if (!_changed)
        {
            return;
        }

        if (SlowSeconds <= 0f && !_resuming)
        {
            ReleaseNow();
            return;
        }

        if (!_resuming)
        {
            _resuming = true;
            _resumeTime = 0f;
            _resumeFrom = Mathf.Min(_factor, 1f);
        }

        _resumeTime += Time.deltaTime;
        if (_resumeTime < SpeedUpSeconds)
        {
            _factor = Mathf.Lerp(_resumeFrom, 1f, _resumeTime / SpeedUpSeconds);
        }
        else if (_resumeTime < SpeedUpSeconds + CatchUpSeconds)
        {
            // Half a sine wave with the same area as the time lost above.
            var peak = (1f - _resumeFrom) * SpeedUpSeconds / 2f * Mathf.PI / (2f * CatchUpSeconds);
            _factor = 1f + peak * Mathf.Sin(Mathf.PI * (_resumeTime - SpeedUpSeconds) / CatchUpSeconds);
        }
        else
        {
            ReleaseNow();
            return;
        }

        Write(_speed * _factor);
    }

    /// <summary>Back to normal speed at once, for when nobody will call <see cref="Release"/> any more.</summary>
    public void ReleaseNow()
    {
        if (_changed)
        {
            _changed = _resuming = false;
            _factor = 1f;
            Active.Remove(this);
            Write(_speed);
        }
    }

    /// <summary>The same for a weapon that is gone from the hands. The game may use its model again.</summary>
    public void ReleaseGone()
    {
        try
        {
            ReleaseNow();
        }
        catch
        {
            // the model is gone as well
        }
    }

    private void Apply(float factor)
    {
        if (!_changed)
        {
            _speed = _animator.speed;
            _changed = true;
            Active.Add(this);
        }

        if (factor <= 0f)
        {
            CheckHeld(!_resuming && _factor <= 0f);
        }

        _resuming = false;
        _factor = factor;
        Write(_speed * factor);
    }

    /// <summary>Seconds until the given point of an animation.</summary>
    public static float Until(float point, float time, float length) => (point - time) * Mathf.Clamp(length, 0.2f, 10f);
}

/// <summary>Keeps the game and other mods from ending a pause, see <see cref="AnimatorHold.Filter"/>.</summary>
public sealed class AnimationSpeedPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.PropertySetter(typeof(UnityAnimatorWrapper), nameof(UnityAnimatorWrapper.speed));

    [PatchPrefix]
    private static void Prefix(UnityAnimatorWrapper __instance, ref float value) =>
        value = AnimatorHold.Filter(__instance.Pointer, value);
}
