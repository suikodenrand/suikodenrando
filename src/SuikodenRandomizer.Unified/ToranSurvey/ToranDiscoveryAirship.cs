extern alias GSD1;

using HarmonyLib;
using System;
using UnityEngine;

namespace SuikodenRandomizer.AvatarPlugin;

internal static partial class ToranDiscoveryAirship
{
    private const ushort SailingSpeed = 2, FlightSpeed = 4;
    private static ToranCampaign? _pilot;
    private static IntPtr _field;
    private static bool _restore;
    private readonly record struct Lift(double Start, int From, int To)
    {
        internal int At(double now) => ToranAirshipPose.Height(now - Start, From, To);
    }
    private static readonly Lift Cruise = new(0, ToranAirshipPose.CruiseHeight, ToranAirshipPose.CruiseHeight);
    private static Lift _lift = Cruise;
    private static int _groundDrawFrame = -1;
    private static int _drawLift;
    private static IntPtr _depthAdjustedHull;
    private static Vector3 _nativeHullPosition;
    private static GSD1.AnimeSPRITE? _parkedModel;
    private static IntPtr _parkedField;
    private static byte _parkedHeading;
    private static bool _parkedVisible, _parkedAnchored;
    private static Vector3 _parkedLocalOrigin;
    private readonly record struct FieldTransfer(byte Area, ushort X, ushort Y, byte Heading, ToranAirshipBerth? Landing = null);
    private static FieldTransfer? _crossing;
    private static double? _waitingForBattleSince;
    private static byte? _resumeHeading;
    private static ToranAirshipBerth? _landingOnArrival;
    private enum PendingAction { None, Board, Land }
    private static PendingAction _pendingAction;
    private static bool _landAfterPassage;
    private static int _lastArea = -1, _lastX = -1, _lastY = -1;

    internal static bool IsFlying(ToranCampaign campaign) => ReferenceEquals(_pilot, campaign)
        && GSD1.OldSrcBase.game_work?.party_data?.field_village_flag == 1;

    internal static void RestoreFlight(ToranCampaign campaign)
    {
        _world = null;
        _approach = null;
        ToranFlightTerrain.Discard();
        ToranLandingBattle.Clear();
        _waitingForBattleSince = null;
        _lift = Cruise;
        _groundDrawFrame = -1;
        _pilot = campaign;
        _restore = true;
        _field = IntPtr.Zero;
        _crossing = null;
        _resumeHeading = null;
        _landingOnArrival = null;
        _landAfterPassage = false;
        ToranAirshipInput.Clear();
        ResetApproach();
    }

    // The game's rejected-command sound gives immediate feedback without
    // putting a window over the pilot or taking control during flight.
    private static void DeclineLanding() => GSD1.P_sound_c.Qsd_call(0x505, false);

    private static void ResetApproach()
    {
        _lastArea = _lastX = _lastY = -1;
    }

    internal static bool CanOpenWorldMap(double now) =>
        !_restore && _crossing is null && !_landingOnArrival.HasValue && !_approach.HasValue &&
        _pendingAction == PendingAction.None && _lift.At(now) == _lift.To &&
        (_world is null || !_world.Moving(now));

    internal static void ClearQueuedInput() => _pendingAction = PendingAction.None;

    private static bool Flying(GSD1.Fmain_c field) => _pilot is not null &&
        ReferenceEquals(_pilot, ToranCampaign.Current) && field.Pointer == _field;

    private static GSD1.AnimeSPRITE CreateFieldActor(GSD1.Fmain_c field, bool ship, int direction)
    {
        var work = field.f_work;
        var previous = work.anime;
        var models = work.fdata?.hanyou_opd_data;
        if (previous?.opd_sprite is not { } original || models is not { Count: > 3 })
            throw new InvalidOperationException("Field actors are unavailable.");
        var model = ship ? models[3] : work.a_data_hd ?? models[0];
        if (model is null) throw new InvalidOperationException("Field artwork is unavailable.");
        var actor = GSD1.AnimeSpriteManager.Create2DAnime(model, direction, original.transform.parent, false, false);
        if (actor?.opd_sprite is not { } sprite) throw new InvalidOperationException("Could not create the field actor.");
        sprite.gameObject.layer = original.gameObject.layer;
        sprite.sortingOrder = original.sortingOrder;
        if (GSD1.OldSrcBase.global_work.is_hd_mode)
        {
            sprite.SetMaterial(OPDSprite.MaterialType.WorldChara);
            if (ship) sprite.SetScale(new Vector2(1.5f, 1.5f));
        }
        actor.pdata |= 4;
        return actor;
    }

