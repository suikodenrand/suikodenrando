-- Stars of Destiny. State is supplied exclusively by the local UAT backend.
Tracker:AddLayouts("layouts.json")
ScriptHost:LoadScript("data.lua")
local variant = Tracker.ActiveVariantUID
local cached, live, working, developer = {}, false, false, false
local function find(code)
    if cached[code] == nil then
        cached[code] = Tracker:FindObjectForCode(code)
        if not cached[code] then error("Unknown tracker entry "..code) end
    end
    return cached[code]
end
local function enabled(v) return v == true or v == 1 end
local function set(code, value)
    local o = find(code)
    if o.Active ~= value then o.Active = value end
end
local function overlay(code, value, color, size)
    local o = find(code)
    o:SetOverlayFontSize(size or 14)
    o:SetOverlayAlign("center")
    o:SetOverlayColor(color or "#e8f4ff")
    o:SetOverlay(tostring(value or ""))
end
local function clearDetails()
    if not developer then return end
    for code in pairs(SOD.details) do overlay(code, "Hidden", "#9cb8ce", 12) end
    developer = false
end
local function lockInputs(locked)
    for _,id in ipairs(SOD.fighters) do find("fighter_"..id).IgnoreUserInput = locked end
    for _,code in ipairs(SOD.keys) do find(code).IgnoreUserInput = locked end
    for code in pairs(SOD.milestone_boss) do find(code).IgnoreUserInput = locked end
    for _,code in ipairs({"permadeath","kwaba_pass","boat","airship"}) do find(code).IgnoreUserInput = locked end
end
-- The finale mirrors the main controls. These are static images so a click
-- cannot set a guardian or a travel item independently of the actual unlock.
local function mirror(code, on, art)
    find(code).Icon = ImageReference:FromPackRelativePath("panels/"..(art or code)..(on and "" or "_off")..".png")
end
local lastMode, starters = "progressive", {}
local function routes(mode, core, wide)
    local free = mode == "free" or mode == "legacy"
    set("wide_travel", mode == "progressive" and enabled(wide))
    local boat, flight = find("boat").Active, find("airship").Active
    overlay("travel_line",free and "Free travel" or (flight and "Airship unlocked" or (boat and "Boat unlocked" or "On foot")), "#90d7f8",13)
    overlay("route_title",free and "Free travel  /  No keys needed" or (core == nil and "Travel access" or "Travel items"), "#ffcf54",15)
    mirror("route_pass",not free and find("kwaba_pass").Active)
    mirror("route_boat",not free and boat)
    -- Older providers and manual controls only know whether flight is available.
    if core == nil and not free then
        mirror("route_core",flight,"route_flight")
    else
        mirror("route_core",not free and enabled(core))
    end
end
local function status(text)
    lockInputs(false)
    set("online",false)
    overlay("link",text,"#ffcf54")
    overlay("where","",nil)
    clearDetails()
    if live then
        lastMode = "progressive"
        for _,k in ipairs({"airship","boat","kwaba_pass"}) do set(k,false) end
    end
    routes(lastMode)
    live = false
end
local function travel(mode, count, rank, core, wide)
    if not rank then
        rank = 0
        for _,needed in ipairs(SOD.spells) do if count >= needed then rank=rank+1 end end
    end
    overlay("soul_level",rank.."/4","#e1baff",15)
    overlay("soul_title","Soul Eater     /     Level "..rank,"#e1baff",15)
    for i=1,4 do mirror("soul_"..i,i<=rank) end
    routes(mode,core,wide)
    local guarded = mode ~= "legacy"
    overlay("guard_title",guarded and ("Guardians   "..count.." / 7") or "Legacy save  /  No guardians","#ffcf54",15)
    for i=1,7 do mirror("guard_"..i,guarded and find("seal"..i).Active) end
