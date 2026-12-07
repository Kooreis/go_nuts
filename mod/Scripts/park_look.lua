-- The primary spatial upscale runs before Slate/UMG so text stays at display resolution.
local UE = require("UEHelpers")
local M = {}
local lastWorld, settingsApplied, borderlessApplied
local function valid(o) return o and o:IsValid() end

function M.update(world, pc)
    if not valid(pc) or not valid(world) then return end
    local worldId = world:GetAddress()
    if worldId ~= lastWorld then
        lastWorld, settingsApplied = worldId, false
    end
    if settingsApplied then return end
    local system = UE.GetKismetSystemLibrary()
    if not valid(system) then return end
    local scale = math.max(1, math.min(8, tonumber(os.getenv("GO_NUTS_PIXEL_SCALE")) or 3))
    if not borderlessApplied and os.getenv("GO_NUTS_BORDERLESS") == "1" then
        local defaults = StaticFindObject("/Script/Engine.Default__GameUserSettings")
        if valid(defaults) then
            local settings = defaults:GetGameUserSettings()
            if valid(settings) then
                settings:SetFullscreenMode(1)
                settings:ApplyResolutionSettings(false)
                settings:ConfirmVideoMode()
                if settings:GetFullscreenMode() == 1 then
                    settings:SaveSettings()
                    borderlessApplied = true
                    print("[GoNuts Look] windowed fullscreen applied\n")
                end
            end
        end
    end
    for _, command in ipairs({
        "r.DynamicRes.OperationMode 0", "r.AntiAliasingMethod 0",
        "r.TemporalAA.Upsampling 0", "r.Upscale.Quality 0",
        "r.Tonemapper.MergeWithUpscale.Mode 0",
        ("r.ScreenPercentage %.3f"):format(100 / scale),
        "r.MotionBlurQuality 0", "r.DepthOfFieldQuality 0", "r.LensFlareQuality 0",
        "r.BloomQuality 1", "r.EyeAdaptationQuality 0",
        "r.Tonemapper.Sharpen 0", "r.Tonemapper.GrainQuantization 1"
    }) do system:ExecuteConsoleCommand(world, command, pc) end
    -- Warm sun, cool shadows and restrained highlights. A dedicated unbound volume
    -- keeps the exposure and palette consistent as the camera traverses the park.
    local cls = StaticFindObject("/Script/Engine.PostProcessVolume")
    local volume = valid(cls) and world:SpawnActor(cls, {X=0,Y=0,Z=0},{Pitch=0,Yaw=0,Roll=0})
    if valid(volume) then
        volume.bUnbound, volume.Priority, volume.BlendWeight = true, 1000, 1
        local p = volume.Settings
        p.bOverride_ColorSaturation = true
        p.ColorSaturation = {X=0.88,Y=0.86,Z=0.83,W=1}
        p.bOverride_ColorContrast = true
        p.ColorContrast = {X=1.12,Y=1.10,Z=1.09,W=1}
        p.bOverride_ColorGain = true
        p.ColorGain = {X=1.04,Y=1.005,Z=0.95,W=1}
        p.bOverride_ColorOffsetShadows = true
        p.ColorOffsetShadows = {X=-0.012,Y=0.002,Z=0.018,W=0}
        p.bOverride_BloomIntensity = true
        p.BloomIntensity = 0.12
    end
    settingsApplied = true
    print(("[GoNuts Look] %s scale=%d percentage=%.2f filter=%d grading=%s\n"):format(
        world:GetFullName(),scale,system:GetConsoleVariableFloatValue("r.ScreenPercentage"),
        system:GetConsoleVariableIntValue("r.Upscale.Quality"),tostring(valid(volume))))
end
return M
