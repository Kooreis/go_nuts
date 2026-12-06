local U=require("UEHelpers")
local B=require("room_bridge")
local M={}
local map="/Game/Maps/Island_Creative"
local center={X=-4650,Y=4650,Z=890}
local meshBase="/Game/Art/3D/"
local scene,travel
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
    s.actors[#s.actors+1]=a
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
        prior.used=true
        return
    end
    if prior then prior.wood:K2_DestroyActor() end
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
    for id,b in pairs(s.boards) do
        if not b.used then b.wood:K2_DestroyActor();s.boards[id]=nil else b.used=false end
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
    local skin=shipped("Characters/Squirrel/Materials/Updated","MI_Squirrel_"..coats[(math.max(index,1)-1)%#coats+1])
    if valid(skin) then m:SetMaterial(0,skin) end
    local size=index==0 and 2.3 or 1.65
    a:SetActorScale3D(vec(size,size,size))
    return {actor=a,mesh=m}
end
local function animate(s,v,action)
    if v.action==action then return end
    local a=s.clips[action]
    if valid(a) then v.mesh:PlayAnimation(a,true);v.action=action end
end
local function arrival(s,age,seat)
    local y=s.branchY+seat*38
    if age>=2.25 then return vec(center.X,y,s.branchZ),rot(60),"idle" end
    if age<1.15 then
        local t=ease(age/1.15)
        local a=mix(-2.8,-.40,t)
        return vec(center.X+math.cos(a)*80,s.branchY-174+math.sin(a)*80,mix(s.branchZ+315,s.branchZ-29,t)),rot(100,70),"climb"
    end
    local t=ease((age-1.15)/1.10)
    return vec(mix(center.X+74,center.X,t),mix(s.branchY-205,y,t),
        mix(s.branchZ-29,s.branchZ,t)+34*math.sin(math.pi*t)),rot(82,mix(-40,0,t)),"run"
end
local function roster(s,r,now,focus)
    local ids={}
    for id in pairs(r.players) do ids[#ids+1]=id end
    table.sort(ids)
    if r.phase=="title" then ids={0} end
    local used={}
    for n,id in ipairs(ids) do
        local v=s.players[id]
        if not v then v=squirrel(s,id==0 and 0 or n);s.players[id]=v;v.joined=id==0 and now-4 or now end
        used[id]=true
        local p,angle,action=arrival(s,now-v.joined,id==0 and 5 or n-1)
        if id==focus then
            angle=rot(97+22*math.sin(now*.85),0,2*math.sin(now*1.7))
            action="look"
        end
        place(v.actor,p,angle)
        animate(s,v,action)
        v.actor:SetActorHiddenInGame(s.zoom>.30 and id~=s.focus)
        if not focus and s.zoom<.12 and id~=0 and now-v.joined>=2.1 then
            local x=640+640*(p.Y-s.cameraPos.Y)/((p.X-s.cameraPos.X)*tan)
            board(s,"name"..id,x-37,440,74,31,r.players[id].name,r.players[id].ready)
        end
    end
    for id,v in pairs(s.players) do
        if not used[id] then v.actor:K2_DestroyActor();s.players[id]=nil end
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
    else place(s.camera,s.cameraPos) end
    if not focus and s.zoom<.02 then
        s.focus=nil;s.zoom=0;place(s.camera,s.cameraPos)
    end
end
local function set(s,pc)
    local branch=shipped("Interactables/Sticks","SM_Branch")
    local trunk=shipped("Nature/Trees/Normal","SM_NormTree2_Trunk")
    local foliage=shipped("Nature/Trees/Normal","SM_NormTree2_Foliage")
    s.plank=shipped("Building/WorldBuildings/General/Planks","SM_WoodenPlank_01")
    s.squirrel=shipped("Characters/Squirrel","Frankensquirrel")
    assert(valid(s.plank) and valid(s.squirrel) and valid(branch) and valid(trunk),"Could not load the lobby meshes")
    s.clips={idle=clip(s,"Idle2"),run=clip(s,"Running"),climb=clip(s,"Climbing2"),look=clip(s,"Idle4_2")}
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
    system:ExecuteConsoleCommand(s.world,"r.ScreenPercentage "..math.max(84,s.screenPercentage),pc)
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
        for i=1,7 do
            mesh(s,foliage,vec(center.X+380+117*i,center.Y-800+i*203,center.Z-20+(i%3)*131),230,220,270)
        end
    end
    local widgets=StaticFindObject("/Script/UMG.Default__WidgetLayoutLibrary")
    if valid(widgets) then widgets:RemoveAllWidgets(s.world) end
end
local function cleanup(pc)
    if not scene then return end
    for _,a in ipairs(scene.actors) do if valid(a) then a:K2_DestroyActor() end end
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
    roster(s,r,now,focus)
    frameCamera(s,focus,now)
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
