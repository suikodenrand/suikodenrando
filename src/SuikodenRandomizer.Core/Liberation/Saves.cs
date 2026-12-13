#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace StarsOfDestiny.Liberation
{
    public sealed partial class Session
    {
        // Every entry is a committed objective index in the bound table. No editable item
        // amounts or independent key flags are accepted from the save.
        private const uint Format = 0x0142494C; // LIB + schema 1
        // Keep the original ledger byte-identical for non-tactical saves.
        // The checksum covers the variant. There is no extra campaign step or shuffled slot.
        private const uint PannuOpen = 0x0242494C;
        private const uint PannuWon = 0x0342494C;
        private const int DigestSize = 32;
        private const int BaseSize = 4 + DigestSize + 2 + DigestSize;

        private static byte[] Hash(byte[] bytes, int count)
        {
            using (var sha = SHA256.Create()) return sha.ComputeHash(bytes, 0, count);
        }

        private static void WriteGroups(BinaryWriter w, string[][] groups)
        {
            w.Write(groups.Length);
            foreach (string[] group in groups)
            {
                w.Write(group.Length);
                foreach (string token in group) w.Write(token);
            }
        }

        private byte[] Binding(string slot, string revision)
        {
            if (string.IsNullOrWhiteSpace(slot) || string.IsNullOrWhiteSpace(revision))
                throw new ArgumentException("Supply the native slot and a stable revision of that save.");
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms, new UTF8Encoding(false, true), true))
            {
                w.Write(Mode); w.Write(Format); w.Write(CampaignId); w.Write(slot); w.Write(revision);
                w.Write(Data.Seed); w.Write(Data.Start); w.Write(Data.Flight); w.Write(Data.Fingerprint);
                WriteGroups(w, new[] { Data.InitialSteps, Data.InitialKeys });
                w.Write(Data.Steps.Length);
                foreach (Objective n in Data.Steps)
                {
                    w.Write(n.Id); w.Write(n.Kind); w.Write(n.Optional); WriteGroups(w, n.Groups);
                    w.Write(Data.Placements.TryGetValue(n.Id, out string key) ? key : "");
                }
                w.Write(Data.Doors.Length);
                foreach (Gate g in Data.Doors) { w.Write(g.Id); WriteGroups(w, g.Groups); }
                w.Write(Data.Locations.Length);
                foreach (Chest c in Data.Locations)
                {
                    w.Write(c.ObjectiveId); w.Write(c.AssetName); w.Write(c.MapIndex);
                    w.Write(c.EventIndex); w.Write(c.ItemId); w.Write(c.CommandSha256);
                }
                w.Flush();
                return Hash(ms.GetBuffer(), checked((int)ms.Length));
            }
        }

        // Serialize alongside the exact native revision. Save refuses an in-flight operation
        // so a chest can never land halfway between the ordinary reward and the campaign key.
        public byte[] Save(string slot, string revision)
        {
            if (Pending) throw new InvalidOperationException("Finish or cancel the pending interaction before saving.");
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(!PannuEnabled ? Format : PannuCleared ? PannuWon : PannuOpen); w.Write(Binding(slot, revision)); w.Write(checked((ushort)history.Count));
                foreach (string id in history)
                    w.Write(checked((ushort)Array.IndexOf(Data.Steps, Data.ById[id])));
                w.Flush();
                w.Write(Hash(ms.GetBuffer(), checked((int)ms.Length)));
                w.Flush();
                return ms.ToArray();
            }
        }

        // Validate in a temporary session. Failed restores leave all live state unchanged.
        // Checksums catch corruption and incorrect pairings. They do not authenticate a save.
        public void Restore(byte[] snapshot, string slot, string revision)
        {
            if (snapshot == null || snapshot.Length < BaseSize || snapshot.Length > BaseSize + 2 * Data.Steps.Length)
                throw new InvalidDataException("Invalid Liberation save length.");
            int payload = snapshot.Length - DigestSize;
            if (!Hash(snapshot, payload).SequenceEqual(snapshot.Skip(payload)))
                throw new InvalidDataException("Liberation save checksum mismatch.");
            var next = new Session(Data, CampaignId);
            using (var r = new BinaryReader(new MemoryStream(snapshot, false)))
            {
                uint variant = r.ReadUInt32();
                if (variant is not (Format or PannuOpen or PannuWon) || !r.ReadBytes(DigestSize).SequenceEqual(Binding(slot, revision)))
                    throw new InvalidDataException("Wrong campaign, rules, seed, settings, slot or save revision.");
                next.PannuEnabled = variant != Format;
                next.PannuCleared = variant == PannuWon;
                int count = r.ReadUInt16();
                if (snapshot.Length != BaseSize + 2 * count) throw new InvalidDataException("Wrong action count.");
                for (int i = 0; i < count; i++)
                {
                    int index = r.ReadUInt16();
                    if (index >= Data.Steps.Length || !next.Commit(Data.Steps[index].Id).Changed)
                        throw new InvalidDataException("Invalid or out-of-order objective in save.");
                }
            }
            if (next.PannuCleared && !next.Has("cannon")) throw new InvalidDataException("Pannu Yakuta precedes the dwarf chief.");
            PannuEnabled = next.PannuEnabled;
            PannuCleared = next.PannuCleared;
            flags = next.flags; history = next.history; CancelPending();
        }
    }
}
