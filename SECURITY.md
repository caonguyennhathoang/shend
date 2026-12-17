# Security

Do not post private keys, APK signing stores, pairing codes, device identifiers,
favourites, settings, history, logs with personal paths, or screenshots containing
personal information in public issues.

For a vulnerability, use GitHub's private **Report a vulnerability** feature when
available. Avoid publishing exploit details or personal data in public reports.

This project is experimental and has not received an independent security audit.
TLS protects contents in transit; local device compromise, a compromised router's
availability attacks, traffic metadata and malicious received files remain outside
that protection. Initial code comparison is essential for trusted pairing.

Identity keys are installation-specific. Publishing the algorithms or source does
not publish existing users' keys. The Android APK signing key is separate from
transfer identities and is not distributed in source or release artifacts.

Android 0.4.2 uses a separate Keystore transport key with TLS-compatible
authorizations. Its certificate is signed by the existing identity key; peers
verify this signature against their pinned identity. The old identity is retained.
Update Windows and Android together to use this certificate binding.

Never add a plaintext fallback to work around TLS errors, bypass pairing checks,
or regenerate a user's identity silently after a key-loading failure.
