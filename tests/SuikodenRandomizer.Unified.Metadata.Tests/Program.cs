using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;

if (args.Length is < 2 or > 5)
    throw new ArgumentException("Usage: metadata-check <unified.dll> <report.json> [<gsd1.en.json> <gsd2.en.json>] [<public-arrow-media-directory>]");
using var stream = File.OpenRead(args[0]);
using var pe = new PEReader(stream);
var md = pe.GetMetadataReader();
var checks = new Dictionary<string, bool>();
void Require(string name, bool passed)
{ checks.Add(name, passed); if (!passed) throw new InvalidDataException("FAILED: " + name); }
string TypeName(EntityHandle handle)
{
    if (handle.IsNil) return "";
    if (handle.Kind == HandleKind.TypeDefinition)
    {
        var type = md.GetTypeDefinition((TypeDefinitionHandle)handle);
        string name = md.GetString(type.Name), ns = md.GetString(type.Namespace);
        return !type.GetDeclaringType().IsNil ? TypeName(type.GetDeclaringType()) + "+" + name : ns.Length == 0 ? name : ns + "." + name;
    }
    if (handle.Kind == HandleKind.TypeReference)
    {
        var type = md.GetTypeReference((TypeReferenceHandle)handle);
        string name = md.GetString(type.Name), ns = md.GetString(type.Namespace);
        return type.ResolutionScope.Kind == HandleKind.TypeReference ? TypeName(type.ResolutionScope) + "+" + name : ns.Length == 0 ? name : ns + "." + name;
    }
    return "";
}
string AttributeType(CustomAttributeHandle handle)
{
    var ctor = md.GetCustomAttribute(handle).Constructor;
    return TypeName(ctor.Kind == HandleKind.MemberReference ? md.GetMemberReference((MemberReferenceHandle)ctor).Parent
        : md.GetMethodDefinition((MethodDefinitionHandle)ctor).GetDeclaringType());
}
var types = md.TypeDefinitions.ToDictionary(h => TypeName(h), h => md.GetTypeDefinition(h));
string[] Attributed(string name) => types.Where(p => p.Value.GetCustomAttributes().Any(h => AttributeType(h) == name)).Select(p => p.Key).ToArray();
const string unifiedNamespace = "SuikodenRandomizer.Unified";
const string s1Namespace = "SuikodenRandomizer.AvatarPlugin";
const string s2Namespace = "SuikodenRandomizer.Suikoden2Plugin";
const string bootstrap = unifiedNamespace + ".UnifiedPlugin";
Version assemblyVersion = md.GetAssemblyDefinition().Version;
Require("combined assembly version 1.1.0", assemblyVersion == new Version(1, 1, 0, 0));
var plugins = Attributed("BepInEx.BepInPlugin");
Require("exactly one BepInEx bootstrap", plugins.SequenceEqual(new[] { bootstrap }));
var pluginAttribute = types[bootstrap].GetCustomAttributes().Single(h => AttributeType(h) == "BepInEx.BepInPlugin");
var pluginArguments = md.GetBlobReader(md.GetCustomAttribute(pluginAttribute).Value);
Require("BepInEx bootstrap retains GUID and version 1.1.0", pluginArguments.ReadUInt16() == 1
    && pluginArguments.ReadSerializedString() == "agilen.starsofdestiny"
    && !string.IsNullOrEmpty(pluginArguments.ReadSerializedString())
    && pluginArguments.ReadSerializedString() == "1.1.0");
Require("exactly one BasePlugin subclass", types.Count(p => TypeName(p.Value.BaseType) == "BepInEx.Unity.IL2CPP.BasePlugin") == 1);
Require("exactly one Unity frame/UI component", types.Where(p => TypeName(p.Value.BaseType) == "UnityEngine.MonoBehaviour").Select(p => p.Key).SequenceEqual(new[] { "SuikodenRandomizer.Unified.UnifiedOverlay" }));
Require("standalone UI drivers excluded", !types.ContainsKey("SuikodenRandomizer.AvatarPlugin.AvatarOverlay") && !types.ContainsKey("SuikodenRandomizer.Suikoden2Plugin.Gsd2Driver"));
Require("both engine runtimes included", types.ContainsKey("SuikodenRandomizer.AvatarPlugin.AvatarRuntime") && types.ContainsKey("SuikodenRandomizer.Suikoden2Plugin.Gsd2Runtime"));
var refs = md.AssemblyReferences.Select(h => md.GetString(md.GetAssemblyReference(h).Name)).ToArray();
Require("separate core identities and shared router library", new[] { "SuikodenRandomizer.Core", "SuikodenRandomizer.Suikoden2.Core", "SuikodenRandomizer.Shared" }.All(refs.Contains));
Require("both native games use distinct interop references", refs.Contains("GSD1") && refs.Contains("GSD2"));
Require("no standalone S2 plugin dependency", !refs.Contains("SuikodenRandomizer.Suikoden2"));
Require("dialogue gate compiled into the unified assembly", types.ContainsKey("SuikodenRandomizer.Dialogue.DialogueRewriteGate"));
Require("no separate dialogue DLL dependency", !refs.Contains("SuikodenRandomizer.Dialogue", StringComparer.OrdinalIgnoreCase));
var joiningEquipmentTypes = new[] {
    s1Namespace + ".JoiningEquipmentPolicy", s1Namespace + ".JoiningEquipmentInventory",
    s1Namespace + ".JoiningEquipmentCatalogEntry", s1Namespace + ".JoiningEquipmentPlan",
    s1Namespace + ".JoiningEquipmentNative", s1Namespace + ".JoiningEquipmentBinding",
    s1Namespace + ".JoiningEquipmentBindingStore", s2Namespace + ".Gsd2EquipmentBalance",
    s2Namespace + ".Gsd2EquipmentSnapshot", s2Namespace + ".Gsd2PendingEquipment"
};
Require("both joining-inventory planners and saved-history helpers compiled into the host", joiningEquipmentTypes.All(types.ContainsKey));
bool StaticStringProperty(string owner, string name)
{
    if (!types.TryGetValue(owner, out var type)) return false;
    var matches = type.GetProperties().Select(md.GetPropertyDefinition).Where(p => md.GetString(p.Name) == name).ToArray();
    if (matches.Length != 1) return false;
    var property = matches[0];
    var signature = md.GetBlobReader(property.Signature);
    var header = signature.ReadSignatureHeader();
    var getterHandle = property.GetAccessors().Getter;
    return header.Kind == SignatureKind.Property && !header.IsInstance && signature.ReadCompressedInteger() == 0
        && signature.ReadSignatureTypeCode() == SignatureTypeCode.String && signature.RemainingBytes == 0
        && !getterHandle.IsNil && md.GetMethodDefinition(getterHandle).Attributes.HasFlag(MethodAttributes.Static)
        && md.GetString(md.GetMethodDefinition(getterHandle).Name) == "get_" + name;
}
Require("S1 facade exposes static string ConfiguredJoiningEquipment", StaticStringProperty(s1Namespace + ".AvatarPlugin", "ConfiguredJoiningEquipment"));
Require("S2 facade exposes static string JoiningEquipment", StaticStringProperty(s2Namespace + ".Gsd2Plugin", "JoiningEquipment"));

string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
var resourceSources = new List<(string Name, string? Path, string PinnedHash)>
{
    (Name: "StarsOfDestiny.Dialogue.GSD1.en.json", Path: args.Length >= 4 ? args[2] : null,
        PinnedHash: "f09ecb0938e3ba3bc579f7bef5716caad2f7a8a3b9630af5a2f779002baa5980"),
    (Name: "StarsOfDestiny.Dialogue.GSD2.en.json", Path: args.Length >= 4 ? args[3] : null,
        PinnedHash: "21b5248a3d59ba0e21601bdd8773038dfc435572fbc451cb89a93e42d4d9a7df"),
    (Name: "StarsOfDestiny.ToranFlightRelief", Path: (string?)null,
        PinnedHash: "3e18010163d4519152f789cc8715954abfe7b473a2d8809127c1a66d379be515")
};
if (args.Length is 3 or 5)
{
    string? mediaDirectory = args[^1] == "--public-media" ? null : args[^1];
    resourceSources.Add(("StarsOfDestiny.ToranArrows.png", mediaDirectory is null ? null : Path.Combine(mediaDirectory, "10arrows.png"), "aecc1dc232bcf5e8814e58a862436cff0bbb533d5f1e750058e0a0134283959c"));
    resourceSources.Add(("StarsOfDestiny.ToranArrows.wav", mediaDirectory is null ? null : Path.Combine(mediaDirectory, "item_fanfare.wav"), "def64b05c21cff6d78ab0c19bcc76f983ad312b1214a0d9af390c4c7d54bfc9d"));
}
var embedded = md.ManifestResources.Select(md.GetManifestResource)
    .ToDictionary(resource => md.GetString(resource.Name), StringComparer.Ordinal);
Require("exact embedded resource inventory for the requested build", embedded.Count == resourceSources.Count
    && resourceSources.All(source => embedded.TryGetValue(source.Name, out var resource) && resource.Implementation.IsNil));
var resourceDirectory = pe.PEHeaders.CorHeader!.ResourcesDirectory;
var resourceSection = pe.GetSectionData(resourceDirectory.RelativeVirtualAddress);
var resourceReport = new List<object>();
foreach (var source in resourceSources)
{
    // The CLR stores the resource's byte count at its offset in the managed
    // resources directory, followed by the exact embedded file bytes.
    int offset = checked((int)embedded[source.Name].Offset);
    if (resourceDirectory.Size < sizeof(int) || offset > resourceDirectory.Size - sizeof(int))
        throw new InvalidDataException("Invalid embedded resource offset for " + source.Name);
    var reader = resourceSection.GetReader(offset, resourceDirectory.Size - offset);
    int byteCount = reader.ReadInt32();
    if (byteCount < 0 || byteCount > reader.RemainingBytes)
        throw new InvalidDataException("Invalid embedded resource length for " + source.Name);
    string hash = Sha256(reader.ReadBytes(byteCount));
    string expected = source.Path is null ? source.PinnedHash : Sha256(File.ReadAllBytes(source.Path));
    if (source.PinnedHash.Length > 0 && source.Path is not null)
        Require("source resource matches pinned hash for " + source.Name, expected == source.PinnedHash);
    Require("embedded resource matches verified source bytes for " + source.Name, hash == expected);
    resourceReport.Add(new
    {
        name = source.Name,
        bytes = byteCount,
        sha256 = hash,
        expectedSha256 = expected,
        sourcePath = source.Path is null ? null : Path.GetFullPath(source.Path)
    });
}

var opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.FieldType == typeof(OpCode))
    .Select(f => (OpCode)f.GetValue(null)!).ToDictionary(op => unchecked((ushort)op.Value));
var calls = new List<(string Caller, string Owner, string Name)>();
var literals = new HashSet<string>(StringComparer.Ordinal);
var methodLiterals = new List<(string Caller, string Value)>();
var uniteDefaults = new List<(string Caller, bool Enabled)>();
var discoveryProfileReaders = new HashSet<string>(StringComparer.Ordinal);
int discoveryProfileFlag = MetadataTokens.GetToken(types[s1Namespace + ".ToranPrivateSlots"].GetFields()
    .Single(h => md.GetString(md.GetFieldDefinition(h).Name) == "DiscoveryPlayer"));
