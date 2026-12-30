using EFT;
using EFT.InputSystem;

namespace ManualShotgun;

/// <summary>
/// ManualReloading has keys of its own for inserting and racking. It looks for this class by name and asks it first, so
/// the names and signatures here have to stay the same.
/// </summary>
public static class SharedKeys
{
    /// <summary>Puts in one more round. Returns false if no gun is being loaded by this mod.</summary>
    public static bool Insert()
    {
        if (LoadSession.Current is not { } session)
        {
            return false;
        }

        session.InsertShell();
        return true;
    }

    /// <summary>Ends loading, or works the pump after a shot. Returns false if there is nothing of that to do.</summary>
    public static bool Rack()
    {
        if (LoadSession.Current is { } session)
        {
            session.RequestStop();
            return true;
        }

        var controller = GamePlayerOwner.MyPlayer?.HandsController?.TryCast<Player.FirearmController>();
        if (controller == null || !ReloadLockPatch.NeedsPump(controller))
        {
            return false;
        }

        var shot = PumpShot.Current;
        if (shot == null)
        {
            return UnpumpedWeapons.Intercept(controller._player, ECommand.ChamberUnload);
        }

        if (!shot.Waiting || !shot.Fired)
        {
            return false;
        }

        shot.Pump();
        return true;
    }
}
