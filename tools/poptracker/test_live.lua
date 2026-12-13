-- Integration test for a disposable copy of the pack. Append to init.lua in the
-- test ZIP only. The real PopTracker builds the items, sections and watch list.
local function travelChecks()
    -- The route cards use write-only image references. Record the image choice
    -- while still letting the pack load each bitmap in PopTracker.
    local paint, core, icon = mirror
    mirror = function(code, on, art)
        if code == "route_core" then core, icon = on, art or code end
        paint(code, on, art)
    end
    local state = {active=true, campaign="seals", travel_mode="progressive", kwaba_pass=true, here="va1",
                   recruit_total_vc1=1, recruit_total_vc4=1, recruit_total_vd7=1}
    local store = {ReadVariable=function(_, key) return state[key] end}
    local function accessible(path, expected)
        assert((find("@"..path).AccessibilityLevel > 0) == expected, "incorrect access to "..path)
    end
    local function checkRoutes(wide, held, flight, fallback)
        update(store)
        assert(live and find("wide_travel").Active == wide, "walkable layout")
        assert(core == held and icon == (fallback and "route_flight" or "route_core"), "core card")
        assert(find("airship").Active == flight, "flight access")
        local walk = state.boat or (wide and state.kwaba_pass)
        if find("show_vc1").Active then
            accessible("Dwarf Trail/Room 1   (7, 22)", walk)
            accessible("Dwarf Trail/Room 7   (3, 13)", walk)
            accessible("Dwarf Trail/Recruit 1", walk)
        end
        if state.view ~= "blind" then
            accessible("Village of the Elves/Recruit 1", walk)
            accessible("Northern Checkpoint/Room 0   (45, 25)", walk)
            accessible("Northern Checkpoint/Recruit 1", walk)
            accessible("Teien/Room 4   (35, 11)", state.boat)
            accessible("Dwarves' Vault/Room 5   (30, 38)", state.boat)
            accessible("Moravia/Room 1   (53, 27)", flight)
        end
    end
    for _,view in ipairs({"standard","blind","developer"}) do
        state.view, state.wide_travel, state.wind_rune_core = view, true, false
        state.travel_mode, state.kwaba_pass, state.here = "progressive", true, "va1"
        state.boat, state.airship = false, false
        checkRoutes(true, false, false)
        assert(find("show_vc1").Active == (view ~= "blind"), "walking exposed unseen trail")
        state.here, state.wind_rune_core = "vc1", true
        checkRoutes(true, true, false)
        assert(find("show_vc1").Active and find("travel_line").BadgeText == "On foot", "trail or premature flight")
        state.boat, state.airship = true, true
        checkRoutes(true, true, true)
        state.wind_rune_core, state.airship = false, false
        checkRoutes(true, false, false)
        state.wind_rune_core, state.airship = true, true
        checkRoutes(true, true, true)
        status("Disconnected")
        assert(not live and not core and not find("wide_travel").Active and not find("kwaba_pass").Active
               and not find("boat").Active and not find("airship").Active, "stale offline travel")
        state.kwaba_pass, state.wind_rune_core, state.boat, state.airship = false, false, false, false
        checkRoutes(true, false, false)
        assert(not find("kwaba_pass").Active, "pass rollback")
        state.kwaba_pass, state.wide_travel = true, false
        checkRoutes(false, false, false)
        state.wide_travel, state.wind_rune_core = nil, nil
        checkRoutes(false, false, false, true)
        state.boat, state.airship = true, true
        checkRoutes(false, true, true, true)
        assert(find("route_title").BadgeText == "Travel access", "legacy provider item claim")
        for _,mode in ipairs({"free","legacy"}) do
            state.travel_mode = mode
            checkRoutes(false, false, true)
        end
    end
    state.campaign = "shuffle"
    update(store)
    assert(not live and not core and not find("airship").Active, "travel outside Seven Seals")
    mirror = paint
