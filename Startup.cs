using System.Reflection;
using System.Runtime.CompilerServices;
using SPTushonka.Reflection.Patching;

namespace ManualShotgun;

/// <summary>
/// Newer SPT versions may change parts of the game this mod relies on. Then the mod must stay off as a whole: with
/// only some of its patches a weapon could get stuck.
/// </summary>
internal static class Startup
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static
        | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    /// <summary>Compiles all code of this mod now, which throws if the game no longer has something it uses.</summary>
    public static void CheckGame()
    {
        foreach (var type in typeof(Startup).Assembly.GetTypes())
        {
            if (type.ContainsGenericParameters)
            {
                continue;
            }

            foreach (var method in type.GetMethods(Declared).Cast<MethodBase>().Concat(type.GetConstructors(Declared)))
            {
                if (method.IsAbstract || method.ContainsGenericParameters || method.GetMethodBody() == null)
                {
                    continue;
                }

                try
                {
                    RuntimeHelpers.PrepareMethod(method.MethodHandle);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"{type.Name}.{method.Name} does not fit this game version: {ex.Message}", ex);
                }
            }
        }
    }

    /// <summary>Turns on every patch, or none.</summary>
    public static void EnableAll(params ModulePatch[] patches)
    {
        var enabled = new List<ModulePatch>();
        try
        {
            foreach (var patch in patches)
            {
                enabled.Add(patch);
                patch.Enable();
            }
        }
        catch
        {
            foreach (var patch in enabled)
            {
                try
                {
                    patch.Disable();
                }
                catch (Exception ex)
                {
                    Plugin.LogSource.LogWarning($"Could not turn off {patch.GetType().Name}: {ex.Message}");
                }
            }

            throw;
        }
    }
}
