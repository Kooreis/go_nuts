local U=require("UEHelpers")
local F={}
local ink={R=0,G=0,B=0,A=0}
local zero={X=0,Y=0,Z=0}
local function live(o) return o and o:IsValid() end
local function round(x) return math.floor(x+0.5) end
local function distance(a,b) return (a.X-b.X)^2+(a.Y-b.Y)^2+(a.Z-b.Z)^2 end
local function trace(p,a,b)
    local h={}
    if U.GetKismetSystemLibrary():LineTraceSingle(p,a,b,0,true,{p},0,h,true,ink,ink,0) and
        h.bBlockingHit and h.Distance>0.5 then return h end
end
F.trace=trace
local function desc(hit)
    local comp=hit.Component:Get()
    if not live(comp) then return "" end
    local n=comp:GetFullName()
    if comp:IsA(StaticFindObject("/Script/Engine.StaticMeshComponent")) then
        local mesh=comp.StaticMesh
        if live(mesh) then n=n.." "..mesh:GetFullName() end
    end
    return n:lower()
end
local function reliable(hit,tree)
    if not hit then return false end
    local n=desc(hit)
    if n:find("water") or n:find("pickup") or n:find("squirrelplayer") or n:find("trigger") or n:find("leaf")
        or n:find("leaves") or n:find("hedge") or n:find("grasspatch") or n:find("bush") then return false end
    if tree then
        return math.abs(hit.ImpactNormal.Z)<0.68 and (n:find("tree") or n:find("trunk") or n:find("branch") or n:find("oak"))
    end
    return hit.ImpactNormal.Z>0.77
end
local function nutData()
    return StaticFindObject("/Game/Blueprints/InventorySystems/ItemData/ID_Acorn.ID_Acorn")
end
local function cacheActor(p,pos)
    local inv=p.InventoryComp
    local data=nutData()
    if not live(inv) or not live(data) or not live(inv.ItemDataBase) then return end
    local transform={Translation=pos,Rotation={X=0,Y=0,Z=0,W=1},Scale3D={X=1,Y=1,Z=1}}
    local a=inv.ItemDataBase:SpawnItem(p,data,1,transform,0,false,zero,nil)
    if live(a) then a.CanPickUp=false; return a end
end
local function embed(a,hit)
    local center,extent={},{}
    U.GetKismetSystemLibrary():GetComponentBounds(a.Mesh,center,extent,{})
    local pos=a:K2_GetActorLocation()
    local normal,site=hit.ImpactNormal,hit.ImpactPoint
    if not center.X or not extent.X then return pos end
    local radius=math.abs(normal.X)*extent.X+math.abs(normal.Y)*extent.Y+math.abs(normal.Z)*extent.Z
    local inset=radius*0.52
    local out={X=site.X+normal.X*inset+pos.X-center.X,Y=site.Y+normal.Y*inset+pos.Y-center.Y,Z=site.Z+normal.Z*inset+pos.Z-center.Z}
    a:K2_SetActorLocation(out,false,{},true)
    return out
end
local function spatialId(kind,pos)
    return ("%s_%d_%d_%d"):format(kind,round(pos.X/4),round(pos.Y/4),round(pos.Z/4))
end
local function plant(s,p,hit,tree)
    if not reliable(hit,tree) then return end
    local id=spatialId(tree and "tree" or "soil",hit.ImpactPoint)
    if s.coords[id] then return end
    local a=cacheActor(p,hit.ImpactPoint)
    if not a then return end
    local pos=embed(a,hit)
    s.coords[id],s.actors[id]=pos,a
    if s.bridge then s.bridge.command("seed",id,round(pos.X),round(pos.Y),round(pos.Z)) end
    if tree then s.treeCount=s.treeCount+1 else s.groundCount=s.groundCount+1 end
end
local function groundCell(s,p,fx,fy,z)
    local key=fx.."_"..fy.."_"..math.floor(z/1200)
    if s.cells[key] then return end
    s.cells[key]=true
    local x=fx*430+100+((fx*137+fy*83)%230)
    local y=fy*430+100+((fx*59+fy*109)%230)
    local h=trace(p,{X=x,Y=y,Z=z+280},{X=x,Y=y,Z=z-1400})
    plant(s,p,h,false)
end
local function populate(s,p,origin)
    local x,y=math.floor(origin.X/430),math.floor(origin.Y/430)
    for dx=-2,2 do for dy=-2,2 do
        groundCell(s,p,x+dx,y+dy,origin.Z)
    end end
    -- Trace sideways onto real trunk collision. Tree caches sit in the bark.
    for _,tree in ipairs(FindAllOf("BP_BaseTree_C") or {}) do
        if live(tree) then
            local base=tree:K2_GetActorLocation()
            local key="trunk"..spatialId("",base)
            if distance(base,origin)<2400^2 and not s.cells[key] then
                s.cells[key]=true
                for i=1,3 do
                    local angle=(round(base.X)+i*137)*math.pi/180
                    local h=55+i*65
                    local target={X=base.X,Y=base.Y,Z=base.Z+h}
                    local outside={X=base.X+math.cos(angle)*300,Y=base.Y+math.sin(angle)*300,Z=target.Z}
                    plant(s,p,trace(p,outside,target),true)
                end
            end
        end
    end