(string Owner, string Name) MethodTarget(EntityHandle handle)
{
    if (handle.Kind == HandleKind.MethodSpecification) return MethodTarget(md.GetMethodSpecification((MethodSpecificationHandle)handle).Method);
    if (handle.Kind == HandleKind.MemberReference)
    {
        var target = md.GetMemberReference((MemberReferenceHandle)handle);
        return (TypeName(target.Parent), md.GetString(target.Name));
    }
    if (handle.Kind == HandleKind.MethodDefinition)
    {
        var target = md.GetMethodDefinition((MethodDefinitionHandle)handle);
        return (TypeName(target.GetDeclaringType()), md.GetString(target.Name));
    }
    return ("", "");
}
foreach (var type in types)
    foreach (var handle in type.Value.GetMethods())
    {
        var method = md.GetMethodDefinition(handle);
        if (method.RelativeVirtualAddress == 0) continue;
        var reader = pe.GetMethodBody(method.RelativeVirtualAddress).GetILReader();
        string caller = type.Key + "." + md.GetString(method.Name);
        while (reader.RemainingBytes > 0)
        {
            ushort code = reader.ReadByte();
            if (code == 0xfe) code = (ushort)(0xfe00 | reader.ReadByte());
            var op = opcodes[code];
            switch (op.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget: case OperandType.ShortInlineI: case OperandType.ShortInlineVar: reader.Offset += 1; break;
                case OperandType.InlineVar: reader.Offset += 2; break;
                case OperandType.InlineI8: case OperandType.InlineR: reader.Offset += 8; break;
                case OperandType.InlineSwitch: int count = reader.ReadInt32(); reader.Offset += checked(count * 4); break;
                case OperandType.InlineString:
                    string literal = md.GetUserString(MetadataTokens.UserStringHandle(reader.ReadInt32() & 0xffffff));
                    if (literal == "ShuffledUnitesPreview")
                    {
                        // Bind(section, key, defaultValue, description) loads the bool immediately after the key.
                        var next = reader;
                        uniteDefaults.Add((caller, next.RemainingBytes > 0 && next.ReadByte() == OpCodes.Ldc_I4_1.Value));
                    }
                    literals.Add(literal); methodLiterals.Add((caller, literal)); break;
                case OperandType.InlineField:
                    if (reader.ReadInt32() == discoveryProfileFlag && op == OpCodes.Ldsfld) discoveryProfileReaders.Add(caller);
                    break;
                case OperandType.InlineMethod:
                    var target = MetadataTokens.EntityHandle(reader.ReadInt32());
                    if (op == OpCodes.Call || op == OpCodes.Callvirt)
                    {
                        var called = MethodTarget(target);
                        calls.Add((caller, called.Owner, called.Name));
                    }
                    break;
                default: reader.Offset += 4; break;
            }
        }
    }
foreach (var facade in new[] {
    (Type: s1Namespace + ".AvatarPlugin", Property: "ConfiguredJoiningEquipment"),
    (Type: s2Namespace + ".Gsd2Plugin", Property: "JoiningEquipment")
})
{
    string configure = facade.Type + ".Configure";
    Require("shuffled-character Unites default on in " + facade.Type,
        uniteDefaults.Where(value => value.Caller == configure).Select(value => value.Enabled).SequenceEqual(new[] { true }));
    var configLiterals = methodLiterals.Where(value => value.Caller == configure).Select(value => value.Value).ToHashSet(StringComparer.Ordinal);
    Require("joining-inventory config key and both policies bound by " + facade.Type,
        new[] { "Shuffle", "JoiningEquipment", "MatchRole", "Donor" }.All(configLiterals.Contains)
        && calls.Any(call => call.Caller == configure && call.Owner == facade.Type && call.Name == "set_" + facade.Property)
        && calls.Any(call => call.Caller == configure && call.Owner == "BepInEx.Configuration.ConfigFile" && call.Name == "Bind"));
}
Require("S1 runtime consumes its joining-inventory facade policy", calls.Any(call => call.Caller.StartsWith(s1Namespace + ".AvatarRuntime.", StringComparison.Ordinal)
    && call.Owner == s1Namespace + ".AvatarPlugin" && call.Name == "get_ConfiguredJoiningEquipment"));
Require("S2 runtime consumes its joining-inventory facade policy", calls.Any(call => call.Caller.StartsWith(s2Namespace + ".Gsd2Runtime.", StringComparison.Ordinal)
    && call.Owner == s2Namespace + ".Gsd2Plugin" && call.Name == "get_JoiningEquipment"));
Require("S1 runtime calls the compiled inventory adapter and saved binding store", calls.Any(call => call.Caller.StartsWith(s1Namespace + ".AvatarRuntime.", StringComparison.Ordinal)
    && call.Owner == s1Namespace + ".JoiningEquipmentNative" && call.Name == "Apply")
    && calls.Any(call => call.Owner == s1Namespace + ".JoiningEquipmentBindingStore" && call.Name == "Write"));
Require("S2 recruitment transaction calls the compiled compatible-equipment planner", calls.Any(call => call.Caller == s2Namespace + ".Gsd2Runtime.ObserveJoinedEquipment"
    && call.Owner == s2Namespace + ".Gsd2EquipmentBalance" && call.Name == "Plan"));
const string registration = s2Namespace + ".Gsd2ArmorRegistration";
Require("S2 first join registers transferred armor for native Optimize and preview without granting a second item",
    Calls(s2Namespace + ".Gsd2Runtime.ObserveJoinedEquipment", registration, "Plan") &&
    Calls(s2Namespace + ".Gsd2Runtime.ApplyJoiningEquipment", registration, "Register") &&
    Calls(s2Namespace + ".Gsd2Runtime.ApplyJoiningEquipment", registration, "Rollback") &&
    Calls(registration + ".Register", "G2_SYS", "G2_have_data_put") &&
    Calls(registration + ".Register", "G2_SYS", "G2_item_search") &&
    !calls.Any(c => c.Caller.StartsWith(registration + ".", StringComparison.Ordinal) &&
        c.Name is "G2_min_item_move" or "G2_item_move" or "set_item_no"));
const string fieldDraw = s1Namespace + ".ToranDiscoveryFieldDraw";
Require("Toran parked hull uses the native field draw bridge for the nullable offset",
    calls.Any(c => c.Caller == s1Namespace + ".ToranDiscoveryAirship.DrawParked" && c.Owner == fieldDraw && c.Name == "Draw")
    && calls.Any(c => c.Caller == fieldDraw + ".Draw" && c.Owner == "Il2CppInterop.Runtime.IL2CPP" && c.Name == "il2cpp_runtime_invoke")
    && !calls.Any(c => c.Caller.StartsWith(s1Namespace + ".ToranDiscovery", StringComparison.Ordinal)
        && c.Owner == "AnimeSpriteManager" && c.Name == "Put2DAnime_Field"));
Require("no broad PatchAll call in combined assembly", !calls.Any(c => c.Name == "PatchAll"));
Require("one explicit patch-class dispatcher", calls.Where(c => c.Name == "CreateClassProcessor")
    .SequenceEqual(new[] { (bootstrap + ".ApplyPatches", "HarmonyLib.Harmony", "CreateClassProcessor") }));
Require("engine and feature installers share the one dispatcher", calls.Where(c => c.Owner == bootstrap && c.Name == "ApplyPatches")
    .Select(c => c.Caller).OrderBy(name => name, StringComparer.Ordinal)
    .SequenceEqual(new[] { unifiedNamespace + ".CharacterEquipmentLocks.InstallIfEnabled", unifiedNamespace + ".DialogueNative.Install",
        unifiedNamespace + ".S1ShopEquipment.InstallIfEnabled", unifiedNamespace + ".SaveSeedMenu.Install",
        unifiedNamespace + ".StoryRuneSlots.InstallGame", bootstrap + ".InstallEnemyDisplay", bootstrap + ".InstallSecondCombatLog",
        bootstrap + ".Load", bootstrap + ".LoadEngine",
        unifiedNamespace + ".UnrestrictedEquipment.Install" }));
Require("one BepInEx component registration in the unified bootstrap",
    calls.Where(c => c.Owner == "BepInEx.Unity.IL2CPP.BasePlugin" && c.Name == "AddComponent")
        .Select(c => c.Caller).SequenceEqual(new[] { bootstrap + ".Load" }));
Require("one F6 consumer", calls.Where(c => c.Name == "get_f6Key").Select(c => c.Caller).SequenceEqual(new[] { "SuikodenRandomizer.Unified.UnifiedOverlay.Update" }));
Require("F6 heading matches the loaded runtime version", methodLiterals.Any(entry =>
    entry.Caller == "SuikodenRandomizer.Unified.UnifiedOverlay.Draw" &&
    entry.Value == "Stars of Destiny " + assemblyVersion.ToString(3) + " | "));
Require("one OnGUI method", types.SelectMany(p => p.Value.GetMethods().Select(h => p.Key + "." + md.GetString(md.GetMethodDefinition(h).Name)))
    .Where(name => name.EndsWith(".OnGUI", StringComparison.Ordinal)).SequenceEqual(new[] { "SuikodenRandomizer.Unified.UnifiedOverlay.OnGUI" }));
Require("both explicit patch namespaces present", literals.Contains(s1Namespace) && literals.Contains(s2Namespace));
var patches = Attributed("HarmonyLib.HarmonyPatch");
bool HooksDiscovery(string patch, string nativeType, string nativeMethod)
    => HooksS1("ToranDiscovery" + patch, nativeType, nativeMethod);
bool HooksS1(string patch, string nativeType, string nativeMethod)
    => Hooks(s1Namespace, "GSD1", patch, nativeType, nativeMethod);
bool Hooks(string engine, string assembly, string patch, string nativeType, string nativeMethod)
{
    string name = engine + "." + patch;
    if (!patches.Contains(name)) return false;
    return types[name].GetCustomAttributes().Where(h => AttributeType(h) == "HarmonyLib.HarmonyPatch").Any(h =>
    {
        var arguments = md.GetBlobReader(md.GetCustomAttribute(h).Value);
        if (arguments.ReadUInt16() != 1) return false;
        var owner = arguments.ReadSerializedString()?.Split(',', StringSplitOptions.TrimEntries);
        return owner is [var type, var module, ..] && module == assembly && type == nativeType && arguments.ReadSerializedString() == nativeMethod;
    });
}
bool Calls(string caller, string owner, string method) => calls.Contains((caller, owner, method));
Require("S2 movement and lead-only dash use the native player selectors",
    Hooks(s2Namespace, "GSD2", "Gsd2ShuffleMovement", "EVENTCON", "NewEventPlayerMove") &&
    Hooks(s2Namespace, "GSD2", "Gsd2ShuffleDash", "MACHICON", "EPartyFieldOPDS") &&
    Calls(s2Namespace + ".Gsd2ShuffleMovement.Prefix", s2Namespace + ".Gsd2CardinalInput", "Filter") &&
    Calls(s2Namespace + ".Gsd2ShuffleDash.PlayerBank", s2Namespace + ".Gsd2NpcDirectionAdapters", "Dash"));
