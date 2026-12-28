using UnityEngine;
using Controller = EFT.Player.FirearmController;

namespace ManualShotgun;

/// <summary>
/// With an empty chamber the game first plays a separate animation that puts one shell straight into it. These are the
/// points in it where the action is open and the hand is on its way to the rig.
/// </summary>
internal sealed class FirstShell
{
    private const string M870 = "5a7828548dc32e5a9c28b516";
    private const string M590 = "5e870397991fd70db46995c8";
    private const float LateHold = 0.33f;

    /// <summary>In pump mode the hand of the M3 is down at the rig here. At the usual point it only just left the pump.</summary>
    public const float M3HoldPoint = 0.265f;

    /// <summary>
    /// The pump of the KS-23M is just back here and the right hand still on the grip. The animation runs on underneath
    /// while the gun closes after a stop, so any later and the hand leaves for the rig and comes back.
    /// </summary>
    public const float Ks23HoldPoint = 0.185f;

    private static readonly Dictionary<int, float> HoldTimes = new()
    {
        [Animator.StringToHash("Hands.RELOAD FIRST")] = 0.22f,
        [Animator.StringToHash("Hands.RELOAD FIRST 2")] = 0.20f,
        [Animator.StringToHash("Hands.RELOAD FIRST CATCH 2")] = 0.12f,
        [Animator.StringToHash("Hands.RELOAD FIRST CATCH ON")] = 0.14f,
        [Animator.StringToHash("Hands.PA RELOAD FIRST")] = 0.17f,
        [Animator.StringToHash("Hands.SA AMMO IN FIRST CATCH")] = 0.20f,
        [Animator.StringToHash("Hands.SA AMMO IN FIRST NO CATCH")] = 0.25f,
        [Animator.StringToHash("Hands.LOAD ONE")] = 0.30f,
        [Animator.StringToHash("Hands.LOAD ONE CATCH ON")] = 0.11f,
    };

    private readonly Animator? _animator;
    private readonly bool _late;
    private readonly Dictionary<int, float> _unknown = new();

    /// <summary>What was read from the animations, by weapon template id. Reading them takes a moment.</summary>
    private static readonly Dictionary<string, (bool Late, bool CountsEarly)> Read = new();

    /// <summary>The M590A1 can count a shell at 0.11 of the loop, before the blend into it is over.</summary>
    public bool CountsEarly { get; }

    public FirstShell(Controller controller, int loopState)
    {
        var id = controller.Item.StringTemplateId;
        _animator = PumpProfile.UnityAnimator(controller);
        _late = id is M870 or M590;
        CountsEarly = id == M590;
        if (_late || _animator == null)
        {
            return;
        }

        if (Read.TryGetValue(id, out var known))
        {
            (_late, CountsEarly) = known;
            return;
        }

        // Guns from mods built on those two. Only they feed the chamber at the shot and eject later.
        var fire = GunEvents.Read(_animator, PumpProfile.FireState);
        _late = fire.FirstSound("PumpBack") != null && fire.First("AddAmmoInChamber") < fire.First("ShellEject");
        var loop = GunEvents.Read(_animator, loopState);
        CountsEarly = loop.First("AddAmmoInMag") < 0.15f;
        if (loop.Count > 0)
        {
            Read[id] = (_late, CountsEarly);
        }
    }

    /// <summary>Where to pause in this animation. More than 1 if nowhere.</summary>
    public float HoldPoint(int state)
    {
        if (HoldTimes.TryGetValue(state, out var hold))
        {
            return _late ? LateHold : hold;
        }

        if (!_unknown.TryGetValue(state, out hold))
        {
            // An animation only a mod has: pause just before the shell comes out, if it loads one at all.
            var events = _animator == null ? new() : GunEvents.Read(_animator, state);
            var shown = events.FirstSound("ShellOutRig") ?? events.First("MagShow");
            hold = events.First("AddAmmoInChamber") == null || shown == null ? 100f : Mathf.Max(shown.Value - 0.03f, 0.05f);
            _unknown[state] = hold;
        }

        return hold;
    }
}
