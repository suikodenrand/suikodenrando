namespace StarsOfDestiny.Liberation;

public static class LiberationItems
{
    public static string Purpose(string key) => key switch
    {
        "key.earring" => "Pass Kwaba with Odessa's orders and present the earring in Seika.",
        "key.blueprints" => "Kage at the Sarady inn can send these to Mose.",
        "key.cane" => "Prove the theft to the dwarf chief with the vault record.",
        "key.engine" => "Gen can fit this to your boat at the Rikon docks.",
        "key.letter" => "Give the prison introduction to Kimberly and Tesla in Antei.",
        "key.orders" => "Show the papers and the forgers' seal at Soniere Prison.",
        "key.spear" => "Bring the sample to Mose at the Secret Factory to equip the army.",
        "key.sword" => "Awaken the dormant sword in Qlon before fighting Neclord.",
        "key.herb" => "After defeating Crystal Core, bring the herb to the Dragon Knights.",
        "key.kirinji" => "Return the sword to Lepant for Krin's rope crossing at Moravia.",
        "key.astral" => "Ask Leknaat to read them on Magician's Island for extra guidance.",
        _ => ""
    };
}
