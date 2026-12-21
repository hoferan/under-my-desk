# FFF0 protocol (UREVO pads)

Measured on a UREVO URTM028 (SpaceWalk E3S) on 2026-12-03. In the app this is `Fff0Protocol`, protocol id `fff0`.

## Advertising

In an active scan the URTM028 advertises the local name `URTM028`. In a passive scan its advert has no name and lists only `0x1826` (FTMS). The picker therefore lists a device when its name starts with `URTM`, or when its advert lists `0xFFF0` or `0x1826`. Since the pad offers FTMS as well, the advert does not tell which protocol to use. The app decides on connect, from the services the pad has.

## GATT layout

- `0x180A` device info: manufacturer (`2A29`) `UREVO`, model (`2A24`) `URTM028`, firmware (`2A26`) `V90.04.11`
- `0xFFF0` with `FFF1` (notify) and `FFF2` (write)
- `0xFEE0`
- `0x1826` FTMS
- two vendor services, unused

## Handshake

1. Connect and subscribe to notifications on `FFF1`.
2. Write to `FFF2` (write with response), in this order: `02 51 0B 03`, then `02 50 03 09 03`. The pad acknowledges on `FFF1` with `02 50 03 00 00 02 0F 03`.
3. The pad then sends one frame per second on `FFF1`.

These two writes are the only ones the app makes. It never writes to the FTMS control point (`0x2AD9`).

While the belt is stopped the URTM028 often sends nothing, and the link stays up. It happens right after connecting, and from about 15 seconds after a walk ends. Frames come again once the belt starts. The app therefore treats silence as a lost pad only while a walk is open.

## Running frame

19 bytes: `02 51 ST SP SP TT TT DD DD CC CC SS SS 00 00 00 00 XX 03`. Multi-byte fields are little-endian u16.

| Offset | Field | Unit |
|---|---|---|
| 2 | status | `00` idle, `01` stopped, `02` countdown, `03` running, `04` pausing, `0A` paused |
| 3-4 | speed | 0.1 km/h or 0.1 mph, as the console is set |
| 5-6 | elapsed | seconds (current walk) |
| 7-8 | distance | 0.01 km or 0.01 mile, as the console is set |
| 9-10 | energy | 0.1 kcal |
| 11-12 | steps | count (current walk) |
| 17 | checksum | algorithm unknown, ignored |

Captured frame: `02510314004910E7004D065513000000004803`. It decodes to running, 2.0 km/h, 4169 s, 2.31 km, 161.3 kcal, 4949 steps.

## Console unit

Speed and distance come in the unit the console shows, km or miles. No byte in the frame says which, so each pad has a setting for it: "Console shows km" or "Console shows miles" in the pad's menu under Settings > Pads. It starts out as km where the Windows home location uses the metric system, and as miles elsewhere, and is saved when the pad first connects.

Changing it multiplies the speeds and distances of all that pad's saved walks by 1.609344 or divides them by it, along with the walk in progress, so the walk goes on instead of looking like a reset of the pad's counters. A frame that was read in the old unit but not yet counted is dropped.

On 2026-12-21 a URTM028 with the console in km showed 2.5 KMH, 1.68 KM, 3281 steps and 114 CAL after 47:56. The app, which read miles then, showed 4.0 km/h and a distance 1.609 times the console's, while time, steps and kcal matched ([#35](https://github.com/hoferan/under-my-desk/issues/35)). Steps and kcal don't depend on the console unit. The captured frame above has the same steps and kcal per unit of distance as that walk, so it was in km too.

Nobody has captured the URTM028 with its console in miles yet. Reading miles is an assumption: speed x 0.1 x 1.609344 gives km/h and distance x 16.09344 gives metres. In km, speed x 0.1 gives km/h and distance x 10 gives metres. Energy x 0.1 gives kcal either way.

Up to database version 3 the app read every pad as miles. The move to version 4 divides the stored speeds and distances by 1.609344 for pads set to km, and first keeps a copy of the database as `undermydesk.db.before-v4`.

## Other pads

The URTM059 (open-source project `Sebiann/underfoot`, PROTOCOL.md) sends 25-byte running frames with the same field offsets, and a 6-byte idle/countdown frame `02 51 <st> .. .. 03`. It needs an MTU of 247. On the URTM028, Windows negotiated a MaxPduSize of 247 without help.

## FTMS

After the handshake, FTMS Treadmill Data (`0x2ACD`) stopped updating on the URTM028 and showed only zeros, so the app reads `FFF1` only.
