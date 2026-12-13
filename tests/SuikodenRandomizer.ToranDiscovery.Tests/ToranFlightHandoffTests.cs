using System;
using SuikodenRandomizer.AvatarPlugin;
using UnityEngine;

namespace SuikodenRandomizer.AvatarPlugin
{
    internal static class ToranFlightBackground
    {
        internal static FieldBGManager? Staged;
        internal static int Requested = -1;
        internal static bool Begin(byte area, FIELD_DATA data) { Requested = area; return true; }
        internal static void Discard() { Requested = -1; Staged = null; }
        internal static bool FailedFor(int area) => false;
        internal static bool IsReadyFor(int area) => Requested == area && Staged != null;
        internal static FieldBGManager? Take(int area)
        {
            if (Staged is not { } manager) return null;
            Staged = null;
            return FieldBGManager.m_instance = manager;
        }

        internal static void Retire(FieldBGManager manager)
        {
            if (manager == FieldBGManager.m_instance || manager.Retired)
                throw new InvalidOperationException("Retired the active chart or retired the same lease twice.");
            manager.Retired = true;
        }
    }
}

internal static class ToranFlightHandoffTests
{
    private sealed class DrawFailure : Exception { }

    internal static void Run()
    {
        var saved = (OldSrcBase.game_work.party_data, FieldBGManager.m_instance, Time.realtimeSinceStartupAsDouble);
        var restore = ToranFlightAlignment.CaptureRollback();
        try
        {
            CheckTransfer(ToranFlightHandoff.Kind.Landing);
            CheckTransfer(ToranFlightHandoff.Kind.Border);
            CheckTransfer(ToranFlightHandoff.Kind.Overlap);
            CheckStreaming();
            CheckWorldLanding();
            CheckAlignment();
        }
        finally
        {
            (OldSrcBase.game_work.party_data, FieldBGManager.m_instance, Time.realtimeSinceStartupAsDouble) = saved;
            ToranFlightBackground.Staged = null;
            restore();
        }
        Console.WriteLine("HD draw and scenery failures recovered. Local, remote world, border and same-tile overlap retries passed.");
    }