    private static void ChangeFieldActor(GSD1.Fmain_c field, bool ship)
    {
        var previous = field.f_work.anime;
        var actor = CreateFieldActor(field, ship, GSD1.Fmain_c.ani_dir[field.f_work.move_dir]);
        InstallActor(field, previous, actor);
    }

    private static void InstallActor(GSD1.Fmain_c field, GSD1.AnimeSPRITE previous, GSD1.AnimeSPRITE actor)
    {
        field.f_work.anime = actor;
        GSD1.AnimeSpriteManager.Destroy2DAnime(ref previous);
    }

    internal static bool PrepareRestoredField(GSD1.Fmain_c field)
    {
        if (!_restore || _pilot is null || !ReferenceEquals(_pilot, ToranCampaign.Current)) return false;
        if (_resumeHeading is { } heading) field.f_work.move_dir = heading;
        field.field_apx = 1;
        _field = field.Pointer;
        _lift = Cruise;
        return true;
    }

    private static void TakeOff(ToranCampaign campaign, GSD1.Fmain_c field, (int X, int Y)? boardingTile = null)
    {
        if (_restore && _resumeHeading is { } heading) field.f_work.move_dir = heading;
        if (boardingTile.HasValue)
        {
            // A newly built hull faces south. A hull that just landed retains its heading.
            field.f_work.move_dir = _parkedField == field.Pointer && _parkedModel is not null ? _parkedHeading : (byte)2;
        }
        if (boardingTile.HasValue && _parkedField == field.Pointer && _parkedModel is { } parked)
        {
            // Keep the same sprite and animation frame that the player walked up to.
            if (!_parkedVisible) parked.opd_sprite.gameObject.SetActive(true);
            if (_parkedAnchored)
            {
                var player = field.f_work.anime.opd_sprite.transform;
                var hull = parked.opd_sprite.transform;
                hull.SetParent(player.parent, true);
                // The field sprite draw writes X/Y only. Restore the player's plane
                // too, including when boarding from an adjacent tile on tilted terrain.
                hull.localPosition = player.localPosition;
                hull.localRotation = player.localRotation;
            }
            InstallActor(field, field.f_work.anime, parked);
            _parkedModel = null;
            _parkedField = IntPtr.Zero;
            _parkedVisible = _parkedAnchored = false;
        }
        else if (!_restore || field.f_work.anime?.opd_data?.Pointer != field.f_work.fdata.hanyou_opd_data[3]?.Pointer)
            ChangeFieldActor(field, true);
        // Move off the boat's water tile only after acquiring its airship actor.
        if (boardingTile is { } tile) CenterOn(field, checked((ushort)tile.X), checked((ushort)tile.Y));
        // Flight uses the live field's vehicle mode. The fishing boat keeps its own transport state.
        field.field_apx = 1;
        field.f_work.spd = FlightSpeed;
        _pilot = campaign;
        _field = field.Pointer;
        _lift = _restore ? Cruise : new(Time.realtimeSinceStartupAsDouble, 0, ToranAirshipPose.CruiseHeight);
        _groundDrawFrame = -1;
        BeginWorld(campaign, field, _restore);
        _restore = false;
        ResetApproach();
    }

    private static void Land(ToranCampaign campaign, GSD1.Fmain_c field, ToranAirshipBerth berth)
    {
        double now = Time.realtimeSinceStartupAsDouble;
        bool descending = _lift.To == 0;
        if (descending && (now - _lift.Start < ToranAirshipPose.TravelSeconds ||
            _groundDrawFrame < 0 || _groundDrawFrame == Time.frameCount)) return;
        // Recheck the destination against the actual walking field after an
        // asynchronous handoff and again before placing the party on foot.
        if (field.map_offsetX != berth.X || field.map_offsetY != berth.Y ||
            !ToranAirshipGround.TryFoot(field, berth, out var foot))
        {
            CancelLanding(field);
            DeclineLanding();
            return;
        }
        field.f_work.move_counter = 0;
        field.f_work.mpad_flag = 1;
        field.f_work.moveEnd_flag = 0;
        if (!descending)
        {
            _landingOnArrival = berth;
            var ready = ToranLandingBattle.PrepareForLanding(field);
            if (ready == ToranFlightTerrain.Entry.Ready)
            {
                _lift = new(now, _lift.At(now), 0);
                ToranFlightAlignment.Descend(field, now);
                _groundDrawFrame = -1;
            }
            else
            {
                _waitingForBattleSince ??= now;
                if (ready == ToranFlightTerrain.Entry.Waiting && now - _waitingForBattleSince.Value < 7) return;
                CancelLanding(field);
                DeclineLanding();
            }
            return;
        }
        var landed = field.f_work.anime;
        var walker = CreateFieldActor(field, false, GSD1.Fmain_c.ani_dir[field.f_work.move_dir]);
        ToranFlightAlignment.Clear(field);
        RestoreHullPlane(landed);
        ClearParked();
        field.f_work.anime = walker;
        // The last frame of descent becomes the parked ship. Preserve its
        // model and facing across the camera's move to the disembarkation tile.
        _parkedModel = landed;
        _parkedField = field.Pointer;
        _parkedHeading = field.f_work.move_dir;
        _parkedVisible = true;
        field.field_apx = 0;
        field.moveHosuu = 0;
        field.f_work.spd = (ushort)(field.high_speed_chk() ? 2 : 1);
        var p = GSD1.OldSrcBase.game_work.party_data;
        p.party_ido_syudan = 0;
        CenterOn(field, foot.X, foot.Y);
        campaign.ParkAirship(berth);
        ArrivedInVillage();
    }

