using AnimationSystem;
using UnityEngine;
using Controller = EFT.Player.FirearmController;

namespace ManualShotgun;

/// <summary>
/// The round in the hand is a model on the weapon that the loading animation carries around. When loading stops
/// early the hand goes back to the weapon, but that model finds its own way and floats through the air. So it is
/// hidden from then until the weapon plays anything other than the end of the reload or idle.
/// </summary>
internal static class HandShell
{
    private const int GraceFrames = 3;

    private static readonly List<Renderer> Hidden = new();
    private static readonly HashSet<string> Logged = new();
    private static int _endState;

    private static Controller? _controller;
    private static IAnimator? _animator;
    private static int _idleState;
    private static int _frames;

    public static void Hide(Controller controller, int endState)
    {
        Show();
        try
        {
            var names = new List<string>();
            var checkedParts = new Dictionary<IntPtr, bool>();
            var root = controller._weaponPrefab.transform;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.forceRenderingOff && IsRound(renderer.transform, root, checkedParts))
                {
                    renderer.forceRenderingOff = true;
                    Hidden.Add(renderer);
                    names.Add(renderer.name);
                }
            }

            _controller = controller;
            _endState = endState;
            _animator = controller.FirearmsAnimator.Animator;
            _idleState = Animator.StringToHash(controller.FirearmsAnimator.FullIdleStateName);
            _frames = 0;
            if (Logged.Add(controller.Item.StringTemplateId))
            {
                Plugin.LogSource.LogInfo($"Loading stopped, hid the round in the hand: {string.Join(", ", names)}");
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning($"Could not hide the round in the hand: {ex}");
            Show();
        }
    }

    public static void Tick()
    {
        if (Hidden.Count == 0 || ++_frames <= GraceFrames)
        {
            return;
        }

        try
        {
            if (_controller != null && _animator != null)
            {
                var layer = FirearmsAnimator.HANDS_LAYER_INDEX;
                var animator = _animator;
                var state = (animator.IsInTransition(layer)
                    ? animator.GetNextAnimatorStateInfo(layer)
                    : animator.GetCurrentAnimatorStateInfo(layer)).fullPathHash;
                if (state == _endState || state == _idleState)
                {
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning($"Lost track of the weapon, showing its rounds again: {ex.Message}");
        }

        Show();
    }

    /// <summary>The models are reused by other weapons, so this must also happen when the weapon is gone.</summary>
    private static void Show()
    {
        foreach (var renderer in Hidden)
        {
            if (renderer != null)
            {
                renderer.forceRenderingOff = false;
            }
        }

        Hidden.Clear();
        _controller = null;
        _animator = null;
    }

    /// <summary>Whether this part of the weapon or one it hangs on is a round. Remembers the parts it has seen.</summary>
    private static bool IsRound(Transform? item, Transform root, Dictionary<IntPtr, bool> seen)
    {
        if (item == null || item.Pointer == root.Pointer)
        {
            return false;
        }

        if (!seen.TryGetValue(item.Pointer, out var round))
        {
            round = item.name.Contains("patron") || IsRound(item.parent, root, seen);
            seen[item.Pointer] = round;
        }

        return round;
    }
}
