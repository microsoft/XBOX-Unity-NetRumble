<!-- BEGIN MICROSOFT SECURITY.MD V1.0.0 BLOCK -->

## Security

Microsoft takes the security of our software products and services seriously, which
includes all source code repositories in our GitHub organizations.

**Please do not report security vulnerabilities through public GitHub issues.**

For security reporting information, locations, contact information, and policies,
please review the latest guidance for Microsoft repositories at
[https://aka.ms/SECURITY.md](https://aka.ms/SECURITY.md).

<!-- END MICROSOFT SECURITY.MD BLOCK -->

---

## A note on this sample

NetRumble is a learning sample. It shows how a game uses the platform services. It is not a hardened
production game. In particular:

- The match host is the lobby owner, and the clients trust it. A client trusts the host only while
  the host's authenticated PlayFab entity is the lobby owner. The sample has no host migration:
  when the host leaves, the match ends for every player.
  A compromised host is outside the threat model.
- Every build signs in only with XBOX, even the Editor and development builds. There is no
  offline or custom sign-in. Keep that rule when you reuse this code.
- The repository holds no secret key. The PlayFab settings asset never holds one.

Do not treat the sample's choices as a substitute for a security review of your own title.