end

local wildlife={"BP_AIBase_C","BP_Dog_C","BP_Hedgehog_C","BP_Ducks_C","BP_Duckling_C","BP_BeachBird_C","BP_BeachBird_Individual_C","BP_BeachBird_Golden_C","BP_BeachBirdCrowd_C"}
local npcClasses,handled
local function suppress(a)
    if not live(a) or not a:GetFullName():find(":PersistentLevel.",1,true) then return 0 end
    local address=a:GetAddress()
    if handled[address] and a.bHidden then return 0 end
    a:SetActorHiddenInGame(true)
    a:SetActorEnableCollision(false)
    a:SetActorTickEnabled(false)
    for _,path in ipairs({"/Script/UMG.WidgetComponent","/Script/Engine.TextRenderComponent"}) do
        local cls=StaticFindObject(path)
        local label=live(cls) and a:GetComponentByClass(cls)
        if live(label) then label:SetVisibility(false,true);label:SetHiddenInGame(true,true) end
    end
    local first=not handled[address]
    handled[address]=true
    return first and 1 or 0
end
local function removeNpcs(playing)
    if not npcClasses then
        npcClasses={}
        for _,cls in ipairs(FindAllOf("BlueprintGeneratedClass") or {}) do
            local name=cls:GetFName():ToString()
            if name:match("^BP_NPC_") or name:match("^BP_Turtle") then npcClasses[name]=true end
        end
        for _,name in ipairs(wildlife) do npcClasses[name]=true end
    end
    local removed=0
    for name in pairs(npcClasses) do
        for _,a in ipairs(FindAllOf(name) or {}) do
            removed=removed+suppress(a)
        end
    end
    if playing then
        for _,a in ipairs(FindAllOf("SkeletalMeshActor") or {}) do
            if live(a) then
                local asset=a.SkeletalMeshComponent:GetSkeletalMeshAsset()
                if live(asset) then
                    local name=asset:GetFullName():lower()
                    if name:match("/characters/") and not name:match("/frankensquirrel%.") then removed=removed+suppress(a) end
                end
            end
        end
    end
    if removed>0 then print("[GoNuts] suppressed "..removed.." NPC actors and attached labels\n") end
end

function F.new(bridge)
    npcClasses,handled=nil,{}
    return {bridge=bridge,actors={},coords={},cells={},pending={},credited={},groundCount=0,treeCount=0,nextScan=0,nextPlants=0}
end
function F.update(s,room,p,time,playing)
    local pos=p:K2_GetActorLocation()
    if time>=s.nextScan then
        removeNpcs(playing); s.nextScan=time+3
    end
    if not playing then return end
    if time>=s.nextPlants and room.id==room.host then
        local before=s.groundCount+s.treeCount
        populate(s,p,pos)
        for _,peer in pairs(room.players) do
            if peer.id~=room.id and peer.status=="alive" and peer.X and (peer.X~=0 or peer.Y~=0) then populate(s,p,peer) end
        end
        if before~=s.groundCount+s.treeCount then
            print(("[GoNuts] caches on verified surfaces soil=%d bark=%d\n"):format(s.groundCount,s.treeCount))
        end
        s.nextPlants=time+1.5
    end
    for id,site in pairs(room.caches) do s.coords[id]=site end
    for id,site in pairs(s.coords) do
        local a=s.actors[id]
        local owner=room.claimed[id]
        if owner then
            if live(a) then a:K2_DestroyActor() end
            s.actors[id]=nil
            if owner==room.id and not s.credited[id] then
                -- Match banking is independent from free retail backpack slots.
                p.InventoryComp:TryAddItem(nutData(),1,false)
                s.credited[id]=true
            end
        elseif distance(site,pos)<2500^2 then
            if not live(a) then a=cacheActor(p,site);s.actors[id]=a end
            if live(a) and room.players[room.id].status=="alive" and distance(site,pos)<49^2
                and time>(s.pending[id] or -1) then
                if s.bridge then s.bridge.command("pickup",id) else room.claimed[id]=room.id end
                s.pending[id]=time+0.6
            end
        elseif live(a) then a:K2_DestroyActor();s.actors[id]=nil end
    end
end
function F.clear(s)
    if not s then return end
    for _,a in pairs(s.actors) do if live(a) then a:K2_DestroyActor() end end
end
return F
