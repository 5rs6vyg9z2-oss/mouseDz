# Security

mouseDz 0.3.6 is a testing preview, not an independently audited remote-control product.

Use a private trusted network. Share invitations through a trusted channel. The invitation pins the receiver certificate; the receiver explicitly approves the controller certificate on first access. Remembered controllers may reconnect while receiving is active. Forget authorized computers revokes trust.

Control uses TCP 48765. Optional text/file sharing uses a separate mutually authenticated TLS 1.2 channel on TCP 48766, bound to the active authenticated control peer. UDP 48767 provides LAN discovery for the saved receiver identity. Discovery responses are untrusted routing hints: TLS must still authenticate the saved certificate before an address is persisted. Up to eight verified IPv4 addresses are remembered. Discovery does not authorize new peers. Do not forward these ports on your router. Firewall rules are not changed automatically.

Text synchronization is opt-in on both peers and sends newly copied Unicode text, up to 1 MB UTF-8. A received-data marker prevents echo. File paths and clipboard history are not synchronized. Disable text sharing before copying information you want to keep local.

File receiving is opt-in and every offer requires the user to choose a destination. A single outgoing file, up to 1 GB, is streamed in bounded chunks. Sender-controlled paths, reserved names, malformed lengths, out-of-order offsets and oversize offers are rejected. Files are written to a temporary sibling and committed only after size and SHA-256 checks. Existing files are not overwritten. Partial transfers are discarded on cancellation or disconnection. Received files are never automatically opened or executed. Integrity checks do not determine whether a file is benign.

Private identity uses Windows DPAPI for the current user. Never publish identity.dpapi, invitations, private keys or clipboard contents in an issue.

Startup and 15-minute background update checks query published numeric releases of 5rs6vyg9z2-oss/mouseDz, including previews. Downloads require HTTPS, an expected repository asset URL and the GitHub SHA-256 digest. Local plans are protected by DPAPI; updates retain user data and an executable backup. A compromised repository/account is outside the integrity check's protection. Binaries are not Authenticode signed.

Use GitHub private vulnerability reporting in Security when available. Do not put sensitive data or vulnerability details in a public issue.

Version 0.3.2 performs a one-time per-user startup/reconnect migration on first UI launch. Later opt-outs are preserved. Pairing and sharing permissions are unchanged. Registry/save failures are reported and remain retryable.

Native cross-PC drag (0.3.6) is negotiated before extension messages are sent. Four identical initial CAPS frames advertise support using the existing idempotent CAPS format; older peers keep their ordinary text/file channel. A drag offer from a negotiated peer may be staged automatically only while file receiving is enabled. Metadata carries a transfer ID, edge, normalized Y and input-owner flag, never a destination path. Only the single matching verified staged file can start native OLE drag. Copies are allowed; moving/deleting the source is not.

Staging is bounded to 1 GB per file, 2 GB total and 128 generated directories under the current user profile. Files older than 24 hours are removed opportunistically at the next preparation. Cleanup ignores reparse directories and cannot delete outside this cache. Canceled staging is discarded. Successful staging is retained for target applications that may finish reading after the OLE call. Native target applications and Windows handle the final drop/copy; mouseDz does not execute received files. File streaming is capped at 2 MiB/s and uses lower priority workers, while mouse/keyboard remain on their independent authenticated channel. Updates wait for preparation and native drag to finish.
