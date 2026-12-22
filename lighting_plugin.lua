local toolbar = plugin:CreateToolbar("lighting test")

local lightingScriptButton = toolbar:CreateButton(
	"Lighting Script",
	"Automatically makes a lighting script and snapshots lighting, may parent to a surf_ or bhop_ model if possible",
	"rbxassetid://12975580769"
)

local Lighting = game:GetService("Lighting")

-- converts studio values into lua code
local function toLua(v)
	local t = typeof(v)

	if t == "Color3" then
		return string.format(
			"Color3.fromRGB(%d, %d, %d)",
			math.floor(v.R * 255),
			math.floor(v.G * 255),
			math.floor(v.B * 255)
		)
	elseif t == "number" or t == "boolean" then
		return tostring(v)
	elseif t == "string" then
		return string.format("%q", v)
	else
		return "nil"
	end
end

-- lighting service properties to snapshot
local lightingProps = {
	"Ambient",
	"Brightness",
	"ColorShift_Bottom",
	"ColorShift_Top",
	"EnvironmentDiffuseScale",
	"EnvironmentSpecularScale",
	"GlobalShadows",
	"OutdoorAmbient",
	"ClockTime",
	"GeographicLatitude",
	"ExposureCompensation",
	"FogColor",
	"FogEnd",
	"FogStart",
}

lightingScriptButton.Click:Connect(function()

	-- prevent duplicates
	for _, obj in ipairs(workspace:GetDescendants()) do
		if obj:IsA("Script") and obj.Name == "LightingScript" then
			warn("LightingScript already exists")
			return
		end
	end

	local newScript = Instance.new("Script")
	newScript.Name = "LightingScript"
	newScript.Enabled = true
	newScript.RunContext = Enum.RunContext.Legacy

	-- collect lighting children
	local childrenTable = {}

	for _, item in ipairs(Lighting:GetChildren()) do
		local clone = item:Clone()
		clone.Parent = newScript
		table.insert(childrenTable, clone.Name)
	end

	-- parent script to surf_ / bhop_ model if found
	local parented = false
	for _, model in ipairs(workspace:GetChildren()) do
		if model:IsA("Model") and (model.Name:sub(1,5) == "surf_" or model.Name:sub(1,5) == "bhop_") then
			newScript.Parent = model
			parented = true
			break
		end
	end

	if not parented then
		newScript.Parent = workspace
		warn("did not find surf_ or bhop_ model, parenting to workspace")
	end

	-- build runtime script source
	local sourceLines = {}

	table.insert(sourceLines, [[
local l = game:GetService("Lighting")
]])

	-- apply lighting service properties
	for _, prop in ipairs(lightingProps) do
		table.insert(
			sourceLines,
			string.format("l.%s = %s", prop, toLua(Lighting[prop]))
		)
	end

	table.insert(sourceLines, "")
	table.insert(sourceLines, "-- Lighting children")

	-- create locals dynamically
	for _, name in ipairs(childrenTable) do
		local safeName = name:gsub("%W", "_")
		table.insert(
			sourceLines,
			string.format("local %s = script:WaitForChild(%q)", safeName, name)
		)
	end

	table.insert(sourceLines, "")
	table.insert(sourceLines, "-- Parent all lighting children")

	for _, name in ipairs(childrenTable) do
		local safeName = name:gsub("%W", "_")
		table.insert(
			sourceLines,
			string.format("%s.Parent = l", safeName)
		)
	end

	newScript.Source = table.concat(sourceLines, "\n")

	print("lighting script generated successfully")
end)

--[[
heres what it may output:

local l = game:GetService("Lighting")

l.Ambient = Color3.fromRGB(70, 70, 70)
l.Brightness = 3
l.ColorShift_Bottom = Color3.fromRGB(0, 0, 0)
l.ColorShift_Top = Color3.fromRGB(0, 0, 0)
l.EnvironmentDiffuseScale = 1
l.EnvironmentSpecularScale = 1
l.GlobalShadows = true
l.OutdoorAmbient = Color3.fromRGB(70, 70, 70)
l.ClockTime = 14.334722518920898
l.GeographicLatitude = 48.943199157714844
l.ExposureCompensation = 0
l.FogColor = Color3.fromRGB(192, 192, 192)
l.FogEnd = 100000
l.FogStart = 0

-- Lighting children
local Sky_yay = script:WaitForChild("Sky yay")
local SunRays = script:WaitForChild("SunRays")
local Atmosphere = script:WaitForChild("Atmosphere")
local Bloom = script:WaitForChild("Bloom")
local DepthOfField = script:WaitForChild("DepthOfField")

-- Parent all lighting children
Sky_yay.Parent = l
SunRays.Parent = l
Atmosphere.Parent = l
Bloom.Parent = l
DepthOfField.Parent = l

the lighting children are children of the script


]]
