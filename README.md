<p align="center"><img src="assets/shend.png" width="112" alt="Shend logo" /></p>
<h1 align="center">Shend</h1>
<p align="center"><strong>Send files, share links and capture photos straight to your laptop.</strong><br />An open-source project by Shadrowsily for Windows and Android.</p>
<p align="center"><a href="README.md">English</a> · <a href="README.vi.md">Tiếng Việt</a></p>

Shend connects phones and computers on the same local network to share content directly. It uses native controls on both platforms and does not require an account or a file-relay server.

## Downloads

| Platform | Version 0.7.1 | Requirements |
| --- | --- | --- |
| Android | [Shend-0.7.1.apk](https://github.com/caonguyennhathoang/shadrop/releases/download/v0.7.1/Shend-0.7.1.apk) | Android 10 or later |
| Windows | [Shend-0.7.1-Windows-x64.zip](https://github.com/caonguyennhathoang/shadrop/releases/download/v0.7.1/Shend-0.7.1-Windows-x64.zip) | Windows x64 and .NET Framework 4.x |
| File verification | [SHA256SUMS-0.7.1.txt](https://github.com/caonguyennhathoang/shadrop/releases/download/v0.7.1/SHA256SUMS-0.7.1.txt) | SHA-256 checksums for the APK and ZIP |

**Version 0.7.1 is experimental.** Protocol tests and compilation have been completed for both platforms. The camera, Android interface and background discovery still need further physical-device validation. See the [release notes](https://github.com/caonguyennhathoang/shadrop/releases/tag/v0.7.1) and [current limitations](#current-limitations).

## Features

**Files and folders.** Transfer photos, videos and documents over HTTPS on your local network. Drag files into the Windows window or use the file picker. Send folders as ZIP archives. Recipients can review incoming requests, track progress and open received files from history.

**Text and links.** Chat provides conversations, sent and received message bubbles, and a fixed input area. Right-click a message on Windows or press and hold it on Android to copy. Messages are stored locally on each device.

**Capture and send.** Choose a receiving laptop before opening the integrated Android camera. Leave **Tự gửi sau khi chụp** off to preview, retake or send each photo. Turn it on to capture successive photos and queue them for the selected laptop. Inspect pending photos and retry failures from the queue. Temporary copies are removed after the recipient confirms successful receipt.

The camera operates only while its capture screen is open. Unsent photos remain in private application storage.

| Convenience | How to use it |
| --- | --- |
| Android sharing | Choose Share in another app and send content to Shend |
| Favourites | Remember verified devices and receive authenticated name updates |
| Connect by IP | Connect directly when discovery does not find a device |
| Receive folder and history | Choose an output folder and inspect completed transfers |
| Windows tray | Close the window while continuing to wait for transfers |
| Start with Windows | Enable in Settings, optionally starting minimized |
| Windows context menu | Enable in Settings to select files from Explorer |
| Appearance | Light, dark or system theme, with primary controls in Vietnamese and English |

## Get started

1. Install the APK on Android. On Windows, extract the **entire ZIP** and run `Shend.exe` from that folder.
2. Open Shend on both devices and join the same local network. Try **Connect by IP** if discovery fails.
3. For a first connection, view the code in Settings on the receiving device itself and compare it before sending.
4. Select files or open Chat. For photos, choose a laptop before capturing.

Windows may ask for firewall permission when the app begins receiving connections. Allow access only on networks you trust. Android displays a **Shend đang chờ nhận** notification with a Stop action while the receiving service is running.

Untrusted devices require approval for files or code verification before opening a conversation. Paired favourites can automatically accept up to 1 GiB per transfer. Trust is stored independently in each direction.

## Update without losing data

**Android** — Install the official APK over the previous version. The `app.neardrop` package, storage and Keystore names remain for compatibility. Version 0.7.1 uses the same signing certificate as earlier official builds. Keep the app installed and do not clear its data to retain history, favourites and device identity.

**Windows** — Exit Shend from the system tray, then replace program files with the new ZIP contents. Keep existing application data. The default `%LOCALAPPDATA%\NearDrop` data directory remains for compatibility.

A community build with a different APK certificate cannot replace the official APK in place. Keep your signing key private if you distribute and maintain your own build.

## Privacy and security

- Files, photos and messages transfer directly over HTTPS with TLS 1.2 or later.
- Each installation generates its own private keys. The developer's personal keys are not included in source or releases.
- Windows protects identity keys with the current account's DPAPI. Android uses Android Keystore for identity and transport keys.
- Initial code verification, signed requests and device-key checks authenticate peers. Connections are rejected when a saved key does not match.
- Received files are checked with SHA-256 before completion. Files and links do not open automatically.
- There are no cloud accounts, analytics or file-storage and relay servers.
- Chats, queued photos, history and favourites stay on the device. Chat history does not currently have a separate full-history encryption layer on disk.

Automatic discovery broadcasts device names and public keys on the LAN. Others on the network can still observe IP addresses, traffic timing and volume. Pair on a trusted network and compare codes independently of discovery.

The repository and releases exclude personal configuration, chats, queued photos, passwords, access tokens and APK signing keys. See [SECURITY.md](SECURITY.md) to report a security issue.

## Current limitations

- Interrupted transfers cannot resume from their previous offset.
- Android background operation can be limited by the OS, battery-saving features or manufacturer policies. A visible notification alone does not prove that discovery and receiving still work.
- Guest Wi-Fi, device isolation, VPNs and firewalls can prevent connectivity.
- The camera and native Android layouts need further testing across devices, resolutions and orientations.
- The new Windows Chat interface has not completed direct visual verification for this release. Protocol tests do not replace UI or physical-device testing.
- Chat stores up to 200 messages and approximately 1 MiB per device. Individual messages are limited to 64 KiB. The photo queue permits 50 unsent photos, with a 200 MiB capacity check.
- Some detailed errors remain in Vietnamese. There has been no independent security audit.

Shend is an independent implementation and is not currently compatible with the LocalSend protocol.

## Development

Install Node.js 22 or later, then run from the source directory.

~~~powershell
npm ci
npm test
~~~

### Windows build

Build on Windows with the .NET Framework C# compiler and Node.js installed.

~~~powershell
./scripts/build.ps1 -WindowsOnly
~~~

The UI uses WinForms. The Node.js backend is bundled in the ZIP. Shend's native interface does not require WebView2.

### Android build

~~~powershell
./scripts/build.ps1 -AndroidOnly -Sdk C:/toolchains/shend -Java C:/toolchains/jdk/bin/java.exe
~~~

| Toolchain path | Component |
| --- | --- |
| `android-35/android.jar` | Android API 35 |
| `android-15/` | Android build-tools 35 with AAPT, D8, zipalign and apksigner |
| `ecj.jar` | Eclipse Java compiler with Java 8 support |

The `android-15` folder name is retained from the earlier layout. The target SDK is 35. Android uses Java and Android Views and calls the transfer engine directly without a WebView. The build script stores APK signing material outside the repository in the user's local application-data directory.

### Tests and source layout

| Entry | Purpose |
| --- | --- |
| `npm test` | Protocol, transfers, favourites, TLS, Chat and known-device checks when discovery is unavailable |
| `node tests/ui.cjs` | Older web UI tests through Microsoft Edge. These do not validate the native interfaces |
| `Shend.exe --smoke-test` | Basic workflows of a built Windows app using separate test data |
| `Desktop.cs`, `Messenger.cs` | Windows interface |
| `android/` | Android interface, camera and service |
| Root `.cjs` files | Windows backend |

Build output goes to ignored `build/` and `releases/` directories. Keep keys, application data, personal logs and screenshots with private information out of commits.

## Contributing and license

Open an issue with the app version, operating system and steps to reproduce. Redact device names, private addresses and personal information from logs and screenshots. Never post passwords, tokens, private keys or pairing codes.

Source is available under the [MIT License](LICENSE). Third-party components retain their own licenses, listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
