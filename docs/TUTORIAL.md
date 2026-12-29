# Tutorial: from a map file to Roblox Studio

This guide assumes you have never built a program or used an API key. Follow it from the top.

## Words used here

| Word | Meaning |
|---|---|
| `.bsp` | a Counter-Strike: Source map file |
| Studshift | this program, which turns a `.bsp` into Roblox parts and models |
| API key | a long password that lets Studshift upload to one Roblox account |
| alt | a second Roblox account that you use only for uploading |
| Open Use | a switch that lets other accounts and games use something you uploaded |
| PowerShell | a Windows window where you type commands |

Only convert maps you have the creator's permission to convert.

## Part 1: set up your PC (once)

### Install these

1. **Counter-Strike: Source**, through Steam. Studshift reads the game's textures and models from it.
2. **Roblox Studio**, from the Roblox Creator Hub.
3. The **.NET 10 SDK** (Windows x64), from <https://dotnet.microsoft.com/download/dotnet/10.0>. Pick the **SDK**, not
   the Runtime. Run the installer and keep the default choices.

### Download Studshift

1. Go to <https://github.com/lynverix/studshift>.
2. Press the green **Code** button, then **Download ZIP**.
3. In your Downloads folder, right click the ZIP and pick **Extract All**. Remember where the new folder is.

### Build it

1. Open the extracted folder in File Explorer. You are in the right place if you see folders named `scripts`, `src` and
   `docs`.
2. Click the address bar at the top, type `powershell` and press Enter. A PowerShell window opens in that folder.
3. Copy this line, paste it into the window and press Enter. It downloads the map decompiler. Wait until you can type
   again.

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\fetch-tools.ps1
   ```

4. Then do the same with this line. It builds Studshift and can take a few minutes.

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\publish.ps1
   ```

5. When it says `Built ...studshift.exe`, open the folder `dist`, then `studshift`. That is your program.

Keep `studshift.exe` and the `bspsrc` folder together. To move Studshift somewhere else, move the whole `studshift`
folder.

## Part 2: choose which account uploads

Studshift uploads the map's pictures and models to a Roblox account. You choose which one.

| | Path A: alt account (recommended) | Path B: main account (risky) |
|---|---|---|
| Risk | if Roblox moderates a map picture, the alt takes the hit | your main account can be warned or banned |
| Effort | a few more steps, because you switch accounts | fewer steps |

Maps can contain pictures you never noticed, so a moderation strike is a real possibility. Whichever path you pick,
look through the pictures before uploading. An alt lowers the risk to your main account, but Roblox's rules still apply
to it.

Follow **either** Path A or Path B to make your key, then continue with Part 3.

### Path A: key from an alt account (recommended)

1. Open a private window in your browser (in Chrome or Edge press Ctrl+Shift+N). This keeps your main account signed in
   elsewhere.
2. In the private window, create a new Roblox account, or sign in to your alt. Adding an email to it is a good idea.
3. Still in that window, go to <https://create.roblox.com/dashboard/credentials>.
4. Follow **Making the key** below.

### Path B: key from your main account (risky)

1. Sign in to your main account in your browser.
2. Go to <https://create.roblox.com/dashboard/credentials>.
3. Follow **Making the key** below.

### Making the key

1. Press **Create API Key**.
2. Type any name, such as `studshift`.
3. Under **Access Permissions**, open **Select API System** and pick **assets**. In **Select Operations**, tick
   **Read** and **Write**.
4. Add a second API system, **asset-permissions**, and tick **Read** and **Write** if both are offered. This is for
   Open Use.
5. Under **Security**, leave the IP address restriction off.
6. Press **Save & Generate key**.
7. Copy the key now.

Treat the key like a password. Do not post it, send it to anyone or put it in a screenshot.

### Give Studshift the key

1. Press the Windows key, type `powershell` and press Enter.
2. Type the line below, with your key between the quotes, and press Enter. Right click pastes in PowerShell.

   ```powershell
   setx STUDSHIFT_ROBLOX_API_KEY "paste-your-key-here"
   ```

3. It should say `SUCCESS`. If Studshift is open, close it and open it again.

## Part 3: open your map

1. Find your `.bsp` file. If you downloaded a `.zip`, extract it first. A file ending in `.bz2` can be extracted with
   the free program 7-Zip.
2. Double click `studshift.exe`. A black window opens and then a page in your browser. Leave the black window open,
   because closing it closes Studshift.
3. Press **Open .bsp** and pick your map. You can also drag the map onto `studshift.exe`.
4. Wait. Big maps take longer. The bar at the bottom says what it is doing.

