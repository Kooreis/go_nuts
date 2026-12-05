local UE = require("UEHelpers")
local park = "/Game/Maps/Mainlevel3"
local itemRoot = "/Game/Blueprints/InventorySystems/ItemData/"

local function setting(key, default, min, max)
    local n = math.floor(tonumber(os.getenv(key)) or default)
    return math.max(min, math.min(n, max))
end

local duration = setting("GO_NUTS_SECONDS", 180, 5, 3600)
local quota = setting("GO_NUTS_QUOTA", 12, 1, 100)
local phase, remaining, held = "waiting", duration, 0
local entered, requested, busy = false, true, false
local deadline, round, baseline, lastTime = 0, 0, 0, 0
local items, planted = {}, {}
local lastLine, lastLog, lastError = "", 0, ""
local fog, originalDensity, lastWeather, lastSearch
local sawIntroJump, playableSince, viewOrigin = false, nil, nil
local introReleasedAt, airborneAfterIntro = nil, false

local function valid(obj)
    return obj and obj:IsValid()
end

local function emit()
    local line = ("state %s %d %d %d %d"):format(phase, remaining, duration, held, quota)
    local now = os.time()
    if line ~= lastLine or now - lastLog >= 2 then
        print("[GoNuts] " .. line .. "\n")
        lastLine, lastLog = line, now
    end
end

local function findNuts()
    for _, key in ipairs({"Acorn", "Walnut", "Almond"}) do
        local name = "ID_" .. key
        if not valid(items[key]) then
            items[key] = StaticFindObject(itemRoot .. name .. "." .. name)
        end
    end
    return valid(items.Acorn)
end

local function possessions(inventory)
    local n = 0
    for _, item in pairs(items) do
        if valid(item) then n = n + inventory:GetItemCount(item, true) end
    end
    return n
end