    private static void CheckWorldLanding()
    {
        // Start near the Dragon Knights and land at the distant Dwarves'
        // village. The native fields share no local tiles or camera origins.
        var global = OldSrcBase.global_work;
        var host = ToranFlightTerrain.Host;
        try
        {
            OldSrcBase.global_work = new() { is_hd_mode = true };
            ToranFlightTerrain.Host = new();
            var party = OldSrcBase.game_work.party_data = new()
            {
                area_no = 5,
                vil_no = 4,
                map_no = 3,
                x = 33,
                y = 27,
                party_ido_syudan = 1
            };
            var field = new Fmain_c { map_offsetX = 64, map_offsetY = 38, field_apx = 1 };
            var work = field.f_work;
            var source = FieldBGManager.m_instance = work.bg_manager;
            var terrain = (work.fdata, work.field_index, work.map_info);
            var front = work.Fsrn.bg;
            var back = work.FsrnB.bg;
            (front.scrollx, front.scrolly, back.scrollx, back.scrolly) = (1024, 608, 1028, 606);
            (work.move_dir, work.mpad_flag, work.moveEnd_flag) = (3, 1, 1);
            const ToranFlightHandoff.Kind land = ToranFlightHandoff.Kind.WorldLanding;
            ToranFlightTerrain.Entry TryLand() => ToranFlightTerrain.TryEnter(field, 2, 126, 37, 7, land);
            void CheckSource()
            {
                Require(!source.Retired && work.bg_manager == source && FieldBGManager.m_instance == source &&
                    (work.fdata, work.field_index, work.map_info) == terrain &&
                    (party.area_no, party.vil_no, party.map_no, party.x, party.y, party.party_ido_syudan) == (5, 4, 3, 33, 27, 1) &&
                    (field.map_offsetX, field.map_offsetY, field.field_apx) == (64, 38, 1) &&
                    (front.scrollx, front.scrolly, back.scrollx, back.scrolly) == (1024, 608, 1028, 606) &&
                    (work.move_dir, work.move_counter, work.mpad_flag, work.moveEnd_flag) == (3, 0, 1, 1),
                    "Delayed or failed world landing changed the departure field.");
            }

            var staged = ToranFlightBackground.Staged = new();
            Require(!ToranFlightHandoff.TrySwitch(field, new(), 2, 126, 37, 7, ToranFlightHandoff.Kind.Landing) &&
                !ToranFlightHandoff.TrySwitch(field, new(), 2, 122, 26, 7, land) &&
                !ToranFlightHandoff.TrySwitch(field, new(), 9, 108, 100, 7, land) &&
                !ToranFlightHandoff.TrySwitch(field, new(), 2, 126, 37, 255, land) &&
                ToranFlightBackground.Staged == staged && !staged.Retired,
                "An ordinary landing jumped charts or an invalid world landing took the staged map.");
            ToranFlightBackground.Staged = null;
            CheckSource();
            Require(TryLand() == ToranFlightTerrain.Entry.Waiting, "Unloaded destination reported ready.");
            CheckSource();

            int draws = 0, checks = 0;
            field.Draw = () => { if (++draws == 1) throw new DrawFailure(); };
            field.CheckVillage = () => { if (++checks == 1) throw new DrawFailure(); };
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                ToranFlightBackground.Staged = staged = new();
                Require(TryLand() == ToranFlightTerrain.Entry.Failed && staged.Retired &&
                    draws == attempt && checks == attempt - 1, "World landing did not recover a draw or village failure.");
                CheckSource();
                Require(TryLand() == ToranFlightTerrain.Entry.Waiting, "Retry reused a rejected world map.");
            }
            var destination = ToranFlightBackground.Staged = new();
            Require(TryLand() == ToranFlightTerrain.Entry.Ready && draws == 3 && checks == 2 &&
                source.Retired && !destination.Retired && destination.LayerActive &&
                work.bg_manager == destination && FieldBGManager.m_instance == destination &&
                (party.area_no, field.map_offsetX, field.map_offsetY) == (2, 126, 37) &&
                (front.scrollx, front.scrolly, back.scrollx, back.scrolly) == (2016, 592, 2016, 592) &&
                (work.move_dir, work.move_counter, work.mpad_flag, work.moveEnd_flag) == (7, 0, 1, 0) &&
                ToranFlightAlignment.CurrentOffset(field) == Vector3.zero,
                "World landing did not center the new chart and preserve the approach heading.");
        }
        finally
        {
            ToranFlightTerrain.Discard();
            ToranFlightTerrain.Host = host;
            OldSrcBase.global_work = global;
        }
    }

    private static void CheckStreaming()
    {
        var global = OldSrcBase.global_work;
        var host = ToranFlightTerrain.Host;
        try
        {
            OldSrcBase.global_work = new() { is_hd_mode = true };
            ToranFlightTerrain.Host = new();
            var party = OldSrcBase.game_work.party_data = new() { area_no = 9 };
            var field = new Fmain_c { map_offsetX = 108, map_offsetY = 62 };
            var work = field.f_work;
            var source = FieldBGManager.m_instance = work.bg_manager;
            work.move_dir = 2;
            work.mpad_flag = 1;
            ToranFlightTerrain.Anticipate(field, 9, 2);
            Require(ToranFlightBackground.Requested == 1, "Kouan was not prefetched on approach from the lake.");
            field.map_offsetY = 88;
            Require(!ToranFlightTerrain.TryRecenter(field, 9) && !source.Retired && work.mpad_flag == 1,
                "Pending artwork interrupted the original flight.");
            var next = ToranFlightBackground.Staged = new();
            field.map_offsetX = 60;
            field.map_offsetY = 40;
            Require(!ToranFlightTerrain.TryRecenter(field, 9) && !source.Retired && party.area_no == 9,
                "A late load moved the ship after it turned away.");
            field.map_offsetX = 109;
            field.map_offsetY = 99;
            work.Fsrn.bg.scrollx = 109 * 16;
            work.Fsrn.bg.scrolly = 99 * 16;
            work.move_counter = 1;
            Require(!ToranFlightTerrain.TryRecenter(field, 9), "Changed charts mid-step.");
            work.move_counter = 0;
            OldSrcBase.global_work.is_hd_mode = false;
            Require(!ToranFlightTerrain.TryRecenter(field, 9), "Classic mode started an HD chart change.");
            OldSrcBase.global_work.is_hd_mode = true;
            Require(ToranFlightTerrain.TryRecenter(field, 9) && source.Retired && work.bg_manager == next &&
                (party.area_no, field.map_offsetX, field.map_offsetY) == (1, 59, 59) &&
                (work.Fsrn.bg.scrollx, work.Fsrn.bg.scrolly, work.mpad_flag, work.move_counter) == (944, 944, 1, 0),
                "The ship left its world pixel during the Kouan overlap.");
            ToranFlightAlignment.Clear(field);
        }
        finally
        {
            ToranFlightTerrain.Discard();
            ToranFlightTerrain.Host = host;
            OldSrcBase.global_work = global;
        }
    }

    private static void CheckAlignment()
    {
        var field = new Fmain_c();
        var scroll = field.f_work.Fsrn.bg;
        var art = field.f_work.bg_manager.mapInfoHD.commonSetting.mainScrollTarget;
        var native = art.localPosition = new Vector3(0, 0, 40);
        ToranFlightAlignment.Enter(field, 0, 6);
        Vector3 first = ToranFlightAlignment.CurrentOffset(field);
        Require(first == new Vector3(136.3f, -66.8f, -4.2f), "Lost the HD mesh registration.");
        Time.realtimeSinceStartupAsDouble += 30;
        ToranFlightAlignment.Update(field);
        Require(art.localPosition == native + first, "Terrain drifted under a hovering ship.");
        for (int n = 0; n < 160; n++)
        {
            var before = ToranFlightAlignment.CurrentOffset(field);
            scroll.scrollx += 4;
            if (n % 2 == 0) scroll.scrolly += 4;
            ToranFlightAlignment.Update(field);
            var after = ToranFlightAlignment.CurrentOffset(field);
            Require(Math.Abs(after.x - before.x) < 1.6f && Math.Abs(after.y - before.y) < 1.6f,
                "A correction skipped more than a tenth of a movement tick.");
            ToranFlightAlignment.Update(field);
            Require(ToranFlightAlignment.CurrentOffset(field) == after, "Duplicate draw advanced the camera twice.");
        }
        Require(art.localPosition == native && ToranFlightAlignment.CurrentOffset(field) == Vector3.zero,
            "The terrain never settled onto the walking grid.");
        ToranFlightAlignment.Enter(field, 9, 1);
        ToranFlightAlignment.Descend(field, Time.realtimeSinceStartupAsDouble);
        Time.realtimeSinceStartupAsDouble += ToranAirshipPose.TravelSeconds / 3;
        ToranFlightAlignment.Update(field);
        var frozen = art.localPosition;
        ToranFlightAlignment.CancelDescent(field);
        Time.realtimeSinceStartupAsDouble += 10;
        ToranFlightAlignment.Update(field);
        Require(frozen != native && art.localPosition == frozen, "Pulling up continued to slide the map in a hover.");
        ToranFlightAlignment.Descend(field, Time.realtimeSinceStartupAsDouble);
        Time.realtimeSinceStartupAsDouble += ToranAirshipPose.TravelSeconds + .01;
        ToranFlightAlignment.Update(field);
        Require(art.localPosition == native, "An immediate landing left the terrain displaced.");
    }

    private static void CheckTransfer(ToranFlightHandoff.Kind kind)
    {
        // At the southern edge of the Kaku chart, the same tile is (25,36)
        // on the forest chart. Moving south begins a step to (25,37).
        bool step = kind == ToranFlightHandoff.Kind.Border;
        ushort targetY = step ? (ushort)37 : (ushort)36;
        var field = new Fmain_c { map_offsetX = 70, map_offsetY = 102, field_apx = 1 };
        var party = OldSrcBase.game_work.party_data = new()
        {
            area_no = 1,
            vil_no = 8,
            map_no = 6,
            x = 40,
            y = 21,
            party_ido_syudan = 1
        };
        var work = field.f_work;
        var source = FieldBGManager.m_instance = work.bg_manager;
        var terrain = (work.fdata, work.field_index, work.map_info);
        var front = work.Fsrn.bg;
        var back = work.FsrnB.bg;
        (front.scrollx, front.scrolly, back.scrollx, back.scrolly) = (1120, 1632, 1124, 1630);
        (work.move_dir, work.move_counter, work.mpad_flag, work.moveEnd_flag) = (6, 0, 1, 1);
        Time.realtimeSinceStartupAsDouble = 10;
        ToranFlightAlignment.Enter(field, 0, 1);
        Time.realtimeSinceStartupAsDouble += 0.25;
        ToranFlightAlignment.Update(field);
        var offset = ToranFlightAlignment.CurrentOffset(field);
        var data = new FIELD_DATA();

        foreach (bool failOnVillage in new[] { false, true })
        {
            var staged = ToranFlightBackground.Staged = new();
            field.Draw = () =>
            {
                Require(!source.Retired && staged.LayerActive && work.bg_manager == staged &&
                    work.fdata == data && party.area_no == 2 && field.map_offsetY == targetY,
                    "Draw ran before the destination was ready or after discarding the source.");
                ToranFlightAlignment.Update(field);
                if (!failOnVillage) throw new DrawFailure();
            };
            field.CheckVillage = () => throw new DrawFailure();
            try
            {
                ToranFlightHandoff.TrySwitch(field, data, 2, 25, targetY, 2, kind);
                throw new InvalidOperationException("A failed draw was reported as a usable destination.");
            }
            catch (DrawFailure) { }
            Require(staged.Retired && !source.Retired && FieldBGManager.m_instance == source &&
                work.bg_manager == source && (work.fdata, work.field_index, work.map_info) == terrain,
                "Failed chart replaced the source manager, terrain or village list.");
            Require((party.area_no, party.vil_no, party.map_no, party.x, party.y, party.party_ido_syudan) == (1, 8, 6, 40, 21, 1) &&
                (field.map_offsetX, field.map_offsetY, field.field_apx) == (70, 102, 1),
                "Failed landing moved the party.");
            Require((front.scrollx, front.scrolly, back.scrollx, back.scrolly) == (1120, 1632, 1124, 1630) &&
                offset != Vector3.zero && ToranFlightAlignment.CurrentOffset(field) == offset &&
                source.mapInfoHD.commonSetting.mainScrollTarget.localPosition == offset,
                "Failed landing left the camera or in-progress alignment on the wrong chart.");
            Require((work.move_dir, work.move_counter, work.mpad_flag, work.moveEnd_flag) == (6, 0, 1, 1),
                "Failed landing consumed movement or disabled input.");
        }

        field.Draw = field.CheckVillage = null;
        var destination = ToranFlightBackground.Staged = new();
        Require(ToranFlightHandoff.TrySwitch(field, data, 2, 25, targetY, 2, kind) &&
            source.Retired && !destination.Retired && FieldBGManager.m_instance == destination &&
            work.bg_manager == destination && work.fdata == data && work.field_index == data.map_data.index &&
            party.area_no == 2 && (field.map_offsetX, field.map_offsetY) == (25, targetY),
            "A valid chart retry did not commit.");
        var expected = kind == ToranFlightHandoff.Kind.Overlap ? (6, 0, 1, 1) : (2, step ? 4 : 0, step ? 0 : 1, 0);
        Require((front.scrollx, front.scrolly, back.scrollx, back.scrolly) == (400, 576, 404, 574) &&
            (work.move_dir, work.move_counter, work.mpad_flag, work.moveEnd_flag) == expected,
            "Retry lost the source scroll difference or requested movement.");
    }

    private static void Require(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }
}
