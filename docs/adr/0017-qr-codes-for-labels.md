# ADR-0017: QR codes with QRCoder and qr-scanner, and labels that give no right

**Date**: 2026-12-25
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

An asset gets a printed label, and a person at the asset opens its card with a phone. Anybody who walks past can read or
copy the label. Join links are shown as QR codes too. Browsers do not all have a reader for QR codes of their own.

## Decision

- The server draws QR codes as SVG with `QRCoder`. A quarter of the picture can be damaged. The label around it is built
  with XML classes, so a text cannot become a part of the drawing.
- The browser reads them with `qr-scanner`. It loads only when the camera starts, and the pictures stay on the device.
- The gateway allows the camera for the own pages, and workers from `blob:`, which `qr-scanner` needs. Scripts stay limited
  to the own address.
- A label holds the address `/q/<code>`. The code has 10 random characters without `0`, `1`, `I` and `O`. It is no secret:
  the person signs in, and the usual rights decide.
- An asset has at most one valid label, which the database enforces. A revoked label keeps its row, so its code is
  refused and never given again.
- From a scanned text the app takes only the code. It never opens the scanned address.

## Alternatives Considered

### Alternative 1: `BarcodeDetector` of the browser alone
- **Pros**: No library.
- **Cons**: Safari and Firefox do not have it.
- **Why not**: Many people at an asset use an iPhone. `qr-scanner` uses it where it exists.

### Alternative 2: The id or the code of the asset in the label
- **Pros**: No extra table.
- **Cons**: A lost or copied label could not be revoked without changing the asset.
- **Why not**: Revoking a label is a requirement.

### Alternative 3: A signed code that opens the asset without signing in
- **Pros**: Faster for guests.
- **Cons**: Everybody with a photo of the label would have access.
- **Why not**: A label hangs in public places.

## Consequences

### Positive
- The camera of any phone opens the asset, and the code can be typed when no camera works.

### Negative
- A new label has to be printed and attached, because the old one stops working at once.
- A label holds the public address of the installation. After a change of the address the code still works when typed or
  scanned inside the app, but not with the camera app of the phone.

### Risks
- `qr-scanner` has had no release since 2022. It runs in the browser without rights of its own, and only one component
  uses it, so it can be replaced.
