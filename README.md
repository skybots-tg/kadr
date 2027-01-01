<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/en/head-dark.png">
    <img src="docs/en/head.png" width="330" alt="Kadr">
  </picture>
</p>

<h3 align="center">Screenshots and screen recording for Windows</h3>

<p align="center">
  <a href="https://github.com/skybots-tg/kadr/releases/latest/download/Kadr.exe">
    <picture>
      <source media="(prefers-color-scheme: dark)" srcset="docs/en/download-dark.png">
      <img src="docs/en/download.png" width="264" alt="Download for free">
    </picture>
  </a>
</p>

<p align="center">Windows 10 and 11, no ads, no account<br><a href="README.ru.md">На русском</a></p>

https://github.com/user-attachments/assets/a9a47934-7e43-40de-9cdb-022c59893021

## Show

Press `PrtSc`, select an area, draw an arrow. `Enter`, and the picture is on your clipboard.

![Selecting an area, an arrow and the Copy button](docs/en/show.webp)

## Hide

Phones, names and amounts go under pixels, blur or a solid box. Or blur everything around the thing that matters.

![Four ways to hide what others shouldn't see](docs/en/hide.webp)

## Record

An area, a window or the whole screen, with computer sound and your microphone. The video is ready to paste into a chat.

![Recording a window, and the finished video in the corner](docs/en/record.webp)

## Pin

A screenshot stays above all windows for as long as you need it. The mouse wheel changes its size.

![A pinned screenshot above a form](docs/en/pin.webp)

## And also

- Window shots with a soft shadow on a transparent background: `Space`, then click the window
- A loupe at the cursor with the pixel grid, coordinates and color
- A thumbnail in the corner after every shot: drag it into a chat, a browser or a folder
- Shapes, pen, highlighter, text and numbered steps
- Works offline, sends nothing anywhere, updates itself

## Install

1. Download [Kadr.exe](https://github.com/skybots-tg/kadr/releases/latest/download/Kadr.exe) and run it
2. Click **Install**, no admin rights needed
3. Press `PrtSc`

If Windows says "Windows protected your PC", click **More info**, then **Run anyway**. That happens to programs without a paid signature.

You don't have to install it: **Run without installing** starts Kadr straight from the downloaded file.

## Hotkeys

| Keys | Action |
|---|---|
| `PrtSc` or `Ctrl+Shift+4` | Capture an area |
| `Ctrl+Shift+5` | Capture a window |
| `Shift+PrtSc` or `Ctrl+Shift+3` | Capture the whole screen |
| `Ctrl+Shift+6` | Record a video, again to finish |
| `Enter` or `Ctrl+C` | Copy and close |
| `Ctrl+S` | Save as |
| `Ctrl+P` | Pin above all windows |
| `Esc` | Cancel |

Capture and recording hotkeys can be changed in the settings.

<details>
<summary>All keys and finer points</summary>

<br>

| Keys | Action |
|---|---|
| `Space` | Before selecting: window mode. While selecting: move the frame |
| `Shift`, `Alt` | A square, selecting from the center |
| Arrow keys | Move the frame by one pixel |
| Click without selecting | Take the window under the cursor |
| `Alt` + click on a window | A window shot without the shadow |
| `A` `R` `O` `P` `H` `T` `N` `B` | Arrow, rectangle, oval, pen, highlighter, text, counter, blur |
| `1`–`9`, `[` `]` | Color, thickness |
| `Ctrl+Z`, `Ctrl+Y` | Undo, redo |
| Wheel, `Ctrl` + wheel | Size and opacity of a pinned screenshot |

- An arrow can be bent: pull it by the middle. Every mark can be selected, moved and recolored
- Up to 60 frames a second, with a countdown, a pause and a way to throw away a bad take. The frame and the buttons never show up in the video
- While choosing what to film, `Enter` takes the whole screen, `Space` the same area as last time, and one more `Enter` starts recording

</details>

<details>
<summary>Where screenshots go, and how to uninstall</summary>

<br>

A screenshot goes to the clipboard and to `Pictures\Screenshots`, a video to the same folder. The folder, the format (PNG or JPEG in three levels), quality and frame rate are in the settings.

To uninstall: Settings → Apps → Kadr → Uninstall. Your screenshots are kept.

</details>

<details>
<summary>Build from source</summary>

<br>

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```
dotnet build -c Release
dotnet run --project tests -c Release
```

</details>

## License

MIT
