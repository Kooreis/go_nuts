local U=require("UEHelpers")
local B=require("room_bridge")
local Field=require("park_field")
local Life=require("squirrel_life")
local Look=require("park_look")
local Branch=require("branch_scene")
local maps={"/Game/Maps/Mainlevel3","/Game/Maps/Mainlevel_Creative","/Game/Maps/Island_Creative","/Game/Maps/Flatworld_Creative"}
local function bounded(key,default,min,max)
    return math.max(min,math.min(max,math.floor(tonumber(os.getenv(key)) or default)))
end
local duration=bounded("GO_NUTS_SECONDS",180,5,3600)
local quota=bounded("GO_NUTS_QUOTA",12,1,100)
local solo={phase="loading",map=0,round=1,left=duration,quota=quota,id=1,host=1,players={[1]={id=1,nuts=0,status="alive"}},claimed={},caches={}}
local session, busy, problem, lastLine=nil,false,nil,""
local lastEmit=0
local function valid(a) return a and a:IsValid() end
local function emit(phase,left,total,nuts,q,now)
    local line=("[GoNuts] state %s %d %d %d %d"):format(phase,math.max(0,math.ceil(left)),total,nuts,q)
    if line~=lastLine or now-lastEmit>=2 then print(line.."\n");lastLine,lastEmit=line,now end
end

local function ready(s,world,pc,pawn,now,room)
    local view=pc:GetViewTarget()
    if pawn.bIsIntroJump then
        s.sawIntro=true
        if not s.jumpAt then s.jumpAt=now+0.5+(room.id-1)*0.13 end
        if now>=s.jumpAt and not s.jumped then
            local sub=FindFirstOf("EnhancedInputLocalPlayerSubsystem")
            local jump=StaticFindObject("/Game/Inputs/PlayerActions/IA_Jump.IA_Jump")
            if valid(sub) and valid(jump) then sub:InjectInputVectorForAction(jump,{X=1,Y=0,Z=0},{},{}) end
        end
        return false
    end
    if not valid(view) or view:GetFullName()~=pawn:GetFullName() then return false end
    if not pawn.OnGround then
        if s.sawIntro then s.jumped=true end
        return false
    end
    if s.sawIntro then
        s.released=s.released or now
        return s.jumped or now-s.released>2
    end
    return now-s.arrived>(room.map==0 and 29 or 2)
end
local function spread(pawn,room)
    local count=0
    for _ in pairs(room.players) do count=count+1 end
    if count<2 then return end
    local o=pawn:K2_GetActorLocation()
    local a=(room.id-1)*2*math.pi/8
    local x,y=o.X+90*math.cos(a),o.Y+90*math.sin(a)
    local hit=Field.trace(pawn,{X=x,Y=y,Z=o.Z+120},{X=x,Y=y,Z=o.Z-200})
    if hit and hit.ImpactNormal.Z>0.72 then pawn:K2_SetActorLocation({X=x,Y=y,Z=hit.ImpactPoint.Z+25},false,{},true) end
end
local function weather(s,pawn,world,t)
    if not valid(s.fog) then
        local cls=StaticFindObject("/Script/Engine.ExponentialHeightFog")
        local actor=world:SpawnActor(cls,pawn:K2_GetActorLocation(),{Pitch=0,Yaw=0,Roll=0})
        if valid(actor) and valid(actor.Component) then
            s.fog=actor.Component;s.fog:SetFogMaxOpacity(0.72)
            s.fog:SetFogInscatteringColor({R=0.60,G=0.72,B=0.83,A=1})
        end
    end
    if valid(s.fog) and t~=s.lastWeather then s.fog:SetFogDensity(0.045*t);s.lastWeather=t end
end
local function start(room,world)
    if session and session.field then Field.clear(session.field) end
    if session and session.life then Life.clear(session.life,nil,nil) end
    session={round=room.round,map=room.map,ready=false,field=Field.new(B.enabled and B or nil)}
    local dest=maps[room.map+1]
    if dest then
        U.GetGameplayStatics():OpenLevel(world,FName(dest),true,"")
        print("[GoNuts] loading "..dest.." for round "..room.round.."\n")
    end
