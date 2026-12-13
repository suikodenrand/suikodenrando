using System;

namespace BepInEx
{
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class BepInPlugin : Attribute
    {
        public BepInPlugin(string id, string name, string version) { }
    }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    internal sealed class BepInDependency : Attribute
    {
        public BepInDependency(string id) { }
    }
}

namespace SetupFixture
{
#if DUPLICATE
    [BepInEx.BepInPlugin("agilen.starsofdestiny", "Combined host", "1.0")]
#else
    [BepInEx.BepInPlugin("example.inventory", "Inventory helper", "1.0")]
    [BepInEx.BepInDependency("d3xMachina.suikoden_fix")]
    [BepInEx.BepInDependency("agilen.starsofdestiny")]
#endif
    internal sealed class Plugin { }
}
