using SonsSdk;
using SonsSdk.Attributes;

namespace Joyride;

public class JoyrideMod : SonsMod, ICustomSaveable<Data>
{
    public string Name => "Joyride";
    public bool IncludeInPlayerSave => false;
    public Data Save() => Garage.Save();
    public void Load(Data data) => Garage.Load(data);

    protected override void OnSdkInitialized()
    {
        SonsSaveTools.Register(this);
        Core.Boot();
    }

    // joyride_status: every vehicle that has been touched. joyride_goto <kind>: stand next to the nearest one of a kind
    // (excavator, trailer, oldboat, yacht). joyride_fuel: fill the nearest tank.
    [DebugCommand("joyride_status")] static void Status(string _) => Core.Log(Garage.Status());
    [DebugCommand("joyride_goto")] static void Goto(string kind) => Garage.DebugGoto(kind);
    [DebugCommand("joyride_fuel")] static void Fuel(string _) => Garage.DebugFuel();
}
