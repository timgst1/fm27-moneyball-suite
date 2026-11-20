using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;

namespace MoneyballSuite;

[BepInPlugin(Guid, Name, Version)]
public class Plugin : BasePlugin
{
    public const string Guid = "moneyball.suite";
    public const string Name = "Moneyball Suite";
    public const string Version = "0.1.0";

    internal static ManualLogSource Logger;

    public override void Load()
    {
        Logger = Log;
        Logger.LogInfo($"{Name} {Version} lädt …");

        new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);

        ClassInjector.RegisterTypeInIl2Cpp<CommandRunner>();
        AddComponent<CommandRunner>();

        Logger.LogInfo($"Befehlsdatei: {CommandRunner.CommandFile}");
    }
}