Your map file is not changed. Studshift puts its own files in `Documents\Studshift Maps`.

## Part 4: look around and change things

| To | Do this |
|---|---|
| move | W, A, S, D |
| go down or up | Q or E |
| turn the view around the map | drag with the left mouse button |
| look around | drag with the right mouse button |
| zoom | scroll |

The tabs across the top:

- **Map and parts:** lighting, ground blending, water and the list of parts. Tick **show where teleports lead** to check
  them.
- **Models:** see and rename objects such as rocks and trees.
- **Textures and VMTs:** every picture that would be uploaded.
- **Lights:** brightness, reach and colour.
- **Upload and Studio:** sending it to Roblox.

The **Scale** box at the top changes how big the map is. Leave it at 1/16 if you are not sure.

Some maps fade one ground texture into another. For those you also get two choices. Leave them alone if you are not sure.

| Choice | Effect |
|---|---|
| 4 steps | hard stripes, looks bad |
| 8 steps (normal) | a soft fade |
| 16 steps | a bit softer, may lag more |
| separate textures (normal) | sharp |
| shared texture | fewer uploads, blurry up close |

After changing anything, press **Save and rebuild**.

## Part 5: upload

1. Open **Textures and VMTs** and look at every ticked picture. Untick anything with links, QR codes, rude words,
   nudity or real people. Red ones are already unticked.
2. Tick **i checked every ticked picture**.
3. Open **Upload and Studio**. Check the map name and the creator's name.
4. Press **Upload** and wait until the bottom bar stops working. If some fail, press **Upload** again. Only the missing
   ones are sent.

## Part 6: put it in Studio

The account signed in to Studio must be the account that made the key. Otherwise the models do not load. This is where
the two paths differ.

### Path A: you used an alt

1. Open Roblox Studio and sign in to your **alt**. If it is signed in to your main, sign out or switch accounts from the
   account menu.
2. In Studshift, press **Copy place path**.
3. Click on Studio, press **Ctrl+O**, paste into the file name box and press Enter. Use this instead of **Open in
   Studio**, which may open your main account.
4. In Studshift, press **Copy Studio script**.
5. In Studio, turn on the **Command Bar** (look in the View or Window menu). Paste into it and press Enter.
6. Wait until the models appear and the Output window stops printing.
7. Use **File**, then **Save to File As**, and save the place somewhere you can find it, such as your Desktop.
8. In Studshift, press **Make Open Use**. Do not skip this on Path A, or your main account cannot load the textures and
   models. It cannot be undone.
9. In Studio, sign out of the alt and sign in to your **main**.
10. Use **File**, then **Open from File**, and pick the place you saved. You can now publish it from your main.

### Path B: you used your main

1. Make sure Studio is signed in to your main.
2. In Studshift, press **Open in Studio**.
3. Press **Copy Studio script**.
4. In Studio, turn on the **Command Bar** (look in the View or Window menu). Paste into it and press Enter.
5. Wait until the models appear, then save the place with **File**, **Save to File As**.
6. **Make Open Use** is only needed if another account will use the map. It cannot be undone.

### Skipping the copy and paste

Before uploading, you can tick **run the studio script for me**. It adds a small plugin to Studio that runs the script
when the place opens. Restart Studio if it was already open. You still need the right account signed in.

## Part 7: test it

Press **Play** in Studio. Walk and surf the map. Check where you spawn, the start and finish, and how the ground, sky
and water look.

A place you already opened does not change by itself. If you rebuild in Studshift, upload again and open a fresh copy.

## Switching between accounts later

Studshift remembers what it has uploaded so it does not send things twice. It does not know which account they went to.
If you change to a key from a different account, delete `Documents\Studshift Maps\cache\uploads.json` before uploading.
Everything is then uploaded again to the new account.

## If something goes wrong

| Problem | Try |
|---|---|
| `dotnet` is not recognized | install the .NET 10 SDK, then close PowerShell and open it again |
| "BSPSource was not found" | run the first build line again, or make sure the `bspsrc` folder is next to the exe |
| **Upload** is greyed out | give Studshift the key, and tick the checked box in **Textures and VMTs** |
| upload says the key is wrong or not allowed | check the permissions on the key, or make a new one |
| models do not appear in Studio | sign Studio in to the account that made the key |
| textures are missing on your main | run the script on the alt again, then press **Make Open Use** |
| **Make Open Use** finds no mesh IDs | run the Studio script first, then press it again |
| something from the map is missing | see **What did not carry over** in **Upload and Studio** |
