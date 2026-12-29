# Apollo

A free overlay for Bee Swarm Simulator on Windows. It reads your screen and shows buff timers, honey per second, pollen per second, and wax and macro counters.

## What it does and does not do

- It takes pictures of the Roblox window and reads the numbers and icons in them.
- It does not inject anything, and it does not read or change Roblox's memory or files.
- It does not farm, walk or play for you.
- **It can press a key, in one feature only.** "45 degree turn" is off until you pick keys for it. Then one press from you gives one press of `,` or `.` in the game. The code is in [CameraTurn.cs](src/CameraTurn.cs).
- The price window opens bssmvalues.com inside Apollo. Nothing else in Apollo's own code uses the internet.

Apollo is not made or approved by Roblox or Onett. Nobody can promise how they will treat any tool, so use it at your own risk.

## Download

Get `Apollo.exe` from **Releases** on this page. You do not need to install .NET.

Apollo is new and not signed, so Windows may show a blue warning. If you are not sure about the file, scan it yourself or build it from the code below.

## Build it yourself

You need the .NET 10 SDK.

```
dotnet publish src -c Release -r win-x64 --self-contained true -p:EnableCompressionInSingleFile=true -o build
```

## Check that the download matches this code

Version 2.7.2 was built from this code with .NET SDK 10.0.302. Building it again on the same PC gave exactly the same file:

    SHA256 D8A66EE7435CA63A127E3FCD18215C20175B1B3D0F57E33F4E12F77DAB25BE16

Other SDK versions can give a different file.

## Pictures, fonts and other parts

Pictures from Bee Swarm Simulator belong to their owners and are not covered by the licence of this code. The fonts use the licence in [OFL.txt](src/fonts/OFL.txt). WebView2 uses the licence in [webview2-license.txt](src/model/webview2-license.txt).

The comments in the code are in Danish.