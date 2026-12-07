local U=require("UEHelpers")
local Carry=require("mouth_carry")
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
local function cacheActor(p,pos,gold)
    if gold then
        local model=Carry.nut(true)
        if not live(model) then return end
        local a=U.GetWorld():SpawnActor(StaticFindObject("/Script/Engine.StaticMeshActor"),pos,{Pitch=0,Yaw=0,Roll=0})
        if not live(a) then return end
        a.StaticMeshComponent:SetMobility(2)
        a.StaticMeshComponent:SetStaticMesh(model)
        a:SetActorEnableCollision(false)
        local light=a:AddComponentByClass(StaticFindObject("/Script/Engine.PointLightComponent"),false,
            {Translation={X=0,Y=0,Z=10},Rotation={X=0,Y=0,Z=0,W=1},Scale3D={X=1,Y=1,Z=1}},false)
        if live(light) then
            light:SetIntensity(320)
            light:SetAttenuationRadius(230)
            light:SetLightColor({R=1,G=.63,B=.12,A=1},false)
            light:SetCastShadows(false)
        end
        return a
    end
    local inv=p.InventoryComp
    local data=nutData()
    if not live(inv) or not live(data) or not live(inv.ItemDataBase) then return end
    local transform={Translation=pos,Rotation={X=0,Y=0,Z=0,W=1},Scale3D={X=1,Y=1,Z=1}}
    local a=inv.ItemDataBase:SpawnItem(p,data,1,transform,0,false,zero,nil)
    if live(a) then a.CanPickUp=false; return a end
end
local function embed(a,hit,gold)
    local center,extent={},{}
    local shape=gold and a.StaticMeshComponent or a.Mesh
    U.GetKismetSystemLibrary():GetComponentBounds(shape,center,extent,{})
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
local bucketSize,drawDistance=600,1950
local function remember(s,id,site)
    if s.coords[id] then return end
    s.coords[id]=site
    local x,y=math.floor(site.X/bucketSize),math.floor(site.Y/bucketSize)
    local key=x.."_"..y
    local bucket=s.buckets[key]
    if not bucket then bucket={};s.buckets[key]=bucket end
    bucket[id]=site