local color = {R=0, G=0, B=0, A=0}
local zero = {X=0, Y=0, Z=0}
local function plant(pawn, database, origin, x, y, amount)
    local hit = {}
    local high = {X=x, Y=y, Z=origin.Z + 180}
    local low = {X=x, Y=y, Z=origin.Z - 1100}
    if not UE.GetKismetSystemLibrary():LineTraceSingle(pawn, high, low, 0, false, {},
            0, hit, true, color, color, 0) then return false end
    if hit.ImpactNormal.Z < 0.6 then return false end
    local pos = {X=x, Y=y, Z=hit.ImpactPoint.Z + 8}
    local transform = {Translation=pos, Rotation={X=0,Y=0,Z=0,W=1}, Scale3D={X=1,Y=1,Z=1}}
    -- EPickupMoveMode::Static leaves the nut at its cache until collected.
    local actor = database:SpawnItem(pawn, items.Acorn, amount, transform, 0, false, zero, nil)
    if not valid(actor) then return false end
    planted[#planted + 1] = actor
    return true
end

local function scatter(pawn)
    for _, actor in ipairs(planted) do
        if valid(actor) then actor:K2_DestroyActor() end
    end
    planted = {}
    local origin = pawn:K2_GetActorLocation()
    local database = pawn.InventoryComp.ItemDataBase
    if not valid(database) then return 0 end
    local number = math.min(18, math.max(5, quota + 3))
    local stack = math.ceil((quota + 3) / number)
    for i = 1, number * 4 do
        local angle = i * 2.399963 + round * 0.61
        local radius = 220 + math.sqrt(((i - 1) % number + 1) / number) * 850
        plant(pawn, database, origin, origin.X + math.cos(angle)*radius,
            origin.Y + math.sin(angle)*radius, stack)
        if #planted >= number then break end
    end
    return #planted
end

local function gather(pawn)
    local pos = pawn:K2_GetActorLocation()
    for i = #planted, 1, -1 do
        local actor = planted[i]
        if valid(actor) then
            local nut = actor:K2_GetActorLocation()
            local d2 = (nut.X-pos.X)^2 + (nut.Y-pos.Y)^2 + (nut.Z-pos.Z)^2
            if d2 <= 65^2 and actor.CanPickUp and actor:AddToServerInventory(pawn) then
                if valid(actor) then actor:K2_DestroyActor() end
                table.remove(planted, i)
            end
        else
            table.remove(planted, i)
        end
    end
end

local function weather(now, world, pawn)
    if not valid(fog) and now ~= lastSearch then
        lastSearch = now
        for _, component in ipairs(FindAllOf("ExponentialHeightFogComponent") or {}) do
            if valid(component) and component:GetFullName():find(":PersistentLevel.", 1, true) then
                fog, originalDensity, lastWeather = component, component.FogDensity, nil
                print("[GoNuts] park fog " .. component:GetFullName() .. "\n")
                break
            end
        end
        if not valid(fog) then
            local cls = StaticFindObject("/Script/Engine.ExponentialHeightFog")
            local actor = world:SpawnActor(cls, pawn:K2_GetActorLocation(), {Pitch=0,Yaw=0,Roll=0})
            if valid(actor) and valid(actor.Component) then
                fog, originalDensity, lastWeather = actor.Component, 0, nil
                fog:SetFogMaxOpacity(0.72)
                fog:SetFogInscatteringColor({R=0.60, G=0.72, B=0.83, A=1})
                print("[GoNuts] winter fog " .. fog:GetFullName() .. "\n")
            end
        end
    end
    if not valid(fog) then return end
    local amount = 0
    if phase == "lost" then amount = 1
    elseif phase == "playing" then amount = (1 - remaining / duration)^2 end
    if amount ~= lastWeather then
        fog:SetFogDensity(originalDensity + 0.045 * amount)
        lastWeather = amount
    end
end

local function hasControl(pc, pawn, now)
    if round > 0 then return true end
    if pawn.bIsIntroJump then sawIntroJump = true; return false end
    local camera = pc:GetViewTarget()
    if not valid(camera) or camera:GetFullName() ~= pawn:GetFullName() then
        playableSince, viewOrigin = nil, nil
        return false
    end
    if sawIntroJump then
        if not introReleasedAt then introReleasedAt = now end
        if not pawn.OnGround then airborneAfterIntro = true; return false end
        -- OnGround can remain true for the input frame before take-off.
        -- The ground dwell covers low frame rates that miss the airborne samples.
        return airborneAfterIntro or now - introReleasedAt >= 3
    end
    -- A profile can already be past the beach tutorial. Movement confirms that
    -- the pawn is under control on this path, including a jump between samples.
    local p = pawn:K2_GetActorLocation()
    if not playableSince then
        playableSince, viewOrigin = now, {X=p.X,Y=p.Y}
    end
    local input = pawn.MoveInput
    return now - playableSince >= 5 and input.X^2 + input.Y^2 > 0.01
        and (p.X-viewOrigin.X)^2 + (p.Y-viewOrigin.Y)^2 > 35^2
end

local function tick()
    local world, pc = UE.GetWorld(), UE.GetPlayerController()
    if not valid(world) or not valid(pc) then return end
    local path = world:GetFullName()
    if path:find("/Game/Maps/MainMenu.", 1, true) then
        if not entered then
            UE.GetGameplayStatics():OpenLevel(world, FName(park), true, "")
            entered = true
        end
        return
    end
    if not path:find(park .. ".", 1, true) then return end
    local pawn = pc:K2_GetPawn()
    if not valid(pawn) or not valid(pawn.InventoryComp) or not findNuts() then return end
    local now = math.max(lastTime, os.time())
    lastTime = now
    if requested and phase ~= "playing" then
        local control = hasControl(pc, pawn, now)
        if not control or not pawn.OnGround then emit(); return end
        local count = scatter(pawn)
        if count == 0 then emit(); return end
        round, baseline = round + 1, possessions(pawn.InventoryComp)
        deadline, remaining, held = now + duration, duration, 0
        phase, requested = "playing", false
        print(("[GoNuts] round %d planted %d caches on %s\n"):format(round, count, path))
    end
    if phase == "playing" then
        remaining = math.max(0, deadline - now)
        if remaining == 0 then
            phase = "lost"
        else
            gather(pawn)
            held = math.max(0, possessions(pawn.InventoryComp) - baseline)
            if held >= quota then phase = "won" end
        end
    end
    emit()
    weather(now, world, pawn)
end

RegisterKeyBind(Key.F7, function()
    if phase ~= "playing" then requested = true end
end)

LoopAsync(250, function()
    if busy then return end
    busy = true
    ExecuteInGameThread(function()
        local ok, err = pcall(tick)
        busy = false
        if not ok and tostring(err) ~= lastError then
            lastError = tostring(err)
            print("[GoNuts] error " .. lastError .. "\n")
        end
    end)
end)
