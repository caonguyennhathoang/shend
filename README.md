# Shadrop

Open-source file sharing for Windows and Android on the same local network.
The application currently displays **NearDrop** and retains the `app.neardrop`
package and storage names for compatibility with existing installations.
It is an independent implementation and does not implement the LocalSend protocol.

## Downloads

Download the APK and Windows ZIP from this repository's **Releases** page.
Extract the entire Windows ZIP before running `NearDrop.exe`; Android requires
Android 10 or later. Windows requires the Microsoft Edge WebView2 Runtime.

This is experimental software. The Android incoming TLS repair in 0.4.2 is
compiled and signed, but still needs confirmation on a physical Android device.
Do not interpret a successful build or loopback test as physical-device validation.

## Features

- Direct HTTPS transfers, recipient approval and pinned device identities.
- Pairing codes, favourites and authenticated updates to favourite names.
- File and folder drag-and-drop on Windows; folders are packaged as ZIP files.
- Android Sharesheet support; text and links sent as text files.
- Transfer history, receive-folder selection, background notifications and Windows tray.
- Light/dark/system appearance, primary Vietnamese/English labels and connection diagnostics.

Open the app on both devices. Select files, select a recipient and compare the
pairing code shown on the recipient itself. Trust is directional. Unknown
senders require approval; paired favourites can automatically send up to 1 GiB
per transfer. Files are never automatically opened or executed.

Installing an update with the same Android package/signing certificate preserves
application data. Uninstalling or clearing storage can remove identities and
favourites. A separately signed community build cannot replace the official APK
without Android's normal signature restrictions.

## Cryptography and privacy

Algorithms are public and shared. **Private keys are generated independently on
each installation**, not shipped in the APK, executable or source repository.
Windows protects identity keys using DPAPI CurrentUser; Android keeps identity
and transport keys in Android Keystore. Session encryption is negotiated by TLS.

LAN transport requires TLS 1.2 or newer. A peer certificate must match the pinned
identity public key or be signed by that identity. A separate Android transport
key allows TLS compatibility repairs while retaining existing identity keys and
pairing codes. The transport key never replaces the trusted identity in favourites.

Local control APIs listen only on loopback and require a random launch token.
There are no cloud accounts, analytics, external fonts or file-relay servers.
Discovery broadcasts device names and public keys on the LAN. IP addresses,
traffic timing and volume remain visible. First pairing requires comparing codes
out of band; discovery itself is not authenticated.

Settings, favourites, local history, logs, screenshots, signing keys and received
files are not included in this repository or release packages. See [SECURITY.md](SECURITY.md).

## Development

Install Node.js 22 or newer, then:

```powershell
npm ci
npm test
node tests/ui.cjs
```

UI tests use an installed Microsoft Edge browser. The backend can be run with
`npm start`; it prints a loopback port and a temporary UI token. Treat that token
as a local secret and do not paste the startup output into public issues.

### Windows and Android builds

```powershell
./scripts/build.ps1 -Sdk C:/toolchains/shadrop -WindowsOnly
./scripts/build.ps1 -Sdk C:/toolchains/shadrop -Java C:/toolchains/jdk/bin/java.exe -AndroidOnly
```

The toolchain directory must contain:

- `webview2/`: extracted Microsoft.Web.WebView2 NuGet package, including `lib/net462`
  and `runtimes/win-x64/native`.
- `android-35/android.jar`: Android API 35 platform.
- `android-15/`: Android build-tools 35 (`aapt.exe`, `zipalign.exe`, `lib/d8.jar`,
  `lib/apksigner.jar`). This is a historical folder name, not the target API level.
- `ecj.jar`: Eclipse Java compiler supporting Java 8 bytecode.

Windows builds use the .NET Framework C# compiler. Android builds use the JDK,
ECJ, D8 and AAPT without Gradle. Dependencies are installed locally by `npm ci`;
no sibling project is required. Build output goes to ignored `build/` and `releases/`.

The build script stores its APK signing material outside the source tree under
the current user's local app-data directory. Keep that material private and
back it up securely if you distribute updates. It is separate from per-device
transfer identities. Public releases do not contain the signing private key.

## Limitations

Transfers cannot resume after a disconnect. Router client isolation, firewall
rules and Android battery restrictions can prevent connectivity. Android
background behaviour and physical interoperability need further device testing.
Translation covers primary controls; some detailed errors remain Vietnamese.
There is no independent security audit or guarantee against all denial-of-service
attacks or malicious file contents.

## License

MIT for project source. Bundled third-party components retain their own licenses;
see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
