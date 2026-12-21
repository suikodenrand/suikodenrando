using SuikodenRandomizer.Core.Discovery;

namespace SuikodenRandomizer.AvatarPlugin
{
    internal sealed partial class AvatarRuntime
    {
        partial void ReadHeroRules(ref StoryRandomizerRules rules) => rules = _storyRules;
    }
}

namespace SuikodenRandomizer.Suikoden2Plugin
{
    internal sealed partial class Gsd2Runtime
    {
        partial void ReadHeroRules(ref StoryRandomizerRules rules) => rules = _storyRules;
    }
}
