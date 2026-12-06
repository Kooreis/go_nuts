local U=require("UEHelpers")
local Carry=require("mouth_carry")
local L={}
local function live(v) return v and v:IsValid() end
local function dist(a,b) return (a.X-b.X)^2+(a.Y-b.Y)^2+(a.Z-b.Z)^2 end
local function point(p) return {X=p.X,Y=p.Y,Z=p.Z} end
local function rot(yaw,pitch,roll) return {Yaw=yaw,Pitch=pitch or 0,Roll=roll or 0} end
local function move(a,p,r) a:K2_SetActorLocationAndRotation(point(p),r,false,{},true) end
local function key(pc,k) return pc:IsInputKeyDown({KeyName=FName(k)}) end
local function edge(pc,k) return pc:WasInputKeyJustPressed({KeyName=FName(k)}) end
local observedInteract,hookedInteract
local function watchInteract()
    if hookedInteract then return end
    hookedInteract=true
    -- Buffer the game's own action so a tap between Lua ticks remains visible.
    pcall(RegisterHook,"/Script/SquirrelGame.SquirrelPlayer:Interact",function(context)
        local pawn=context:get()
        if live(pawn) then observedInteract=pawn:GetAddress() end
    end)
end
local meshClass="/Script/Engine.SkeletalMeshComponent"
local animRoot="/Game/Art/3D/Characters/Squirrel/Animations/Frankensquirrel_Root_"
local clips={idle="Idle2",walk="Running",run="Running",swim="Swimming",climb="Climbing2",jump="JumpingIdle",down="Falling"}
local function asset(name)
    local a=StaticFindObject(name)
    if not live(a) then a=LoadAsset(name) end
    return a
end
local function makeActor(world,p)
    return world:SpawnActor(StaticFindObject("/Script/Engine.SkeletalMeshActor"),point(p),rot(0))
end
local function avatar(world,pawn,pos,id)
    local a=makeActor(world,pos)
    if not live(a) then return end
    local m=a.SkeletalMeshComponent
    local original=pawn:GetComponentByClass(StaticFindObject(meshClass))
    m:SetSkeletalMeshAsset(original:GetSkeletalMeshAsset())
    a:SetActorEnableCollision(false)
    local scale=original:K2_GetComponentScale()
    a:SetActorScale3D({X=scale.X,Y=scale.Y,Z=scale.Z})
    local material=original:GetMaterial(0)
    if live(material) then m:SetMaterial(0,material) end
    local r=original.RelativeRotation
    local v=original.RelativeLocation
    return {actor=a,mesh=m,offset={X=v.X,Y=v.Y,Z=v.Z},angle=r.Yaw,mat=material,id=id,carry={}}
end
local function animate(v,keyName)
    if v.clip==keyName then return end
    local clip=clips[keyName] or clips.idle
    local path=animRoot..clip
    local name=path:match("([^/]+)$")
    local a=asset(path.."."..name)
    if live(a) then
        v.mesh:PlayAnimation(a,true)
        v.mesh:SetPlayRate(keyName=="walk" and 0.52 or 1)
        v.clip=keyName
    end
end
local function pose(v,p,yaw,tilt)
    local radians=yaw*math.pi/180
    local x=v.offset.X*math.cos(radians)-v.offset.Y*math.sin(radians)
    local y=v.offset.X*math.sin(radians)+v.offset.Y*math.cos(radians)
    move(v.actor,{X=p.X+x,Y=p.Y+y,Z=p.Z+v.offset.Z},rot(yaw+v.angle,0,tilt))
end
local function ice(mesh)
    local material=asset("/Game/Art/3D/Interactables/Bottles/MI_GlassShard.MI_GlassShard")
    if not live(material) then return end
    local mid=mesh:CreateDynamicMaterialInstance(0,material,FName("WinterIce"))
    if live(mid) then
        for _,keyname in ipairs({"Color","Tint","BaseColor","TintColor"}) do
            mid:SetVectorParameterValue(FName(keyname),{R=0.23,G=0.69,B=1,A=1})
        end
    else mesh:SetMaterial(0,material) end
    mesh.GlobalAnimRateScale=0