    private static void CancelLanding(GSD1.Fmain_c field)
    {
        _approach = null;
        double now = Time.realtimeSinceStartupAsDouble;
        ToranFlightAlignment.CancelDescent(field);
        if (_lift.To == 0) _lift = new(now, _lift.At(now), ToranAirshipPose.CruiseHeight);
        _landingOnArrival = null;
        _waitingForBattleSince = null;
        _groundDrawFrame = -1;
        ToranLandingBattle.Clear();
    }

    private static void CenterOn(GSD1.Fmain_c field, ushort x, ushort y)
    {
        field.map_offsetX = x;
        field.map_offsetY = y;
        foreach (var scroll in new[] { field.f_work.Fsrn?.bg, field.f_work.FsrnB?.bg })
        {
            if (scroll is null) continue;
            scroll.scrollx = checked((short)(x * 16));
            scroll.scrolly = checked((short)(y * 16));
        }
    }

    private static void ClearParked()
    {
        if (_parkedModel is { } actor) GSD1.AnimeSpriteManager.Destroy2DAnime(ref actor);
        _parkedModel = null;
        _parkedField = IntPtr.Zero;
        _parkedVisible = _parkedAnchored = false;
    }

    internal static void LeaveField(GSD1.Fmain_c field)
    {
        ToranAirshipInput.Clear();
        if (_field == field.Pointer && field.f_work?.anime is { } hull) RestoreHullPlane(hull);
        if (_parkedField == field.Pointer) ClearParked();
        if (_field == field.Pointer)
        {
            _world = null;
            _approach = null;
            ToranFlightAlignment.Clear(field);
            ToranFlightTerrain.Discard();
        }
        if (_field == field.Pointer) ToranLandingBattle.Clear();
        if (_field == field.Pointer) ToranAirshipShadow.Clear();
    }

    private static bool LocalBerth(GSD1.Fmain_c field, ToranAirshipBerth berth, int area, out int x, out int y)
    {
        if (!ToranFlightRoutes.TryProject(berth.Area, berth.X, berth.Y, area, out x, out y)) return false;
        // Previously saved named clearings keep their original boarding tile.
        // Other charts show the hull only where their artwork also has open land.
        return area == berth.Area || (area is 0 or 11 && berth.Area is 0 or 11) ||
            ToranAirshipGround.VisibleGround(field, area, x, y);
    }

    private static bool TryBoardingTile(GSD1.Fmain_c field, ToranAirshipBerth berth, int area,
        out int berthX, out int berthY)
    {
        int x = field.map_offsetX, y = field.map_offsetY;
        // A dock can change the live transport before the serialized party mode changes.
        if (field.field_apx == 1)
            return ToranIslandMoorings.TryBoard(berth, area, x, y, out berthX, out berthY);
        berthX = berthY = 0;
        return field.field_apx == 0 && LocalBerth(field, berth, area, out berthX, out berthY) &&
            Math.Abs(x - berthX) <= 1 && Math.Abs(y - berthY) <= 1;
    }

    internal static bool CanInteract(ToranCampaign campaign, GSD1.Fmain_c field) =>
        campaign.ParkedAirship is { } berth && !_restore && (Flying(field) ||
            (GSD1.OldSrcBase.game_work?.party_data is { } party && TryBoardingTile(field, berth, party.area_no, out _, out _)));

