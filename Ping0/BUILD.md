# Build and verify the macOS client

The base is [2dust/v2rayN at 1883178](https://github.com/2dust/v2rayN/tree/1883178b5f1e222b6c6db2782e7a3d989b7cc18f). The archive includes [GlobalHotKeys at 162d401](https://github.com/2dust/GlobalHotKeys/tree/162d401dfe0140b41d1fa349b9aadb4060e739b1). See the root LICENSE and the GlobalHotKeys license. Local changes were made on 2026-12-16. This is an unofficial personal build.

## Requirements

Use an Apple Silicon Mac with macOS 14 or later, Xcode command line tools with Swift and the macOS SDK, and .NET 10. The tested build used SDK 10.0.116. Keep an original macOS arm64 v2rayN 7.25.6 application for its unmodified core binaries, geo assets, updater, metadata and icon. NuGet access is needed for the first restore. The source archive includes no user configuration, subscriptions or signing keys.

Run from the source root in a terminal. Choose a fresh output directory each time.

```sh
bash Ping0/package.sh /Applications/v2rayN.app "$PWD/dist"
codesign --verify --deep --strict --verbose=2 "dist/v2rayN Ping0.app"
```

The script publishes the desktop project for osx-arm64, compiles the native helper, checks the native dependencies against the matching original and signs the copy locally. The bundle keeps data files in Resources and uses relative links for the paths expected by v2rayN.

## Checks

```sh
dotnet build Ping0/Checks/Checks.csproj -c Release -r osx-arm64 -m:1
testdir="$PWD/Ping0/Checks/bin/Release/net10.0/osx-arm64"
cp "dist/v2rayN Ping0.app/Contents/MacOS/Ping0Reader" "$testdir/"
cp -R "dist/v2rayN Ping0.app/Contents/Resources/bin" "$testdir/"
"$testdir/Checks"
"$testdir/Checks" cancel
"$testdir/Checks" timeout 2
"$testdir/Checks" timeout
"$testdir/Checks" timing
"$testdir/Checks" ui "$PWD/light.png"
"$testdir/Checks" ui "$PWD/dark.png" dark
mkdir -p "$testdir/test-home"
HOME="$testdir/test-home" CFFIXED_USER_HOME="$testdir/test-home" "$testdir/Checks" ui "$PWD/settings.png" settings
HOME="$testdir/test-home" CFFIXED_USER_HOME="$testdir/test-home" "$testdir/Checks" ui "$PWD/settings-dark.png" settings dark
```

The cancellation and timeout checks use local loopback test doubles. The timeout check without an argument waits the full default 90 seconds. The timing check also tests the queue, a delayed fallback to WebKit and the helper's deadline. The UI tests render the actual Avalonia views using an isolated configuration directory. The settings checks require the separate home directory shown above because the app's save action also checks the login item. Optional integration tests use a working local SOCKS proxy and contact the configured test URL and Ping0. Replace 10808 with the intended local port. Run them sequentially.

```sh
"$testdir/Checks" ui "$PWD/live-xray.png" live 10808 Xray
"$testdir/Checks" ui "$PWD/live-singbox.png" live 10808 sing_box
# Use the built-in Apple probe instead of the first URL for this isolated check.
"$testdir/Checks" ui "$PWD/live-xray-apple.png" live 10808 Xray 4
```

The live checks expect all four fields and may report a failure if the site requests human verification, omits a field, limits access or the test path fails. No challenge is solved by the application.

## Changes

- The v2rayN settings tab stores Ping0TimeoutSeconds under SpeedTestItem. Older settings files default to 90 seconds. The view accepts integers from 1 to 3600 and includes a reset button. A batch snapshots the duration when started. Up to three queries can run simultaneously. The timer starts on admission and covers the location request, retries, rendered page and any human interaction. The helper receives only the remaining duration. External cancellation and timeout have distinct results.
- Desktop profile grids, localized resources and view models show IP location, IP type, risk and shared users after delay. The main grid provides tooltips, progress, cancellation and numeric sorting.
- SpeedtestService holds the test core until the IP work finishes. Only the real-ping action starts this work. Test stages that would change timing are kept separate.
- Ping0Batch uses the per-profile SOCKS endpoint, bounded concurrency and a per-run address cache. Ping0Reader uses a nonpersistent WKWebView and optional interactive verification for a single selected profile. Ping0Parser checks the returned address and only extracts observed values.
- ProfileExManager keeps these snapshots in memory. It synchronizes pending profile updates from concurrent tests. The configuration model keeps this build's grid layout separate from the original client's saved layout.
