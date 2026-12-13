using System.Linq;

namespace StarsOfDestiny.Liberation;

// Each conversation is entered by a specific local talk/inspect event. The
// session remains the authority for prerequisites and single-use rewards.
public static class LiberationConversations
{
    public static string Interact(Session story, string id) => Resolve(story, id, false, false);

    // Called only when the native interpreter has reached the accepted end
    // of a scene. A repeated callback must not advance a different objective.
    public static string FinishScene(Session story, string id, bool surrenderShown) =>
        story.IsAvailable(id) ? Resolve(story, id, true, surrenderShown) : string.Empty;

    private static string Resolve(Session story, string id, bool played, bool surrenderShown)
    {
        if (id == "astral" && story.Has("astral")) return Hint(story);
        if (id == "warren" && story.Has("warren") && story.IsAvailable("kasim"))
            return Surrender(story);
        if (story.Has(id)) return Afterward(story, id);
        if (!story.IsAvailable(id)) return Waiting(story, id);
        if (!story.Complete(id, Outcome.Success).Changed) return "Nothing happens.";
        string line = played && id != "astral" ? string.Empty : id switch
        {
            "rockland" => "The ropes fall away. Varkas grins. “You ever need a hand, just ask. Odessa left word behind the clock at the Lenankamp inn.”",
            "earring" => "A folded note in Odessa’s hand. “Show my earring to Mathiu at the school in Seika. If you find the plans, take them to Kage in Sarady.”",
            "seika" => "“I know that earring. My sister chose well. Tell Tai Ho I sent you. His ferry leaves from Kaku.”",
            "plans" when story.Data.RulesVersion == LiberationGenerator.LegacyVersion =>
                "“Mose will get the plans. Fit an Engine at Rikon to reach Kirov.”",
            "plans" => "“I’ll take these to Mose. Once Toran is yours, my freight boat will take you from Kaku to Kirov. Ask at the town end of the pier.”",
            "trail" => "Two cuts in the bark, just as the scout said. Follow the marked trees through the forest.",
            "cane" => "The vault ledger bears the Imperial seal. The chief will want to see this and the Flowing Water Cane.",
            "cannon" => "“Our own designs, turned against the elves! We’ll train the Firewind Cannon on that mirror. Make for Pannu Yakuta.”",
            "engine" => "“That should hold. Listen to her run! She’ll take you up the Dunan Rapids now. The landing is just east of here.”",
            "abduction" => "A guard dropped a warrant for Liukan’s arrest. The seal is from Soniere. The forgers in Antei might recognize it.",
            "orders" => "“Mathiu still owes us for the last one. There, an exact copy of the seal. Put it on the Fake Orders and walk right in.”",
            "liukan" => "“Fresh air at last! Take this remedy for the pollen at Scarleticia. I hear there’s trouble at the Dragons’ Den as well.”",
            "milich" => "The Black Rune shatters. “What have I done? Let me send word to Kasim. Perhaps I can still spare some lives.”",
            "spears" => "“Just the sample we needed. Tell Kun To in Kirov to have his boats ready.”",
            "fleet" => "“Ten boats, as promised. Teo’s column is on the move. Sail from Kaku pier before they reach the lake.”",
            "village" => "“Neclord has taken Tengaar! Only the sword of Qlon can break his spell. His gallery holds a secret, too.”",
            "sword" => "“About time you woke me up! Get me to that vampire’s organ and I’ll do the rest.”",
            "vincent" => "“Observe the rock by the eastern trail. A hidden passage! I knew it was there, of course.”",
            "diagnosis" => "“Poison. Thrash can carry you to Seek Valley. Clear out the Crystal Core and bring the Moonlight Herb to Joshua.”",
            "alliance" => "“The dragons are awake! The Knights will fly with you. We can carry you across the gap at Moravia.”"
                + (story.Data.Flight == "earned" ? " Your airship waits east of the fortress." : ""),
            "checkpoint" => "“Kwanda’s line has fallen? Then I won’t waste another soldier here. The way to Moravia is yours.”",
            "warren" => "“You got me out! Now if only someone could talk some sense into Kasim. He might listen to Milich.”",
            "floodgate" => "The wheel turns. The water falls silent. Footsteps echo down the return passage.",
            "astral" => Hint(story),
            "kirinji" => "“Kirinji! You have my thanks. Krin will rig a rope across the prison tower gap at Moravia.”",
            _ => "The way is clear."
        };
        // Whoever is freed second receives the message. No extra trip to Moravia.
        if (id is not ("milich" or "warren") || !story.IsAvailable("kasim")) return line;
        string message = Surrender(story);
        if (surrenderShown) return line;
        return line.Length == 0 ? message : line + " " + message;
    }

