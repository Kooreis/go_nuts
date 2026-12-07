local U=require("UEHelpers")
local B=require("room_bridge")
local M={}
local map="/Game/Maps/Island_Creative"
local center={X=-4650,Y=4650,Z=890}
local meshBase="/Game/Art/3D/"
local scene,travel
local perFrame=false
local walkInTime=1.24
local tan=math.tan(math.rad(55)/2)
local function valid(a) return a and a:IsValid() end
local function vec(x,y,z) return {X=x,Y=y,Z=z} end
local function rot(y,p,r) return {Yaw=y or 0,Pitch=p or 0,Roll=r or 0} end
local function asset(path)
    local object=StaticFindObject(path)
    return valid(object) and object or LoadAsset(path)
end
local function shipped(folder,name) return asset(meshBase..folder.."/"..name.."."..name) end
local function actor(s,typeName,p,r)
    local a=s.world:SpawnActor(StaticFindObject("/Script/Engine."..typeName),p,r or rot())
    if not valid(a) then error("Could not spawn "..typeName) end
    s.actors[a]=true
    return a
end
local function place(a,p,r) a:K2_SetActorLocationAndRotation(p,r or rot(),false,{},true) end
local function mesh(s,object,p,hx,hy,hz,r)
    local m=actor(s,"StaticMeshActor",p)
    local c=m.StaticMeshComponent
    c:SetMobility(2)
    assert(c:SetStaticMesh(object),"Could not set the branch mesh")
    m:SetActorEnableCollision(false)
    local origin,extent={},{}
    m:GetActorBounds(false,origin,extent,false)
    local bound=assert(extent.Z and extent,"Missing mesh bounds")
    local scale=vec(hx/math.max(1,bound.X),hy/math.max(1,bound.Y),hz/math.max(1,bound.Z))
    m:SetActorScale3D(scale)
    place(m,p,r)
    m:GetActorBounds(false,origin,extent,false)
    place(m,vec(2*p.X-origin.X,2*p.Y-origin.Y,2*p.Z-origin.Z),r)
    return m
end
local function screen(s,x,y,depth)
    local units=depth*tan/640
    return vec(s.cameraPos.X+depth,s.cameraPos.Y+(x-640)*units,s.cameraPos.Z+(360-y)*units)
end
local transform={Rotation={X=0,Y=0,Z=0,W=1},Translation=vec(0,0,0),Scale3D=vec(1,1,1)}
local function lettering(a,pos,label,size,color)
    local c=a:AddComponentByClass(StaticFindObject("/Script/Engine.TextRenderComponent"),false,transform,false)
    assert(valid(c),"Could not add world-space lettering")
    c:K2_SetWorldLocationAndRotation(pos,rot(180),false,{},true)
    c:SetWorldScale3D(vec(1,1,1))
    c:SetHorizontalAlignment(1)
    c:SetVerticalAlignment(1)
    c:SetWorldSize(size)
    c:SetTextRenderColor(color)
    c:K2_SetText(FText(label))
    c:SetCastShadow(false)
    return c
