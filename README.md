# Films Companion

*A more personal cinema experience for Jellyfin.*

![Films, customised Jellyfin sign-in screen](docs/images/login.jpg)

![Films, my customised Jellyfin cinema catalogue](docs/images/library.jpg)

*My personal Films catalogue that inspired this plugin.*

## The story behind the project

Films Companion grew out of Films, a privately hosted streaming catalogue integrated into my own website.

As someone with a profound appreciation for classical, international and independent cinema, I wanted to create a digital film library that reflected my own aesthetic and cinematic interests: a place where carefully selected films could be preserved, discovered, revisited and shared with a small circle of invited viewers.

Using Jellyfin as the foundation, I built a remotely hosted streaming environment under my own domain, with a customised cinematic interface inspired by the visual identity of one of my personal portfolios. Dark colours, elegant typography and immersive artwork became central elements of the experience.

Films is also accessible through [Streamyfin](https://github.com/streamyfin/streamyfin), an independent mobile client for Jellyfin. Extending the viewing experience beyond the browser has involved cross-client compatibility testing, playback diagnostics, and troubleshooting audio and subtitle behaviour.

As the catalogue developed, I wanted viewers to recommend films directly to one another and to experience film descriptions in their preferred language, while preserving individual viewing histories, original audio and subtitle preferences. These requirements led to Films Companion, a modular C#/.NET extension for Jellyfin.

I hope to share this project with the wider Jellyfin community so that others can use, adapt and contribute to it.

## Development status

Early experimental release (0.1.0). The backend has been installed in a private Jellyfin environment; authenticated frontend integration and compatibility testing remain in progress. Both modules are disabled by default. This is an independent community project, not an official Jellyfin extension.

Developed by Pamela Nyberg, a full-stack web developer and .NET systems development student based in Sweden.

## Features
- Web interface available in English, Swedish, Spanish and German.
- Explicitly addressed, private recommendations with optional messages, inbox, sent items and read tracking. No global stream or external notifications.
- Profile allowlist, authenticated session-derived identity, and item-access checks for both participants. API keys cannot use private endpoints. Passwordless profiles may send and read recommendations. Anyone able to sign into a profile can access its correspondence. Server administrators with filesystem access can still access the database; it is not end-to-end encrypted.
- Separate local SQLite database. No direct writes to the Jellyfin database.
- Spanish/German/Swedish descriptions when configured, using Jellyfin's existing TMDb metadata provider and verified movie IDs. Metadata lookups are background library operations, independent of user viewing activity. The original catalogue remains untouched. English is the fallback.
- Global MVC result filter clones DTOs before replacing descriptions, so the underlying library does not change.
- Optional browser UI via existing JavaScript Injector; Streamyfin may receive localised descriptions from the API, but the native recommendations UI is not included.

## Build
Install .NET 10 SDK. Supply the actual server installation folder:

```sh
dotnet build -c Release -p:JellyfinDir=/path/to/jellyfin
```

Only deploy the plugin DLL, never distribute referenced Jellyfin assemblies. Run with the matching Jellyfin version.

## Configuration
Create a private `films-companion/settings.json` in Jellyfin's data directory. Copy `settings.example.json` and replace the example GUIDs with authorised Jellyfin profile IDs. No account IDs, tokens, film files, messages or server configuration should be committed to this repository.

The database is `films-companion/companion.db`. Back up this directory. The profile defaults can be changed individually with the language selector.

To load the web UI, add a local JavaScript Injector script with source `/jellyfin/FilmsCompanion/web.js` (adjust for the actual base URL). Restart Jellyfin. Confirm anonymous requests to private endpoints are rejected, and test with disposable test profiles before enabling personal recommendations.

## Tests

Release build verified with .NET SDK 10.0.100 against the deployment server assemblies: zero warnings, zero errors; all 14 isolated smoke tests passed. Authenticated browser integration remains experimental.
Run the isolated smoke-test executable with the exact server assemblies and native SQLite library available. It verifies recipient isolation, profile allowlisting, read tracking, independent language preferences, and that response localisation does not mutate the source DTO.

## Deployment and verification
- Back up existing injector configuration.
- Stop/restart the application through the host's supported management interface.
- Do not send test messages to real recipients.
- Verify language variants in two authenticated sessions, and verify isolation with different profiles.
- Check Streamyfin API response/client presentation separately.

## Planned
Native Streamyfin inbox integration, richer accessibility, automatic translation coverage reporting, and integration tests against each supported Jellyfin version.
