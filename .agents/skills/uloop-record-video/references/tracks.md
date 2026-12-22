# record-video: `--track` runtime values

`--track` reads up to 8 values from scene objects on every captured frame. Each value is drawn in a band
below the game image in the video, and the response reports it per frame and as a summary. You can then
see `Player.velocity.y` next to the frame where the jump glitched, with no logging code added.

```bash
uloop record-video --seconds 3 --trigger "simulate-keyboard --action Press --key Space" \
  --track "Player:Rigidbody.velocity.y,Player:Transform.position.y"
```

## Spec grammar

`<path>:<Type>.<member>[.<member>...]`

- `<path>`: the object name, or `Parent/Child` to tell objects with the same name apart. A path matches
  from the object up through its parents. A leading `/` anchors it at a scene root. The path is
  everything before the first `:`, so names with dots or spaces are fine.
- `<Type>`: a component's simple name (`Rigidbody`, `PlayerController`), or `GameObject`. When two loaded
  types share a simple name, the error lists both in bracketed form:
  `[MyGame.Player+Movement, Assembly-CSharp]`. Nested types use `+`. A bracketed name contains a comma,
  so pass it in the JSON form (below).
- `<member>`: up to 6 steps. Each step is an instance field (public or private), or one of these engine
  properties:
  - `Transform`: `position`, `localPosition`, `eulerAngles`, `localEulerAngles`, `localScale`.
  - `Rigidbody` / `Rigidbody2D`: `velocity`, `linearVelocity`, `angularVelocity`, whichever the
    Unity version has.
  - `GameObject`: `activeSelf`, `activeInHierarchy`.
  - `Behaviour`: `enabled`.
  - `CanvasGroup`: `alpha`.

  No other property is read, because a getter can run project code or change state. To read the value
  behind a property, track its field instead (for example a `[SerializeField] int score`).
- The last step must be an integer, float, double, bool, enum or string. A struct such as `Vector3` needs one
  more step: `Transform.position.y`.

A member typed `object`, an interface or an abstract class has no members that can be resolved before the
recording starts, so a spec cannot step through it.

## Passing several specs

The CLI keeps only the last `--track`. Pass every spec in one value:

- Comma form: `--track "A:Transform.position.x,B:Transform.position.x"`. It cannot carry a bracketed type
  name such as `[MyGame.Health, Assembly-CSharp]`, which always has a comma, or an object name with a comma.
- JSON form, for those cases: `--track '["Enemy, big:Transform.position.x","Hud/Score:[MyGame.Score, Assembly-CSharp].value"]'`.
  - zsh/bash and PowerShell 7 (`pwsh`): single-quote the JSON as shown.
  - Windows PowerShell 5.1: it removes unescaped double quotes from native command arguments, so escape
    them as `\"`: `--track '[\"Enemy, big:Transform.position.x\"]'`.

`--track` works with `start` and with the one-shot `--seconds`/`--trigger`. With `stop`, `status` or `mark`
it is an error, so a mistyped command cannot stop a recording before it is rejected.

## What start checks

These checks fail at start, before any file exists: a spec that does not parse, an unknown or ambiguous
type, a missing or non-allowlisted member, a non-scalar last step, a path that matches several objects,
an object with two of that component, a video too narrow for the band (under about 90 px), or one too tall
for the GPU texture limit once the band is added.

An object that does not exist yet is not an error. Its frames report `missing` until it appears. When
an object is found, the track stays bound to it until it is destroyed, so renaming or reparenting it
does not lose the track. The search covers loaded scenes, including inactive objects. It does not cover
DontDestroyOnLoad objects or a Prefab Stage.

## The band in the video

Below the game image, the band shows `t=<seconds>s  capture=<n>`, then one `label=value` cell per track,
in two columns when the video is wide enough. Labels are `<object>.<member chain>`. When two labels would
be the same, the component type is added. If they are still the same, `#<track number>` is added. Values
keep up to 12 characters, and a long label is cut from the left with `..`. Floats show 3 decimals. `-` means
no value. Text outside ASCII is drawn as `?`; the JSON has the real text.

The encoded video is the game size plus `TrackBandHeight` pixels. `BurstSheetPath` and `TimelineSheetPath`
show the game image only, with no band. Frames cut later with `--video` include the band.

## In the response

- `Tracks[]`: one entry per spec with `Spec`, `Label`, `ValueType` (`integer`, `number`, `bool`, `enum`,
  `string`), frame counts (`ValueFrames`, `MissingFrames`, `NullFrames`, `AmbiguousFrames`, `ErrorFrames`),
  `First`/`Last` and, for numbers, `Min`/`Max`, each with its `...Seconds`, and `FirstError`.
- `BurstFrames[].Values`, `TimelineFrames[].Values` and, in the `AnalysisPath` file, `Samples[].Values` list
  one value per track, in spec order. `ValueIssues` appears only on frames where a track had no value. It names why:
  - `missing`: no object or component.
  - `null`: a step was null.
  - `ambiguous`: several objects matched.
  - `error`: the read threw.
- NaN and infinities are written as the strings `"NaN"`, `"Infinity"` and `"-Infinity"`. Integers beyond
  2^53-1 are written as strings, so JavaScript-based readers keep every digit.
- Values are read once per captured frame, at the time the frame is captured.
