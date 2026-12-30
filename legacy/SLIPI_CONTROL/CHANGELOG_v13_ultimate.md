# SLIPI CONTROL v13 — Ultimate UI pass

## Navigation
- Consolidated the primary navigation into six destinations: Home, Games, Crosshair, Clips, Monitoring and Settings.
- Existing optimization, cleanup, personalization, history, and general settings pages are grouped under Settings instead of occupying primary navigation slots.
- Existing crosshair, games and capture pages are retained rather than recreated.
- The capture page remains the shared place for replay clips, manual recordings and screenshots.

## Visual system
- Refined the dark graphite surfaces and violet accent palette.
- Increased card padding and corner radius, improved border contrast and text contrast.
- Added consistent dark input and combo-box styling.
- Increased the default window size while preserving a smaller minimum size.

## Localization
- Added navigation strings for Home, Monitoring and Clips to the English dictionary so these labels follow the selected language.
- The language system remains centralized in `lang/en.json` and `Tr`.

## Verification
- XAML and project XML parse successfully.
- English localization JSON parses successfully.
- A .NET build was not run in this environment because the .NET SDK is unavailable. Runtime behavior and Windows-specific capture/overlay functionality still require verification on Windows.

## Capture reliability carried forward
- Replay length is validated to 15–300 seconds.
- Replay export computes its start offset from the measured joined-buffer duration and seeks accurately before re-encoding.
- The shared gallery defaults to the four newest items and provides a switch to the full library.


## UI refinement and localization pass
- Refined the shared dark theme toward a near-black graphite base with controlled violet accents.
- Updated reusable cards, buttons, primary navigation and nested settings tabs with more consistent spacing, borders, hover/pressed states and contrast.
- Increased the default desktop canvas and minimum size to give the dashboard and library more breathing room.
- Routed the diagnostics/output panel through the shared localization converter so dynamic text receives the same translation pass as visible labels.
- Kept the six primary destinations and left the Crosshair subsystem implementation untouched.
- Updated README notes to distinguish implemented monitoring from FPS/frametime metrics that require an actual supported frame-time source.

## Validation note
- XML well-formedness and source-level checks can be performed in this environment. A Windows WPF publish requires the .NET 10 SDK and Windows targeting/runtime dependencies; this environment does not contain `dotnet`, so a successful Windows build cannot be claimed here.