    private static string Surrender(Session story) => story.Complete("kasim", Outcome.Success).Changed
        ? "A messenger arrives. Kasim has surrendered and the northern army is standing down." : "";

    private static string Hint(Session story)
    {
        var next = story.Available().FirstOrDefault(x => x.Kind == "Chest" && story.Data.Placements.ContainsKey(x.Id));
        return next == null ? "“I see no unclaimed keys within your reach just now.”"
            : "“The stars show me a key in " + next.Where + ". " + next.Title + ".”";
    }

    private static string Afterward(Session story, string id) => id switch
    {
        "rockland" => "“Odessa's down in the hideout. Try the clock at the Lenankamp inn.”",
        "earring" => "“Find Mathiu in Seika. He'll understand.”",
        "abduction" => "“The soldiers took him to Soniere.”",
        "seika" => "“The ferry to Toran leaves from Kaku.”",
        "plans" when story.Data.RulesVersion != LiberationGenerator.LegacyVersion => "“My freight boat sails from Kaku once Toran is secure.”",
        "engine" => "“She’s ready for the rapids. Board east of here.”",
        "vincent" => "“The eastern passage is open.”",
        "diagnosis" => story.Has("alliance") ? "“They’re flying again!”" : "“Milia will take you to Seek Valley from the fortress courtyard.”",
        "alliance" => "“The Dragon Knights stand with you.”",
        "fleet" => "“The fleet is waiting at Kaku.”",
        "village" => "“The tree before the woman, the girl before the king. That’s how the old rhyme goes.”",
        "warren" when !story.Has("kasim") => "“Milich could persuade Kasim to surrender.”",
        "trail" => "Follow the marked trees east.",
        "cannon" => "“The mirror is in pieces. Pannu Yakuta lies ahead.”",
        "orders" => "“The seal belongs on the Fake Orders. Show them at Soniere.”",
        "spears" => "“Kun To lives by the Kirov docks.”",
        _ => "“Safe travels, my friend.”"
    };

    private static string Waiting(Session story, string id) => id switch
    {
        "earring" => "Grady still holds two men in Rockland. The clock is silent.",
        "seika" => "“My sister left word at Lenankamp. Have you found her earring?”",
        "plans" => story.Has("earring") ? "“I’m waiting for Odessa’s Blueprints.”" : "“Try the clock at the Lenankamp inn.”",
        "trail" or "vincent" or "engine" when !story.Has("toran") => "“The lake is too dangerous while that dragon holds Toran.”",
        "cane" => "The guardian still watches over the record.",
        "cannon" => story.Has("cane") ? "“Where is the Flowing Water Cane?”" : "“Bring me the record from the vault beyond Gigantes.”",
        "engine" => "“Bring me an Engine and this boat will take you through the rapids.”",
        "orders" => story.Has("abduction") ? "“I’ll need a letter from Mathiu.”" : "“Has anyone checked on Liukan at his hermitage?”",
        "liukan" => "The guards want sealed orders.",
        "milich" => "The pollen is too thick. Only Liukan knows the remedy.",
        "spears" => !story.Has("plans") ? "“Did the plans reach Kage at the Sarady inn?”" : "“I need a Fire Spear to work from.”",
        "fleet" => "“I can’t ship an empty crate. Talk to Mose at the factory.”",
        "sword" => "The stone is cold. A sword-shaped hollow runs along its face.",
        "diagnosis" => "The dragons barely stir. The doctor is still a prisoner at Soniere.",
        "alliance" => !story.Has("diagnosis") ? "“Liukan must examine our dragons.”" :
            !story.Has("herb") ? "“The Crystal Core still holds Seek Valley.”" : "“We’re missing the Moonlight Herb.”",
        "checkpoint" => "“Kwanda still holds the forest. You won’t pass here.”",
        "floodgate" => "The guardian blocks the wheel.",
        "astral" => "“Bring me the Astral Predications, and I can read the stars for you.”",
        "kirinji" => "“Lepant’s sword, Kirinji, is still missing.”",
        _ => "The way is shut."
    };
}

public sealed class LiberationGallery
{
    private readonly int[] _order = new int[4];
    private int _count;
    public void Reset() => _count = 0;

    public string Touch(Session story, int number, string name, bool nativeClick = false)
    {
        if (!story.IsAvailable("paintings") || number is < 1 or > 4) return "The frame is still.";
        _order[_count++] = number;
        if (nativeClick && _count < 4) return _count == 1 ? "From tree to afternoon, from peasant to king." : "";
        if (_count < 4) return name + ". A catch clicks. The inscription reads, “From tree to afternoon, from peasant to king.”";
        Reset();
        return story.Complete("paintings", Outcome.Success, _order).Changed
            ? "Stone grinds against stone. A passage opens beneath the paintings."
            : "The catches spring back. The passage remains shut.";
    }
}