Require("S2 cleanup covers the map and battle entry, with separate scene-only roles",
    Hooks(s2Namespace, "GSD2", "Gsd2StoryPartyMap", "MapChapter", "Update") &&
    Hooks(s2Namespace, "GSD2", "Gsd2StoryPartyBattleEntry", "BattleManager", "BattleCharaInit") &&
    Hooks(s2Namespace, "GSD2", "Gsd2StoryPartyBattleComplete", "BattleChapter", "OnDestroy") &&
    Hooks(s2Namespace, "GSD2", "Gsd2StoryPartyRevivalGuard", "BattleChapter", "Update") &&
    Hooks(s2Namespace, "GSD2", "Gsd2StoryPartyGate", "EVENTCON", "EventFormTbl") &&
    Hooks(s2Namespace, "GSD2", "Gsd2StoryPartyScene", "EVENTCON", "ECPartySetFuncCom") &&
    Hooks(s2Namespace, "GSD2", "Gsd2StoryPartyInitialScene", "EVENTCON", "ECInitPartySet") &&
    Calls(s2Namespace + ".Gsd2StoryPartyBattleEntry.Prefix", s2Namespace + ".Gsd2StoryParty", "RemoveFallen") &&
    !Calls(s2Namespace + ".Gsd2StoryParty.RemoveFallen", s2Namespace + ".Gsd2StoryParty", "CanRemove") &&
    Calls(s2Namespace + ".Gsd2StoryParty.CanRemove", s2Namespace + ".Gsd2StoryParty", "RequiredForJourney"));
Require("S1 scene order, actor counts and field artwork have scoped handlers, and the duel keeps its own initializer",
    HooksS1("StoryFallenGregminsterPreload", "P_player_c", "LoadPlayer") &&
    HooksS1("StoryFallenSceneOrder", "Event_c", "seiretuPartyMember") &&
    HooksS1("StoryFallenSceneActors", "Event_c", "SetPartyHuman") &&
    HooksS1("StoryFallenSceneSprite", "Event_c", "h2DACreateEvent") &&
    Calls(s1Namespace + ".StoryFallenSceneSprite.Prefix", "AnimeSpriteManager", "Create2DAnime") &&
    !Calls(s1Namespace + ".StoryFallenSceneSprite.Prefix", "P_player_c", "LoadPlayer") &&
    !Calls(s1Namespace + ".StoryFallenSceneSprite.Prefix", "P_player_c", "AddPlayer") &&
    HooksS1("CampaignPartyRevive", "BattleBase", "SingleRevive_IrekaeFunc") &&
    HooksS1("CampaignPartyRevivalGuard", "BattleChapter", "Update") &&
    HooksS1("StoryFallenDuel", "G1_i_main_c", "player_initialize"));
Require("Full F6 status shows either game's read-only Fallen roster",
    Calls(unifiedNamespace + ".UnifiedOverlay.Draw", s1Namespace + ".ToranOpenParty", "FallenNames") &&
    Calls(unifiedNamespace + ".UnifiedOverlay.Draw", s2Namespace + ".Gsd2StoryParty", "FallenNames") &&
    Calls(unifiedNamespace + ".UnifiedOverlay.Draw", unifiedNamespace + ".FallenRoster", "Format"));
Require("Both engines install the variant attack, spell, accuracy, status and HP hooks",
    HooksS1("ToranDiscoveryBattles+Physical", "BattleBase", "calc_attack_damage") &&
    HooksS1("ToranDiscoveryBattles+Spell", "BattleBase", "DamageHantei") &&
    HooksS1("ToranDiscoveryBattles+Combined", "BattleBase", "DamageHantei2") &&
    HooksS1("ToranDiscoveryBattles+Accuracy", "BattleBase", "check_meichu") &&
    HooksS1("ToranDiscoveryBattles+Ailment", "BattleBase", "set_status") &&
    HooksS1("ToranDiscoveryBattles+VariantHit", "BattleBase", "damage_disp") &&
    Hooks(s2Namespace, "GSD2", "Gsd2StoryEncounters+Physical", "BattlePlayerCharacter", "CalcPlayerDamage") &&
    Hooks(s2Namespace, "GSD2", "Gsd2StoryEncounters+Spell", "BattlePlayerCharacter", "PlayerCalcMagicDamage") &&
    Hooks(s2Namespace, "GSD2", "Gsd2StoryEncounters+Combined", "BattlePlayerCharacter", "PlayerClacCombMagicDamage") &&
    Hooks(s2Namespace, "GSD2", "Gsd2StoryEncounters+Accuracy", "BattlePlayerCharacter", "PlayerHitCheck") &&
    Hooks(s2Namespace, "GSD2", "Gsd2StoryEncounters+Charge", "BattleMonsterCharacter", "MonsterHitCheck") &&
    Hooks(s2Namespace, "GSD2", "Gsd2StoryEncounters+EnemyAttack", "BattleMonsterCharacter", "CalcMonsterDamage") &&
    Hooks(s2Namespace, "GSD2", "Gsd2StoryEncounters+Ailment", "PM_DATA", "StatusSet") &&
    Hooks(s2Namespace, "GSD2", "Gsd2StoryEncounters+VariantHit", "PM_DATA", "DamageSetReActionData"));
Require("Elite recovery uses native round initialization in each game",
    HooksS1("S1EliteRecovery", "BattleBase", "battle_main_initialize") &&
    Hooks(s2Namespace, "GSD2", "S2EliteRecovery", "BattleManager", "BattleMakeInitialize") &&
    Calls(s1Namespace + ".ToranDiscoveryBattles.RecoverElites", s1Namespace + ".EliteRecovery", "Claim") &&
    Calls(s2Namespace + ".Gsd2StoryEncounters.RecoverElites", s1Namespace + ".EliteRecovery", "Claim"));
Require("S2 battle variants use actor-linked XP and drop hooks and the battle draw callback",
    Hooks(s2Namespace, "GSD2", "Gsd2StoryPalette", "BattleManager", "BattleDraw") &&
    Hooks(s2Namespace, "GSD2", "Gsd2CampaignExperience", "BattleManager", "calc_exp") &&
    Hooks(s2Namespace, "GSD2", "Gsd2CampaignVictoryRewards", "BattleManager", "get_monster_okane") &&
    Calls(s2Namespace + ".Gsd2CampaignExperience.Postfix", s2Namespace + ".Gsd2StoryEncounters", "RewardTier") &&
    Calls(s2Namespace + ".Gsd2CampaignVictoryRewards.Prefix", s2Namespace + ".Gsd2StoryEncounters", "RewardTier"));
Require("Seven Seals checks actual shuttle arrival and guardian defeat, including boss immunity before native combat",
    Calls(s1Namespace + ".ToranDiscoveryFountainPatch.Postfix", s1Namespace + ".ToranIslandPassage", "Arrived") &&
    Calls(s1Namespace + ".ToranDiscoveryBattles.Ready", s1Namespace + ".ToranDiscoveryBattles", "MissingBossTraits") &&
    Calls(s1Namespace + ".ToranDiscoveryBattles.Apply", s1Namespace + ".ToranDiscoveryBattles", "MissingBossTraits") &&
    Calls(s1Namespace + ".SealGuardians.Reward", s1Namespace + ".LiberationEncounters", "DefeatedAll"));
Require("S1 phase bosses use the encounter setup qualification",
    Calls(s1Namespace + ".ToranDiscoveryBattles.Ready", s1Namespace + ".ToranDiscoveryBattles", "ScriptedBossBank") &&
    Calls(s1Namespace + ".ToranDiscoveryBattles.ScriptedBossBank", s1Namespace + ".ToranEncounterPlan", "ScriptedBossForms"));
Require("optional shop equipment hooks the native Suikoden I purchase phase and refreshes its item window",
    Calls(bootstrap + ".Load", unifiedNamespace + ".S1ShopEquipment", "InstallIfEnabled")
    && Hooks(unifiedNamespace, "GSD1", "S1ShopEquipmentPicker", "h_omise_c", "omise_kau04")
    && Calls(unifiedNamespace + ".S1ShopEquipmentPicker+Transaction.Finish", "h_omise_c", "make_item_window"));
Require("equipment lock adapters target both native menus through the optional installer",
    Calls(bootstrap + ".Load", unifiedNamespace + ".CharacterEquipmentLocks", "InstallIfEnabled")
    && new[] { "command_soubi00", "command_soubi01", "command_soubi02", "command_soubi03" }
        .All(method => methodLiterals.Contains((unifiedNamespace + ".S1EquipmentMenuLocks.Targets", method)))
    && Hooks(unifiedNamespace, "GSD1", "S1RuneMenuLocks", "h_monsyo_c", "make_monsyo_window")
    && Hooks(unifiedNamespace, "GSD1", "S1RuneRemovalLock", "h_monsyo_c", "monsyo_hazusu02")
    && Hooks(unifiedNamespace, "GSD2", "S2EquipmentMenuLocks", "G2_SYS", "G2_eqp_chk"));
Require("Shuffle can opt into expanded equipment and ordinary rune eligibility through the lock installer",
    Calls(unifiedNamespace + ".CharacterEquipmentLocks.InstallIfEnabled", unifiedNamespace + ".UnrestrictedEquipment", "Install")
    && Calls(unifiedNamespace + ".CharacterEquipmentLocks.InstallIfEnabled", s1Namespace + ".ProfileSaveDirectory", "get_ShuffleGame")
    && new[] { "command_soubi00", "command_soubi01", "command_soubi02", "command_soubi03" }
        .All(method => methodLiterals.Contains((unifiedNamespace + ".S1ShieldSlots.Targets", method)))
    && Hooks(unifiedNamespace, "GSD1", "S1Wearability", "h_omise_c", "soubi_kanou_check")
    && Hooks(unifiedNamespace, "GSD1", "S1OrbEligibility", "h_monsyo_c", "monsyo_tsukeru03")
    && Hooks(unifiedNamespace, "GSD2", "S2ArmorSlots", "G2_SYS", "G2_CharaEquip_seigen")
    && Hooks(unifiedNamespace, "GSD2", "S2Wearability", "G2_SYS", "G2_bogu_seigen")
    && Hooks(unifiedNamespace, "GSD2", "S2OrbEligibility", "G2_SYS", "G2_embl_seigen"));
Require("The Suikoden II battle affinity override checks the full unlock and reads the current native grade",
    Hooks(unifiedNamespace, "GSD2", "S2RuneAffinity", "BattlePlayerCharacter", "CalcMagicDamageAtrbHosei")
    && Calls(unifiedNamespace + ".S2RuneAffinity.Postfix", s2Namespace + ".Gsd2EquipmentRules", "get_Unrestricted")
    && Calls(unifiedNamespace + ".S2RuneAffinity.Postfix", "BattlePlayerCharacter", "PlayerGetMagicAisyo"));