end
local function clearActor(v)
    if v and live(v.actor) then v.actor:K2_DestroyActor() end
end
local function lagAxis(prev,nextValue,t) return prev+(nextValue-prev)*t end
local function peers(s,world,pawn,room,dt)
    for id,v in pairs(s.peers) do
        local p=room.players[id]
        if not p or p.status=="gone" or p.status=="returned" then clearActor(v); s.peers[id]=nil end
    end
    for id,p in pairs(room.players) do
        if id~=room.id and p.X and (p.X~=0 or p.Y~=0 or p.Z~=0) and p.status~="gone" and p.status~="returned" then
            local v=s.peers[id]
            if not v or not live(v.actor) then v=avatar(world,pawn,p,id);s.peers[id]=v end
            if v then
                if v.state=="frozen" and p.status~="frozen" then v.mesh:SetMaterial(0,v.mat);v.mesh.GlobalAnimRateScale=1 end
                if v.state~=p.status and p.status=="frozen" then ice(v.mesh) end
                if p.status~="frozen" then animate(v,p.status=="downed" and "down" or p.action) end
                local t=math.min(1,dt*11)
                if not v.pos or dist(v.pos,p)>450^2 then v.pos=point(p)
                else v.pos={X=lagAxis(v.pos.X,p.X,t),Y=lagAxis(v.pos.Y,p.Y,t),Z=lagAxis(v.pos.Z,p.Z,t)} end
                pose(v,v.pos,p.yaw,p.status=="downed" and 74 or 0)
                if p.status=="alive" then Carry.update(v.carry,v.actor,v.mesh,p.mouth,p.mouthGold)
                else Carry.clear(v.carry,v.mesh) end
                v.state=p.status
            end
        end
    end
end
local function cmd(s,action,...)
    if s.bridge then s.bridge.command(action,...)
    elseif action=="down" then s.soloStatus="downed"
    elseif action=="return" then s.soloStatus="returned"
    elseif action=="stash" then
        local p=s.soloPlayer
        p.stash=(p.stash or 0)+(p.mouthValue or 0)
        p.mouth,p.mouthValue,p.mouthGold=0,0,false
    elseif action=="freeze" then s.soloStatus="frozen" end
end
local function fade(pc,start,finish,seconds,hold)
    local c=pc.PlayerCameraManager
    if live(c) then c:StartCameraFade(start,finish,seconds,{R=0,G=0,B=0,A=1},false,hold) end
end
local function dizzy(s,pc,pawn,pos,now)
    s.drownAt=now; s.underwater=point(pos); s.shore=s.dry or s.entry
    local hit=require("park_field").trace(pawn,{X=pos.X,Y=pos.Y,Z=pos.Z-20},
        {X=pos.X,Y=pos.Y,Z=pos.Z-1800})
    s.bottomZ=hit and math.min(pos.Z-24,hit.ImpactPoint.Z+12) or pos.Z-130
    pawn:SquirrelHurl({X=0,Y=0,Z=-45},2,true)
    pawn:DisableInput(pc)
    cmd(s,"down")
end
local function drowning(s,pc,pawn,now)
    local elapsed=now-s.drownAt
    local t=math.min(1,elapsed/2.3)
    local p={X=s.underwater.X,Y=s.underwater.Y,Z=lagAxis(s.underwater.Z,s.bottomZ,t)}
    if elapsed>2.3 then
        if not s.fading then s.fading=true;fade(pc,0,1,0.5,true) end
        if elapsed>2.9 then
            p=s.shore
            if not s.onShore then
                pawn:ExitRagdoll()
                s.onShore=true
                fade(pc,1,0,0.7,false)
            end
        end
    end
    pawn:K2_SetActorLocation(point(p),false,{},true)
    if s.onShore then
        if not s.limp then
            s.limp=avatar(U.GetWorld(),pawn,p,0)
            if s.limp then animate(s.limp,"down"); s.limp.mesh.GlobalAnimRateScale=0; pawn:SetActorHiddenInGame(true) end
        end
        if s.limp then pose(s.limp,p,pawn:K2_GetActorRotation().Yaw,74) end
    end