end
local function plant(s,p,hit,tree,gold)
    if not reliable(hit,tree) then return end
    local id=spatialId(gold and "gold" or tree and "tree" or "soil",hit.ImpactPoint)
    if s.coords[id] then return end
    local a=cacheActor(p,hit.ImpactPoint,gold)
    if not a then return end
    local pos=embed(a,hit,gold)
    pos.value=gold and 10 or 1
    remember(s,id,pos)
    s.actors[id]=a
    if s.bridge then s.bridge.command("seed",id,round(pos.X),round(pos.Y),round(pos.Z)) end
    if gold then
        s.goldCount=s.goldCount+1
        print(("[GoNuts Carry] golden acorn in canopy z=%.0f\n"):format(pos.Z))
    elseif tree then s.treeCount=s.treeCount+1 else s.groundCount=s.groundCount+1 end
    return true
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
local function populate(s,p,origin,trees)
    local x,y=math.floor(origin.X/430),math.floor(origin.Y/430)
    for dx=-2,2 do for dy=-2,2 do
        groundCell(s,p,x+dx,y+dy,origin.Z)
    end end
    -- Trace sideways onto real trunk collision. Tree caches sit in the bark.
    local canopy={}
    for _,tree in ipairs(trees) do
        if live(tree) then
            local base=tree:K2_GetActorLocation()
            local key="trunk"..spatialId("",base)
            if s.goldCount<3 and distance(base,origin)<4800^2 and not s.goldTrees[key] then
                local middle,extent={},{}
                tree:GetActorBounds(false,middle,extent,false)
                if extent.Z and extent.Z>=370 then canopy[#canopy+1]={key=key,base=base,middle=middle,extent=extent} end
            end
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
    table.sort(canopy,function(a,b) return a.extent.Z>b.extent.Z end)
    for index=1,math.min(3-s.goldCount,#canopy) do
        local t=canopy[index]
        s.goldTrees[t.key]=true
        local b,e,m=t.base,t.extent,t.middle
        for _,height in ipairs({.94,.86,.78,.70}) do
            local z=m.Z+e.Z*(height*2-1)
            if z>b.Z+480 then
                local found=false
                for direction=1,8 do
                    local angle=direction*math.pi/4
                    local radius=math.max(420,e.X,e.Y)+100
                    if plant(s,p,trace(p,{X=b.X+math.cos(angle)*radius,Y=b.Y+math.sin(angle)*radius,Z=z},
                        {X=b.X,Y=b.Y,Z=z}),true,true) then found=true;break end
                end
                if found then break end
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
    return {bridge=bridge,actors={},coords={},buckets={},cells={},pending={},claimed={},groundCount=0,treeCount=0,goldCount=0,goldTrees={},nextScan=0,nextPlants=0,scans=0}
end
function F.update(s,room,p,time,playing)
    local pos=p:K2_GetActorLocation()
    if time>=s.nextScan then
        removeNpcs(playing)
        s.scans=s.scans+1
        s.nextScan=time+(s.scans<3 and 2 or 7)
    end
    if not playing then return end
    if time>=s.nextPlants and room.id==room.host then
        local before=s.groundCount+s.treeCount
        local trees=FindAllOf("BP_BaseTree_C") or {}
        populate(s,p,pos,trees)
        for _,peer in pairs(room.players) do
            if peer.id~=room.id and peer.status=="alive" and peer.X and (peer.X~=0 or peer.Y~=0) then populate(s,p,peer,trees) end
        end
        if before~=s.groundCount+s.treeCount then
            print(("[GoNuts] caches on verified surfaces soil=%d bark=%d\n"):format(s.groundCount,s.treeCount))
        end
        s.nextPlants=time+1.5
    end
    if room.caches~=s.snapshot then
        for id,site in pairs(room.caches) do remember(s,id,site) end
        s.snapshot=room.caches
    end
    local me=room.players[room.id]
    local skill=me.skills and me.skills[1] or 0
    local capacity=math.min(5,1+skill)
    local reach=skill==5 and 72 or 49
    for id,a in pairs(s.actors) do
        if room.claimed[id] or distance(pos,s.coords[id])>drawDistance^2 then
            if live(a) then a:K2_DestroyActor() end
            s.actors[id]=nil
        end
    end
    local bx,by=math.floor(pos.X/bucketSize),math.floor(pos.Y/bucketSize)
    local span=math.ceil(drawDistance/bucketSize)
    for x=bx-span,bx+span do for y=by-span,by+span do
        local bucket=s.buckets[x.."_"..y]
        if bucket then for id,site in pairs(bucket) do
        local a=s.actors[id]
        local owner=room.claimed[id]
        if owner then
            if owner==room.id and site.value==10 and not s.claimed[id] then
                s.claimed[id]=true
                local path="/Game/Sounds/MetaSounds/MS_Goldenacornpickup.MS_Goldenacornpickup"
                local cue=StaticFindObject(path)
                if not live(cue) then cue=LoadAsset(path) end
                if live(cue) then U.GetGameplayStatics():PlaySound2D(p,cue,.68,1,0,nil,nil,false) end
            end
        elseif distance(site,pos)<drawDistance^2 then
            if not live(a) then a=cacheActor(p,site,site.value==10);s.actors[id]=a end
            if live(a) and me.status=="alive" and (me.mouth or 0)<capacity and distance(site,pos)<reach^2
                and time>(s.pending[id] or -1) then
                if s.bridge then s.bridge.command("pickup",id)
                else
                    room.claimed[id]=room.id
                    me.mouth=(me.mouth or 0)+1
                    me.mouthGold=me.mouthGold or site.value==10
                    me.mouthValue=(me.mouthValue or 0)+(site.value or 1)
                end
                s.pending[id]=time+0.6
            end
        end
        end end
    end end
end
function F.clear(s)
    if not s then return end
    for _,a in pairs(s.actors) do if live(a) then a:K2_DestroyActor() end end
end
return F
