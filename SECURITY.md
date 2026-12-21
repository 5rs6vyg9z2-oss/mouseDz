# Security

mouseDz 0.1.0 is a testing preview, not an independently audited remote-control product.

Only pair computers you trust, compare certificate codes through a trusted channel, and use a private network. Do not forward TCP port 48765 on your router. The application does not change firewall rules or install a privileged service.

The private identity is protected with Windows DPAPI for the current user. Never publish identity.dpapi, exported certificates with private keys, or clipboard contents in an issue.

For a suspected vulnerability, use GitHub's private vulnerability reporting on the repository Security tab when available. Do not post exploit details or private information in a public issue.