end
local function tick()
    local world,pc=U.GetWorld(),U.GetPlayerController()
    if not valid(world) or not valid(pc) then return end
    Look.update(world,pc)
    local room=B.enabled and B.read() or (not B.enabled and solo)
    if not room then return end
    if B.enabled and Branch.update(world,pc,room,U.GetGameplayStatics():GetRealTimeSeconds(world)) then return end
    local phase=room.phase
    if phase~="loading" and phase~="playing" and phase~="post" then return end
    if B.enabled and phase=="playing" then
        local gameplay=U.GetGameplayStatics()
        if gameplay:IsGamePaused(world) then gameplay:SetGamePaused(world,false) end
    end
    local map=maps[room.map+1]
    if not map then return end
    if not session or session.round~=room.round or session.map~=room.map then
        if phase~="post" then start(room,world) end
        return
    end
    local pawn=pc:K2_GetPawn()
    if not world:GetFullName():find(map..".",1,true) or not valid(pawn) or not valid(pawn.InventoryComp) then return end
    local me=room.players[room.id]
    if not me then return end
    local now=U.GetGameplayStatics():GetRealTimeSeconds(world)
    local dt=math.max(0,math.min(0.4,now-(session.time or now)))
    session.time=now;session.arrived=session.arrived or now
    if not session.life then session.life=Life.new(B.enabled and B or nil,pawn:K2_GetActorLocation()) end
    if not session.ready and ready(session,world,pc,pawn,now,room) then
        spread(pawn,room)
        local e=pawn:K2_GetActorLocation()
        session.life.entry={X=e.X,Y=e.Y,Z=e.Z}
        session.ready=true
        if B.enabled then B.command("entry",math.floor(e.X),math.floor(e.Y),math.floor(e.Z)); B.command("loaded")
        else room.phase="playing";session.deadline=now+duration end
        print("[GoNuts] playable entry "..map.." player "..room.id.."\n")
    end
    if not B.enabled then
        if session.deadline then room.left=math.max(0,math.ceil(session.deadline-now)) end
        me.nuts=0
        for id,owner in pairs(room.claimed) do
            if owner==room.id then me.nuts=me.nuts+(session.field.coords[id].value or 1) end
        end
        me.status=session.life.soloStatus
    end
    if room.phase=="playing" and not session.total then session.total=math.max(1,room.left) end
    local pos,yaw,action=Life.update(session.life,room,world,pc,pawn,now,dt)
    if B.enabled then B.pose(pos,yaw,me.nuts or 0,session.life.stamina,action) end
    Field.update(session.field,room,pawn,now,room.phase=="playing" and session.ready)
    if not B.enabled and (me.status=="frozen" or me.status=="returned" or me.status=="downed") then room.phase="post" end
    local phaseHud=room.phase=="loading" and "waiting" or (room.phase=="post" and (me.status=="returned" and "won" or "lost") or "playing")
    local total=session.total or math.max(1,room.left)
    emit(phaseHud,room.left,total,me.nuts or 0,room.quota,now)
    if session.ready then weather(session,pawn,world,math.min(1,math.max(0,1-room.left/total))^2) end
end
RegisterKeyBind(Key.F7,function()
    if not B.enabled and solo.phase=="post" then
        solo.round=solo.round+1;solo.phase="loading";solo.left=duration;solo.claimed={};solo.players[1].status="alive"
        local p=solo.players[1];p.mouth,p.mouthValue,p.mouthGold,p.stash=0,0,false,0
    end
end)
local function guard(label,action)
    local ok,err=xpcall(action,debug.traceback)
    if not ok and err~=problem then
        problem=err
        print("[GoNuts] error "..label..": "..tostring(err).."\n")
    end
end
if EngineTickAvailable and type(LoopInGameThreadAfterFrames)=="function" and type(LoopInGameThreadWithDelay)=="function" then
    Branch.useFrameUpdates()
    LoopInGameThreadAfterFrames(1,function() guard("branch motion",Branch.onFrame) end)
    LoopInGameThreadWithDelay(75,function() guard("room update",tick) end)
    print("[GoNuts Branch] motion synchronized to Unreal frames\n")
else
    LoopAsync(75,function()
        if busy then return end
        busy=true
        ExecuteInGameThread(function()
            guard("room update",tick)
            busy=false
        end)
    end)
end
