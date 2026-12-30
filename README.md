# Race Overlay

Race Overlay is a Windows desktop app that puts configurable timing panels over iRacing. The home menu lets you choose which panels to show, move and resize each one, and control the fields, colors, text size, timing precision, and background opacity. You can configure everything using sample data before joining a session.

[Download RaceOverlay.exe for Windows x64](https://github.com/mikekochEL/iracing-overlay/releases/download/v0.1.0/RaceOverlay.exe) · [View all releases](https://github.com/mikekochEL/iracing-overlay/releases)

## Get started

1. Download and open `RaceOverlay.exe`. The release includes the .NET runtime.
2. In the home menu, use the checkboxes to enable overlays. Select an overlay to change its fields, appearance, and placement.
3. Click **Arrange on desktop** or press **Ctrl+Shift+O**. Drag the **Move** handle and use **Resize** to adjust each panel. For exact placement, enter desktop pixel coordinates in the menu and select **Apply position**.
4. Click **Lock overlays** or press **Ctrl+Shift+O** again. With iRacing in **borderless windowed mode**, locked panels stay above the active simulator window and let clicks pass through. They hide when you switch to another app.

Race Overlay reads the simulator’s local telemetry feed as you drive. The home menu previews sample data when the simulator is disconnected.

## Overlays

### Relative timing

See the cars physically ahead and behind you, along with estimated gaps and any enabled fields such as last lap, best lap, pit status, iRating, or license. Positive gaps indicate cars ahead. Use the column order controls to change the sequence of the fields.

![Relative timing settings and sample preview in the Race Overlay home menu](https://github.com/mikekochEL/iracing-overlay/releases/download/v0.1.0/relative-timing.png)

### Lap pace

Compare rolling lap averages. Choose how many laps to include and display the time difference to the quickest recorded average. The sample count shows how many laps each average contains, which is useful after joining a session that is already underway.

![Lap pace setup with a sample five-lap comparison](https://github.com/mikekochEL/iracing-overlay/releases/download/v0.1.0/lap-pace.png)

### Head to head

Compare your pace with the nearest tracked cars ahead and behind. Sector differences appear after the app has observed both cars cross the timing points. A positive sector difference means you were faster through that segment.

![Head-to-head settings with sample sector deltas](https://github.com/mikekochEL/iracing-overlay/releases/download/v0.1.0/head-to-head.png)

The screenshots use the app’s built-in sample session. The first release is a preview. Opponent timing availability varies during a session, and live focus behavior still needs testing with iRacing running.

## Build from source

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows and run this from the repository root.

```powershell
dotnet publish .\RaceOverlay.csproj -c Release -p:PublishProfile=WindowsRelease
```

The publish profile produces the standalone Windows x64 executable at `releases\RaceOverlay.exe`.