Require("Suikoden II blacksmith removal and attachment share the scoped weapon lock",
    Calls(unifiedNamespace + ".S2EquipmentMenuLocks.Prefix", unifiedNamespace + ".S2EquipmentMenuLocks", "OpenWeapon")
    && Calls(unifiedNamespace + ".S2OrbEligibility.Prefix", unifiedNamespace + ".S2EquipmentMenuLocks", "OpenWeapon")
    && Calls(unifiedNamespace + ".S2OrbEligibility.Restore", unifiedNamespace + ".S2EquipmentMenuLocks", "Restore")
    && Calls(unifiedNamespace + ".S2EquipmentMenuLocks.OpenWeapon", s2Namespace + ".Gsd2EquipmentRules", "get_Unrestricted"));
bool HooksDiscoveryField(string patch, string method) => HooksDiscovery(patch, "Fmain_c", method);
foreach (var (facade, runtime) in new[] {
    (s1Namespace + ".AvatarPlugin", s1Namespace + ".AvatarRuntime"),
    (s2Namespace + ".Gsd2Plugin", s2Namespace + ".Gsd2Runtime") })
{
    Require("New and restored campaigns use save-bound story settings in " + runtime,
        Calls(facade + ".Configure", unifiedNamespace + ".StoryRandomizerConfiguration", "Read") &&
        Calls(runtime + ".BeginStoryRules", facade, "get_StoryRules") &&
        Calls(runtime + ".SaveStoryRules", "SuikodenRandomizer.Core.Discovery.StoryRandomizerRules", "Store") &&
        Calls(runtime + ".RestoreStoryRules", "SuikodenRandomizer.Core.Discovery.StoryRandomizerRules", "Load"));
}
string s2Rows = s2Namespace + ".Gsd2NativeData";
Require("Suikoden II character reference writes call the IL2CPP collector barrier and retain both wrappers",
    Calls(s2Rows + ".Store", "Il2CppInterop.Runtime.IL2CPP", "il2cpp_gc_wbarrier_set_field") &&
    calls.Count(c => c.Caller == s2Rows + ".Store" && c.Owner == "System.GC" && c.Name == "KeepAlive") == 2);
Require("Suikoden II native character data, equipment, load and roster projections use the checked reference store",
    new[] { "Gsd2NativeData.Characters", "Gsd2NativeData.Variable", "Gsd2NativeData.Arms", "Gsd2FighterRecord.CreateNative",
        "Gsd2Runtime.Publish", "Gsd2Runtime.ReconcileFixedParty", "Gsd2Runtime.CompleteNativeNewGame" }
    .All(method => Calls(s2Namespace + "." + method, s2Rows, "Store")));
Require("Suikoden II chest shuffle binds the resolved pickup and leaves the original lookup intact",
    Hooks(s2Namespace, "GSD2", "Gsd2CampaignChests", "EventOverlayClass.Overlay_AddItem2", "AI2EV_SetItem") &&
    !Hooks(s2Namespace, "GSD2", "Gsd2CampaignChests", "BootProgram", "GetTakaraItemTableData") &&
    Calls(s2Namespace + ".Gsd2CampaignChests.Postfix", s2Namespace + ".Gsd2Runtime", "get_ShuffleStoryChests"));
Require("Open World binds all five independent recruit options in the installed host",
    new[] { "ShuffleRecruitRunes", "ShuffleRecruitEquipment", "ShuffleRecruitItems", "ShuffleRecruitStats", "ShuffleRecruitWeaponLevels" }
        .All(key => methodLiterals.Contains((s1Namespace + ".ToranOpenWorldConfiguration.Configure", key))
            && Calls(s1Namespace + ".ToranOpenWorldConfiguration.Configure", "SuikodenRandomizer.Core.Discovery.OpenWorldOptions", "get_" + key)));
Require("Open World selects the opening fighters and forms the native Gregminster party in the New Game callback",
    Calls(s1Namespace + ".ToranCampaign.BeforeInit", "SuikodenRandomizer.Core.Avatars.AvatarShuffleProfile", "GetOpenWorldStartingRoles")
    && Calls(s1Namespace + ".ToranCampaign.BeforeInit", s1Namespace + ".ToranDiscoveryWorld", "SetStartingParty"));
Require("Open World reads native level-one fighter templates and applies the recruit kit in the avatar transaction",
    Calls(s1Namespace + ".ToranRecruitInitialization.ReadStartingFighters", "Default_c", "get_default_data")
    && calls.Any(c => c.Owner == s1Namespace + ".ToranRecruitLoadout" && c.Name == "Apply" &&
        c.Caller.Contains("PrepareOpenWorldFighters", StringComparison.Ordinal))
    && calls.Any(c => c.Owner == "G_monsyo_h" && c.Name == "calc_magic_point" &&
        c.Caller.Contains("PrepareOpenWorldFighters", StringComparison.Ordinal)));
Require("Open World checks the native fountain spawn and routes field and story entrances to the castle ruins",
    HooksDiscovery("FountainPatch", "Village_c", "InitPlayer")
    && HooksDiscovery("CastleEntrancePatch", "Fmain_c", "VillageEnterCheck")
    && HooksDiscovery("CastleTransferPatch", "Event_c", "SetEventMap"));
Require("Open World prepares the Teien workshop scripts on room entry and selects the current recruit response on interaction",
    HooksDiscovery("Passages", "EVENT_VL", "CopyFrom")
    && Calls(s1Namespace + ".ToranDiscoveryPassages.Postfix", s1Namespace + ".ToranDiscoveryKamandol", "Prepare")
    && HooksDiscovery("TeienTalk", "Event_c", "GoEventCommand")
    && Calls(s1Namespace + ".ToranDiscoveryTeienTalk.Prefix", s1Namespace + ".ToranDiscoveryKamandol", "OnTalk"));
const string nativeDialogue = s1Namespace + ".ToranNativeDialogue";
const string nativeMessage = "Share.UI.Window.UIMessageWindow";
const string campaign = s1Namespace + ".ToranCampaign";
Require("Open World displays and advances the S1 message prefab from the active Unity frame",
    Calls(unifiedNamespace + ".UnifiedOverlay.Update", nativeDialogue, "Update")
    && Calls(nativeDialogue + ".Update", nativeMessage, "CreateUIMessageWindow")
    && Calls(nativeDialogue + ".Open", nativeMessage, "OpenMessageWindow")
    && Calls(nativeDialogue + ".DisplayPage", nativeMessage, "AddMessageText")
    && Calls(nativeDialogue + ".DisplayPage", nativeMessage, "SetKaigyouCode")
    && Calls(nativeDialogue + ".DisplayPage", nativeMessage, "SetInputWaitImage")
    && Calls(nativeDialogue + ".Update", "GRInputManager", "IsOn")
    && Calls(nativeDialogue + ".Update", nativeMessage, "CloseWindow")
    && Calls(nativeDialogue + ".Update", s1Namespace + ".ToranDialogueInput", "Ready")
    && HooksDiscovery("DialogueVillageInput", "Village_c", "NewPlayerMove")
    && HooksDiscovery("DialogueFieldInput", "Fmain_c", "padReaction")
    && HooksDiscovery("DialogueInput", "Pad", "PadUpdate")
    && Calls(s1Namespace + ".ToranDiscoveryDialogueInput.Postfix", s1Namespace + ".ToranDialogueInput", "FilterPad")
    && Calls(s1Namespace + ".ToranDiscoveryDialogueInput.Postfix", nativeDialogue, "get_OwnsInput")
    && Calls(nativeDialogue + ".Update", s1Namespace + ".ToranDialogueInput", "Acknowledge")
    && Calls(s1Namespace + ".ToranDialogueInput.Ready", "UIManager", "get_IsFadeInEnd")
    && !types[s1Namespace + ".ToranDiscoveryDialogueInput"].GetMethods().Select(md.GetMethodDefinition)
        .Any(m => m.GetCustomAttributes().Any(a => AttributeType(a) == "HarmonyLib.HarmonyPrefix")));
Require("Local conversations, fountain, chest receipts, victory and palace gates use native dialogue",
    HooksDiscovery("FinaleTalk", "Event_c", "GoEventCommand")
    && HooksDiscovery("SealTalk", "Event_c", "GoEventCommand")
    && !types.ContainsKey(s1Namespace + ".ToranDiscoveryDockSignPatch")
    && HooksDiscovery("FountainMessage", "Event_c", "SetEventMsg")
    && Hooks(s1Namespace, "GSDShare", "ToranDiscoveryFountainText", "TextMasterData", "GetSystemText")
    && Calls(s1Namespace + ".ToranDiscoveryFountainText.Postfix", s1Namespace + ".ToranFountainContact", "Replace")
    && Calls(s1Namespace + ".ToranFountainContact.Answer", campaign, "OpenFinale")
    && Calls(campaign + ".MeetSealKeeper", campaign, "Notify")
    && Calls(s1Namespace + ".AvatarKeyItemChest.Prefix", campaign, "Notify")
    && !Calls(s1Namespace + ".AvatarKeyItemChest.Postfix", s1Namespace + ".AvatarKeyItems", "TryAnnouncePickup")
    && Calls(s1Namespace + ".ToranDiscoverySealTalk.Prefix", campaign, "get_LocalSites")
    && Calls(s1Namespace + ".ToranDiscoverySealTalk.Prefix", campaign, "Notify")
    && Calls(s1Namespace + ".ToranDiscoveryGear.Update", campaign, "Notify")
    && !types[s1Namespace + ".ToranDiscoveryGear"].GetMethods().Select(md.GetMethodDefinition)
        .Any(m => md.GetString(m.Name) == "Draw")
    && !Calls(campaign + ".ConfirmStart", campaign, "Hint") && !Calls(campaign + ".ConfirmStart", campaign, "Notify")
    && Calls(campaign + ".CompleteBoss", campaign, "Notify")
    && Calls(s1Namespace + ".ToranDiscoveryFinale.CheckPassage", campaign, "NotifyAtPassage")
    && !HooksDiscovery("ChestTrail", "Event_c", "GoEventForm")
    && HooksDiscovery("FlightMessage", "Event_c", "SetEventMsg")
    && Calls(s1Namespace + ".ToranDiscoveryFountainText.Postfix", s1Namespace + ".ToranDiscoveryFlightMessage", "Replace")
    && Calls(s1Namespace + ".ToranDiscoveryPassages.Postfix", s1Namespace + ".ToranIslandPassage", "Prepare")
    && HooksDiscovery("RoomStartup", "Event_c", "GoEventForm")
    && Calls(s1Namespace + ".ToranDiscoveryRoomStartup.Postfix", s1Namespace + ".ToranIslandPassage", "IsTowerSetup")
    && Calls(s1Namespace + ".ToranDiscoveryBoss.CheckDoor", campaign, "NotifyAtPassage"));
Require("Airship navigation uses native audio without a text overlay",
    Calls(s1Namespace + ".ToranDiscoveryAirship.DeclineLanding", "P_sound_c", "Qsd_call")
    && !calls.Any(c => c.Caller.StartsWith(s1Namespace + ".ToranDiscoveryAirship.", StringComparison.Ordinal) &&
        c.Owner == campaign && (c.Name == "Notify" || c.Name == "Hint")));