    internal static Transform? GroundLayer(GSD1.Fmain_c field, out Vector3 mapScale)
    {
        var background = field.f_work?.bg_manager;
        mapScale = Vector3.one;
        if (background?.mapInfoHD is { } map && map.commonSetting?.mainScrollTarget is { } terrain)
        {
            // FieldBGManager.SetLayerPosition divides its scroll position by this scale.
            mapScale = map.transform.localScale;
            return terrain;
        }
        if (background?.bgList is { } layers && layers.TryGetValue(0, out var tiles) && tiles is { Count: > 0 })
            return tiles[0]?.transform;
        return null;
    }

    internal static Vector3 TerrainOffset(Transform terrain, Vector3 mapScale, int dx, int dy)
    {
        // Native DispFieldBG scrolls layer zero in its parent's axes. HD's Rot
        // transform tilts vertical travel into depth as well as screen height.
        var offset = new Vector3(dx / mapScale.x, -dy / mapScale.y, 0f);
        return terrain.parent is { } parent ? parent.TransformVector(offset) : offset;
    }

    internal static void DrawParked(GSD1.Fmain_c field)
    {
        // The field-opening sequence also calls _fdraw. Wait for fieldMain to
        // create a hull, then service its draws in both native sequences.
        if (_parkedField != field.Pointer && ToranDiscoveryFlightTickPatch.Scanning?.Pointer != field.Pointer) return;
        var campaign = ToranCampaign.Current;
        if (campaign?.ParkedAirship is not { } berth || ReferenceEquals(_pilot, campaign) ||
            GSD1.OldSrcBase.game_work?.party_data is not { } party || !LocalBerth(field, berth, party.area_no, out int x, out int y) ||
            field.f_work?.Fsrn?.bg is not { } camera || field.f_work.anime is null)
        {
            if (_parkedField == field.Pointer) ClearParked();
            return;
        }

        int dx = x * 16 - camera.scrollx, dy = y * 16 - camera.scrolly;
        bool visible = Math.Abs(dx) <= 210 && Math.Abs(dy) <= 160;
        if (!visible && _parkedModel is null) return;
        bool newlyCreated = false;
        if (_parkedField != field.Pointer || _parkedModel is null)
        {
            ClearParked();
            _parkedHeading = 2;
            _parkedModel = CreateFieldActor(field, true, GSD1.Fmain_c.ani_dir[_parkedHeading]);
            _parkedField = field.Pointer;
            _parkedVisible = true;
            newlyCreated = true;
        }
        if (_parkedVisible != visible)
        {
            _parkedModel.opd_sprite.gameObject.SetActive(visible);
            _parkedVisible = visible;
        }
        if (!visible) return;
        if (_parkedAnchored)
        {
            // OPDSprite.LateUpdate consumes and clears drawCheck each frame.
            // Renew it without the local Z write that a full field draw makes.
            _parkedModel.opd_sprite.SetDraw(true, false);
            KeepParkedAboveGround(field, _parkedModel, x, y);
            return;
        }
        if (newlyCreated) GSD1.AnimeSpriteManager.Main2DAnime(_parkedModel);
        bool hd = GSD1.OldSrcBase.global_work.is_hd_mode;
        int width = _parkedModel.pattern_table?.size_x ?? 0;
        var terrain = GroundLayer(field, out var mapScale);
        (_parkedModel.x, _parkedModel.y) = terrain is null
            ? ToranAirshipPose.Parked(dx, dy, hd, width)
            : ToranAirshipPose.Parked(0, 0, hd, width);
        ToranDiscoveryFieldDraw.Draw(_parkedModel);
        if (terrain is not null)
        {
            var hull = _parkedModel.opd_sprite.transform;
            hull.position += TerrainOffset(terrain, mapScale, dx, dy);
            hull.SetParent(terrain, true);
            _parkedLocalOrigin = hull.localPosition;
            _parkedAnchored = true;
            KeepParkedAboveGround(field, _parkedModel, x, y);
        }
        if (newlyCreated || _parkedAnchored)
            campaign.Runtime.Trace($"TORAN DISCOVERY parked airship drawn in area {berth.Area} at {berth.X},{berth.Y}.");
    }

    private static void KeepParkedAboveGround(GSD1.Fmain_c field, GSD1.AnimeSPRITE parked, int x, int y)
    {
        var art = parked.opd_sprite;
        var hull = art.transform;
        if (!GSD1.OldSrcBase.global_work.is_hd_mode || hull.parent is not { } scroll) return;

        // Keep the original berth fixed in the scrolling chart. The terrain can
        // shift during a handoff and the camera angle to the hull changes on foot.
        var origin = scroll.TransformPoint(_parkedLocalOrigin);
        hull.position = origin + HullDepthOffset(field, art, origin, x * 16, y * 16);
    }

