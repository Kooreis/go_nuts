local B = {}
local dir = os.getenv("GO_NUTS_SESSION")
local sequence, prefix = 0, tostring(os.time())
local cacheGeneration,cacheRound
local knownCaches,knownClaims={},{}
B.enabled = dir and dir ~= ""

local function lines(name)
    if not B.enabled then return end
    return io.open(dir .. "/" .. name, "rb")
end
local function fields(line)
    local out = {}
    for value in (line:gsub("\r$","") .. "\t"):gmatch("([^\t]*)\t") do out[#out+1] = value end
    return out
end
local function cacheLine(caches,claimed,t)
    if t[1]=="nut" then claimed[t[2]]=tonumber(t[3])
    elseif t[1]=="cache" then
        local x,y,z=tonumber(t[3]),tonumber(t[4]),tonumber(t[5])
        if x and y and z then caches[t[2]]={X=x,Y=y,Z=z,value=tonumber(t[6]) or 1} end
    end
end
local function applyCaches(room,generation)
    if generation~=cacheGeneration then
        local file=lines("caches.tsv")
        if file then
            if tonumber(file:read("*l") or "")==generation then
                local caches,claims={},{}
                for line in file:lines() do cacheLine(caches,claims,fields(line)) end
                knownCaches,knownClaims=caches,claims
                cacheGeneration,cacheRound=generation,room.round
            end
            file:close()
        end
    elseif cacheGeneration then cacheRound=room.round end
    if cacheRound==room.round then room.caches,room.claimed=knownCaches,knownClaims end
end
local function write(name, data, replace)
    local path = dir .. "/" .. name
    local f = io.open(path .. ".tmp","wb")
    if not f then return false end
    f:write(data, "\n"); f:close()
    if replace then os.remove(path) end
    return os.rename(path .. ".tmp", path) ~= nil
end

function B.read()
    local file = lines("world.tsv")
    if not file then return end
    local r = {players={}, claimed={}, caches={}}
    local generation
    for line in file:lines() do
        local t = fields(line)
        if t[1] == "room" then
            r.phase, r.map, r.left, r.quota = t[2], tonumber(t[3]), tonumber(t[4]), tonumber(t[5])
            r.id, r.host, r.round = tonumber(t[6]), tonumber(t[7]), tonumber(t[10])
            generation=tonumber(t[11])
        elseif t[1] == "p" and tonumber(t[2]) then
            r.players[tonumber(t[2])] = {id=tonumber(t[2]),name=t[3],status=t[4],X=tonumber(t[5]),Y=tonumber(t[6]),
                Z=tonumber(t[7]),yaw=tonumber(t[8]),nuts=tonumber(t[9]),stamina=tonumber(t[10]),action=t[11],ready=t[12]=="1",
                mouth=tonumber(t[14]) or 0,mouthGold=t[15]=="1",stash=tonumber(t[16]) or 0,skills={}}
            if t[17] then
                local stats=r.players[tonumber(t[2])].skills
                for rank in t[17]:gmatch("%d+") do stats[#stats+1]=tonumber(rank) end
            end
        else cacheLine(r.caches,r.claimed,t) end
    end
    file:close()
    if r.phase and r.round and r.left and r.id and r.host and r.map then
        if generation then applyCaches(r,generation) end
        return r
    end
end
function B.target()
    local f=lines("spectate.tsv")
    if not f then return 0 end
    local t=fields(f:read("*l") or "")
    f:close()
    return tonumber(t[2]) or 0
end
function B.command(action,...)
    sequence=sequence+1
    local args={action,...}
    return write(("game-%s-%09d.cmd"):format(prefix,sequence),table.concat(args,"\t"),false)
end
function B.pose(p,yaw,nuts,stamina,action)
    sequence=sequence+1
    return write("pawn.tsv",("%d\t%.2f\t%.2f\t%.2f\t%.2f\t%d\t%.1f\t%s"):format(sequence,p.X,p.Y,p.Z,yaw,nuts,stamina,action),true)
end
function B.signal(name,value) return write(name,value,true) end
function B.focus()
    local file=lines("branch-focus.tsv")
    if not file then return end
    local id=tonumber(file:read("*l") or "")
    file:close()
    return id
end
function B.discard(name) if B.enabled then os.remove(dir.."/"..name) end end
function B.branchBoards()
    local file=lines("branch-boards.tsv")
    local boards={}
    if not file then return boards end
    for line in file:lines() do
        local t=fields(line)
        local x,y,w,h=tonumber(t[2]),tonumber(t[3]),tonumber(t[4]),tonumber(t[5])
        if x and y and w and h and t[7] then boards[#boards+1]={t[1],x,y,w,h,t[6]=="1",t[7]} end
    end
    file:close()
    return boards
end
return B