Require("Open World observes the original membership and party commands",
    HooksDiscovery("Recruit", "Event_c", "eventMemberIn")
    && HooksDiscovery("StoryParty", "Event_c", "eventCommandFunction")
    && !HooksDiscovery("RecruitTalk", "Event_c", "GoEventCommand")
    && !HooksDiscovery("RecruitSprite", "Village_c", "h2DACreate"));
Require("Open World uses seed-specific field invitations, including the native answer and repeat controls",
    HooksS1("ToranRecruitInvitation", "Event_c", "SetEventMsg2")
    && HooksS1("ToranRecruitRepeat", "Event_c", "GoEventCommand")
    && Calls(s1Namespace + ".ToranDiscoveryFountainText.Postfix", s1Namespace + ".ToranRecruitInvitation", "Replace")
    && Calls(s1Namespace + ".ToranDiscoveryAutomaticRecruits.Place", s1Namespace + ".ToranDiscoveryAutomaticRecruits", "Invitation")
    && Calls(s1Namespace + ".ToranDiscoveryAutomaticRecruits.Available", s1Namespace + ".ToranOpenParty", "IsLost")
    && Calls(s1Namespace + ".ToranDiscoveryAutomaticRecruits.Available", s1Namespace + ".ToranOpenParty", "IsRecruited"));
Require("Open World enables the native field map and resolves the overlapping Great Forest gate before village load",
    HooksDiscoveryField("FieldMap", "smap_chk") && HooksDiscoveryField("ForestEntrance", "fieldClose")
    && Calls(s1Namespace + ".ToranDiscoveryForestEntrance.Postfix", s1Namespace + ".ToranFlightRoutes", "TryProject"));
Require("Open World checks field asset ownership before native teardown",
    Calls(s1Namespace + ".ToranDiscoveryParkedHullExitPatch.Prefix", s1Namespace + ".ToranDiscoveryFieldMap", "BeforeFieldExit")
    && Calls(s1Namespace + ".ToranDiscoveryFieldMap.BeforeFieldExit", "Fmain_c", "get_smap")
    && Calls(s1Namespace + ".ToranDiscoveryFieldMap.BeforeFieldExit", "Fmain_c", "get_f_work"));
Require("Save rows resolve the saved party and use native names independently of the active campaign",
    Calls(unifiedNamespace + ".SaveSeedMenu.Refresh", s1Namespace + ".AvatarPresentation", "SavedPartyName")
    && calls.Any(c => c.Caller.StartsWith(unifiedNamespace + ".SaveSeedMenu", StringComparison.Ordinal) &&
        c.Owner == s1Namespace + ".AvatarRuntime" && c.Name == "ReadSavedMenu"));
Require("Party Items defers to Warehouse while the extra inventory row is selected",
    Calls(s1Namespace + ".AvatarPartyItems.OpenIfOnlyCustom", s1Namespace + ".WarehouseMenu", "OwnsPicker"));
Require("The key chest and ordinary shuffle handlers both use the Open World reward plan",
    HooksS1("AvatarKeyItemChest", "Event_c", "eventItem") && HooksS1("AvatarTreasureItemPatch", "Event_c", "eventItem")
    && Calls(s1Namespace + ".AvatarKeyItemChest.Prefix", s1Namespace + ".ToranDiscoveryChest", "CreditKeyChest")
    && Calls(s1Namespace + ".AvatarTreasureItemPatch.Prefix", s1Namespace + ".AvatarTreasureItemPatch", "FindWorldRewards"));
Require("The Open World Party row drives Mathiu's native selector without the castle transitions",
    HooksDiscovery("MathiuCandidates", "Teventf4_c", "setWorkData")
    && HooksDiscovery("MathiuResident", "P_player_c", "LoadPlayer")
    && Calls(s1Namespace + ".ToranPartyMenu.Run", s1Namespace + ".ToranMathiuMenu", "Update")
    && Calls(s1Namespace + ".ToranMathiuMenu.Update", "Teventf4_c", "member_main01")
    && Calls(s1Namespace + ".ToranMathiuMenu.Update", "Teventf4_c", "member_main02")
    && !Calls(s1Namespace + ".ToranMathiuMenu.Update", "Teventf4_c", "member_main00")
    && !Calls(s1Namespace + ".ToranMathiuMenu.Update", "Teventf4_c", "member_main99"));
Require("Mathiu's Add and Remove renderers receive the field controller and release it after each native step",
    Calls(s1Namespace + ".ToranMathiuMenu.Update", "GlobalWork", "get_teventf4_c")
    && calls.Count(call => call.Caller == s1Namespace + ".ToranMathiuMenu.Update"
        && call.Owner == "GlobalWork" && call.Name == "set_teventf4_c") == 2);
Require("Open World uses the native field party menu and both battle KO handlers",
    HooksS1("CampaignPartyCommand", "G_cmd_c", "field_command")
    && HooksS1("CampaignPartyKnockout", "BattleBase", "dead_player")
    && HooksS1("CampaignPartyCharacterKnockout", "BattleBase", "dead_chara"));
var partyListCalls = calls.Where(call => call.Caller.StartsWith(s1Namespace + ".ToranPartyMenu.", StringComparison.Ordinal)
    && call.Owner == "ShareUI.UIWindowListTop");
Require("Suikoden I Party uses exclusive selection for its native menu rows",
    partyListCalls.Any(call => call.Name == "SetSelectOneCell") && !partyListCalls.Any(call => call.Name == "SetSelectCell"));
Require("Open World captures the encounter, records wipe casualties and handles the native Continue decision",
    HooksS1("CampaignWipeStart", "BattleBase", "battle")
    && HooksS1("CampaignWipeExit", "BattleBase", "battle_end_free")
    && HooksS1("CampaignWipeContinue", "BattleBase", "battle_game_over")
    && calls.Any(c => c.Caller.StartsWith(s1Namespace + ".ToranDiscoveryWipe", StringComparison.Ordinal)
        && c.Owner == s1Namespace + ".ToranOpenParty" && c.Name == "CanRecoverWipe")
    && calls.Any(c => c.Caller.StartsWith(s1Namespace + ".ToranDiscoveryWipe", StringComparison.Ordinal)
        && c.Owner == s1Namespace + ".ToranOpenParty" && c.Name == "RestoreWipeParty"));
Require("Open World tracks scripted encounter progress and permits a deliberate retry after a recovered wipe",
    HooksDiscovery("WipeEventBegin", "Event_c", "GoEventCommand")
    && HooksDiscovery("WipeEventDispatch", "Event_c", "eventCommandFunction")
    && HooksDiscovery("WipeEventCleanup", "BattleBase", "battle_end_free")
    && HooksDiscovery("WipeEventForm", "Event_c", "GoEventForm")
    && HooksDiscovery("WipeEventLeave", "Event_c", "SetEventMap"));
Require("S1 campaigns prepare native shops and scope buy prices to the selected counter",
    HooksS1("S1Shops", "h_omise_c", "init_omise")
    && Calls(s1Namespace + ".S1Shops.Open", s1Namespace + ".AvatarRuntime", "get_IsAdmitted")
    && Calls(s1Namespace + ".S1Shops.Open", s1Namespace + ".AvatarRuntime", "get_CampaignRules")
    && patches.Contains(s1Namespace + ".S1ShopPurchasePatch")
    && HooksS1("S1ShopExitPatch", "h_omise_c", "omise_exit"));
Require("S2 campaigns scope shop stock, scheduled rare finds and buy quotes to native counters",
    Hooks(s2Namespace, "GSD2", "Gsd2Shops", "dougu", "ShopDouguInit")
    && Hooks(s2Namespace, "GSD2", "Gsd2ShopRareFinds", "dougu", "SDHoridashiCheck")
    && Hooks(s2Namespace, "GSD2", "Gsd2ShopPrice", "G2_SYS", "G2_item_value")
    && Calls(s2Namespace + ".Gsd2Shops.StockPlan", s2Namespace + ".Gsd2Runtime", "get_IsAdmitted")
    && Calls(s2Namespace + ".Gsd2Shops.StockPlan", s2Namespace + ".Gsd2Runtime", "get_CampaignRules")
    && Calls(s2Namespace + ".Gsd2ShopPrice.Postfix", s2Namespace + ".Gsd2Runtime", "get_IsAdmitted")
    && Calls(s2Namespace + ".Gsd2ShopPrice.Postfix", "SuikodenRandomizer.Core.Discovery.OpenWorldOptions", "get_ShufflePrices")
    && patches.Contains(s2Namespace + ".Gsd2ShopPurchase"));
Require("S1 displays acquired custom items in the native Party Items screen",
    HooksS1("AvatarPartyItemsList", "G_cmd_c", "make_party_item_window")
    && HooksS1("AvatarPartyItemsOpen", "G_cmd_c", "command_dougu01")
    && Calls(s1Namespace + ".AvatarPartyItems.Refresh", s1Namespace + ".AvatarKeyItems", "Names")
    && Calls(s1Namespace + ".AvatarRuntime.get_TreasureActive", s1Namespace + ".AvatarRuntime", "get_IsAdmitted")
    && Calls(s1Namespace + ".ToranCampaign.get_Current", s1Namespace + ".AvatarRuntime", "get_IsAdmitted")
    && HooksS1("AvatarPartyItemsRead", "G_cmd_c", "command_dougu40"));
Require("S1 campaigns install the original battle entry and chapter exit hooks for encounter assets",
    HooksS1("S1EncounterPatch", "BattleBase", "battle")
    && HooksS1("S1EncounterExitPatch", "BattleChapter", "OnDestroy"));
Require("S1 campaigns link both item drop options and the native battle Potch reward",
    HooksS1("S1CampaignPotch", "BattleBase", "get_monster_okane")
    && calls.Any(c => c.Owner == "SuikodenRandomizer.Core.OpenWorld.OpenWorldDropPlan" && c.Name == "Apply"));
Require("Open World links Kaku's dice game and the field warehouse",
    calls.Any(c => c.Owner == s1Namespace + ".ToranDiscoveryGaspar" && c.Name == "Prepare")
    && calls.Any(c => c.Owner == s1Namespace + ".AvatarRuntime" && c.Name == "get_HasOpenWorldWarehouse"));
Require("Open World connects permanent key items, the fountain and the palace encounters",
    HooksDiscovery("SealTalk", "Event_c", "GoEventCommand")
    && HooksDiscovery("FinaleTalk", "Event_c", "GoEventCommand")
    && HooksDiscovery("FinaleStair", "Event_c", "GoEventForm")
    && HooksDiscovery("PalaceBarrier", "Village_c", "PERAtariCheck")
    && Calls(s1Namespace + ".ToranDiscoveryPalaceBarrier.Postfix", s1Namespace + ".ToranDiscoveryFinale", "BlockEntrance")
    && Calls(s1Namespace + ".ToranDiscoveryFinale.CheckPassage", s1Namespace + ".ToranDiscoveryFinale", "BlockEntrance")
    && HooksDiscovery("FinaleVictory", "BattleBase", "calc_exp")
    && patches.Contains(s1Namespace + ".AvatarKeyItemChest"));