end
local function exercise()
    travelChecks()
    local id, other, third = SOD.fighters[1], SOD.fighters[2], SOD.fighters[3]
    local a, b, c = find("fighter_"..id), find("fighter_"..other), find("fighter_"..third)
    local state = {active=true, campaign="seals", view="standard", travel_mode="progressive",
                   permadeath=true, key_count=0, fighter_count=2, field_count=0, here="va1",
                   recruit_total_va2=1, recruit_done_va2=0}
    local store = {ReadVariable=function(_, key) return state[key] end}
    local function sync()
        update(store)
        assert(live and find("online").Active, "live status")
    end
    for _,i in ipairs({id,other}) do
        state["starter_"..i] = true
        state["fighter_"..i] = true
    end
    sync()
    assert(a.CurrentStage == 1 and b.CurrentStage == 1 and c.CurrentStage == 0, "initial stages")
    assert(a.BadgeText == "S" and b.BadgeText == "S" and c.BadgeText == "", "starter badges")
    assert(find("permadeath").Active and a.IgnoreUserInput, "no first-loss indicator or live lock")
    assert(find("fighter_count").BadgeText == "2/75" and find("field_total").BadgeText:find("0 / 73"), "starting totals")
    assert(find("soul_level").BadgeText=="1/4", "starting spell")
    for count=0,7 do
        state.key_count=count
        for n=1,7 do state["seal"..n]=n<=count end
        state.soul_level=math.floor(count/2)+1
        sync()
        assert(find("soul_level").BadgeText==state.soul_level.."/4", "live spell count")
        assert(not find("airship").Active, "forced airship")
    end
    for n=1,7 do state["seal"..n]=false end
    state.soul_level,state.key_count=1,0
    sync()
    assert(find("soul_level").BadgeText=="1/4", "spell rollback")
    local check = find("@Rockland/Recruit 1")
    assert(check.AvailableChestCount==1, "unclaimed check")
    state["fighter_"..third] = true
    state.fighter_count, state.field_count, state.recruit_done_va2 = 3, 1, 1
    state.kwaba_pass, state.boat = true, true
    state.seal1, state.key_count, state.guardian_count = true, 1, 1
    sync()
    assert(c.CurrentStage==1 and check.AvailableChestCount==0, "collection")
    assert(find("travel_line").BadgeText=="Boat unlocked" and not find("airship").Active, "boat stage")
    assert(find("guard_title").BadgeText:find("1 / 7"), "guardian credit")
    state["lost_"..id], state["lost_"..third] = true, true
    sync()
    assert(c.CurrentStage==2 and a.CurrentStage==2 and b.CurrentStage==1, "fallen states")
    assert(find("living_total").BadgeText:find("1") and find("fallen_total").BadgeText:find("2"), "living and fallen")
    assert(find("fighter_count").BadgeText=="3/75" and check.AvailableChestCount==0, "death reopened a check")
    state["lost_"..id], state["lost_"..third], state["fighter_"..third] = false, false, false
    state.fighter_count, state.field_count, state.recruit_done_va2 = 2, 0, 0
    state.seal1, state.key_count, state.guardian_count, state.boat = false, 0, 0, false
    state.permadeath, state.view = false, "blind"
    sync()
    assert(a.CurrentStage==1 and c.CurrentStage==0 and not find("permadeath").Active, "rollback")
    assert(check.AvailableChestCount==1 and not find("show_va2").Active and find("show_va1").Active, "blind map")
    state.travel_mode, state.view, state.airship, state.boat = "free", "developer", true, true
    state["recruit_"..id] = "Example room"
    sync()
    assert(find("travel_line").BadgeText=="Free travel" and find("detail_recruit_"..id).BadgeText=="Example room", "free and developer")
    state.view, state.travel_mode = "standard", "legacy"
    sync()
    assert(find("detail_recruit_"..id).BadgeText=="Hidden" and find("guard_title").BadgeText:find("Legacy"), "spoiler clear")
    local fortress = find("@Pirates' Fortress/Defeat the fortress guardian")
    assert(not find("fortress_available").Active, "older runtime exposed a fortress guardian")
    state.travel_mode, state.boat = "progressive", true
    state.fortress_available, state.fortress_defeated = true, false
    state.recruit_total_vb8, state.recruit_done_vb8 = 3, 0
    sync()
    assert(find("fortress_available").Active and fortress.AvailableChestCount == 1, "fortress guardian missing")
    for n=1,3 do
        assert(find("offer_vb8_"..n).Active, "fortress recruit missing")
        assert(find("@Pirates' Fortress/Recruit "..n).AvailableChestCount == 1, "fortress recruit already cleared")
    end
    state.fortress_defeated, state.recruit_done_vb8, state.boss_count = true, 1, 1
    sync()
    assert(fortress.AvailableChestCount == 0 and find("boss_count").BadgeText == "1", "fortress victory missing")
    assert(find("@Pirates' Fortress/Recruit 1").AvailableChestCount == 0 and
        find("@Pirates' Fortress/Recruit 2").AvailableChestCount == 1, "fortress recruits should clear independently")
    state.view, state.fortress_defeated = "blind", false
    sync()
    assert(not find("show_vb8").Active and fortress.AvailableChestCount == 1, "fortress blind view or rollback failed")
    state.here = "vb8"
    sync()
    assert(find("show_vb8").Active and find("where").BadgeText == "Pirates' Fortress", "fortress visit did not reveal the map marker")
    state.active = false
    update(store)
    assert(not a.IgnoreUserInput and not live, "manual controls")
    set("seal1",true)
    set("seal2",true)
    manual()
    assert(find("soul_level").BadgeText=="2/4", "manual spell level")
    set("seal1",false)
    set("seal2",false)
    set("permadeath",true)
    c.CurrentStage = 2
    manual()
    assert(find("fighter_count").BadgeText=="3/75" and find("fallen_total").BadgeText:find("1"), "manual totals")
    set("permadeath",false)
    changed("permadeath")
    manual()
    assert(c.CurrentStage==1 and find("fighter_count").BadgeText=="3/75", "manual mode switch")
end
local passed, failure = pcall(exercise)
if passed then print("SOD_TRACKER_TEST_PASS") else print("SOD_TRACKER_TEST_FAIL "..tostring(failure)) end
