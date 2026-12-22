#:property PublishAot=false
using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;

// Inspect the package bytes without running the game, BepInEx or any plugin code.
if (args.Length > 1)
    throw new ArgumentException("Expected an optional runtime commit.");
using var image = new MemoryStream();
using (var input = Console.OpenStandardInput()) input.CopyTo(image);
image.Position = 0;
using var pe = new PEReader(image);
var metadata = pe.GetMetadataReader();
var assembly = metadata.GetAssemblyDefinition();
if (metadata.GetString(assembly.Name) != "ShuffleAnimations" || assembly.Version != new Version(0, 4, 2, 0))
    throw new InvalidDataException("Expected the Shuffle Animations 0.4.2 assembly.");

BlobReader Attribute(CustomAttributeHandleCollection attributes, string ns, string name)
{
    var match = attributes.Select(metadata.GetCustomAttribute).Single(a =>
    {
        if (a.Constructor.Kind != HandleKind.MemberReference) return false;
        var parent = metadata.GetMemberReference((MemberReferenceHandle)a.Constructor).Parent;
        if (parent.Kind != HandleKind.TypeReference) return false;
        var type = metadata.GetTypeReference((TypeReferenceHandle)parent);
        return metadata.GetString(type.Namespace) == ns && metadata.GetString(type.Name) == name;
    });
    var value = metadata.GetBlobReader(match.Value);
    if (value.ReadUInt16() != 1) throw new InvalidDataException("Invalid " + name);
    return value;
}

var plugin = metadata.TypeDefinitions.Select(metadata.GetTypeDefinition).Single(t =>
    metadata.GetString(t.Namespace) == "StarsOfDestiny.ShuffleAnimations" && metadata.GetString(t.Name) == "Plugin");
var registration = Attribute(plugin.GetCustomAttributes(), "BepInEx", "BepInPlugin");
// Retain the original ID so BepInEx and Setup recognize existing installations.
if (registration.ReadSerializedString() != "stars.private.shuffleanimations" ||
    registration.ReadSerializedString() != "Shuffle Animations" || registration.ReadSerializedString() != "0.4.2")
    throw new InvalidDataException("Unexpected animation plugin identity.");
if (args.Length == 1)
{
    var version = Attribute(assembly.GetCustomAttributes(), "System.Reflection", "AssemblyInformationalVersionAttribute");
    if (version.ReadSerializedString() != "0.4.2+" + args[0])
        throw new InvalidDataException("Shuffle Animations must come from the reviewed runtime commit.");
}

// Pin the 149 lead files and the three atlas files independently of build paths and commit.
var directory = pe.PEHeaders.CorHeader!.ResourcesDirectory;
var block = pe.GetSectionData(directory.RelativeVirtualAddress);
var files = metadata.ManifestResources.Select(metadata.GetManifestResource)
    .ToDictionary(r => metadata.GetString(r.Name), StringComparer.Ordinal);
if (files.Count != 152) throw new InvalidDataException("Incomplete or unexpected animation resources.");
var inventory = new StringBuilder();
foreach (var name in files.Keys.Order(StringComparer.Ordinal))
{
    var resource = files[name];
    if (!resource.Implementation.IsNil) throw new InvalidDataException("Linked animation resource: " + name);
    int offset = checked((int)resource.Offset);
    int length = block.GetReader(offset, sizeof(int)).ReadInt32();
    int start = checked(offset + sizeof(int));
    if (length <= 0 || length > directory.Size - start)
        throw new InvalidDataException("Invalid animation resource: " + name);
    var hash = SHA256.HashData(block.GetContent(start, length).AsSpan());
    inventory.Append(name).Append(' ').Append(Convert.ToHexStringLower(hash)).Append('\n');
}
var fingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(inventory.ToString())));
if (fingerprint != "48f3196aaa55d44a41f7c9a2721420baf0089f78c2cfe43b623730a4c6d8a924")
    throw new InvalidDataException("Embedded artwork differs from the reviewed Shuffle Animations 0.4.2 atlas.");