Require("S1 campaigns scale the native per-fighter reward after the game computes battle experience",
    HooksS1("S1CampaignExperience", "BattleBase", "calc_exp")
    && Calls(s1Namespace + ".S1CampaignExperience.Postfix", "BattleBase+EXIT_WORK", "get_exp")
    && Calls(s1Namespace + ".S1CampaignExperience.Postfix", "SuikodenRandomizer.Core.Discovery.OpenWorldOptions", "ScaleBattleExperience"));
Require("Seven Seals binds difficulty and graduated XP to the campaign, battle snapshot and reward hook",
    new[] { "Difficulty", "GraduatedExperience" }.All(key =>
        methodLiterals.Contains((s1Namespace + ".ToranOpenWorldConfiguration.Configure", key)) &&
        Calls(s1Namespace + ".ToranOpenWorldRulesBinding.Store", "SuikodenRandomizer.Core.Discovery.OpenWorldOptions", "get_" + key))
    && Calls(s1Namespace + ".ToranEncounterPlan.CampaignStrength", "SuikodenRandomizer.Core.Discovery.EncounterDifficulty", "ProfilePercent")
    && Calls(s1Namespace + ".S1CampaignExperience.Postfix", s1Namespace + ".ToranDiscoveryBattles", "ExperiencePartyLevel")
    && Calls(s1Namespace + ".S1CampaignExperience.Postfix", s1Namespace + ".S1CampaignExperience", "TryCeilings"));
Require("Seven Seals v11 uses the battle-entry party for endgame boss levels",
    Calls(s1Namespace + ".ToranOpenWorldRulesBinding.Store", "SuikodenRandomizer.Core.Discovery.OpenWorldOptions", "get_SevenSealsV11")
    && Calls(s1Namespace + ".ToranDiscoveryBattles.Ready", "SuikodenRandomizer.Core.Discovery.OpenWorldOptions", "get_ScalesEndgameBosses")
    && Calls(s1Namespace + ".ToranDiscoveryBattles.Ready", s1Namespace + ".ToranDiscoveryBattles", "PartyLevel")
    && Calls(s1Namespace + ".ToranEncounterPlan.CampaignStrength", s1Namespace + ".ToranEncounterPlan", "EndgameBoss"));
Require("Seven Seals v12 allows the full endgame boss HP roll after baseline scaling",
    Calls(s1Namespace + ".ToranOpenWorldRulesBinding.Store", "SuikodenRandomizer.Core.Discovery.OpenWorldOptions", "get_SevenSealsV12")
    && Calls(s1Namespace + ".ToranEncounterPlan.CampaignStrength", "SuikodenRandomizer.Core.Discovery.OpenWorldOptions", "get_SevenSealsV12")
    && Calls(s1Namespace + ".ToranEncounterPlan.CampaignStrength", "SuikodenRandomizer.Core.Discovery.EncounterDifficulty", "EndgameBossHpLimit"));
Require("Open World loads and saves the same campaign's party record and rules alongside its native snapshot",
    Calls(s1Namespace + ".AvatarRuntime.SaveSurvey", s1Namespace + ".ToranOpenWorldRulesBinding", "Store")
    && Calls(s1Namespace + ".AvatarRuntime.RestoreSurvey", s1Namespace + ".ToranOpenWorldRulesBinding", "Load")
    && Calls(s1Namespace + ".AvatarRuntime.SaveSurvey", s1Namespace + ".ToranOpenParty", "Save")
    && Calls(s1Namespace + ".AvatarRuntime.RestoreSurvey", s1Namespace + ".ToranOpenParty", "Restore"));
var discoveryFilter = methodLiterals.FirstOrDefault(m => m.Value == "ToranDiscovery"
    && m.Caller.StartsWith(bootstrap, StringComparison.Ordinal)
    && discoveryProfileReaders.Contains(m.Caller)).Caller;
Require("Discovery field hooks match the private engine filter and native draw, movement and cleanup methods",
    discoveryFilter is not null && Calls(discoveryFilter, "System.String", "StartsWith")
    && HooksDiscoveryField("FlightTickPatch", "fieldMain") && HooksDiscoveryField("FlightMovePatch", "field_atari_chk2")
    && HooksDiscoveryField("FlightAlignmentPatch", "DispFieldBG")
    && HooksDiscoveryField("ParkedHullPatch", "_fdraw") && HooksDiscoveryField("ParkedHullExitPatch", "field_exit")
    && HooksDiscoveryField("MinimapExitPatch", "DestroySmap"));
const string flightMap = s1Namespace + ".ToranFlightMinimap";
Require("Flight minimap drops its generated textures on landing and chart teardown",
    Calls(flightMap + ".Update", flightMap, "ReleaseOverlay") && Calls(flightMap + ".Clear", flightMap, "ReleaseOverlay")
    && Calls(flightMap + ".ReleaseOverlay", "UnityEngine.Object", "Destroy")
    && Calls(flightMap + ".Draw", flightMap, "MakePin") && Calls(flightMap + ".Draw", flightMap, "MakeBorderInk"));
const string aircraft = s1Namespace + ".ToranDiscoveryAirship";
const string terrain = s1Namespace + ".ToranFlightTerrain";
const string handoff = s1Namespace + ".ToranFlightHandoff";
const string ground = s1Namespace + ".ToranAirshipGround";
Require("the native field draw hook renews the parked hull on its terrain anchor and draws the flying shadow",
    Calls(aircraft + ".DrawParked", "UnityEngine.Transform", "SetParent")
    && Calls(aircraft + ".DrawParked", "OPDSprite", "SetDraw")
    && Calls(s1Namespace + ".ToranDiscoveryParkedHullPatch.Postfix", aircraft, "DrawParked")
    && Calls(s1Namespace + ".ToranDiscoveryParkedHullPatch.Postfix", aircraft, "DrawShadow")
    && Calls(aircraft + ".DrawShadow", s1Namespace + ".ToranAirshipShadow", "Draw"));
Require("flight can prepare and install an HD chart inside the active field",
    Calls(aircraft + ".FlightMove", terrain, "Anticipate") && Calls(aircraft + ".FieldTick", terrain, "TryEnter")
    && Calls(terrain + ".TryEnter", handoff, "TrySwitch")
    && Calls(handoff + ".TrySwitch", s1Namespace + ".ToranFlightBackground", "Take")
    && Calls(handoff + ".TrySwitch", "Fmain_c", "DispFieldBG")
    && !calls.Any(c => (c.Caller == terrain + ".TryEnter" || c.Caller == handoff + ".TrySwitch")
        && c.Name is "field_exit" or "NextGameStep"));
Require("HD chart handoffs retain the previous manager and alignment for rollback",
    Calls(handoff + ".TrySwitch", s1Namespace + ".ToranFlightAlignment", "CaptureRollback")
    && Calls(handoff + ".TrySwitch", "FieldBGManager", "set_m_instance")
    && Calls(handoff + ".TrySwitch", "Fmain_c", "ElfVillageHouKaiCheck")
    && calls.Count(c => c.Caller == handoff + ".TrySwitch" && c.Name == "Retire") == 2);
Require("flight reads border input before native field movement and aligns the destination terrain",
    Calls(aircraft + ".FieldTick", aircraft, "ReadBoundaryInput")
    && Calls(handoff + ".TrySwitch", s1Namespace + ".ToranFlightAlignment", "Enter"));
const string worldView = s1Namespace + ".ToranWorldRenderer";
Require("HD airship advances in world coordinates and requests native terrain only at touchdown",
    Calls(aircraft + ".TakeOff", aircraft, "BeginWorld")
    && Calls(aircraft + ".FieldTick", aircraft, "PilotWorld")
    && Calls(aircraft + ".PilotWorld", s1Namespace + ".ToranWorldMotion", "Advance")
    && Calls(aircraft + ".PilotWorld", s1Namespace + ".ToranFlightWorld", "TryLanding")
    && Calls(aircraft + ".PilotWorld", terrain, "TryEnter")
    && Calls(aircraft + ".PilotWorld", aircraft, "Land")
    && !Calls(aircraft + ".PilotWorld", terrain, "TryRecenter"));
Require("the active overlay updates the installed artwork and repaints the moving world and ship",
    Calls(unifiedNamespace + ".UnifiedOverlay.Update", worldView, "Update")
    && Calls(unifiedNamespace + ".UnifiedOverlay.OnGUI", aircraft, "DrawWorld")
    && Calls(aircraft + ".DrawWorld", worldView, "Draw")
    && Calls(worldView + ".Update", s1Namespace + ".ToranWorldArt", "Request")
    && Calls(worldView + ".Draw", s1Namespace + ".ToranWorldHull", "DrawRegion")
    && Calls(worldView + ".Draw", s1Namespace + ".ToranWorldHull", "Draw"));
const string worldArt = s1Namespace + ".ToranWorldArt";
Require("HD texture capture uses native RGBA readback and releases the temporary target",
    Calls(worldArt + ".Read", "UnityEngine.Texture2D", "ReadPixels")
    && Calls(worldArt + ".Read", "UnityEngine.Texture2D", "GetRawImageDataSize")
    && Calls(worldArt + ".Read", "UnityEngine.Texture2D", "GetWritableImageData")
    && Calls(worldArt + ".Read", "UnityEngine.RenderTexture", "ReleaseTemporary")
    && !calls.Any(c => c.Caller.StartsWith(worldArt, StringComparison.Ordinal)
        && c.Owner == "UnityEngine.Rendering.AsyncGPUReadback"));
Require("flight avoids reconstructed draw wrappers with incompatible IL2CPP texture arguments",
    calls.Any(c => c.Caller.StartsWith(s1Namespace + ".ToranWorldHull.", StringComparison.Ordinal)
        && c.Owner == "UnityEngine.GUI" && c.Name == "DrawTexture")
    && !calls.Any(c => c.Caller.StartsWith(s1Namespace + ".ToranWorld", StringComparison.Ordinal)
        && ((c.Owner == "UnityEngine.GUI" && c.Name == "DrawTextureWithTexCoords")
            || (c.Owner == "UnityEngine.Graphics" && c.Name == "DrawTexture"))));
Require("HD flight preloads detailed overlaps and aligns scenery during flight and descent",
    Calls(aircraft + ".FieldTick", terrain, "TryRecenter")
    && Calls(terrain + ".TryRecenter", s1Namespace + ".ToranFlightScenery", "TryOverlap")
    && Calls(terrain + ".Anticipate", s1Namespace + ".ToranFlightScenery", "LookAhead")
    && Calls(aircraft + ".DrawShadow", s1Namespace + ".ToranFlightAlignment", "Update")
    && Calls(aircraft + ".Land", s1Namespace + ".ToranFlightAlignment", "Descend")
    && Calls(aircraft + ".CancelLanding", s1Namespace + ".ToranFlightAlignment", "CancelDescent"));
Require("touchdown prepares the destination encounter scene inside the current field",
    Calls(aircraft + ".Land", s1Namespace + ".ToranLandingBattle", "PrepareForLanding")
    && !calls.Any(c => c.Caller == aircraft + ".Land" && c.Name is "field_exit" or "NextGameStep"));
