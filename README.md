<p align="center">
  <img src="docs/images/banner.png" alt="Padglow: battery, charging and light colours for your PS5 controllers" width="100%">
</p>

<p align="center">
  <b>Know which controller is which, and how much battery it has left. Without guessing.</b>
</p>

<p align="center">
  <a href="https://github.com/BedirT/padglow/releases/latest/download/Padglow-win-x64.zip">
    <img alt="Download Padglow for Windows" src="https://img.shields.io/badge/Download-Padglow%20for%20Windows-4C7DFF?style=for-the-badge&logo=windows&logoColor=white">
  </a>
  <br>
  <sub><a href="https://github.com/BedirT/padglow/releases/latest">Release notes and older versions</a></sub>
</p>

<p align="center">
  <img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-4C7DFF?style=flat-square&logo=windows&logoColor=white">
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8-8E6CFF?style=flat-square&logo=dotnet&logoColor=white">
  <img alt="PS5 controllers" src="https://img.shields.io/badge/controllers-DualSense%20%26%20Edge-2BB673?style=flat-square">
  <img alt="No drivers needed" src="https://img.shields.io/badge/drivers-none%20needed-FFB020?style=flat-square">
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-FF5A5F?style=flat-square"></a>
</p>

---

## Why I made this

A bit of it was just for fun. A bit of it was that I wanted something nice to look at, not another grey settings
window.

But mostly I wanted a few simple things. I wanted to know which controller is which. I wanted to see, clearly,
what state each one is in while it charges. I wanted to give them proper names, instead of four identical
"Wireless Controller" entries. And I didn't want to go digging through Windows' Bluetooth settings every time
just to check on a controller.

So that's Padglow.

## What it does

<table>
  <tr>
    <td width="33%" valign="top">
      <img src="docs/icons/tag.svg" width="32" height="32" alt=""><br>
      <b>Names for every controller</b><br>
      A name, a colour and a player number, so "the white one" becomes <i>White Fang</i>.
    </td>
    <td width="33%" valign="top">
      <img src="docs/icons/scan-eye.svg" width="32" height="32" alt=""><br>
      <b>Which one is this?</b><br>
      Press any button on a controller and its card lights up with a little wiggle.
    </td>
    <td width="33%" valign="top">
      <img src="docs/icons/lightbulb.svg" width="32" height="32" alt=""><br>
      <b>Matching lights</b><br>
      The light bar glows in its Padglow colour and the player lights show its number, or the pattern you pick.
    </td>
  </tr>
  <tr>
    <td valign="top">
      <img src="docs/icons/gamepad-2.svg" width="32" height="32" alt=""><br>
      <b>Drawn like the real thing</b><br>
      Set its real shell colour (white, red, …) and the drawing matches the controller in your hands.
    </td>
    <td valign="top">
      <img src="docs/icons/battery-medium.svg" width="32" height="32" alt=""><br>
      <b>Clear battery</b><br>
      A 10-bar meter, because that's how controllers report it, smoothed so it doesn't jump around.
    </td>
    <td valign="top">
      <img src="docs/icons/battery-charging.svg" width="32" height="32" alt=""><br>
      <b>Charging, with a finish time</b><br>
      "Full in ~1 h 15 min", with the next bar pulsing. It learns how fast each controller charges.
    </td>
  </tr>
  <tr>
    <td valign="top">
      <img src="docs/icons/bell-ring.svg" width="32" height="32" alt=""><br>
      <b>A heads-up while you play</b><br>
      A see-through note in the top-right at 50, 30, 20 and 10%. It never takes focus from your game.
    </td>
    <td valign="top">
      <img src="docs/icons/bluetooth-connected.svg" width="32" height="32" alt=""><br>
      <b>Connect and charged pop-ups</b><br>
      A little card when a controller connects or finishes charging.
    </td>
    <td valign="top">
      <img src="docs/icons/panel-bottom.svg" width="32" height="32" alt=""><br>
      <b>One quiet tray icon</b><br>
      Click it for all your controllers. A red dot means one is low, green means one is charging.
    </td>
  </tr>
</table>

## A quick look

<table>
  <tr>
    <td width="50%"><img src="docs/images/window-dark.png" alt="Padglow window, dark theme"></td>
    <td width="50%"><img src="docs/images/window-light.png" alt="Padglow window, light theme"></td>
  </tr>
  <tr>
    <td align="center"><sub>The main window follows your Windows dark mode…</sub></td>
    <td align="center"><sub>…and light mode.</sub></td>
  </tr>
  <tr>
    <td><img src="docs/images/flyout.png" alt="Tray flyout"></td>
    <td><img src="docs/images/popups.png" alt="Connect and battery pop-ups"><br><br>
        <img src="docs/images/alert.png" alt="In-game battery alert"></td>
  </tr>
  <tr>
    <td align="center"><sub>Click the tray icon for everything at once.</sub></td>
    <td align="center"><sub>Pop-ups, and the see-through in-game alert.</sub></td>
  </tr>
</table>

## Getting started

