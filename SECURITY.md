# Security

mouseDz 0.2.0 is a testing preview, not an independently audited remote-control product.

Use a private trusted network. Share the receiver's invitation through a trusted channel. The invitation pins the receiver certificate; the receiver explicitly approves the controller certificate on first access. Remembered controllers may reconnect while receiving is active. Use Forget authorized computers to revoke trust. Do not forward TCP 48765 on your router.

The private identity is protected with Windows DPAPI for the current user. Never publish identity.dpapi, exported private keys, invitations or peer configuration in an issue. Invitations contain network addresses and the public certificate fingerprint.

Startup updates query published numeric releases of 5rs6vyg9z2-oss/mouseDz, including previews. Downloads require HTTPS, an expected repository asset URL and the GitHub SHA-256 digest. Local update plans are protected by DPAPI. Updates run with the user's existing permissions, preserve peer data and keep a previous executable for recovery. Repository/account compromise is outside the integrity check's protection. Binaries are not Authenticode signed.

Use GitHub private vulnerability reporting in the Security tab when available. Do not publish sensitive information or vulnerability details in a public issue.