Require("the flying shadow follows the terrain and the pilot control checks the landing tile",
    Calls(s1Namespace + ".ToranAirshipShadow.Draw", s1Namespace + ".ToranAirshipSurface", "InFrontOfGround")
    && !types.ContainsKey(s1Namespace + ".ToranLandingMarkers")
    && Calls(aircraft + ".FieldTick", ground, "TryTarget"));
const string pilotInput = s1Namespace + ".ToranAirshipInput";
Require("the field checks island moorings before transferring from the fishing boat to the parked airship",
    Calls(aircraft + ".FieldTick", aircraft, "TryBoardingTile")
    && Calls(aircraft + ".TryBoardingTile", s1Namespace + ".ToranIslandMoorings", "TryBoard")
    && Calls(aircraft + ".FieldTick", aircraft, "TakeOff"));
Require("boarding and landing read the remapped controller and keyboard edges",
    calls.Any(c => c.Caller == pilotInput + ".SamplePress" && c.Name == "get_GamePadBase")
    && calls.Any(c => c.Caller == pilotInput + ".SamplePress" && c.Name == "get_KeybordBase")
    && calls.Count(c => c.Caller == pilotInput + ".SamplePress" && c.Name == "get_Square") == 2
    && Calls(pilotInput + ".SamplePress", "UnityEngine.InputSystem.InputAction", "WasPressedThisFrame"));
Require("the render loop and field sample the same single-use airship press",
    Calls("SuikodenRandomizer.Unified.UnifiedOverlay.Update", pilotInput, "Update")
    && Calls(pilotInput + ".Update", pilotInput, "SamplePress")
    && Calls(pilotInput + ".TakePress", pilotInput, "SamplePress")
    && Calls(aircraft + ".FieldTick", pilotInput, "SetContext")
    && Calls(aircraft + ".FieldTick", pilotInput, "TakePress"));
var dialogueGroups = new Dictionary<string, string[]>
{
    ["GSD1"] = new[] { "DialogueS1EventMessagePatch", "DialogueS1EventMessage2Patch", "DialogueS1BacklogPatch",
        "DialogueS1NamePatch", "DialogueS1NameTextIdPatch", "DialogueS1LoadBarrierPatch", "DialogueS1SaveBarrierPatch" },
    ["GSD2"] = new[] { "DialogueS2WindowStepPatch", "DialogueS2BacklogPatch", "DialogueS2NamePatch", "DialogueS2NameIdPatch" },
    ["Shared"] = new[] { "DialogueRawTextPatch" }
};
var expectedDialoguePatches = dialogueGroups.Values.SelectMany(names => names)
    .Select(name => unifiedNamespace + "." + name).ToHashSet(StringComparer.Ordinal);
var expectedSaveMenuPatches = new[] { unifiedNamespace + ".SaveSeedMenuInitPatch", unifiedNamespace + ".SaveSeedMenuRowPatch" };
var expectedEquipmentPatches = new[] { "S1EquipmentMenuLocks", "S1RuneMenuLocks", "S1RuneRemovalLock", "S2EquipmentMenuLocks",
    "S1Wearability", "S1ShieldSlots", "S1OrbEligibility", "S2ArmorSlots", "S2Wearability", "S2OrbEligibility",
    "S2RuneAffinity", "S1ShopEquipmentPicker", "S1ShopEquipmentReset" }
    .Select(name => unifiedNamespace + "." + name);
var expectedRunePatches = new[] { "S1BattleStoryMenu", "S1BattleStoryMagic", "S1BattleStoryReset",
    "S1BattleStoryCommands", "S1RuneMasterParty", "S1PassiveEffects", "S1PassiveEffects+Speed",
    "S1RuneMaster+Preview", "S1RuneMaster+Attach", "S1RuneMaster+RemovalChoice", "S1RuneMaster+Remove",
    "S2RuneMaster+Shop", "S2RuneMaster+Payment", "S2RuneMaster+Lock", "S2RuneMaster+Compatibility", "S2BattleStoryRune+Prepare",
    "S2BattleStoryRune+Commands", "S2BattleStoryRune+Menu", "S2BattleStoryRune+Clear",
    "S2BattleStoryRune+Panic", "S2BattleStoryRune+Targeting", "S2BattleStoryRune+Resolve",
    "S1FieldStoryRune", "S1FieldStoryRune+Rows", "S2FieldStoryRune", "S2FieldStoryRune+Rows",
    "S1RuneStatus", "S2RuneStatus", "S2RuneStatusClear" }
    .Select(name => unifiedNamespace + "." + name).ToHashSet(StringComparer.Ordinal);
var expectedUnifiedPatches = expectedDialoguePatches.Concat(expectedSaveMenuPatches).Concat(expectedEquipmentPatches)
    .Concat(expectedRunePatches).Append(unifiedNamespace + ".BattleEnemyDisplay").ToHashSet(StringComparer.Ordinal);
const string enemyList = unifiedNamespace + ".BattleEnemyDisplay";
Require("battle list uses the shared native monster cell and both tier resolvers",
    Calls(bootstrap + ".Load", bootstrap, "InstallEnemyDisplay") &&
    Hooks(unifiedNamespace, "ShareUI", "BattleEnemyDisplay", "ShareUI.Battle.UIBattleMain", "SetMonsterWindowMonsterNameColor") &&
    Calls(unifiedNamespace + ".UnifiedOverlay.Update", enemyList, "Refresh") &&
    Calls(unifiedNamespace + ".UnifiedOverlay.OnDestroy", enemyList, "Clear") &&
    Calls(enemyList + ".First", "PM_DATA", "get_hp") && Calls(enemyList + ".First", "PM_DATA", "get_max_hp") &&
    Calls(enemyList + ".Second", "PM_DATA", "get_hp") && Calls(enemyList + ".Second", "PM_DATA", "get_max_hp") &&
    Calls(enemyList + ".First", s1Namespace + ".ToranDiscoveryBattles", "TierFor") &&
    Calls(enemyList + ".Second", s2Namespace + ".Gsd2StoryEncounters", "RewardTier") &&
    Calls(s1Namespace + ".ToranDiscoveryBattles.DrawEnemyColors", s1Namespace + ".ToranDiscoveryBattles", "Highlight") &&
    Calls(s2Namespace + ".Gsd2StoryEncounters.Draw", s1Namespace + ".ToranDiscoveryBattles", "Highlight"));
string PatchNamespace(string name) => md.GetString(types[name.Split('+')[0]].Namespace);
Require("only allowed dialogue, save menu, battle list, story rune and equipment patches in the unified namespace",
    expectedUnifiedPatches.SetEquals(patches.Where(name => PatchNamespace(name) == unifiedNamespace)));
const string slots = unifiedNamespace + ".StoryRuneSlots";
Require("both rune menus use native selection without overlay input or drawing",
    Calls(bootstrap + ".Load", slots, "Install") && Calls(unifiedNamespace + ".UnifiedOverlay.Update", slots, "Update")
    && !Calls(unifiedNamespace + ".UnifiedOverlay.OnGUI", slots, "Draw")
    && Hooks(unifiedNamespace, "GSD1", "S1RuneMasterParty", "Fmain_c", "monsho_party_chk")
    && Calls(slots + ".Install", unifiedNamespace + ".S1RuneMaster", "get_Patches")
    && Calls(slots + ".Install", unifiedNamespace + ".S2RuneMaster", "get_Patches")
    && Hooks(unifiedNamespace, "GSD1", "S1BattleStoryCommands", "BattleBase", "make_command_data")
    && Hooks(unifiedNamespace, "GSD2", "S2BattleStoryRune+Prepare", "BattleManager", "make_command_data")
    && Hooks(unifiedNamespace, "GSD1", "S1BattleStoryMenu", "BattleBase", "command01")
    && Hooks(unifiedNamespace, "GSD2", "S2BattleStoryRune+Commands", "BattleManager", "command01")
    && Hooks(unifiedNamespace, "GSD2", "S2BattleStoryRune+Targeting", "BattleManager", "make_magic_mokuhyo_data")
    && Hooks(unifiedNamespace, "GSD2", "S2BattleStoryRune+Resolve", "BattlePlayerCharacter", "PlayerCalcMagic"));
Require("rune hooks do not require a separate keyboard or GUI", !calls.Any(c =>
    (c.Caller.StartsWith(slots + ".", StringComparison.Ordinal) ||
     c.Caller.StartsWith(unifiedNamespace + ".S1BattleStory", StringComparison.Ordinal) ||
     c.Caller.StartsWith(unifiedNamespace + ".S1FieldStoryRune", StringComparison.Ordinal) ||
     c.Caller.StartsWith(unifiedNamespace + ".S2FieldStoryRune", StringComparison.Ordinal) ||
     c.Caller.StartsWith(unifiedNamespace + ".S2BattleStory", StringComparison.Ordinal) ||
     c.Caller.StartsWith(unifiedNamespace + ".S1RuneMaster", StringComparison.Ordinal) ||
     c.Caller.StartsWith(unifiedNamespace + ".S2RuneMaster", StringComparison.Ordinal)) &&
    (c.Owner == "UnityEngine.GUI" || c.Owner.StartsWith("UnityEngine.InputSystem.", StringComparison.Ordinal))));
const string fieldRune = unifiedNamespace + ".S1FieldStoryRune";
Require("S1 field runes use native menu rows and leave equipment, healing and charge spending to the game",
    Hooks(unifiedNamespace, "GSD1", "S1FieldStoryRune+Rows", "G_cmd_c", "make_monsyo_window") &&
    Calls(slots + ".Update", fieldRune, "Reset") && Calls(fieldRune + ".Prefix", slots, "Field") &&
    Calls(fieldRune + ".Draw", "ShareUI.Menu.UIMainEmblemMenu", "SetEmblemList") &&
    Calls(fieldRune + ".Restore", "PLAYER_MONSYO", "set_monsyo_id") &&
    !calls.Any(c => c.Caller.StartsWith(fieldRune, StringComparison.Ordinal) &&
        (c.Name is "TryChange" or "set_magic_point" or "set_hp" or "set_monsyo_data" or "set_EquippedRune" ||
        c.Owner.StartsWith("System.IO.", StringComparison.Ordinal))));
const string fieldRune2 = unifiedNamespace + ".S2FieldStoryRune";
Require("S2 field runes use the native cursor and leave healing, charges and saves to the game",
    Hooks(unifiedNamespace, "GSD2", "S2FieldStoryRune+Rows", "fcommand", "FCSetAllMonsyo") &&
    Calls(slots + ".Update", fieldRune2, "Reset") && Calls(fieldRune2 + ".Prefix", slots, "Field") &&
    Calls(fieldRune2 + ".Refresh", "fcommand", "FCSetMonsyoCursorHD") &&
    Calls(fieldRune2 + ".Refresh", "fcommand", "IsEmblemInMagic") &&
    Calls(fieldRune2 + ".Restore", fieldRune2 + "+View", "Close") &&
    !calls.Any(c => c.Caller.StartsWith(fieldRune2, StringComparison.Ordinal) &&
        (c.Name is "TryChange" or "set_mp" or "set_now_hp" or "set_hp" or "G2_chara_hp" or "G2_chara_mp" or "set_EquippedRune" ||
        c.Owner.StartsWith("System.IO.", StringComparison.Ordinal))));
