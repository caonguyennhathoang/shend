# NearDrop

An everyday local file courier for Windows and Android. The primary task is selecting a nearby device and handing it files with explicit recipient consent.

Palette: paper #F7F9FD, ink #192B50, cobalt #355FE8, mist #E8EEFF, muted blue #72809B, green #188268. Use Segoe UI on Windows and system sans-serif on Android, with larger device names and quiet transfer metadata.

Desktop: a narrow identity/navigation rail, an open device list in the main area, and a file tray below. Mobile: identity header, device list, then file tray. Left alignment throughout. Devices use an illustrated screen or phone silhouette; a single concentric radio motif belongs in the empty device state rather than decorating every panel.

Selected files remain visible until explicitly cleared. Sending always names a recipient. Incoming requests state sender, names and sizes before the user accepts. Failures preserve a useful reason and a way to retry. No sample devices or fabricated transfer history.

Review: avoid turning the app into an analytics dashboard. There are no statistics cards. Progress belongs to each transfer, and the local network status stays beside the device identity. All UI assets are bundled, with no external font or icon services.

0.4 extension preserves the existing Operate layout. File, folder ZIP and text controls share a wrapping selection toolbar. Settings use plain rows, no extra dashboards. Dark palette uses slate surfaces #171E2B/#202A3B and pale blue action text #9AB4FF, muted text #A4B2C8. Body text contrast and size raised. Main headings use direct task labels. Color choice follows the user's light/dark/system preference. New native functions stay behind explicit buttons; autostart is opt-in.
