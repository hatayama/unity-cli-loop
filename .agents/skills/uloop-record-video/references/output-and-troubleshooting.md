# record-video: output, numbers, extraction, and troubleshooting

## Output

Every action returns JSON containing:

- `Success`: Whether the request completed.
- `Message`: Human-readable status.
- `Action`: Echoes the executed action.
- `IsRecording`: Whether a recording is active after this call.
- `OutputPath`: Absolute path of the video file. Open this path; do not search the directory. A window recording uses the `window_` name prefix instead of `gameview_`.
- `Width` / `Height`: Encoded resolution after `--resolution-scale` and even rounding (0 when none). `SizeNote`: set when an odd side was padded (see Troubleshooting).
- `FrameRate`: Output fps (0 when none).
- `Quality`: Bitrate preset in use.
- `EncodedFrameCount`: Frames written to the encoder.
- `SkippedFrameCount`: Frame slots that could not be captured (Game View closed or resized, or encoder refused a frame). The video keeps its timeline; skipped slots are simply missing.
- `ElapsedSeconds`: Seconds since start (frozen after stop).
- `ThrottledInBackground`: Returned by a successful `start` only. `true` means Unity updates too slowly behind other windows to keep `FrameRate`, so frames will be missing.
- `StoppedBy`: Why the recording ended — `"cli"`, `"max-duration"`, `"play-mode-exit"`, `"window-closed"`, `"assembly-reload"`, or `"editor-quit"`. Omitted while recording.

A stopped recording (from `stop`, a one-shot, or `status`/`stop` after an auto-stop) also returns:

- `AnalysisPath`: `<stem>_frames.json` beside the video, with every captured frame's measurements (`Samples`) and the sheets' frame lists. Extraction reads it.
- `BurstSheetPath` / `BurstSheetColumns` / `BurstAnchor` / `BurstFrames`: The burst sheet (`<stem>_burst.png`, 4 columns, top-left first), up to 32 consecutive frames around the anchor: 16 before it and 16 after (15 after a largest-change anchor, which is itself a tile). Fewer when the anchor is within 16 frames of the start or the recording stops before the frames after it are filled. `BurstAnchor` is `"mark"` when a mark was made (a later mark replaces an earlier one), otherwise `"largest-change"`. Omitted when fewer than two frames were captured, or nothing changed and there was no mark. A one-shot's `--lead-seconds` beyond 16 frames (about 0.5 s at 30 fps) adds frames only to the video, not to the sheet; read them with `--sheet-from`/`--sheet-to`.
- `TimelineSheetPath` / `TimelineSheetColumns` / `TimelineFrames`: The timeline sheet (`<stem>_timeline.png`, 5 columns), tiles half a second apart; past 40 tiles every other one is dropped and the spacing doubles, so it always covers the whole recording. Written whenever at least one frame was captured.
- `MarkSeconds`: The seconds of every mark accepted.
- `FrameChange`: The numbers below.
- `Audio`: Only for a recording started with `--audio`. See [Audio](#audio).

Each entry of `BurstFrames` and `TimelineFrames` is `{CapturedIndex, EncodedFrame, Seconds}`. `Seconds` is the capture clock, the same clock as `MarkSeconds`. `EncodedFrame` is the frame number in the video. The two clocks can drift by a frame or more, so match frames by `EncodedFrame`.

A one-shot (`--seconds`/`--trigger`) adds `OneShot`: `Seconds`, `SizeNote`, `FocusWindowNote` (only when Unity was too slow behind other windows: whether uloop could bring it to the front while recording), `TriggerCommand`, `TriggerResult` (`Command`, `Completed`, `Response` holding the trigger's own JSON, `Error`, `Explanation`), `MarkAccepted`, and `Warning` when the mark was refused or a pause point paused Play Mode. A failed trigger or a cancelled one-shot still stops the recording, but exits 1 with nothing on stdout: the error envelope on stderr (`RECORD_VIDEO_TRIGGER_FAILED` or `RECORD_VIDEO_CANCELLED`) carries the stop response, `OneShot` included, in `Error.Details.Recording`. `RECORD_VIDEO_STOP_FAILED` means the stop itself failed; its `Error.Details.Recording` holds what the stop returned; check `--action status`.

## Reading the numbers

The analysis shrinks each frame to tiles of at most 320 px wide and splits it into a grid of up to 64 columns. A cell "changed" when its mean difference is `CellChangedThreshold` (8 of 255) or more.

- `CapturedFrameCount`: Frames measured.
- `MeanVsPrevious`: Mean difference against the previous frame, over the whole recording.
- `LargestChange`: The frame with the most changed cells against the previous one (`CapturedIndex`, `EncodedFrame`, `Seconds`, `ChangedCellsVsPrevious`). Omitted when no frame changed in 2+ cells.
- `FramesChangedVsPrevious`: Frames with 2+ changed cells against the previous frame.
- `FramesChangedVsPreviousMatchingTwoBack`: Of those, frames that match the frame two before (at most 1 changed cell): the A-B-A pattern of a one-frame blink.
- `TopAlternatingCells`: Up to 3 cells where A-B-A happened most, with `Count`, the cell's `Column`/`Row`, and its rectangle `TopLeftX`/`TopLeftY`/`Width`/`Height` in video pixels from the top-left corner. With `--resolution-scale` below 1 these differ from Game View coordinates.

These are measurements, not verdicts:

- Do not conclude "it still flickers" from `FramesChangedVsPrevious` alone. Smooth pulsing, scrolling, or anything always moving keeps it high after the flicker is fixed. A blink shows as high `FramesChangedVsPreviousMatchingTwoBack` and a high `Count`; smooth change keeps both low.
  - Measured, 63- and 61-frame recordings of the same element: a one-frame blink gave 62 / 30 / 30 (FramesChangedVsPrevious / MatchingTwoBack / top Count); after fixing it to a 1 s pulse, 58 / 3 / 4.
- When something else on screen keeps moving, whole frames never match two back, but the per-cell `Count` still shows the blinking cell.
- An area smaller than one cell (1/64 of the width) does not register. Read the burst sheet for small elements.
- Record the broken state first and check the symptom shows. If it does not, the numbers cannot confirm the fix; say so.

## Audio

`--audio` writes what the active AudioListener hears into the video as a stereo track (AAC in `.mp4`, Vorbis in `.webm`). The Editor's Mute Audio does not silence it. When the game switches to another listener, the recording follows it. Without `--audio` the file has no audio track. On a surround output only the front left and right channels are recorded.

`Audio` holds:

- `SampleRate` / `Channels`: The track's format.
- `Silent`: `true` when nothing reached -60 dBFS.
- `PeakDbfs`: The loudest sample. Omitted when `Silent` is `true`.
- `SoundRanges`: When sound played, as `{StartSeconds, EndSeconds, PeakDbfs}` on the same clock as `MarkSeconds` and the sheets' `Seconds`. Measured in 50 ms steps; a pause shorter than 0.2 s does not split a range. At most 20 ranges; `SoundRangesTruncated` is `true` when there were more.
- `SilenceInsertedSeconds`: Silence added because no audio arrived, for example while no listener was enabled.
- `RejectedSeconds`: Audio the encoder refused. Above 0, that much sound is missing from the file although `SoundRanges` counts it.
- `DiscardedSeconds`: Audio left out to keep the sound in step with the video, because more arrived than time had passed. Neither the file nor `SoundRanges` has it.

To check that a sound plays at the right moment, compare its `StartSeconds` with `MarkSeconds` or with the tile that shows the event. `StartSeconds` is the start of the 50 ms step the sound began in, so it can read slightly earlier than the event; treat a difference under 0.1 s as simultaneous.

CRI ADX, Wwise, and FMOD Studio play through their own output instead of Unity's mixer, so `--audio` does not hear them. `Silent: true` while you can hear the game usually means that.

A start with `--audio` fails, and writes no file, when:

- it is combined with `--window-name`;
- Unity's Audio module (`com.unity.modules.audio`) is not enabled;
- no AudioListener is enabled in the loaded scenes;
- the AudioListener's GameObject also has an AudioSource → move the AudioSource to a child object;
- Play Mode is paused → resume it first (a pause during the recording is fine and records silence);
- Unity's audio clock stands still for another reason → turn off Disable Unity Audio in Project Settings > Audio;
- Unity mixes faster than real time, which it does without a sound device, as in a Linux container → start a virtual one before the Editor, then restart the Editor:

```bash
export XDG_RUNTIME_DIR="${XDG_RUNTIME_DIR:-$(mktemp -d)}"
pulseaudio -D --exit-idle-time=-1
pactl load-module module-null-sink sink_name=uloop_null
pactl set-default-sink uloop_null
```

## Cutting frames out of a finished recording

```bash
uloop record-video --video <OutputPath> --frame-at <seconds>
uloop record-video --video <OutputPath> --sheet-from <seconds> --sheet-to <seconds>
```

- Needs `ffmpeg` on PATH. It never contacts Unity, so it works while the Editor is closed or busy. Without ffmpeg it fails with `FFMPEG_NOT_FOUND`; the sheets and numbers written at stop are still beside the video.
- Seconds are on the capture clock: pass `MarkSeconds` or a tile's `Seconds`. Each maps to the frame showing the last capture at or before it, clamped to the recording.
- `--frame-at` writes `<stem>_frame_<ms>.png` at full size and returns `FramePath`.
- `--sheet-from`/`--sheet-to` writes `<stem>_sheet_<fromMs>_<toMs>.png` and returns `SheetPath`, `Columns` (5), and `TileWidth` (320). Every frame of the range up to 40; a longer range keeps every n-th frame.
- Both return `Frames` as `{EncodedFrame, CapturedIndex, Seconds}`. A frame the encoder repeated to keep pace reports the capture it repeats.
- Only recordings with `<stem>_frames.json` beside them can be cut. Extraction takes no other options. `FFMPEG_FAILED` carries the end of ffmpeg's output in `Details.Stderr`; a time past the end of the video also ends there.

## Troubleshooting

- `Success: false` with `Message` "A recording is already in progress" → run `stop` first, then `start` again.
- `Success: false` with "Play Mode view RenderTexture is not available" → open the Game View tab (`uloop game-view-mode --to GameView`) and make sure a camera renders.
- `SkippedFrameCount` growing while `EncodedFrameCount` stays flat → the Game View is closed, hidden, or resized. Restore it; recording resumes without restarting.
- No frame changes although the game moves → another tab was opened over the Game view during the recording, so Unity stopped rendering it. Switch back to the Game tab and record again.
- `CapturedFrameCount` far below `EncodedFrameCount` → the Editor drew fewer frames than the video needs, so frames repeat.
  - `ThrottledInBackground: true`, or a `FocusWindowNote` → Unity is slow because it is behind other windows. For the Game View, stop Play Mode and start it with `uloop control-play-mode --action Play`, which keeps it at full speed there. For `--window-name`, record with `--seconds` instead of `--action start`: it brings Unity to the front when needed. If the `FocusWindowNote` says that failed, as it always does on Linux, ask the user to bring Unity to the front, then record again.
  - Otherwise the scene is too heavy: lower `--frame-rate` or lighten the scene.
- `Success: false` with "Window '...' not found" → pick the right title from the `Open windows:` list in the message, or use `--match-mode prefix`.
- `StoppedBy` is not `"cli"` → the recording ended on its own; the file is still valid up to that point.
- A compile auto-stops and finalizes the recording (when Unity's Script Changes While Playing is `Recompile After Finished Playing`, the compile is refused instead and the recording continues). Exiting Play Mode stops a Game View recording; a `--window-name` recording keeps running.

## Notes

- H.264 needs even sizes. At `--resolution-scale 1` an odd side gets one black line (right column or bottom row) and the image is not scaled, so one-pixel lines stay sharp; `SizeNote` (start response, and `OneShot` in a one-shot) says so. A scaled recording rounds down to even.
- The recording is wall-clock paced, so Play Mode pause records a still image, not a gap.
- To count or time single frames, keep `--frame-rate` at or below the game's own frame rate (often `Application.targetFrameRate`). Above it, some pictures are captured twice, so the spacing between `BurstFrames` no longer follows the game's frames.
- A window recording survives Play Mode stopping, but entering Play Mode with domain reload enabled (Unity's default) ends it with `StoppedBy: "assembly-reload"`.
- Default output is H.264 `.mp4` on macOS/Windows and VP8 `.webm` on Linux. An explicit `.webm` path uses VP8 on every host.
- Default recordings under `.uloop/outputs/Videos/` keep only the newest 20 files per extension; a custom `--output-path` is never pruned. The sheets and `frames.json` of a pruned video are removed with it.