Require("HD status shows equipped runes without changing equipment, inventory or saves",
    Hooks(unifiedNamespace, "GSD1", "S1RuneStatus", "UICharacterStatusExtension", "SetCharacterStatus") &&
    Hooks(unifiedNamespace, "GSD2", "S2RuneStatus", "UICharacterStatusExtension", "SetCharacterStatus") &&
    Hooks(unifiedNamespace, "GSD2", "S2RuneStatusClear", "UICharacterStatusExtension", "SetNonCombatCharacterStatus") &&
    Calls(slots + ".Update", unifiedNamespace + ".StoryRuneStatusLayout", "Reset") &&
    Calls(unifiedNamespace + ".StoryRuneStatus.Ordinary", slots, "Field") &&
    !calls.Any(c => (c.Caller.StartsWith(unifiedNamespace + ".StoryRuneStatus", StringComparison.Ordinal) ||
        c.Caller.StartsWith(unifiedNamespace + ".S1RuneStatus", StringComparison.Ordinal) ||
        c.Caller.StartsWith(unifiedNamespace + ".S2RuneStatus", StringComparison.Ordinal)) &&
        (c.Name is "TryChange" or "set_mon_eqp" or "set_monsyo_id" or "set_monsyo_data" or "set_EquippedRune" ||
        c.Owner == "UnityEngine.GUI" || c.Owner.StartsWith("System.IO.", StringComparison.Ordinal))));
Require("Rune Masters own the new slot and battles no longer depend on an inventory address",
    Hooks(unifiedNamespace, "GSD1", "S1RuneMaster+Attach", "h_monsyo_c", "monsyo_tsukeru03") &&
    Hooks(unifiedNamespace, "GSD1", "S1RuneMaster+RemovalChoice", "h_monsyo_c", "monsyo_hazusu01") &&
    Hooks(unifiedNamespace, "GSD1", "S1RuneMaster+Remove", "h_monsyo_c", "monsyo_hazusu02") &&
    Hooks(unifiedNamespace, "GSD2", "S2RuneMaster+Lock", "G2_SYS", "G2_eqp_chk") &&
    Hooks(unifiedNamespace, "GSD2", "S2RuneMaster+Compatibility", "G2_SYS", "G2_embl_seigen") &&
    Calls(slots + ".Read", unifiedNamespace + ".StoryRuneSelection", "BattleRune") &&
    !calls.Any(c => c.Caller == slots + ".Read" && c.Owner == unifiedNamespace + ".OrbInventory" && c.Name != "HasStoryRune") &&
    !types.ContainsKey(unifiedNamespace + ".StoryRuneMenu"));
const string combatNamespace = s2Namespace + ".Combat";
var combatTargets = new (string Patch, string Owner, string Method)[]
{
    ("Start", "BattleManager", "BattleCharaInit"),
    ("Round", "BattleManager", "BattleMakeInitialize"),
    ("Win", "BattleManager", "WinEnd"),
    ("Nonwin", "BattleManager", "NotWinEnd"),
    ("Store", "BattleManager", "StorePlayerData"),
    ("Free", "BattleManager", "BattleFree"),
    ("Destroy", "BattleChapter", "OnDestroy"),
    ("EnemyRoll", "BattleMonsterCharacter", "CalcMonsterDamage"),
    ("Counter", "BattleMonsterCharacter", "CalcMonsterHangekiDamage"),
    ("PlayerRoll", "BattlePlayerCharacter", "CalcPlayerDamage"),
    ("Spell", "BattlePlayerCharacter", "PlayerCalcMagicDamage"),
    ("Backfire", "BattlePlayerCharacter", "PlayerCalcBouhatuDamage"),
    ("Special", "BattlePlayerCharacter", "PlayerCalcSpcDamage"),
    ("Combined", "BattlePlayerCharacter", "PlayerClacCombMagicDamage"),
    ("EnemyCritical", "BattleMonsterCharacter", "MonsterCriticalCheck"),
    ("PlayerCritical", "BattlePlayerCharacter", "PlayerCriticalCheck"),
    ("Affinity", "BattlePlayerCharacter", "CalcMagicDamageAtrbHosei"),
    ("EnemyCheck", "BattleMonsterCharacter", "MonsterHitCheck"),
    ("PlayerCheck", "BattlePlayerCharacter", "PlayerHitCheck"),
    ("Playback", "PM_DATA", "ReactionDataSetChara"),
    ("XpNative", "BattleManager", "calc_exp"),
    ("XpFinal", "BattleManager", "calc_exp"),
    ("LootNative", "BattleManager", "get_monster_okane"),
    ("LootFinal", "BattleManager", "get_monster_okane"),
    ("Hit", "PM_DATA", "DamageSetReActionData"),
    ("Heal", "PM_DATA", "RecoverSetReActionData"),
    ("Death", "PM_DATA", "DeadSetReactionData"),
    ("RewardsComplete", "BattleManager", "battle_exit99"),
    ("Popup", "BATTLE_CHARA", "BattleDamageDisp"),
};
var expectedCombatPatches = combatTargets.Select(t => combatNamespace + ".S2CombatHooks+" + t.Patch)
    .ToHashSet(StringComparer.Ordinal);
Require("S2 combat observers have their own installer and exact GSD2 targets",
    Calls(bootstrap + ".Load", bootstrap, "InstallSecondCombatLog") &&
    Calls(bootstrap + ".InstallSecondCombatLog", bootstrap, "ApplyPatches") &&
    expectedCombatPatches.SetEquals(patches.Where(name => PatchNamespace(name) == combatNamespace)) &&
    combatTargets.All(t => Hooks(combatNamespace, "GSD2", "S2CombatHooks+" + t.Patch, t.Owner, t.Method)));
Require("S2 combat observation never calls native setters, rolls, state or reward writers",
    !calls.Any(c => c.Caller.StartsWith(combatNamespace + ".", StringComparison.Ordinal) &&
        (c.Name is "get_rand" or "get_rand_maxlimit" or "CalcMonsterDamage" or "CalcPlayerDamage" or
            "PlayerCalcMagicDamage" or "PlayerCalcBouhatuDamage" or "PlayerCalcSpcDamage" or "PlayerClacCombMagicDamage" or
            "MonsterCriticalCheck" or "PlayerCriticalCheck" or "MonsterHitCheck" or "PlayerHitCheck" or
            "CalcMonsterHangekiDamage" or "CalcMagicDamageAtrbHosei" or "StorePlayerData" or "calc_exp" or
            "DamageSetReActionData" or "RecoverSetReActionData" or "DeadSetReactionData" or "set_Item" ||
         c.Owner == "BattleManager" && c.Name == "get_monster_okane" ||
         c.Name.StartsWith("set_", StringComparison.Ordinal) && !c.Owner.StartsWith(combatNamespace, StringComparison.Ordinal))));
Require("declarative patches stay in exact engine namespaces or the unified and combat allowlists", patches.All(name =>
    PatchNamespace(name) == s1Namespace || PatchNamespace(name) == s2Namespace ||
    expectedUnifiedPatches.Contains(name) || expectedCombatPatches.Contains(name)));
// No live-qualified cross-actor attack callbacks remain. Assert the actual
// combined host has neither the Harmony detour nor any native callback reference
// (including delegate creation) or call into the historical candidate planner.
var unqualifiedAttackMethods = new HashSet<string>(StringComparer.Ordinal)
{
    "mf_ain_func", "gig_func", "mf_sni_func", "mf_doz_doragon_func", "sor_func", "unz_func", "coc_func", "sos_func"
};
Require("unqualified Seven Seals attack callback detours and calls absent from combined host",
    !types.ContainsKey(s1Namespace + ".S1ElementalAttackPatch") &&
    !md.MemberReferences.Any(h => unqualifiedAttackMethods.Contains(md.GetString(md.GetMemberReference(h).Name))) &&
    !types[s1Namespace + ".ToranEncounterPlan"].GetMethods().Any(h => md.GetString(md.GetMethodDefinition(h).Name) is "Mix" or "NativeAttack"));
Require("both engine patch sets included", patches.Any(name => PatchNamespace(name) == s1Namespace) && patches.Any(name => PatchNamespace(name) == s2Namespace));
Require("ownership checks compiled into both engines", calls.Count(c => c.Name == "get_OwnsExecution") >= 2);
Require("suspension calls compiled into host", calls.Count(c => c.Caller == "SuikodenRandomizer.Unified.UnifiedPlugin.Observe" && c.Name == "SuspendExecution") == 2);
Require("ownership does not depend on Unity's active battle scene", !calls.Any(c => c.Caller == "SuikodenRandomizer.Unified.UnifiedPlugin.Observe" && c.Name == "GetActiveScene"));
Require("host uses native game selection and both loaded roots", calls.Count(c => c.Caller == "SuikodenRandomizer.Unified.UnifiedPlugin.Observe" && c.Name == "get_mode") == 1
    && calls.Count(c => c.Caller == "SuikodenRandomizer.Unified.UnifiedPlugin.Observe" && c.Name == "GetSceneByName") == 2
    && calls.Count(c => c.Caller == "SuikodenRandomizer.Unified.UnifiedPlugin.Observe" && c.Name == "IsValid") == 2
    && calls.Count(c => c.Caller == "SuikodenRandomizer.Unified.UnifiedPlugin.Observe" && c.Name == "get_isLoaded") == 2
    && calls.Any(c => c.Caller == "SuikodenRandomizer.Unified.UnifiedPlugin.Observe" && c.Name == "ObserveGameContext"));

var report = new
{
    schemaVersion = 2,
    status = "passed",
    checks,
    checksPassed = checks.Count,
    assemblySha256 = Sha256(File.ReadAllBytes(args[0])),
    assemblyVersion = assemblyVersion.ToString(),
    pluginClasses = plugins,
    patchClassCounts = patches.GroupBy(name => PatchNamespace(name) == s1Namespace ? "GSD1"
        : PatchNamespace(name) == s2Namespace ? "GSD2" : expectedCombatPatches.Contains(name) ? "S2Combat"
        : expectedDialoguePatches.Contains(name) ? "Dialogue"
        : expectedSaveMenuPatches.Contains(name) ? "SaveMenu" : expectedRunePatches.Contains(name) ? "StoryRune" : "Equipment")
        .ToDictionary(g => g.Key, g => g.Count()),
    dialoguePatchClassCounts = dialogueGroups.ToDictionary(group => group.Key, group => group.Value.Length),
    embeddedDialogueCatalogs = resourceReport,
    targetCodeExecuted = false,
    scope = "Read-only PE metadata/CIL audit; no game/native assemblies loaded as executable code."
};
File.WriteAllText(args[1], JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
Console.WriteLine(checks.Count + "/" + checks.Count + " combined-host PE checks passed; target code was not executed.");
