# Apollo

A free overlay for Bee Swarm Simulator on Windows. It reads the game's picture and shows buff timers, honey per second, pollen per second, zoom windows for Field Boost, Super Smoothie and Purple Potion, wax and macro counters, dispenser timers, and alerts for Dark Flames and Golden Cogmower. It works with red, blue and white hives.

## What it does and does not do

- It takes pictures of the Roblox window and reads the numbers and icons in them.
- On Windows 11 it can read the Roblox window even when something lies on top, for example another overlay over your honey. It uses Windows' own window capture, the same kind that recording programs use. The code is in [WindowGrab.cs](src/WindowGrab.cs). On Windows 10 the places Apollo reads must be free.
- It does not inject anything, and it does not read or change Roblox's memory or files.
- It does not farm or walk for you.
- **It can press keys, in two features only.** Both are off until you set them up.
  - "45 degree turn": one press from you gives one press of `,` or `.` in the game. The code is in [CameraTurn.cs](src/CameraTurn.cs).
  - "Hotbar macro": two small macros. When you start one, it presses the slot keys you picked (1-7), each with its own time from 1 second to 30 minutes, and only while Roblox is in front. They are always off when Apollo opens. The code is in [StingerMacro.cs](src/StingerMacro.cs).
- The dispenser timers read the box at the top of the game and the messages on the right. While a dispenser's box is on screen, Apollo also checks if you press E or click the box, so it knows you took it. It does not watch any other keys for this, and nothing is saved except the timers. The code is in [PromptBox.cs](src/PromptBox.cs).
- You can choose the hotkeys yourself with the Hotkeys button on the front page. The code is in [Hotkeys.cs](src/Hotkeys.cs).

## When it uses the internet

- **Prices:** the price window opens bssmvalues.com inside Apollo.
- **Updates:** when Apollo opens, it asks this GitHub page if there is a new version. It sends nothing about you or your settings, and you can turn it off under Settings, Account. It only downloads a new version when you press "Update now", and only uses the file if its SHA256 matches the one GitHub shows. The code is in [Updater.cs](src/Updater.cs).
- **Apollo Pro:** only if you press "Check for Apollo Pro" yourself. Your browser then opens a page where you sign in with Patreon and Discord. Apollo never sees your passwords. It makes a random key for your PC and sends it to the Apollo Pro server, so the server knows which PC is signed in. If you never press the button, Apollo never talks to that server. The code is in [Pro.cs](src/Pro.cs).

Apollo is not made or approved by Roblox or Onett. Nobody can promise how they will treat any tool, so use it at your own risk.

## Free and Pro

Apollo is free, and the code for the free version is here. Apollo Pro is a paid membership with extras, such as more themes and voices. Its extra code is not in this repository. You do not need Pro to use Apollo or to get updates.

## Download

Get `Apollo.exe` from **Releases** on this page. You do not need to install .NET.

Apollo is new and not signed, so Windows may show a blue warning. If you are not sure about the file, scan it yourself or build it from the code below.

## Build it yourself

You need the .NET 10 SDK.

```
dotnet publish src -c Release -r win-x64 --self-contained true -p:EnableCompressionInSingleFile=true -o build
```

## Check that the download matches this code

Version 3.1.10 was built from this code with .NET SDK 10.0.302. Building it again on the same PC gave exactly the same file:

    SHA256 CB77673C472EBBFC49481F80FE6A9D18336A0F67B19819377B365EC4E32C3D46

Other SDK versions can give a different file.

## Pictures, fonts and other parts

Pictures from Bee Swarm Simulator belong to their owners and are not covered by the licence of this code. The fonts use the licence in [OFL.txt](src/fonts/OFL.txt). Five of the voices were made with Kokoro-82M (Apache 2.0), see [voices-license.txt](src/sounds/voices-license.txt). WebView2 uses the licence in [webview2-license.txt](src/model/webview2-license.txt).

The comments in the code are in Danish.
