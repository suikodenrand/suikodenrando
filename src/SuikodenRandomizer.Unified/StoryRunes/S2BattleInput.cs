extern alias GSD2;

namespace SuikodenRandomizer.Unified;

internal static class S2BattleInput
{
    // Both remapped keyboard and controller input arrive here.
    internal static (uint Pressed, uint Repeated) Read()
    {
        var pad = GSD2.OldSrcBase.sys_work;
        return pad == null ? default : (pad.pad_trg, pad.pad_trg3);
    }
}