end
local function spectator(s,world,pc,pawn,room,dt,bridge)
    local target=bridge and bridge.target() or 0
    local subject=room.players[target]
    if not subject or subject.status~="alive" or not subject.X then return end
    if not live(s.camera) then
        s.camera=world:SpawnActor(StaticFindObject("/Script/Engine.CameraActor"),point(subject),rot(0))
        if not live(s.camera) then return end
        pc:SetViewTargetWithBlend(s.camera,0.45,0,0,false)
    end
    if s.target~=target then
        s.target=target;s.camYaw=subject.yaw+180; s.camPitch=-15
        local a=s.camYaw*math.pi/180
        s.camOffset={X=-math.cos(a)*160,Y=-math.sin(a)*160,Z=65}
    end
    local function axis(k) return pc:GetInputAnalogKeyState({KeyName=FName(k)}) end
    s.camYaw=s.camYaw+axis("MouseX")*1.9+axis("Gamepad_RightX")*110*dt
    s.camPitch=math.max(-75,math.min(75,s.camPitch-axis("MouseY")*1.9+axis("Gamepad_RightY")*85*dt))
    local a=s.camYaw*math.pi/180
    local forward=(key(pc,"W") and 1 or 0)-(key(pc,"S") and 1 or 0)+axis("Gamepad_LeftY")
    local side=(key(pc,"D") and 1 or 0)-(key(pc,"A") and 1 or 0)+axis("Gamepad_LeftX")
    local up=(key(pc,"SpaceBar") and 1 or 0)-(key(pc,"LeftControl") and 1 or 0)
    local o=s.camOffset
    o.X=o.X+dt*250*(forward*math.cos(a)-side*math.sin(a))
    o.Y=o.Y+dt*250*(forward*math.sin(a)+side*math.cos(a)); o.Z=o.Z+up*dt*200
    local len=math.sqrt(o.X^2+o.Y^2+o.Z^2)
    if len>1000 then for _,k in ipairs({"X","Y","Z"}) do o[k]=o[k]*1000/len end end
    move(s.camera,{X=subject.X+o.X,Y=subject.Y+o.Y,Z=subject.Z+o.Z},rot(s.camYaw,s.camPitch))
    if edge(pc,"Gamepad_LeftShoulder") or edge(pc,"Left") then cmd(s,"spectate",-1) end
    if edge(pc,"Gamepad_RightShoulder") or edge(pc,"Right") then cmd(s,"spectate",1) end
end
function L.new(bridge,pos)
    watchInteract()
    observedInteract=nil
    return {bridge=bridge,entry=point(pos),dry=point(pos),stamina=100,peers={},status="alive",soloStatus="alive",carry={}}
