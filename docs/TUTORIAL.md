# Tutorial: from a .bsp to Roblox Studio

Build Studshift first (see the [README](../README.md)).

## 1. Make an upload key (once)

You need a key to upload textures and meshes to Roblox. Building and previewing a map work without one.

1. In the Roblox Creator Dashboard, create an Open Cloud API key.
2. Give it the **Assets** permission (read and write). For **Make Open Use**, also add **asset-permissions** (read and
   write).
3. Store it in an environment variable. In PowerShell:

   ```powershell
   setx STUDSHIFT_ROBLOX_API_KEY "paste-your-key-here"
   ```

Uploads go to the account that owns the key. Never share the key or put it in a file you commit.

## 2. Open a map

Run `studshift.exe` and press **Open .bsp**, or drop the map onto the exe. It builds on its own. Your files are kept
in `Documents\Studshift Maps\<map>`, and the original `.bsp` is not changed.

## 3. Check and edit it

Move around the preview with WASD, Q and E. Drag to turn, right drag to look around and scroll to zoom.

- **Map and parts:** lighting, terrain blending, water and the list of parts. Turn on **show where teleports lead** to
  check them.
- **Models:** view and rename props.
- **Textures and VMTs:** every picture that would be uploaded. Red ones were flagged and start unticked.
- **Lights:** brightness, reach and colour.

Pick a scale at the top. The default is 1/16 (studs per Hammer unit).

If the map blends ground textures, you can change these:

| Setting | Effect |
|---|---|
| 4 steps | hard bands |
| 8 steps (default) | a soft fade |
| 16 steps | a little softer, more triangles |
| separate textures (default) | sharp |
| shared texture | fewer meshes and uploads, blurry up close |

Press **Save and rebuild** after changing things.

## 4. Upload

1. In **Textures and VMTs**, look through the pictures, then tick **i checked every ticked picture**.
2. In **Upload and Studio**, check the map name and creator.
3. Press **Upload**. Running it again only sends what is new.

## 5. Put it in Studio

Sign Studio into the same account that owns the key, or the meshes will not load.

1. Press **Open in Studio**.
2. Press **Copy Studio script**, paste it into Studio's command bar and press Enter. This places the meshes.
3. Save the place.

To skip the copy and paste, tick **run the studio script for me** before uploading. It installs a small Studio plugin.
Restart Studio if it was already open.

## 6. Make Open Use (optional)

If other accounts or games need the assets, press **Make Open Use** after the script has run. This cannot be undone.

## 7. Test

Press Play in Studio. Walk and surf the map, and check the spawns, the start and finish zones and the look of the
ground and sky.

A place you already opened does not update itself. After a rebuild, upload again and open a fresh copy.

## If something goes wrong

| Problem | Try |
|---|---|
| "BSPSource was not found" | run `scripts\fetch-tools.ps1`, or copy the `bspsrc` folder next to the exe |
| **Upload** is greyed out | set the key, and tick the checked box in **Textures and VMTs** |
| Meshes do not appear | sign Studio into the key's account |
| **Make Open Use** finds no mesh IDs | run the Studio script first, then try again |
| Textures or models are missing | see **What did not carry over** in **Upload and Studio** |
