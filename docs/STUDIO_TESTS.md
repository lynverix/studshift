# Studio collision tests

Generate: `studshift studio-test --output out/studio-test`. Nothing here has been run in Studio yet.

## What to check now
The games use custom physics, so **skip** setup steps 3 and 4 (MeshPart, Union) and the rolling
balls. Check instead: the ramp sizes and slope direction in Studio, the raycast script, and above
all lanes A to D in a StrafesNET map test (seams in C, slab edges in B and D).

## Setup
1. Open an empty Baseplate place and delete nothing; right-click Workspace, **Insert from File**,
   choose `StudshiftStudioTest.rbxmx`. Keep it at its file position (move the Baseplate out of the
   way if it overlaps).
2. Lanes: **A** one WedgePart, **B** the same ramp as thin shell slabs, **C** eight WedgeParts end
   to end, **D** mitred-end ramp (WedgePart plus CornerWedgePart), **E** empty, for the MeshPart.
3. **MeshPart:** import `ramp.obj` with the 3D Importer. Check its Size is about 64 × 24 × 16 (if
   not, note the scale it arrived at). Anchor it, set Position to `32, 17, 152` and Orientation to
   0, move it into `E_MeshPart`. Duplicate it to try each `CollisionFidelity`.
4. **Union:** duplicate `B_Shell`, move the copy 200 studs along X, select its parts (not Probe)
   and Union them. Note whether it succeeds and the triangle count.

## Observe
- Do the A to E sizes read 64 studs long and 24 high? Do all slopes face the -Z direction
  in every lane?
- Press Play: does each red ball roll down smoothly? Note snags, bounces or fall-through,
  especially at the seams in C and along edges in B and D.
- Walk or jump onto each slope and note any catch at seams.

## Optional measurement (command bar, Edit mode)
This is a read-only diagnostic you paste yourself; it is not part of any export. It raycasts each
lane and compares hit height with the true plane.

```lua
for _, lane in workspace.StudshiftStudioTest:GetChildren() do
  local n, p = lane:GetAttribute("ExpectedNormal"), lane:GetAttribute("ExpectedPoint")
  if not n then continue end
  n = Vector3.new(table.unpack(string.split(n, ",")))
  p = Vector3.new(table.unpack(string.split(p, ",")))
  local params = RaycastParams.new()
  params.FilterType = Enum.RaycastFilterType.Include
  local parts = {}
  for _, d in lane:GetDescendants() do
    if d:IsA("BasePart") and d.Name ~= "Probe" then table.insert(parts, d) end
  end
  params.FilterDescendantsInstances = parts
  local worst, misses, total = 0, 0, 0
  for x = 0.5, 39.5, 0.25 do
    for across = 0.5, 15.5, 0.25 do
      local z = p.Z - across
      local y = p.Y - (n.X * (x - p.X) + n.Z * (z - p.Z)) / n.Y
      local hit = workspace:Raycast(Vector3.new(x, 200, z), Vector3.new(0, -400, 0), params)
      total += 1
      if hit then worst = math.max(worst, math.abs(hit.Position.Y - y)) else misses += 1 end
    end
  end
  print(lane.Name, "worst error", worst, "misses", misses, "of", total, "parts", #parts)
end
```

## Limits
This tests Roblox's own physics and raycasts. StrafesNET uses its own movement code, so a
StrafesNET map-test is still needed before the strategy is settled.

## Results
None yet.