end
function L.update(s,room,world,pc,pawn,now,dt)
    local me=room.players[room.id]
    local pos=pawn:K2_GetActorLocation()
    local yaw=pawn:K2_GetActorRotation().Yaw
    peers(s,world,pawn,room,dt)
    if not me then return pos,yaw,"idle" end
    s.soloPlayer=me
    local status=me.status
    local model=pawn:GetComponentByClass(StaticFindObject(meshClass))
    if status=="alive" then Carry.update(s.carry,pawn,model,me.mouth,me.mouthGold)
    else Carry.clear(s.carry,model) end
    if s.drownAt and status=="alive" and s.status=="downed" then
        clearActor(s.limp);s.limp=nil;pawn:SetActorHiddenInGame(false);pawn:ExitRagdoll();pawn:EnableInput(pc)
        s.stamina,s.drownAt,s.onShore,s.fading=45,nil,false,false
    end
    if status~=s.status then
        if status=="frozen" then
            local m=s.limp and s.limp.mesh or pawn:GetComponentByClass(StaticFindObject(meshClass)); ice(m)
            pawn:SetActorTickEnabled(false); s.freezeAt=now
        elseif status=="returned" then pawn:SetActorHiddenInGame(true);s.freezeAt=now-2 end
        s.status=status
    end
    if status=="frozen" or status=="returned" then
        if now-(s.freezeAt or now)>1.4 then spectator(s,world,pc,pawn,room,dt,s.bridge) end
        return pos,yaw,status=="frozen" and "frozen" or "idle"
    end
    if s.drownAt or status=="downed" then
        if not s.drownAt then dizzy(s,pc,pawn,pos,now) end
        drowning(s,pc,pawn,now)
        return pawn:K2_GetActorLocation(),yaw,s.onShore and "down" or "sink"
    end
    if room.phase~="playing" then return pos,yaw,pawn.OnGround and "idle" or "jump" end
    local swim=pawn.IsSwimming
    local input=pawn.MoveInput
    local moving=input.X^2+input.Y^2>0.01
    local run=(key(pc,"LeftShift") or key(pc,"RightShift") or key(pc,"Gamepad_LeftThumbstick")) and
        moving and not swim and not s.exhausted and s.stamina>0
    pawn:Walk(not run); pawn:Sprint(run)
    local ranks=me.skills or {}
    if swim then s.stamina=math.max(0,s.stamina-dt*11*(1-.08*(ranks[3] or 0)))
    elseif run then s.stamina=math.max(0,s.stamina-dt*14*(1-.08*(ranks[2] or 0)))
    else s.stamina=math.min(100,s.stamina+dt*12*(1+.10*(ranks[4] or 0))) end
    if s.stamina==0 then s.exhausted=true elseif s.stamina>=22 then s.exhausted=false end
    if pawn.OnGround and not swim then s.dry=point(pos) end
    if swim and s.stamina==0 then dizzy(s,pc,pawn,pos,now) end
    if room.left<=0 then
        if not s.shelterAt or now>=s.shelterAt then
            s.shelter=require("park_field").trace(pawn,{X=pos.X,Y=pos.Y,Z=pos.Z+30},{X=pos.X,Y=pos.Y,Z=pos.Z+310})~=nil
            s.shelterAt=now+0.6
        end
        s.cold=(s.cold or 0)+dt*(s.shelter and 0.13 or (moving and 0.23 or 0.32))*(1-.10*(ranks[5] or 0))
        if s.cold>=1 and now>(s.nextFreeze or 0) then cmd(s,"freeze");s.nextFreeze=now+0.75 end
    end
    local interact=key(pc,"E") or key(pc,"Gamepad_FaceButton_Left")
    local atEntrance=dist(pos,s.entry)<=240^2
    local finish=key(pc,"G") or key(pc,"Gamepad_FaceButton_Top")
    if atEntrance and ((finish and not s.hadFinish) or edge(pc,"G") or edge(pc,"Gamepad_FaceButton_Top")) then
        cmd(s,"return")
    end
    s.hadFinish=finish
    local buffered=observedInteract==pawn:GetAddress()
    if buffered then observedInteract=nil end
    local tapped=(interact and not s.hadInteract) or edge(pc,"E") or edge(pc,"Gamepad_FaceButton_Left") or (buffered and not s.hadInteract)
    if tapped and now-(s.lastInteract or -1)>.25 then
        s.lastInteract=now
        local near,nearest=nil,165^2
        for id,v in pairs(room.players) do
            if id~=room.id and v.status=="downed" and v.action=="down" and v.X then
                local d=dist(pos,v); if d<=nearest then near=id; nearest=d end
            end
        end
        if near then cmd(s,"revive",near)
        elseif atEntrance and (me.mouth or 0)>0 then cmd(s,"stash") end
    end
    s.hadInteract=interact
    local action=swim and "swim" or pawn.IsClimbing and "climb" or not pawn.OnGround and "jump" or run and "run" or moving and "walk" or "idle"
    return pos,yaw,action
end
function L.clear(s,pawn,pc)
    if not s then return end
    for _,v in pairs(s.peers) do clearActor(v) end
    clearActor(s.limp)
    if live(s.camera) then
        if live(pc) and live(pawn) then pc:SetViewTargetWithBlend(pawn,0,0,0,false) end
        s.camera:K2_DestroyActor()
    end
end
return L