    private static Vector3 HullDepthOffset(GSD1.Fmain_c field, OPDSprite art, Vector3 origin, int scrollX, int scrollY)
    {
        var center = origin;
        var lowerEdge = Vector3.zero;
        if (art.renderers is { Count: > 0 } parts && parts[0]?._meshRenderer is { } mesh)
        {
            var bounds = mesh.bounds;
            if (bounds.size.y > 0f)
            {
                center += bounds.center - art.transform.position;
                lowerEdge.y = bounds.min.y - bounds.center.y;
            }
        }
        var visible = ToranAirshipSurface.InFrontOfGround(field, center, scrollX, scrollY, lowerEdge);
        return visible - center;
    }

    private static void RestoreHullPlane(GSD1.AnimeSPRITE actor)
    {
        if (_depthAdjustedHull != actor.Pointer) return;
        actor.opd_sprite.transform.localPosition = _nativeHullPosition;
        _depthAdjustedHull = IntPtr.Zero;
    }

    internal static bool FieldTick(GSD1.Fmain_c field, int step)
    {
        var campaign = ToranCampaign.Current;
        var party = GSD1.OldSrcBase.game_work?.party_data;
        if (campaign is null || party is null || party.field_village_flag != 1)
        {
            ToranAirshipInput.Clear();
            return true;
        }
        var work = field.f_work;
        if (work is null || !work.isLoaded || field.auto_exe != byte.MaxValue || field.field_exit_flg != 0 || field.field_win is not null)
        {
            ToranAirshipInput.Clear();
            if (!_restore && (_landingOnArrival.HasValue || _approach.HasValue) && Flying(field)) CancelLanding(field);
            return true;
        }
        bool resume = _restore && ReferenceEquals(campaign, _pilot) && work.mpad_flag != 0;
        if (resume)
            TakeOff(campaign, field);
        bool flying = Flying(field);
        int area = party.area_no, x = field.map_offsetX, y = field.map_offsetY;
        int berthX = 0, berthY = 0;
        bool atShip = !flying && !_restore && campaign.ParkedAirship is { } berth &&
            TryBoardingTile(field, berth, area, out berthX, out berthY);
        bool eligible = !_restore && ((flying && campaign.HasAirship) || atShip);
        ToranAirshipInput.SetContext(campaign, field, eligible, step);
        if (resume && _landAfterPassage)
        {
            _landAfterPassage = false;
            if (Application.isFocused && !GRInputManager.Pause) _pendingAction = PendingAction.Land;
        }
        bool pressed = eligible && ToranAirshipInput.TakePress();
        if (flying && _landingOnArrival is { } landing)
        {
            if (!Application.isFocused || GRInputManager.Pause || pressed || party.area_no != landing.Area)
            {
                CancelLanding(field);
                return true;
            }
            if (work.mpad_flag != 0) Land(campaign, field, landing);
            return true;
        }
        if (flying && _world is { } flight)
        {
            PilotWorld(campaign, field, flight, pressed);
            return true;
        }
        if (flying && pressed && _crossing?.Landing is null)
            _pendingAction = _pendingAction == PendingAction.Land ? PendingAction.None : PendingAction.Land;
        if (flying && !pressed && _pendingAction != PendingAction.Land && work.mpad_flag != 0 &&
            _crossing?.Landing is null && !_landingOnArrival.HasValue)
        {
            if (_crossing is null && Application.isFocused && !GRInputManager.Pause &&
                _lift.At(Time.realtimeSinceStartupAsDouble) == ToranAirshipPose.CruiseHeight &&
                ToranFlightTerrain.TryRecenter(field, area))
            {
                ResetApproach();
                ToranFlightMinimap.ChartChanged(field, party.area_no);
                return true;
            }
            ReadBoundaryInput(field, party.area_no);
        }
        if (flying && _crossing is { } destination)
        {
            if (destination.Landing.HasValue && (!Application.isFocused || GRInputManager.Pause || pressed))
            {
                _crossing = null;
                ToranFlightTerrain.Discard();
                return true;
            }
            if (destination.Landing is null || GSD1.OldSrcBase.global_work.is_hd_mode)
            {
                var entry = ToranFlightTerrain.TryEnter(field, destination.Area, destination.X, destination.Y,
                    destination.Heading, destination.Landing.HasValue ? ToranFlightHandoff.Kind.Landing : ToranFlightHandoff.Kind.Border);
                if (entry == ToranFlightTerrain.Entry.Waiting) return true;
                if (entry == ToranFlightTerrain.Entry.Ready)
                {
                    _crossing = null;
                    ResetApproach();
                    ToranFlightMinimap.ChartChanged(field, destination.Area);
                    if (destination.Landing is { } site) Land(campaign, field, site);
                    return true;
                }
                if (destination.Landing.HasValue)
                {
                    _crossing = null;
                    ToranFlightTerrain.Discard();
                    DeclineLanding();
                    return true;
                }
            }
            _crossing = null;
            // Classic charts and failed flight-border loads use the stock transition.
            var entrances = GSD1.VillageManager.GetAreaInfo(destination.Area);
            if (entrances is not { Count: > 0 } || entrances[0] is not { } village)
                throw new InvalidOperationException("Destination region has no native village entry.");
            Il2CppSystem.Func<int, int> load = (Func<int, int>)field.fmain;
            bool landOnOtherSide = _pendingAction == PendingAction.Land;
            field.field_exit(step);
            party.area_no = destination.Area;
            // PARTY_DATA keeps a valid local village for preloading. Field scroll
            // offsets hold the aircraft's actual position on the destination map.
            party.vil_no = 0;
            party.map_no = village.mapEMapNo;
            party.x = village.mapFZX;
            party.y = village.mapFZY;
            party.party_ido_syudan = 0;
            field.map_offsetX = destination.X;
            field.map_offsetY = destination.Y;
            field.field_apx = party.party_ido_syudan;
            RestoreFlight(campaign);
            _resumeHeading = destination.Heading;
            _landingOnArrival = destination.Landing;
            _landAfterPassage = landOnOtherSide;
            GSD1.ChapterManager.NextGameStep(load, step);
            campaign.Runtime.Trace($"TORAN DISCOVERY {(destination.Landing.HasValue ? "landing approach" : "air passage")} to field {destination.Area} at {destination.X},{destination.Y}.");
            return false;
        }
        if (work.mpad_flag != 0 && field.field_apx == 1) work.spd = flying ? FlightSpeed : SailingSpeed;
        if (!campaign.HasAirship) return true;

        if (atShip && pressed) _pendingAction = PendingAction.Board;
        if (_pendingAction == PendingAction.Board && !atShip) _pendingAction = PendingAction.None;

        // userMove sets mpad_flag after the last scroll increment. The next fieldMain
        // prefix runs before native padReaction can start another step on a held stick.
        if (flying && work.mpad_flag != 0 && _pendingAction == PendingAction.Land)
        {
            _pendingAction = PendingAction.None;
            if (ToranAirshipGround.TryTarget(field, area, x, y, out var target))
            {
                if (target.Area == area) Land(campaign, field, target);
                else _crossing = new FieldTransfer(target.Area, target.X, target.Y, work.move_dir, target);
            }
            else
            {
                campaign.Runtime.Trace($"TORAN DISCOVERY landing declined in field {area} at {x},{y}.");
                DeclineLanding();
            }
        }
        else if (atShip && work.mpad_flag != 0 && _pendingAction == PendingAction.Board)
        {
            bool fromBoat = field.field_apx == 1;
            _pendingAction = PendingAction.None;
            TakeOff(campaign, field, (berthX, berthY));
            if (fromBoat)
            {
                party.party_ido_syudan = 0;
                campaign.Runtime.Trace($"TORAN DISCOVERY boarded island airship from boat in area {area} at {x},{y}, taking off at {berthX},{berthY}.");
            }
        }
        else if (!pressed && _pendingAction == PendingAction.None && (_lastArea != area || _lastX != x || _lastY != y))
        {
            _lastArea = area; _lastX = x; _lastY = y;
            if (flying && ToranAirshipGround.TryTarget(field, area, x, y, out var approach))
            {
                if (approach.Area == area) ToranLandingBattle.Warm(field);
                else ToranFlightTerrain.AnticipateLanding(field, approach.Area);
            }
        }
        return true;
    }