end
local shadow={R=68,G=43,B=28,A=255}
local rim={R=208,G=166,B=111,A=255}
local selected={R=253,G=216,B=151,A=255}
local function board(s,id,x,y,w,h,label,lit)
    local prior=s.boards[id]
    if prior and prior.x==x and prior.y==y and prior.w==w and prior.h==h then
        if prior.label~=label then
            prior.cut:K2_SetText(FText(label));prior.edge:K2_SetText(FText(label));prior.label=label
        end
        if prior.lit~=lit then prior.edge:SetTextRenderColor(lit and selected or rim);prior.lit=lit end
        if prior.hidden then prior.wood:SetActorHiddenInGame(false);prior.hidden=false end
        prior.used=true
        return
    end
    if prior then s.actors[prior.wood]=nil;prior.wood:K2_DestroyActor() end
    local depth=445
    local half=depth*tan/640/2
    local pos=screen(s,x+w/2,y+h/2,depth)
    local wood=mesh(s,s.plank,pos,4,w*half,h*half)
    local size=math.min(h*.63,w/(math.max(3,#label)*.68))*half*2
    local cut=lettering(wood,vec(pos.X-4.50,pos.Y+.40,pos.Z+.34),label,size,shadow)
    local edge=lettering(wood,vec(pos.X-4.58,pos.Y,pos.Z-.23),label,size,lit and selected or rim)
    s.boards[id]={wood=wood,cut=cut,edge=edge,x=x,y=y,w=w,h=h,label=label,lit=lit,used=true}
end
local function finishBoards(s)
    for _,b in pairs(s.boards) do
        if not b.used and not b.hidden then b.wood:SetActorHiddenInGame(true);b.hidden=true end
        b.used=false
    end
end
local function ease(t) t=math.max(0,math.min(1,t));return t*t*(3-2*t) end
local function mix(a,b,t) return a+(b-a)*t end
local function clip(s,name)
    return shipped("Characters/Squirrel/Animations","Frankensquirrel_Root_"..name)
end
local coats={"Orange","Brown","Red","Gray","Black","Beige","DarkBrown","White"}
local function squirrel(s,index)
    local a=actor(s,"SkeletalMeshActor",center)
    local m=a.SkeletalMeshComponent
    m:SetSkeletalMeshAsset(s.squirrel)
    a:SetActorEnableCollision(false)
    local skin=s.coats[(math.max(index,1)-1)%#coats+1]
    if valid(skin) then m:SetMaterial(0,skin) end
    local size=index==0 and 2.3 or 1.65
    a:SetActorScale3D(vec(size,size,size))
    return {actor=a,mesh=m}
end
local function animate(s,v,action)
    if v.action==action then return end
    local a=s.clips[action]
    if valid(a) then
        v.mesh:PlayAnimation(a,true)
        v.mesh:SetPlayRate(action=="run" and .95+v.seat*.09 or action=="climb" and 1.25 or 1)
        v.action=action
    end
end
local function curve(a,b,c,d,t)
    local u=1-t
    return a*u^3+3*b*u^2*t+3*c*u*t^2+d*t^3
end
local function tangent(a,b,c,d,t)
    local u=1-t
    return 3*(b-a)*u*u+6*(c-b)*u*t+3*(d-c)*t*t
end
local function arrival(s,age,seat)
    local y=s.branchY+seat*38
    local from=s.branchY-110
    if age>=walkInTime then return vec(center.X,y,s.branchZ),rot(55),"idle" end
    if age<.61 then
        local t=math.max(0,age/.61)
        local x=curve(center.X+43,center.X-123,center.X,center.X,t)
        local along=curve(s.branchY-210,s.branchY-240,from-40,from,t)
        local z=curve(s.branchZ+300,s.branchZ+185,s.branchZ,s.branchZ,t)
        local dx=tangent(43,-123,0,0,t)
        local dy=tangent(s.branchY-210,s.branchY-240,from-40,from,t)
        local dz=tangent(300,185,0,0,t)
        local yaw=math.deg(math.atan(dy,dx))-90
        local tilt=-math.deg(math.atan(dz,math.sqrt(dx*dx+dy*dy)))
        return vec(x,along,z),rot(yaw,0,tilt),"climb"
    end
    local t=(age-.61)/(walkInTime-.61)
    local distance=y-from
    return vec(center.X,curve(from,from+distance*.54,y,y,t),s.branchZ),
        rot(55*ease((t-.68)/.32)), "run"
end
local function syncRoster(s,r,now)
    local ids={}
    for id in pairs(r.players) do ids[#ids+1]=id end
    table.sort(ids)
    if r.phase=="title" then ids={0} end
    local used={}
    for n,id in ipairs(ids) do
        local v=s.players[id]
        if not v then
            v=squirrel(s,id==0 and 0 or n)
            if id==0 then v.joined=now-4
            else
                v.arrivalDelay=math.max(0,(s.nextArrival or now)-now)
                s.nextArrival=now+v.arrivalDelay+.11
                v.actor:SetActorHiddenInGame(true)
                v.hidden=true
            end
            s.players[id]=v
        end
        used[id]=true
        local seat=id==0 and 5 or n-1
        if v.seat~=seat then v.seat=seat;v.settled=false end
        if not s.requestedFocus and s.zoom<.12 and v.joined and id~=0 and now-v.joined>=walkInTime then
            local x=640+640*(s.branchY+seat*38-s.cameraPos.Y)/((center.X-s.cameraPos.X)*tan)
            board(s,"name"..id,x-37,440,74,31,r.players[id].name,r.players[id].ready)
        end
    end
    for id,v in pairs(s.players) do
        if not used[id] then s.actors[v.actor]=nil;v.actor:K2_DestroyActor();s.players[id]=nil end
    end
end
local function frameCamera(s,focus,now)
    local dt=math.min(.2,math.max(0,now-(s.frameAt or now)))
    s.frameAt=now
    if focus then s.focus=focus end
    local selected=s.focus and s.players[s.focus]
    s.zoom=mix(s.zoom,focus and selected and 1 or 0,math.min(1,dt*5))
    if selected then
        local head=selected.mesh:GetSocketLocation(FName("Head"))
        local target=vec(head.X-112,head.Y+31,head.Z-1)
        local b=s.cameraPos
        place(s.camera,vec(mix(b.X,target.X,s.zoom),mix(b.Y,target.Y,s.zoom),mix(b.Z,target.Z,s.zoom)))
    end
    if not focus and s.focus and s.zoom<.02 then
        s.focus=nil;s.zoom=0;place(s.camera,s.cameraPos)
    end
end
local function moveSquirrels(s,now)
    for id,v in pairs(s.players) do
        if not v.joined then v.joined=now+v.arrivalDelay end
        local age=now-v.joined
        local focused=id==s.requestedFocus
        local moving=age<walkInTime
        if age>=0 and (moving or not v.settled or focused or v.wasFocused) then
            local p,angle,action=arrival(s,age,v.seat)
            if focused and not moving then
                angle=rot(97+22*math.sin(now*.85),0,2*math.sin(now*1.7))
                action="look"
            end
            place(v.actor,p,angle)
            animate(s,v,action)
            v.settled=not moving
        elseif age>=0 and not focused then
            local sequence=(age+id*1.11)%9
            animate(s,v,sequence>7.3 and "look" or "idle")
        end
        local hidden=age<0 or (s.zoom>.30 and id~=s.focus)
        if hidden~=v.hidden then v.actor:SetActorHiddenInGame(hidden);v.hidden=hidden end
        v.wasFocused=focused
    end
end
function M.onFrame()
    local s=scene
    if not s or not valid(s.camera) or not valid(s.world) then return end
    local now=s.clock:GetRealTimeSeconds(s.world)
    moveSquirrels(s,now)
    if s.requestedFocus or s.focus then frameCamera(s,s.requestedFocus,now) end
end
function M.useFrameUpdates() perFrame=true end
local function set(s,pc)
    local branch=shipped("Interactables/Sticks","SM_Branch")
    local trunk=shipped("Nature/Trees/Normal","SM_NormTree2_Trunk")
    local foliage=shipped("Nature/Trees/Normal","SM_NormTree2_Foliage")
    s.plank=shipped("Building/WorldBuildings/General/Planks","SM_WoodenPlank_01")
    s.squirrel=shipped("Characters/Squirrel","Frankensquirrel")
    assert(valid(s.plank) and valid(s.squirrel) and valid(branch) and valid(trunk),"Could not load the lobby meshes")
    s.clips={idle=clip(s,"Idle2"),run=clip(s,"Running"),climb=clip(s,"Climbing2"),look=clip(s,"Idle4_2")}
    s.coats={}
    for i,coat in ipairs(coats) do s.coats[i]=shipped("Characters/Squirrel/Materials/Updated","MI_Squirrel_"..coat) end
    s.clock=U.GetGameplayStatics()
    s.cameraPos=vec(center.X-615,center.Y,center.Z+85)
    s.branchY=center.Y-139
    s.branchZ=center.Z+48
    local camera=actor(s,"CameraActor",s.cameraPos)
    camera.CameraComponent:SetFieldOfView(55)
    camera.CameraComponent.AspectRatio=16/9
    camera.CameraComponent.bConstrainAspectRatio=true
    pc:SetViewTargetWithBlend(camera,0,0,0,false)
    s.camera=camera
    -- Preserve the same spatial filter with more samples for the text cut into the menu boards.
    local system=U.GetKismetSystemLibrary()
    s.screenPercentage=system:GetConsoleVariableFloatValue("r.ScreenPercentage")
    local height
    local settings=StaticFindObject("/Script/Engine.Default__GameUserSettings")
    if valid(settings) then
        local active=settings:GetGameUserSettings()
        if valid(active) then height=active:GetScreenResolution().Y end
    end
    local percent=math.floor(math.max(45,math.min(84,85000/math.max(720,height or 720))))
    system:ExecuteConsoleCommand(s.world,"r.ScreenPercentage "..percent,pc)
    print("[GoNuts Branch] scene render scale "..percent.."%\n")
    local key=actor(s,"PointLight",vec(center.X-470,center.Y-190,center.Z+290))
    local lightClass=StaticFindObject("/Script/Engine.PointLightComponent")
    local keyLight=key:GetComponentByClass(lightClass)
    keyLight:SetIntensity(19000)
    keyLight:SetAttenuationRadius(1750)
    keyLight:SetLightColor({R=1,G=.79,B=.56,A=1},false)
    keyLight:SetCastShadows(false)
    local fill=actor(s,"PointLight",vec(center.X-335,center.Y+371,center.Z+138))
    local fillLight=fill:GetComponentByClass(lightClass)
    fillLight:SetIntensity(8200)
    fillLight:SetAttenuationRadius(1270)
    fillLight:SetLightColor({R=.61,G=.79,B=1,A=1},false)
    fillLight:SetCastShadows(false)
    mesh(s,trunk,vec(center.X+54,center.Y-287,center.Z+38),104,112,420)
    mesh(s,branch,vec(center.X+22,center.Y-16,center.Z+29),69,282,27)
    mesh(s,branch,vec(center.X+54,center.Y+166,center.Z+27),49,120,19)
    if valid(foliage) then
        for i=1,4 do
            mesh(s,foliage,vec(center.X+380+117*i,center.Y-800+i*203,center.Z-20+(i%3)*131),230,220,270)
        end
    end
    local widgets=StaticFindObject("/Script/UMG.Default__WidgetLayoutLibrary")
    if valid(widgets) then widgets:RemoveAllWidgets(s.world) end
end
local function cleanup(pc)
    if not scene then return end
    for a in pairs(scene.actors) do if valid(a) then a:K2_DestroyActor() end end
    if valid(scene.world) and scene.screenPercentage then
        U.GetKismetSystemLibrary():ExecuteConsoleCommand(scene.world,"r.ScreenPercentage "..scene.screenPercentage,pc)
    end
    scene=nil
    B.discard("branch-live.tsv")
end
function M.update(world,pc,r,now)
    local phase=r.phase
    if phase~="title" and phase~="lobby" then
        cleanup(pc)
        travel=nil
        return false
    end
    if not world:GetFullName():find(map..".",1,true) then
        if travel~=world:GetFullName() then
            travel=world:GetFullName()
            U.GetGameplayStatics():OpenLevel(world,FName(map),true,"")
        end
        return true
    end
    if not scene then
        scene={world=world,actors={},players={},boards={},zoom=0}
        set(scene,pc)
        print("[GoNuts Branch] Unreal lobby camera and squirrel mesh ready\n")
    end
    local s=scene
    local current=pc:GetViewTarget()
    if not valid(current) or current:GetAddress()~=s.camera:GetAddress() then pc:SetViewTargetWithBlend(s.camera,0,0,0,false) end
    local focus=B.focus()
    if focus and (phase=="title" and focus~=0 or phase=="lobby" and not r.players[focus]) then focus=nil end
    s.requestedFocus=focus
    syncRoster(s,r,now)
    if not perFrame then M.onFrame() end
    if not focus and s.zoom<.12 then
        board(s,"title",62,33,327,92,"GO NUTS",true)
        for _,row in ipairs(B.branchBoards()) do
            board(s,"button"..row[1],row[2],row[3],row[4],row[5],row[7],row[6])
        end
    end
    finishBoards(s)
    if s.phase~=phase then B.signal("branch-live.tsv",phase);s.phase=phase end
    return true
end
return M
