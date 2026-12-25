using SonsSdk;
using SonsSdk.Attributes;

namespace Joyride;

public class JoyrideMod : SonsMod, ICustomSaveable<Data>, IOnBeforeLoadSaveReceiver
{
    // Only on the official RedLoader (OfficialLoader.cs): on Modstoke the mod is not registered at all.
    protected override void OnPreSupportModule() => OfficialLoader.Check("Joyride");

    public string Name => "Joyride";
    public bool IncludeInPlayerSave => false;
    public Data Save() => Garage.Save();
    public void Load(Data data) => Garage.Load(data);

    // (Before the save is read: its data must find the mod registered.)
    public void OnBeforeLoadSave()
    {
        if (OfficialLoader.Missing) return;
        Setup();
    }

    bool _setup;

    protected override void OnSdkInitialized()
    {
        if (OfficialLoader.Missing) return;
        Setup();
    }

    // A dedicated server never calls OnSdkInitialized: it sets up here, and starts once the world has ground.
    protected override void OnGameStart()
    {
        if (OfficialLoader.Missing) return;
        Setup();
        Core.Started = true;
    }

    void Setup()
    {
        if (_setup) return;
        _setup = true;
        SonsSaveTools.Register(this);
        Core.Boot();
    }

    // joyride_status: every vehicle that has been touched. joyride_goto <kind>: stand next to the nearest one of a kind
    // (excavator, trailer, oldboat, yacht). joyride_fuel: fill the nearest tank.
    [DebugCommand("joyride_status")] static void Status(string _) => Core.Log(Garage.Status());
    [DebugCommand("joyride_goto")] static void Goto(string kind) => Garage.DebugGoto(kind);
    [DebugCommand("joyride_fuel")] static void Fuel(string _) => Garage.DebugFuel();
}