    private static int FlightDirection() => (GSD1.OldSrcBase.sys_work?.PadData & 0xf000) switch
    {
        0x1000 => 0,
        0x2000 => 1,
        0x4000 => 2,
        0x8000 => 3,
        0xc000 => 4,
        0x6000 => 5,
        0x9000 => 6,
        0x3000 => 7,
        _ => -1
    };

    private static void ReadBoundaryInput(GSD1.Fmain_c field, byte area)
    {
        int x = field.map_offsetX, y = field.map_offsetY;
        if (x != 0 && x != ToranFlightRoutes.MaxX && y != 0 && y != ToranFlightRoutes.MaxY) return;
        // Stock padReaction returns at the north and west limits before it calls
        // field_atari_chk2. Read its same remapped keyboard/controller state here
        // so a warm chart can take the first movement tick in any direction.
        int direction = FlightDirection();
        if (direction < 0 || !Application.isFocused || GRInputManager.Pause)
        {
            // A delayed chart must not move the ship after the stick is released.
            _crossing = null;
            return;
        }
        if (_crossing?.Heading == direction) return;
        _crossing = ToranFlightRoutes.TryCross(area, x, y, direction, out var target)
            ? new FieldTransfer(target.Area, target.X, target.Y, (byte)direction)
            : null;
    }

