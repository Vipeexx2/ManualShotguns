using AnimationEventSystem;
using EFT;
using UnityEngine;

namespace ManualShotgun;

/// <summary>
/// Reads the events the game attached to a weapon animation, such as the sound of the action opening. They say what
/// kind of gun it is and when things happen, so guns added by mods work without knowing their ids.
/// </summary>
internal static class GunEvents
{
    /// <summary>Empty if the animation doesn't exist or the animator is not ready yet.</summary>
    public static List<(string Name, string Sound, float Time)> Read(Animator animator, int state)
    {
        var result = new List<(string Name, string Sound, float Time)>();
        var behaviours = animator.GetBehaviours(state, FirearmsAnimator.HANDS_LAYER_INDEX);
        if (behaviours == null)
        {
            return result;
        }

        foreach (var behaviour in behaviours)
        {
            var events = behaviour?.TryCast<AnimationEventsStateBehaviour>()?.AnimationEvents;
            for (var i = 0; i < (events?.Count ?? 0); i++)
            {
                var item = events![i];
                result.Add((item.FunctionName ?? "", item.Parameter?.StringParam ?? "", item.Time));
            }
        }

        result.Sort((a, b) => a.Time.CompareTo(b.Time));
        return result;
    }

    /// <summary>
    /// Leaving an animation early makes the game fire all its remaining events at once. This makes it think that the
    /// ones before the given time already happened.
    /// </summary>
    public static void Skip(Animator? animator, int state, float before = 0.9999f)
    {
        var behaviours = animator?.GetBehaviours(state, FirearmsAnimator.HANDS_LAYER_INDEX);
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
    /// Leaves the animation for the first round before that round is loaded. Of the rest only the sound of the action
    /// closing is kept, unless the action stays open or the pump did not go back yet.
    /// </summary>
    public static void SkipFirstRound(Animator? animator, int state, float time, bool alwaysCloses = false)
    {
        if (animator == null)
        {
            return;
        }

        var events = Read(animator, state);
        var moved = !(events.FirstSound("PumpBack") > time);
        var closes = moved && (alwaysCloses || events.First("OffBoltCatch") == null) ? events.FirstSound("PumpForward", "BoltIn") : null;
        Skip(animator, state, closes - 0.001f ?? 0.9999f);
    }

    public static float? First(this List<(string Name, string Sound, float Time)> events, string name, float after = 0f)
    {
        foreach (var item in events)
        {
            if (item.Name == name && item.Time > after)
            {
                return item.Time;
            }
        }

        return null;
    }

    public static float? FirstSound(this List<(string Name, string Sound, float Time)> events, params string[] prefixes)
    {
        foreach (var item in events)
        {
            if (item.Name == "Sound" && prefixes.Any(item.Sound.StartsWith))
            {
                return item.Time;
            }
        }

        return null;
    }
}
