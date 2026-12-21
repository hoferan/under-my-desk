# Adding a pad

Under My Desk talks to a pad through a protocol class in `src/UnderMyDesk.Core/Pads/Protocols/`. The models it knows by name are listed in `src/UnderMyDesk.Core/Pads/KnownPads.cs`. The Bluetooth code in the app takes everything pad-specific from these two places, so adding a pad never touches the app project.

## Capture what the pad sends

1. Close the pad's phone app. Some pads, like the UREVO this app was tested with, accept only one Bluetooth connection at a time.
2. Start Under My Desk with `--log-frames`, for example `UnderMyDesk.exe --log-frames`.
3. Choose the pad, then walk for a few minutes: change the speed, pause, stop. Note what the console shows now and then, so you can check the decoded values against it. If the console can switch between km and miles, capture a few frames at the same speed in each.
4. Open `undermydesk.log` from Settings > Open data folder.

The log then has:

- `scan found` lines with each pad's address and advertised name
- an `identified` line with the protocol in use and what the pad reports in its Device Information service (`0x180A`): manufacturer, model and firmware
- a `notify` line with the raw bytes of every notification, decoded or not (repeats of an identical line are logged once a minute)

If the log says `unsupported pad` instead, none of the protocols fits. The line lists the pad's GATT services. Since the app subscribes to nothing on such a pad, use a Bluetooth LE explorer such as nRF Connect to find the characteristic that sends the status, and write a protocol for it as described below. Once that protocol exists, `--log-frames` captures its frames.

## A new model on a known protocol

Add one line to the table in `KnownPads.cs`: the model number as the pad reports it (model `2A24` in `0x180A`, which is usually also the advertised name), the brand, the product name, and the protocol id.

```csharp
new("URTM028", "UREVO", "SpaceWalk E3S", "fff0"),
```

Then add a `DisplayName` case to `KnownPadsTests`. The picker and Settings then show the product name, and the app connects with that protocol right away.

## A new protocol

1. Add `Protocols/XxxProtocol.cs`, implementing `IPadProtocol`:
   - `Id`: short and lower case. It is saved in the settings, so it never changes after a release.
   - `Service` and `Notify`: where the status comes from.
   - `Write` and `Handshake`: what to write after subscribing, or `null` and an empty list.
   - `IsAdvertisedBy`: when the picker lists a device. It only filters the scan; the protocol is chosen on connect from the services the pad has.
   - `Decode`: turns one notification into a `PadFrame` in metric units (km/h, metres, kcal), or returns null for anything that is not a status frame. It gets the unit the pad's console is set to, km or miles, from the pad's setting. Use it when the pad sends speed and distance in the console's unit, as UREVO pads do, and use `ConsoleUnits.KmPer` for the conversion.
   - `UsesConsoleUnit`: true when `Decode` uses that unit. When it is false, Settings doesn't offer the setting for the pad.
2. Add it to `PadProtocols.All`. When a pad offers the services of several protocols, the first one in that list wins.
3. Add `XxxProtocolTests` with captured frames and `IsAdvertisedBy` cases.
4. Describe the protocol in `docs/protocols/xxx.md`: GATT layout, handshake, frame layout and a captured frame, like [fff0.md](protocols/fff0.md).

Under My Desk only reads from a pad, and the handshake is its only write. A new protocol must not write to a control point either.
