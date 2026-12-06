local M={}
local function valid(o) return o and o:IsValid() end
local function vec(x,y,z) return {X=x,Y=y,Z=z} end
local root="/Game/Art/3D/Interactables/Acorns/"
local identity={Rotation={X=0,Y=0,Z=0,W=1},Translation=vec(0,0,0),Scale3D=vec(1,1,1)}
local cheekNames={"Cheek_L","Cheek_R"}
local function component(owner,name)
    local c=owner:AddComponentByClass(StaticFindObject("/Script/Engine."..name),true,identity,false)
    return valid(c) and c or nil
end
function M.nut(gold)
    local name=gold and "SM_GoldenAcorn" or "SM_Acorn"
    local object=StaticFindObject(root..name.."."..name)
    if valid(object) then return object end
    return LoadAsset(root..name.."."..name)
end
local function createCheeks(s,owner,mesh)
    if mesh:GetBoneIndex(FName("Cheek_L"))<0 or mesh:GetBoneIndex(FName("Cheek_R"))<0 then return end
    local cheeks=component(owner,"PoseableMeshComponent")
    if not cheeks then return end
    cheeks:SetVisibility(false,false)
    cheeks:SetSkinnedAssetAndUpdate(mesh:GetSkeletalMeshAsset(),true)
    cheeks:SetCollisionEnabled(0)
    cheeks:K2_AttachToComponent(mesh,FName("None"),2,2,2,false)
    for index=0,mesh:GetNumMaterials()-1 do
        local material=mesh:GetMaterial(index)
        if valid(material) then cheeks:SetMaterial(index,material) end
    end
    s.tickMode=mesh.VisibilityBasedAnimTickOption
    s.cheeks=cheeks
end
function M.clear(s,mesh)
    if not s then return end
    if valid(s.nut) then s.nut:SetVisibility(false,false) end
    if valid(s.cheeks) then s.cheeks:SetVisibility(false,false) end
    if s.replacing and valid(mesh) then
        mesh:SetVisibility(true,false)
        if s.tickMode~=nil then mesh.VisibilityBasedAnimTickOption=s.tickMode end
    end
    s.replacing=false
    s.count=0
end
function M.update(s,owner,mesh,count,gold)
    count=count or 0
    if not valid(mesh) then return end
    if count==0 then
        if (s.count or 0)>0 then M.clear(s,mesh) end
        return
    end
    if not s.tried then
        s.tried=true
        local ok,err=pcall(createCheeks,s,owner,mesh)
        if not ok then print("[GoNuts Carry] cheek rig "..tostring(err).."\n") end
        s.nut=component(owner,"StaticMeshComponent")
        if valid(s.nut) then
            s.nut:SetMobility(2)
            s.nut:SetCollisionEnabled(0)
            s.nut:SetCastShadow(false)
            s.nut:K2_AttachToComponent(mesh,FName("Jaw"),2,2,2,false)
            s.nut:K2_SetRelativeLocation(vec(3,0,0),false,{},true)
            s.nut:SetRelativeScale3D(vec(.46,.46,.46))
        end
    end
    if valid(s.nut) then
        if count~=s.count or gold~=s.gold then
            local acorn=M.nut(gold)
            if valid(acorn) then s.nut:SetStaticMesh(acorn) end
        end
        s.nut:SetVisibility(true,false)
    end
    if valid(s.cheeks) then
        s.cheeks:CopyPoseFromSkeletalComponent(mesh)
        local amount=1.22+count*.105
        for _,name in ipairs(cheekNames) do
            local bone=FName(name)
            local scale=s.cheeks:GetBoneScaleByName(bone,1)
            s.cheeks:SetBoneScaleByName(bone,vec(scale.X*amount,scale.Y*amount,scale.Z*amount),1)
        end
        if not s.replacing then
            s.cheeks:SetVisibility(true,false)
            mesh.VisibilityBasedAnimTickOption=0
            mesh:SetVisibility(false,false)
            s.replacing=true
            print("[GoNuts Carry] jaw and cheek rig active\n")
        end
    end
    s.count=count
    s.gold=gold
end
return M
