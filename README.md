<p align="center">
  <img src="docs/images/banner.png" alt="Padglow: battery, charging and light colours for your PS5 controllers" width="100%">
</p>

<p align="center">
  <b>Know which controller is which, and how much battery it has left. Without guessing.</b>
</p>

<p align="center">
  <img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-4C7DFF?style=flat-square&logo=windows&logoColor=white">
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8-8E6CFF?style=flat-square&logo=dotnet&logoColor=white">
  <img alt="PS5 controllers" src="https://img.shields.io/badge/controllers-DualSense%20%26%20Edge-2BB673?style=flat-square">
  <img alt="No drivers needed" src="https://img.shields.io/badge/drivers-none%20needed-FFB020?style=flat-square">
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-FF5A5F?style=flat-square"></a>
</p>

---

## The story

It started on a couch, with four PS5 controllers and an old football game.

Three of the controllers are white and one is red, and every so often one of them would just die in the middle
of a match. Windows had no idea which pad was which, and it definitely couldn't tell me how much battery any of
them had left. So we'd swap, plug in a cable, lose track again, and repeat.

I wanted something tiny: a little icon in the tray that tells me, at a glance, which controller is which and when
it needs charging. It grew a bit from there. The controllers now light up in their own colours, there's a gentle
heads-up before one runs flat mid-game, and it even guesses how long until a charging pad is full.

That's Padglow. It's small, it stays out of the way, and it's made for nights with friends on the couch.

## What it does

- 🎮 **Every controller at a glance.** Each one gets a name, a colour and a player number, so "the white one"
  becomes *White Fang* and *Ghost*.
- 💡 **Matching lights.** The controller's light bar glows in its Padglow colour and the player lights show its
  number, so the pad in your hands matches what's on screen.
- 🔋 **Honest battery.** Controllers only report battery in 10% steps, so Padglow shows them as a 10-bar meter
  and smooths out the little jumps up and down.
- ⚡ **Charging, with a finish time.** "Full in ~1 h 15 min". It learns how fast each controller charges, and
  keeps separate speeds for a PC port and a wall charger.
- 🔔 **Heads-up while you play.** A small see-through note slides into the top-right corner at 50, 30, 20 and
  10%, then gets out of the way. It never steals focus from your game.
- 👋 **Hello and goodbye pop-ups.** A little card when a controller connects or finishes charging.
- 🫧 **One quiet tray icon.** Click it for a flyout with all your controllers; a red dot means one is low, an
  amber dot means one is charging.
- 👀 **"Which one is this?"** Press any button on a controller and its card lights up and gives a little wiggle.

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

You'll need Windows 10 or 11 and the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)
(most gaming PCs already have it).

There's no installer yet, so for now you build it yourself. It takes about a minute:

```powershell
git clone https://github.com/BedirT/padglow.git
cd padglow
dotnet publish -c Release -o "$env:LOCALAPPDATA\Programs\Padglow"
& "$env:LOCALAPPDATA\Programs\Padglow\padglow.exe"
```

(Building needs the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) rather than just the runtime.)

Then:

1. **Turn your controllers on.** If one has never been paired with this PC, hold **PS + Create** until the light
   blinks fast, then add it in *Settings → Bluetooth & devices*.
2. **Give them names.** Click a name to rename it.
3. **Pick colours.** Click the controller drawing to choose its light colour and its real shell colour.
4. **Drag the tray icon** out of the `^` overflow onto your taskbar so it's always visible.
5. Open ⚙️ settings and switch on **Start with Windows** if you like.

## Good to know

**You can play while it charges.** Plug the controller into any charger (wall plug, power bank or PC) and press
the PS button. It stays on Bluetooth and keeps working. If it was off when you plugged it in, it'll only charge
until you press PS.

**Works alongside DS4Windows and Steam.** Padglow only reads the controllers, so your games and other tools carry
on as normal. If you use DS4Windows' *Hide DS4 Controller* (HidHide), add `padglow.exe` to HidHide's allowed apps.

**Fullscreen games.** The in-game alert shows on top of borderless and windowed games. Games in true exclusive
fullscreen can hide any overlay, so switch those to borderless if you want the alerts.

**Why "~45%"?** The controller only knows its battery in 10% steps (and estimates it from voltage), so Padglow
shows the middle of the step and is honest about it with a little `~`.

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
- Everyone on the couch who lost a match to a dead controller. This one's for you.

---

<sub>
💜 <b>Built with Claude.</b> Padglow was designed and written together with Claude, Anthropic's AI assistant,
as a pair programmer. The ideas, the testing on real controllers and the couch were very much human.
</sub>

<sub>
Padglow is a fan-made tool and isn't affiliated with or endorsed by Sony. PlayStation, PS5 and DualSense are
trademarks of Sony Interactive Entertainment Inc.
</sub>
