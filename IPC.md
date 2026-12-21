# Wind-Up Key IPC

Other Dalamud plugins can reward the player with wind or spare springs.

The player has to allow it first: **Settings → Interface → Other plugins**. It's off by default. Chat names the plugin that gave each reward; the name comes from Dalamud, so there's nothing to pass.

## Calls

| Name | Signature | What it does |
|---|---|---|
| `WindUpKey.ApiVersion` | `() → (int Major, int Minor)` | Currently `(1, 0)`. Major changes only when something breaks. |
| `WindUpKey.GetWindStatus` | `() → int` | Whether wind can be given now, as a result code. Doesn't check the daily limit. |
| `WindUpKey.GetSpringStatus` | `() → int` | The same for springs. |
| `WindUpKey.AddWind` | `(double hours) → int` | Winds the doll. Dolls only. |
| `WindUpKey.AddSprings` | `(int springs) → int` | Gives spare springs. A winder gets double, as with every spring reward. |

Call everything except `ApiVersion` on the framework thread (`IFramework.RunOnFrameworkThread`).

`WindUpKey.Initialized` and `WindUpKey.Disposing` are messages with no arguments, sent when the plugin loads and unloads.

## Result codes

| Code | Name | Meaning |
|---|---|---|
| 0 | Ok | Accepted. |
| 1 | Disabled | The player hasn't allowed rewards from plugins. |
| 2 | NotReady | No character is ready, or (springs) the relay isn't connected. Try again later. |
| 3 | NotADoll | Wind only: the player is a winder. |
| 4 | OnVacation | The doll is on vacation. |
| 5 | InvalidAmount | Zero, negative, not a number, or more than a whole day's limit. |
| 6 | DailyLimit | More than is left today. Nothing was given. |
| 7 | WrongThread | Not called on the framework thread. |

Treat a code you don't know as a refusal.

## Limits

- **Per day:** 24 hours of wind and 5 springs (before a winder's doubling) per character, shared by all plugins. It resets at 15:00 UTC.
- **Wind** fills normal wind up to the doll's max. It never overwinds or breaks them, and anything past max is lost.
- **Springs** are paid by the relay, so they arrive a moment after `Ok`. The player's cap (10 for a doll, 20 for a winder) and the relay's own daily limit still apply, so fewer may arrive.
- **The doll's wind is private.** `Ok` doesn't mean all of it fit, and no call returns the time left. Please don't show the doll exact hours.

## Example

```csharp
var addWind = pluginInterface.GetIpcSubscriber<double, int>("WindUpKey.AddWind");

await framework.RunOnFrameworkThread(() =>
{
    try
    {
        if (addWind.InvokeFunc(4) == 0)
            log.Information("Reward given.");
    }
    catch (IpcNotReadyError)
    {
        // Wind-Up Key isn't installed or loaded.
    }
});
```