end
local function summary(joined, lost, field, deaths, known)
    local living = joined-lost
    overlay("fighter_count",joined.."/75","#ffe385",15)
    overlay("joined_total","Recruited   "..joined.." / 75","#ffe385",15)
    overlay("field_total",field and ("Found   "..field.." / 73") or ("Remaining   "..(75-joined)),"#a9dfff",15)
    overlay("living_total","Alive   "..living,"#79efc4",15)
    overlay("fallen_total",deaths and ("Fallen   "..lost) or "Fallen   —",deaths and "#ff9c97" or "#93abc2",15)
    overlay("roster_line",deaths and ("Alive  "..living.."     Fallen  "..lost) or
        (known and "Permadeath off" or "Mode unknown  /  pre-r40"), deaths and "#ffaca4" or "#a6c3da",13)
end
local function apply(store)
    local function read(k) return store:ReadVariable(k) end
    if not enabled(read("active")) then status("Waiting for a save") return end
    if read("campaign") ~= variant then
        status("Load Seven Seals")
        return
    end
    local view, here = read("view"), read("here")
    local blind = view == "blind"
    if not live then lockInputs(true) end
    live = true
    overlay("link",view == "developer" and "LIVE     /     SPOILERS" or (blind and "LIVE     /     BLIND" or "LIVE     /     STANDARD"),
            view == "developer" and "#ffb462" or "#77efd1")
    set("online", true)
    local current = "Overworld"
    for _,k in ipairs(SOD.keys) do set(k,enabled(read(k))) end
    for _,k in ipairs({"airship","boat","kwaba_pass"}) do set(k,enabled(read(k))) end
    set("fortress_available",enabled(read("fortress_available")))
    for _,k in ipairs(SOD.totals) do overlay(k,tonumber(read(k)) or 0,"#ffe385",18) end
    for code in pairs(SOD.milestone_boss) do
        local done = enabled(read(code))
        set(code,done)
    end
    local deaths, joined, lost = enabled(read("permadeath")), 0, 0
    local known = read("permadeath") ~= nil
    lastMode = read("travel_mode") or "progressive"
    starters = {}
    for _,id in ipairs(SOD.fighters) do
        local code = "fighter_"..id
        local taken = enabled(read(code))
        local dead = taken and enabled(read("lost_"..id)) and (deaths or not known)
        local stage = dead and 2 or (taken and 1 or 0)
        local o = find(code)
        if o.CurrentStage ~= stage then o.CurrentStage = stage end
        starters[id] = taken and enabled(read("starter_"..id))
        overlay(code,starters[id] and "S" or "", "#ffda6d",12)
        o:SetOverlayAlign("right")
        if taken then joined=joined+1 end
        if dead then lost=lost+1 end
    end
    deaths = deaths or lost > 0
    set("permadeath",deaths)
    summary(joined,lost,tonumber(read("field_count")),deaths,known)
    travel(lastMode,tonumber(read("key_count")) or 0,tonumber(read("soul_level")), read("wind_rune_core"), read("wide_travel"))
    local offers = {}
    for site,aliases in pairs(SOD.areas) do
        local visited, count, done = false, 0, 0
        for _,a in ipairs(aliases) do
            if a == here then current = SOD.names[site] end
            visited = visited or enabled(read("seen_"..a)) or a == here
            count = count + (tonumber(read("recruit_total_"..a)) or 0)
            done = done + (tonumber(read("recruit_done_"..a)) or 0)
        end
        set("show_"..site, not blind or visited)
        for i=1,4 do
            local code = "offer_"..site.."_"..i
            set(code, i<=count)
            offers[code] = i == 4 and done >= count or (i < 4 and i <= done)
        end
    end
    overlay("where",current,"#e8f4ff",13)
    for path,code in pairs(SOD.checks) do
        local opened = offers[code]
        if opened == nil then opened = enabled(read(code)) end
        local section = find(path)
        local remaining = opened and 0 or 1
        if section.AvailableChestCount ~= remaining then section.AvailableChestCount = remaining end
    end
    if view == "developer" then
        developer = true
        for code,variable in pairs(SOD.details) do
            local detail = tostring(read(variable) or "")
            if #detail > 48 then
                local p = detail:find(" / Late offer")
                if p and p < 48 then detail = detail:sub(1,p-1) end
            end
            overlay(code,detail,"#b1f4df",#detail > 48 and 10 or 12)
        end
    else clearDetails() end
end

local function update(store)
    working = true
    Tracker.BulkUpdate = true
    local ok, message = pcall(apply,store)
    Tracker.BulkUpdate = false
    working = false
    if not ok then
        status("Tracker error")
        print("Stars of Destiny: "..tostring(message))
    end
end

local function manual()
    if live or working then return end
    working = true
    local keys, fighters, bosses, chests = 0,0,0,0
    for _,code in ipairs(SOD.keys) do if find(code).Active then keys = keys+1 end end
    local deaths, lost, starts = find("permadeath").Active, 0, 0
    for _,id in ipairs(SOD.fighters) do
        local code = "fighter_"..id
        local o = find(code)
        local stage = o.CurrentStage
        if stage == 2 and not deaths then
            -- In a regular manual game the next click after joined clears it.
            stage = 0
            o.CurrentStage = 0
        end
        if stage > 0 then fighters = fighters+1 end
        if stage == 2 then lost = lost+1 end
        if stage == 0 then starters[id] = nil end
        if starters[id] then starts=starts+1 end
        overlay(code,starters[id] and "S" or "", "#ffda6d",12)
        o:SetOverlayAlign("right")
    end
    for code,boss in pairs(SOD.milestone_boss) do
        if boss and find(code).Active then bosses=bosses+1 end
    end
    for path,code in pairs(SOD.checks) do
        if code:sub(1,6) == "chest_" and find(path).AvailableChestCount == 0 then chests=chests+1 end
    end
    if lastMode ~= "legacy" then bosses=bosses+keys end
    summary(fighters,lost,starts==2 and fighters-starts or nil,deaths,true)
    travel(lastMode,keys)
    for k,value in pairs({key_count=keys,boss_count=bosses,chest_count=chests}) do
        overlay(k,value,"#ffe385",18)
    end
    working = false
end
status("Manual   /   UAT offline")
manual()
ScriptHost:AddVariableWatch("Stars of Destiny", SOD.watch, update)
local dirty = true
local milestonePaths = {}
for path,code in pairs(SOD.checks) do
    if SOD.milestone_boss[code] ~= nil then milestonePaths[code] = path end
end
ScriptHost:AddOnLocationSectionChangedHandler("Stars map",function(section)
    if working or live then return end
    local code = SOD.checks["@"..section.FullID]
    if code and milestonePaths[code] then set(code,section.AvailableChestCount==0) end
    dirty = true
end)
local function changed(code)
    if working or live then return end
    if code == "permadeath" and not find(code).Active then
        -- Turning the rule off keeps every recruit who was collected.
        for _,id in ipairs(SOD.fighters) do
            local o = find("fighter_"..id)
            if o.CurrentStage == 2 then o.CurrentStage = 1 end
        end
    end
    if milestonePaths[code] then
        local section = find(milestonePaths[code])
        local remaining = find(code).Active and 0 or 1
        if section.AvailableChestCount ~= remaining then section.AvailableChestCount = remaining end
    end
    dirty = true
end
local function watch(code)
    ScriptHost:AddWatchForCode("Stars progress "..code,code,function() changed(code) end)
end
for _,code in ipairs({"permadeath","kwaba_pass","boat","airship"}) do watch(code) end
for code in pairs(milestonePaths) do watch(code) end
for _,code in ipairs(SOD.keys) do watch(code) end
for _,id in ipairs(SOD.fighters) do watch("fighter_"..id) end
local elapsed, startup = 0, true
ScriptHost:AddOnFrameHandler("Stars link",function(dt)
    -- PopTracker restores its own autosave after init.lua. Discard old spoiler
    -- overlays even if this copy is offline when the pack is first opened.
    if startup then
        startup = false
        if not developer then
            developer = true
            clearDetails()
        end
        if not live then status("Manual   /   UAT offline") end
    end
    if dirty and not live then dirty = false manual() end
    elapsed = elapsed + dt
    if elapsed < 1 then return end
    elapsed = 0
    if live and AutoTracker:GetConnectionState("UAT") < 2 then status("Disconnected") end
end)