    internal static bool FlightMove(GSD1.Fmain_c field, int direction, ref int result)
    {
        if (!Flying(field)) return true;
        result = 0;
        if (_world is not null) return false;
        if (_landingOnArrival.HasValue || _pendingAction == PendingAction.Land || (uint)direction > 7) return false;
        if (_crossing is { } pending)
        {
            if (pending.Landing.HasValue || pending.Heading == direction) return false;
            _crossing = null;
        }
        int x = field.map_offsetX, y = field.map_offsetY;
        int area = GSD1.OldSrcBase.game_work.party_data.area_no;
        ToranFlightTerrain.Anticipate(field, area, direction);
        if (ToranFlightRoutes.TryCross(area, x, y, direction, out var destination))
            _crossing = new FieldTransfer(destination.Area, destination.X, destination.Y, (byte)direction);
        else
        {
            var (dx, dy) = ToranFlightRoutes.Delta(direction);
            // Preserve the native camera bounds before allowing the requested direction.
            if ((uint)(x + dx) <= ToranFlightRoutes.MaxX && (uint)(y + dy) <= ToranFlightRoutes.MaxY)
                result = 0x80 | direction;
        }
        return false;
    }

    internal static void Entry(GSD1.Fmain_c field, ref bool allowed)
    {
        if (Flying(field)) allowed = false;
    }

    internal static void ArrivedInVillage()
    {
        ToranAirshipInput.Clear();
        _landAfterPassage = false;
        // A dock can change the party from walking to sailing on the same field.
        // Show the shore boarding prompt even if the hull was nearby on arrival.
        ResetApproach();
        if (!ReferenceEquals(_pilot, ToranCampaign.Current)) return;
        _world = null;
        _approach = null;
        ToranFlightTerrain.Discard();
        ToranLandingBattle.Clear();
        _waitingForBattleSince = null;
        _groundDrawFrame = -1;
        _lift = Cruise;
        ToranAirshipShadow.Clear();
        _pilot = null;
        _field = IntPtr.Zero;
        _restore = false;
        _crossing = null;
        _resumeHeading = null;
        _landingOnArrival = null;
    }

    internal static void PositionHull(GSD1.Fmain_c field)
    {
        // set_fanime_xy recalculates the ground position every draw.
        if (Flying(field) && field.f_work?.anime is { } hull)
        {
            // Native Put2DAnime_Field updates X/Y but preserves Z. Start the next
            // draw on the original plane so a depth correction cannot accumulate.
            RestoreHullPlane(hull);
            _drawLift = _lift.At(Time.realtimeSinceStartupAsDouble);
            hull.y -= _drawLift;
        }
    }

    internal static bool DrawShadow(GSD1.Fmain_c field)
    {
        if (!Flying(field) || field.f_work?.anime is not { } hull) return false;
        // The native _fdraw can inline DispFieldBG. Advancing by scroll
        // distance makes this safe when both draw hooks run on one frame.
        ToranFlightAlignment.Update(field);
        ToranAirshipShadow.Draw(field, hull, _drawLift);
        if (GSD1.OldSrcBase.global_work.is_hd_mode && field.f_work.Fsrn?.bg is { } scroll && hull.opd_sprite is { } art)
        {
            // Measure the shadow from the original raised pose, then keep the
            // descending hull visible on the same camera ray on elevated maps.
            var pose = art.transform;
            var offset = HullDepthOffset(field, art, pose.position, scroll.scrollx, scroll.scrolly);
            if (offset != Vector3.zero)
            {
                _nativeHullPosition = pose.localPosition;
                _depthAdjustedHull = hull.Pointer;
                pose.position += offset;
            }
        }
        if (_lift.To == 0 && _drawLift == 0 && _groundDrawFrame < 0) _groundDrawFrame = Time.frameCount;
        return true;
    }
}

[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.fieldMain))]
internal static class ToranDiscoveryFlightTickPatch
{
    [ThreadStatic] internal static GSD1.Fmain_c? Scanning;