You'll need Windows 10 or 11 and the
[.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (most gaming PCs already have it; if
yours doesn't, Windows will offer to download it the first time you open Padglow).

1. **[Download Padglow-win-x64.zip](https://github.com/BedirT/padglow/releases/latest/download/Padglow-win-x64.zip)**
   from the [latest release](https://github.com/BedirT/padglow/releases/latest).
2. **Unzip it** somewhere it can stay, for example `%LOCALAPPDATA%\Programs\Padglow`.
3. **Open `padglow.exe`.** It isn't code-signed, so Windows SmartScreen may say it "protected your PC". Click
   *More info → Run anyway*.

Then:

1. **Turn your controllers on.** If one has never been paired with this PC, hold **PS + Create** until the light
   blinks fast, then add it in *Settings → Bluetooth & devices*.
2. **Give them names.** Click a name to rename it.
3. **Pick colours.** Click the controller drawing to choose its light colour, player lights and real shell colour.
4. **Drag the tray icon** out of the `^` overflow onto your taskbar so it's always visible.
5. Open settings (the gear in the title bar) and switch on **Start with Windows** if you like.

### Building it yourself

Prefer to build from source? You'll need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0):

```powershell
git clone https://github.com/BedirT/padglow.git
cd padglow
dotnet publish -c Release -o "$env:LOCALAPPDATA\Programs\Padglow"
& "$env:LOCALAPPDATA\Programs\Padglow\padglow.exe"
```

## Good to know

**You can play while it charges.** Plug the controller into any charger (wall plug, power bank or PC) and press
the PS button. It stays on Bluetooth and keeps working. If it was off when you plugged it in, it'll only charge
until you press PS.

**Only there when you need it.** With *Start with Windows* on, Padglow waits quietly in the background with no tray
icon. The moment a controller turns on, its icon appears and you get a "Controller connected" pop-up; when every
controller is off again, the icon goes away. You can turn this off in settings, and you can always open Padglow
from the Start menu.

**Finding the best antenna spot.** Open the signal test (the signal icon in the window's title bar). Put each
controller where someone sits and note the seat, name where the antenna is, and run a 30-second test. Move the
antenna, test again, and Padglow ranks the spots, counting the weakest seat extra so nobody gets the laggy controller.
The *Room map* tab goes further: the grid is your room, you put controllers on squares and measure, and each square
turns green, amber or red. Unmeasured squares are estimated from nearby ones, so a rough map of where controllers
work well appears after a few rounds.

**Works alongside DS4Windows and Steam.** Padglow only reads the controllers, so your games and other tools carry
on as normal. If you use DS4Windows' *Hide DS4 Controller* (HidHide), add `padglow.exe` to HidHide's allowed apps.

**Fullscreen games.** The in-game alert shows on top of borderless and windowed games. Games in true exclusive
fullscreen can hide any overlay, so switch those to borderless if you want the alerts.

**Why does it say 45%, and never 43%?** The controller only knows its battery in 10% steps (and estimates it from
voltage), so Padglow shows the middle of the step. 45% means somewhere between 40 and 50.

**Where's my stuff?** Names, colours and learned charging speeds live in `%APPDATA%\Padglow\pads.json`.

## How it works

For the curious: Padglow talks to the controllers directly over HID. No drivers, nothing installed in Windows.

- It reads each controller's input reports for the battery level, charging state and button presses, and
  identifies each controller by its MAC address, so names stick whether it's on USB or Bluetooth.
- Lights are set with the controller's own output report (with the CRC the Bluetooth version needs), using the
  same player-light patterns the PS5 uses.
- Battery readings go through a small smoother: on battery the number only goes down, while charging it only goes
  up, and a change has to hold for 45 seconds before it shows.
- The protocol details come from the open documentation in the Linux `hid-playstation` driver. Thank you to
  everyone who worked that out.

The app is C# / WPF on .NET 8. Run `padglow.exe --selftest result.txt` to check the battery and charging logic.

## Want to help?

Ideas, bug reports and pull requests are all welcome. If your controller does something odd, open an issue and
tell me which controller it is and whether it was on USB or Bluetooth. That usually gets to the bottom of it.

## License

[MIT](LICENSE). Use it, change it, share it.

## Thanks

- The Linux kernel `hid-playstation` driver and its authors, for documenting how these controllers talk.
- The DS4Windows community, for years of making PlayStation controllers feel at home on Windows.
- [Lucide](https://lucide.dev) for the icons in this README ([ISC license](docs/icons/LUCIDE-LICENSE.txt)).

---

<sub>
<img src="docs/icons/sparkles.svg" width="14" height="14" alt="" align="absmiddle"> <b>Built with Claude.</b> Padglow was designed
and written together with Claude, Anthropic's AI assistant, as a pair programmer. The ideas and the testing on real
controllers were very much human.
</sub>

<sub>
Padglow is a fan-made tool and isn't affiliated with or endorsed by Sony. PlayStation, PS5 and DualSense are
trademarks of Sony Interactive Entertainment Inc.
</sub>