    [HarmonyPrefix]
    private static bool Prefix(GSD1.Fmain_c __instance, int __0, ref int __result)
    {
        if (ToranCampaign.Current is null) return true;
        try
        {
            Scanning = __instance;
            if (ToranDiscoveryAirship.FieldTick(__instance, __0)) return true;
            Scanning = null;
            __result = -1;
            return false;
        }
        catch (Exception error)
        {
            Scanning = null;
            ToranCampaign.Current?.Runtime.Fail("Field travel failed: " + error.Message);
            return true;
        }
    }

    [HarmonyFinalizer]
    private static void Finalizer(GSD1.Fmain_c __instance)
    {
        Scanning = null;
    }
}

[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.field_atari_chk2))]
internal static class ToranDiscoveryFlightMovePatch
{
    [HarmonyPrefix]
    private static bool Prefix(GSD1.Fmain_c __instance, int __0, ref int __result) =>
        ToranDiscoveryAirship.FlightMove(__instance, __0, ref __result);
}

[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.VillageEnterCheck))]
internal static class ToranDiscoveryFlightLandingPatch
{
    [HarmonyPostfix]
    private static void Postfix(ref bool __result)
    {
        if (ToranDiscoveryFlightTickPatch.Scanning is { } field) ToranDiscoveryAirship.Entry(field, ref __result);
    }
}

[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.set_fanime_xy))]
internal static class ToranDiscoveryFlightHullPatch
{
    [HarmonyPostfix]
    private static void Postfix(GSD1.Fmain_c __instance) => ToranDiscoveryAirship.PositionHull(__instance);
}

[HarmonyPatch(typeof(GSD1.Village_c), nameof(GSD1.Village_c.InitPlayer))]
internal static class ToranDiscoveryFlightDisembarkPatch
{
    [HarmonyPostfix]
    private static void Postfix() => ToranDiscoveryAirship.ArrivedInVillage();
}

[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c._fdraw))]
internal static class ToranDiscoveryParkedHullPatch
{
    [HarmonyPostfix]
    private static void Postfix(GSD1.Fmain_c __instance)
    {
        if (__instance.field_exit_flg != 0) return;
        try
        {
            // The first native flight draw can precede fieldMain during region changes.
            if (ToranDiscoveryAirship.DrawShadow(__instance)) return;
            if (__instance.f_work is { isLoaded: true }) ToranDiscoveryAirship.DrawParked(__instance);
        }
        catch (Exception error) { ToranCampaign.Current?.Runtime.Fail("Airship drawing failed: " + error.Message); }
    }
}

[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.field_exit))]
internal static class ToranDiscoveryParkedHullExitPatch
{
    [HarmonyPrefix]
    private static void Prefix(GSD1.Fmain_c __instance)
    {
        ToranDiscoveryAirship.LeaveField(__instance);
        ToranDiscoveryFieldMap.BeforeFieldExit(__instance);
    }
}

// fieldInit calls the native sprite factory for the sailing actor. Only this
// construction scope maps the late-story watercraft artwork back to the
// fishing boat. The separate parked and flying actors use the upgraded OPD.
[HarmonyPatch(typeof(GSD1.Fmain_c), nameof(GSD1.Fmain_c.fieldInit))]
internal static class ToranDiscoveryFishingBoatInitPatch
{
    [ThreadStatic] internal static GSD1.Fmain_c? SailingField;
    [ThreadStatic] internal static bool ResumeAirship;

    [HarmonyPrefix]
    private static void Prefix(GSD1.Fmain_c __instance, int __0)
    {
        ResumeAirship = false;
        SailingField = null;
        if (ToranCampaign.Current is null || GSD1.ChapterManager.GetGameStepSeq(__0) != 3) return;
        ResumeAirship = ToranDiscoveryAirship.PrepareRestoredField(__instance);
        if (__instance.field_apx == 1) SailingField = __instance;
    }

    [HarmonyFinalizer]
    private static void Finalizer() { SailingField = null; ResumeAirship = false; }
}

[HarmonyPatch(typeof(GSD1.AnimeSpriteManager), nameof(GSD1.AnimeSpriteManager.Create2DAnime))]
internal static class ToranDiscoveryFishingBoatHullPatch
{
    [HarmonyPrefix]
    private static void Prefix(ref OPD_DATA __0)
    {
        var models = ToranDiscoveryFishingBoatInitPatch.SailingField?.f_work?.fdata?.hanyou_opd_data;
        if (models is not { Count: > 3 } || models[1] is not { } fishing || models[3] is not { } airship) return;
        if (__0?.Pointer == fishing.Pointer || __0?.Pointer == airship.Pointer)
            __0 = ToranDiscoveryFishingBoatInitPatch.ResumeAirship ? airship : fishing;
    }
}
